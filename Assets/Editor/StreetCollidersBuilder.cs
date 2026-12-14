using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// "Tools → 地圖 → 更新街道物件碰撞": finds the street furniture in the open scene the scooter would ride straight
/// through (a mesh standing on the ground, sticking up into the scooter's height, with no collider where it stands) and
/// stores a box for each in Assets/Resources/StreetColliders.asset; StreetColliders makes them as the scene loads.
/// Only the low part of a thing counts (up to BandTop above its ground: a lamp's post, not what it holds up); things that
/// start higher up (signs over the pavement, awnings) are ridden under, and wide tall things standing on posts (an
/// awning, a gate, a shelter) are left out, as one box would wall off the way between the posts.
/// Rows of parked bicycles merged into one mesh (the campus ones, by the gate and the activity centre: the bicycles kept,
/// switched off or with their renderers off, under the merged mesh) get a box per bicycle, from the hidden parts; hidden
/// things not inside a visible merged mesh (templates kept aside) are left out.
/// Writes only that asset: the scene isn't changed or saved.
/// </summary>
public static class StreetCollidersBuilder
{
    const string AssetPath = "Assets/Resources/StreetColliders.asset";
    const float BandTop = 1.8f;      // the part of a thing up to this high above its ground is what the scooter runs into
    const float MinHeight = .35f;    // lower than this (tree-pit rims, grass, edging no higher than a kerb): left as it is
    const float MaxStartGap = .6f;   // starting higher than this above its ground (an overhead sign, an awning): ridden under
    const float MaxSize = 8f;        // bigger things (buildings, fields, lots, roads) have their own colliders
    const float LongThin = 1f, MaxLong = 30f;   // ...but long thin ones (barriers, hedges, fences) up to this long
    const float WideTall = 2.5f;     // wider than this low down and taller than TallTop: it stands on legs or posts
    const float TallTop = 2.2f;
    const float MaxGroup = 3f;       // hidden parts under one parent make one box if they fit in this (a bicycle)
    const float MinThick = .06f;
    const float MaxGround = 4f;      // standing higher than this (on a roof): nowhere the scooter goes

    // a thing to box: one mesh, or the hidden parts of one merged-away object, in the frame of `frame`
    class Source
    {
        public string name;
        public Transform frame;
        public Bounds world;
        public readonly List<(Mesh mesh, Matrix4x4 toWorld)> parts = new List<(Mesh, Matrix4x4)>();
    }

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

    static bool SizeOk(Bounds b)
    {
        float big = Mathf.Max(b.size.x, b.size.z), small = Mathf.Min(b.size.x, b.size.z);
        return big <= MaxSize || (small <= LongThin && big <= MaxLong);
    }

    public static string BuildData(out int count)
    {
        var scene = EditorSceneManager.GetActiveScene();
        Physics.SyncTransforms();

        var all = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include).Where(r => r.gameObject.scene == scene && !r.CompareTag("EditorOnly") && !Skip(r.transform)).ToList();
        var shown = all.Where(r => r.enabled && r.gameObject.activeInHierarchy).ToList();
        // merged meshes standing in for hidden parts (a whole row of parked bicycles in one mesh): visible, not too big
        var mergedR = shown.Where(r => { var s = r.bounds.size; return s.x < 40f && s.z < 40f && (s.x > MaxSize || s.z > MaxSize); }).ToList();
        var merged = mergedR.Select(r => r.bounds).ToList();
        // their points, to tell a hidden part the merged mesh shows (a parked bicycle) from one it doesn't (an older
        // version of something, kept aside: boxing that would put up an invisible wall)
        var mergedPts = new HashSet<Vector3Int>();
        foreach (var r in mergedR)
        {
            var mf = r.GetComponent<MeshFilter>();
            if (!mf || !mf.sharedMesh) continue;
            var m = r.transform.localToWorldMatrix;
            foreach (var v in mf.sharedMesh.vertices) mergedPts.Add(Cell(m.MultiplyPoint3x4(v)));
        }

        var sources = new List<Source>();
        foreach (var r in shown)
        {
            var b = r.bounds;
            if (!SizeOk(b) || b.size.y < MinHeight * .5f) continue;
            var mf = r.GetComponent<MeshFilter>();
            if (!mf || !mf.sharedMesh) continue;
            var s = new Source { name = Path(r.transform), frame = r.transform, world = b };
            s.parts.Add((mf.sharedMesh, r.transform.localToWorldMatrix));
            sources.Add(s);
        }
        // These tall piers and plaza lamps are drawn in meshes larger than the street-furniture
        // size limit. Match each disabled source against the visible bake, never box the whole facade.
        var campusVertices = new HashSet<Vector3Int>();
        foreach (var r in shown.Where(r => r.name is "Campus_Building_Complex_Baked_3" or "Revised_Entry_Plaza_Baked_3"))
        {
            if (!r.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) continue;
            var matrix = r.localToWorldMatrix;
            foreach (var point in filter.sharedMesh.vertices) campusVertices.Add(Cell(matrix.MultiplyPoint3x4(point)));
        }
        foreach (var r in all.Where(r => !r.enabled && r.gameObject.activeInHierarchy &&
                     (r.name is "Front_White_Vertical_Pier" or "Plaza_Light_Post")))
        {
            if (!r.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) continue;
            var post = new Source { name = Path(r.transform), frame = r.transform, world = r.bounds };
            post.parts.Add((filter.sharedMesh, r.localToWorldMatrix));
            if (Shown(post, campusVertices) >= .6f) sources.Add(post);
        }
        // hidden parts lying inside a merged mesh: grouped by their parent (one bicycle)
        var groupsByParent = new Dictionary<Transform, Source>();
        foreach (var r in all)
        {
            if (r.enabled && r.gameObject.activeInHierarchy) continue;   // hidden: its renderer off, or the object (a bicycle) switched off
            var b = r.bounds;
            if (!merged.Any(m => m.Contains(b.center))) continue;
            var mf = r.GetComponent<MeshFilter>();
            if (!mf || !mf.sharedMesh) continue;
            var p = r.transform.parent ? r.transform.parent : r.transform;
            if (!groupsByParent.TryGetValue(p, out var s))
                groupsByParent[p] = s = new Source { name = Path(p), frame = p, world = b };
            else s.world.Encapsulate(b);
            s.parts.Add((mf.sharedMesh, r.transform.localToWorldMatrix));
        }
        foreach (var s in groupsByParent.Values)
        {
            if (Shown(s, mergedPts) < .6f) continue;
            if (Mathf.Max(s.world.size.x, s.world.size.z) <= MaxGroup) { sources.Add(s); continue; }
            // (a hidden copy of a whole merged area is not one thing to box: each part on its own, the size rules apply)
            // too big for one box (a parent holding a whole row): each part on its own
            foreach (var part in s.parts)
            {
                var one = new Source { name = s.name + "/" + part.mesh.name, frame = s.frame, world = TransformBounds(part.mesh.bounds, part.toWorld) };
                one.parts.Add(part);
                sources.Add(one);
            }
        }
        // the bigger things first, so a bicycle's wheel covers its spokes
        sources.Sort((x, y) => (y.world.size.x * y.world.size.z).CompareTo(x.world.size.x * x.world.size.z));

        var cache = new Dictionary<Mesh, Vector3[]>();
        var boxes = new List<StreetColliders.Box>();
        var hits = new Collider[8];
        var report = new Dictionary<string, int>();
        foreach (var s in sources)
        {
            var b = s.world;
            if (b.size.y < MinHeight * .5f || !SizeOk(b)) continue;
            // its ground: whatever is under it (the road, the pavement, a planter it stands in); nothing: it's up in the air
            if (!Physics.Raycast(new Vector3(b.center.x, b.min.y + .05f, b.center.z), Vector3.down, out var gh, 3f, ~0, QueryTriggerInteraction.Ignore))
                continue;
            float ground = gh.point.y;
            if (ground > MaxGround) continue;   // on a roof, up a tower: out of the scooter's reach
            if (b.min.y - ground > MaxStartGap || b.max.y - ground < MinHeight) continue;

            // its low part, in its frame
            float top = ground + BandTop;
            var toFrame = s.frame.worldToLocalMatrix;
            bool any = false;
            Bounds local = default;
            float meshTop = float.MinValue;
            foreach (var (mesh, toWorld) in s.parts)
            {
                if (!cache.TryGetValue(mesh, out var vs)) cache[mesh] = vs = mesh.vertices;
                foreach (var v in vs)
                {
                    var w = toWorld.MultiplyPoint3x4(v);
                    var f = toFrame.MultiplyPoint3x4(w);
                    meshTop = Mathf.Max(meshTop, f.y);
                    if (w.y > top) continue;
                    if (!any) { local = new Bounds(f, Vector3.zero); any = true; }
                    else local.Encapsulate(f);
                }
            }
            if (!any) continue;
            // a pole is only a ring of points at its foot and another at its top: stand the box up to BandTop
            var tr = s.frame;
            if (b.max.y > top && tr.up.y > .9f)
            {
                float localTop = Mathf.Min(tr.InverseTransformPoint(new Vector3(tr.position.x, top, tr.position.z)).y, meshTop);
                if (localTop > local.max.y) local.SetMinMax(local.min, new Vector3(local.max.x, localTop, local.max.z));
            }

            var sc = tr.lossyScale;
            float sx = Mathf.Abs(sc.x), sy = Mathf.Abs(sc.y), sz = Mathf.Abs(sc.z);
            if (sx < 1e-4f || sy < 1e-4f || sz < 1e-4f) continue;
            var size = new Vector3(Mathf.Max(local.size.x * sx, MinThick), Mathf.Max(local.size.y * sy, MinThick), Mathf.Max(local.size.z * sz, MinThick));
            float wide = Mathf.Max(size.x, size.z), narrow = Mathf.Min(size.x, size.z);
            if (wide > WideTall && narrow > LongThin && b.max.y - ground > TallTop) continue;   // on posts (a long thin fence is fine)
            if (size.y < MinHeight * .5f) continue;
            var center = tr.TransformPoint(local.center);
            var rot = tr.rotation;

            // already has one there: a collider in the scene, or a box we've just made (a wheel's, for its spokes)
            int n = Physics.OverlapBoxNonAlloc(center, Vector3.Max(size * .3f, Vector3.one * .02f), hits, rot, ~0, QueryTriggerInteraction.Ignore);
            bool covered = false;
            for (int i = 0; i < n && !covered; i++) covered = hits[i].attachedRigidbody == null;
            if (!covered)
                foreach (var o in boxes)
                {
                    var p = Quaternion.Inverse(o.rotation) * (center - o.center);
                    if (Mathf.Abs(p.x) <= o.size.x * .5f + .05f && Mathf.Abs(p.y) <= o.size.y * .5f + .05f && Mathf.Abs(p.z) <= o.size.z * .5f + .05f) { covered = true; break; }
                }
            if (covered) continue;

            boxes.Add(new StreetColliders.Box { name = s.name, center = center, rotation = rot, size = size });
            string g = Top(tr) + " / " + System.Text.RegularExpressions.Regex.Replace(tr.name, @"[\s_]*-?\d+$", "");
            report[g] = report.TryGetValue(g, out int k) ? k + 1 : 1;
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
        return string.Join("\n", report.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Value,4}  {kv.Key}"));
    }

    const float CellSize = .03f;
    static Vector3Int Cell(Vector3 w) => new Vector3Int(Mathf.RoundToInt(w.x / CellSize), Mathf.RoundToInt(w.y / CellSize), Mathf.RoundToInt(w.z / CellSize));

    // the share of a hidden thing's points that a visible merged mesh has too (within a cell or so)
    static float Shown(Source s, HashSet<Vector3Int> pts)
    {
        int n = 0, hit = 0;
        foreach (var (mesh, toWorld) in s.parts)
            foreach (var v in mesh.vertices)
            {
                n++;
                var c = Cell(toWorld.MultiplyPoint3x4(v));
                bool near = false;
                for (int dx = -1; dx <= 1 && !near; dx++)
                    for (int dy = -1; dy <= 1 && !near; dy++)
                        for (int dz = -1; dz <= 1 && !near; dz++)
                            near = pts.Contains(new Vector3Int(c.x + dx, c.y + dy, c.z + dz));
                if (near) hit++;
            }
        return n == 0 ? 0f : (float)hit / n;
    }

    static Bounds TransformBounds(Bounds b, Matrix4x4 m)
    {
        var r = new Bounds(m.MultiplyPoint3x4(b.center), Vector3.zero);
        for (int i = 0; i < 8; i++)
            r.Encapsulate(m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
        return r;
    }

    // NPC vehicles and people, the scooter, pickups, UI: not street furniture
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
