using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Two longitudinal planted tree medians along the red-brick pedestrian avenue between the College of
/// Liberal Arts (west) and the College of Social Sciences (east), matching the 2026/12/20 Apple Maps aerial
/// and Google Maps drone photos:
/// - Central red-brick promenade (|b| <= 4.0 m, 8 m clear width)
/// - Two 2.4 m wide planted curb medians centered at b = +/-5.2 m (|b| = 4.0..6.4 m)
/// - Outer red-brick lanes (|b| = 6.4..11.5 m, ~5.1 m each side)
/// - Three segments along the avenue: south of the main entrances (a 365.5..394.5), between the main
///   entrances and the Liberal Arts courtyard gate (a 404.5..443.5), and north to the Liberal Arts north
///   edge (a 453.5..484.5), leaving wide 10 m transverse walkways aligned with the building entrances.
/// </summary>
public static partial class CampusAvenueBuilder
{
    const float NorthMedCenterB = 5.2f;       // |b| of each median's centerline
    const float NorthMedHalfW = 1.2f;         // half-width (2.4 m wide total)
    const float NorthMedRim = 0.16f;          // gray concrete curb rim width
    const float NorthMedFootY = 0.04f;        // top of CampusCrossroadBrickPaving
    const float NorthMedHeight = 0.22f;       // curb height above the red brick
    const float NorthMedSoilDrop = 0.03f;     // soil inset below curb top
    const float NorthMedBlockH = 1.0f;        // invisible 1 m collision block so bikes/players don't clip shrubs
    const float NorthMedTreeEvery = 8.0f;
    const float NorthMedTreeEnd = 2.8f;

    static readonly (float a0, float a1)[] NorthMedRuns =
    {
        (365.5f, 394.5f),   // south of main entrances (after bollards at a 360.6)
        (404.5f, 443.5f),   // north half of SocSci & south colonnade of Liberal Arts
        (453.5f, 484.5f),   // north colonnade & NE tower of Liberal Arts
    };

    static readonly BedStyle NorthMedShrubStyle = new()
    {
        height = .68f,
        cards = 18f,        // lush cover while staying light for WebGL
        cardSize = .46f,
        flowers = 0f,
        lumps = .45f,
    };

    static List<Vector2> StadiumOutline(Vector2 centre, Vector2 dir, float half, float r)
    {
        const int arc = 12;
        var n = new Vector2(-dir.y, dir.x);
        float straight = Mathf.Max(0f, half - r);
        Vector2 endA = centre - dir * straight, endB = centre + dir * straight;
        var pts = new List<Vector2>(2 * (arc + 1));
        for (int k = 0; k <= arc; k++)
        {
            float t = Mathf.PI * .5f + Mathf.PI * k / arc;
            pts.Add(endA + (dir * Mathf.Cos(t) + n * Mathf.Sin(t)) * r);
        }
        for (int k = 0; k <= arc; k++)
        {
            float t = -Mathf.PI * .5f + Mathf.PI * k / arc;
            pts.Add(endB + (dir * Mathf.Cos(t) + n * Mathf.Sin(t)) * r);
        }
        return pts;
    }

    static void NorthAvenueIslands(Transform parent)
    {
        var group = Child(parent, "文社院中央分隔島");
        var kerb = LoadMaterial("Assets/Materials/Curb.mat");
        var soil = LoadMaterial("Assets/Materials/Campus/CampusBed_Soil.mat");
        var isles = new Solid(2);
        var shrubs = new Solid(4);
        var rng = new System.Random(4819);
        var plantRng = new System.Random(4820);
        var trees = new List<(Vector3 p, float yaw, float scale)>();
        var blocks = new List<(Vector2 c, Vector2 d, float half, float r)>();

        float top = NorthMedFootY + NorthMedHeight;
        float soilY = top - NorthMedSoilDrop;

        foreach (int side in new[] { -1, 1 })
        {
            float b = PavingCenter + side * NorthMedCenterB;
            foreach (var (a0, a1) in NorthMedRuns)
            {
                Vector2 w0 = World(a0, b), w1 = World(a1, b);
                Vector2 centre = (w0 + w1) * .5f;
                Vector2 dir = (w1 - w0).normalized;
                float half = (a1 - a0) * .5f;
                var n = new Vector2(-dir.y, dir.x);

                var outer = StadiumOutline(centre, dir, half, NorthMedHalfW);
                var inner = StadiumOutline(centre, dir, half - NorthMedRim, NorthMedHalfW - NorthMedRim);
                for (int k = 0; k < outer.Count; k++)
                {
                    int k1 = (k + 1) % outer.Count;
                    EngWall(isles, 0, outer[k], outer[k1], NorthMedFootY, top, centre, true);
                    EngQuad(isles, 0, outer[k], outer[k1], inner[k1], inner[k], top);
                    EngWall(isles, 0, inner[k], inner[k1], soilY, top, centre, false);
                }

                int ci = isles.Add(new Vector3(centre.x, soilY, centre.y), Vector3.up);
                int first = isles.v.Count;
                foreach (var p in inner) isles.Add(new Vector3(p.x, soilY, p.y), Vector3.up);
                for (int k = 0; k < inner.Count; k++)
                    isles.Tri(1, ci, first + k, first + (k + 1) % inner.Count, Vector3.up);

                PlantBed(shrubs, centre, dir, half - NorthMedRim, NorthMedHalfW - NorthMedRim,
                         soilY, NorthMedShrubStyle, plantRng);

                float usable = 2f * (half - NorthMedTreeEnd);
                int count = Mathf.Max(1, Mathf.RoundToInt(usable / NorthMedTreeEvery) + 1);
                for (int i = 0; i < count; i++)
                {
                    float u = count == 1 ? 0f : -half + NorthMedTreeEnd + usable * i / (count - 1) + R(rng, -.35f, .35f);
                    var p = centre + dir * u + n * R(rng, -.12f, .12f);
                    trees.Add((new Vector3(p.x, soilY, p.y), R(rng, 0f, 360f), R(rng, .95f, 1.2f)));
                }

                blocks.Add((centre, dir, half, NorthMedHalfW));
            }
        }

        SetMesh(group, "分隔島", "NorthAvenueMedians", isles.ToMesh("NorthAvenueMedians"),
                new[] { kerb, soil }, collider: true);
        var shrubGo = SetMesh(group, "植栽", "NorthAvenueMedianShrubs", shrubs.ToMesh("NorthAvenueMedianShrubs"),
                              BedMaterials(), collider: false);
        shrubGo.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

        var blockGroup = Child(group, "植栽碰撞");
        for (int i = blockGroup.childCount - 1; i >= 0; i--) Object.DestroyImmediate(blockGroup.GetChild(i).gameObject);
        for (int i = 0; i < blocks.Count; i++)
        {
            var bl = blocks[i];
            var go = new GameObject($"碰撞_{i + 1:D2}");
            go.transform.SetParent(blockGroup, false);
            go.transform.SetPositionAndRotation(new Vector3(bl.c.x, NorthMedFootY, bl.c.y),
                                                Quaternion.LookRotation(new Vector3(bl.d.x, 0f, bl.d.y)));
            go.isStatic = true;
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, NorthMedBlockH * .5f, 0f);
            box.size = new Vector3(2f * bl.r, NorthMedBlockH, 2f * (bl.half - bl.r));
            foreach (float z in new[] { bl.half - bl.r, -(bl.half - bl.r) })
            {
                var end = go.AddComponent<CapsuleCollider>();
                end.direction = 1;
                end.radius = bl.r;
                end.height = 2f * bl.r + NorthMedBlockH;
                end.center = new Vector3(0f, NorthMedBlockH * .5f, z);
            }
        }

        var treeGroup = Child(group, "行道樹");
        for (int i = treeGroup.childCount - 1; i >= 0; i--) Object.DestroyImmediate(treeGroup.GetChild(i).gameObject);
        var treePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TreePrefabPath)
                         ?? throw new System.Exception("找不到 " + TreePrefabPath);
        for (int i = 0; i < trees.Count; i++)
        {
            var tree = (GameObject)PrefabUtility.InstantiatePrefab(treePrefab, treeGroup);
            tree.name = $"Tree_文社院分隔島_{i + 1:D2}";
            tree.transform.SetPositionAndRotation(trees[i].p, Quaternion.Euler(0f, trees[i].yaw, 0f));
            tree.transform.localScale = Vector3.one * trees[i].scale;
        }
    }
}
