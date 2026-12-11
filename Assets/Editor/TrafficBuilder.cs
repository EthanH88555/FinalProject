using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using Turn = TrafficNetwork.Turn;

/// <summary>
/// Tools → 交通 → 建立車流與行人: NPC traffic and pedestrians.
/// Makes the vehicle and pedestrian models (Assets/Prefabs/Traffic, meshes in Assets/Traffic/TrafficMeshes.asset,
/// materials in Assets/Materials/Traffic), the lane and sidewalk graph (Assets/Traffic/TrafficNetwork.asset) and the
/// scene object "Traffic" (TrafficSystem). Running it again replaces all of these (hand edits to them are lost:
/// change this script instead). The number of vehicles / people is on the Traffic object.
///
/// The road table (Roads) follows ShennongRoadBuilder / DistrictRoadsBuilder: centre lines, lane offsets and the stop
/// lines measured in the scene. Junctions are found where the centre lines meet. Roads that are added or moved there
/// must be changed here too, then run this again.
/// </summary>
public static partial class TrafficBuilder
{
    const string ScenePath = "Assets/Scenes/FirstPerson_CCU_Gate.unity";
    const string DataDir = "Assets/Traffic";
    const string NetworkPath = DataDir + "/TrafficNetwork.asset";
    const string MeshPath = DataDir + "/TrafficMeshes.asset";
    const string MatDir = "Assets/Materials/Traffic";
    const string PrefabDir = "Assets/Prefabs/Traffic";
    const string InstanceName = "Traffic";

    [MenuItem("Tools/交通/建立車流與行人")]
    static void Menu()
    {
        try { Debug.Log(Build()); }
        catch (Exception e) { EditorUtility.DisplayDialog("車流與行人", e.Message, "OK"); throw; }
    }

    [MenuItem("Tools/交通/只更新路網（不重做車輛與行人模型）")]
    static void MenuNetwork()
    {
        try { Debug.Log(BuildNetworkOnly()); }
        catch (Exception e) { EditorUtility.DisplayDialog("車流與行人", e.Message, "OK"); throw; }
    }

    [MenuItem("Tools/交通/只重做車輛與行人模型（不動場景）")]
    static void MenuModels()
    {
        try { Debug.Log(BuildModelsOnly()); }
        catch (Exception e) { EditorUtility.DisplayDialog("車流與行人", e.Message, "OK"); throw; }
    }

    // Remakes the vehicle and pedestrian prefabs, their meshes and materials in place (same files, so the scene's
    // Traffic object keeps pointing at them): the scene is not opened, changed or saved.
    public static string BuildModelsOnly()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        Folders();
        Materials();
        StartMeshes();
        var prefabs = BuildVehicles();
        BuildPedestrian();
        AssetDatabase.SaveAssets();
        int tris = meshes.Sum(m => { int t = 0; for (int i = 0; i < m.subMeshCount; i++) t += (int)m.GetIndexCount(i) / 3; return t; });
        return $"車輛與行人模型完成：{prefabs.Count} 種車輛、行人模型（網格合計 {tris:N0} 個三角形）；場景沒有修改。";
    }

    static void CheckScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        if (EditorSceneManager.GetActiveScene().path != ScenePath) throw new Exception("請先打開 " + ScenePath + " 再執行。");
    }

    public static string Build()
    {
        CheckScene();
        Folders();
        Materials();
        StartMeshes();
        var prefabs = BuildVehicles();
        var ped = BuildPedestrian();
        AssetDatabase.SaveAssets();
        prefabs = prefabs.Select(p => (AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GetAssetPath(p.go)), p.weight)).ToList();
        var net = BuildNetwork(out string report);
        PlaceInScene(net, prefabs, AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GetAssetPath(ped)));
        return $"車流與行人完成：{prefabs.Count} 種車輛、行人模型、{net.segments.Count(s => !s.connection)} 條車道、" +
               $"{net.segments.Count(s => s.connection)} 條路口路徑、{net.nodes.Length} 個路口、{net.pedEdges.Length} 段人行路線、" +
               $"{net.crosswalks.Length} 條斑馬線；場景已存檔。{report}";
    }

    public static string BuildNetworkOnly()
    {
        CheckScene();
        Folders();
        var net = BuildNetwork(out string report);
        return $"路網更新完成：{net.segments.Count(s => !s.connection)} 條車道、{net.segments.Count(s => s.connection)} 條路口路徑、{net.pedEdges.Length} 段人行路線。{report}";
    }

    static void Folders()
    {
        if (!AssetDatabase.IsValidFolder(DataDir)) AssetDatabase.CreateFolder("Assets", "Traffic");
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Materials", "Traffic");
        if (!AssetDatabase.IsValidFolder(PrefabDir)) AssetDatabase.CreateFolder("Assets/Prefabs", "Traffic");
    }

    // ═════════════════════════ road table ═════════════════════════

    // Daxue Rd's frame (as ShennongRoadBuilder): x' along the road (east-south-east), z' across (0 = south kerb face)
    static readonly float Sin = Mathf.Sin(20f * Mathf.Deg2Rad), Cos = Mathf.Cos(20f * Mathf.Deg2Rad);
    static Vector2 DW(float xp, float zp) => new Vector2(xp * Cos + zp * Sin, 150f - xp * Sin + zp * Cos);
    static float XpOnCentre(float x) => (x - 11f * Sin) / Cos;   // x' where Daxue's centre line (z' 11) has world x

    enum End { Junction, Sink, UTurn }

    sealed class Road
    {
        public string Name;
        public Vector2 A, B;              // centre line
        public float[] Lanes;             // lane centres, right of the direction of travel, inner first
        public float Speed = 11.1f;       // m/s
        public int Rank = 1;              // the higher-ranked road at a junction without lights has right of way
        public float Hw;                  // half width kerb to kerb (for the default stop lines)
        public bool Crosswalks;           // as DistrictRoadsBuilder: crosswalks where two such roads meet
        public End EndA = End.Junction, EndB = End.Junction;
        public float Length => Vector2.Distance(A, B);
        public Vector2 Dir => (B - A).normalized;
        public Vector2 At(float u) => A + Dir * u;
    }

    static readonly float DaxueYunong = XpOnCentre(-173f), DaxueFunong = XpOnCentre(172.6f);

    static List<Road> Roads() => new List<Road>
    {
        new Road { Name = "神農路", A = new Vector2(0f, -240.5f), B = new Vector2(0f, DW(XpOnShennong, 11f).y), Lanes = new[] { 3.5f, 7f },
                   Rank = 4, Hw = 10.25f },
        new Road { Name = "大學路", A = DW(-290f, 11f), B = DW(DaxueFunong, 11f), Lanes = new[] { 2.125f, 8.625f }, Speed = 13.9f, Rank = 5,
                   Hw = 11f, EndA = End.Sink },
        new Road { Name = "裕農路", A = new Vector2(-173f, -240.5f), B = DW(DaxueYunong, 11f), Lanes = new[] { 1.875f, 5.625f }, Rank = 3,
                   Hw = 7.5f, Crosswalks = true },
        new Road { Name = "富農路", A = new Vector2(172.6f, -240.5f), B = DW(DaxueFunong, 11f), Lanes = new[] { 1.95f, 5.95f }, Rank = 3,
                   Hw = 8f, Crosswalks = true },
        new Road { Name = "三興路", A = new Vector2(-173f, -240.5f), B = new Vector2(172.6f, -240.5f), Lanes = new[] { 2.5f }, Speed = 9.7f,
                   Rank = 2, Hw = 5f, Crosswalks = true },
        new Road { Name = "公園路北", A = new Vector2(-96.7f, -71f), B = new Vector2(96.7f, -71f), Lanes = new[] { 1.75f, 5.25f }, Speed = 9.7f,
                   Rank = 2, Hw = 7f },
        new Road { Name = "公園路南", A = new Vector2(-96.7f, -189.5f), B = new Vector2(96.7f, -189.5f), Lanes = new[] { 1.75f, 5.25f },
                   Speed = 9.7f, Rank = 2, Hw = 7f },
        new Road { Name = "公園路_西側", A = new Vector2(-96.7f, -189.5f), B = new Vector2(-96.7f, -71f), Lanes = new[] { 1.75f, 5.25f },
                   Speed = 9.7f, Rank = 2, Hw = 7f },
        new Road { Name = "公園路_東側", A = new Vector2(96.7f, -189.5f), B = new Vector2(96.7f, -71f), Lanes = new[] { 1.75f, 5.25f },
                   Speed = 9.7f, Rank = 2, Hw = 7f },
        new Road { Name = "瑞豐路", A = new Vector2(-173f, -129.1f), B = new Vector2(-96.7f, -129.1f), Lanes = new[] { 1.5f, 4.5f }, Speed = 9.7f,
                   Hw = 6f, Crosswalks = true },
        new Road { Name = "正義路", A = new Vector2(96.7f, -160.1f), B = new Vector2(172.6f, -160.1f), Lanes = new[] { 1.5f, 4.5f }, Speed = 9.7f,
                   Hw = 6f, Crosswalks = true },
        new Road { Name = "文學路", A = new Vector2(-300f, 77f), B = new Vector2(-173f, 77f), Lanes = new[] { 2f }, Speed = 8.3f, Hw = 4f,
                   Crosswalks = true, EndA = End.Sink },
        new Road { Name = "校門路口橫向道路", A = new Vector2(-93f, 81.5f), B = new Vector2(0f, 81.5f), Lanes = new[] { 2.8f }, Speed = 8.3f,
                   Hw = 7.6f, EndA = End.UTurn },
        new Road { Name = "神農二街", A = new Vector2(-94f, 0f), B = new Vector2(0f, 0f), Lanes = new[] { 2f }, Speed = 6.9f, Hw = 4f, EndA = End.UTurn },
        new Road { Name = "神農一街", A = new Vector2(0f, 0f), B = new Vector2(94f, 0f), Lanes = new[] { 2f }, Speed = 6.9f, Hw = 4f, EndB = End.UTurn },
    };

    // where Shennong's centre line (x 0) meets Daxue's centre line
    static float XpOnShennong => -11f * Sin / Cos;

    // Distance from the junction centre to where a lane coming in on arm `side` of road r stops (the stop line + 0.3 m).
    // side -1: the arm towards r.A (traffic heading A → B), +1: towards r.B. Measured in the scene (stop lines) where the
    // generators place them; otherwise DistrictRoadsBuilder's rule.
    static float Stop(Road r, Node n, int side)
    {
        string j = n.Key;
        switch (r.Name)
        {
            case "神農路":
                if (j == "S") return 15.45f;   // 三興路 has no sidewalks since 2026/12/9: crosswalk and stop line 3.25 m further out
                if (j == "C") return 17.45f;
                if (j == "B") return 17.45f;
                if (j == "Gate") return 12.5f;
                if (j == "Origin") return 9f;
                if (j == "Daxue") return n.Pos.y - 134.8f;
                break;
            case "三興路": if (j == "S") return 16.7f; break;
            case "公園路北": if (j == "B") return 16.7f; break;
            case "公園路南": if (j == "C") return 16.7f; break;
            case "神農一街": case "神農二街": if (j == "Origin") return 16.7f; break;
            case "校門路口橫向道路": if (j == "Gate") return 16.5f; break;
            case "大學路":
                if (j == "Daxue") return side < 0 ? 20.2f + XpOnShennong : 20.2f - XpOnShennong;
                if (j == "Yunong") return 21.9f;
                if (j == "Funong") return 22.4f;
                break;
            case "裕農路": if (j == "Yunong") return 26.6f; break;
            case "富農路": if (j == "Funong") return 26.8f; break;
        }
        if (n.UTurn) return 4f;
        var other = n.Roads.Where(o => o.r != r).Select(o => o.r).OrderByDescending(o => o.Hw).First();
        return other.Hw + (r.Crosswalks && other.Crosswalks ? 6.45f : 4.45f);
    }

    static string NodeKey(Vector2 p)
    {
        if (Near(p, 0f, -240.5f)) return "S";
        if (Near(p, 0f, -189.5f)) return "C";
        if (Near(p, 0f, -71f)) return "B";
        if (Near(p, 0f, 0f)) return "Origin";
        if (Near(p, 0f, 81.5f)) return "Gate";
        if (Near(p, 0f, DW(XpOnShennong, 11f).y)) return "Daxue";
        if (Near(p, -173f, DW(DaxueYunong, 11f).y)) return "Yunong";
        if (Near(p, 172.6f, DW(DaxueFunong, 11f).y)) return "Funong";
        return $"({p.x:F0},{p.y:F0})";
    }

    static bool Near(Vector2 p, float x, float z) => Mathf.Abs(p.x - x) < 2f && Mathf.Abs(p.y - z) < 2f;
    static bool Signalled(string key) => key == "B" || key == "C" || key == "S" || key == "Daxue";   // Daxue: lights since 2026/12/8
    // the road on the controller's mainRoad phase at a signalled junction (the other roads are its crossStreet)
    static string MainRoadAt(string key) => key == "Daxue" ? "大學路" : "神農路";

    // which turns lane `index` of `count` may take coming in on road r at junction n
    static bool Allowed(Node n, Road r, int index, int count, Turn t)
    {
        if (n.Key == "Origin")   // median closed: right in, right out
            return r.Name == "神農路" ? t == Turn.Straight || t == Turn.Right : t == Turn.Right;
        if (n.Key == "Daxue" && r.Name == "大學路" && index == 1) return t == Turn.Right;   // the side lanes: right only
        if (count < 2) return true;
        return index == 0 ? t != Turn.Right : t == Turn.Straight || t == Turn.Right;
    }

    // ── the roundabout in front of the campus gate (north of 大學路 at 神農路) ──
    // One-way round the island (anticlockwise): in on the east half of the approach, round the east side, up the
    // campus avenue's east outer lane, over the 寧靜湖 bridge to the campus crossroad, right onto its east arm and
    // along it to the arm's far end, where vehicles leave the map. They only vanish out of sight (or with the player
    // 60 m away), so the lane has to end far from where the player stands: it used to end at the crossroad's stop line,
    // and with the player at the crossroad the first one waited there for good and the queue backed up the avenue.
    // Out of the campus the same way round: from the far end of the west arm, right onto the avenue at the crossroad,
    // down it on the west inner lane (the outer one is the bus lane at a 218–248), moving out to the outer lane
    // (b -5.6) after the bridge, since the island, guard booth and bollards by the gate (a 20–31) are at |b| < 2.4;
    // round the west side, out on the west half. Both turns at the crossroad are right turns: they don't cross.
    // Daxue frame: the roundabout centre is x' 0, z' 42.5; the avenue runs up z' (avenue a = z' - 42.5, b = x').
    // Avenue heights: up 1 m from a 70 to 104, the bridge, down from a 200 to 232 (see CampusAvenueBuilder).
    const float RingZ = 42.5f, RingR = 14f, AvenueB = 5.6f, AvenueInnerB = 1.9f, AvenueEnd = 70f;
    const float AvenueFar = 322f;   // the busy stretch ends here, by the crossroad's northbound stop line (a 324.6)
    // the crossroad (CampusAvenueBuilder: centre a 341, arms 9 m half-wide out to |b| 120, 4.5 m lanes): the arms'
    // outer lanes for traffic driving away from the avenue are on the south half, a 334.25; turns from / to the avenue
    // at a 325.5 and |b| 15 (clear of the sharp kerb corners at a 332, |b| 11.75); the arms end at |b| 120
    const float ArmLaneA = 334.25f, TurnA = 325.5f, TurnB = 15f, ArmEndB = 116f;

    static float AvenueY(float a) => .02f + (a < 104f ? Mathf.InverseLerp(70f, 104f, a) : 1f - Mathf.InverseLerp(200f, 232f, a));

    // a straight run along the avenue from (b0, a0) to (b1, a1), at the avenue's height (Ground() snaps it to the deck)
    static List<Vector3> AvenueLine(float b0, float a0, float b1, float a1)
    {
        var pts = Line(DW(b0, RingZ + a0), DW(b1, RingZ + a1), 4f);
        for (int i = 0; i < pts.Count; i++) pts[i] = new Vector3(pts[i].x, AvenueY(Mathf.Lerp(a0, a1, i / (float)(pts.Count - 1))), pts[i].z);
        return pts;
    }

    static Vector2 RingPoint(float deg) => DW(RingR * Mathf.Cos(deg * Mathf.Deg2Rad), RingZ + RingR * Mathf.Sin(deg * Mathf.Deg2Rad));
    static Vector2 RingTangent(float deg) { var a = RingPoint(deg); var b = RingPoint(deg + 1f); return (b - a).normalized; }
    static Vector2 DaxueNorth => (DW(0f, 1f) - DW(0f, 0f)).normalized;
    static Vector2 DaxueEast => (DW(1f, 0f) - DW(0f, 0f)).normalized;

    static List<Vector3> RingArc(float from, float to)
    {
        var pts = new List<Vector3>();
        int n = Mathf.CeilToInt(Mathf.Abs(to - from) / 4f);
        for (int i = 0; i <= n; i++) { var q = RingPoint(Mathf.Lerp(from, to, i / (float)n)); pts.Add(new Vector3(q.x, .02f, q.y)); }
        return pts;
    }

    static List<Vector3> Join(params List<Vector3>[] parts)
    {
        var all = new List<Vector3>();
        foreach (var part in parts)
            foreach (var q in part)
                if (all.Count == 0 || Vector3.Distance(all[all.Count - 1], q) > .2f) all.Add(q);
        return all;
    }

    static Vector3 V3(Vector2 v) => new Vector3(v.x, 0f, v.y);

    // 進出校園的腳踏車只騎自行車道 (小組決定 2026/12/10): along the avenue (the bridge too) bicycles and e-bikes ride in its
    // cycle lanes, b 7.5–11.5 each side, not in the car lanes. They share the cars' campus lanes (so they still queue with
    // them at the 大學路 junction and the crossroad), moved over by bikeShift: from the gate (a 24–34, past the gatehouses
    // at a 19–23) to just short of the crossroad (a 318–308), at b ±BikeLaneB; past the bus stop on the west side
    // (shelter and island out to b -9.75, a 218–227) a metre further out.
    const float BikeLaneB = 9.6f, BikeBusStopB = 10.6f, BikeLat = 1.1f;   // BikeLat: where a bicycle rides in its lane (.95–1.3)

    static float[] CampusBikeShift(TrafficNetwork.Segment sg)
    {
        var sh = new float[sg.p.Length];
        for (int i = 0; i < sh.Length; i++)
        {
            var q = sg.p[i];
            float b = q.x * Cos - (q.z - 150f) * Sin, a = q.x * Sin + (q.z - 150f) * Cos - RingZ;
            float w = Mathf.Min(Mathf.InverseLerp(24f, 34f, a), Mathf.InverseLerp(318f, 308f, a));
            if (w <= 0f) continue;
            float target = b > 0f ? BikeLaneB   // the bus stop is on the west side only
                : Mathf.Lerp(BikeLaneB, BikeBusStopB, Mathf.Min(Mathf.InverseLerp(206f, 213f, a), Mathf.InverseLerp(239f, 232f, a)));
            sh[i] = w * Mathf.Max(0f, target - Mathf.Abs(b) - BikeLat);
        }
        return sh;
    }

    // into the campus: from the junction (Daxue frame x' 3, z' 23) round the east side, up the avenue, right at the
    // crossroad and out along its east arm
    static List<Vector3> CampusInPath() => Join(
        Curve(V3(DW(3f, 23f)), V3(DaxueNorth), V3(RingPoint(-55f)), V3(RingTangent(-55f)), Turn.Right),
        RingArc(-55f, 40f),
        Curve(V3(RingPoint(40f)), V3(RingTangent(40f)), V3(DW(AvenueB, RingZ + 20f)), V3(DaxueNorth), Turn.Right),
        AvenueLine(AvenueB, 20f, AvenueB, TurnA),
        Curve(V3(DW(AvenueB, RingZ + TurnA)), V3(DaxueNorth), V3(DW(TurnB, RingZ + ArmLaneA)), V3(DaxueEast), Turn.Right),
        Line(DW(TurnB, RingZ + ArmLaneA), DW(ArmEndB, RingZ + ArmLaneA), 4f));

    // out of the campus: in along the crossroad's west arm, right onto the avenue, over to its inner lane, down it,
    // round the west side, out to the junction (x' -3, z' 23)
    static List<Vector3> CampusOutPath() => Join(
        Line(DW(-ArmEndB, RingZ + ArmLaneA), DW(-TurnB, RingZ + ArmLaneA), 4f),
        Curve(V3(DW(-TurnB, RingZ + ArmLaneA)), V3(DaxueEast), V3(DW(-AvenueB, RingZ + TurnA)), V3(-DaxueNorth), Turn.Right),
        AvenueLine(-AvenueB, TurnA, -AvenueInnerB, TurnA - 20f),
        AvenueLine(-AvenueInnerB, TurnA - 20f, -AvenueInnerB, AvenueEnd),
        AvenueLine(-AvenueInnerB, AvenueEnd, -AvenueB, 40f),
        AvenueLine(-AvenueB, 40f, -AvenueB, 20f),
        Curve(V3(DW(-AvenueB, RingZ + 20f)), V3(-DaxueNorth), V3(RingPoint(140f)), V3(RingTangent(140f)), Turn.Right),
        RingArc(140f, 235f),
        Curve(V3(RingPoint(235f)), V3(RingTangent(235f)), V3(DW(-3f, 23f)), V3(-DaxueNorth), Turn.Right));

    // where the NPCs should be thickest: the shop street coming out of the roundabout (神農路 from 大學路 down to the
    // origin) and the roundabout / campus gate itself. Spawning, route choice and pedestrians' way choice use it.
    static float Busy(Vector3 p)
    {
        if (p.x > -22f && p.x < 22f && p.z > -12f && p.z < 165f) return 4f;           // 神農路 shop street
        var q = new Vector2(p.x, p.z);
        float xp = q.x * Cos - (q.y - 150f) * Sin, zp = q.x * Sin + (q.y - 150f) * Cos; // Daxue frame
        if (Mathf.Abs(xp) < 24f && zp > -6f && zp < RingZ + AvenueFar + 5f) return 4f; // 大學路口, roundabout, gate, campus avenue
        if (Mathf.Abs(xp) < 70f && zp > -6f && zp < 28f) return 2f;                    // 大學路 near the junction
        return 1f;
    }

    // where the people walk most (小組決定 2026/12/8): 神農路 from 楊家豆漿 (the north end of the shops south of the gate
    // junction) down to the Hi-Life (萊爾富) at 三興路, and the L of shops west of 裕農路 (大學路's 123 Energy Breakfast →
    // the corner → 麥味登 on the 文學路 corner). Pedestrians spawn by length × this, and pick their way by it.
    // Vehicles go by Busy (the shop street out of the roundabout).
    static float PedBusy(Vector3 p)
    {
        if (Mathf.Abs(p.x) < 22f && p.z > -250f && p.z < 74f) return 5f;                   // 神農路 楊家豆漿 → 萊爾富
        if (p.x < -176f && p.x > -300f && p.z > 80f && p.z < 262f) return 5f;              // 123 Energy Breakfast → 麥味登
        var q = new Vector2(p.x, p.z);
        float xp = q.x * Cos - (q.y - 150f) * Sin, zp = q.x * Sin + (q.y - 150f) * Cos;   // Daxue frame
        if (Mathf.Abs(p.x) < 22f && p.z >= 74f && p.z < 150f) return 2f;                 // 神農路 on to 大學路
        if (Mathf.Abs(xp) < 24f && zp > -6f && zp < RingZ + AvenueFar + 5f) return 2f;   // 大學路口, the roundabout, the gate
        return 1f;
    }

    // ── sidewalks and crosswalks for pedestrians (神農路 and the side streets near it) ──

    const float WalkX = 13.6f;   // walking line on 神農路's sidewalks (10.5–16.5: clear of the trees at 11.6 and the shop fronts)

    sealed class PedLine
    {
        public Vector2 A, B;
        public float HalfWidth = .9f;
        public int Crosswalk = -1;
        public Vector2 Shops;
    }

    sealed class CwDef
    {
        public string Name;
        public Vector2 A, B;
        public string Signal;     // junction key, or null
        public int Group;         // 0 = crosses the main road (神農路; at Daxue 大學路): goes on its red, 1 = crosses the side street
    }

    static void PedPlan(List<PedLine> lines, List<CwDef> cws)
    {
        // the two long lines along 神農路, broken where something joins them
        float[] stops =
        {
            139.5f,                     // crosswalk across 神農路 at Daxue Rd
            91.1f, 90.35f, 72.65f, 71.9f, // gate junction: crosswalk across 神農路 / side-street sidewalk, crosswalk across the side street (rounded corners since 2026/12/10: wait 1.25 m in, like C)
            8.6f, -8.6f,                // origin: crosswalk across 神農一街／二街 (rounded corners since 2026/12/10: wait 1.25 m in, like C)
            -58.25f, -59.5f, -82.5f, -83.75f,   // B (rounded corners since 2026/12/10, like C)
            // (T, the mid-block crosswalk at z -120 in front of 艾絲: nobody crosses there, 2026/12/9)
            -176.75f, -178f, -201f, -202.25f, // C (rounded corners: people wait 1.25 m in from the side street's edge, clear of the arc)
            -229.75f, -231f, -250f, -251.25f, // S (like C since 2026/12/9: rounded corners, no sidewalks on 三興路)
            -262f,
        };
        var sideCrossings = new (float z0, float z1, string sig, string name)[]
        {
            (90.35f, 72.65f, null, "校門路口橫向道路"), (8.6f, -8.6f, null, "原點側街"), (-59.5f, -82.5f, "B", "公園路北"),
            (-178f, -201f, "C", "公園路南"), (-231f, -250f, "S", "三興路"),
        };
        foreach (int s in new[] { -1, 1 })
        {
            for (int i = 0; i + 1 < stops.Length; i++)
            {
                float z0 = stops[i], z1 = stops[i + 1];
                var side = sideCrossings.FirstOrDefault(c => Mathf.Approximately(c.z0, z0) && Mathf.Approximately(c.z1, z1));
                var line = new PedLine { A = new Vector2(s * WalkX, z0), B = new Vector2(s * WalkX, z1) };
                if (side.name != null)
                {
                    cws.Add(new CwDef { Name = side.name + (s < 0 ? "_西" : "_東"), A = line.A, B = line.B, Signal = side.sig, Group = 1 });
                    line.Crosswalk = cws.Count - 1; line.HalfWidth = 1.4f;
                }
                else if (z0 - z1 > 3f) line.Shops = new Vector2(s, 0f);
                lines.Add(line);
            }
        }
        // crosswalks across 神農路
        var across = new (float z, string sig, string name)[]
        {
            (139.5f, "Daxue", "大學路口"), (91.1f, null, "校門路口_北"), (71.9f, null, "校門路口_南"), (-58.25f, "B", "B_北"), (-83.75f, "B", "B_南"),
            (-176.75f, "C", "C_北"), (-202.25f, "C", "C_南"), (-229.75f, "S", "S_北"), (-251.25f, "S", "S_南"),
        };
        foreach (var (z, sig, name) in across)
        {
            // at Daxue 神農路 is the side street: its crosswalk goes while 大學路 has green
            cws.Add(new CwDef { Name = name, A = new Vector2(-WalkX, z), B = new Vector2(WalkX, z), Signal = sig, Group = sig == "Daxue" ? 1 : 0 });
            lines.Add(new PedLine { A = new Vector2(-WalkX, z), B = new Vector2(WalkX, z), Crosswalk = cws.Count - 1, HalfWidth = 1.4f });
        }
        // side-street sidewalks (dead ends: people turn round)
        foreach (int s in new[] { -1, 1 })
        {
            lines.Add(new PedLine { A = new Vector2(s * WalkX, 91.1f), B = new Vector2(s * 60f, 91.1f), HalfWidth = .8f });
            lines.Add(new PedLine { A = new Vector2(s * WalkX, 71.9f), B = new Vector2(s * 60f, 71.9f), HalfWidth = .8f });
            // 三興路 has had no sidewalks since 2026/12/9: nobody walks along it
        }

        // 大學路 and the campus gate (Daxue frame): students walk out of the gate, past the roundabout, across 大學路 and
        // down the shop street. Sidewalks of 大學路 4 m wide: walking lines clear of the trees (z' -1.6 / 23.6).
        const float SouthWalk = -3.3f, NorthWalk = 24.8f, CrossX = 15.5f;   // crosswalks across 大學路 at x' ±15.5
        lines.Add(new PedLine { A = new Vector2(-WalkX, 139.5f), B = new Vector2(-WalkX, 150.5f) });
        lines.Add(new PedLine { A = new Vector2(-WalkX, 150.5f), B = DW(-CrossX, SouthWalk) });
        lines.Add(new PedLine { A = new Vector2(WalkX, 139.5f), B = DW(CrossX, SouthWalk) });
        foreach (int s in new[] { -1, 1 })
        {
            cws.Add(new CwDef { Name = s < 0 ? "大學路_西" : "大學路_東", A = DW(s * CrossX, SouthWalk), B = DW(s * CrossX, NorthWalk), Signal = "Daxue", Group = 0 });
            lines.Add(new PedLine { A = DW(s * CrossX, SouthWalk), B = DW(s * CrossX, NorthWalk), Crosswalk = cws.Count - 1, HalfWidth = 1.4f });
            lines.Add(new PedLine { A = DW(s * CrossX, SouthWalk), B = DW(s * 70f, SouthWalk), HalfWidth = .45f });
            lines.Add(new PedLine { A = DW(s * CrossX, NorthWalk), B = DW(s * 70f, NorthWalk), HalfWidth = .45f });
            // round the roundabout's plaza and through the covered walkway beside the gatehouse (columns at x' 19.5 / 24)
            lines.Add(new PedLine { A = DW(s * CrossX, NorthWalk), B = DW(s * 19f, 30f), HalfWidth = 1f });
            lines.Add(new PedLine { A = DW(s * 19f, 30f), B = DW(s * 19f, 55f), HalfWidth = 1.2f });
            lines.Add(new PedLine { A = DW(s * 19f, 55f), B = DW(s * 21f, 58f), HalfWidth = .9f });
            lines.Add(new PedLine { A = DW(s * 21f, 58f), B = DW(s * 21f, 92f), HalfWidth = .9f });
        }

        // west of 裕農路: the L of shops, 123 Energy Breakfast on 大學路 (x' -281, next to The Golden Spoon at 升學路) east to
        // the corner (the DHL building), then down 裕農路 to 麥味登 on the 文學路 corner (z 84.25 … 91). 大學路's sidewalk
        // here is 4 m too (line 1 m off the shop fronts at z' -4.25); 裕農路 has no sidewalks (2026/12/8): people walk on
        // the asphalt apron in front of the shops (x -183.75 … -180.5), 1 m off the fronts. Dead ends both: out of sight,
        // they've gone into a shop.
        const float YunongWalkX = -182.75f;
        var lCorner = DW((YunongWalkX - SouthWalk * Sin) / Cos, SouthWalk);
        lines.Add(new PedLine { A = DW(-281f, SouthWalk), B = lCorner, HalfWidth = .55f, Shops = new Vector2(-Sin, -Cos) });
        lines.Add(new PedLine { A = lCorner, B = new Vector2(YunongWalkX, 86.5f), HalfWidth = .55f, Shops = new Vector2(-1f, 0f) });
    }

    // ═════════════════════════ network ═════════════════════════

    sealed class Node
    {
        public Vector2 Pos;
        public string Key;
        public bool UTurn;
        public readonly List<(Road r, float u)> Roads = new List<(Road, float)>();
        // lanes coming in / going out per arm (road, side): index = lane index
        public readonly Dictionary<(Road, int), int[]> In = new Dictionary<(Road, int), int[]>();
        public readonly Dictionary<(Road, int), int[]> Out = new Dictionary<(Road, int), int[]>();
        public int Index;
    }

    static TrafficNetwork BuildNetwork(out string report)
    {
        var roads = Roads();
        var nodes = new List<Node>();
        Node NodeAt(Vector2 p)
        {
            var n = nodes.FirstOrDefault(o => Vector2.Distance(o.Pos, p) < 3f);
            if (n == null) { n = new Node { Pos = p, Key = NodeKey(p) }; nodes.Add(n); }
            return n;
        }
        void AddRoad(Node n, Road r, float u) { if (!n.Roads.Any(o => o.r == r)) n.Roads.Add((r, u)); }

        // junctions: where two centre lines meet (end points count, a little slack)
        for (int i = 0; i < roads.Count; i++)
            for (int k = i + 1; k < roads.Count; k++)
                if (Intersect(roads[i], roads[k], out float ui, out float uk))
                {
                    var p = roads[i].At(ui);
                    var n = NodeAt(p);
                    AddRoad(n, roads[i], ui); AddRoad(n, roads[k], uk);
                }
        foreach (var r in roads)
        {
            if (r.EndA == End.UTurn) { var n = NodeAt(r.A); n.UTurn = true; AddRoad(n, r, 0f); }
            if (r.EndB == End.UTurn) { var n = NodeAt(r.B); n.UTurn = true; AddRoad(n, r, r.Length); }
        }
        for (int i = 0; i < nodes.Count; i++) nodes[i].Index = i;

        var segs = new List<TrafficNetwork.Segment>();
        var problems = new List<string>();

        // lanes between consecutive junctions (or the map edge) on each road
        foreach (var r in roads)
        {
            var stops = nodes.SelectMany(n => n.Roads.Where(o => o.r == r).Select(o => (n, o.u))).OrderBy(o => o.u).ToList();
            var pts = new List<(Node n, float u)>();
            if (stops.Count == 0 || stops[0].u > .5f) pts.Add((null, 0f));
            pts.AddRange(stops);
            if (pts[pts.Count - 1].u < r.Length - .5f) pts.Add((null, r.Length));
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                var (n0, u0) = pts[i];
                var (n1, u1) = pts[i + 1];
                foreach (int dir in new[] { 1, -1 })
                {
                    // dir 1: from n0 (leaving on its +1 arm) to n1 (arriving on its -1 arm)
                    var from = dir > 0 ? n0 : n1; var to = dir > 0 ? n1 : n0;
                    float uf = dir > 0 ? u0 : u1, ut = dir > 0 ? u1 : u0;
                    int fromSide = dir > 0 ? 1 : -1, toSide = -fromSide;
                    float start = from == null ? 0f : Mathf.Max(Stop(r, from, fromSide) - .7f, from.UTurn ? 4f : 3f);
                    float stop = to == null ? 0f : Stop(r, to, toSide);
                    float a = uf + dir * start, b = ut - dir * stop;
                    if ((b - a) * dir < 3f) { problems.Add($"{r.Name} {from?.Key}→{to?.Key} 太短"); continue; }
                    Vector2 d2 = r.Dir * dir, right = new Vector2(d2.y, -d2.x);
                    var ids = new int[r.Lanes.Length];
                    for (int li = 0; li < r.Lanes.Length; li++)
                    {
                        Vector2 p0 = r.At(a) + right * r.Lanes[li], p1 = r.At(b) + right * r.Lanes[li];
                        var sg = new TrafficNetwork.Segment
                        {
                            name = $"{r.Name}_{from?.Key ?? "邊界"}→{to?.Key ?? "邊界"}_{li}",
                            speed = r.Speed, laneIndex = li, laneCount = r.Lanes.Length, rank = r.Rank,
                            node = to?.Index ?? -1, sink = to == null,
                            signalGroup = to != null && Signalled(to.Key) ? (r.Name == MainRoadAt(to.Key) ? 0 : 1) : -1,
                            // 大學路's two middle lanes (between the islands): no scooters, they keep to the side lanes (小組決定 2026/12/10)
                            noScooter = r.Name == "大學路" && li == 0,
                        };
                        SetLine(sg, Line(p0, p1, 4f));
                        ids[li] = segs.Count; segs.Add(sg);
                    }
                    if (from != null) from.Out[(r, fromSide)] = ids;
                    if (to != null) to.In[(r, toSide)] = ids;
                }
            }
        }

        // the roundabout / campus gate: one lane in, one lane out, joined to the 大學路 junction
        {
            var daxue = nodes.First(n => n.Key == "Daxue");
            var arm = new Road { Name = "圓環", Rank = 1, Speed = 6f, Lanes = new[] { 0f }, Hw = 5f };
            daxue.Roads.Add((arm, 0f));
            var into = new TrafficNetwork.Segment
            {
                name = "圓環_進校園", speed = arm.Speed, laneIndex = 0, laneCount = 1, rank = 3, node = -1, sink = true, signalGroup = -1,
                noScooter = true,   // 機車不能進校園 (小組決定): bicycles, e-bikes and cars only
            };
            SetLine(into, CampusInPath());
            daxue.Out[(arm, 1)] = new[] { segs.Count }; segs.Add(into);
            var outOf = new TrafficNetwork.Segment
            {
                name = "圓環_出校園", speed = arm.Speed, laneIndex = 0, laneCount = 1, rank = 3, node = daxue.Index, signalGroup = 1,   // the cross street's phase, with 神農路
                noScooter = true,
            };
            SetLine(outOf, CampusOutPath());
            daxue.In[(arm, 1)] = new[] { segs.Count }; segs.Add(outOf);
        }

        // ways through each junction
        int connections = 0;
        foreach (var n in nodes)
        {
            bool signal = Signalled(n.Key);
            int maxRank = n.Roads.Max(o => o.r.Rank);
            var byLane = new Dictionary<int, List<int>>();
            foreach (var inArm in n.In)
            {
                var (r, side) = inArm.Key;
                var lanes = inArm.Value;
                for (int li = 0; li < lanes.Length; li++)
                {
                    var lin = segs[lanes[li]];
                    Vector3 hin = Last(lin) - lin.p[lin.p.Length - 2]; hin.y = 0f; hin.Normalize();
                    var outs = new List<int>();
                    var options = new List<((Road, int) arm, int[] targets, Vector3 hout, Turn turn)>();
                    foreach (var outArm in n.Out)
                    {
                        bool same = outArm.Key.Item1 == r && outArm.Key.Item2 == side;
                        if (same && !n.UTurn) continue;
                        var t0 = segs[outArm.Value[0]];
                        Vector3 h = t0.p[1] - t0.p[0]; h.y = 0f; h.Normalize();
                        float ang = Vector3.SignedAngle(hin, h, Vector3.up);
                        options.Add((outArm.Key, outArm.Value, h, same ? Turn.UTurn : Mathf.Abs(ang) < 35f ? Turn.Straight : ang > 0f ? Turn.Right : Turn.Left));
                    }
                    var chosen = options.Where(o => Allowed(n, r, li, lanes.Length, o.turn)).ToList();
                    // nothing marked for this lane here (e.g. a corner with only one way on): straight on if there is one, else what there is
                    if (chosen.Count == 0 && n.Key != "Origin")
                        chosen = options.Any(o => o.turn == Turn.Straight) ? options.Where(o => o.turn == Turn.Straight).ToList() : options;
                    // a left turn goes into the inner lane; into 大學路 also into its side lane, the only one a scooter may use
                    var moves = new List<((Road, int) outKey, int[] targets, Vector3 hout, Turn turn, int ti)>();
                    foreach (var (outKey, targets, hout, turn) in chosen)
                    {
                        moves.Add((outKey, targets, hout, turn, turn == Turn.Left || turn == Turn.UTurn ? 0 : turn == Turn.Right ? targets.Length - 1 : Mathf.Min(li, targets.Length - 1)));
                        if (turn == Turn.Left && outKey.Item1.Name == "大學路" && targets.Length > 1) moves.Add((outKey, targets, hout, turn, targets.Length - 1));
                    }
                    foreach (var (outKey, targets, hout, turn, ti) in moves)
                    {
                        var lout = segs[targets[ti]];
                        bool major = signal || r.Rank == maxRank;
                        var c = new TrafficNetwork.Segment
                        {
                            name = $"{n.Key}_{r.Name}_{li}_{turn}_{outKey.Item1.Name}{(ti > 0 && turn == Turn.Left ? "_外側" : "")}",
                            connection = true, node = n.Index, turn = turn,
                            level = major ? (turn == Turn.Left || turn == Turn.UTurn ? 1 : 2) : 0,
                            next = new[] { targets[ti] },
                        };
                        SetLine(c, Curve(Last(lin), hin, lout.p[0], hout, turn));
                        float minR = MinRadius(c.p);
                        c.speed = Mathf.Clamp(Mathf.Sqrt(2.6f * minR), 2.5f, Mathf.Min(lin.speed, lout.speed));
                        outs.Add(segs.Count); segs.Add(c); connections++;
                    }
                    if (outs.Count == 0) problems.Add($"{lin.name} 沒有出口");
                    lin.next = outs.ToArray();
                    byLane[lanes[li]] = outs;
                }
            }
            // which of them cross or merge
            var all = byLane.SelectMany(kv => kv.Value.Select(c => (lane: kv.Key, c))).ToList();
            var conf = all.ToDictionary(x => x.c, x => new List<(int other, float s, float os)>());
            for (int i = 0; i < all.Count; i++)
                for (int k = i + 1; k < all.Count; k++)
                {
                    if (all[i].lane == all[k].lane) continue;
                    var A = segs[all[i].c]; var Bc = segs[all[k].c];
                    if (Closest(A, Bc, out float sa, out float sb) > 2.1f) continue;
                    conf[all[i].c].Add((all[k].c, sa, sb));
                    conf[all[k].c].Add((all[i].c, sb, sa));
                }
            foreach (var kv in conf)
            {
                var sg = segs[kv.Key];
                sg.conflicts = kv.Value.Select(x => x.other).ToArray();
                sg.conflictS = kv.Value.Select(x => x.s).ToArray();
                sg.conflictOtherS = kv.Value.Select(x => x.os).ToArray();
            }
        }
        foreach (var sg in segs) sg.next ??= new int[0];

        // pedestrians
        var lines = new List<PedLine>();
        var cwDefs = new List<CwDef>();
        PedPlan(lines, cwDefs);
        var pedNodes = new List<Vector2>();
        int PedNode(Vector2 p)
        {
            for (int i = 0; i < pedNodes.Count; i++) if (Vector2.Distance(pedNodes[i], p) < .3f) return i;
            pedNodes.Add(p); return pedNodes.Count - 1;
        }
        var edges = new List<TrafficNetwork.PedEdge>();
        foreach (var l in lines)
        {
            var e = new TrafficNetwork.PedEdge
            {
                a = PedNode(l.A), b = PedNode(l.B), crosswalk = l.Crosswalk, halfWidth = l.HalfWidth,
                shopSide = new Vector3(l.Shops.x, 0f, l.Shops.y),
            };
            var pts = Line(l.A, l.B, 1f);
            for (int i = 0; i < pts.Count; i++) pts[i] = Ground(pts[i], .4f, out _);
            e.p = pts.ToArray(); e.d = Cumulative(e.p); e.length = e.d[e.d.Length - 1];
            edges.Add(e);
        }
        var pnodes = pedNodes.Select((p, i) => new TrafficNetwork.PedNode
        {
            pos = Ground(new Vector3(p.x, 0f, p.y), .4f, out _),
            edges = Enumerable.Range(0, edges.Count).Where(k => edges[k].a == i || edges[k].b == i).ToArray(),
        }).ToArray();
        var cws = cwDefs.Select(c => new TrafficNetwork.Crosswalk
        {
            name = c.Name, center = new Vector3((c.A.x + c.B.x) / 2f, 0f, (c.A.y + c.B.y) / 2f), roadGroup = c.Group,
            signalNode = c.Signal == null ? -1 : nodes.First(n => n.Key == c.Signal).Index,
        }).ToArray();

        // where vehicles drive over the crosswalks
        foreach (var sg in segs)
        {
            var hit = new List<(int cw, float s)>();
            for (int k = 0; k < cwDefs.Count; k++)
            {
                var cw = cwDefs[k];
                // where the segment crosses the crosswalk's middle line, then back to the near edge of the 4 m band (along
                // the lane, longer when it crosses at a slant): vehicles letting people over stop short of the band.
                // (Taking the first of the line's points, 4 m apart, within 2.6 m of the middle put that on the far half
                // for some lanes: they stopped on the crosswalk, and the people waiting wouldn't step out in front of them.)
                Vector2 ab = cw.B - cw.A; float len = ab.magnitude; Vector2 dir = ab / Mathf.Max(len, 1e-4f), nrm = new Vector2(-dir.y, dir.x);
                for (int i = 1; i < sg.p.Length; i++)
                {
                    Vector2 q0 = new Vector2(sg.p[i - 1].x, sg.p[i - 1].z), q1 = new Vector2(sg.p[i].x, sg.p[i].z);
                    float sd0 = Vector2.Dot(q0 - cw.A, nrm), sd1 = Vector2.Dot(q1 - cw.A, nrm);
                    if (!(sd0 <= 0f && sd1 > 0f) && !(sd0 >= 0f && sd1 < 0f)) continue;
                    float t = sd0 / (sd0 - sd1);
                    Vector2 x = Vector2.Lerp(q0, q1, t);
                    float along = Vector2.Dot(x - cw.A, dir);
                    if (along < -.5f || along > len + .5f) continue;
                    float cos = Mathf.Abs(Vector2.Dot((q1 - q0).normalized, nrm));
                    float sLine = Mathf.Lerp(sg.d[i - 1], sg.d[i], t);
                    hit.Add((k, Mathf.Max(0f, sLine - 2f / Mathf.Max(cos, .5f))));
                    break;
                }
            }
            sg.crosswalks = hit.Select(h => h.cw).ToArray();
            sg.crosswalkS = hit.Select(h => h.s).ToArray();
        }

        // heights from the road surface, and a check that every lane stays on the asphalt
        int offRoad = 0;
        foreach (var sg in segs)
        {
            for (int i = 0; i < sg.p.Length; i++)
            {
                sg.p[i] = Ground(sg.p[i], Mathf.Max(.3f, sg.p[i].y + .3f), out bool ok);
                if (!ok && !sg.connection) { offRoad++; if (offRoad <= 12) problems.Add($"{sg.name} 在 ({sg.p[i].x:F1}, {sg.p[i].z:F1}) 壓到路緣或分隔島"); }
            }
            sg.d = Cumulative(sg.p); sg.length = sg.d[sg.d.Length - 1];
        }

        foreach (var sg in segs) sg.busy = Busy(sg.p[sg.p.Length / 2]);
        foreach (var sg in segs) if (sg.name == "圓環_進校園" || sg.name == "圓環_出校園") sg.bikeShift = CampusBikeShift(sg);
        foreach (var e in edges) e.busy = PedBusy(e.p[e.p.Length / 2]);
        var spots = ParkSpots(segs, edges, pnodes, out string parkReport);

        var net = ScriptableObject.CreateInstance<TrafficNetwork>();
        net.segments = segs.ToArray();
        net.nodes = nodes.Select(n => new TrafficNetwork.Node { name = n.Key, pos = new Vector3(n.Pos.x, 0f, n.Pos.y), signal = Signalled(n.Key) }).ToArray();
        net.crosswalks = cws;
        net.pedNodes = pnodes;
        net.pedEdges = edges.ToArray();
        net.parkSpots = spots;

        net.name = System.IO.Path.GetFileNameWithoutExtension(NetworkPath);   // CopySerialized copies the name too
        var existing = AssetDatabase.LoadAssetAtPath<TrafficNetwork>(NetworkPath);
        if (existing) { EditorUtility.CopySerialized(net, existing); Object.DestroyImmediate(net); net = existing; EditorUtility.SetDirty(net); }
        else AssetDatabase.CreateAsset(net, NetworkPath);
        AssetDatabase.SaveAssets();

        report = (problems.Count == 0 ? "路網檢查：沒有問題。" : "路網檢查發現問題：\n" + string.Join("\n", problems)) + parkReport;
        if (problems.Count > 0) Debug.LogWarning(report);
        return net;
    }

    static bool Intersect(Road a, Road b, out float ua, out float ub)
    {
        ua = ub = 0f;
        Vector2 da = a.Dir, db = b.Dir;
        float den = da.x * db.y - da.y * db.x;
        if (Mathf.Abs(den) < 1e-4f) return false;
        Vector2 w = b.A - a.A;
        ua = (w.x * db.y - w.y * db.x) / den;
        ub = (w.x * da.y - w.y * da.x) / den;
        return ua > -.6f && ua < a.Length + .6f && ub > -.6f && ub < b.Length + .6f;
    }

    static List<Vector3> Line(Vector2 a, Vector2 b, float step)
    {
        int n = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / step));
        var pts = new List<Vector3>();
        for (int i = 0; i <= n; i++) { var p = Vector2.Lerp(a, b, i / (float)n); pts.Add(new Vector3(p.x, .02f, p.y)); }
        return pts;
    }

    static List<Vector3> Curve(Vector3 p0, Vector3 h0, Vector3 p3, Vector3 h1, Turn turn)
    {
        float chord = Vector3.Distance(p0, p3);
        float k = turn == Turn.Straight ? chord / 3f : turn == Turn.UTurn ? chord * .9f + 2.5f : chord * .42f;
        float k0 = k, k1 = k;
        if (turn == Turn.Left || turn == Turn.Right)
        {
            // keep each handle short of where the two tangents meet: a long handle on a lopsided turn (long run along
            // one road, short step into the other) made the curve bow the wrong way first, e.g. 1 m towards the refuge
            // islands on 大學路 before turning into the roundabout (2026/12/9). Even turns are unchanged (.42 chord < .9 reach)
            float den = h0.x * h1.z - h0.z * h1.x;
            if (Mathf.Abs(den) > .05f)
            {
                Vector3 d = p3 - p0;
                float a = (d.x * h1.z - d.z * h1.x) / den, b = (h0.x * d.z - h0.z * d.x) / den;   // p0 + a h0 = p3 - b h1
                if (a > 0f && b > 0f) { k0 = Mathf.Min(k, .9f * a); k1 = Mathf.Min(k, .9f * b); }
            }
        }
        Vector3 p1 = p0 + h0 * k0, p2 = p3 - h1 * k1;
        int n = Mathf.Max(4, Mathf.CeilToInt((chord + k) / 1f));
        var pts = new List<Vector3>();
        for (int i = 0; i <= n; i++)
        {
            float t = i / (float)n, u = 1f - t;
            pts.Add(u * u * u * p0 + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * p3);
        }
        return pts;
    }

    static float MinRadius(Vector3[] p)
    {
        float best = 1e6f;
        for (int i = 1; i + 1 < p.Length; i++)
        {
            Vector3 a = p[i - 1], b = p[i], c = p[i + 1];
            float ab = Vector3.Distance(a, b), bc = Vector3.Distance(b, c), ca = Vector3.Distance(c, a);
            float area = Vector3.Cross(b - a, c - a).magnitude / 2f;
            if (area < 1e-5f) continue;
            best = Mathf.Min(best, ab * bc * ca / (4f * area));
        }
        return best;
    }

    static float Closest(TrafficNetwork.Segment a, TrafficNetwork.Segment b, out float sa, out float sb)
    {
        float best = 1e9f; sa = sb = 0f;
        for (int i = 0; i < a.p.Length; i++)
            for (int k = 0; k < b.p.Length; k++)
            {
                float dx = a.p[i].x - b.p[k].x, dz = a.p[i].z - b.p[k].z, d = dx * dx + dz * dz;
                if (d < best) { best = d; sa = a.d[i]; sb = b.d[k]; }
            }
        return Mathf.Sqrt(best);
    }

    static float DistToSeg(Vector2 p, Vector2 a, Vector2 b, out float along)
    {
        Vector2 ab = b - a; float len = ab.magnitude;
        Vector2 dir = ab / Mathf.Max(len, 1e-4f);
        along = Vector2.Dot(p - a, dir);
        return Vector2.Distance(p, a + dir * Mathf.Clamp(along, 0f, len));
    }

    static void SetLine(TrafficNetwork.Segment s, List<Vector3> pts)
    {
        s.p = pts.ToArray(); s.d = Cumulative(s.p); s.length = s.d[s.d.Length - 1];
    }

    static float[] Cumulative(Vector3[] p)
    {
        var d = new float[p.Length];
        for (int i = 1; i < p.Length; i++) d[i] = d[i - 1] + Vector3.Distance(p[i - 1], p[i]);
        return d;
    }

    static Vector3 Last(TrafficNetwork.Segment s) => s.p[s.p.Length - 1];

    // ═════════════════════════ lunch parking (大吃) ═════════════════════════
    // 小組 2026/12/11：學生騎腳踏車到大吃，騎上人行道停在店門口買午餐，再騎回學校。Spots in the storefront band (|x| 15–16.5,
    // the red tiles) of 神農路's shop sidewalks from the gate junction to 三興路, at right angles to the road, nose to the
    // shop. Kept only where a way in from the outer lane and a way back out to it (TrafficNetwork.PathPoint, as the
    // bicycles ride it) clear everything standing there: trees, lamps, signal poles, planters, benches and the scooters
    // parked in the bays along the kerb (renderers as well as colliders: the planters' shrubs have none). Straight up from
    // the lane where the kerb is open; where it is lined with parked scooters, through a gap between them and along the
    // sidewalk (the way in through a gap behind the spot, the way out through one ahead).
    const float ParkStep = .85f, ParkInset = 2.05f;   // spacing along the sidewalk; band middle out from the people's line (|x| 13.6)
    const float ParkHalfLen = .88f, ParkHalfW = .36f;
    // right of the outer lane's middle (神農路, x 7): the gutter (x 10.2), the kerb strip's middle and inner side (the bays,
    // trees and lamps: x 10.25–12.5), the people's line (x 13.6)
    const float LatGutter = 3.2f, LatStrip = 4.4f, LatStripIn = 5.6f, LatWalk = 6.6f;

    static TrafficNetwork.ParkSpot[] ParkSpots(List<TrafficNetwork.Segment> segs, List<TrafficNetwork.PedEdge> edges,
        TrafficNetwork.PedNode[] pnodes, out string report)
    {
        Physics.SyncTransforms();
        bool Skip(Component c) => c.GetComponentInParent<TrafficSystem>() || c.GetComponentInParent<MotorcycleController>() || c.GetComponentInParent<Camera>();
        bool Near(Bounds b) => Mathf.Abs(b.center.x) < 19f && Mathf.Abs(b.center.x) > 7f && b.center.z > -272f && b.center.z < 80f;
        // things standing up (above the kerb), not ground and not buildings
        bool Standing(Bounds b) => b.size.x < 6f && b.size.z < 6f && b.max.y > .24f && b.size.y > .08f && b.min.y < 1.4f;
        var all = new List<Bounds>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
            if (r.enabled && !(r is ParticleSystemRenderer) && Near(r.bounds) && Standing(r.bounds) && !Skip(r)) all.Add(r.bounds);
        foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude))
            if (c.enabled && !c.isTrigger && Near(c.bounds) && Standing(c.bounds) && !Skip(c)) all.Add(c.bounds);
        var obstacles = new List<Bounds>();   // those near the spot being looked at

        bool Clear(Vector3 q, List<Bounds> obs)
        {
            foreach (var b in obs)
            {
                float dx = Mathf.Max(b.min.x - q.x, 0f, q.x - b.max.x), dz = Mathf.Max(b.min.z - q.z, 0f, q.z - b.max.z);
                if (dx * dx + dz * dz < ParkHalfW * ParkHalfW) return false;
            }
            return true;
        }
        // a bicycle's footprint at p, pointing f: circles along its length
        bool Free(Vector3 p, Vector3 f)
        {
            f.y = 0f; f = f.sqrMagnitude > 1e-6f ? f.normalized : Vector3.forward;
            for (float a = -ParkHalfLen + ParkHalfW; a <= ParkHalfLen - ParkHalfW + .01f; a += .3f)
                if (!Clear(p + f * a, obstacles)) return false;
            return true;
        }
        bool PathFree(List<Vector3> pts, Vector3 before, Vector3 after)
        {
            var arr = pts.ToArray();
            int n = arr.Length;
            Vector3 prev = arr[0];
            for (int i = 1; i <= (n - 1) * 12; i++)
            {
                Vector3 q = TrafficNetwork.PathPoint(arr, n, before, after, i / 12f);
                if (!Free(q, q - prev)) return false;
                prev = q;
            }
            return true;
        }

        // the outer lanes of 神農路 (bicycles keep to them), and the people's waiting places at the crosswalks (kept clear)
        var outer = Enumerable.Range(0, segs.Count).Where(i => !segs[i].connection && segs[i].name.StartsWith("神農路_")
            && segs[i].laneIndex == segs[i].laneCount - 1).ToArray();
        var waits = new List<Vector3>();
        foreach (var e in edges) if (e.crosswalk >= 0) { waits.Add(pnodes[e.a].pos); waits.Add(pnodes[e.b].pos); }

        Vector3 Right(Vector3 d) => new Vector3(d.z, 0f, -d.x).normalized;
        // a point beside lane ln: s along it, lat to its right (on the road's height; the bicycles find the ground themselves)
        Vector3 W(TrafficNetwork.Segment ln, float s, float lat)
        {
            int h = 0;
            Vector3 p = TrafficNetwork.Sample(ln.p, ln.d, s, ref h, out Vector3 d);
            return p + Right(d) * lat;
        }
        Vector3 Dir(TrafficNetwork.Segment ln, float s) { int h = 0; TrafficNetwork.Sample(ln.p, ln.d, s, ref h, out Vector3 d); d.y = 0f; return d.normalized; }

        // per lane, where a bicycle fits through the kerb strip (along the lane): the middle of each gap, every 2 m in long ones
        var gapCache = new Dictionary<int, List<float>>();
        List<float> Gaps(int li)
        {
            if (gapCache.TryGetValue(li, out var g)) return g;
            g = new List<float>();
            var ln = segs[li];
            var near = all.Where(b => ln.p.Any(p => Mathf.Abs(p.x - b.center.x) < 12f && Mathf.Abs(p.z - b.center.z) < 12f)).ToList();
            float runStart = -1f;
            for (float s = 2f; s <= ln.length - 2f + .001f; s += .1f)
            {
                bool free = Clear(W(ln, s, LatGutter + .2f), near) && Clear(W(ln, s, LatStrip), near) && Clear(W(ln, s, LatStripIn - .2f), near);
                bool last = s + .1f > ln.length - 2f;
                if (free && runStart < 0f) runStart = s;
                if ((!free || last) && runStart >= 0f)
                {
                    float runEnd = free ? s : s - .1f;
                    if (runEnd - runStart < 2.5f) g.Add((runStart + runEnd) / 2f);
                    else for (float m = runStart + .5f; m <= runEnd - .5f; m += 2f) g.Add(m);
                    runStart = -1f;
                }
            }
            gapCache[li] = g;
            return g;
        }

        var spots = new List<TrafficNetwork.ParkSpot>();
        int tried = 0, blocked = 0, viaGap = 0;
        foreach (var e in edges)
        {
            if (e.crosswalk >= 0 || e.shopSide == Vector3.zero) continue;
            Vector3 mid = e.p[e.p.Length / 2];
            if (Mathf.Abs(mid.x) > 20f || mid.z < -250f || mid.z > 74f) continue;   // 大吃: the gate junction to 三興路
            int hint = 0;
            for (float t = 1.2f; t <= e.length - 1.2f; t += ParkStep)
            {
                Vector3 baseP = TrafficNetwork.Sample(e.p, e.d, t, ref hint, out _);
                if (waits.Any(w => FlatDistance(w, baseP) < 3.5f)) continue;
                tried++;
                Vector3 face = e.shopSide.normalized;
                Vector3 pos = Ground(baseP + face * ParkInset, .5f, out _);
                obstacles.Clear();
                foreach (var b in all) if (Mathf.Abs(b.center.z - pos.z) < 18f && Mathf.Abs(b.center.x - pos.x) < 14f) obstacles.Add(b);
                if (!Free(pos, face)) { blocked++; continue; }

                // the lane it's ridden in from: the nearest outer lane with the spot on its right
                int lane = -1; float best = 12f, sAt = 0f;
                foreach (int li in outer)
                {
                    var sg = segs[li];
                    for (int k = 1; k < sg.p.Length; k++)
                    {
                        Vector3 a = sg.p[k - 1], b = sg.p[k], ab = b - a; ab.y = 0f;
                        float len = ab.magnitude; if (len < 1e-4f) continue;
                        Vector3 dirK = ab / len;
                        float u = Mathf.Clamp(Vector3.Dot(pos - a, dirK), 0f, len);
                        Vector3 q = a + dirK * u;
                        float dd = FlatDistance(q, pos);
                        if (dd >= best || Vector3.Dot(Right(dirK), pos - q) <= 0f) continue;
                        best = dd; lane = li; sAt = sg.d[k - 1] + u;
                    }
                }
                if (lane < 0) { blocked++; continue; }
                var ln = segs[lane];
                float latS = Vector3.Dot(pos - W(ln, sAt, 0f), Right(Dir(ln, sAt)));
                var gaps = Gaps(lane);
                bool gapUsed = false;

                // in: straight up from the lane, else through a gap behind the spot (the nearest first) and along the sidewalk
                List<Vector3> inPts = null; float inS = 0f;
                Vector3 inAfter = pos + face * 3f;
                foreach (float back in new[] { 3f, 4.5f, 6f })
                {
                    float s0 = sAt - back;
                    if (s0 < 2f) break;
                    var pts = new List<Vector3> { W(ln, s0, TrafficNetwork.ParkLaneLat), W(ln, sAt, latS - 2f), pos };
                    if (PathFree(pts, pts[0] - Dir(ln, s0) * 4f, inAfter)) { inPts = pts; inS = s0; break; }
                }
                if (inPts == null)
                    foreach (float g in gaps.Where(g => sAt - g >= .8f && sAt - g <= 12f).OrderByDescending(g => g))
                    {
                        float s0 = g - 3f;
                        if (s0 < 2f) continue;
                        var pts = new List<Vector3> { W(ln, s0, TrafficNetwork.ParkLaneLat), W(ln, g - .35f, LatGutter), W(ln, g, LatStrip), W(ln, g + .35f, LatStripIn) };
                        if (sAt - g > 2.6f) { pts.Add(W(ln, g + 1.3f, LatWalk)); pts.Add(W(ln, sAt - 1.3f, LatWalk)); }
                        pts.Add(pos);
                        if (PathFree(pts, pts[0] - Dir(ln, s0) * 4f, inAfter)) { inPts = pts; inS = s0; gapUsed = true; break; }
                    }
                if (inPts == null) { blocked++; continue; }

                // out: pushed back off the spot, then down to the lane ahead, else along the sidewalk to a gap ahead
                Vector3 back0 = pos - face * TrafficNetwork.ParkBackUp;
                if (!Free(Vector3.Lerp(pos, back0, .5f), face) || !Free(back0, face)) { blocked++; continue; }
                List<Vector3> outPts = null; float outS = 0f;
                Vector3 outBefore = back0 + face * 2f;
                foreach (float ahead in new[] { 3.5f, 5f, 6.5f })
                {
                    float s1 = sAt + ahead;
                    if (s1 > ln.length - 2f) break;
                    var pts = new List<Vector3> { back0, W(ln, sAt + 1.4f, latS - 3f), W(ln, s1, TrafficNetwork.ParkLaneLat) };
                    if (PathFree(pts, outBefore, pts[pts.Count - 1] + Dir(ln, s1) * 4f)) { outPts = pts; outS = s1; break; }
                }
                if (outPts == null)
                    foreach (float g in gaps.Where(g => g - sAt >= 1.2f && g - sAt <= 14f).OrderBy(g => g))
                    {
                        float s1 = g + 3f;
                        if (s1 > ln.length - 2f) break;
                        var pts = new List<Vector3> { back0 };
                        if (g - sAt > 2.6f) { pts.Add(W(ln, sAt + 1.3f, LatWalk)); pts.Add(W(ln, g - 1.3f, LatWalk)); }
                        pts.Add(W(ln, g - .35f, LatStripIn)); pts.Add(W(ln, g, LatStrip)); pts.Add(W(ln, g + .35f, LatGutter));
                        pts.Add(W(ln, s1, TrafficNetwork.ParkLaneLat));
                        if (PathFree(pts, outBefore, pts[pts.Count - 1] + Dir(ln, s1) * 4f)) { outPts = pts; outS = s1; gapUsed = true; break; }
                    }
                if (outPts == null) { blocked++; continue; }
                if (gapUsed) viaGap++;
                spots.Add(new TrafficNetwork.ParkSpot
                {
                    pos = pos, face = face, lane = lane, inS = inS, outS = outS, inPts = inPts.ToArray(), outPts = outPts.ToArray(),
                });
            }
        }
        report = $"\n大吃午餐停車位：{spots.Count} 個（其中 {viaGap} 個要從機車停車格之間的空隙上下人行道；試了 {tried} 個位置，{blocked} 個被擋住或進出不了）。";
        return spots.ToArray();
    }

    static float FlatDistance(Vector3 a, Vector3 b) { float x = a.x - b.x, z = a.z - b.z; return Mathf.Sqrt(x * x + z * z); }

    // the ground under p: the highest surface below `maxY`; ok = it's at road level (not a kerb, island or sidewalk)
    static Vector3 Ground(Vector3 p, float maxY, out bool ok)
    {
        var hits = Physics.RaycastAll(new Vector3(p.x, maxY + 2f, p.z), Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.NegativeInfinity;
        foreach (var h in hits)
            if (h.point.y <= maxY && h.normal.y > .7f && h.point.y > best && !h.collider.GetComponentInParent<TrafficSystem>()) best = h.point.y;
        float lift = p.y > .1f ? p.y : 0f;   // points laid out on a raised deck (the campus bridge) say how high it is
        ok = best > lift - .2f && best < lift + .1f;
        return new Vector3(p.x, float.IsNegativeInfinity(best) || best < -.5f ? .02f : best, p.z);
    }

    // ═════════════════════════ materials ═════════════════════════

    static Material atlasMat, glowRed, glowAmber, taxiYellow;
    static Material[] carPaints, scooterPaints, outfits;
    static Texture2D atlasTex;

    // vehicle atlas cells (4 × 4)
    const int Glass = 0, Tire = 1, Rim = 2, Trim = 3, Headlight = 4, Taillight = 5, Plate = 6, BlackPlastic = 7,
        Bed = 8, Seat = 9, Amber = 10, TaxiSign = 12, Floor = 13;
    static readonly int[] AtlasColors =
    {
        0x1B242C, 0x1A1B1D, 0xC9CDD2, 0x3A3D42,
        0xE8EDF2, 0x8A0F12, 0xF2F2EE, 0x26282B,
        0x8B9097, 0x1E1E20, 0xD98A1C, 0x2C2E31,
        0xF6F6F2, 0x2F3236, 0xA8ADB3, 0x6B6F75,
    };
    // metallic, smoothness of each cell: glass, rubber, chrome, trim / lens, tail lens, plate, plastic /
    // bed, seat leather, amber lens, dark frame / taxi sign, floor mat, alloy, spare
    static readonly Vector2[] AtlasGloss =
    {
        new Vector2(.35f, .95f), new Vector2(0f, .12f), new Vector2(.9f, .9f), new Vector2(.3f, .5f),
        new Vector2(.5f, .95f), new Vector2(0f, .92f), new Vector2(0f, .3f), new Vector2(0f, .3f),
        new Vector2(.3f, .45f), new Vector2(0f, .35f), new Vector2(0f, .9f), new Vector2(.2f, .45f),
        new Vector2(0f, .5f), new Vector2(0f, .2f), new Vector2(.7f, .7f), new Vector2(0f, .45f),
    };
    // outfit cells (4 × 2): shirt, trousers, skin, hair / shoes, helmet, visor, bag
    const int Shirt = 0, Pants = 1, Skin = 2, Hair = 3, Shoes = 4, Helmet = 5, Visor = 6;

    static Color C(int hex) => new Color(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f);

    static Material Mat(string name, Color c, float smooth, Texture2D tex = null, Color? glow = null)
    {
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", 0f);
        m.SetTexture("_BaseMap", tex);
        if (glow.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", glow.Value);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        else m.DisableKeyword("_EMISSION");
        EditorUtility.SetDirty(m);
        return m;
    }

    static Texture2D Palette(string name, int w, int h, Color[] cells, bool linear = false)
    {
        string path = $"{DataDir}/{name}.asset";
        var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (!t || t.width != w || t.height != h || t.isDataSRGB == linear)
        {
            if (t) AssetDatabase.DeleteAsset(path);
            t = new Texture2D(w, h, TextureFormat.RGBA32, false, linear) { name = name };
            AssetDatabase.CreateAsset(t, path);
        }
        t.filterMode = FilterMode.Point;
        t.wrapMode = TextureWrapMode.Clamp;
        t.SetPixels(cells);
        t.Apply(false);
        EditorUtility.SetDirty(t);
        return t;
    }

    static void Materials()
    {
        atlasTex = Palette("TrafficAtlas", 4, 4, AtlasColors.Select(C).ToArray());
        atlasMat = Mat("Traffic_VehicleParts", Color.white, 1f, atlasTex);
        var gloss = Palette("TrafficAtlasGloss", 4, 4, AtlasGloss.Select(g => new Color(g.x, 0f, 0f, g.y)).ToArray(), true);
        atlasMat.SetTexture("_MetallicGlossMap", gloss);
        atlasMat.SetFloat("_Metallic", 1f);
        atlasMat.SetFloat("_SmoothnessTextureChannel", 0f);
        atlasMat.EnableKeyword("_METALLICSPECGLOSSMAP");
        glowRed = Mat("Traffic_BrakeLight", C(0xFF2A1A), .5f, null, C(0xFF2010) * 2.2f);
        glowAmber = Mat("Traffic_Blinker", C(0xFFA21C), .5f, null, C(0xFF9010) * 2.2f);
        taxiYellow = Mat("Traffic_Paint_TaxiYellow", C(0xF4C20D), .8f);
        var paints = new (string, int)[]
        {
            ("White", 0xEDEDEA), ("Pearl", 0xDAD7CE), ("Silver", 0xA9ADB2), ("Grey", 0x5D6167), ("Black", 0x16171A),
            ("NavyBlue", 0x1F2E4F), ("Red", 0x9C1B1E), ("DarkGreen", 0x2E4236), ("Champagne", 0xB9A887), ("SkyBlue", 0x6C8FB4),
        };
        carPaints = paints.Select(p => Mat("Traffic_Paint_" + p.Item1, C(p.Item2), .8f)).ToArray();   // clear coat
        // extra weight on white / silver / black, as on the road
        carPaints = carPaints.Concat(new[] { carPaints[0], carPaints[0], carPaints[2], carPaints[4] }).ToArray();
        var sc = new (string, int)[]
        {
            ("White", 0xEEEEEA), ("Black", 0x1B1C1F), ("Red", 0xB3242A), ("Blue", 0x2B5C9E), ("Mint", 0x9FD3C0),
            ("Grey", 0x7C8086), ("Yellow", 0xE6C23A), ("Cream", 0xE9DDBF),
        };
        scooterPaints = sc.Select(p => Mat("Traffic_Scooter_" + p.Item1, C(p.Item2), .72f)).ToArray();

        int[] shirts = { 0xF2F2F0, 0x1E1F24, 0x3A5F9A, 0xB23A3A, 0x5E8C5A, 0xE8C547, 0x8C6BB1, 0xE38B5A, 0x9BB7D4, 0x6E6E73, 0xD9A3B5, 0x2F4F4F, 0xC9B79C, 0x4F7FB0 };
        int[] trousers = { 0x22252B, 0x2F3E5C, 0x4A5A78, 0x7A6A55, 0x3B3B3E, 0xBFB29A, 0x5B4636 };
        int[] skin = { 0xF0C9A6, 0xE2B38E, 0xC9956E, 0xF5D5B8 };
        int[] hair = { 0x141212, 0x2B1F18, 0x4A3526, 0x1E1A1A, 0x6B5038 };
        int[] shoes = { 0xF0F0F0, 0x1C1C1C, 0x5A4632, 0x3D4C6B };
        int[] helmets = { 0xF2F2F2, 0x1C1C1E, 0xC0302C, 0x2F6DB5, 0xF0C419, 0x8FB8DE, 0xE57FA6 };
        var r = new System.Random(1207);
        outfits = new Material[28];
        for (int i = 0; i < outfits.Length; i++)
        {
            var cells = new Color[8];
            cells[Shirt] = C(shirts[r.Next(shirts.Length)]);
            cells[Pants] = C(trousers[r.Next(trousers.Length)]);
            cells[Skin] = C(skin[r.Next(skin.Length)]);
            cells[Hair] = C(hair[r.Next(hair.Length)]);
            cells[Shoes] = C(shoes[r.Next(shoes.Length)]);
            cells[Helmet] = C(helmets[r.Next(helmets.Length)]);
            cells[Visor] = C(0x22262C);
            cells[7] = C(0x3A3A3A);
            var tex = Palette($"TrafficOutfit_{i:00}", 4, 2, cells);
            outfits[i] = Mat($"Traffic_Outfit_{i:00}", Color.white, .25f, tex);
        }
        AssetDatabase.SaveAssets();
    }

    static Vector2 Cell(int i) => new Vector2((i % 4 + .5f) / 4f, (i / 4 + .5f) / 4f);
    static Vector2 OCell(int i) => new Vector2((i % 4 + .5f) / 4f, (i / 4 + .5f) / 2f);

    // ═════════════════════════ meshes ═════════════════════════

    static readonly List<Mesh> meshes = new List<Mesh>();

    // the shared mesh builder (ProcMesh), saved into the traffic mesh asset
    sealed class MK : ProcMesh
    {
        // a cylinder lying along x (a wheel)
        public void Wheel(Material m, Vector2 uvc, Vector3 c, float radius, float width, int segs = 14)
        {
            var t = T(m);
            float h = width / 2f;
            for (int s = 0; s < 2; s++)
            {
                float x = s == 0 ? -h : h;
                var ring = new Vector3[segs];
                for (int i = 0; i < segs; i++)
                {
                    float a = i * Mathf.PI * 2f / segs;
                    ring[i] = c + new Vector3(x, Mathf.Cos(a) * radius, Mathf.Sin(a) * radius);
                }
                Face(m, uvc, s == 0 ? Vector3.left : Vector3.right, ring);
            }
            for (int i = 0; i < segs; i++)
            {
                float a0 = i * Mathf.PI * 2f / segs, a1 = (i + 1) * Mathf.PI * 2f / segs;
                Vector3 n0 = new Vector3(0f, Mathf.Cos(a0), Mathf.Sin(a0)), n1 = new Vector3(0f, Mathf.Cos(a1), Mathf.Sin(a1));
                int b = v.Count;
                v.Add(c + new Vector3(-h, 0, 0) + n0 * radius - Pivot); v.Add(c + new Vector3(h, 0, 0) + n0 * radius - Pivot);
                v.Add(c + new Vector3(h, 0, 0) + n1 * radius - Pivot); v.Add(c + new Vector3(-h, 0, 0) + n1 * radius - Pivot);
                n.Add(n0); n.Add(n0); n.Add(n1); n.Add(n1);
                for (int k = 0; k < 4; k++) uv.Add(uvc);
                // outward = n; check winding with the first triangle
                Vector3 fn = Vector3.Cross(v[b + 1] - v[b], v[b + 2] - v[b]);
                if (Vector3.Dot(fn, n0 + n1) > 0f) { t.Add(b); t.Add(b + 1); t.Add(b + 2); t.Add(b); t.Add(b + 2); t.Add(b + 3); }
                else { t.Add(b); t.Add(b + 2); t.Add(b + 1); t.Add(b); t.Add(b + 3); t.Add(b + 2); }
            }
        }

        public Mesh Build(string name)
        {
            var mesh = CreateMesh(name);
            SaveMesh(mesh);
            return mesh;
        }
    }

    static GameObject MeshObj(string name, Transform parent, MK mk, Vector3 localPos, bool shadows = true)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.AddComponent<MeshFilter>().sharedMesh = mk.Build(name);
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = mk.Materials;
        mr.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
        return go;
    }

    // meshes go into the asset as they are made, so the prefabs saved right after can refer to them
    static void StartMeshes()
    {
        meshes.Clear();
        if (AssetDatabase.LoadAssetAtPath<Object>(MeshPath)) AssetDatabase.DeleteAsset(MeshPath);
    }

    static void SaveMesh(Mesh m)
    {
        if (meshes.Count == 0) AssetDatabase.CreateAsset(m, MeshPath);
        else AssetDatabase.AddObjectToAsset(m, MeshPath);
        meshes.Add(m);
    }

    // ═════════════════════════ vehicles ═════════════════════════

    sealed class Car
    {
        public string Name;
        public float L, W, H;
        public Material Paint;          // null: a random car paint
        public float Weight;
        public Action<MK, Material> Body;
        public (Vector3 c, float r, float w)[] Wheels;
        public Vector3[] Brake, BlinkL;  // light boxes (centres; the right blinkers mirror the left)
        public Vector3 BrakeSize = new Vector3(.34f, .1f, .04f), BlinkSize = new Vector3(.1f, .1f, .05f);
        public bool Scooter;
        public bool Bicycle;             // pedalled: spoked wheels, a crank and legs that follow it (see BikeRig)
        public bool Electric;            // 電動自行車: a bicycle (rides like one) with small cast wheels; feet rest on the pedals
        public float MaxSpeed;           // m/s, 0 = the road's speed
    }

    static List<(GameObject go, float weight)> BuildVehicles()
    {
        var list = new List<(GameObject, float)>();
        foreach (var car in Cars())
        {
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
                LodObj("Body", root.transform, mk => car.Body(mk, paint), Vector3.zero);
                var slots = new List<TrafficColorSlot>();

                // wheels (separate, so they turn)
                var wheels = new List<Transform>();
                GameObject firstWheel = null;
                for (int i = 0; i < car.Wheels.Length; i++)
                {
                    var (c, rad, w) = car.Wheels[i];
                    if (firstWheel && Mathf.Approximately(rad, car.Wheels[0].r) && Mathf.Approximately(w, car.Wheels[0].w))
                    {
                        wheels.Add(CopyLod("Wheel_" + i, root.transform, firstWheel, c).transform);
                        continue;
                    }
                    var go = LodObj("Wheel_" + i, root.transform, wm => WheelMesh(wm, car, rad, w), c);
                    if (!firstWheel) firstWheel = go;
                    wheels.Add(go.transform);
                }
                tv.wheels = wheels.ToArray();
                tv.wheelRadius = car.Wheels[0].r;
                if (car.Bicycle) BikeRig(root.transform, tv, slots, car.Electric);
                FinishLods(root);
                slots.AddRange(Slots(root, car.Paint ? null : paint, twoWheel ? TrafficPalette.ScooterPaint : TrafficPalette.CarPaint));
                tv.colorSlots = slots.ToArray();

                // lights (a pedal bicycle has none: only a reflector in its body; an e-bike has a brake light)
                if (car.Brake.Length > 0)
                {
                    var bm = new MK();
                    foreach (var p in car.Brake) bm.Box(glowRed, Vector2.zero, p, car.BrakeSize);
                    tv.brakeLights = MeshObj("BrakeLights", root.transform, bm, Vector3.zero, false);
                    tv.brakeLights.SetActive(false);
                }
                if (car.BlinkL.Length > 0)
                    foreach (int s in new[] { -1, 1 })
                    {
                        var km = new MK();
                        foreach (var p in car.BlinkL) km.Box(glowAmber, Vector2.zero, new Vector3(-s * p.x, p.y, p.z), car.BlinkSize);
                        var go = MeshObj(s < 0 ? "BlinkLeft" : "BlinkRight", root.transform, km, Vector3.zero, false);
                        if (s < 0) tv.blinkLeft = go; else tv.blinkRight = go;
                        go.SetActive(false);
                    }

                string path = $"{PrefabDir}/{car.Name}.prefab";
                var saved = PrefabUtility.SaveAsPrefabAsset(root, path);
                list.Add((saved, car.Weight));
            }
            finally { Object.DestroyImmediate(root); }
        }
        return list;
    }

    // ═════════════════════════ scene ═════════════════════════

    static void PlaceInScene(TrafficNetwork net, List<(GameObject go, float weight)> vehicles, GameObject ped)
    {
        var scene = EditorSceneManager.GetActiveScene();
        var old = scene.GetRootGameObjects().FirstOrDefault(g => g.name == InstanceName);
        int cars = 60, people = 50, campusBikes = 130;
        float campusOut = .65f;
        if (old)
        {
            var oldSys = old.GetComponent<TrafficSystem>();
            if (oldSys)
            {
                var so0 = new SerializedObject(oldSys);
                cars = so0.FindProperty("vehicleCount").intValue;
                people = so0.FindProperty("pedestrianCount").intValue;
                var cb = so0.FindProperty("campusBikeCount"); if (cb != null) campusBikes = cb.intValue;
                var co = so0.FindProperty("campusBikeOutShare"); if (co != null) campusOut = co.floatValue;
            }
            Undo.DestroyObjectImmediate(old);
        }
        var go = new GameObject(InstanceName);
        Undo.RegisterCreatedObjectUndo(go, "建立車流與行人");
        var sys = go.AddComponent<TrafficSystem>();
        var so = new SerializedObject(sys);
        so.FindProperty("network").objectReferenceValue = net;
        SetArray(so.FindProperty("vehiclePrefabs"), vehicles.Select(v => (Object)v.go.GetComponent<TrafficVehicle>()).ToArray());
        var w = so.FindProperty("vehicleWeights");
        w.arraySize = vehicles.Count;
        for (int i = 0; i < vehicles.Count; i++) w.GetArrayElementAtIndex(i).floatValue = vehicles[i].weight;
        so.FindProperty("vehicleCount").intValue = cars;
        so.FindProperty("pedestrianPrefab").objectReferenceValue = ped.GetComponent<Pedestrian>();
        so.FindProperty("pedestrianCount").intValue = people;
        so.FindProperty("campusBikeCount").intValue = campusBikes;
        so.FindProperty("campusBikeOutShare").floatValue = campusOut;
        SetArray(so.FindProperty("carPaints"), carPaints);
        SetArray(so.FindProperty("scooterPaints"), scooterPaints);
        SetArray(so.FindProperty("outfits"), outfits);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    static void SetArray(SerializedProperty p, Object[] items)
    {
        p.arraySize = items.Length;
        for (int i = 0; i < items.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
    }
}
