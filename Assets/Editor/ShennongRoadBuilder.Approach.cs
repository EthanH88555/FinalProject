using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// ShennongRoadBuilder, part: moving the campus part, the roundabout approach, the mouth's rounded corners on Daxue Rd. Moved unchanged from ShennongRoadBuilder.cs.
public static partial class ShennongRoadBuilder
{
    // Turns the roundabout part of the gate area to face Daxue Rd and sets it on Daxue's north side: every direct child of
    // the gate area's (active) groups whose geometry starts north of the cross street's north kerb. The cross street, its
    // signals, crosswalks and sidewalks stay. Pieces that would reach into Daxue Rd (the plazas' south ends) are cut off
    // behind its north kerb. The marker child remembers the move already applied (position = offset, rotation = turn,
    // applied to the pre-move positions), so running the builder again is safe.
    static void PlaceCampus(Transform gate, List<string> log)
    {
        var marker = gate.Find(LiftMarker);
        Vector3 tOld = marker ? marker.localPosition : Vector3.zero, tNew = CampusOffset;
        Quaternion qOld = marker ? marker.localRotation : Quaternion.identity, qNew = DaxueRot;
        Vector3 Unmove(Vector3 w, Quaternion q, Vector3 t) => Quaternion.Inverse(q) * (w - t);
        float threshold = 124f + GateShift;   // design z 124: just past the cross street's north kerb (123.8)
        var moved = new List<Transform>();
        foreach (Transform group in gate)
        {
            if (!group.gameObject.activeSelf || group.name == LiftMarker) continue;
            foreach (Transform u in group)
            {
                // the cross street's own pieces always stay, including its north crosswalk and southbound stop line
                if (CrossStreetParts.Contains(u.name)) continue;
                float min = MinZ(u, w => Unmove(w, qOld, tOld));
                if (min == float.MaxValue || min < threshold - .01f) continue;
                moved.Add(u);
            }
        }
        foreach (var u in moved)
        {
            Undo.RecordObject(u, "place campus");
            u.SetPositionAndRotation(qNew * Unmove(u.position, qOld, tOld) + tNew, qNew * Quaternion.Inverse(qOld) * u.rotation);
        }

        // cut what reaches into Daxue Rd (pre-move z below the back of its north kerb)
        float cut = CampusKerb + DaxueKerb;
        int clipped = 0;
        float edge = 0f;
        foreach (var mf in moved.SelectMany(u => u.GetComponentsInChildren<MeshFilter>(true)).ToList())
        {
            var mesh = mf.sharedMesh;
            if (!mesh || !mesh.isReadable) continue;
            var l2w = mf.transform.localToWorldMatrix;
            var v = mesh.vertices;
            var d = new float[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                var p = Unmove(l2w.MultiplyPoint3x4(v[i]), qNew, tNew);
                d[i] = p.z - cut;
                if (Mathf.Abs(d[i]) < .02f) edge = Mathf.Max(edge, Mathf.Abs(p.x));   // where the cut plazas end along the kerb
            }
            if (d.Length == 0 || d.Min() >= -.001f) continue;
            if (d.Max() <= .001f)
            {
                Undo.RecordObject(mf.gameObject, "hide");
                mf.gameObject.SetActive(false);
                continue;
            }
            var m = ClipMesh(mesh, d);
            foreach (var x in m.vertices)
            {
                var p = Unmove(l2w.MultiplyPoint3x4(x), qNew, tNew);
                if (Mathf.Abs(p.z - cut) < .02f) edge = Mathf.Max(edge, Mathf.Abs(p.x));
            }
            if (AssetDatabase.LoadAssetAtPath<Object>(ClipMeshPath)) AssetDatabase.AddObjectToAsset(m, ClipMeshPath);
            else AssetDatabase.CreateAsset(m, ClipMeshPath);
            Undo.RecordObject(mf, "clip");
            mf.sharedMesh = m;
            foreach (var mc in mf.GetComponents<MeshCollider>().Where(c => c.sharedMesh == mesh))
            {
                Undo.RecordObject(mc, "clip");
                mc.sharedMesh = m;
            }
            foreach (var bc in mf.GetComponents<BoxCollider>())
            {
                Undo.RecordObject(bc, "clip");
                bc.center = m.bounds.center;
                bc.size = m.bounds.size;
            }
            clipped++;
        }
        if (clipped > 0) AssetDatabase.SaveAssets();
        if (edge > 9.8f) campusWalkStart = edge;

        var ext = gate.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Main_Road_Extension");
        if (ext)
        {
            float lo = 100f + GateShift, hi = MouthAsphalt;
            Undo.RecordObject(ext, "stretch asphalt");
            ext.position = new Vector3(ext.position.x, ext.position.y, (lo + hi) * .5f);
            var s = ext.localScale;
            s.z = (hi - lo) / ext.parent.lossyScale.z;
            ext.localScale = s;
        }
        if (!marker)
        {
            marker = new GameObject(LiftMarker).transform;
            marker.SetParent(gate, false);
            Undo.RegisterCreatedObjectUndo(marker.gameObject, "lift marker");
        }
        Undo.RecordObject(marker, "lift marker");
        marker.localPosition = tNew;
        marker.localRotation = qNew;
        var centre = qNew * new Vector3(0f, 0f, 148f + GateShift) + tNew;
        log.Add($"校門區圓環以北的 {moved.Count} 組物件轉 {DaxueAngle}° 移到大學路北側（圓環中心 x {centre.x:F1}, z {centre.z:F1}），" +
                $"裁掉伸進大學路的 {clipped} 個網格");
    }

    // lowest z of a piece's geometry, measured in the frame `toFrame` maps world points into
    static float MinZ(Transform u, Func<Vector3, Vector3> toFrame)
    {
        float min = float.MaxValue;
        foreach (var r in u.GetComponentsInChildren<Renderer>(false))
        {
            var mf = r.GetComponent<MeshFilter>();
            if (mf && mf.sharedMesh && mf.sharedMesh.isReadable)
            {
                var l2w = mf.transform.localToWorldMatrix;
                foreach (var v in mf.sharedMesh.vertices) min = Mathf.Min(min, toFrame(l2w.MultiplyPoint3x4(v)).z);
            }
            else min = Mathf.Min(min, toFrame(r.bounds.center).z);
        }
        return min;
    }

    // keeps the part of a mesh where d >= 0 (d given per vertex, linear across each triangle)
    static Mesh ClipMesh(Mesh src, float[] d)
    {
        var pos = src.vertices; var nrm = src.normals; var tan = src.tangents; var uv = src.uv; var uv2 = src.uv2; var col = src.colors;
        int n = pos.Length;
        bool hn = nrm.Length == n, ht = tan.Length == n, hu = uv.Length == n, hu2 = uv2.Length == n, hc = col.Length == n;
        var P = new List<Vector3>(); var N = new List<Vector3>(); var T = new List<Vector4>();
        var U = new List<Vector2>(); var U2 = new List<Vector2>(); var C = new List<Color>();
        var kept = new Dictionary<int, int>();
        var cuts = new Dictionary<(int, int), int>();
        int Keep(int i)
        {
            if (kept.TryGetValue(i, out int k)) return k;
            kept[i] = k = P.Count;
            P.Add(pos[i]);
            if (hn) N.Add(nrm[i]);
            if (ht) T.Add(tan[i]);
            if (hu) U.Add(uv[i]);
            if (hu2) U2.Add(uv2[i]);
            if (hc) C.Add(col[i]);
            return k;
        }
        int Cut(int i, int j)
        {
            int a = Mathf.Min(i, j), b = Mathf.Max(i, j);
            if (cuts.TryGetValue((a, b), out int k)) return k;
            float t = d[a] / (d[a] - d[b]);
            cuts[(a, b)] = k = P.Count;
            P.Add(Vector3.Lerp(pos[a], pos[b], t));
            if (hn) N.Add(Vector3.Lerp(nrm[a], nrm[b], t).normalized);
            if (ht) T.Add(Vector4.Lerp(tan[a], tan[b], t));
            if (hu) U.Add(Vector2.Lerp(uv[a], uv[b], t));
            if (hu2) U2.Add(Vector2.Lerp(uv2[a], uv2[b], t));
            if (hc) C.Add(Color.Lerp(col[a], col[b], t));
            return k;
        }
        var subs = new List<List<int>>();
        for (int s = 0; s < src.subMeshCount; s++)
        {
            var tris = src.GetTriangles(s);
            var o = new List<int>();
            for (int t = 0; t < tris.Length; t += 3)
            {
                int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                int inside = (d[a] >= 0f ? 1 : 0) + (d[b] >= 0f ? 1 : 0) + (d[c] >= 0f ? 1 : 0);
                if (inside == 0) continue;
                if (inside == 3) { o.Add(Keep(a)); o.Add(Keep(b)); o.Add(Keep(c)); continue; }
                if (inside == 1)
                {
                    while (d[a] < 0f) (a, b, c) = (b, c, a);
                    int ka = Keep(a), ab = Cut(a, b), ac = Cut(a, c);
                    o.Add(ka); o.Add(ab); o.Add(ac);
                }
                else
                {
                    while (d[c] >= 0f) (a, b, c) = (b, c, a);
                    int ka = Keep(a), kb = Keep(b), bc = Cut(b, c), ca = Cut(c, a);
                    o.Add(ka); o.Add(kb); o.Add(bc);
                    o.Add(ka); o.Add(bc); o.Add(ca);
                }
            }
            subs.Add(o);
        }
        var m = new Mesh { name = src.name.EndsWith("_DaxueCut") ? src.name : src.name + "_DaxueCut" };
        if (P.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        m.SetVertices(P);
        if (hn) m.SetNormals(N);
        if (ht) m.SetTangents(T);
        if (hu) m.SetUVs(0, U);
        if (hu2) m.SetUVs(1, U2);
        if (hc) m.SetColors(C);
        m.subMeshCount = subs.Count;
        for (int s = 0; s < subs.Count; s++) m.SetTriangles(subs[s], s);
        m.RecalculateBounds();
        return m;
    }

    // Shennong Rd between the gate area's cross street and Daxue Rd (45 m crosswalk to crosswalk), with the original cross-section.
    // The asphalt is the gate area's Main_Road_Extension (up to MouthAsphalt) plus a piece cut to Daxue's slanted edge;
    // at the south end the cross street's north kerb and sidewalk (x > 13) are the gate area's own, so only the corner
    // (x 10.5 .. 13) is paved here, like BuildGateConnection. At the north end every strip is cut along Daxue Rd:
    // gutters at its kerb face, the kerbs at the back of Daxue's kerb, the sidewalks where Daxue's sidewalk begins.
    static void BuildRoundaboutApproach(Transform g, System.Random rng)
    {
        float kerb0 = 123.6f + GateShift, sidewalkEnd = 127.8f + GateShift;
        float z0 = kerb0;
        float medianStart = CrossNorth + 5.5f, yellowStart = CrossNorth + 7f;   // like a junction with Hw = 7 centred on 116
        foreach (int s in new[] { -1, 1 })
        {
            Box("Main_Edge", g, s * 8.75f, s * 8.9f, .025f, .035f, ApproachDashStart, MouthCw0, white, false);
            Box("Median_Yellow", g, s * 1.58f, s * 1.73f, .025f, .035f, yellowStart, MouthCw0 - 2.5f, yellow, false);
        }
        BuildApproachNorthEnd(g);
        BuildGateCorners(g, 1);
        Box("MedianCurb", g, -1.5f, 1.5f, 0f, .2f, medianStart, MouthCw0 - 1f, curb);
        Box("MedianGrass", g, -1.3f, 1.3f, .2f, .21f, medianStart + .2f, MouthCw0 - 1.2f, grass, false);
        Prism("Asphalt_Mouth", g, BelowDaxue(Rect(-9.8f, 9.8f, MouthAsphalt, DaxueSouth + 12f), .45f), 0f, .02f, asphalt);

        // crosswalk across Shennong at the mouth, northbound stop line and arrows (copies of the original junction's)
        Copy("/Road/Markings/Crosswalks/Crosswalk_North", g, MouthCw0 - 4.5f, false);
        float dStop = MouthCw0 - 2.4f + 10.9f;
        Copy("/Road/Markings/StopLines/Stop_Northbound", g, dStop, false);
        Copy("/Road/Markings/Arrows/Northbound_Inner_StraightLeft", g, dStop, false);
        Copy("/Road/Markings/Arrows/Northbound_Outer_StraightRight", g, dStop, false);

        float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        IEnumerable<float> Every(float phase, float period, float lo, float hi)
        {
            for (float z = phase + Mathf.Ceil((lo - phase) / period) * period; z < hi; z += period) yield return z;
        }
        foreach (int s in new[] { -1, 1 })
        {
            foreach (float z in Every(6f, 10f, sidewalkEnd + 2f, MouthCw0 - 1.5f))
            {
                Place(treePf, g, new Vector3(s * 11.6f, .15f, z), Rand(0f, 360f), Rand(.95f, 1.1f));
                Box("TreePit", g, s * 11f, s * 12.2f, .15f, .16f, z - .6f, z + .6f, soil, false);
            }
            foreach (float z in Every(1f, 10f, sidewalkEnd + 2f, MouthCw0 - 1.5f))
                Place(planterLampPf, g, new Vector3(s * 11.6f, .15f, z), 0f, 1f);
        }
        foreach (float z in Every(5f, 10f, medianStart + 2f, MouthCw0 - 3f))
            Place(treePf, g, new Vector3(0f, .2f, z), Rand(0f, 360f), Rand(.8f, 1.05f));
    }

    // ── the rounded corners of Shennong's mouth on Daxue Rd (2026/12/9) ──
    // The mouth meets Daxue at 110° on the west and 70° on the east. The right turns into and out of Shennong
    // (TrafficBuilder) sweep in from the stop lines, so the obtuse west corner needs the bigger radius: both radii keep
    // them about 1.5–2 m off the kerb. In Daxue's frame (x', z'); Shennong's kerb face is x = ±KerbX, Daxue's z' = 0.
    const float DaxueCornerW = 10f, DaxueCornerE = 6f;
    // (since 2026/12/10 the gate junction's corners are round: the kerb and sidewalks start where the north arcs end)
    const float ApproachKerb0 = GateZ + GateKerbV + GateCornerR, ApproachWalk0 = ApproachKerb0;

    static CornerKit DaxueMouthCorner(int s) =>
        new CornerKit(new Vector2(s * KerbX / DaxueCos, 0f), new Vector2(s, 0f), new Vector2(DaxueSin, -DaxueCos), s < 0 ? DaxueCornerW : DaxueCornerE);
    static Vector2 DaxueToWorld(Vector2 p) => new Vector2(p.x * DaxueCos + p.y * DaxueSin, DaxueSouth - p.x * DaxueSin + p.y * DaxueCos);
    static Vector2 WorldToDaxue(Vector2 p) => new Vector2(p.x * DaxueCos - (p.y - DaxueSouth) * DaxueSin, p.x * DaxueSin + (p.y - DaxueSouth) * DaxueCos);

    // Shennong's kerb and sidewalks up to where each corner's arc starts (square ends), and the tactile paving where
    // the mouth's crosswalk meets a straight kerb
    static void BuildApproachNorthEnd(Transform g)
    {
        foreach (int s in new[] { -1, 1 })
        {
            float t2 = DaxueToWorld(DaxueMouthCorner(s).T2).y;
            Box("Gutter", g, s * 9.75f, s * 10.25f, 0f, .02f, ApproachKerb0, t2, gutter);
            Box("Curb_Road", g, s * 10.25f, s * 10.5f, 0f, .16f, ApproachKerb0, t2, curb);
            Slab("Sidewalk_Inner", g, s * 10.5f, s * 12.75f, 0f, .15f, ApproachWalk0, t2, sidewalk);
            Slab("Walkway", g, s * 12.75f, s * 15f, 0f, .15f, ApproachWalk0, t2, sidewalk);
            Slab("StorefrontBand", g, s * 15f, s * 16.5f, 0f, .15f, ApproachWalk0, t2, storefront);
            if (MouthCw1 <= t2 - .3f) Box("Tactile", g, s * 10.6f, s * 11.2f, .15f, .16f, MouthCw0, MouthCw1, tactile, false);
        }
    }

    // Daxue's south kerb and sidewalk on each side of the mouth, from where the corner's arc starts
    static void BuildDaxueSouthSide(Transform g)
    {
        float L = DaxueLen, k = DaxueKerb, w = DaxueWalk;
        foreach (int s in new[] { -1, 1 })
        {
            float t1 = DaxueMouthCorner(s).T1.x;
            List<Vector2> Out(List<Vector2> p) => s > 0 ? Clip(p, 1f, 0f, t1) : Clip(p, -1f, 0f, -t1);
            Prism("Gutter", g, Out(Rect(-L, L, 0f, .5f)), 0f, .02f, gutter);
            Prism("Curb_Road", g, Out(Rect(-L, L, -k, 0f)), 0f, .16f, curb);
            Prism("Sidewalk", g, Out(Rect(-L, L, -k - w, -k)), 0f, .15f, sidewalk);
        }
    }

    // The two corners: kerb arc, road filling the old corner, sidewalk inside the arc, tactile paving along the arc
    // where the crosswalks land, and the crosswalks' stripes carried on over the new road up to the arc.
    static void BuildDaxueMouthCorners(Transform daxue)
    {
        var g = Group("RoundCorners", daxue);
        float k = DaxueKerb;
        foreach (int s in new[] { -1, 1 })
        {
            var c = DaxueMouthCorner(s);
            foreach (var q in c.Band(c.R - k, c.R)) Prism("Curb_Corner", g, q, 0f, .16f, curb);
            foreach (var q in c.Band(c.R, c.R + .5f)) Prism("Gutter_Corner", g, q, 0f, .022f, gutter);
            Prism("Asphalt_Corner", g, c.Wedge(c.R + .5f), 0f, .02f, asphalt);
            foreach (var half in c.Sidewalk(c.R - k, k + DaxueWalk, 16.5f - KerbX)) Prism("Sidewalk_Corner", g, half, 0f, .15f, sidewalk);

            // tactile paving: the stretch of arc between the crosswalks' outer edges
            var arc = c.Arc(c.R - k, 200);
            bool OnDaxueCw(Vector2 p) => s * p.x >= DaxueCw0 - .3f && s * p.x <= DaxueCw1 + .3f;
            bool OnMouthCw(Vector2 p) { float z = DaxueToWorld(p).y; return z >= MouthCw0 - .3f && z <= MouthCw1 + .3f; }
            foreach (var on in new Func<Vector2, bool>[] { OnDaxueCw, OnMouthCw })
            {
                int i0 = arc.FindIndex(p => on(p)), i1 = arc.FindLastIndex(p => on(p));
                if (i0 < 0 || i1 - i0 < 2) continue;
                foreach (var q in c.Band(c.R - 1.15f, c.R - .55f, i0 / 200f, i1 / 200f)) Prism("Tactile", g, q, .15f, .16f, tactile, false);
            }

            // stripes: across Daxue (bars along x', every 0.85 m across from z' 0.6) below z' 0.6; across Shennong
            // (the original junction's 0.45 m bars every 0.9 m out to |x| 9.68, z MouthCw0..MouthCw1) past |x| 9.68
            for (float z = .6f - .85f + .225f; z > -c.R - 2f; z -= .85f)
                CornerStripe(g, c, new Vector2(s * DaxueCw0, z), new Vector2(s, 0f));
            for (float x = 9.455f + .9f; x < 16.5f; x += .9f)
                CornerStripe(g, c, WorldToDaxue(new Vector2(s * x, MouthCw0)), new Vector2(-DaxueSin, DaxueCos));
        }
    }

    static void CornerStripe(Transform g, CornerKit c, Vector2 start, Vector2 dir)
    {
        float len = c.StripeLength(start, dir, .45f, 4f, .65f);   // clear of the gutter along the arc
        if (len >= 1f) Prism("Crosswalk_Bar_Corner", g, CornerKit.Stripe(start, dir, len, .45f), .025f, .035f, white, false);
    }

    // a strip of the approach (x xa..xb from z0 northwards) cut off where Daxue's local z' reaches zLocal
    static void Cut(string name, Transform g, float xa, float xb, float y0, float y1, float z0, float zLocal, Material m) =>
        Prism(name, g, BelowDaxue(Rect(Mathf.Min(xa, xb), Mathf.Max(xa, xb), z0, DaxueSouth + 12f), zLocal), y0, y1, m);
}
