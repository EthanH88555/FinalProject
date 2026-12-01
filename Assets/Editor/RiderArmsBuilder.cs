using System;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools → 機車 → 建立騎士手臂
///
/// Adds the rider's arms to Assets/Prefabs/PlayerMotorcycle.prefab: "RiderArms" under Lean (shoulders and arm
/// pieces) and "HandL" / "HandR" under Lean/Steering (gloved fists on the grips). Re-running replaces exactly those
/// objects and leaves the rest of the prefab alone. The movement is done by Assets/Scripts/RiderArms.cs.
/// </summary>
public static class RiderArmsBuilder
{
    const string PrefabPath = "Assets/Prefabs/PlayerMotorcycle.prefab";
    const string MatDir = "Assets/Materials";

    // bike-root space, metres (camera / eyes at (0, 1.52, -0.36), grips at (±0.39, 1.06, 0.41))
    static readonly Vector3 ShoulderR = new(0.2f, 1.25f, -0.27f);
    static readonly Vector3 WristOnGrip = new(0f, 0.025f, -0.075f); // wrist relative to the grip centre

    const float UpperRadius = 0.058f, ForeRadius = 0.048f;

    static Material jacket, trim, reflective, glove;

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
        glove = Mat("RiderGlove", new Color(0.09f, 0.09f, 0.1f));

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

        // upper arm: sleeve with a reflective band
        var upper = new GameObject("UpperArm" + side).transform;
        upper.SetParent(parent, false);
        upper.localPosition = shoulderPos;
        Piece(upper, "Sleeve", PrimitiveType.Capsule, jacket, new Vector3(0f, length * 0.5f, 0f),
            new Vector3(UpperRadius * 2f, length * 0.5f + UpperRadius * 0.5f, UpperRadius * 2f));
        Piece(upper, "ReflectiveBand", PrimitiveType.Cylinder, reflective, new Vector3(0f, length * 0.55f, 0f),
            new Vector3(UpperRadius * 2.08f, 0.018f, UpperRadius * 2.08f));

        // forearm: sleeve that narrows a little, dark cuff at the wrist
        var fore = new GameObject("Forearm" + side).transform;
        fore.SetParent(parent, false);
        Piece(fore, "Sleeve", PrimitiveType.Capsule, jacket, new Vector3(0f, length * 0.47f, 0f),
            new Vector3(ForeRadius * 2f, length * 0.5f, ForeRadius * 2f));
        Piece(fore, "Cuff", PrimitiveType.Cylinder, trim, new Vector3(0f, length * 0.93f, 0f),
            new Vector3(ForeRadius * 2.1f, 0.03f, ForeRadius * 2.1f));
        return (shoulder, upper, fore);
    }

    // A gloved fist around the grip. The hand's local x is the grip axis (the throttle turns the right hand about it).
    static Transform Hand(Transform steering, string name, Vector3 gripPos, float side, out Transform wrist)
    {
        var hand = new GameObject(name).transform;
        hand.SetParent(steering, false);
        hand.localPosition = gripPos + new Vector3(-side * 0.005f, 0f, 0f);

        Piece(hand, "Fist", PrimitiveType.Capsule, glove, Vector3.zero, new Vector3(0.082f, 0.06f, 0.075f), new Vector3(0f, 0f, 90f));
        Piece(hand, "Knuckles", PrimitiveType.Cube, glove, new Vector3(0f, 0.022f, 0.018f), new Vector3(0.1f, 0.03f, 0.05f), new Vector3(-20f, 0f, 0f));
        Piece(hand, "BackOfHand", PrimitiveType.Cube, glove, new Vector3(0f, 0.025f, -0.045f), new Vector3(0.085f, 0.04f, 0.075f), new Vector3(15f, 0f, 0f));
        Piece(hand, "Thumb", PrimitiveType.Capsule, glove, new Vector3(-side * 0.045f, -0.005f, -0.01f), new Vector3(0.026f, 0.03f, 0.026f), new Vector3(70f, 0f, 0f));

        wrist = new GameObject("Wrist").transform;
        wrist.SetParent(hand, false);
        wrist.localPosition = WristOnGrip;
        return hand;
    }

    static void Piece(Transform parent, string name, PrimitiveType type, Material mat, Vector3 pos, Vector3 scale, Vector3 euler = default)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>()); // must not bump into the bike's own collider
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localEulerAngles = euler;
        go.transform.localScale = scale;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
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
