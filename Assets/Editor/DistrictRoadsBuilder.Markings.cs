using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// DistrictRoadsBuilder, part: rounded corners, lane markings, arrows, guide lines, street lights, small fills. Moved unchanged from DistrictRoadsBuilder.cs.
public static partial class DistrictRoadsBuilder
{
    // ───────────────────────── rounded corners (2026/12/9) ─────────────────────────
    // Where two streets meet at right angles and at least one has kerbs, each corner is rounded (CornerKit): the kerb
    // follows an arc tangent to both kerb lines, the old square corner becomes road, the sidewalk follows the arc and
    // the crosswalks carry on over the new road up to it. The radius goes with the narrower street (half width less
    // 1 m, 3 … 6 m), so the right turns (TrafficBuilder) keep about 1.5 m or more off the kerb. Not where the shops on
    // Yunong Rd's west side stand on the corner (文學路), nor on the lanes or the streets in Daxue's frame.

    const float CornerMin = 3f, CornerMax = 6f;

    static float CornerR(Road ns, Road ew, int sx, int sz)
    {
        if (!ns.NS || ew.NS || !ns.IsMain || !ew.IsMain || ns.Local || ew.Local || (ns.Apron && ew.Apron)) return 0f;
        if (ew.Name.StartsWith("文學路")) return 0f;
        if (ew.C < ns.A - .05f || ew.C > ns.B + .05f || ns.C < ew.A - .05f || ns.C > ew.B + .05f) return 0f;
        float r = Mathf.Clamp(Mathf.Min(ns.Hw, ew.Hw) - 1f, CornerMin, CornerMax);
        // both streets carry on past the corner for more than the arc
        float nsArm = sz > 0 ? ns.B - (ew.C + ew.AsphaltHw) : ew.C - ew.AsphaltHw - ns.A;
        float ewArm = sx > 0 ? ew.B - (ns.C + ns.AsphaltHw) : ns.C - ns.AsphaltHw - ew.A;
        return nsArm > r + 1f && ewArm > r + 1f ? r : 0f;
    }

    // the radius of the corner on side s of r, at the end e (along r) of the crossing street p
    static float RoundAt(Road r, int s, Road p, int e) => r.NS ? CornerR(r, p, s, e) : CornerR(p, r, e, s);

    static CornerKit Corner(Road ns, Road ew, int sx, int sz, float R) =>
        new CornerKit(new Vector2(ns.C + sx * ns.AsphaltHw, ew.C + sz * ew.AsphaltHw), new Vector2(0f, sz), new Vector2(sx, 0f), R);

    static float KerbOf(Road a, Road b) => a.Apron ? b.KerbW : b.Apron ? a.KerbW : Mathf.Min(a.KerbW, b.KerbW);
    static float Reach(Road r) => r.Apron ? 0f : r.KerbW + r.WalkW;

    // the kerb arc, the road filling the old corner and the sidewalk inside the arc
    static void CornerPieces(MB mb, CornerKit c, float kerb, float out1, float out2, Material walk, float gutterW = 0f)
    {
        foreach (var q in c.Band(c.R - kerb, c.R)) mb.Prism(curb, q, 0f, KerbH);
        if (gutterW > 0f) foreach (var q in c.Band(c.R, c.R + gutterW)) mb.Prism(gutter, q, 0f, RoadY + .002f);
        mb.Prism(asphalt, c.Wedge(c.R + gutterW), 0f, RoadY);
        foreach (var half in c.Sidewalk(c.R - kerb, out1, out2)) mb.Prism(walk, half, 0f, WalkH);
    }

    // more stripes of a crosswalk (bars 0.45 m every 0.85 m, 4 m long) past the kerb line, each as long as the road
    // under it allows: `first` is the centre of the first new stripe, `step` the way they go, `start` where they start
    // (along `dir`)
    static void CornerStripes(MB paint, CornerKit c, Func<float, Vector2> start, Vector2 dir, float first, float step, float limit, float margin = .15f)
    {
        for (float v = first; Mathf.Abs(v - first) < limit; v += step)
        {
            var s0 = start(v);
            float len = c.StripeLength(s0, dir, .45f, 4f, margin);
            if (len >= 1f) paint.Prism(white, CornerKit.Stripe(s0, dir, len, .45f), PaintY0, PaintY1);
        }
    }

    static void BuildCorners(Transform parent, List<Road> roads)
    {
        var g = Group("轉角", parent);
        var mb = new MB(); var paint = new MB();
        int n = 0;
        foreach (var ns in roads.Where(r => r.NS))
        foreach (var ew in roads.Where(r => !r.NS))
        foreach (int sx in new[] { -1, 1 })
        foreach (int sz in new[] { -1, 1 })
        {
            float R = CornerR(ns, ew, sx, sz);
            if (R <= 0f) continue;
            var c = Corner(ns, ew, sx, sz, R);
            CornerPieces(mb, c, KerbOf(ns, ew), Reach(ns), Reach(ew), WalkMat(ns.Apron ? ew : ns));
            n++;
            if (!Crosswalk(ns, ew)) continue;
            int Bars(Road r) => Mathf.FloorToInt(2f * (r.Hw - .6f) / .85f) + 1;
            // across ns, on its arm sz (as BuildMarkings: from ew.Hw + 0.75 beyond ew's centre, 4 m on)
            if (!ns.Apron && ArmLen(ns, ew, sz) > ew.Hw + 6.5f)
            {
                float near = ew.C + sz * (ew.Hw + .75f);
                CornerStripes(paint, c, v => new Vector2(ns.C + sx * v, near), new Vector2(0f, sz), (Bars(ns) - 1) * .85f / 2f + .85f, .85f, R + 2f);
            }
            if (!ew.Apron && ArmLen(ew, ns, sx) > ns.Hw + 6.5f)
            {
                float near = ns.C + sx * (ns.Hw + .75f);
                CornerStripes(paint, c, v => new Vector2(near, ew.C + sz * v), new Vector2(sx, 0f), (Bars(ew) - 1) * .85f / 2f + .85f, .85f, R + 2f);
            }
        }
        Emit(g, "路面", mb, true);
        Emit(g, "標線", paint, false);
    }

    static CornerKit DaxueCorner(Road r, int side)
    {
        if (!r.Daxue || !r.IsMain) return null;
        // Shengxue is perpendicular in the avenue frame. Follow the asphalt apron,
        // ending the radius exactly at the back of the Daxue sidewalk.
        if (r.Local)
            return new CornerKit(new Vector2(r.C + side*r.AsphaltHw,0),
                new Vector2(side,0), Vector2.down, DaxueKerb + DaxueWalk);
        // the west corner is obtuse: the right turn from Daxue sweeps in from the stop line, well before the corner, so
        // the kerb needs a much bigger radius to stay 1.5 m clear of it (fitted to the TrafficBuilder paths, 2026/12/9)
        float R = side < 0 && ObtuseR.TryGetValue(r.Name, out float big) ? big : Mathf.Clamp(r.Hw - 1f, CornerMin, CornerMax);
        float x = r.C + side * r.AsphaltHw;   // the street's kerb (or the apron's edge) in world x
        var k = new Vector2((x - 0f * Sin) / Cos, 0f);
        return new CornerKit(k, new Vector2(side, 0f), new Vector2(Sin, -Cos), R);
    }

    // Lane lines, edge lines, centre line, crosswalks and stop lines (Taiwan style, like the side streets at B and C).
    // Lines stop at a crosswalk's stop line (2 m before it), or just past the sidewalk of a street without crosswalks;
    // a lane coming in only breaks the edge line on its side.
    static void BuildMarkings(Transform g, Road r, List<Road> all)
    {
        var mb = new MB();
        var cuts = new List<(float, float)>();
        var edgeCuts = new Dictionary<int, List<(float, float)>> { { -1, new List<(float, float)>() }, { 1, new List<(float, float)>() } };
        foreach (var p in all.Where(p => Crosses(r, p)))
        {
            if (r.C == FunongX && p.C == Lane186Z)
            {
                // 186巷 now crosses both carriageways. Keep the major road priority.
                cuts.Add((p.C-p.Hw-.5f, p.C+p.Hw+.5f));
            }
            else if (p.IsMain)
            {
                float half = StopDist(r, p) + .4f;   // lines end at the stop line
                cuts.Add((p.C - half, p.C + half));
            }
            else
                foreach (int s in new[] { -1, 1 })
                    if (Attached(r, p, s)) edgeCuts[s].Add((p.C - p.Hw - .5f, p.C + p.Hw + .5f));
        }
        float Pad(bool join, bool cap, bool barrier) => join ? 0f : cap ? .5f : barrier ? 1.5f : 0f;
        float lo = r.A + Pad(r.JoinA, r.CapA, r.BarrierA), hi = r.B - Pad(r.JoinB, r.CapB, r.BarrierB);
        if (r.Daxue) hi = DaxueTop(r) - 6.15f;

        void Line(float v0, float v1, Material m, IEnumerable<(float, float)> gaps)
        {
            foreach (var (a, b) in Subtract(lo, hi, gaps))
                if (b - a > 3f) RRect(mb, r, m, a, b, v0, v1, PaintY0, PaintY1, null);   // no stubs left between two cuts
        }
        if (r.Centre && !r.YellowDash.HasValue)
            foreach (int s in new[] { -1, 1 }) Line(s * .08f, s * .23f, yellow, cuts);
        if (r.YellowDash.HasValue)
            for (float a = r.YellowDash.Value; a + DashLen <= hi + .01f; a += DashStep)
                if (a >= lo - .01f) RRect(mb, r, yellow, a, a + DashLen, -.06f, .06f, PaintY0, PaintY1 + .01f, null);
        if (r.Edge)
            foreach (int s in new[] { -1, 1 }) Line(s * (r.Hw - .375f), s * (r.Hw - .225f), white, cuts.Concat(edgeCuts[s]));
        foreach (float o in r.Lanes)
            foreach (var (a, b) in Subtract(lo, hi, cuts))
            {
                // a dash may hang over an end that carries on an existing street (its dashes were cut short there)
                float slackLo = r.JoinA && Mathf.Abs(a - lo) < .01f ? DashLen : 0f, slackHi = r.JoinB && Mathf.Abs(b - hi) < .01f ? DashLen : 0f;
                var starts = new List<float>();
                if (r.Phase.HasValue)
                {
                    float first = r.Phase.Value + Mathf.Ceil((a - slackLo - r.Phase.Value - .01f) / DashStep) * DashStep;
                    for (float d = first; d + DashLen <= b + slackHi + .01f; d += DashStep) starts.Add(d);
                }
                else
                    for (float d = a; d + DashLen <= b + .01f; d += DashStep) starts.Add(d);
                foreach (float d in starts)
                    foreach (int s in new[] { -1, 1 }) RRect(mb, r, white, d, d + DashLen, s * o - .075f, s * o + .075f, PaintY0, PaintY1, null);
            }

        // crosswalks: 4 m long in front of the crossing street's sidewalk, bars 0.45 m every 0.85 m; stop line 1 m behind
        void CrosswalkAt(float near, int arm, float extraWidth = 0f)   // near: along-distance of the crosswalk's junction side; arm: which way the arm runs
        {
            int bars = Mathf.FloorToInt(2f * (r.Hw + extraWidth - .6f) / .85f) + 1;
            float first = -(bars - 1) * .85f / 2f;
            for (int i = 0; i < bars; i++)
                RRect(mb, r, white, near, near + arm * 4f, first + i * .85f - .225f, first + i * .85f + .225f, PaintY0, PaintY1, null);
            int half = r.NS ? -arm : arm;   // keep right: traffic coming in on this arm uses this half
            RRect(mb, r, white, near + arm * 5f, near + arm * 5.4f, half * .15f, half * (r.Hw - .22f), PaintY0, PaintY1, null);
        }
        void StopLine(float far, int arm)   // far: along-distance of the stop line's edge away from the junction
        {
            int half = r.NS ? -arm : arm;
            RRect(mb, r, white, far - arm * .4f, far, half * .15f, half * (r.Hw - .22f), PaintY0, PaintY1, null);
        }
        foreach (var p in all.Where(p => p.IsMain && Crosses(r, p)))
            foreach (int arm in new[] { -1, 1 })
            {
                float stop = StopDist(r, p), len = ArmLen(r, p, arm);
                if (Crosswalk(r, p))
                {
                    if (len > stop + .75f)
                        CrosswalkAt(p.C + arm * (stop - 5f), arm, IsWenxueJunction(r, p) && r.NS ? 2.1f : 0f);
                }
                else if (len > stop + 1.4f) StopLine(p.C + arm * (stop + .4f), arm);
                // arrows: 2 m behind the stop line, for the ways the traffic coming in on this arm can go
                if (len < stop + 7.5f + 1f) continue;
                var d = r.NS ? new Vector2(0f, -arm) : new Vector2(-arm, 0f);
                var left = new Vector2(-d.y, d.x);
                int ls = (int)Mathf.Sign(p.NS ? left.y : left.x);
                LaneArrows(mb, r, p.C + arm * (stop + 6.5f), arm, HasArm(r, p, -arm), HasArm(p, r, ls), HasArm(p, r, -ls));
            }
        if (r.Daxue)
        {
            float top = DaxueTop(r);
            CrosswalkAt(top, -1);
            LaneArrows(mb, r, top - 11.5f, -1, false, true, true);   // a T junction: left or right onto Daxue Rd
        }
        if (!r.NS) CornerGuides(mb, r, all);
        Emit(g, "標線", mb, false);
    }

    // how far a street keeps out from the junction: the stop line's junction-side edge
    // (crosswalk: 1 m behind it; otherwise just past the crossing street's sidewalk)
    static float StopDist(Road r, Road p) =>
        IsWenxueJunction(r, p) ? WenxueCrossing(r.NS) + 5f :
        Crosswalk(r, p) ? p.Hw + 5.75f : p.Outer + .5f;
    // how far r runs on past p's centre line on side a, and whether that is a real arm (more than a stub)
    static float ArmLen(Road r, Road p, int a) => a > 0 ? r.B - p.C : p.C - r.A;
    static bool HasArm(Road r, Road p, int a) => ArmLen(r, p, a) > p.Hw + 4f;

    // Direction arrows for the traffic coming in on arm `arm` of r, base at along-distance `u`. Two lanes each way:
    // the inner lane turns left (and goes straight), the outer one turns right; one lane: one arrow with every way.
    static void LaneArrows(MB mb, Road r, float u, int arm, bool S, bool L, bool R)
    {
        if (!S && !L && !R) return;
        int half = r.NS ? -arm : arm;
        var d = r.NS ? new Vector2(0f, -arm) : new Vector2(-arm, 0f);
        Vector2 At(float v) { var p = RPoint(r, u, half * v); return new Vector2(p.x, p.z); }
        float edge = r.Hw - .375f;
        if (r.Lanes.Length > 0)
        {
            float o = r.Lanes[0];
            // inner: left (+ straight); without a left, straight; else right. Outer: the mirror image.
            if (L) ArrowShape(mb, At((.23f + o) / 2f), d, S, true, false);
            else ArrowShape(mb, At((.23f + o) / 2f), d, S, false, !S && R);
            if (R) ArrowShape(mb, At((o + edge) / 2f), d, S, false, true);
            else ArrowShape(mb, At((o + edge) / 2f), d, S, !S && L, false);
        }
        else ArrowShape(mb, At((.23f + edge) / 2f), d, S, L, R);
    }

    // the road arrow of the original junction: shaft 3 m × 0.22 m, head 1.1 m long and 0.9 m wide; a turn adds a 45°
    // branch (or, without straight ahead, the shaft bends 90° to that side)
    static void ArrowShape(MB mb, Vector2 p, Vector2 d, bool S, bool L, bool R)
    {
        var right = new Vector2(d.y, -d.x);
        Vector2 P(float side, float fwd) => p + right * side + d * fwd;
        void Bar(Vector2 a, Vector2 b) => mb.Prism(white, OBox((a + b) / 2f, (b - a).normalized, (b - a).magnitude / 2f, .11f), PaintY0, PaintY1);
        void Head(Vector2 a, Vector2 dir, float scale)
        {
            var n = new Vector2(dir.y, -dir.x);
            mb.Prism(white, new List<Vector2> { a - n * .45f * scale, a + n * .45f * scale, a + dir * 1.1f * scale }, PaintY0, PaintY1);
        }
        if (S)
        {
            Bar(P(0f, 0f), P(0f, 3f));
            Head(P(0f, 3f), d, 1f);
            foreach (var (on, side) in new[] { (L, -1f), (R, 1f) })
            {
                if (!on) continue;
                var dir = (d + right * side).normalized;
                Bar(P(0f, 1.3f), P(side * .78f, 2.08f));
                Head(P(side * .78f, 2.08f), dir, .8f);
            }
        }
        else
        {
            Bar(P(0f, 0f), P(0f, 2.11f));
            foreach (var (on, side) in new[] { (L, -1f), (R, 1f) })
            {
                if (!on) continue;
                Bar(P(0f, 2f), P(side * .9f, 2f));
                Head(P(side * .9f, 2f), right * side, .9f);
            }
        }
    }

    // Where two streets meet in a corner (each has only the one arm), a dashed guide line carries the centre line round
    // the bend, like the ones at the Daxue junction: 0.5 m dashes, 0.5 m gaps, 0.15 m wide.
    static void CornerGuides(MB mb, Road r, List<Road> all)
    {
        foreach (var p in all.Where(p => p.IsMain && p.NS && Crosses(r, p)))
        {
            var ra = new[] { -1, 1 }.Where(a => HasArm(r, p, a)).ToList();
            var pa = new[] { -1, 1 }.Where(a => HasArm(p, r, a)).ToList();
            if (ra.Count != 1 || pa.Count != 1) continue;
            int ar = ra[0], ap = pa[0];
            var pts = new List<Vector2> { new Vector2(p.C + ar * (StopDist(r, p) + .4f), r.C) };
            var c = new Vector2(p.C + ar * p.Hw, r.C + ap * r.Hw);
            for (int i = 0; i <= 24; i++)
            {
                float t = Mathf.PI / 2f * i / 24f;
                pts.Add(c + new Vector2(-ar * p.Hw * Mathf.Sin(t), -ap * r.Hw * Mathf.Cos(t)));
            }
            pts.Add(new Vector2(p.C, r.C + ap * (StopDist(p, r) + .4f)));
            DashedPath(mb, pts, .5f, .5f, .075f, white);
        }
    }

    static void DashedPath(MB mb, List<Vector2> pts, float dash, float gap, float halfW, Material m)
    {
        var cum = new List<float> { 0f };
        for (int i = 1; i < pts.Count; i++) cum.Add(cum[i - 1] + Vector2.Distance(pts[i - 1], pts[i]));
        Vector2 At(float s)
        {
            int i = 1;
            while (i < pts.Count - 1 && cum[i] < s) i++;
            float seg = cum[i] - cum[i - 1];
            return seg < 1e-5f ? pts[i] : Vector2.Lerp(pts[i - 1], pts[i], (s - cum[i - 1]) / seg);
        }
        float total = cum[cum.Count - 1];
        for (float s = gap; s + dash <= total - gap + .01f; s += dash + gap)
        {
            Vector2 a = At(s), b = At(s + dash);
            if ((b - a).sqrMagnitude < 1e-6f) continue;
            mb.Prism(m, OBox((a + b) / 2f, (b - a).normalized, (b - a).magnitude / 2f, halfW), PaintY0, PaintY1);
        }
    }

    // street lights every 40 m, staggered between the two sidewalks, clear of junctions
    static int PlaceLights(Transform g, Road r, List<Road> all)
    {
        if (!r.Lights) return 0;
        var busy = all.Where(p => Crosses(r, p)).Select(p => (p.C - p.Outer - 3f, p.C + p.Outer + 3f)).ToList();
        float hi = r.Daxue ? DaxueTop(r) - 8f : r.B - 3f;
        var t = Group("路燈", g);
        int n = 0;
        foreach (int s in new[] { -1, 1 })
            for (float u = r.A + (s < 0 ? 20f : 40f); u < hi; u += 40f)
            {
                if (u < r.A + 3f || busy.Any(b => u > b.Item1 && u < b.Item2)) continue;
                float rot = r.NS ? (s < 0 ? 90f : -90f) : (s < 0 ? 0f : 180f);
                var pos = RPoint(r, u, s * (r.Hw + r.KerbW + .6f));
                Place(streetLightPf, t, new Vector3(pos.x, r.Apron ? RoadY : WalkH, pos.z), rot, 1f);   // apron: same spot, on the road
                n++;
            }
        return n;
    }

    // Small fills where the new streets meet what is already there.
    static void BuildSpecialPieces(Transform parent)
    {
        var g = Group("接合處", parent);
        var mb = new MB();
        // the lane west of the car park runs on north as the plaza block's dirt road (x -110 .. -104.7, raised 0.15 from
        // the end of the asphalt): a ramp up to it
        {
            float x0 = -109.3f, x1 = -104.7f, z0 = FarmLaneEnd - 3f, z1 = FarmLaneEnd;
            Vector3 a0 = new(x0, RoadY, z0), a1 = new(x1, RoadY, z0), b0 = new(x0, WalkH, z1), b1 = new(x1, WalkH, z1);
            mb.Poly(asphalt, new[] { a0, b0, b1, a1 }, new Vector3(0f, z1 - z0, -(WalkH - RoadY)).normalized);
            mb.Poly(asphalt, new[] { a0, new Vector3(x0, 0f, z0), new Vector3(x0, 0f, z1), b0 }, Vector3.left);
            mb.Poly(asphalt, new[] { a1, b1, new Vector3(x1, 0f, z1), new Vector3(x1, 0f, z0) }, Vector3.right);
        }
        Emit(g, "坡道_接廣場泥土路", mb, true);
    }
}
