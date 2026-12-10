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
public static class TrafficBuilder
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

        var net = ScriptableObject.CreateInstance<TrafficNetwork>();
        net.segments = segs.ToArray();
        net.nodes = nodes.Select(n => new TrafficNetwork.Node { name = n.Key, pos = new Vector3(n.Pos.x, 0f, n.Pos.y), signal = Signalled(n.Key) }).ToArray();
        net.crosswalks = cws;
        net.pedNodes = pnodes;
        net.pedEdges = edges.ToArray();

        net.name = System.IO.Path.GetFileNameWithoutExtension(NetworkPath);   // CopySerialized copies the name too
        var existing = AssetDatabase.LoadAssetAtPath<TrafficNetwork>(NetworkPath);
        if (existing) { EditorUtility.CopySerialized(net, existing); Object.DestroyImmediate(net); net = existing; EditorUtility.SetDirty(net); }
        else AssetDatabase.CreateAsset(net, NetworkPath);
        AssetDatabase.SaveAssets();

        report = problems.Count == 0 ? "路網檢查：沒有問題。" : "路網檢查發現問題：\n" + string.Join("\n", problems);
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
        0x1C2430, 0x18191B, 0xB9BDC2, 0x3A3D42,
        0xF3F1E4, 0x8E1414, 0xF2F2EE, 0x232427,
        0x8B9097, 0x2A2A2D, 0xD98A1C, 0x2A2C30,
        0xF6F6F2, 0x2F3236, 0x4A4D52, 0x6B6F75,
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

    static Texture2D Palette(string name, int w, int h, Color[] cells)
    {
        string path = $"{DataDir}/{name}.asset";
        var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (!t || t.width != w || t.height != h)
        {
            if (t) AssetDatabase.DeleteAsset(path);
            t = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = name };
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
        atlasMat = Mat("Traffic_VehicleParts", Color.white, .45f, atlasTex);
        glowRed = Mat("Traffic_BrakeLight", C(0xFF2A1A), .5f, null, C(0xFF2010) * 2.2f);
        glowAmber = Mat("Traffic_Blinker", C(0xFFA21C), .5f, null, C(0xFF9010) * 2.2f);
        taxiYellow = Mat("Traffic_Paint_TaxiYellow", C(0xF4C20D), .62f);
        var paints = new (string, int)[]
        {
            ("White", 0xEDEDEA), ("Pearl", 0xDAD7CE), ("Silver", 0xA9ADB2), ("Grey", 0x5D6167), ("Black", 0x16171A),
            ("NavyBlue", 0x1F2E4F), ("Red", 0x9C1B1E), ("DarkGreen", 0x2E4236), ("Champagne", 0xB9A887), ("SkyBlue", 0x6C8FB4),
        };
        carPaints = paints.Select(p => Mat("Traffic_Paint_" + p.Item1, C(p.Item2), .62f)).ToArray();
        // extra weight on white / silver / black, as on the road
        carPaints = carPaints.Concat(new[] { carPaints[0], carPaints[0], carPaints[2], carPaints[4] }).ToArray();
        var sc = new (string, int)[]
        {
            ("White", 0xEEEEEA), ("Black", 0x1B1C1F), ("Red", 0xB3242A), ("Blue", 0x2B5C9E), ("Mint", 0x9FD3C0),
            ("Grey", 0x7C8086), ("Yellow", 0xE6C23A), ("Cream", 0xE9DDBF),
        };
        scooterPaints = sc.Select(p => Mat("Traffic_Scooter_" + p.Item1, C(p.Item2), .55f)).ToArray();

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

    sealed class MK
    {
        readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<Material> mats = new List<Material>();
        readonly List<List<int>> tris = new List<List<int>>();
        public Vector3 Pivot;   // subtracted from every vertex

        List<int> T(Material m)
        {
            int k = mats.IndexOf(m);
            if (k < 0) { mats.Add(m); tris.Add(new List<int>()); k = mats.Count - 1; }
            return tris[k];
        }

        // a flat polygon (convex, any winding) facing `outward`
        public void Face(Material m, Vector2 uvc, Vector3 outward, params Vector3[] p)
        {
            var t = T(m);
            Vector3 nn = Vector3.Cross(p[1] - p[0], p[2] - p[0]);
            bool flip = Vector3.Dot(nn, outward) < 0f;
            int b = v.Count;
            foreach (var q in p) { v.Add(q - Pivot); n.Add(outward.normalized); uv.Add(uvc); }
            for (int i = 1; i + 1 < p.Length; i++)
            {
                if (flip) { t.Add(b); t.Add(b + i + 1); t.Add(b + i); }
                else { t.Add(b); t.Add(b + i); t.Add(b + i + 1); }
            }
        }

        public void Box(Material m, Vector2 uvc, Vector3 c, Vector3 size, Quaternion? rot = null)
        {
            var r = rot ?? Quaternion.identity;
            Vector3 h = size / 2f;
            Vector3 P(float x, float y, float z) => c + r * new Vector3(x * h.x, y * h.y, z * h.z);
            Face(m, uvc, r * Vector3.right, P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1));
            Face(m, uvc, r * Vector3.left, P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1));
            Face(m, uvc, r * Vector3.up, P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1));
            Face(m, uvc, r * Vector3.down, P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1));
            Face(m, uvc, r * Vector3.forward, P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1));
            Face(m, uvc, r * Vector3.back, P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), P(1, -1, -1));
        }

        // a box from a to b, w wide and h thick
        public void Beam(Material m, Vector2 uvc, Vector3 a, Vector3 b, float w, float h)
        {
            Vector3 d = b - a;
            var up = Mathf.Abs(Vector3.Dot(d.normalized, Vector3.up)) > .95f ? Vector3.forward : Vector3.up;
            Box(m, uvc, (a + b) / 2f, new Vector3(w, h, d.magnitude), Quaternion.LookRotation(d, up));
        }

        // a convex side profile (z, y) extruded across x0 … x1
        public void Prism(Material m, Vector2 uvc, Vector2[] prof, float x0, float x1)
        {
            Vector2 cen = Vector2.zero; foreach (var q in prof) cen += q; cen /= prof.Length;
            Face(m, uvc, Vector3.left, prof.Select(q => new Vector3(x0, q.y, q.x)).ToArray());
            Face(m, uvc, Vector3.right, prof.Select(q => new Vector3(x1, q.y, q.x)).ToArray());
            for (int i = 0; i < prof.Length; i++)
            {
                Vector2 a = prof[i], b = prof[(i + 1) % prof.Length];
                Vector2 e = b - a, o = new Vector2(e.y, -e.x);
                if (Vector2.Dot(o, (a + b) / 2f - cen) < 0f) o = -o;
                Face(m, uvc, new Vector3(0f, o.y, o.x), new Vector3(x0, a.y, a.x), new Vector3(x0, b.y, b.x), new Vector3(x1, b.y, b.x), new Vector3(x1, a.y, a.x));
            }
        }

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

        public void Ball(Material m, Vector2 uvc, Vector3 c, Vector3 radii, int lon = 10, int lat = 7)
        {
            var t = T(m);
            int b = v.Count;
            for (int j = 0; j <= lat; j++)
            {
                float th = Mathf.PI * j / lat;
                for (int i = 0; i <= lon; i++)
                {
                    float ph = Mathf.PI * 2f * i / lon;
                    var d = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                    v.Add(c + Vector3.Scale(d, radii) - Pivot);
                    n.Add(new Vector3(d.x / radii.x, d.y / radii.y, d.z / radii.z).normalized);
                    uv.Add(uvc);
                }
            }
            for (int j = 0; j < lat; j++)
                for (int i = 0; i < lon; i++)
                {
                    int a = b + j * (lon + 1) + i, a2 = a + lon + 1;
                    t.Add(a); t.Add(a + 1); t.Add(a2); t.Add(a + 1); t.Add(a2 + 1); t.Add(a2);
                }
        }

        public Material[] Materials => mats.ToArray();

        public Mesh Build(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv);
            mesh.subMeshCount = tris.Count;
            for (int i = 0; i < tris.Count; i++) mesh.SetTriangles(tris[i], i);
            mesh.RecalculateBounds();
            SaveMesh(mesh);
            return mesh;
        }

        public int IndexOf(Material m) => mats.IndexOf(m);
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
                var mk = new MK();
                car.Body(mk, paint);
                var body = MeshObj("Body", root.transform, mk, Vector3.zero);
                var r = body.GetComponent<MeshRenderer>();
                var slots = new List<TrafficColorSlot>();
                if (!car.Paint) slots.Add(new TrafficColorSlot { renderer = r, index = mk.IndexOf(paint), palette = twoWheel ? TrafficPalette.ScooterPaint : TrafficPalette.CarPaint });
                int oi = mk.IndexOf(outfits[0]);
                if (oi >= 0) slots.Add(new TrafficColorSlot { renderer = r, index = oi, palette = TrafficPalette.Outfit });

                // wheels (separate, so they turn)
                var wheels = new List<Transform>();
                for (int i = 0; i < car.Wheels.Length; i++)
                {
                    var (c, rad, w) = car.Wheels[i];
                    var wm = new MK();
                    if (car.Bicycle && !car.Electric) SpokedWheel(wm, rad, w);
                    else
                    {
                        wm.Wheel(atlasMat, Cell(Tire), Vector3.zero, rad, w);
                        wm.Wheel(atlasMat, Cell(Rim), Vector3.zero, rad * .58f, w + .012f, 10);
                    }
                    wheels.Add(MeshObj("Wheel_" + i, root.transform, wm, c).transform);
                }
                tv.wheels = wheels.ToArray();
                tv.wheelRadius = car.Wheels[0].r;
                if (car.Bicycle) BikeRig(root.transform, tv, slots, car.Electric);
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

    // How often each kind appears (小組決定 2026/12/8): bicycles and e-bikes together most, then scooters, cars (all four
    // kinds together) least. TrafficSystem gives each kind its share of the vehicles exactly (not at random).
    //   bicycle .20 + e-bike .20 = .40 · scooter .35 · cars .25 (sedan .11, SUV .06, taxi .04, small truck .04)
    static IEnumerable<Car> Cars()
    {
        var a = atlasMat;
        // ── sedan ──
        void Sedan(MK m, Material paint, bool taxi)
        {
            m.Prism(paint, Vector2.zero, new[] { new Vector2(-2.25f, .32f), new Vector2(2.25f, .32f), new Vector2(2.28f, .75f), new Vector2(1f, .92f),
                new Vector2(-1.9f, .95f), new Vector2(-2.28f, .85f) }, -.89f, .89f);
            m.Prism(a, Cell(Glass), new[] { new Vector2(-1.75f, .93f), new Vector2(.95f, .93f), new Vector2(.38f, 1.41f), new Vector2(-1.05f, 1.42f) }, -.78f, .78f);
            m.Box(paint, Vector2.zero, new Vector3(0f, 1.43f, -.33f), new Vector3(1.48f, .05f, 1.42f));
            m.Box(paint, Vector2.zero, new Vector3(0f, 1.17f, -.3f), new Vector3(1.58f, .5f, .12f));
            Lamps(m, 2.26f, -2.27f, .68f, .78f, .62f);
            m.Box(a, Cell(BlackPlastic), new Vector3(0f, .38f, 2.2f), new Vector3(1.8f, .14f, .18f));
            m.Box(a, Cell(BlackPlastic), new Vector3(0f, .38f, -2.2f), new Vector3(1.8f, .14f, .18f));
            m.Box(a, Cell(Plate), new Vector3(0f, .5f, 2.3f), new Vector3(.5f, .13f, .03f));
            m.Box(a, Cell(Plate), new Vector3(0f, .58f, -2.3f), new Vector3(.5f, .13f, .03f));
            foreach (int s in new[] { -1, 1 }) m.Box(a, Cell(BlackPlastic), new Vector3(s * .97f, 1f, .85f), new Vector3(.12f, .1f, .18f));
            if (taxi) m.Box(a, Cell(TaxiSign), new Vector3(0f, 1.54f, -.35f), new Vector3(.62f, .17f, .26f));
        }
        void Lamps(MK m, float zf, float zr, float yf, float yr, float x)
        {
            foreach (int s in new[] { -1, 1 })
            {
                m.Box(a, Cell(Headlight), new Vector3(s * x, yf, zf), new Vector3(.32f, .1f, .06f));
                m.Box(a, Cell(Taillight), new Vector3(s * x, yr, zr), new Vector3(.34f, .1f, .06f));
            }
        }
        (Vector3, float, float)[] Four(float x, float y, float zf, float zr, float r, float w) =>
            new[] { (new Vector3(-x, y, zf), r, w), (new Vector3(x, y, zf), r, w), (new Vector3(-x, y, zr), r, w), (new Vector3(x, y, zr), r, w) };

        yield return new Car
        {
            Name = "Car_Sedan", L = 4.55f, W = 1.8f, H = 1.46f, Weight = .11f, Body = (m, p) => Sedan(m, p, false),
            Wheels = Four(.78f, .31f, 1.38f, -1.38f, .31f, .21f),
            Brake = new[] { new Vector3(-.62f, .78f, -2.3f), new Vector3(.62f, .78f, -2.3f) },
            BlinkL = new[] { new Vector3(-.82f, .68f, 2.27f), new Vector3(-.84f, .78f, -2.29f) },
        };
        yield return new Car
        {
            Name = "Car_Taxi", L = 4.55f, W = 1.8f, H = 1.63f, Weight = .04f, Paint = taxiYellow, Body = (m, p) => Sedan(m, p, true),
            Wheels = Four(.78f, .31f, 1.38f, -1.38f, .31f, .21f),
            Brake = new[] { new Vector3(-.62f, .78f, -2.3f), new Vector3(.62f, .78f, -2.3f) },
            BlinkL = new[] { new Vector3(-.82f, .68f, 2.27f), new Vector3(-.84f, .78f, -2.29f) },
        };
        // ── SUV / hatchback ──
        yield return new Car
        {
            Name = "Car_SUV", L = 4.65f, W = 1.86f, H = 1.72f, Weight = .06f,
            Body = (m, p) =>
            {
                m.Prism(p, Vector2.zero, new[] { new Vector2(-2.3f, .42f), new Vector2(2.3f, .42f), new Vector2(2.33f, .95f), new Vector2(1.35f, 1.08f),
                    new Vector2(-2.27f, 1.1f), new Vector2(-2.33f, 1f) }, -.92f, .92f);
                m.Prism(a, Cell(Glass), new[] { new Vector2(-2.2f, 1.07f), new Vector2(1.2f, 1.07f), new Vector2(.55f, 1.65f), new Vector2(-2.05f, 1.67f) }, -.82f, .82f);
                m.Box(p, Vector2.zero, new Vector3(0f, 1.69f, -.75f), new Vector3(1.66f, .06f, 2.62f));
                m.Box(p, Vector2.zero, new Vector3(0f, 1.36f, -.42f), new Vector3(1.66f, .58f, .14f));
                m.Box(p, Vector2.zero, new Vector3(0f, 1.36f, -1.55f), new Vector3(1.66f, .58f, .12f));
                foreach (int s in new[] { -1, 1 })
                {
                    m.Box(a, Cell(BlackPlastic), new Vector3(s * .6f, 1.75f, -.75f), new Vector3(.05f, .05f, 2.2f));
                    m.Box(a, Cell(BlackPlastic), new Vector3(s * 1f, 1.15f, .95f), new Vector3(.12f, .11f, .18f));
                    m.Box(a, Cell(Headlight), new Vector3(s * .64f, .82f, 2.31f), new Vector3(.34f, .11f, .06f));
                    m.Box(a, Cell(Taillight), new Vector3(s * .68f, .98f, -2.32f), new Vector3(.3f, .14f, .06f));
                }
                m.Box(a, Cell(BlackPlastic), new Vector3(0f, .48f, 2.27f), new Vector3(1.86f, .16f, .14f));
                m.Box(a, Cell(BlackPlastic), new Vector3(0f, .48f, -2.27f), new Vector3(1.86f, .16f, .14f));
                m.Box(a, Cell(Plate), new Vector3(0f, .64f, 2.34f), new Vector3(.5f, .13f, .03f));
                m.Box(a, Cell(Plate), new Vector3(0f, .74f, -2.34f), new Vector3(.5f, .13f, .03f));
            },
            Wheels = Four(.8f, .35f, 1.45f, -1.45f, .35f, .24f),
            Brake = new[] { new Vector3(-.68f, .98f, -2.35f), new Vector3(.68f, .98f, -2.35f) },
            BrakeSize = new Vector3(.3f, .14f, .04f),
            BlinkL = new[] { new Vector3(-.86f, .82f, 2.31f), new Vector3(-.88f, .98f, -2.33f) },
        };
        // ── small truck (發財車) ──
        yield return new Car
        {
            Name = "Truck_Light", L = 4.8f, W = 1.72f, H = 2f, Weight = .04f,
            Body = (m, p) =>
            {
                m.Prism(p, Vector2.zero, new[] { new Vector2(.95f, .5f), new Vector2(2.35f, .5f), new Vector2(2.4f, 1.05f), new Vector2(2.3f, 1.95f),
                    new Vector2(.95f, 1.98f) }, -.85f, .85f);
                m.Beam(a, Cell(Glass), new Vector3(0f, 1.2f, 2.4f), new Vector3(0f, 1.86f, 2.322f), 1.5f, .03f);
                foreach (int s in new[] { -1, 1 })
                {
                    m.Box(a, Cell(Glass), new Vector3(s * .855f, 1.55f, 1.72f), new Vector3(.02f, .55f, .95f));
                    m.Box(a, Cell(Headlight), new Vector3(s * .6f, .85f, 2.39f), new Vector3(.3f, .12f, .05f));
                    m.Box(a, Cell(Taillight), new Vector3(s * .72f, .7f, -2.36f), new Vector3(.2f, .1f, .05f));
                    m.Box(a, Cell(Bed), new Vector3(s * .84f, 1.07f, -.72f), new Vector3(.04f, .38f, 3.2f));
                    m.Box(a, Cell(BlackPlastic), new Vector3(s * .95f, 1.45f, 2.1f), new Vector3(.1f, .14f, .1f));
                }
                m.Box(a, Cell(Glass), new Vector3(0f, 1.6f, .94f), new Vector3(1.3f, .42f, .02f));
                m.Box(a, Cell(BlackPlastic), new Vector3(0f, .55f, -.65f), new Vector3(1.25f, .28f, 3.4f));
                m.Box(a, Cell(Bed), new Vector3(0f, .84f, -.72f), new Vector3(1.72f, .08f, 3.22f));
                m.Box(a, Cell(Bed), new Vector3(0f, 1.07f, -2.31f), new Vector3(1.72f, .38f, .04f));
                m.Box(a, Cell(Bed), new Vector3(0f, 1.2f, .9f), new Vector3(1.72f, .6f, .05f));
                m.Box(a, Cell(BlackPlastic), new Vector3(0f, .55f, 2.38f), new Vector3(1.74f, .15f, .12f));
                m.Box(a, Cell(Plate), new Vector3(0f, .7f, 2.42f), new Vector3(.5f, .13f, .03f));
                m.Box(a, Cell(Plate), new Vector3(0f, .58f, -2.34f), new Vector3(.5f, .13f, .03f));
            },
            Wheels = Four(.72f, .3f, 1.6f, -1.5f, .3f, .2f),
            Brake = new[] { new Vector3(-.72f, .7f, -2.39f), new Vector3(.72f, .7f, -2.39f) },
            BrakeSize = new Vector3(.2f, .1f, .03f),
            BlinkL = new[] { new Vector3(-.82f, .85f, 2.39f), new Vector3(-.82f, .82f, -2.37f) },
        };
        // ── scooter with rider ──
        {
            yield return new Car
            {
                Name = "Scooter_Rider", L = 1.85f, W = .72f, H = 1.75f, Weight = .35f, Scooter = true,
                Body = (m, p) =>
                {
                    m.Box(a, Cell(Floor), new Vector3(0f, .3f, .22f), new Vector3(.36f, .1f, .6f));
                    m.Box(p, Vector2.zero, new Vector3(0f, .52f, -.36f), new Vector3(.42f, .4f, .9f));
                    m.Box(a, Cell(Seat), new Vector3(0f, .77f, -.36f), new Vector3(.34f, .1f, .78f));
                    m.Box(p, Vector2.zero, new Vector3(0f, .7f, .56f), new Vector3(.44f, .8f, .14f));
                    m.Beam(a, Cell(BlackPlastic), new Vector3(0f, .25f, .66f), new Vector3(0f, 1.08f, .5f), .07f, .07f);
                    m.Box(a, Cell(BlackPlastic), new Vector3(0f, 1.08f, .5f), new Vector3(.66f, .05f, .06f));
                    m.Box(a, Cell(Headlight), new Vector3(0f, .98f, .6f), new Vector3(.16f, .08f, .06f));
                    m.Box(a, Cell(Taillight), new Vector3(0f, .64f, -.82f), new Vector3(.18f, .07f, .04f));
                    m.Box(a, Cell(Plate), new Vector3(0f, .48f, -.83f), new Vector3(.2f, .12f, .02f));
                    var o = outfits[0];
                    // rider: thighs on the seat, shins down to the floor board, leaning a little forward
                    foreach (int s in new[] { -1, 1 })
                    {
                        m.Beam(o, OCell(Pants), new Vector3(s * .11f, .88f, -.36f), new Vector3(s * .14f, .9f, .12f), .15f, .15f);
                        m.Beam(o, OCell(Pants), new Vector3(s * .14f, .88f, .12f), new Vector3(s * .14f, .4f, .2f), .12f, .13f);
                        m.Box(o, OCell(Shoes), new Vector3(s * .14f, .38f, .27f), new Vector3(.11f, .07f, .22f));
                        m.Beam(o, OCell(Shirt), new Vector3(s * .2f, 1.38f, -.27f), new Vector3(s * .26f, 1.18f, .04f), .1f, .1f);
                        m.Beam(o, OCell(Skin), new Vector3(s * .26f, 1.18f, .04f), new Vector3(s * .29f, 1.1f, .44f), .08f, .08f);
                    }
                    m.Box(o, OCell(Pants), new Vector3(0f, .9f, -.4f), new Vector3(.34f, .16f, .24f));
                    m.Box(o, OCell(Shirt), new Vector3(0f, 1.17f, -.33f), new Vector3(.38f, .56f, .23f), Quaternion.Euler(14f, 0f, 0f));
                    m.Ball(o, OCell(Skin), new Vector3(0f, 1.55f, -.2f), new Vector3(.095f, .11f, .1f));
                    m.Ball(o, OCell(Helmet), new Vector3(0f, 1.61f, -.24f), new Vector3(.14f, .13f, .15f));
                    m.Box(o, OCell(Visor), new Vector3(0f, 1.56f, -.11f), new Vector3(.2f, .06f, .05f));
                },
                Wheels = new[] { (new Vector3(0f, .21f, .62f), .21f, .1f), (new Vector3(0f, .21f, -.62f), .21f, .1f) },
                Brake = new[] { new Vector3(0f, .64f, -.84f) },
                BrakeSize = new Vector3(.18f, .07f, .03f),
                BlinkL = new[] { new Vector3(-.3f, 1.06f, .52f), new Vector3(-.17f, .64f, -.84f) },
                BlinkSize = new Vector3(.05f, .05f, .05f),
            };
        }
        // ── bicycle with rider (step-through city bike: front basket, rear rack, chain guard) ──
        yield return new Car
        {
            Name = "Bicycle_Rider", L = 1.75f, W = .6f, H = 1.8f, Weight = .20f, Bicycle = true, MaxSpeed = 4.5f,   // ≈ 16 km/h
            Body = (m, p) =>
            {
                Vector3 bb = BikeCrank, seat = new Vector3(0f, .83f, -.2f), h0 = new Vector3(0f, .66f, .43f), h1 = new Vector3(0f, .9f, .37f);
                const float axleY = .33f, rearZ = -.52f, frontZ = .53f;
                // frame
                m.Beam(p, Vector2.zero, bb, new Vector3(0f, .43f, .14f), .055f, .055f);
                m.Beam(p, Vector2.zero, new Vector3(0f, .43f, .14f), h0, .055f, .055f);
                m.Beam(p, Vector2.zero, bb, seat, .045f, .045f);
                m.Beam(p, Vector2.zero, h0, h1, .05f, .05f);
                foreach (int s in new[] { -1, 1 })
                {
                    m.Beam(p, Vector2.zero, new Vector3(s * .035f, bb.y, bb.z), new Vector3(s * .06f, axleY, rearZ), .025f, .025f);
                    m.Beam(p, Vector2.zero, new Vector3(s * .03f, seat.y - .03f, seat.z), new Vector3(s * .06f, axleY, rearZ), .022f, .022f);
                    m.Beam(p, Vector2.zero, new Vector3(s * .03f, h0.y, h0.z), new Vector3(s * .055f, axleY, frontZ), .028f, .028f);
                    // rear rack stays
                    m.Beam(a, Cell(Trim), new Vector3(s * .065f, .73f, -.58f), new Vector3(s * .065f, axleY, rearZ), .015f, .015f);
                }
                // chain guard over the chain ring (right side)
                m.Box(p, Vector2.zero, new Vector3(.085f, bb.y + .01f, -.25f), new Vector3(.015f, .13f, .56f));
                m.Wheel(a, Cell(Trim), new Vector3(.065f, bb.y, bb.z), .1f, .012f, 12);
                // saddle, bars, basket, rack, lamp, reflector
                m.Beam(a, Cell(Trim), seat, new Vector3(0f, .95f, -.24f), .028f, .028f);
                m.Box(a, Cell(Seat), new Vector3(0f, .985f, -.25f), new Vector3(.17f, .07f, .27f));
                m.Beam(a, Cell(Trim), h1, new Vector3(0f, 1f, .32f), .03f, .03f);
                m.Box(a, Cell(Trim), new Vector3(0f, 1.01f, .31f), new Vector3(.5f, .025f, .025f));
                foreach (int s in new[] { -1, 1 }) m.Box(a, Cell(BlackPlastic), new Vector3(s * .25f, 1.01f, .29f), new Vector3(.1f, .036f, .036f));
                Vector3 bc = new Vector3(0f, .86f, .59f), bs = new Vector3(.34f, .22f, .26f);
                m.Box(a, Cell(Trim), bc - new Vector3(0f, bs.y / 2f, 0f), new Vector3(bs.x, .012f, bs.z));
                foreach (int s in new[] { -1, 1 })
                {
                    m.Box(a, Cell(Trim), bc + new Vector3(s * bs.x / 2f, 0f, 0f), new Vector3(.012f, bs.y, bs.z));
                    m.Box(a, Cell(Trim), bc + new Vector3(0f, 0f, s * bs.z / 2f), new Vector3(bs.x, bs.y, .012f));
                }
                m.Box(a, Cell(Headlight), new Vector3(0f, .9f, .445f), new Vector3(.07f, .06f, .05f));
                m.Box(a, Cell(Trim), new Vector3(0f, .74f, -.44f), new Vector3(.15f, .02f, .3f));
                m.Box(a, Cell(Taillight), new Vector3(0f, .72f, -.6f), new Vector3(.08f, .04f, .02f));

                // rider (no helmet, as most riders here): legs are separate (BikeRig) so they can pedal
                var o = outfits[0];
                m.Box(o, OCell(Pants), new Vector3(0f, 1f, -.24f), new Vector3(.32f, .15f, .24f));
                m.Box(o, OCell(Shirt), new Vector3(0f, 1.27f, -.17f), new Vector3(.36f, .5f, .22f), Quaternion.Euler(18f, 0f, 0f));
                m.Box(o, OCell(Skin), new Vector3(0f, 1.55f, -.08f), new Vector3(.1f, .08f, .1f));
                m.Ball(o, OCell(Skin), new Vector3(0f, 1.66f, -.06f), new Vector3(.1f, .12f, .11f));
                m.Ball(o, OCell(Hair), new Vector3(0f, 1.705f, -.075f), new Vector3(.108f, .09f, .113f));
                foreach (int s in new[] { -1, 1 })
                {
                    Vector3 sh = new Vector3(s * .21f, 1.46f, -.11f), el = new Vector3(s * .25f, 1.24f, .1f), hand = new Vector3(s * .26f, 1.03f, .28f);
                    m.Beam(o, OCell(Shirt), sh, el, .1f, .1f);
                    m.Beam(o, OCell(Skin), el, hand, .075f, .075f);
                }
            },
            Wheels = new[] { (new Vector3(0f, .33f, .53f), .33f, .04f), (new Vector3(0f, .33f, -.52f), .33f, .04f) },
            Brake = new Vector3[0],
            BlinkL = new Vector3[0],
        };
        // ── electric bicycle (電動自行車) with rider: low step-through frame, small cast wheels with mudguards, battery box
        //    on the seat tube, front basket, rear rack with a brake light, mirrors. Rides like a bicycle (along the outer
        //    lane's edge) but faster; the rider (helmeted, as the law asks) keeps the feet on level pedals ──
        yield return new Car
        {
            Name = "EBike_Rider", L = 1.65f, W = .64f, H = 1.8f, Weight = .20f, Bicycle = true, Electric = true, MaxSpeed = 6.5f,   // ≈ 23 km/h (limit 25)
            Body = (m, p) =>
            {
                Vector3 bb = BikeCrank, seat = new Vector3(0f, .83f, -.22f), head0 = new Vector3(0f, .6f, .41f), head1 = new Vector3(0f, .92f, .35f);
                Vector3 low = new Vector3(0f, .3f, .13f);
                const float axleY = .25f, rearZ = -.55f, frontZ = .55f, wheelR = .25f;
                // frame: one thick tube down from the head and along low to the crank (step-through), the head tube, seat tube
                m.Beam(p, Vector2.zero, head0, low, .085f, .1f);
                m.Beam(p, Vector2.zero, low, bb + new Vector3(0f, .02f, -.02f), .085f, .1f);
                m.Beam(p, Vector2.zero, head0, head1, .07f, .07f);
                m.Beam(p, Vector2.zero, bb, seat, .05f, .05f);
                // battery box on the seat tube, under the saddle
                m.Box(p, Vector2.zero, new Vector3(0f, .55f, -.2f), new Vector3(.16f, .26f, .26f), Quaternion.Euler(-18f, 0f, 0f));
                m.Box(a, Cell(BlackPlastic), new Vector3(0f, .55f, -.2f), new Vector3(.165f, .04f, .265f), Quaternion.Euler(-18f, 0f, 0f));
                foreach (int s in new[] { -1, 1 })
                {
                    m.Beam(p, Vector2.zero, new Vector3(s * .04f, bb.y, bb.z - .04f), new Vector3(s * .07f, axleY, rearZ), .028f, .028f);   // chain stays
                    m.Beam(p, Vector2.zero, new Vector3(s * .035f, .7f, -.28f), new Vector3(s * .07f, axleY, rearZ), .026f, .026f);   // seat stays
                    m.Beam(a, Cell(Trim), new Vector3(s * .04f, head0.y, head0.z), new Vector3(s * .06f, axleY, frontZ), .03f, .03f);   // fork
                    m.Beam(a, Cell(Trim), new Vector3(s * .085f, .77f, -.66f), new Vector3(s * .075f, axleY + .02f, rearZ), .015f, .015f);   // rack stays
                }
                // mudguards over both wheels (arcs of short beams round each axle)
                void Guard(float z, float from, float to)
                {
                    const int n = 7;
                    for (int i = 0; i < n; i++)
                    {
                        float a0 = Mathf.Lerp(from, to, i / (float)n) * Mathf.Deg2Rad, a1 = Mathf.Lerp(from, to, (i + 1) / (float)n) * Mathf.Deg2Rad;
                        Vector3 q0 = new Vector3(0f, axleY + Mathf.Cos(a0) * (wheelR + .045f), z + Mathf.Sin(a0) * (wheelR + .045f));
                        Vector3 q1 = new Vector3(0f, axleY + Mathf.Cos(a1) * (wheelR + .045f), z + Mathf.Sin(a1) * (wheelR + .045f));
                        m.Beam(p, Vector2.zero, q0, q1, .1f, .014f);
                    }
                }
                Guard(frontZ, -25f, 95f);
                Guard(rearZ, 20f, -115f);
                // chain guard (right), saddle, stem and bars with grips and mirrors
                m.Box(p, Vector2.zero, new Vector3(.085f, bb.y + .01f, -.28f), new Vector3(.015f, .12f, .5f));
                m.Wheel(a, Cell(Trim), new Vector3(.065f, bb.y, bb.z), .09f, .012f, 12);
                m.Beam(a, Cell(Trim), seat, new Vector3(0f, .95f, -.24f), .03f, .03f);
                m.Box(a, Cell(Seat), new Vector3(0f, .985f, -.25f), new Vector3(.21f, .08f, .3f));
                m.Beam(a, Cell(Trim), head1, new Vector3(0f, 1f, .32f), .032f, .032f);
                m.Box(a, Cell(Trim), new Vector3(0f, 1.01f, .31f), new Vector3(.54f, .026f, .026f));
                foreach (int s in new[] { -1, 1 })
                {
                    m.Box(a, Cell(BlackPlastic), new Vector3(s * .25f, 1.01f, .29f), new Vector3(.1f, .04f, .04f));
                    m.Beam(a, Cell(Trim), new Vector3(s * .2f, 1.02f, .31f), new Vector3(s * .27f, 1.22f, .3f), .012f, .012f);
                    m.Box(a, Cell(BlackPlastic), new Vector3(s * .28f, 1.24f, .3f), new Vector3(.1f, .065f, .025f));
                }
                // front basket, lamp under the bars, rear rack and tail lamp (the brake light lights over it)
                Vector3 bc = new Vector3(0f, .83f, .6f), bs = new Vector3(.34f, .2f, .25f);
                m.Box(a, Cell(Trim), bc - new Vector3(0f, bs.y / 2f, 0f), new Vector3(bs.x, .012f, bs.z));
                foreach (int s in new[] { -1, 1 })
                {
                    m.Box(a, Cell(Trim), bc + new Vector3(s * bs.x / 2f, 0f, 0f), new Vector3(.012f, bs.y, bs.z));
                    m.Box(a, Cell(Trim), bc + new Vector3(0f, 0f, s * bs.z / 2f), new Vector3(bs.x, bs.y, .012f));
                }
                m.Box(a, Cell(Headlight), new Vector3(0f, .9f, .45f), new Vector3(.12f, .08f, .06f));
                m.Box(a, Cell(Trim), new Vector3(0f, .78f, -.62f), new Vector3(.2f, .022f, .34f));
                m.Box(a, Cell(Taillight), new Vector3(0f, .74f, -.8f), new Vector3(.1f, .05f, .03f));
                m.Box(a, Cell(Plate), new Vector3(0f, .63f, -.78f), new Vector3(.16f, .1f, .015f));

                // rider with a helmet: legs are separate (BikeRig), resting on the pedals
                var o = outfits[0];
                m.Box(o, OCell(Pants), new Vector3(0f, 1f, -.24f), new Vector3(.32f, .15f, .24f));
                m.Box(o, OCell(Shirt), new Vector3(0f, 1.27f, -.17f), new Vector3(.36f, .5f, .22f), Quaternion.Euler(14f, 0f, 0f));
                m.Box(o, OCell(Skin), new Vector3(0f, 1.55f, -.09f), new Vector3(.1f, .08f, .1f));
                m.Ball(o, OCell(Skin), new Vector3(0f, 1.66f, -.07f), new Vector3(.1f, .12f, .11f));
                m.Ball(o, OCell(Helmet), new Vector3(0f, 1.71f, -.1f), new Vector3(.135f, .12f, .145f));
                m.Box(o, OCell(Visor), new Vector3(0f, 1.66f, .03f), new Vector3(.19f, .05f, .04f));
                foreach (int s in new[] { -1, 1 })
                {
                    Vector3 sh = new Vector3(s * .21f, 1.46f, -.12f), el = new Vector3(s * .25f, 1.24f, .1f), hand = new Vector3(s * .26f, 1.03f, .28f);
                    m.Beam(o, OCell(Shirt), sh, el, .1f, .1f);
                    m.Beam(o, OCell(Skin), el, hand, .075f, .075f);
                }
            },
            Wheels = new[] { (new Vector3(0f, .25f, .55f), .25f, .065f), (new Vector3(0f, .25f, -.55f), .25f, .065f) },
            Brake = new[] { new Vector3(0f, .74f, -.81f) },
            BrakeSize = new Vector3(.1f, .05f, .02f),
            BlinkL = new Vector3[0],
        };
    }

    // bicycle crank centre (bottom bracket) and the rider's hips: BikeRig and the frame share them
    static readonly Vector3 BikeCrank = new Vector3(0f, .29f, -.04f);
    const float BikeHipY = .99f, BikeHipZ = -.25f, BikeHipX = .1f;

    // a bicycle wheel: hollow tyre and rim, spokes, hub
    static void SpokedWheel(MK m, float r, float w)
    {
        const int n = 18;
        static Vector3 P(float ang, float rr) => new Vector3(0f, Mathf.Cos(ang) * rr, Mathf.Sin(ang) * rr);
        for (int i = 0; i < n; i++)
        {
            float a0 = i * Mathf.PI * 2f / n, a1 = (i + 1) * Mathf.PI * 2f / n;
            m.Beam(atlasMat, Cell(Tire), P(a0, r - .02f), P(a1, r - .02f), w, .045f);
            m.Beam(atlasMat, Cell(Rim), P(a0, r - .055f), P(a1, r - .055f), w * .6f, .025f);
        }
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI / 8f;
            Vector3 d = new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a)) * (r - .06f);
            m.Beam(atlasMat, Cell(Rim), -d, d, .008f, .008f);
        }
        m.Wheel(atlasMat, Cell(Rim), Vector3.zero, .03f, .1f, 8);
    }

    // crank with pedals, and the rider's legs (thigh at the hip, shin at the knee) that TrafficVehicle bends onto the pedals
    static void BikeRig(Transform root, TrafficVehicle tv, List<TrafficColorSlot> slots, bool electric)
    {
        var a = atlasMat;
        var o = outfits[0];
        float cr = tv.crankRadius;
        var cm = new MK();
        cm.Box(a, Cell(Trim), Vector3.zero, new Vector3(.19f, .03f, .03f));
        foreach (int s in new[] { -1, 1 })   // left arm points down at rest (leg 0), right arm up (leg 1)
        {
            float y = s < 0 ? -cr : cr;
            cm.Beam(a, Cell(Trim), new Vector3(s * .09f, 0f, 0f), new Vector3(s * .09f, y, 0f), .02f, .03f);
            cm.Box(a, Cell(BlackPlastic), new Vector3(s * .14f, y, 0f), new Vector3(.09f, .025f, .07f));
        }
        tv.crank = MeshObj("Crank", root, cm, BikeCrank).transform;

        var thighMk = new MK();
        thighMk.Beam(o, OCell(Pants), Vector3.zero, new Vector3(0f, -tv.thighLength, 0f), .14f, .14f);
        var shinMk = new MK();
        shinMk.Beam(o, OCell(Pants), Vector3.zero, new Vector3(0f, -tv.shinLength + .05f, 0f), .11f, .12f);
        shinMk.Box(o, OCell(Shoes), new Vector3(0f, -tv.shinLength + .02f, .05f), new Vector3(.1f, .07f, .22f));
        var thighs = new Transform[2];
        var shins = new Transform[2];
        Mesh thighMesh = null, shinMesh = null;
        for (int i = 0; i < 2; i++)
        {
            float x = i == 0 ? -BikeHipX : BikeHipX;
            GameObject th, sh;
            if (i == 0)
            {
                th = MeshObj("ThighL", root, thighMk, new Vector3(x, BikeHipY, BikeHipZ));
                sh = MeshObj("ShinL", th.transform, shinMk, new Vector3(0f, -tv.thighLength, 0f));
                thighMesh = th.GetComponent<MeshFilter>().sharedMesh; shinMesh = sh.GetComponent<MeshFilter>().sharedMesh;
            }
            else
            {
                th = CopyMeshObj("ThighR", root, thighMesh, thighs[0].GetComponent<MeshRenderer>(), new Vector3(x, BikeHipY, BikeHipZ));
                sh = CopyMeshObj("ShinR", th.transform, shinMesh, shins[0].GetComponent<MeshRenderer>(), new Vector3(0f, -tv.thighLength, 0f));
            }
            thighs[i] = th.transform; shins[i] = sh.transform;
            slots.Add(new TrafficColorSlot { renderer = th.GetComponent<MeshRenderer>(), index = 0, palette = TrafficPalette.Outfit });
            slots.Add(new TrafficColorSlot { renderer = sh.GetComponent<MeshRenderer>(), index = 0, palette = TrafficPalette.Outfit });
        }
        tv.thighs = thighs; tv.shins = shins;
        if (electric) tv.RestFeet();   // feet resting on level pedals
        else tv.SpinWheels(0f);        // legs onto the pedals in the saved prefab
    }

    static GameObject CopyMeshObj(string name, Transform parent, Mesh mesh, MeshRenderer like, Vector3 localPos)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = like.sharedMaterials;
        mr.shadowCastingMode = like.shadowCastingMode;
        return go;
    }

    // ═════════════════════════ pedestrian ═════════════════════════

    static GameObject BuildPedestrian()
    {
        var o = outfits[0];
        var root = new GameObject("Pedestrian");
        try
        {
            var ped = root.AddComponent<Pedestrian>();
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true; rb.useGravity = false;
            var col = root.AddComponent<CapsuleCollider>();
            col.radius = .25f; col.height = 1.7f; col.center = new Vector3(0f, .85f, 0f);

            var body = new MK();
            body.Box(o, OCell(Pants), new Vector3(0f, .91f, 0f), new Vector3(.33f, .16f, .2f));
            body.Box(o, OCell(Shirt), new Vector3(0f, 1.17f, 0f), new Vector3(.37f, .54f, .22f));
            body.Box(o, OCell(Skin), new Vector3(0f, 1.47f, 0f), new Vector3(.1f, .08f, .1f));
            body.Ball(o, OCell(Skin), new Vector3(0f, 1.61f, .005f), new Vector3(.105f, .125f, .115f));
            body.Ball(o, OCell(Hair), new Vector3(0f, 1.655f, -.012f), new Vector3(.113f, .095f, .118f));
            var bodyGo = MeshObj("Body", root.transform, body, Vector3.zero);

            var hair = new MK();
            hair.Box(o, OCell(Hair), new Vector3(0f, 1.52f, -.085f), new Vector3(.21f, .3f, .07f));
            ped.hairLong = MeshObj("HairLong", root.transform, hair, Vector3.zero);

            var leg = new MK();
            leg.Box(o, OCell(Pants), new Vector3(0f, -.41f, 0f), new Vector3(.13f, .82f, .15f));
            leg.Box(o, OCell(Shoes), new Vector3(0f, -.845f, .045f), new Vector3(.12f, .07f, .25f));
            var legL = MeshObj("LegL", root.transform, leg, new Vector3(-.09f, .88f, 0f));
            var legR = new GameObject("LegR");
            legR.transform.SetParent(root.transform, false);
            legR.transform.localPosition = new Vector3(.09f, .88f, 0f);
            legR.AddComponent<MeshFilter>().sharedMesh = legL.GetComponent<MeshFilter>().sharedMesh;
            legR.AddComponent<MeshRenderer>().sharedMaterials = legL.GetComponent<MeshRenderer>().sharedMaterials;

            var arm = new MK();
            arm.Box(o, OCell(Shirt), new Vector3(0f, -.12f, 0f), new Vector3(.1f, .26f, .11f));
            arm.Box(o, OCell(Skin), new Vector3(0f, -.39f, 0f), new Vector3(.075f, .3f, .085f));
            var armL = MeshObj("ArmL", root.transform, arm, new Vector3(-.235f, 1.41f, 0f));
            var armR = new GameObject("ArmR");
            armR.transform.SetParent(root.transform, false);
            armR.transform.localPosition = new Vector3(.235f, 1.41f, 0f);
            armR.AddComponent<MeshFilter>().sharedMesh = armL.GetComponent<MeshFilter>().sharedMesh;
            armR.AddComponent<MeshRenderer>().sharedMaterials = armL.GetComponent<MeshRenderer>().sharedMaterials;

            ped.legL = legL.transform; ped.legR = legR.transform; ped.armL = armL.transform; ped.armR = armR.transform;
            ped.colorSlots = new[] { bodyGo, ped.hairLong, legL, legR, armL, armR }
                .Select(g => new TrafficColorSlot { renderer = g.GetComponent<MeshRenderer>(), index = 0, palette = TrafficPalette.Outfit }).ToArray();
            return PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/Pedestrian.prefab");
        }
        finally { Object.DestroyImmediate(root); }
    }

    // ═════════════════════════ scene ═════════════════════════

    static void PlaceInScene(TrafficNetwork net, List<(GameObject go, float weight)> vehicles, GameObject ped)
    {
        var scene = EditorSceneManager.GetActiveScene();
        var old = scene.GetRootGameObjects().FirstOrDefault(g => g.name == InstanceName);
        int cars = 60, people = 50, campusBikes = 36;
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
