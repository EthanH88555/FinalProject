using System;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static partial class DistrictRoadsBuilder
{
    internal const float ShengxueX = SxLuXp;
    const string WestSignalGroup = "西段丁字路口號誌";

    static float CentreX(Road r) => r.Local ? r.C : (r.C - DaxueW * .5f * Sin) / Cos;

    // x' of the edge facing the intersection. At Yunong the east crossing must start
    // beyond the tangent, not at the sharp corner where the two kerb lines intersect.
    static float CrossingEdge(Road r, int side)
    {
        if (r.C == YunongX && !r.Local && side > 0) return DaxueCorner(r, side).T1.x + .75f;
        if (r.Local) return DaxueCorner(r,side).T1.x + side*.75f;
        return (r.C + side*r.Outer - (side < 0 ? DaxueW*Sin : 0f)) / Cos + side*.75f;
    }

    // Shared by the painted stop bars and the traffic network. Keep the vehicle's
    // stopping point 0.5 m behind the outside edge of the 0.4 m bar.
    internal static float WestStop(string node, int side, bool alongDaxue)
    {
        var r = Roads().Single(road => road.Name == (node == "Yunong" ? "裕農路" : "升學路_接大學路段"));
        float distance = alongDaxue ? Mathf.Abs(CrossingEdge(r,side) - CentreX(r))
            : (r.Local ? DaxueW * .5f : ZOnDaxue(r.C, DaxueW * .5f)) - DaxueTop(r);
        return distance + 5.9f;
    }

    static void BuildWestSignals(Transform avenue, List<Road> mouths)
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/ShennongRoad.prefab")
            .transform.Find("DaxueRoad_Sec1/TrafficLights").GetComponent<TrafficLightController>();
        var group = Group(WestSignalGroup, avenue);
        foreach (var r in mouths.Where(m => m.Local || m.C == YunongX))
        {
            float centre = CentreX(r);
            var junction = Group(r.Local ? "升學路" : "裕農路", group);
            junction.localPosition = new Vector3(centre, 0, 11);
            var ctrl = junction.gameObject.AddComponent<TrafficLightController>();
            EditorUtility.CopySerialized(source, ctrl);
            var kit = SignalKit.Begin(ctrl);
            kit.so.FindProperty("mainGreen").floatValue = 30;
            kit.so.FindProperty("crossGreen").floatValue = 15;
            kit.so.FindProperty("startOffset").floatValue = r.Local ? 15 : 0;
            foreach (int side in new[]{-1,1})
            {
                float line = CrossingEdge(r, side) - centre;
                foreach (int half in new[]{-1,1})
                {
                    bool far = side != half;
                    var facing = half * Vector3.right;
                    var p = SignalKit.Pole(kit, junction, $"Signal_{side}_{half}",
                        new Vector3(line - side*.85f, RefugeIsland.NoseH, half*5.5f));
                    // Centre lane on both banks. The downstream pole also spans the outer lane.
                    void OverLane(string label, int dir, float span)
                    {
                        var arm = dir * Vector3.forward;
                        SignalKit.Arm(kit,p,"Arm_"+label,arm,span+.45f);
                        SignalKit.Head(kit,p,"SignalHead_"+label,SignalKit.Under(arm,span),facing,"mainRoad");
                    }
                    OverLane("Inner",-half,3.375f);
                    if (far) OverLane("Outer",half,3.125f);
                }
                foreach (int bank in new[]{-1,1})
                {
                    var ped = SignalKit.PedPole(kit,junction,$"PedSignal_{side}_{bank}",
                        new Vector3(line + side*4.75f, WalkH, bank*11.9f));
                    SignalKit.PedHead(kit,ped,"PedHead_Daxue",2.5f,-bank*Vector3.forward,"pedWithCross");
                }

                // The side road is northbound in its own frame. Put the mast just
                // beyond the zebra. The 7-Eleven wall and footpath occupy the west edge.
                float top = DaxueTop(r) + .55f;
                float reach = r.Local ? r.AsphaltHw + .8f : side < 0 ? 8.5f : r.AsphaltHw + .45f;
                float x = r.C + side * reach;
                Vector2 pt = r.Local ? new Vector2(x,top) : ToDaxue(new Vector2(x,top));
                var pole = SignalKit.Pole(kit,junction,"Signal_Mouth_"+side,
                    new Vector3(pt.x-centre,r.Local ? WalkH : RoadY,pt.y-11));
                Vector3 across = r.Local ? Vector3.right : new Vector3(Cos,0,Sin);
                var inward = -side*across;
                SignalKit.PedHead(kit,pole,"PedHead_Mouth",2.65f,inward,"pedWithMain");
                if (side < 0) continue;
                var face = r.Local ? Vector3.back : new Vector3(Sin,0,-Cos);
                SignalKit.Arm(kit,pole,"Arm",inward,reach-r.Hw*.25f+.45f);
                foreach (float lane in r.Local ? new[]{2f} : new[]{1.875f,5.625f})
                    SignalKit.Head(kit,pole,"SignalHead_"+lane,SignalKit.Under(inward,reach-lane),face,"crossStreet");
            }
            SignalKit.End(kit);
        }
    }

    // Regenerate just Daxue's shared surface and markings in a preview scene.
    // Keep unrelated roads, trees, overrides and all mesh IDs in the original prefab.
    [MenuItem("Tools/神農路/更新裕農路及升學路口")]
    public static void UpdateWestJunctions()
    {
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("請先離開播放模式");
        LoadAssets();
        rng = new System.Random(20261206);
        meshes.Clear();
        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            var staging = Group("Preview", root.transform);
            int trees = 0;
            BuildDaxueExt(staging, Roads(), ref trees);
            var fresh = staging.Find("DaxueRoad_Ext");
            var target = root.transform.Find("DaxueRoad_Ext");
            foreach (string name in new[]{"路面","標線與路障"})
            {
                var src = fresh.Find(name);
                var dst = target.Find(name);
                var asset = dst.GetComponent<MeshFilter>().sharedMesh;
                // Set the buffers explicitly so live renderers and MeshColliders see the new geometry.
                var replacement = src.GetComponent<MeshFilter>().sharedMesh;
                asset.Clear();
                asset.indexFormat = replacement.indexFormat;
                asset.vertices = replacement.vertices;
                asset.normals = replacement.normals;
                asset.uv = replacement.uv;
                asset.subMeshCount = replacement.subMeshCount;
                for (int i = 0; i < asset.subMeshCount; i++) asset.SetTriangles(replacement.GetTriangles(i),i);
                asset.RecalculateBounds();
                asset.UploadMeshData(false);
                EditorUtility.SetDirty(asset);
                dst.GetComponent<MeshRenderer>().sharedMaterials = src.GetComponent<MeshRenderer>().sharedMaterials;
            }
            // Keep existing instances except for trees/lamps displaced by the new crossings.
            var westMouths = Roads().Where(r => r.Daxue && (r.Local || r.C == YunongX)).ToArray();
            foreach (string row in new[]{"Trees_W","IslandTrees_W"})
            {
                var kept = fresh.Find(row).Cast<Transform>().Select(t => t.localPosition).ToArray();
                foreach (Transform item in target.Find(row).Cast<Transform>().ToArray())
                {
                    var p = item.localPosition;
                    if (westMouths.Any(r => Mathf.Abs(p.x-CentreX(r)) < 23f)
                        && !kept.Any(q => (p-q).sqrMagnitude < .01f))
                        Object.DestroyImmediate(item.gameObject);
                }
            }
            var old = target.Find(WestSignalGroup);
            if (old) Object.DestroyImmediate(old.gameObject);
            fresh.Find(WestSignalGroup).SetParent(target,false);
            Object.DestroyImmediate(staging.gameObject);
            AssetDatabase.SaveAssets();
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool saved);
            if (!saved) throw new Exception("無法儲存大學路口");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
            foreach (var mesh in meshes) if (mesh && !AssetDatabase.Contains(mesh)) Object.DestroyImmediate(mesh);
            meshes.Clear();
        }
    }
}
