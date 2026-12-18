using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using Turn = TrafficNetwork.Turn;

// TrafficBuilder, part: building the network and its geometry helpers. Moved unchanged from TrafficBuilder.cs.
public static partial class TrafficBuilder
{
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

        var approach = CampusInPath();
        TrafficNetwork.Segment into;
        // the roundabout / campus gate: one lane in, one lane out, joined to the 大學路 junction
        {
            var daxue = nodes.First(n => n.Key == "Daxue");
            var arm = new Road { Name = "圓環", Rank = 1, Speed = 6f, Lanes = new[] { 0f }, Hw = 5f };
            daxue.Roads.Add((arm, 0f));
            into = new TrafficNetwork.Segment
            {
                name = "圓環_進校園", speed = arm.Speed, laneIndex = 0, laneCount = 1, rank = 3, node = -1, sink = true, signalGroup = -1,
                noScooter = true,   // 機車不能進校園 (小組決定): bicycles, e-bikes and cars only
            };
            SetLine(into, Join(approach, CampusAvenueBuilder.EngineeringInboundLane()));
            daxue.Out[(arm, 1)] = new[] { segs.Count }; segs.Add(into);
            var outOf = new TrafficNetwork.Segment
            {
                name = "圓環_出校園", speed = arm.Speed, laneIndex = 0, laneCount = 1, rank = 3, node = daxue.Index, signalGroup = 1,   // the cross street's phase, with 神農路
                noScooter = true,
            };
            SetLine(outOf, CampusOutPath());
            daxue.In[(arm, 1)] = new[] { segs.Count }; segs.Add(outOf);

            // Additional two-way lanes inside the campus (west arm outbound + engineering area roads).
            void AddCampusLane(string laneName, List<Vector3> pts, float shift = 0f, float leftLim = TrafficNetwork.NoBikeLeft)
            {
                if (pts == null || pts.Count < 2) return;
                var seg = new TrafficNetwork.Segment
                {
                    name = laneName, speed = arm.Speed, laneIndex = 0, laneCount = 1, rank = 3, node = -1,
                    sink = true, signalGroup = -1, noScooter = true,
                };
                SetLine(seg, pts);
                if (shift > 0f)
                {
                    seg.bikeShift = Enumerable.Repeat(shift, seg.p.Length).ToArray();
                    if (leftLim > TrafficNetwork.NoBikeLeft)
                        seg.bikeLeft = Enumerable.Repeat(leftLim, seg.p.Length).ToArray();
                }
                segs.Add(seg);
            }
            AddCampusLane("校內_西支線西行", CampusWestArmOutboundPath(), ArmBikeShift, ArmDividerLat);
            foreach (var (laneName, pts, hasStrips) in CampusAvenueBuilder.EngineeringExtraLanes())
                AddCampusLane(laneName, pts, hasStrips ? 4.65f : 0f, hasStrips ? 5.8f - 2.27f : TrafficNetwork.NoBikeLeft);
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
                        // The two tight right turns at Shengxue and the left to the outer
                        // lane need straight approaches to clear the kerbs and refuge noses.
                        bool tight = n.Key == "Shengxue" && (turn == Turn.Right ||
                                     (turn == Turn.Left && r.Name == "升學路" && ti == 1));
                        SetLine(c, tight ? ShengxueTurn(Last(lin), hin, lout.p[0], hout, turn)
                                         : Curve(Last(lin), hin, lout.p[0], hout, turn));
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
                freeOnly = l.FreeOnly,
                shopSide = new Vector3(l.Shops.x, 0f, l.Shops.y),
            };
            var pts = Line(l.A, l.B, 1f);
            // The bridge pavement is up to 1.17 m above ground.
            float maxY = (l.FreeOnly || l.A.y > 220f || l.B.y > 220f) ? 1.3f : .4f;
            for (int i = 0; i < pts.Count; i++) pts[i] = Ground(pts[i], maxY, out _);
            e.p = pts.ToArray(); e.d = Cumulative(e.p); e.length = e.d[e.d.Length - 1];
            edges.Add(e);
        }
        var pnodes = pedNodes.Select((p, i) => new TrafficNetwork.PedNode
        {
            pos = Ground(new Vector3(p.x, 0f, p.y), (p.y > 220f || edges.Any(e => e.freeOnly && (e.a == i || e.b == i))) ? 1.3f : .4f, out _),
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

        // Keep campus density based on the avenue, independent of the length of its extension.
        foreach (var sg in segs) sg.busy = Busy(sg.p[(sg == into ? approach.Count : sg.p.Length) / 2]);
        foreach (var sg in segs)
            if (sg.name == "圓環_進校園" || sg.name == "圓環_出校園") { sg.bikeShift = CampusBikeShift(sg); sg.bikeLeft = CampusBikeLeft(sg, sg.bikeShift); }
        foreach (var e in edges) e.busy = PedBusy(e.p[e.p.Length / 2]);
        var spots = ParkSpots(segs, edges, pnodes, out string parkReport);

        var net = ScriptableObject.CreateInstance<TrafficNetwork>();
        net.segments = segs.ToArray();
        net.engineeringStart = into.d[approach.Count - 1];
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

    // Orthogonal approaches: insert a quarter turn between the two lane tangents.
    static List<Vector3> ShengxueTurn(Vector3 start, Vector3 incoming, Vector3 end, Vector3 outgoing, Turn turn)
    {
        float radius = turn == Turn.Right ? 5.4f : 7.5f;
        var corner = start + incoming * Vector3.Dot(end - start, incoming);
        var centre = corner + (outgoing - incoming) * radius;
        var points = new List<Vector3> { start };
        const int steps = 16;
        for (int i = 0; i <= steps; i++)
        {
            float angle = i * Mathf.PI / (2f * steps);
            points.Add(centre + radius * (incoming * Mathf.Sin(angle) - outgoing * Mathf.Cos(angle)));
        }
        points.Add(end);
        return points;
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
}
