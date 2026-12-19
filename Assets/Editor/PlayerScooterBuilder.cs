using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

// The FBX uses the existing handle, axle and wrist pivots. Update mesh references in
// place so scene overrides, the HUD, lights and controller bindings remain intact.
public static class PlayerScooterBuilder
{
    const string PlayerPath = "Assets/Prefabs/PlayerMotorcycle.prefab";
    const string ParkedPath = "Assets/Prefabs/Scooter.prefab";

    static Transform Model(string name) =>
        AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Models/Traffic/{name}.fbx").transform;

    static Material MaterialFor(string name)
    {
        string path = name == "Parts" ? "Traffic/Traffic_VehicleParts" : name;
        return AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/{path}.mat")
            ?? throw new InvalidOperationException("Missing material " + path);
    }

    internal static Transform Bind(Transform model, string part, Transform parent, string target = null, Material paint = null)
    {
        var source = model.Find(part);
        if (!source) throw new InvalidOperationException("Missing Blender part " + part);
        target ??= part;
        var t = parent.Find(target);
        if (!t)
        {
            t = new GameObject(target, typeof(MeshFilter),typeof(MeshRenderer)).transform;
            t.SetParent(parent,false);
        }
        t.localPosition = source.localPosition;
        if (part == "Cockpit" || part == "BrakeL" || part == "BrakeR")
            t.localPosition -= parent.localPosition; // FBX pivot in bike space, steering origin at the fork
        t.localRotation = Quaternion.identity;
        t.localScale = Vector3.one;
        t.GetComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
        var renderer = t.GetComponent<MeshRenderer>();
        renderer.sharedMaterials = source.GetComponent<MeshRenderer>().sharedMaterials
            .Select(m => m.name == "Paint" && paint ? paint : MaterialFor(m.name)).ToArray();
        renderer.enabled = true;
        return t;
    }

    [MenuItem("Tools/機車/重建玩家車身與騎士")]
    public static void Build() => Apply(false);

    internal static void Apply(bool armsOnly)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("請先退出 Play 模式");
        var model = Model("Courier");
        var root = PrefabUtility.LoadPrefabContents(PlayerPath);
        try
        {
            var lean = root.transform.Find("Lean");
            var bars = lean.Find("Steering");
            if (!armsOnly)
            {
                var rig = lean.GetComponent<ScooterInstruments>();
                Bind(model,"PearlFairing",lean);
                Bind(model,"Courier",lean);
                rig.jacket = Bind(model,"CourierJacket",lean).GetComponent<Renderer>();
                rig.helmet = Bind(model,"FullFaceHelmet",lean).GetComponent<Renderer>();
                Bind(model,"CastWheel",bars.Find("FrontWheel"),"FrontWheelAlloy");
                Bind(model,"CastWheel",lean.Find("RearWheel"),"RearWheelAlloy");
                Bind(model,"Cockpit",bars);
                rig.leftBrake = Bind(model,"BrakeL",bars);
                rig.rightBrake = Bind(model,"BrakeR",bars);
                foreach (string name in new[]{"ForkL","ForkR"})
                    bars.Find(name).GetComponent<Renderer>().enabled = false;
                var bag = lean.Find("DeliveryBag");
                foreach (Transform child in bag)
                    if (child.name != "InsulatedBag" && child.TryGetComponent(out MeshRenderer old)) old.enabled = false;
                Bind(model,"InsulatedBag",bag);
            }
            RiderArmsBuilder.Fit(model,lean,bars);
            PrefabUtility.SaveAsPrefabAsset(root,PlayerPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    [MenuItem("Tools/機車/更新路邊速克達模型")]
    public static void Parked()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("請先退出 Play 模式");
        var root = PrefabUtility.LoadPrefabContents(ParkedPath);
        try
        {
            var parent = root.transform;
            var paint = parent.Find("Body").GetComponent<MeshRenderer>().sharedMaterial;
            foreach (string name in new[]{"Floor","WheelFront","WheelRear","Seat","Handlebar","Shield"})
                parent.Find(name).GetComponent<MeshRenderer>().enabled = false;
            // Existing instances override Body material slot 0. Retain the renderer fileID.
            StreetDetailMeshes.Scooter(Bind(Model("ParkedScooter"),"StreetScooter",parent,"Body",paint));
            PrefabUtility.SaveAsPrefabAsset(root,ParkedPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }
}
