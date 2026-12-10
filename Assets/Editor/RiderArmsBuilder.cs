using System;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools → 機車 → 建立騎士手臂
///
/// Adds the rider's arms to Assets/Prefabs/PlayerMotorcycle.prefab: "RiderArms" under Lean (shoulders and arm
/// pieces) and "HandL" / "HandR" under Lean/Steering (gloved fists on the grips). Re-running replaces exactly those
/// objects and leaves the rest of the prefab alone. The movement is done by Assets/Scripts/RiderArms.cs.
/// The sleeves and gloves are smooth meshes (ProcMesh) saved in Assets/Prefabs/RiderArmsMeshes.asset.
/// </summary>
public static class RiderArmsBuilder
{
    const string PrefabPath = "Assets/Prefabs/PlayerMotorcycle.prefab";
    const string MatDir = "Assets/Materials";
    const string MeshPath = "Assets/Prefabs/RiderArmsMeshes.asset";

    // bike-root space, metres (camera / eyes at (0, 1.52, -0.36), grips at (±0.39, 1.06, 0.41))
    static readonly Vector3 ShoulderR = new(0.2f, 1.25f, -0.27f);
    static readonly Vector3 WristOnGrip = new(0f, 0.025f, -0.075f); // wrist relative to the grip centre

    const float UpperRadius = 0.058f, ForeRadius = 0.048f;

    static Material jacket, trim, reflective, glove;
    static bool meshAssetMade;

    [MenuItem("Tools/機車/建立騎士手臂")]
    static void Menu()
    {
        try { Debug.Log(Build()); }
        catch (Exception e) { EditorUtility.DisplayDialog("騎士手臂", e.Message, "OK"); throw; }
    }

    public static string Build()
    {
        if (Application.isPlaying) throw new Exception("請先離開 Play 模式再執行（Play 模式中的修改都會消失）。");

        jacket = Mat("RiderJacket", new Color(0.95f, 0.45f, 0.08f));        // same orange as the delivery box
        trim = Mat("RiderJacketTrim", new Color(0.15f, 0.15f, 0.16f));
        reflective = Mat("RiderJacketReflective", new Color(0.82f, 0.84f, 0.86f), 0.7f);
        glove = Mat("RiderGlove", new Color(0.09f, 0.09f, 0.1f), 0.35f);
        ProcMesh.Detail = 1f;
        if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(MeshPath)) AssetDatabase.DeleteAsset(MeshPath);
        meshAssetMade = false;

        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            var lean = root.transform.Find("Lean") ?? throw new Exception("PlayerMotorcycle 裡找不到 Lean");
            var steering = lean.Find("Steering") ?? throw new Exception("PlayerMotorcycle 裡找不到 Lean/Steering");
            var gripL = steering.Find("GripL") ?? throw new Exception("找不到 GripL");
            var gripR = steering.Find("GripR") ?? throw new Exception("找不到 GripR");

            foreach (var n in new[] { "RiderArms" }) Remove(lean, n);
            foreach (var n in new[] { "HandL", "HandR" }) Remove(steering, n);

            var arms = new GameObject("RiderArms").transform;
            arms.SetParent(lean, false);
            var ik = arms.gameObject.AddComponent<RiderArms>();

            var handL = Hand(steering, "HandL", gripL.localPosition, -1f, out var wristL);
            var handR = Hand(steering, "HandR", gripR.localPosition, 1f, out var wristR);

            // arm lengths: reach the grips with the elbows a little bent
            Vector3 shoulderL = Vector3.Scale(ShoulderR, new Vector3(-1f, 1f, 1f));
            float dist = Vector3.Distance(root.transform.InverseTransformPoint(wristR.position), ShoulderR);
            float half = dist * 0.56f;

            var left = Arm(arms, "L", shoulderL, half);
            var right = Arm(arms, "R", ShoulderR, half);

            var so = new SerializedObject(ik);
            so.FindProperty("bike").objectReferenceValue = root.GetComponent<MotorcycleController>();
            SetArm(so.FindProperty("left"), left, wristL, -1f);
            SetArm(so.FindProperty("right"), right, wristR, 1f);
            so.FindProperty("upperArmLength").floatValue = half;
            so.FindProperty("forearmLength").floatValue = half;
            so.FindProperty("throttleHand").objectReferenceValue = handR;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            return $"騎士手臂：已加入 {PrefabPath}（上臂、前臂各 {half:0.00} m）。";
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    static (Transform shoulder, Transform upper, Transform fore) Arm(Transform parent, string side, Vector3 shoulderPos, float length)
    {
        var shoulder = new GameObject("Shoulder" + side).transform;
        shoulder.SetParent(parent, false);
        shoulder.localPosition = shoulderPos;
        float L = length;

        // upper arm (+Y from the shoulder to the elbow): a jacket sleeve narrowing to the elbow, a reflective band
        // between two dark piping rings
        var upper = new GameObject("UpperArm" + side).transform;
        upper.SetParent(parent, false);
        upper.localPosition = shoulderPos;
        var u = new ProcMesh();
        u.Path(jacket, Vector2.zero, new[] { Vector3.zero, new Vector3(0f, .25f * L, 0f), new Vector3(0f, .55f * L, 0f), new Vector3(0f, .85f * L, 0f), new Vector3(0f, L, 0f) },
            new[] { UpperRadius + .004f, UpperRadius + .002f, UpperRadius - .002f, UpperRadius - .006f, UpperRadius - .009f }, 14, false);
        u.Ball(jacket, Vector2.zero, Vector3.zero, Vector3.one * (UpperRadius + .004f), 14, 8);
        u.Ball(jacket, Vector2.zero, new Vector3(0f, L, 0f), Vector3.one * (UpperRadius - .009f), 14, 8);
        u.Tube(trim, Vector2.zero, new Vector3(0f, .47f * L, 0f), new Vector3(0f, .49f * L, 0f), UpperRadius + .001f, UpperRadius + .001f, 16);
        u.Tube(reflective, Vector2.zero, new Vector3(0f, .49f * L, 0f), new Vector3(0f, .56f * L, 0f), UpperRadius + .0015f, UpperRadius + .001f, 16);
        u.Tube(trim, Vector2.zero, new Vector3(0f, .56f * L, 0f), new Vector3(0f, .58f * L, 0f), UpperRadius, UpperRadius, 16);
        Part(upper, "Sleeve", u);

        // forearm (+Y from the elbow to the wrist): sleeve that narrows, a dark elastic cuff
        var fore = new GameObject("Forearm" + side).transform;
        fore.SetParent(parent, false);
        var f = new ProcMesh();
        f.Path(jacket, Vector2.zero, new[] { Vector3.zero, new Vector3(0f, .3f * L, 0f), new Vector3(0f, .65f * L, 0f), new Vector3(0f, .87f * L, 0f) },
            new[] { ForeRadius + .002f, ForeRadius + .001f, ForeRadius - .003f, ForeRadius - .005f }, 14, true);
        f.Tube(trim, Vector2.zero, new Vector3(0f, .86f * L, 0f), new Vector3(0f, .965f * L, 0f), ForeRadius - .002f, ForeRadius - .004f, 14);
        Part(fore, "Sleeve", f);
        return (shoulder, upper, fore);
    }

    // A gloved hand round the grip. The hand's local x is the grip axis (the throttle turns the right hand about it), y up,
    // z forward, the grip's centre at the origin. The fingers curl over the top and under the grip, the index finger on
    // the inside (towards the bike), the thumb under the grip.
    static Transform Hand(Transform steering, string name, Vector3 gripPos, float side, out Transform wrist)
    {
        var hand = new GameObject(name).transform;
        hand.SetParent(steering, false);
        hand.localPosition = gripPos + new Vector3(-side * 0.005f, 0f, 0f);

        var h = new ProcMesh();
        float s = side;
        // back of the hand and the palm
        h.SuperBall(glove, Vector2.zero, new Vector3(0f, .034f, -.04f), new Vector3(.043f, .015f, .046f), .7f, .75f, Quaternion.Euler(-13f, 0f, 0f), 14, 8);
        h.SuperBall(glove, Vector2.zero, new Vector3(s * .004f, .008f, -.048f), new Vector3(.04f, .022f, .036f), .8f, .8f, null, 12, 7);
        // fingers: index, middle, ring, little (inside → outside), each from its knuckle round the grip
        float[] fx = { -.029f, -.0095f, .0105f, .0285f }, fr = { .0098f, .0102f, .0097f, .0084f };
        float[] th = { -10f, 45f, 105f, 165f, 210f }, rr = { .044f, .034f, .03f, .029f, .029f };
        for (int i = 0; i < 4; i++)
        {
            var pts = new Vector3[5];
            var rad = new float[5];
            for (int j = 0; j < 5; j++)
            {
                float a = (i == 3 && j == 4 ? 195f : th[j]) * Mathf.Deg2Rad;
                pts[j] = new Vector3(s * fx[i], rr[j] * Mathf.Cos(a), rr[j] * Mathf.Sin(a));
                rad[j] = fr[i] * Mathf.Lerp(1.08f, .86f, j / 4f);
            }
            h.Path(glove, Vector2.zero, pts, rad, 8, true);
            h.Ball(glove, Vector2.zero, pts[4], Vector3.one * rad[4], 8, 5);
            h.Ball(glove, Vector2.zero, pts[0], Vector3.one * (rad[0] * 1.1f), 8, 5);   // knuckle
        }
        // thumb, from the inside of the palm forward under the grip
        var tp = new[] { new Vector3(-s * .036f, .008f, -.062f), new Vector3(-s * .048f, -.012f, -.034f), new Vector3(-s * .045f, -.027f, -.006f), new Vector3(-s * .036f, -.031f, .015f) };
        h.Path(glove, Vector2.zero, tp, new[] { .0145f, .0125f, .011f, .0098f }, 8, true);
        h.Ball(glove, Vector2.zero, tp[3], Vector3.one * .0098f, 8, 5);
        // the glove's cuff, back over the wrist towards the elbow
        Vector3 cuffDir = new Vector3(s * .25f, 0f, -1f).normalized;
        h.Tube(glove, Vector2.zero, WristOnGrip + new Vector3(0f, 0f, .02f), WristOnGrip + cuffDir * .045f, .035f, .039f, 12);
        Part(hand, "Glove", h);

        wrist = new GameObject("Wrist").transform;
        wrist.SetParent(hand, false);
        wrist.localPosition = WristOnGrip;
        return hand;
    }

    // a mesh part (no collider: it must not bump into the bike's own collider), its mesh saved in MeshPath
    static void Part(Transform parent, string name, ProcMesh pm)
    {
        var mesh = pm.CreateMesh("RiderArms_" + parent.name + "_" + name);
        if (!meshAssetMade) { AssetDatabase.CreateAsset(mesh, MeshPath); meshAssetMade = true; }
        else AssetDatabase.AddObjectToAsset(mesh, MeshPath);
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = pm.Materials;
    }

    static void SetArm(SerializedProperty p, (Transform shoulder, Transform upper, Transform fore) arm, Transform wrist, float side)
    {
        p.FindPropertyRelative("shoulder").objectReferenceValue = arm.shoulder;
        p.FindPropertyRelative("wrist").objectReferenceValue = wrist;
        p.FindPropertyRelative("upperArm").objectReferenceValue = arm.upper;
        p.FindPropertyRelative("forearm").objectReferenceValue = arm.fore;
        p.FindPropertyRelative("side").floatValue = side;
    }

    static void Remove(Transform parent, string name)
    {
        var t = parent.Find(name);
        if (t != null) UnityEngine.Object.DestroyImmediate(t.gameObject);
    }

    static Material Mat(string name, Color color, float smoothness = 0.25f)
    {
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(m);
        return m;
    }
}
