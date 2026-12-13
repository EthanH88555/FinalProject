using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using Turn = TrafficNetwork.Turn;

// TrafficBuilder, part: lunch parking spots and the ground probe. Moved unchanged from TrafficBuilder.cs.
public static partial class TrafficBuilder
{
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
}
