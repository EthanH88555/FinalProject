using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The planted strips along the engineering area's roads (Ting's engBuilding model, east of the campus crossroad),
/// after the 2025/8 Street View photo of the road between 工學院一館 and 工學院二館 (screenshots of 2026/12/13 04:11
/// and 04:21): a low grey concrete kerb packed with dense green shrubs, and a row of tall trees along the middle that
/// shade the road.
///
/// The kerbs' ends are painted in yellow and black bands with a black diamond marker (nine yellow reflectors) on a post
/// at each tip, and the bed holds dense green shrubs (PlantBed), after the 2010 Street View photos of the campus roads
/// (2026/12/13 23:07–23:15); a yellow line round each strip is painted with the road's markings (EngineeringMarkings).
///
/// The strips keep the model's own footprints (its 圓柱體 kerbs: 2 m wide, 42 or 62 m long with round ends, in pairs
/// 11 m apart either side of the 9 m road), read from the scene's engBuilding every time, so they follow the model if
/// it moves. The model's strips themselves (every 圓柱體: kerbs and soil tops) are switched off in the scene, not
/// deleted. Kerbs have a collider, so do the trees' trunks (Tree.prefab); over each bed an invisible 1 m block (its
/// outline: a box and two upright capsules) keeps the bike out of the shrubs.
/// </summary>
public static partial class CampusAvenueBuilder
{
    const string EngRootName = "engBuilding", EngStripPrefix = "圓柱體";
    const float EngRim = .15f, EngSoilDrop = .03f;           // the kerb top's width; the soil this far below it
        const float EngBlockH = 1f;                               // the invisible block over each bed
    const float EngTreeEvery = 8.5f, EngTreeEnd = 2.6f;       // trees: about this far apart, the end ones this far from a tip
    const string TreePrefabPath = "Assets/Prefabs/Tree.prefab";

    // one of the model's strips: centre and direction along it (world xz), half its length, its radius (half width),
    // its foot and height, and whether it is on the road east of the buildings (along the model's z) or the one south
    struct EngStrip { public Vector2 c, d; public float half, r, y0, h; public bool east; }

    static Transform EngRoot(UnityEngine.SceneManagement.Scene scene) =>
        scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).FirstOrDefault(t => t.name == EngRootName);

    // the model's kerbs (the 圓柱體 that stand up; the flat ones are their soil tops), measured from their meshes
    static List<EngStrip> EngStrips(Transform eng)
    {
        var strips = new List<EngStrip>();
        var forward = new Vector2(eng.forward.x, eng.forward.z).normalized;
        foreach (var mf in eng.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mf.name.StartsWith(EngStripPrefix) || !mf.sharedMesh) continue;
            var v = mf.sharedMesh.vertices.Select(p => mf.transform.TransformPoint(p)).ToArray();
            float y0 = v.Min(p => p.y), y1 = v.Max(p => p.y);
            if (y1 - y0 < .12f) continue;
            var m = new Vector2(v.Average(p => p.x), v.Average(p => p.z));
            float sxx = 0f, szz = 0f, sxz = 0f;
            foreach (var p in v) { float dx = p.x - m.x, dz = p.z - m.y; sxx += dx * dx; szz += dz * dz; sxz += dx * dz; }
            float angle = .5f * Mathf.Atan2(2f * sxz, sxx - szz);
            var d = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            var n = new Vector2(-d.y, d.x);
            float l0 = v.Min(p => Vector2.Dot(new Vector2(p.x, p.z) - m, d)), l1 = v.Max(p => Vector2.Dot(new Vector2(p.x, p.z) - m, d));
            float w0 = v.Min(p => Vector2.Dot(new Vector2(p.x, p.z) - m, n)), w1 = v.Max(p => Vector2.Dot(new Vector2(p.x, p.z) - m, n));
            strips.Add(new EngStrip
            {
                c = m + d * (l0 + l1) / 2f + n * (w0 + w1) / 2f, d = d, half = (l1 - l0) / 2f, r = (w1 - w0) / 2f,
                y0 = y0, h = y1 - y0, east = Mathf.Abs(Vector2.Dot(d, forward)) > .9f,
            });
        }
        // Keep the inner kerb at its surveyed position. Give the outer 0.7 m
        // to the cycle track without disturbing building entrances or parking.
        for (int i=0; i<strips.Count; i++)
        {
            var strip=strips[i];
            var road=strip.east ? EngEast : EngSouth;
            var local=eng.InverseTransformPoint(new Vector3(strip.c.x,0,strip.c.y));
            float side=Mathf.Sign(Vector2.Dot(new Vector2(local.x,local.z)-road.o,road.N));
            var n=eng.TransformDirection(new Vector3(road.N.x,0,road.N.y));
            strip.c-=side*.35f*new Vector2(n.x,n.z);
            strip.r-=.35f;
            strips[i]=strip;
        }
        // the same order every time (the shrubs' and trees' random numbers follow it)
        return strips.OrderBy(s => s.east ? 0 : 1).ThenBy(s => Mathf.Round(s.c.x * 10f)).ThenBy(s => Mathf.Round(s.c.y * 10f)).ToList();
    }

    // the strip's outline at radius r round the same two end centres, going round (world xz); the same number of
    // points for any r, so the kerb's outer and inner rings line up. Points on the straight sides where the painted
    // bands at the ends meet (every IsleBand from a tip, IsleBands of them), so the bands end there.
    static List<Vector2> EngOutline(EngStrip s, float r)
    {
        const int arc = 12;
        var n = new Vector2(-s.d.y, s.d.x);
        Vector2 a = s.c - s.d * (s.half - s.r), b = s.c + s.d * (s.half - s.r);
        var edges = Enumerable.Range(1, IsleBands).Select(k => s.half - k * IsleBand).Where(u => u < s.half - s.r - .01f && u > 0f).ToList();
        var pts = new List<Vector2>();
        for (int k = 0; k <= arc; k++)
        {
            float t = Mathf.PI / 2f + Mathf.PI * k / arc;     // round the a end: +n side → tip → −n side
            pts.Add(a + (s.d * Mathf.Cos(t) + n * Mathf.Sin(t)) * r);
        }
        foreach (float u in edges) pts.Add(s.c - s.d * u - n * r);
        foreach (float u in Enumerable.Reverse(edges)) pts.Add(s.c + s.d * u - n * r);
        for (int k = 0; k <= arc; k++)
        {
            float t = -Mathf.PI / 2f + Mathf.PI * k / arc;    // round the b end: −n side → tip → +n side
            pts.Add(b + (s.d * Mathf.Cos(t) + n * Mathf.Sin(t)) * r);
        }
        foreach (float u in edges) pts.Add(s.c + s.d * u + n * r);
        foreach (float u in Enumerable.Reverse(edges)) pts.Add(s.c - s.d * u + n * r);
        return pts;
    }

    static void EngineeringIslands(Transform root)
    {
        var scene = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
        var eng = EngRoot(scene);
        var strips = eng ? EngStrips(eng) : new List<EngStrip>();
        if (strips.Count == 0)
        {
            Debug.LogWarning($"工學院分隔島：場景裡找不到 {EngRootName} 的 {EngStripPrefix} 分隔島，保留原本的配置。");
            return;
        }
        var group = Child(root, "工學院分隔島");
        var kerb = LoadMaterial("Assets/Materials/Curb.mat");
        var soil = LoadMaterial("Assets/Materials/Campus/CampusBed_Soil.mat");
        var isles = new Solid(4);                             // kerb, soil, the ends' yellow and black bands
        var shrubs = new[] { new Solid(4), new Solid(4) };   // the east road's, the south road's (BedMaterials)
        var rng = new System.Random(4211);
        var plantRng = new System.Random(4212);               // the planting's own, so it doesn't move the trees
        var trees = new List<(Vector3 p, float yaw, float scale)>();
        var marks = new List<(Vector3 p, Vector2 d)>();

        foreach (var s in strips)
        {
            var outer = EngOutline(s, s.r);
            var inner = EngOutline(s, s.r - EngRim);
            float top = s.y0 + s.h, soilY = top - EngSoilDrop;
            for (int k = 0; k < outer.Count; k++)
            {
                int k1 = (k + 1) % outer.Count;
                // yellow and black bands, 0.5 m each from the tip, on the kerb's side and top near each end (as the
                // crossroad arms' islands, after the 2010 photos)
                float along = Mathf.Abs(Vector2.Dot((outer[k] + outer[k1]) / 2f - s.c, s.d));
                float tipDist = s.half - along;
                int sub = tipDist < IsleBand * IsleBands ? ((int)(tipDist / IsleBand) % 2 == 0 ? 2 : 3) : 0;
                EngWall(isles, sub, outer[k], outer[k1], s.y0, top, s.c, true);
                EngQuad(isles, sub, outer[k], outer[k1], inner[k1], inner[k], top);
                EngWall(isles, 0, inner[k], inner[k1], soilY, top, s.c, false);
            }
            foreach (float sign in new[] { -1f, 1f })
                marks.Add((new Vector3(s.c.x + s.d.x * sign * (s.half - .55f), top, s.c.y + s.d.y * sign * (s.half - .55f)), s.d));
            int centre = isles.Add(new Vector3(s.c.x, soilY, s.c.y), Vector3.up);
            int first = isles.v.Count;
            foreach (var p in inner) isles.Add(new Vector3(p.x, soilY, p.y), Vector3.up);
            for (int k = 0; k < inner.Count; k++) isles.Tri(1, centre, first + k, first + (k + 1) % inner.Count, Vector3.up);

            // the bed: dense green shrubs from kerb to kerb, taller in places (PlantBed, no flowers), as the photo
            PlantBed(shrubs[s.east ? 0 : 1], s.c, s.d, s.half - EngRim, s.r - EngRim, soilY, ShrubBed, plantRng);
            var n = new Vector2(-s.d.y, s.d.x);

            // a row of trees along the middle
            float usable = 2f * (s.half - EngTreeEnd);
            int count = Mathf.Max(1, Mathf.RoundToInt(usable / EngTreeEvery) + 1);
            for (int i = 0; i < count; i++)
            {
                float u = count == 1 ? 0f : -s.half + EngTreeEnd + usable * i / (count - 1) + R(rng, -.4f, .4f);
                var p = s.c + s.d * u + n * R(rng, -.08f, .08f);
                trees.Add((new Vector3(p.x, soilY, p.y), R(rng, 0f, 360f), R(rng, 1f, 1.3f)));
            }
        }

        SetMesh(group, "分隔島", "EngineeringIslands", isles.ToMesh("EngineeringIslands"),
                new[] { kerb, soil, RefugeIsland.Yellow(), RefugeIsland.Black() }, collider: true);
        SetMesh(group, "植栽_東側道路", "EngineeringShrubs_E", shrubs[0].ToMesh("EngineeringShrubs_E"), BedMaterials(), collider: false);
        SetMesh(group, "植栽_南側道路", "EngineeringShrubs_S", shrubs[1].ToMesh("EngineeringShrubs_S"), BedMaterials(), collider: false);

        // the diamond marker 0.55 m in from every tip, facing along the road (inside the bed's block, so no collider)
        var markerGroup = Child(group, "警示標記");
        for (int i = markerGroup.childCount - 1; i >= 0; i--) Object.DestroyImmediate(markerGroup.GetChild(i).gameObject);
        var markerMesh = StoreMesh("CampusArmIslandMarker", MarkerMesh());
        var markerMats = MarkerMaterials();
        for (int i = 0; i < marks.Count; i++)
        {
            var go = new GameObject($"警示標記_{i + 1:D2}");
            go.transform.SetParent(markerGroup, false);
            go.transform.SetPositionAndRotation(marks[i].p, Quaternion.LookRotation(new Vector3(marks[i].d.x, 0f, marks[i].d.y)));
            go.AddComponent<MeshFilter>().sharedMesh = markerMesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = markerMats;
            go.isStatic = true;
        }

        // a 1 m block over each bed (a box along it, an upright capsule round each end: the bed's own outline), so the
        // bike can't jump the 0.2 m kerb and ride through the shrubs (as the 大學路 planting beds)
        var blockGroup = Child(group, "植栽碰撞");
        for (int i = blockGroup.childCount - 1; i >= 0; i--) Object.DestroyImmediate(blockGroup.GetChild(i).gameObject);
        for (int i = 0; i < strips.Count; i++)
        {
            var s = strips[i];
            var block = new GameObject($"碰撞_{i + 1:D2}");
            block.transform.SetParent(blockGroup, false);
            block.transform.SetPositionAndRotation(new Vector3(s.c.x, s.y0, s.c.y), Quaternion.LookRotation(new Vector3(s.d.x, 0f, s.d.y)));
            block.isStatic = true;
            var box = block.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, EngBlockH / 2f, 0f);
            box.size = new Vector3(2f * s.r, EngBlockH, 2f * (s.half - s.r));
            foreach (float z in new[] { s.half - s.r, -(s.half - s.r) })
            {
                var end = block.AddComponent<CapsuleCollider>();
                end.direction = 1;
                end.radius = s.r;
                end.height = 2f * s.r + EngBlockH;   // upright sides from the ground to 1 m, round caps beyond
                end.center = new Vector3(0f, EngBlockH / 2f, z);
            }
        }

        // the trees: made again every time (Tree.prefab, so they follow its updates)
        var treeGroup = Child(group, "行道樹");
        for (int i = treeGroup.childCount - 1; i >= 0; i--) Object.DestroyImmediate(treeGroup.GetChild(i).gameObject);
        var treePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TreePrefabPath) ?? throw new System.Exception("找不到 " + TreePrefabPath);
        for (int i = 0; i < trees.Count; i++)
        {
            var tree = (GameObject)PrefabUtility.InstantiatePrefab(treePrefab, treeGroup);
            tree.name = $"行道樹_{i + 1:D3}";
            tree.transform.SetPositionAndRotation(trees[i].p, Quaternion.Euler(0f, trees[i].yaw, 0f));
            tree.transform.localScale = Vector3.one * trees[i].scale;
        }
    }

    // an upright face from a to b (world xz), y0 to y1, facing away from (or, inward = false, towards) the strip's centre
    static void EngWall(Solid m, int sub, Vector2 a, Vector2 b, float y0, float y1, Vector2 centre, bool outward)
    {
        var e = b - a;
        var nrm = new Vector2(e.y, -e.x).normalized;
        if ((Vector2.Dot(nrm, (a + b) / 2f - centre) > 0f) != outward) nrm = -nrm;
        var n3 = new Vector3(nrm.x, 0f, nrm.y);
        int p0 = m.Add(new Vector3(a.x, y0, a.y), n3), p1 = m.Add(new Vector3(b.x, y0, b.y), n3),
            p2 = m.Add(new Vector3(b.x, y1, b.y), n3), p3 = m.Add(new Vector3(a.x, y1, a.y), n3);
        m.Tri(sub, p0, p1, p2, n3);
        m.Tri(sub, p0, p2, p3, n3);
    }

    // a flat quad at height y, facing up
    static void EngQuad(Solid m, int sub, Vector2 a, Vector2 b, Vector2 c, Vector2 d, float y)
    {
        int p0 = m.Add(new Vector3(a.x, y, a.y), Vector3.up), p1 = m.Add(new Vector3(b.x, y, b.y), Vector3.up),
            p2 = m.Add(new Vector3(c.x, y, c.y), Vector3.up), p3 = m.Add(new Vector3(d.x, y, d.y), Vector3.up);
        m.Tri(sub, p0, p1, p2, Vector3.up);
        m.Tri(sub, p0, p2, p3, Vector3.up);
    }

    // the model's own strips (every 圓柱體 under engBuilding: kerbs and soil tops) switched off; kept in the scene
    static int SwitchOffEngineeringStrips(UnityEngine.SceneManagement.Scene scene)
    {
        var eng = EngRoot(scene);
        if (!eng) return 0;
        int n = 0;
        foreach (var t in eng.GetComponentsInChildren<Transform>(true))
        {
            if (!t.name.StartsWith(EngStripPrefix) || !t.gameObject.activeSelf) continue;
            Undo.RecordObject(t.gameObject, "重做工學院分隔島");
            t.gameObject.SetActive(false);
            n++;
        }
        return n;
    }
}
