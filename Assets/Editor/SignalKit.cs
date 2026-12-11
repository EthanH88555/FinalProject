using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Traffic signals and street lights in the style of the street view photos of 神農路 (Google, 2024/2):
/// light grey galvanised poles that taper towards the top (no striped sleeve: taken off 2026/12/8, 小組決定); arms that
/// leave the pole top going up and bend round into a nearly level arm (a kerbside pole bends into one long arm, a median
/// pole splits into a long and a short arm like a T with round shoulders); horizontal three-light heads (red on the
/// driver's left), each light under its own short visor; a kerbside head shows its lights on both faces. Pedestrian heads show a red
/// standing figure over a green walking one. Every lens and figure joins the junction's TrafficLightController.
/// Generated meshes (tubes, visors, figures) are kept in Assets/Road/Meshes/Signal_Meshes.asset.
/// Used by ShennongRoadBuilder (junctions B, C, S and the 大學路口); Tools → 神農路 → 重建紅綠燈與路燈（街景樣式）.
/// </summary>
public static class SignalKit
{
    const string MeshAsset = "Assets/Road/Meshes/Signal_Meshes.asset";
    public const float ArmRoot = 5.5f;         // top of a signal pole, where its arms leave it
    const float BendX = .75f, BendY = .75f;    // an arm's bend: from going straight up to level
    const float Rise = .1f;                    // the level part still rises this much over 6 m
    const float PoleR0 = .13f, PoleR1 = .085f, ArmR0 = .075f, ArmR1 = .05f;
    const float Hang = .12f, HeadH = .4f;
    // a head: 30 cm class lights (lens 0.28 m) 0.37 m apart in a 1.14 × 0.4 m housing; the visors (0.32 m across) keep apart
    const float HeadW = 1.14f, HeadD = .22f, LensD = .28f, LensStep = .37f;

    public sealed class Ctx
    {
        public TrafficLightController ctrl;
        public SerializedObject so;
        public Material grey, housing, red, white, yellow, black, redOff, yellowOff, greenOff;
        public Mesh cylinder, cube;
    }

    static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();

    /// <summary>Removes all generated meshes: the next parts are made afresh (everything using them is to be rebuilt).</summary>
    public static void ResetMeshes()
    {
        meshes.Clear();
        AssetDatabase.DeleteAsset(MeshAsset);
    }

    /// <summary>Starts on a controller (null: no lights, only parts): empties its head lists (the caller removes the old heads).</summary>
    public static Ctx Begin(TrafficLightController ctrl)
    {
        var c = new Ctx { ctrl = ctrl };
        c.grey = Mat("SignalPoleGrey", new Color(.6f, .62f, .64f), .42f, .5f);
        c.housing = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/SignalHousing.mat");
        c.red = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/SignalPoleRed.mat");
        c.white = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/LineWhite.mat");
        c.yellow = Mat("HazardYellow", new Color(.93f, .72f, .08f), .35f, 0f);
        c.black = Mat("HazardBlack", new Color(.06f, .06f, .06f), .3f, 0f);
        c.cylinder = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
        c.cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        if (meshes.Count == 0)
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(MeshAsset))
                if (o is Mesh m) meshes[m.name] = m;
        if (!ctrl) return c;
        c.so = new SerializedObject(ctrl);
        foreach (var g in new[] { "mainRoad", "crossStreet" })
            foreach (var f in new[] { "red", "yellow", "green" }) c.so.FindProperty($"{g}.{f}").ClearArray();
        foreach (var g in new[] { "pedWithMain", "pedWithCross" })
            foreach (var f in new[] { "stop", "walk" }) c.so.FindProperty($"{g}.{f}").ClearArray();
        c.redOff = c.so.FindProperty("redOff").objectReferenceValue as Material;
        c.yellowOff = c.so.FindProperty("yellowOff").objectReferenceValue as Material;
        c.greenOff = c.so.FindProperty("greenOff").objectReferenceValue as Material;
        return c;
    }

    public static void End(Ctx c)
    {
        c.so?.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();
    }

    public static Material Mat(string name, Color col, float smooth, float metal)
    {
        string path = $"Assets/Materials/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            m.SetColor("_BaseColor", col);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            AssetDatabase.CreateAsset(m, path);
        }
        return m;
    }

    // ───────────── signal poles and arms ─────────────

    /// <summary>A signal pole standing at pos (parent's frame); arms go on with Arm.</summary>
    public static Transform Pole(Ctx c, Transform parent, string name, Vector3 pos)
    {
        var g = new GameObject(name).transform;
        g.SetParent(parent, false);
        g.localPosition = pos;
        var pole = Part(c, g, "Pole", Shaft(ArmRoot, PoleR0, PoleR1), c.grey, Vector3.zero, Quaternion.identity, Vector3.one);
        Collider(pole, PoleR0 + .02f, ArmRoot);   // the player bumps into it
        return g;
    }

    /// <summary>A short pole for pedestrian heads only (3.2 m), standing at pos (parent's frame).</summary>
    public static Transform PedPole(Ctx c, Transform parent, string name, Vector3 pos)
    {
        var g = new GameObject(name).transform;
        g.SetParent(parent, false);
        g.localPosition = pos;
        var pole = Part(c, g, "Pole", Shaft(3.2f, PoleR0 * .8f, PoleR1), c.grey, Vector3.zero, Quaternion.identity, Vector3.one);
        Collider(pole, PoleR0 * .8f + .02f, 3.2f);
        return g;
    }

    /// <summary>An arm leaving the top of the pole, bending out along dir (horizontal, the pole's frame) to `length`.</summary>
    public static void Arm(Ctx c, Transform pole, string name, Vector3 dir, float length)
    {
        length = Mathf.Round(length * 20f) / 20f;
        string key = $"SignalArm_{length:F2}";
        var mesh = Cached(key, () =>
        {
            var pts = new List<Vector3> { new Vector3(0f, -.15f, 0f) };
            for (int i = 0; i <= 10; i++)
            {
                float t = i / 10f * Mathf.PI / 2f;
                pts.Add(new Vector3(BendX * (1f - Mathf.Cos(t)), BendY * Mathf.Sin(t), 0f));
            }
            for (float x = BendX + .5f; x < length - .1f; x += .5f) pts.Add(new Vector3(x, ArmY(x) - ArmRoot, 0f));
            pts.Add(new Vector3(length, ArmY(length) - ArmRoot, 0f));
            return Tube(key, pts, ArmR0, ArmR1, 10, false, true);
        });
        Part(c, pole, name, mesh, c.grey, new Vector3(0f, ArmRoot, 0f), Turn(dir), Vector3.one);
    }

    /// <summary>The height of an arm's centre line above the pole foot, x out from the pole.</summary>
    public static float ArmY(float x)
    {
        if (x <= BendX) { float u = 1f - x / BendX; return ArmRoot + BendY * Mathf.Sqrt(Mathf.Max(0f, 1f - u * u)); }
        return ArmRoot + BendY + Rise * (x - BendX) / 6f;
    }

    /// <summary>Where a head hangs under an arm going out along dir, x out from the pole (the pole's frame).</summary>
    public static Vector3 Under(Vector3 dir, float x)
    {
        dir.y = 0f;
        return dir.normalized * x + Vector3.up * (ArmY(x) - ArmR1 - Hang - HeadH / 2f);
    }

    /// <summary>A grey control cabinet on a yellow-and-black base (as by the median pole in the photo), long side along `along`.</summary>
    public static void Cabinet(Ctx c, Transform parent, Vector3 pos, Vector3 along)
    {
        var g = new GameObject("SignalCabinet").transform;
        g.SetParent(parent, false);
        g.localPosition = pos;
        g.localRotation = Turn(along);
        for (int k = 0; k < 4; k++)
            Part(c, g, "Base", null, k % 2 == 0 ? c.yellow : c.black, new Vector3(-.36f + k * .24f, .14f, 0f), Quaternion.identity, new Vector3(.24f, .28f, .56f));
        var box = Part(c, g, "Box", null, c.grey, new Vector3(0f, .28f + .55f, 0f), Quaternion.identity, new Vector3(.86f, 1.1f, .5f));
        box.gameObject.AddComponent<BoxCollider>();
        Part(c, g, "Lid", null, c.grey, new Vector3(0f, 1.42f, 0f), Quaternion.identity, new Vector3(.94f, .05f, .58f));
    }

    // ───────────── heads ─────────────

    /// <summary>A three-light head at pos (parent's frame), lights facing `facing`; `back`: the same lights on its other face
    /// too, for that group. hang: a hanger above it up to the arm. group: "mainRoad" or "crossStreet".</summary>
    public static Transform Head(Ctx c, Transform parent, string name, Vector3 pos, Vector3 facing, string group, string back = null, bool hang = true)
    {
        var h = new GameObject(name).transform;
        h.SetParent(parent, false);
        h.localPosition = pos;
        facing.y = 0f;
        h.localRotation = Quaternion.LookRotation(facing.normalized, Vector3.up);
        Part(c, h, "Housing", null, c.housing, Vector3.zero, Quaternion.identity, new Vector3(HeadW, HeadH, HeadD));
        if (hang) Part(c, h, "Hanger", null, c.grey, new Vector3(0f, HeadH / 2f + Hang / 2f + .01f, 0f), Quaternion.identity, new Vector3(.06f, Hang + .02f, .06f));
        Face(c, h, 1, group);
        if (back != null) Face(c, h, -1, back);
        return h;
    }

    /// <summary>A head standing out from the side of a pole at height y, lights facing `facing` (no hanger).</summary>
    public static Transform PoleHead(Ctx c, Transform pole, string name, float y, Vector3 facing, string group, string back = null)
    {
        facing.y = 0f; facing.Normalize();
        var h = Head(c, pole, name, facing * (PoleR0 + HeadD / 2f + .03f) + Vector3.up * y, facing, group, back, false);
        Part(c, pole, "Bracket", null, c.grey, facing * (PoleR0 / 2f + .05f) + Vector3.up * y, h.localRotation, new Vector3(.08f, .08f, PoleR0 + .1f));
        return h;
    }

    // lights on one face of a head: side 1 = its front (+z), -1 = its back; red on the left of whoever looks at it
    static void Face(Ctx c, Transform h, int side, string group)
    {
        var visor = VisorMesh();
        foreach (var (lens, field, x, off) in new[] { ("Red", "red", LensStep, c.redOff), ("Yellow", "yellow", 0f, c.yellowOff), ("Green", "green", -LensStep, c.greenOff) })
        {
            float lx = x * side;
            var r = Part(c, h, side > 0 ? lens : lens + "_Back", c.cylinder, off, new Vector3(lx, 0f, side * (HeadD / 2f + .002f)),
                         Quaternion.Euler(90f, 0f, 0f), Cyl(c, LensD, .012f));
            Join(c, r.GetComponent<Renderer>(), $"{group}.{field}");
            Part(c, h, "Visor", visor, c.housing, new Vector3(lx, 0f, side * (HeadD / 2f - .005f)), Quaternion.Euler(0f, side > 0 ? 0f : 180f, 0f), Vector3.one);
        }
    }

    /// <summary>A pedestrian head on a pole at height y, facing `facing` (towards the people across the crosswalk it is for).
    /// group: "pedWithMain" (the crosswalk crosses the side street) or "pedWithCross" (it crosses the main road).</summary>
    public static Transform PedHead(Ctx c, Transform pole, string name, float y, Vector3 facing, string group)
    {
        facing.y = 0f; facing.Normalize();
        var h = new GameObject(name).transform;
        h.SetParent(pole, false);
        h.localPosition = facing * (PoleR0 + .12f) + Vector3.up * y;
        h.localRotation = Quaternion.LookRotation(facing, Vector3.up);
        Part(c, h, "Housing", null, c.housing, Vector3.zero, Quaternion.identity, new Vector3(.36f, .72f, .2f));
        foreach (float fy in new[] { .17f, -.17f })   // a visor over each window
            Part(c, h, "Visor", null, c.housing, new Vector3(0f, fy + .16f, .16f), Quaternion.identity, new Vector3(.34f, .02f, .12f));
        var stand = Part(c, h, "Stop", FigureMesh(false), c.redOff, new Vector3(0f, .17f, .102f), Quaternion.identity, Vector3.one * .26f);
        var walk = Part(c, h, "Walk", FigureMesh(true), c.greenOff, new Vector3(0f, -.17f, .102f), Quaternion.identity, Vector3.one * .26f);
        Join(c, stand.GetComponent<Renderer>(), $"{group}.stop");
        Join(c, walk.GetComponent<Renderer>(), $"{group}.walk");
        Part(c, pole, "Bracket", null, c.grey, facing * (PoleR0 / 2f + .03f) + Vector3.up * y, h.localRotation, new Vector3(.08f, .08f, PoleR0 + .02f));
        return h;
    }

    /// <summary>The colours of the lenses and housings (the materials the TrafficLightControllers switch between), after
    /// photos of the LED signals here: saturated red, amber and a blue-green. A lit lens is Unlit with an HDR colour (it
    /// shines the same in sun and shade and doesn't depend on the _EMISSION keyword, which the editor keeps dropping from
    /// these materials), bright enough to bloom a little but not so bright that the tone mapping washes it out to white
    /// (post exposure +0.4, bloom from 1.05); unlit, a dark tinted glass with a gloss, not a coloured disc.
    /// Changes the material assets in place.</summary>
    public static void StyleMaterials()
    {
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var unlit = Shader.Find("Universal Render Pipeline/Unlit");
        void Lens(string name, Color colour, bool on)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/{name}.mat");
            if (!m) { Debug.LogWarning($"找不到 Assets/Materials/{name}.mat"); return; }
            m.shader = on ? unlit : lit;
            m.SetColor("_BaseColor", colour);
            m.SetTexture("_BaseMap", null);
            m.SetColor("_EmissionColor", Color.black);
            m.DisableKeyword("_EMISSION");
            if (!on) { m.SetFloat("_Smoothness", .82f); m.SetFloat("_Metallic", 0f); }
            EditorUtility.SetDirty(m);
        }
        Lens("SignalRedOn", new Color(2.6f, .2f, .08f), true);
        Lens("SignalYellowOn", new Color(2.3f, .8f, .02f), true);
        Lens("SignalGreenOn", new Color(0f, 1.25f, .45f), true);
        Lens("SignalRedOff", new Color(.09f, .025f, .025f), false);
        Lens("SignalYellowOff", new Color(.1f, .075f, .025f), false);
        Lens("SignalGreenOff", new Color(.02f, .065f, .055f), false);
        var housing = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/SignalHousing.mat");
        if (housing)
        {
            housing.SetColor("_BaseColor", new Color(.11f, .115f, .12f));   // dark grey, a little lighter than black (photo)
            housing.SetFloat("_Smoothness", .35f);
            EditorUtility.SetDirty(housing);
        }
        AssetDatabase.SaveAssets();
    }

    static void Join(Ctx c, Renderer r, string field)
    {
        var arr = c.so.FindProperty(field);
        arr.InsertArrayElementAtIndex(arr.arraySize);
        arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = r;
    }

    // ───────────── street lights ─────────────

    /// <summary>Rebuilds the parts of the StreetLight (kerbside) and MedianLight prefabs after the photos: about 10 m with
    /// one arm bending out over the road (+z), and 12 m on the median with a tall swan neck (+x) and a short arm (−x).
    /// Only the prefabs' children change: every placed light keeps its position.</summary>
    public static void RebuildStreetLights()
    {
        var c = Begin(null);
        var lamp = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/StreetLamp.mat");
        var concrete = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Curb.mat");
        if (!concrete) concrete = c.grey;

        Rebuild("Assets/Prefabs/StreetLight.prefab", root =>
        {
            Part(c, root, "Base", c.cylinder, c.grey, new Vector3(0f, .3f, 0f), Quaternion.identity, Cyl(c, .36f, .6f));
            // shaft, bend and arm in one tube (in the tube's XY plane, x = out over the road)
            var mesh = Cached("StreetLight_Pole", () =>
            {
                var pts = new List<Vector3>();
                for (float y = 0f; y < 8.7f; y += 1f) pts.Add(new Vector3(0f, y, 0f));
                for (int i = 0; i <= 12; i++)
                {
                    float t = i / 12f * Mathf.PI / 2f;
                    pts.Add(new Vector3(1.1f * (1f - Mathf.Cos(t)), 8.7f + 1.0f * Mathf.Sin(t), 0f));
                }
                pts.Add(new Vector3(2.5f, 9.78f, 0f));
                return Tube("StreetLight_Pole", pts, .1f, .045f, 10, false, true);
            });
            var pole = Part(c, root, "Pole", mesh, c.grey, Vector3.zero, Turn(Vector3.forward), Vector3.one);
            Collider(pole, .12f, 9f);
            Part(c, root, "Lamp", null, lamp, new Vector3(0f, 9.68f, 2.45f), Quaternion.Euler(-4f, 0f, 0f), new Vector3(.3f, .11f, .68f));
        });

        Rebuild("Assets/Prefabs/MedianLight.prefab", root =>
        {
            Part(c, root, "Base", null, concrete, new Vector3(0f, .45f, 0f), Quaternion.identity, new Vector3(.5f, .9f, .5f));
            var mesh = Cached("MedianLight_Pole", () =>
            {
                var pts = new List<Vector3>();
                for (float y = .9f; y < 10.2f; y += 1f) pts.Add(new Vector3(0f, y, 0f));
                // the tall swan neck: on up from the shaft, bending out to level 2.6 m out, 12 m up
                for (int i = 0; i <= 14; i++)
                {
                    float t = i / 14f * Mathf.PI / 2f;
                    pts.Add(new Vector3(2.6f * (1f - Mathf.Cos(t)), 10.2f + 1.8f * Mathf.Sin(t), 0f));
                }
                return Tube("MedianLight_Pole", pts, .13f, .05f, 10, false, true);
            });
            var pole = Part(c, root, "Pole", mesh, c.grey, Vector3.zero, Quaternion.identity, Vector3.one);
            Collider(pole, .14f, 10.5f);
            // the short arm on the other side, leaving the shaft a little lower
            var armMesh = Cached("MedianLight_Arm", () =>
            {
                var pts = new List<Vector3> { new Vector3(0f, -.25f, 0f) };
                for (int i = 0; i <= 10; i++)
                {
                    float t = i / 10f * Mathf.PI / 2f;
                    pts.Add(new Vector3(1.5f * (1f - Mathf.Cos(t)), .65f * Mathf.Sin(t), 0f));
                }
                return Tube("MedianLight_Arm", pts, .07f, .045f, 10, false, true);
            });
            Part(c, root, "Arm", armMesh, c.grey, new Vector3(0f, 9.85f, 0f), Turn(Vector3.left), Vector3.one);
            Part(c, root, "Lamp", null, lamp, new Vector3(2.55f, 11.9f, 0f), Quaternion.Euler(0f, 0f, 4f), new Vector3(.72f, .12f, .32f));
            Part(c, root, "Lamp", null, lamp, new Vector3(-1.45f, 10.4f, 0f), Quaternion.Euler(0f, 0f, -4f), new Vector3(.62f, .11f, .3f));
        });
        AssetDatabase.SaveAssets();
    }

    static void Rebuild(string path, System.Action<Transform> build)
    {
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            foreach (var t in new List<Transform>(root.GetComponentsInChildren<Transform>(true)))
                if (t && t != root.transform) Object.DestroyImmediate(t.gameObject);
            build(root.transform);
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    static void Collider(Transform t, float r, float h)
    {
        var col = t.gameObject.AddComponent<CapsuleCollider>();
        col.center = new Vector3(0f, h / 2f, 0f);
        col.radius = r;
        col.height = h;
    }

    // ───────────── meshes ─────────────

    // turns +x onto dir about the vertical (FromToRotation can turn a mesh upside down when dir is −x)
    static Quaternion Turn(Vector3 dir) => Quaternion.Euler(0f, Mathf.Atan2(-dir.z, dir.x) * Mathf.Rad2Deg, 0f);

    static Transform Part(Ctx c, Transform parent, string name, Mesh mesh, Material mat, Vector3 pos, Quaternion rot, Vector3 scale)
    {
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localRotation = rot;
        g.transform.localScale = scale;
        g.AddComponent<MeshFilter>().sharedMesh = mesh ? mesh : c.cube;
        g.AddComponent<MeshRenderer>().sharedMaterial = mat;
        return g.transform;
    }

    // the scale that makes the built-in cylinder `diameter` across and `height` tall (this one is 2 × 2 × 2, radius 1 — not
    // the 1 × 2 × 1 of a GameObject cylinder — so a plain scale made every lens twice too big)
    static Vector3 Cyl(Ctx c, float diameter, float height)
    {
        var b = c.cylinder.bounds.size;
        return new Vector3(diameter / b.x, height / b.y, diameter / b.z);
    }

    static Mesh Cached(string key, System.Func<Mesh> make)
    {
        if (meshes.TryGetValue(key, out var m) && m) return m;
        m = make();
        meshes[key] = m;
        if (!AssetDatabase.LoadAssetAtPath<Object>(MeshAsset))
            AssetDatabase.CreateAsset(new Mesh { name = "_Signal_Meshes" }, MeshAsset);
        AssetDatabase.AddObjectToAsset(m, MeshAsset);
        return m;
    }

    // a straight shaft going up, radius r0 at the foot to r1 at the top, closed at the top
    static Mesh Shaft(float h, float r0, float r1)
    {
        string key = $"SignalPole_{h:F2}";
        return Cached(key, () => Tube(key, new List<Vector3> { Vector3.zero, new Vector3(0f, h * .5f, 0f), new Vector3(0f, h, 0f) }, r0, r1, 12, false, true));
    }

    // a tube along a polyline in the XY plane, its radius going from r0 to r1 along its length
    static Mesh Tube(string name, List<Vector3> pts, float r0, float r1, int sides, bool capStart, bool capEnd)
    {
        var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
        float total = 0f; var along = new float[pts.Count];
        for (int i = 1; i < pts.Count; i++) along[i] = total += Vector3.Distance(pts[i - 1], pts[i]);
        for (int i = 0; i < pts.Count; i++)
        {
            Vector3 tan = (pts[Mathf.Min(i + 1, pts.Count - 1)] - pts[Mathf.Max(i - 1, 0)]).normalized;
            Vector3 nrm = Vector3.Cross(Vector3.forward, tan).normalized;   // in the plane, square to the tube
            float r = Mathf.Lerp(r0, r1, along[i] / Mathf.Max(total, 1e-4f));
            for (int s = 0; s <= sides; s++)
            {
                float a = s / (float)sides * Mathf.PI * 2f;
                var d = nrm * Mathf.Cos(a) + Vector3.forward * Mathf.Sin(a);
                v.Add(pts[i] + d * r); n.Add(d);
            }
        }
        int ring = sides + 1;
        for (int i = 0; i + 1 < pts.Count; i++)
            for (int s = 0; s < sides; s++)
            {
                int a = i * ring + s, b = a + ring;
                t.Add(a); t.Add(a + 1); t.Add(b); t.Add(b); t.Add(a + 1); t.Add(b + 1);
            }
        void Cap(int at, Vector3 dir, bool flip)
        {
            int ci = v.Count; v.Add(pts[at]); n.Add(dir);
            for (int s = 0; s < sides; s++)
            {
                int k = v.Count; v.Add(v[at * ring + s]); n.Add(dir); v.Add(v[at * ring + s + 1]); n.Add(dir);
                if (flip) { t.Add(ci); t.Add(k + 1); t.Add(k); } else { t.Add(ci); t.Add(k); t.Add(k + 1); }
            }
        }
        if (capEnd) Cap(pts.Count - 1, (pts[pts.Count - 1] - pts[pts.Count - 2]).normalized, false);
        if (capStart) Cap(0, (pts[0] - pts[1]).normalized, true);
        var m = new Mesh { name = name };
        m.SetVertices(v); m.SetNormals(n); m.SetTriangles(t, 0); m.RecalculateBounds();
        return m;
    }

    // a visor over a round light: the upper part of a tube, open below, 0.13 m deep (along +z)
    static Mesh VisorMesh() => Cached("SignalVisor2", () =>
    {
        var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
        const int seg = 14; const float r0 = .15f, r1 = .16f, depth = .13f;
        float a0 = -10f * Mathf.Deg2Rad, a1 = 190f * Mathf.Deg2Rad;
        foreach (var (r, sign) in new[] { (r1, 1f), (r0, -1f) })   // outside, then inside (faces turned in)
        {
            int b = v.Count;
            for (int i = 0; i <= seg; i++)
            {
                float a = Mathf.Lerp(a0, a1, i / (float)seg);
                var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                v.Add(d * r); n.Add(d * sign);
                v.Add(d * r + Vector3.forward * depth); n.Add(d * sign);
            }
            for (int i = 0; i < seg; i++)
            {
                int q = b + i * 2;
                if (sign > 0) { t.Add(q); t.Add(q + 2); t.Add(q + 1); t.Add(q + 1); t.Add(q + 2); t.Add(q + 3); }
                else { t.Add(q); t.Add(q + 1); t.Add(q + 2); t.Add(q + 1); t.Add(q + 3); t.Add(q + 2); }
            }
        }
        var m = new Mesh { name = "SignalVisor2" };
        m.SetVertices(v); m.SetNormals(n); m.SetTriangles(t, 0); m.RecalculateBounds();
        return m;
    });

    // pedestrian figures, 1 m tall (−0.5 … 0.5), seen from +z
    static Mesh FigureMesh(bool walking)
    {
        string key = walking ? "SignalFigure_Walk" : "SignalFigure_Stand";
        return Cached(key, () =>
        {
            var v = new List<Vector3>(); var t = new List<int>();
            void Disc(Vector2 o, float r)
            {
                int b = v.Count; v.Add(o);
                for (int i = 0; i <= 14; i++) { float a = i / 14f * Mathf.PI * 2f; v.Add(o + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r); }
                for (int i = 0; i < 14; i++) { t.Add(b); t.Add(b + i + 1); t.Add(b + i + 2); }
            }
            void Bar(Vector2 a, Vector2 b2, float w)
            {
                var d = (b2 - a).normalized; var s = new Vector2(-d.y, d.x) * w / 2f;
                int k = v.Count; v.Add(a - s); v.Add(a + s); v.Add(b2 + s); v.Add(b2 - s);
                t.Add(k); t.Add(k + 2); t.Add(k + 1); t.Add(k); t.Add(k + 3); t.Add(k + 2);
            }
            if (!walking)
            {
                Disc(new Vector2(0f, .38f), .1f);
                Bar(new Vector2(0f, -.02f), new Vector2(0f, .26f), .22f);       // body
                Bar(new Vector2(-.145f, .24f), new Vector2(-.145f, -.04f), .06f);
                Bar(new Vector2(.145f, .24f), new Vector2(.145f, -.04f), .06f);
                Bar(new Vector2(-.055f, -.02f), new Vector2(-.055f, -.5f), .085f);
                Bar(new Vector2(.055f, -.02f), new Vector2(.055f, -.5f), .085f);
            }
            else
            {
                Disc(new Vector2(.05f, .38f), .1f);
                Bar(new Vector2(-.01f, -.03f), new Vector2(.04f, .26f), .17f);  // body, leaning on
                Bar(new Vector2(.03f, .22f), new Vector2(.19f, .03f), .06f);    // arms
                Bar(new Vector2(0f, .22f), new Vector2(-.15f, .04f), .06f);
                Bar(new Vector2(0f, -.02f), new Vector2(.2f, -.5f), .085f);     // legs, striding
                Bar(new Vector2(-.02f, -.02f), new Vector2(-.17f, -.28f), .085f);
                Bar(new Vector2(-.17f, -.28f), new Vector2(-.24f, -.5f), .085f);
            }
            var nrm = new List<Vector3>(); foreach (var _ in v) nrm.Add(Vector3.forward);
            var m = new Mesh { name = key };
            m.SetVertices(v); m.SetNormals(nrm); m.SetTriangles(t, 0); m.RecalculateBounds();
            return m;
        });
    }
}
