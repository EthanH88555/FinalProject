using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Tools → 校園 → 修正校園物件貼地（鋪面側邊、樹座、綠籬）
///
/// The campus generators (CCU_Gate_Additions, CCU_CampusBridge_Additions) laid their sidewalks and plazas (flat, or sloped on the bridge) as sheets
/// with no thickness, 0.15–0.24 m above the grass, and a few things (tree pits, roadside hedges) at that height too: from
/// the road or the grass you could see under them (2026/12/10, the group's screenshot on the campus avenue).
/// This tool, without changing anything the generators made (except moving the floating things down):
///  1. puts a skirt round every such sheet: a vertical face from its edge down to just below the ground beside it (the
///     road, the grass), in the kerb material. Only where the ground beside is lower: an edge against another surface at
///     the same height gets none. Looks only: no colliders (riding on and off them feels as before). The skirts go under
///     the scene root CampusPavingSkirts (meshes in CampusPavingSkirts_Meshes.asset); running it again replaces them.
///  2. moves the floating tree pits and hedges (Grounded) down onto the ground under them; one drawn by a merged
///     "…_Baked_N" mesh moves that mesh with it. Things already on the ground are left alone, so it can run again.
/// If the campus generators are run again, run this again.
/// </summary>
public static class CampusGroundingBuilder
{
    const string RootName = "CampusPavingSkirts";
    const string MeshPath = "Assets/Road/Meshes/CampusPavingSkirts_Meshes.asset";
    static readonly string[] Scopes = { "CCU_Gate_Additions", "CCU_CampusBridge_Additions" };
    // the paving sheets' materials
    static readonly HashSet<string> Paving = new() { "Gray_Stone_Slabs", "Activity_Plaza_Stone", "Terracotta_Pedestrian_Brick", "Court_Stone_Paving" };
    // things that should stand on the ground (by name)
    static readonly HashSet<string> Grounded = new() { "Closed_Tree_Pit", "Stone_Tree_Pit", "Campus_Roadside_Hedge" };
    const float Sink = .02f;      // how far a moved thing / a skirt goes into the ground
    const float MaxSkirt = 2f;    // deepest skirt (a sheet beside a slope)
    const float Outset = .01f;    // skirts stand this far out from the sheet's edge

    [MenuItem("Tools/校園/修正校園物件貼地（鋪面側邊、樹座、綠籬）")]
    static void Menu()
    {
        try
        {
            if (!EditorUtility.DisplayDialog("校園物件貼地", "會修改並儲存主場景（新增 CampusPavingSkirts、移動懸空的樹座與綠籬）。\n修改場景前請先跟組員說一聲。要繼續嗎？", "繼續", "取消")) return;
            Debug.Log(Run(true));
        }
        catch (Exception e) { EditorUtility.DisplayDialog("校園物件貼地", e.Message, "OK"); throw; }
    }

    public static string Run(bool save)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        var scene = EditorSceneManager.GetActiveScene();
        var roots = Scopes.Select(s => GameObject.Find("/" + s)).Where(g => g).ToList();
        if (roots.Count == 0) throw new Exception("找不到 CCU_Gate_Additions／CCU_CampusBridge_Additions，請先開啟主場景。");
        Physics.SyncTransforms();
        int moved = GroundThings(roots, out var movedNames);
        Physics.SyncTransforms();
        var (sheets, faces) = BuildSkirts(scene, roots);
        EditorSceneManager.MarkSceneDirty(scene);
        if (save && !EditorSceneManager.SaveScene(scene)) throw new Exception("場景存檔失敗");
        return $"校園物件貼地：{sheets} 片鋪面補了 {faces} 面側邊（{RootName}），移到地面的物件 {moved} 個" +
               (movedNames.Count > 0 ? "（" + string.Join("、", movedNames.Select(kv => $"{kv.Key} ×{kv.Value}")) + "）" : "") + "。";
    }

    // ───────────── 2. floating things down onto the ground ─────────────

    static int GroundThings(List<GameObject> roots, out Dictionary<string, int> names)
    {
        names = new Dictionary<string, int>();
        int n = 0;
        var bakedMoved = new HashSet<Renderer>();
        foreach (var root in roots)
            foreach (var r in root.GetComponentsInChildren<Renderer>(false).Where(r => Grounded.Contains(r.name)).ToList())
            {
                float gap = Gap(r);
                if (gap < Sink) continue;
                float drop = gap + Sink;
                Undo.RecordObject(r.transform, "ground campus things");
                r.transform.position += Vector3.down * drop;
                // drawn by a merged mesh beside it (the original's renderer is off): move that too, once, by the same
                if (!r.enabled)
                {
                    var baked = r.transform.parent.GetComponentsInChildren<Renderer>(false)
                        .FirstOrDefault(b => b.enabled && b.name.Contains("_Baked_") && b.sharedMaterial == r.sharedMaterial && b.bounds.Intersects(r.bounds));
                    if (baked && bakedMoved.Add(baked))
                    {
                        Undo.RecordObject(baked.transform, "ground campus things");
                        baked.transform.position += Vector3.down * drop;
                    }
                }
                names[r.name] = (names.TryGetValue(r.name, out int k) ? k : 0) + 1;
                n++;
            }
        return n;
    }

    // how far r's bottom is above the highest ground under it (its centre and near its corners); 0 if nothing is under it
    static float Gap(Renderer r)
    {
        var b = r.bounds;
        float support = float.MinValue;
        foreach (var (dx, dz) in new[] { (0f, 0f), (.8f, .8f), (.8f, -.8f), (-.8f, .8f), (-.8f, -.8f) })
        {
            var from = new Vector3(b.center.x + dx * b.extents.x, b.min.y + .01f, b.center.z + dz * b.extents.z);
            foreach (var h in Physics.RaycastAll(from, Vector3.down, 5f).OrderBy(h => h.distance))
            {
                var t = h.collider.transform;
                if (t == r.transform || t.IsChildOf(r.transform) || t.name.Contains("Trunk")) continue;
                support = Mathf.Max(support, h.point.y);
                break;
            }
        }
        return support == float.MinValue ? 0f : b.min.y - support;
    }

    // ───────────── 1. skirts round the paving sheets ─────────────

    static (int sheets, int faces) BuildSkirts(UnityEngine.SceneManagement.Scene scene, List<GameObject> roots)
    {
        foreach (var old in scene.GetRootGameObjects().Where(g => g.name == RootName)) Undo.DestroyObjectImmediate(old);
        var holder = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(holder, "campus paving skirts");
        var kerb = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Curb.mat") ?? throw new Exception("找不到 Assets/Materials/Curb.mat");
        var meshes = new List<Mesh>();
        int sheets = 0, faces = 0;
        foreach (var root in roots)
            foreach (var r in root.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled || !r.sharedMaterial || !Paving.Contains(r.sharedMaterial.name)) continue;
                var b = r.bounds;
                if (b.max.y > 3f) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (!mf || !mf.sharedMesh || !IsSheet(mf)) continue;    // a sheet: only upward faces (flat or sloped)
                var m = Skirt(mf, out int f);
                if (f == 0) { Object.DestroyImmediate(m); continue; }
                m.name = "Skirt_" + r.transform.parent.name + "_" + r.name;
                meshes.Add(m);
                var go = new GameObject(m.name);
                go.transform.SetParent(holder.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                go.AddComponent<MeshRenderer>().sharedMaterial = kerb;
                sheets++; faces += f;
            }
        if (AssetDatabase.LoadMainAssetAtPath(MeshPath)) AssetDatabase.DeleteAsset(MeshPath);
        AssetDatabase.CreateAsset(new Mesh { name = "CampusPavingSkirts_Meshes" }, MeshPath);
        foreach (var m in meshes) AssetDatabase.AddObjectToAsset(m, MeshPath);
        AssetDatabase.SaveAssets();
        return (sheets, faces);
    }

    static bool IsSheet(MeshFilter mf)
    {
        var m = mf.sharedMesh; var v = m.vertices; var t = m.triangles;
        if (t.Length == 0) return false;
        for (int i = 0; i < t.Length; i += 3)
        {
            var n = mf.transform.TransformDirection(Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]));
            if (n.sqrMagnitude < 1e-12f) continue;
            if (Mathf.Abs(n.normalized.y) < .7f) return false;                 // has sides already (a box, a kerb…)
        }
        return true;
    }

    // the sheet's outline (edges of one triangle only, vertices welded to 1 cm), each edge in pieces of up to 2 m: a face
    // from the edge (flat or sloped: the bridge approaches) down to below the ground just outside it, where that ground
    // is lower than the sheet
    internal static Mesh Skirt(MeshFilter mf, out int faces)
    {
        var src = mf.sharedMesh;
        var v = src.vertices.Select(p => mf.transform.TransformPoint(p)).ToArray();
        var key = v.Select(p => (Mathf.RoundToInt(p.x * 100f), Mathf.RoundToInt(p.z * 100f))).ToArray();
        var edges = new Dictionary<((int, int), (int, int)), (Vector3 a, Vector3 b, Vector3 c, int n)>();
        for (int s = 0; s < src.subMeshCount; s++)
        {
            var t = src.GetTriangles(s);
            for (int i = 0; i < t.Length; i += 3)
            {
                var c = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f;
                for (int e = 0; e < 3; e++)
                {
                    int a = t[i + e], bb = t[i + (e + 1) % 3];
                    var k = Order(key[a], key[bb]);
                    edges[k] = edges.TryGetValue(k, out var x) ? (x.a, x.b, x.c, x.n + 1) : (v[a], v[bb], c, 1);
                }
            }
        }
        var vs = new List<Vector3>(); var ns = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>();
        faces = 0;
        foreach (var (a, b, c, n) in edges.Values)
        {
            if (n != 1) continue;
            var d = new Vector3(b.x - a.x, 0f, b.z - a.z);
            float len = d.magnitude;
            if (len < .02f) continue;
            d /= len;
            var o = new Vector3(d.z, 0f, -d.x);                                  // square to the edge, in the plane
            var mid = (a + b) / 2f;
            if (Vector3.Dot(o, new Vector3(mid.x - c.x, 0f, mid.z - c.z)) < 0f) o = -o;   // away from the sheet
            int pieces = Mathf.CeilToInt(len / 2f);
            for (int k = 0; k < pieces; k++)
            {
                var p0 = Vector3.Lerp(a, b, k / (float)pieces); var p1 = Vector3.Lerp(a, b, (k + 1f) / pieces);
                float g0 = Ground(p0 + o * .06f, p0.y), g1 = Ground(p1 + o * .06f, p1.y);
                float gm = Ground((p0 + p1) / 2f + o * .06f, (p0.y + p1.y) / 2f);
                // each end: the ground there (or at the middle when the end has none), as a drop below the edge
                float d0 = Drop(p0.y, g0, gm, (p0.y + p1.y) / 2f), d1 = Drop(p1.y, g1, gm, (p0.y + p1.y) / 2f);
                if (d0 < .03f && d1 < .03f) continue;                            // nothing below, or a surface at its level
                d0 = Mathf.Min(Mathf.Max(d0, 0f) + Sink, MaxSkirt); d1 = Mathf.Min(Mathf.Max(d1, 0f) + Sink, MaxSkirt);
                int i0 = vs.Count;
                // 1 cm out from the sheet's edge: where the generator already put a kerb face on the edge (some of them
                // render black: wrong normals), this one stays in front of it (the two in one place flicker)
                var inset = o * Outset;
                vs.Add(p0 + inset); vs.Add(p1 + inset);
                vs.Add(p1 + inset + Vector3.down * d1); vs.Add(p0 + inset + Vector3.down * d0);
                for (int q = 0; q < 4; q++) ns.Add(o);
                float u0 = k * len / pieces, u1 = (k + 1) * len / pieces;
                uv.Add(new Vector2(u0, p0.y)); uv.Add(new Vector2(u1, p1.y)); uv.Add(new Vector2(u1, p1.y - d1)); uv.Add(new Vector2(u0, p0.y - d0));
                // facing o: Unity's front is clockwise seen from the front
                bool front = Vector3.Dot(Vector3.Cross(vs[i0 + 1] - vs[i0], vs[i0 + 2] - vs[i0]), o) > 0f;
                tris.AddRange(front ? new[] { i0, i0 + 1, i0 + 2, i0, i0 + 2, i0 + 3 } : new[] { i0, i0 + 2, i0 + 1, i0, i0 + 3, i0 + 2 });
                faces++;
            }
        }
        var mesh = new Mesh { indexFormat = vs.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
        mesh.SetVertices(vs); mesh.SetNormals(ns); mesh.SetUVs(0, uv); mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    // how far the ground g is below the edge at height y (NaN ground: the middle's, scaled to this end; none: 0)
    static float Drop(float y, float g, float gm, float ym)
    {
        if (!float.IsNaN(g)) return y - g;
        if (!float.IsNaN(gm)) return ym - gm;
        return 0f;
    }

    static ((int, int), (int, int)) Order((int, int) a, (int, int) b) => a.CompareTo(b) <= 0 ? (a, b) : (b, a);

    // the highest surface (collider) just below `top` at p, NaN if none within reach
    static float Ground(Vector3 p, float top)
    {
        var hits = Physics.RaycastAll(new Vector3(p.x, top + .05f, p.z), Vector3.down, MaxSkirt + 1f);
        float best = float.NaN;
        foreach (var h in hits)
        {
            if (h.collider.name.Contains("Trunk")) continue;
            if (float.IsNaN(best) || h.point.y > best) best = h.point.y;
        }
        return best;
    }
}
