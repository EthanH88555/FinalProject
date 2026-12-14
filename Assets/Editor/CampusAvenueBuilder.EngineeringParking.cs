using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 工學院停車場 and the big trees round it, after the Google Maps aerial of 工學院一館 (Reference/, screenshot of
/// 2026/12/13 23:14): a long car park in the crook of the L-shaped 工學院一館 (資工館), along its long wing, with rows of
/// bays on both sides of the aisle and parked cars, a row of big trees between it and the building, more along its far
/// side towards the lawn, and a wood of big trees north of the building's short wing, by the east road.
///
/// In engBuilding's frame (x across the east road, z along it), placed through its transform like the markings: the
/// building's long wing is x 12–87, z 309–333, its short wing x 84–105 up to z 378.5, the lawn round it is level with the
/// road (y 0) behind a 0.17 m pavement along the north road (z 302–305.5) and the east road (x 108.5–112). The car park
/// is a 0.18 m asphalt slab (its edges in kerb stone), reached from the west road's north end (where it turns into the
/// north road) by a drive over the pavement with a short ramp in the road. Bays 2.5 × 5.5 m in white boxes. The parked
/// cars copy the traffic cars' meshes (no traffic scripts), with a box collider each; the trees are Tree.prefab, the
/// wood's floor a dark leaf litter.
/// </summary>
public static partial class CampusAvenueBuilder
{
    const float LotDriveX0 = -4f, LotDriveX1 = 3f, LotDriveZ0 = 302f;   // the drive in
    const float LotX0 = -4f, LotX1 = 80f, LotZ0 = 341f, LotZ1 = 359f;    // the car park
    const float LotAisle0 = 346.5f, LotAisle1 = 353.5f;                  // the aisle between the rows
    const float LotTop = .18f, LotRamp = 1.4f;                           // slab height; the ramp in the road
    const float LotBay = 2.5f, LotLine = .1f;
    const float LotSouthBays0 = 14.5f, LotNorthBays0 = -3f;              // the rows' first bay lines (x)
    const int LotSouthBays = 26, LotNorthBays = 32;
    const float LotParked = .55f;                                        // share of the bays with a car in them

    static void EngineeringParking(Transform root)
    {
        var scene = EditorSceneManager.GetActiveScene();
        var eng = EngRoot(scene);
        var asphaltFilter = eng ? eng.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == EngAsphaltName) : null;
        if (!eng || !asphaltFilter)
        {
            Debug.LogWarning($"工學院停車場：場景裡找不到 {EngRootName}，保留原本的配置。");
            return;
        }
        var group = Child(root, "工學院停車場與樹林");
        var asphalt = asphaltFilter.GetComponent<MeshRenderer>().sharedMaterial;
        var kerb = LoadMaterial("Assets/Materials/Curb.mat");
        float baseY = eng.position.y;
        Vector3 W(float x, float z, float y) => eng.TransformPoint(new Vector3(x, y, z));
        var rng = new System.Random(3471);

        // ── the slab: the drive and the car park (one L-shaped top), kerb-stone edges, the ramp up from the road ──
        var slab = new Solid(2);
        void Top(float x0, float z0, float x1, float z1)
        {
            int a = slab.Add(W(x0, z0, LotTop), Vector3.up, new Vector2(x0, z0)), b = slab.Add(W(x1, z0, LotTop), Vector3.up, new Vector2(x1, z0)),
                c = slab.Add(W(x1, z1, LotTop), Vector3.up, new Vector2(x1, z1)), d = slab.Add(W(x0, z1, LotTop), Vector3.up, new Vector2(x0, z1));
            slab.Tri(0, a, b, c, Vector3.up);
            slab.Tri(0, a, c, d, Vector3.up);
        }
        Top(LotDriveX0, LotDriveZ0, LotDriveX1, LotZ0);
        Top(LotX0, LotZ0, LotX1, LotZ1);
        // the edges, going round (the drive's mouth at z 302 is open: the ramp)
        var outline = new[]
        {
            new Vector2(LotDriveX1, LotDriveZ0), new Vector2(LotDriveX1, LotZ0), new Vector2(LotX1, LotZ0),
            new Vector2(LotX1, LotZ1), new Vector2(LotX0, LotZ1), new Vector2(LotDriveX0, LotDriveZ0),
        };
        var middle = new Vector2((LotX0 + LotX1) / 2f, (LotZ0 + LotZ1) / 2f);
        for (int k = 0; k + 1 < outline.Length; k++)
        {
            Vector2 p = outline[k], q = outline[k + 1];
            var e = (q - p).normalized;
            var nl = new Vector2(e.y, -e.x);   // right of the way round = outside (the outline goes anticlockwise)
            var n3 = eng.TransformDirection(new Vector3(nl.x, 0f, nl.y));
            int a = slab.Add(W(p.x, p.y, 0f), n3), b = slab.Add(W(q.x, q.y, 0f), n3),
                c = slab.Add(W(q.x, q.y, LotTop), n3), d = slab.Add(W(p.x, p.y, LotTop), n3);
            slab.Tri(1, a, b, c, n3);
            slab.Tri(1, a, c, d, n3);
        }
        {
            // the ramp: from the road (z 302 − LotRamp) up to the slab at the pavement's edge
            float z0 = LotDriveZ0 - LotRamp, x0 = LotDriveX0, x1 = LotDriveX1;
            var up = eng.TransformDirection(new Vector3(0f, LotRamp, -LotTop)).normalized;
            int a = slab.Add(W(x0, z0, .005f), up, new Vector2(x0, z0)), b = slab.Add(W(x1, z0, .005f), up, new Vector2(x1, z0)),
                c = slab.Add(W(x1, LotDriveZ0, LotTop), up, new Vector2(x1, LotDriveZ0)), d = slab.Add(W(x0, LotDriveZ0, LotTop), up, new Vector2(x0, LotDriveZ0));
            slab.Tri(0, a, b, c, up);
            slab.Tri(0, a, c, d, up);
            foreach (float x in new[] { x0, x1 })
            {
                var side = eng.TransformDirection(new Vector3(x == x0 ? -1f : 1f, 0f, 0f));
                int p0 = slab.Add(W(x, z0, 0f), side), p1 = slab.Add(W(x, LotDriveZ0, 0f), side), p2 = slab.Add(W(x, LotDriveZ0, LotTop), side);
                slab.Tri(1, p0, p1, p2, side);
            }
        }
        SetMesh(group, "停車場", "EngineeringParkingLot", slab.ToMesh("EngineeringParkingLot"), new[] { asphalt, kerb }, collider: true);

        // ── the bays: white boxes, 2.5 m wide, from the aisle to the back ──
        var paint = new PM();
        float lineY = LotTop + .012f;
        void Line(float x0, float z0, float x1, float z1) =>
            paint.Poly(white, new List<Vector3> { W(x0, z0, lineY), W(x1, z0, lineY), W(x1, z1, lineY), W(x0, z1, lineY) });
        var bays = new List<(float x, float z, float dir)>();   // middle of each bay, the way into it (+1 = +z)
        foreach (var (x0, count, back, front, dir) in new[]
                 {
                     (LotSouthBays0, LotSouthBays, LotZ0 + .3f, LotAisle0, -1f),
                     (LotNorthBays0, LotNorthBays, LotZ1 - .3f, LotAisle1, 1f),
                 })
        {
            float z0 = Mathf.Min(back, front), z1 = Mathf.Max(back, front);
            for (int i = 0; i <= count; i++) Line(x0 + i * LotBay - LotLine / 2f, z0, x0 + i * LotBay + LotLine / 2f, z1);
            float xe = x0 + count * LotBay;
            Line(x0 - LotLine / 2f, back - LotLine / 2f, xe + LotLine / 2f, back + LotLine / 2f);
            Line(x0 - LotLine / 2f, front - LotLine / 2f, xe + LotLine / 2f, front + LotLine / 2f);
            for (int i = 0; i < count; i++) bays.Add((x0 + (i + .5f) * LotBay, (back + front) / 2f, dir));
        }
        var paintMesh = paint.ToMesh("EngineeringParkingLines", out var paintMats);
        SetMesh(group, "停車格", "EngineeringParkingLines", paintMesh, paintMats, collider: false)
            .GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

        // ── parked cars ──
        var carGroup = Child(group, "停放車輛");
        for (int i = carGroup.childCount - 1; i >= 0; i--) Object.DestroyImmediate(carGroup.GetChild(i).gameObject);
        var models = new[]
        {
            AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Traffic/Car_Sedan.prefab"),
            AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Traffic/Car_SUV.prefab"),
        };
        var paints = new (string name, Color color, float weight)[]
        {
            ("White", new Color(.9f, .9f, .88f), 3f), ("Silver", new Color(.6f, .62f, .64f), 3f), ("Black", new Color(.05f, .05f, .06f), 2f),
            ("Grey", new Color(.27f, .28f, .3f), 1.5f), ("Blue", new Color(.1f, .17f, .32f), 1f), ("Red", new Color(.5f, .06f, .06f), .6f),
            ("Champagne", new Color(.68f, .62f, .5f), .8f),
        };
        var paintMaterials = paints.Select(p => ParkedCarPaint(p.name, p.color)).ToArray();
        float weightSum = paints.Sum(p => p.weight);
        int parked = 0;
        foreach (var (x, z, dir) in bays)
        {
            if (rng.NextDouble() > LotParked) continue;
            if (models.Any(m => !m)) break;
            var model = models[rng.NextDouble() < .65 ? 0 : 1];
            double pick = rng.NextDouble() * weightSum;
            int paintIndex = 0;
            while (paintIndex + 1 < paints.Length && (pick -= paints[paintIndex].weight) > 0) paintIndex++;
            // nose in (towards the back of the bay), now and then backed in
            float face = rng.NextDouble() < .2 ? -dir : dir;
            var forward = eng.TransformDirection(new Vector3(R(rng, -.03f, .03f), 0f, face));
            ParkedCar(carGroup, $"車_{++parked:D2}", model, paintMaterials[paintIndex],
                      W(x + R(rng, -.12f, .12f), z + R(rng, -.15f, .15f), LotTop), Quaternion.LookRotation(forward));
        }

        // ── the trees ──
        var treeGroup = Child(group, "大樹");
        for (int i = treeGroup.childCount - 1; i >= 0; i--) Object.DestroyImmediate(treeGroup.GetChild(i).gameObject);
        var treePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TreePrefabPath) ?? throw new System.Exception("找不到 " + TreePrefabPath);
        int treeCount = 0;
        void Plant(string name, float x, float z, float scale)
        {
            var tree = (GameObject)PrefabUtility.InstantiatePrefab(treePrefab, treeGroup);
            tree.name = $"Tree_{name}_{++treeCount:D2}";
            tree.transform.SetPositionAndRotation(W(x, z, 0f), Quaternion.Euler(0f, R(rng, 0f, 360f), 0f));
            tree.transform.localScale = Vector3.one * scale;
        }
        // between the building's long wing and the car park, along the car park's far side, by the drive
        for (int i = 0; i < 8; i++) Plant("停車場", 16f + i * 9f + R(rng, -1f, 1f), 337f + R(rng, -.4f, .4f), R(rng, 1.2f, 1.45f));
        for (int i = 0; i < 8; i++) Plant("停車場", 2f + i * 10f + R(rng, -1.5f, 1.5f), 362.5f + R(rng, -.5f, .8f), R(rng, 1.3f, 1.6f));
        foreach (var (x, z) in new[] { (-10.5f, 318f), (-11f, 340f), (7.5f, 314f), (7.5f, 327f) })
            Plant("停車場", x + R(rng, -.5f, .5f), z + R(rng, -.5f, .5f), R(rng, 1.3f, 1.55f));
        // the wood north of the short wing, thinning out to the west
        var wood = new List<Vector2>();
        for (int row = 0; row < 8; row++)
            for (int col = 0; col < 6; col++)
            {
                float x = 54f + col * 9f + (row % 2) * 4.5f + R(rng, -2.2f, 2.2f), z = 388f + row * 9.2f + R(rng, -2.2f, 2.2f);
                if (x > 104f || (x < 72f && rng.NextDouble() < .3 + (72f - x) / 40f)) continue;
                wood.Add(new Vector2(x, z));
                Plant("樹林", x, z, R(rng, 1.5f, 2.2f));
            }
        // the wood's floor: dark leaf litter on the lawn under it (no collider)
        var litter = new Solid(1);
        {
            var centre = new Vector2(wood.Average(p => p.x), wood.Average(p => p.y));
            const int around = 40;
            var ring = new List<Vector2>();
            for (int k = 0; k < around; k++)
            {
                float ang = k * Mathf.PI * 2f / around;
                var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                float reach = wood.Max(p => Vector2.Dot(p - centre, dir)) + 5f + R(rng, -1f, 1.5f);
                var p = centre + dir * reach;
                ring.Add(new Vector2(Mathf.Clamp(p.x, 40f, 107.5f), Mathf.Clamp(p.y, 380f, 461.5f)));
            }
            int c = litter.Add(W(centre.x, centre.y, .015f), Vector3.up);
            int first = litter.v.Count;
            foreach (var p in ring) litter.Add(W(p.x, p.y, .015f), Vector3.up);
            for (int k = 0; k < around; k++) litter.Tri(0, c, first + k, first + (k + 1) % around, Vector3.up);
        }
        var litterMat = CampusMat("CampusGrove_LeafLitter", new Color(.2f, .2f, .1f));
        SetMesh(group, "樹林地面", "EngineeringWoodFloor", litter.ToMesh("EngineeringWoodFloor"), new[] { litterMat }, collider: false)
            .GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
    }

    // ───────────────────────── the pavements along 資工館 ─────────────────────────
    // After the Street View photos of 2026/12/13 23:52–23:54: along the building's two street sides a row of trees close
    // to the kerb (in square pits of soil) on the pavement, and car bays on the road along the kerb (white boxes 6 m
    // long, painted with the road's markings in EngineeringMarkings; the yellow kerb line stops along them). Each run
    // is the kerb line from a to b in engBuilding's frame and which way the pavement lies from it; the bays run from
    // bays0 towards bays1 and leave out the stretches in front of the building's doors, both given in the run's own
    // coordinate (z along the east road, x along the north road).
    sealed class CsieWalk
    {
        public Vector2 a, b, inward;
        public (float lo, float hi)[] doors;
        public (float lo, float hi)? loading;
        public float bays0, bays1, bayWidth;
        public bool AlongX => Mathf.Abs(b.x - a.x) > Mathf.Abs(b.y - a.y);
        public Vector2 At(float c) => AlongX ? new Vector2(c, a.y) : new Vector2(a.x, c);
    }
    static readonly CsieWalk[] CsieWalks =
    {
        // the east road's west pavement (kerb x 112, to x 108.5) along the short wing (z 309–378.5), its door z 328–352;
        // only the northern pair remains, leaving the entire approach from the junction to the front steps open
        new() { a = new(112f, 308f), b = new(112f, 378f), inward = new(-1f, 0f), doors = new[] { (328f, 352f) }, bays0 = 355f, bays1 = 367f, bayWidth = 2f },
        // the north road's north pavement (kerb z 302, to z 305.5) along the long wing (x 12–104), keep the stairs, crossing and
        // loading area clear. The bays 2.5 m wide from the east road's zebra to short of the car park's drive (x −4..3)
        new() { a = new(104f, 302f), b = new(8f, 302f), inward = new(0f, 1f), doors = new[] { (25f, 47f) }, loading = (DeliveryRules.LoadingStart, DeliveryRules.LoadingEnd), bays0 = 101f, bays1 = 7f, bayWidth = DeliveryRules.LoadingWidth },
    };
    const float WalkTop = .17f;                                          // the model's pavement height
    const float WalkTreeStep = 8f, WalkTreeIn = 1f, WalkPit = 1.2f;      // tree spacing; pit centre from the kerb; pit size
    const float CarBayLength = 6f;

    // the car bays along the 資工館 pavements as rows of whole bays: the kerb from p to q, the way to the road, the
    // bays' width, how many
    static List<(Vector2 p, Vector2 q, Vector2 road, float width, int count)> CsieCarBayRows()
    {
        var rows = new List<(Vector2 p, Vector2 q, Vector2 road, float width, int count)>();
        foreach (var w in CsieWalks)
        {
            float step = Mathf.Sign(w.bays1 - w.bays0) * CarBayLength;
            int n = Mathf.FloorToInt(Mathf.Abs(w.bays1 - w.bays0) / CarBayLength + .001f);
            int run = -1;
            for (int i = 0; i <= n; i++)
            {
                float c0 = w.bays0 + i * step, c1 = c0 + step;
                bool Overlap((float lo, float hi) d) => Mathf.Max(c0,c1) > d.lo && Mathf.Min(c0,c1) < d.hi;
                // Keep one car length clear on both sides of the yellow box.
                bool nearLoading = w.loading is { } zone && Overlap((zone.lo - CarBayLength, zone.hi + CarBayLength));
                bool ok = i < n && !w.doors.Any(Overlap) && !nearLoading;
                if (ok && run < 0) run = i;
                if (!ok && run >= 0)
                {
                    rows.Add((w.At(w.bays0 + run * step), w.At(w.bays0 + i * step), -w.inward, w.bayWidth, i - run));
                    run = -1;
                }
            }
        }
        return rows;
    }

    static void CsieSidewalks(Transform root)
    {
        var eng = EngRoot(EditorSceneManager.GetActiveScene());
        if (!eng)
        {
            Debug.LogWarning($"資工館人行道：場景裡找不到 {EngRootName}，保留原本的配置。");
            return;
        }
        var group = Child(root, "資工館人行道");
        var treeGroup = Child(group, "行道樹");
        for (int i = treeGroup.childCount - 1; i >= 0; i--) Object.DestroyImmediate(treeGroup.GetChild(i).gameObject);
        var treePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TreePrefabPath) ?? throw new System.Exception("找不到 " + TreePrefabPath);
        var soil = CampusMat("CampusTreePit_Soil", new Color(.16f, .12f, .08f));
        var rim = LoadMaterial("Assets/Materials/Curb.mat");
        var rng = new System.Random(5203);
        var pm = new PM();
        Vector3 W(Vector2 p, float y) => eng.TransformPoint(new Vector3(p.x, y, p.y));
        int treeCount = 0;

        foreach (var w in CsieWalks)
        {
            var dir = (w.b - w.a).normalized;
            float len = Vector2.Distance(w.a, w.b);
            Vector2 P(float s, float t) => w.a + dir * s + w.inward * t;         // s along the kerb, t into the pavement
            void Box(Material m, float y, float s0, float s1, float t0, float t1) =>
                pm.Poly(m, new[] { P(s0, t0), P(s1, t0), P(s1, t1), P(s0, t1) }.Select(p => W(p, y)).ToList());

            // trees, the first and last 3 m in from the run's ends, in pits with a kerb-stone frame a little proud of the soil
            for (float s = 3f; s <= len - 3f + .01f; s += WalkTreeStep)
            {
                float h = WalkPit / 2f;
                const float f = .07f;
                Box(soil, WalkTop + .006f, s - h, s + h, WalkTreeIn - h, WalkTreeIn + h);
                Box(rim, WalkTop + .009f, s - h - f, s + h + f, WalkTreeIn - h - f, WalkTreeIn - h);
                Box(rim, WalkTop + .009f, s - h - f, s + h + f, WalkTreeIn + h, WalkTreeIn + h + f);
                Box(rim, WalkTop + .009f, s - h - f, s - h, WalkTreeIn - h, WalkTreeIn + h);
                Box(rim, WalkTop + .009f, s + h, s + h + f, WalkTreeIn - h, WalkTreeIn + h);

                var tree = (GameObject)PrefabUtility.InstantiatePrefab(treePrefab, treeGroup);
                tree.name = $"Tree_人行道_{++treeCount:D2}";
                var at = P(s + R(rng, -.15f, .15f), WalkTreeIn + R(rng, -.1f, .1f));
                tree.transform.SetPositionAndRotation(W(at, WalkTop), Quaternion.Euler(0f, R(rng, 0f, 360f), 0f));
                tree.transform.localScale = Vector3.one * R(rng, .85f, 1.1f);
            }
        }

        BuildingWalks(root, eng);

        var mesh = pm.ToMesh("CsieSidewalkMarks", out var materials);
        SetMesh(group, "樹穴", "CsieSidewalkMarks", mesh, materials, collider: false)
            .GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
    }

    // a traffic car's paint in another colour (Assets/Materials/Campus, made once from Traffic_Paint_White)
    static Material ParkedCarPaint(string name, Color color)
    {
        string path = $"Assets/Materials/Campus/ParkedCar_Paint_{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat) return mat;
        mat = new Material(LoadMaterial("Assets/Materials/Traffic/Traffic_Paint_White.mat")) { name = "ParkedCar_Paint_" + name };
        mat.SetColor("_BaseColor", color);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    // A parked car: the traffic car's body and wheels (both levels of detail, its LODGroup), the lights left out, its
    // box collider; no traffic scripts or rigidbody.
    static void ParkedCar(Transform parent, string name, GameObject model, Material paint, Vector3 position, Quaternion rotation)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(position, rotation);
        go.isStatic = true;
        var src = model.transform;
        var copies = new Dictionary<Renderer, Renderer>();
        foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (r.name.StartsWith("Brake") || r.name.StartsWith("Blink")) continue;
            var part = new GameObject(r.name);
            part.transform.SetParent(go.transform, false);
            var m = src.worldToLocalMatrix * r.transform.localToWorldMatrix;
            part.transform.localPosition = m.GetColumn(3);
            part.transform.localRotation = m.rotation;
            part.transform.localScale = m.lossyScale;
            part.AddComponent<MeshFilter>().sharedMesh = r.GetComponent<MeshFilter>().sharedMesh;
            var copy = part.AddComponent<MeshRenderer>();
            copy.sharedMaterials = r.sharedMaterials.Select(x => x && x.name.StartsWith("Traffic_Paint") ? paint : x).ToArray();
            part.isStatic = true;
            copies[r] = copy;
        }
        var lods = model.GetComponent<LODGroup>();
        if (lods)
        {
            var group = go.AddComponent<LODGroup>();
            group.SetLODs(lods.GetLODs().Select(l => new LOD(l.screenRelativeTransitionHeight,
                l.renderers.Where(x => x && copies.ContainsKey(x)).Select(x => copies[x]).ToArray())).ToArray());
            group.RecalculateBounds();
        }
        var box = model.GetComponent<BoxCollider>();
        if (box)
        {
            var collider = go.AddComponent<BoxCollider>();
            collider.center = box.center;
            collider.size = box.size;
        }
    }
}
