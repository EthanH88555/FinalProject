using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// The NPC vehicles and people (Tools → 交通 → 建立車流與行人, or 只重做車輛與行人模型) are modelled in Blender:
// Tools/Blender/traffic_models.py writes one FBX per model to Assets/Models/Traffic. This puts each model's parts
// together into its prefab: the traffic materials, wheels, lights, the bicycle crank and legs, LODs and colour slots.
// Front = +z, right = +x, ground y = 0 (the FBX parts sit where they belong; each part's pivot is where it turns).
public static partial class TrafficBuilder
{
    const string ModelDir = "Assets/Models/Traffic";

    // ═════════════════════════ the exported models ═════════════════════════

    // one FBX: its parts (mesh, where the part's pivot is, its material names) and its markers (empties: joints)
    sealed class Model
    {
        public string Name;
        public readonly Dictionary<string, (Mesh mesh, Vector3 pos, string[] mats)> Parts = new Dictionary<string, (Mesh, Vector3, string[])>();
        public readonly Dictionary<string, Vector3> Markers = new Dictionary<string, Vector3>();
        public bool Has(string part) => Parts.ContainsKey(part);

        public (Mesh mesh, Vector3 pos, string[] mats) this[string part] =>
            Parts.TryGetValue(part, out var p) ? p : throw new Exception($"{Name}.fbx 裡沒有 {part}：請重新用 Blender 匯出（Tools/Blender/traffic_models.py）。");
    }

    static Model LoadModel(string name)
    {
        string path = $"{ModelDir}/{name}.fbx";
        var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (!root) throw new Exception($"找不到 {path}：請先用 Blender 執行 Tools/Blender/traffic_models.py（見 docs/ai-reference/traffic.md）。");
        var md = new Model { Name = name };
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t == root.transform) continue;
            if (Quaternion.Angle(t.rotation, root.transform.rotation) > .01f || (t.lossyScale - Vector3.one).sqrMagnitude > 1e-6f)
                throw new Exception($"{path} 的 {t.name} 有旋轉或縮放：匯出設定不對（應為 bake_space_transform、套用縮放）。");
            Vector3 pos = root.transform.InverseTransformPoint(t.position);
            var mf = t.GetComponent<MeshFilter>();
            if (mf && mf.sharedMesh)
                md.Parts[t.name] = (mf.sharedMesh, pos, t.GetComponent<MeshRenderer>().sharedMaterials.Select(m => m ? m.name : "").ToArray());
            else md.Markers[t.name] = pos;
        }
        return md;
    }

    // the FBX's material names → the traffic materials
    static Material MatFor(string name, Material paint)
    {
        switch (name)
        {
            case "Paint": return paint;
            case "Parts": return atlasMat;
            case "Outfit": return outfits[0];
            case "BrakeGlow": return glowRed;
            case "BlinkGlow": return glowAmber;
            default: throw new Exception("交通模型有不認得的材質：" + name);
        }
    }

    static readonly HashSet<Mesh> usedMeshes = new HashSet<Mesh>();

    // a part of a model as a child object, at the part's place in the model
    static GameObject Part(Model md, string part, Transform parent, Material paint, bool shadows = true)
    {
        var (mesh, pos, mats) = md[part];
        var go = new GameObject(part);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;   // the prefab's root is at the origin while it is built
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = mats.Select(m => MatFor(m, paint)).ToArray();
        mr.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
        usedMeshes.Add(mesh);
        return go;
    }

    static Transform Joint(string name, Transform parent, Vector3 pos)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.position = pos;
        return t;
    }

    // ═════════════════════════ LOD ═════════════════════════
    // Each part comes twice: in full, and lighter as "<part>_Far" (a child of it) that a LODGroup on the root shows from
    // about 18 m away; past about 220 m neither is drawn.
    const float LodNearDist = 18f, LodCullDist = 220f;
    static readonly List<Renderer> lodNear = new List<Renderer>(), lodFar = new List<Renderer>();

    static void StartLods() { lodNear.Clear(); lodFar.Clear(); }

    static GameObject LodPart(Model md, string part, Transform parent, Material paint, bool shadows = true)
    {
        var go = Part(md, part, parent, paint, shadows);
        lodNear.Add(go.GetComponent<Renderer>());
        if (md.Has(part + "_Far")) lodFar.Add(Part(md, part + "_Far", go.transform, paint, shadows).GetComponent<Renderer>());
        return go;
    }

    static void FinishLods(GameObject root)
    {
        var lg = root.AddComponent<LODGroup>();
        lg.SetLODs(new[] { new LOD(.5f, lodNear.ToArray()), new LOD(.01f, lodFar.ToArray()) });
        lg.RecalculateBounds();
        // screen heights for the distances (a 60° view): the group's size is its largest side
        float ScreenAt(float dist) => Mathf.Clamp01(lg.size / (dist * 1.1547f));
        lg.SetLODs(new[] { new LOD(ScreenAt(LodNearDist), lodNear.ToArray()), new LOD(ScreenAt(LodCullDist), lodFar.ToArray()) });
    }

    // the material slots that get a random paint / outfit each time (every renderer, near and far, one pick per kind)
    static List<TrafficColorSlot> Slots(GameObject root, Material paint, TrafficPalette paintPalette)
    {
        var list = new List<TrafficColorSlot>();
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (paint && mats[i] == paint) list.Add(new TrafficColorSlot { renderer = r, index = i, palette = paintPalette });
                else if (mats[i] == outfits[0]) list.Add(new TrafficColorSlot { renderer = r, index = i, palette = TrafficPalette.Outfit });
            }
        }
        return list;
    }

    // ═════════════════════════ the vehicle table ═════════════════════════

    sealed class Car
    {
        public string Name;              // also the FBX's name
        public float L, W, H;            // the collider and the spacing in traffic
        public Material Paint;           // null: a random car / scooter paint
        public float Weight;
        public bool Scooter;
        public bool Bicycle;             // pedalled: a crank and legs that follow it (see BikeRig)
        public bool Electric;            // 電動自行車: a bicycle (rides like one) with small cast wheels; feet rest on the pedals
        public float MaxSpeed;           // m/s, 0 = the road's speed
    }

    // How often each kind appears (小組決定 2026/12/8): bicycles and e-bikes together most, then scooters, cars (all four
    // kinds together) least. TrafficSystem gives each kind its share of the vehicles exactly (not at random).
    //   bicycle .20 + e-bike .20 = .40 · scooter .35 · cars .25 (sedan .11, SUV .06, taxi .04, small truck .04)
    static IEnumerable<Car> Cars()
    {
        yield return new Car { Name = "Car_Sedan", L = 4.55f, W = 1.8f, H = 1.46f, Weight = .11f };
        yield return new Car { Name = "Car_Taxi", L = 4.55f, W = 1.8f, H = 1.63f, Weight = .04f, Paint = taxiYellow };
        yield return new Car { Name = "Car_SUV", L = 4.65f, W = 1.86f, H = 1.72f, Weight = .06f };
        yield return new Car { Name = "Truck_Light", L = 4.8f, W = 1.72f, H = 2f, Weight = .04f };
        yield return new Car { Name = "Scooter_Rider", L = 1.85f, W = .72f, H = 1.75f, Weight = .35f, Scooter = true };
        yield return new Car { Name = "Bicycle_Rider", L = 1.75f, W = .6f, H = 1.8f, Weight = .20f, Bicycle = true, MaxSpeed = TrafficVehicle.PedalSpeed };   // 20 km/h
        yield return new Car { Name = "EBike_Rider", L = 1.65f, W = .64f, H = 1.8f, Weight = .20f, Bicycle = true, Electric = true, MaxSpeed = 6.5f };   // ≈ 23 km/h (limit 25)
    }

    // ═════════════════════════ vehicles ═════════════════════════

    // Parts in each vehicle FBX: Body (with the rider on two-wheelers), Wheel_0… (pivot at the hub; they turn about x),
    // BrakeLights / BlinkLeft / BlinkRight (switched on and off), and on bicycles Crank, ThighL/R (pivot at the hip) and
    // ShinL/R (pivot at the knee). Each has a _Far version except the lights.
    static List<(GameObject go, float weight)> BuildVehicles()
    {
        var list = new List<(GameObject, float)>();
        foreach (var car in Cars())
        {
            var md = LoadModel(car.Name);
            var root = new GameObject(car.Name);
            try
            {
                var tv = root.AddComponent<TrafficVehicle>();
                tv.length = car.L; tv.width = car.W; tv.scooter = car.Scooter;
                tv.bicycle = car.Bicycle; tv.electric = car.Electric; tv.maxSpeed = car.MaxSpeed;
                bool twoWheel = car.Scooter || car.Bicycle;
                var rb = root.AddComponent<Rigidbody>();
                rb.isKinematic = true; rb.useGravity = false; rb.interpolation = RigidbodyInterpolation.None;
                var col = root.AddComponent<BoxCollider>();
                col.size = new Vector3(car.W, car.H, car.L); col.center = new Vector3(0f, car.H / 2f, 0f);

                var paint = car.Paint ? car.Paint : twoWheel ? scooterPaints[0] : carPaints[0];
                StartLods();
                // Keep the kinematic collider upright. Only the artwork banks and pitches.
                var visual = Joint("Visual",root.transform,Vector3.zero);
                tv.visual = visual;
                tv.body = LodPart(md, "Body", visual, paint).transform;
                var wheels = new List<Transform>();
                for (int i = 0; md.Has("Wheel_" + i); i++) wheels.Add(LodPart(md, "Wheel_" + i, visual, paint).transform);
                if (wheels.Count == 0) throw new Exception(car.Name + ".fbx 沒有輪子（Wheel_0…）。");
                tv.wheels = wheels.ToArray();
                var wb = md["Wheel_0"].mesh.bounds;
                tv.wheelRadius = Mathf.Max(wb.extents.y, wb.extents.z);
                if (car.Bicycle) BikeRig(md, visual, tv, paint, car.Electric);
                FinishLods(root);
                tv.colorSlots = Slots(root, car.Paint ? null : paint, twoWheel ? TrafficPalette.ScooterPaint : TrafficPalette.CarPaint).ToArray();

                // lights (a pedal bicycle has none: only a reflector in its body; an e-bike has a brake light)
                if (md.Has("BrakeLights")) { tv.brakeLights = Part(md, "BrakeLights", tv.body, paint, false); tv.brakeLights.SetActive(false); }
                if (md.Has("BlinkLeft")) { tv.blinkLeft = Part(md, "BlinkLeft", tv.body, paint, false); tv.blinkLeft.SetActive(false); }
                if (md.Has("BlinkRight")) { tv.blinkRight = Part(md, "BlinkRight", tv.body, paint, false); tv.blinkRight.SetActive(false); }

                var saved = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/{car.Name}.prefab");
                list.Add((saved, car.Weight));
            }
            finally { Object.DestroyImmediate(root); }
        }
        return list;
    }

    // crank with pedals, and the rider's legs (thigh at the hip, shin at the knee) that TrafficVehicle bends onto the pedals
    static void BikeRig(Model md, Transform root, TrafficVehicle tv, Material paint, bool electric)
    {
        tv.crank = LodPart(md, "Crank", root, paint).transform;   // left arm down at rest (leg 0), right arm up
        var thighs = new Transform[2];
        var shins = new Transform[2];
        tv.shoes = new Transform[2];
        tv.platforms = new Transform[2];
        for (int k = 0; k < 2; k++)
        {
            string s = k == 0 ? "L" : "R";
            thighs[k] = LodPart(md, "Thigh" + s, root, paint).transform;
            shins[k] = LodPart(md, "Shin" + s, thighs[k], paint).transform;
            tv.shoes[k] = LodPart(md, "Shoe"+s, shins[k], paint).transform;
            tv.platforms[k] = LodPart(md, "Platform"+s, tv.crank, paint).transform;
            float thigh = shins[k].localPosition.magnitude;
            if (Mathf.Abs(thigh - tv.thighLength) > .01f)
                throw new Exception($"{md.Name}.fbx 的大腿長 {thigh:0.00} m 和 TrafficVehicle.thighLength {tv.thighLength:0.00} 不同。");
        }
        tv.thighs = thighs;
        tv.shins = shins;
        if (electric) tv.RestFeet();   // feet resting on level pedals
        else tv.SpinWheels(0f);        // legs onto the pedals in the saved prefab
    }

    // ═════════════════════════ pedestrian ═════════════════════════

    // Pedestrian.fbx: Torso (pelvis, torso, head and short hair), LegL/R (hip to shoe), ArmL/R (shoulder to hand),
    // HairLong (shown on some people), each with a _Far version, and the joints as empties (Joint_HipL, Joint_KneeL,
    // Joint_ShoulderL, Joint_ElbowL…). The body, legs and arms become one skinned mesh whose bones are the objects that
    // Pedestrian swings: Model (the whole body, dips as they walk) → LegL/R (hip) → ShinL/R (knee), ArmL/R (shoulder) →
    // ForeL/R (elbow). One renderer per person instead of a part each.
    static GameObject BuildPedestrian()
    {
        var md = LoadModel("Pedestrian");
        var root = new GameObject("Pedestrian");
        try
        {
            var ped = root.AddComponent<Pedestrian>();
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true; rb.useGravity = false;
            var col = root.AddComponent<CapsuleCollider>();
            col.radius = .25f; col.height = 1.7f; col.center = new Vector3(0f, .85f, 0f);

            var model = Joint("Model", root.transform, Vector3.zero);
            Vector3 M(string marker) => md.Markers.TryGetValue(marker, out var p) ? p : throw new Exception("Pedestrian.fbx 裡沒有 " + marker);
            var legL = Joint("LegL", model, M("Joint_HipL"));
            var shinL = Joint("ShinL", legL, M("Joint_KneeL"));
            var legR = Joint("LegR", model, M("Joint_HipR"));
            var shinR = Joint("ShinR", legR, M("Joint_KneeR"));
            var armL = Joint("ArmL", model, M("Joint_ShoulderL"));
            var foreL = Joint("ForeL", armL, M("Joint_ElbowL"));
            var armR = Joint("ArmR", model, M("Joint_ShoulderR"));
            var foreR = Joint("ForeR", armR, M("Joint_ElbowR"));
            ped.footL = Joint("FootL", shinL, new Vector3(-.097f, .105f, -.022f));
            ped.footR = Joint("FootR", shinR, new Vector3(.097f, .105f, -.022f));
            ped.head = Joint("Head", model, new Vector3(0f, 1.452f, 0f));
            var bones = new[] { model, legL, shinL, legR, shinR, armL, foreL, armR, foreR, ped.footL, ped.footR, ped.head };

            StartLods();
            var body = SkinnedBody(md, "", root.transform, bones);
            lodNear.Add(body);
            lodFar.Add(SkinnedBody(md, "_Far", body.transform, bones));
            ped.hairLong = LodPart(md, "HairLong", ped.head, null);
            FinishLods(root);

            ped.model = model;
            ped.legL = legL; ped.legR = legR; ped.shinL = shinL; ped.shinR = shinR;
            ped.armL = armL; ped.armR = armR; ped.foreL = foreL; ped.foreR = foreR;
            ped.colorSlots = Slots(root, null, TrafficPalette.Outfit).ToArray();
            return PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/Pedestrian.prefab");
        }
        finally { Object.DestroyImmediate(root); }
    }

    // Torso and head follow Model; a leg follows its thigh bone above the knee and its shin bone below, blended over a
    // few centimetres round the knee; an arm the same round the elbow. bones: Model, LegL, ShinL, LegR, ShinR, ArmL,
    // ForeL, ArmR, ForeR.
    static SkinnedMeshRenderer SkinnedBody(Model md, string sfx, Transform parent, Transform[] bones)
    {
        var verts = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();
        var weights = new List<BoneWeight>();

        void Add(string part, Func<Vector3, BoneWeight> weigh)
        {
            var (mesh, pos, mats) = md[part + sfx];
            if (mats.Any(m => m != "Outfit")) throw new Exception($"Pedestrian.fbx 的 {part + sfx} 只能用 Outfit 材質。");
            int b = verts.Count;
            var v = mesh.vertices; var n = mesh.normals; var uv = mesh.uv;
            for (int i = 0; i < v.Length; i++)
            {
                var p = v[i] + pos;
                verts.Add(p); normals.Add(n[i]); uvs.Add(uv[i]); weights.Add(weigh(p));
            }
            for (int s = 0; s < mesh.subMeshCount; s++)
                foreach (int t in mesh.GetTriangles(s)) tris.Add(b + t);
        }
        BoneWeight One(int i) => new BoneWeight { boneIndex0 = i, weight0 = 1f };
        // upper bone above the joint, lower bone below, blended within ±band of the joint's height
        BoneWeight Hinge(int upper, int lower, float y, float jointY, float band)
        {
            float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(jointY + band, jointY - band, y));
            if (t <= 0f) return One(upper);
            if (t >= 1f) return One(lower);
            return t >= .5f ? new BoneWeight { boneIndex0 = lower, weight0 = t, boneIndex1 = upper, weight1 = 1f - t }
                            : new BoneWeight { boneIndex0 = upper, weight0 = 1f - t, boneIndex1 = lower, weight1 = t };
        }
        Add("Torso", p => Hinge(11, 0, p.y, bones[11].position.y, .035f));
        Add("LegL", p => p.y < .16f ? Hinge(2, 9, p.y, .112f, .012f) : Hinge(1, 2, p.y, bones[2].position.y, .05f));
        Add("LegR", p => p.y < .16f ? Hinge(4, 10, p.y, .112f, .012f) : Hinge(3, 4, p.y, bones[4].position.y, .05f));
        Add("ArmL", p => Hinge(5, 6, p.y, bones[6].position.y, .035f));
        Add("ArmR", p => Hinge(7, 8, p.y, bones[8].position.y, .035f));

        var go = new GameObject("Body" + sfx);
        go.transform.SetParent(parent, false);
        var mesh2 = new Mesh { name = "Pedestrian_Body" + sfx };
        mesh2.SetVertices(verts);
        mesh2.SetNormals(normals);
        mesh2.SetUVs(0, uvs);
        mesh2.SetTriangles(tris, 0);
        mesh2.boneWeights = weights.ToArray();
        mesh2.bindposes = bones.Select(b => b.worldToLocalMatrix * go.transform.localToWorldMatrix).ToArray();
        mesh2.RecalculateBounds();
        SaveMesh(mesh2);
        usedMeshes.Add(mesh2);

        var smr = go.AddComponent<SkinnedMeshRenderer>();
        smr.sharedMesh = mesh2;
        smr.bones = bones;
        smr.rootBone = bones[0];
        smr.sharedMaterials = new[] { outfits[0] };
        smr.quality = SkinQuality.Bone2;
        smr.updateWhenOffscreen = false;
        smr.localBounds = new Bounds(new Vector3(0f, .88f, 0f), new Vector3(.9f, 1.85f, 1.2f));   // round Model, arms and legs swinging
        return smr;
    }
}
