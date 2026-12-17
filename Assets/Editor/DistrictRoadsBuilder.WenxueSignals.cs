using UnityEditor;
using UnityEngine;

public static partial class DistrictRoadsBuilder
{
    // Centered on the T at (-173,77). The farm lane south of the junction remains open.
    const string WenxueSignalGroup = "裕農路與文學路號誌";
    static bool IsWenxueJunction(Road r, Road p) =>
        !r.Local && !p.Local && (r.NS ? r.C == YunongX && p.C == WenxueZ : r.C == WenxueZ && p.C == YunongX);

    // Distance to the edge of the zebra facing the intersection. The west crossing
    // starts beyond the paved shoulder (10.75 m), between the two sidewalks.
    internal static float WenxueCrossing(bool alongYunong) => alongYunong ? 5.5f : 11.5f;

    static void BuildWenxueSignals(Transform roads)
    {
        var group = Group(WenxueSignalGroup, roads);
        group.localPosition = new Vector3(YunongX, 0f, WenxueZ);
        var controller = group.gameObject.AddComponent<TrafficLightController>();
        var template = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/ShennongRoad.prefab")
            .transform.Find("DaxueRoad_Sec1/TrafficLights").GetComponent<TrafficLightController>();
        EditorUtility.CopySerialized(template, controller);
        var kit = SignalKit.Begin(controller);
        kit.so.FindProperty("mainGreen").floatValue = 30f;
        kit.so.FindProperty("crossGreen").floatValue = 15f;
        kit.so.FindProperty("startOffset").floatValue = 0f;

        const float bank = 9.475f;
        float corner = WenxueCrossing(true) - .6f;
        foreach (int end in new[] { -1, 1 })
        foreach (int side in new[] { -1, 1 })
        {
            var inward = -side * Vector3.right;
            var pos = new Vector3(side * bank, RoadY, end * corner);
            if (side == end)
            {
                // Far-side signals above the two arriving lanes.
                var mast = SignalKit.Pole(kit, group, end > 0 ? "東北桿" : "西南桿", pos);
                SignalKit.Arm(kit, mast, "Arm", inward, bank - 1.875f + .45f);
                foreach (float lane in new[] { 1.875f, 5.625f })
                    SignalKit.Head(kit, mast, "SignalHead_" + lane, SignalKit.Under(inward, bank - lane),
                        -end * Vector3.forward, "mainRoad");
                SignalKit.PedHead(kit, mast, "PedHead", 2.6f, inward, "pedWithCross");
            }
            else if (side > 0)
            {
                var mast = SignalKit.Pole(kit, group, "東南桿", pos);
                SignalKit.Arm(kit, mast, "Arm", Vector3.forward, 3.6f);
                SignalKit.Head(kit, mast, "SignalHead_West", SignalKit.Under(Vector3.forward, corner - 2f),
                    Vector3.left, "crossStreet");
                SignalKit.PedHead(kit, mast, "PedHead", 2.6f, inward, "pedWithCross");
            }
            else
            {
                var mast = SignalKit.PedPole(kit, group, "西北桿", pos);
                SignalKit.PedHead(kit, mast, "PedHead", 2.6f, inward, "pedWithCross");
            }
        }

        foreach (int side in new[] { -1, 1 })
        {
            var pos = new Vector3(-WenxueCrossing(false) - 4.55f, WalkH, side * corner);
            var mast = SignalKit.PedPole(kit, group, "文學路行人桿_" + side, pos);
            SignalKit.PedHead(kit, mast, "PedHead", 2.6f, -side * Vector3.forward, "pedWithMain");
        }
        SignalKit.End(kit);
    }
}
