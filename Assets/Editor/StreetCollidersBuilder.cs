using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// "Tools → 地圖 → 更新街道物件碰撞": finds the street furniture in the open scene the scooter would ride straight
/// through (a mesh standing on the ground, sticking up into the scooter's height, with no collider where it stands) and
/// stores a box for each in Assets/Resources/StreetColliders.asset; StreetColliders makes them as the scene loads.
/// Only the low part of a thing counts (up to BandTop above its ground: a street light's pole, not its arm); things that
/// start higher up (signs over the pavement, awnings) are ridden under, and wide tall things standing on posts (an
/// awning, a gate, a shelter) are left out, as one box would wall off the way between the posts.
/// Writes only that asset: the scene isn't changed or saved.
/// </summary>
public static class StreetCollidersBuilder
{
    const string AssetPath = "Assets/Resources/StreetColliders.asset";
    const float BandTop = 1.8f;      // the part of a thing up to this high above its ground is what the scooter runs into
    const float MinHeight = .35f;    // lower than this (tree-pit rims, grass, edging no higher than a kerb): left as it is
    const float MaxStartGap = .6f;   // starting higher than this above its ground (an overhead sign, an awning): ridden under
    const float MaxSize = 8f;        // bigger things (buildings, fields, lots, roads) have their own colliders
    const float WideTall = 2.5f;     // wider than this low down and taller than TallTop: it stands on legs or posts
    const float TallTop = 2.2f;
    const float MinThick = .06f;

    [MenuItem("Tools/地圖/更新街道物件碰撞")]
    public static void Build()
    {
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog("更新街道物件碰撞", "請先離開 Play 模式。", "OK");
            return;
        }
        var report = BuildData(out int count);
        Debug.Log($"街道物件碰撞：{count} 個碰撞方塊寫入 {AssetPath}\n{report}");
    }

    public static string BuildData(out int count)
    {
        var scene = EditorSceneManager.GetActiveScene();
        Physics.SyncTransforms();

        var list = new List<(MeshRenderer r, Bounds b)>();
        foreach (var r in Object.FindObjectsByType<MeshRenderer>())
        {
            if (!r.enabled || r.gameObject.scene != scene || r.CompareTag("EditorOnly")) continue;
            var b = r.bounds;
            if (b.size.x > MaxSize || b.size.z > MaxSize || b.size.y < MinHeight * .5f) continue;
            if (Skip(r.transform)) continue;
            list.Add((r, b));
        }
        // the bigger parts first, so a parked bicycle's wheel covers its spokes
        list.Sort((x, y) => (y.b.size.x * y.b.size.z).CompareTo(x.b.size.x * x.b.size.z));

        var boxes = new List<StreetColliders.Box>();
        var hits = new Collider[8];
        var groups = new Dictionary<string, int>();
        foreach (var (r, b) in list)
        {
            // its ground: whatever is under it (the road, the pavement, a planter it stands in)
            float ground = b.min.y;
            if (Physics.Raycast(new Vector3(b.center.x, b.min.y + .05f, b.center.z), Vector3.down, out var gh, 3f, ~0, QueryTriggerInteraction.Ignore))
                ground = gh.point.y;
            if (b.min.y - ground > MaxStartGap || b.max.y - ground < MinHeight) continue;

            var mf = r.GetComponent<MeshFilter>();
            var mesh = mf ? mf.sharedMesh : null;
            if (!mesh) continue;
            var tr = r.transform;
            float top = ground + BandTop;
            var vs = mesh.vertices;
            Bounds local = default;
            if (vs.Length > 0)
            {
                var m = tr.localToWorldMatrix;
                bool any = false;
                foreach (var v in vs)
                {
                    if (m.MultiplyPoint3x4(v).y > top) continue;
                    if (!any) { local = new Bounds(v, Vector3.zero); any = true; }
                    else local.Encapsulate(v);
                }
                if (!any) continue;
                // a pole is only a ring of points at its foot and another at its top: stand the box up to BandTop
                if (b.max.y > top && tr.up.y > .9f)
                {
                    float localTop = Mathf.Min(tr.InverseTransformPoint(new Vector3(tr.position.x, top, tr.position.z)).y, mesh.bounds.max.y);
                    if (localTop > local.max.y) local.SetMinMax(local.min, new Vector3(local.max.x, localTop, local.max.z));
                }
            }
            else
            {
                if (b.max.y - ground > BandTop + .5f) continue;   // can't see its shape: only whole low things
                local = mesh.bounds;
            }

            var sc = tr.lossyScale;
            float sx = Mathf.Abs(sc.x), sy = Mathf.Abs(sc.y), sz = Mathf.Abs(sc.z);
            if (sx < 1e-4f || sy < 1e-4f || sz < 1e-4f) continue;
            var size = new Vector3(Mathf.Max(local.size.x * sx, MinThick), Mathf.Max(local.size.y * sy, MinThick), Mathf.Max(local.size.z * sz, MinThick));
            if (Mathf.Max(size.x, size.z) > WideTall && b.max.y - ground > TallTop) continue;
            if (size.y < MinHeight * .5f) continue;
            var center = tr.TransformPoint(local.center);
            var rot = tr.rotation;

            // already has one there: a collider in the scene, or a box we've just made (a wheel's, for its spokes)
            var half = size * .3f;
            int n = Physics.OverlapBoxNonAlloc(center, Vector3.Max(half, Vector3.one * .02f), hits, rot, ~0, QueryTriggerInteraction.Ignore);
            bool covered = false;
            for (int i = 0; i < n && !covered; i++) covered = hits[i].attachedRigidbody == null;
            if (!covered)
                foreach (var o in boxes)
                {
                    var p = Quaternion.Inverse(o.rotation) * (center - o.center);
                    if (Mathf.Abs(p.x) <= o.size.x * .5f + .05f && Mathf.Abs(p.y) <= o.size.y * .5f + .05f && Mathf.Abs(p.z) <= o.size.z * .5f + .05f) { covered = true; break; }
                }
            if (covered) continue;

            boxes.Add(new StreetColliders.Box { name = Path(tr), center = center, rotation = rot, size = size });
            string g = Top(tr) + " / " + System.Text.RegularExpressions.Regex.Replace(r.name, @"[\s_]*\d+$", "");
            groups[g] = groups.TryGetValue(g, out int k) ? k + 1 : 1;
        }

        // in a steady order, so running it again over the same scene writes the same file
        boxes.Sort((x, y) => string.CompareOrdinal(x.name + x.center, y.name + y.center));
        var data = AssetDatabase.LoadAssetAtPath<StreetColliders>(AssetPath);
        if (data == null)
        {
            data = ScriptableObject.CreateInstance<StreetColliders>();
            AssetDatabase.CreateAsset(data, AssetPath);
        }
        data.scenePath = scene.path;
        data.boxes = boxes.ToArray();
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssetIfDirty(data);
        count = boxes.Count;
        return string.Join("\n", groups.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Value,4}  {kv.Key}"));
    }

    // NPC vehicles and people, the scooter, pickups, UI, the boundary walls: not street furniture
    static bool Skip(Transform t)
    {
        if (t.GetComponentInParent<Rigidbody>(true)) return true;
        if (t.GetComponentInParent<Canvas>(true)) return true;
        if (t.GetComponentInParent<TrafficVehicle>(true) || t.GetComponentInParent<Pedestrian>(true)) return true;
        foreach (var c in t.GetComponentsInParent<Collider>(true)) if (c.isTrigger) return true;
        return false;
    }

    static string Path(Transform t)
    {
        string p = t.name;
        for (var a = t.parent; a; a = a.parent) p = a.name + "/" + p;
        return p;
    }

    static string Top(Transform t)
    {
        while (t.parent && t.parent.parent) t = t.parent;
        return t.name;
    }
}
