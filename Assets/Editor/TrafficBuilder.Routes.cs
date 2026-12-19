using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using Turn = TrafficNetwork.Turn;

// TrafficBuilder, part: campus roundabout and avenue paths, bicycle lanes, busy weights, pedestrian plan. Moved unchanged from TrafficBuilder.cs.
public static partial class TrafficBuilder
{
    // ── the roundabout in front of the campus gate (north of 大學路 at 神農路) ──
    // One-way round the island (anticlockwise): in on the east half of the approach, round the east side, up the
    // campus avenue's east outer lane, over the 寧靜湖 bridge to the campus crossroad, right onto its east arm and
    // on through the engineering area's south bend to the north edge of the map.
    // Out of the campus the same way round: from the far end of the west arm, right onto the avenue at the crossroad,
    // down it on the west inner lane (the outer one is the bus lane at a 218–248), moving out to the outer lane
    // (b -5.6) after the bridge, since the island, guard booth and bollards by the gate (a 20–31) are at |b| < 2.4;
    // round the west side, out on the west half. Both turns at the crossroad are right turns: they don't cross.
    // Daxue frame: the roundabout centre is x' 0, z' 42.5; the avenue runs up z' (avenue a = z' - 42.5, b = x').
    // Avenue heights: up 1 m from a 70 to 104, the bridge, down from a 200 to 232 (see CampusAvenueBuilder).
    const float RingZ = 42.5f, RingR = 14f, AvenueB = 5.6f, AvenueInnerB = 1.9f, GateLane = 4.8f, GateMerge = 58f;
    const float AvenueFar = 322f;   // the busy stretch ends here, by the crossroad's northbound stop line (a 324.6)
    // the crossroad (CampusAvenueBuilder: centre a 341, arms 9 m half-wide out to |b| 120): each arm has a 3.7 m car lane
    // each way in the middle, planted dividers from |b| 23.5 (|c| 3.7–4.9, c = a − 341) and slow lanes outside them
    // (CampusAvenueBuilder.CampusArms). Traffic driving away from the avenue keeps to the south half: the car lane's
    // middle is a 339; turns from / to the avenue at a 325.5 and |b| 15 (clear of the sharp kerb corners at a 332,
    // |b| 11.75); the arms end at |b| 120
    const float ArmLaneA = 339f, TurnA = 325.5f, TurnB = 15f, ArmEndB = 116f;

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

    // Match the bridge cross section and both sides of the new stop. The base lateral
    // offset of a student can range from -0.6 to +1.3; keep their bodies clear of the kerbs.
    const float BikeLat = .35f;
    static float CampusCycleTrack(float a, bool east)
    {
        return Mathf.Lerp(CampusAvenueBuilder.GateTrackCentre(a), 11f, CampusAvenueBuilder.BridgeSplitProgress(a,east));
    }

    // On the crossroad's arms bicycles ride in the slow lanes (|c| 4.9–9, outside the planted dividers that start at
    // |b| 23.5): moved out by 4.6 m from the car lane (c ±2) between |b| 16 and 22, so the students' -0.6–1.3 m keeps them
    // at |c| 6–7.9.
    const float ArmBikeShift = 4.6f, ArmBikeB0 = 16f, ArmBikeB1 = 22f;
    // and keep out of the dividers when passing each other or going round something (bikeLeft): no further left than the
    // divider's outer kerb, |c| 4.9, 2.9 m out from the car lane's middle (|c| 2) — moving in step with bikeShift, so
    // from |b| 22 on, and the whole arm (the gap at the mid-block crosswalk too)
    const float ArmDividerLat = 2.9f;
    // The engineering slow lane spans 5.8–9 m from the centreline, beside a
    // 2.27 m car-lane offset. Blend across the open approach before the first island.
    static float EngineeringBlend(float b) => Mathf.InverseLerp(ArmEndB, 137.5f, b);

    static float[] CampusBikeLeft(TrafficNetwork.Segment sg, float[] shift)
    {
        var left = new float[sg.p.Length];
        bool any = false;
        for (int i = 0; i < left.Length; i++)
        {
            var q = sg.p[i];
            float b = q.x * Cos - (q.z - 150f) * Sin, a = q.x * Sin + (q.z - 150f) * Cos - RingZ;
            bool arm = a > TurnA + 2f && Mathf.Abs(b) > TurnB - 3f;
            left[i] = arm ? Mathf.Lerp(shift[i] - (ArmBikeShift - ArmDividerLat), 5.8f - 2.27f, EngineeringBlend(b))
                          : TrafficNetwork.NoBikeLeft;
            if (a >= 30f && a <= TurnA + .1f)
            {
                // Keep bicycles inside the dedicated cycle lane from the gate entrance, across the bridge (|b| >= 7.5 m),
                // and along the post-bridge divider up to the crossroad.
                float limit = a < 229f ? 7.5f : Mathf.Lerp(7.6f, CampusAvenueBuilder.TrackEdge, CampusAvenueBuilder.BridgeSplitProgress(a, b > 0));
                left[i] = limit - Mathf.Abs(b);
                any = true;
            }
            any |= arm;
        }
        return any ? left : null;
    }

    static float[] CampusBikeShift(TrafficNetwork.Segment sg)
    {
        var sh = new float[sg.p.Length];
        // Continuous bicycle offset across both crossroad turns so bicycles follow a smooth concentric arc
        // inside the corner asphalt straight from the avenue cycle track into the arm slow lane (and back),
        // without cutting across the car lane.
        float aveB = sg.name == "圓環_進校園" ? AvenueB : AvenueInnerB;
        float aveShiftAtTurn = Mathf.Max(0f, CampusCycleTrack(TurnA, sg.name == "圓環_進校園") - aveB - BikeLat);
        for (int i = 0; i < sh.Length; i++)
        {
            var q = sg.p[i];
            float b = q.x * Cos - (q.z - 150f) * Sin, a = q.x * Sin + (q.z - 150f) * Cos - RingZ;
            if (a > TurnA)
            {
                float absB = Mathf.Abs(b);
                if (absB >= TurnB)
                    sh[i] = Mathf.Lerp(ArmBikeShift, 4.65f, EngineeringBlend(b));
                else
                {
                    float u = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(aveB, TurnB, absB));
                    sh[i] = Mathf.Lerp(aveShiftAtTurn, ArmBikeShift, u);
                }
                continue;
            }
            float w = Mathf.InverseLerp(24f, 34f, a);
            if (w <= 0f) continue;
            float target = CampusCycleTrack(a, b > 0);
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
        AvenueLine(AvenueB, 20f, GateLane, 36f),
        AvenueLine(GateLane, 36f, 3.75f, GateMerge),
        AvenueLine(3.75f, GateMerge, 3.75f, 104f),
        AvenueLine(3.75f, 104f, 3.75f, 200f),
        AvenueLine(3.75f, 200f, 5.25f, 232f),
        AvenueLine(5.25f, 232f, AvenueB, TurnA),
        Curve(V3(DW(AvenueB, RingZ + TurnA)), V3(DaxueNorth), V3(DW(TurnB, RingZ + ArmLaneA)), V3(DaxueEast), Turn.Right),
        Line(DW(TurnB, RingZ + ArmLaneA), DW(ArmEndB, RingZ + ArmLaneA), 4f));

    // out of the campus: in along the crossroad's west arm, right onto the avenue, over to its inner lane, down it,
    // round the west side, out to the junction (x' -3, z' 23)
    static List<Vector3> CampusOutPath() => Join(
        Line(DW(-151f, RingZ + ArmLaneA), DW(-TurnB, RingZ + ArmLaneA), 4f),
        Curve(V3(DW(-TurnB, RingZ + ArmLaneA)), V3(DaxueEast), V3(DW(-AvenueInnerB, RingZ + TurnA)), V3(-DaxueNorth), Turn.Right),
        AvenueLine(-AvenueInnerB, TurnA, -AvenueInnerB, 232f),
        AvenueLine(-AvenueInnerB, 232f, -3.75f, 200f),
        AvenueLine(-3.75f, 200f, -3.75f, 104f),
        AvenueLine(-3.75f, 104f, -3.75f, GateMerge),
        AvenueLine(-3.75f, GateMerge, -GateLane, 36f),
        AvenueLine(-GateLane, 36f, -AvenueB, 20f),
        Curve(V3(DW(-AvenueB, RingZ + 20f)), V3(-DaxueNorth), V3(RingPoint(140f)), V3(RingTangent(140f)), Turn.Right),
        RingArc(140f, 235f),
        Curve(V3(RingPoint(235f)), V3(RingTangent(235f)), V3(DW(-3f, 23f)), V3(-DaxueNorth), Turn.Right));

    // Westbound half of the campus crossroad's west arm (opposite to CampusOutPath's eastbound entry).
    static List<Vector3> CampusWestArmOutboundPath() =>
        Line(DW(-22f, RingZ + 343f), DW(-151f, RingZ + 343f), 4f);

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
    // junction) down to the Hi-Life (萊爾富) at 三興路, and the L of shops west of 裕農路 (大學路's 123活力早餐屋 / 全家 →
    // the corner (7-ELEVEN) → 麥味登 on the 文學路 corner). Pedestrians spawn by length × this, and pick their way by it.
    // Vehicles go by Busy (the shop street out of the roundabout).
    static float PedBusy(Vector3 p)
    {
        if (Mathf.Abs(p.x) < 22f && p.z > -250f && p.z < 74f) return 5f;                   // 神農路 楊家豆漿 → 萊爾富
        if (p.x < -176f && p.x > -300f && p.z > 80f && p.z < 262f) return 5f;              // 123活力早餐屋 / 全家 → 麥味登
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
        public bool FreeOnly;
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
            // Outside the widened loop, clear of the gate monument and globe lamps.
            // Pass between the gatehouse and the first column, inside the stone wall.
            Vector2[] plaza = {
                DW(s * CrossX, NorthWalk), DW(s * 20.6f, 30f), DW(s * 23.65f, 36f),
                DW(s * 23.65f, 48f), DW(s * 18.5f, 55f), DW(s * 17.9f, 59f),
                DW(s * 17.9f, 69f), DW(s * 13.9f, 74.5f),
                DW(s * 13.9f, RingZ + (s<0 ? CampusAvenueBuilder.SideC - CampusAvenueBuilder.SideHw - 1f : 36.5f))
            };
            for (int i=1; i<plaza.Length; i++)
                lines.Add(new PedLine { A=plaza[i-1], B=plaza[i], HalfWidth=.6f });
        }

        // west of 裕農路: the L of shops, 大學路 from x' -281 (全家, next to 123活力早餐屋; west of it an empty lot to 升學路) east to
        // the corner (the 7-ELEVEN), then down 裕農路 to 麥味登 on the 文學路 corner (z 84.25 … 91). 大學路's sidewalk
        // here is 4 m too (line 1 m off the shop fronts at z' -4.25); 裕農路 has no sidewalks (2026/12/8): people walk on
        // the asphalt apron in front of the shops (x -183.75 … -180.5), 1 m off the fronts. Dead ends both: out of sight,
        // they've gone into a shop.
        const float YunongWalkX = -182.75f;
        var lCorner = DW((YunongWalkX - SouthWalk * Sin) / Cos, SouthWalk);
        lines.Add(new PedLine { A = DW(-281f, SouthWalk), B = lCorner, HalfWidth = .55f, Shops = new Vector2(-Sin, -Cos) });
        lines.Add(new PedLine { A = lCorner, B = new Vector2(YunongWalkX, 86.5f), HalfWidth = .55f, Shops = new Vector2(-1f, 0f) });

        // Free rides also populate the quieter stretches of 大學路.
        void Walk(Vector2 a, Vector2 b, float width = .4f, bool freeOnly = true) =>
            lines.Add(new PedLine { A = a, B = b, HalfWidth = width, FreeOnly = freeOnly });
        Walk(DW(-153, SouthWalk), DW(-70, SouthWalk));
        Walk(DW(-269, NorthWalk), DW(-70, NorthWalk));
        Walk(DW(70, SouthWalk), DW(163, SouthWalk));
        Walk(DW(70, NorthWalk), DW(190, NorthWalk));

        // Campus sidewalks (active in both delivery mode and free ride): bridge pavement, activity centre,
        // east/west arms, brick promenade, and engineering / CSIE walkways.
        Vector2 Campus(float b, float a) => DW(b, RingZ + a);
        foreach (int side in new[] { -1, 1 })
        {
            // Keep the walking line between the 12.7 m kerb and lamp bases at 13.8 m.
            // The lake boundary cuts diagonally into the pavement on the north ramp.
            Walk(Campus(side*13.13f, 79), Campus(side*13.13f, 202), .12f, false);
            Walk(Campus(side*13.13f, 210), Campus(side*13.13f, 323), .12f, false);
            Walk(Campus(side*23, 329), Campus(side*105, 329), .4f, false);
            Walk(Campus(side*23, 353), Campus(side*105, 353), .4f, false);
            Walk(Campus(side*4, 365), Campus(side*4, 450), .8f, false);
        }
        // engBuilding local origin is b=137.5, a=341. Walk behind the tree pits on the north and east roads.
        Vector2 Eng(float x, float z) => Campus(137.5f + x, 341 + z);
        Walk(Eng(8.5f,304.5f), Eng(101.5f,304.5f), .4f, false);
        Walk(Eng(109.4f,310), Eng(109.4f,374), .4f, false);
        Walk(Eng(110.2f,65f), Eng(110.2f,168f), .4f, false);
        Walk(Eng(110.2f,190f), Eng(110.2f,285f), .4f, false);
        Walk(Eng(131.5f,65f), Eng(131.5f,168f), .4f, false);
        Walk(Eng(131.5f,190f), Eng(131.5f,285f), .4f, false);
        Walk(Eng(131.5f,305f), Eng(131.5f,374f), .4f, false);
    }
}
