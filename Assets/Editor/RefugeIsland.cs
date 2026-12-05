using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The pedestrian refuge noses (行人庇護島) at the ends of Daxue Rd's islands, shared by ShennongRoadBuilder and
/// DistrictRoadsBuilder. As in the Street View photo: the island stops short of the crosswalk (the crosswalk crosses at
/// road level) and starts again on the far side; on the junction side of the crosswalk a short raised nose, rounded
/// towards the junction, painted in yellow and black bands, with a white line painted round it on the road.
/// All shapes are in the road's own (x' along, z' across) frame.
/// </summary>
public static class RefugeIsland
{
    public const float NoseH = .25f;

    public static Material Yellow() => Mat("IslandNoseYellow", new Color(.95f, .76f, .1f));
    public static Material Black() => Mat("IslandNoseBlack", new Color(.08f, .08f, .08f));

    // plain lit materials made from Curb.mat (same shader), created once in Assets/Materials
    static Material Mat(string name, Color c)
    {
        string path = $"Assets/Materials/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m) return m;
        var src = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Curb.mat");
        m = src ? new Material(src.shader) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.name = name;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", .25f);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    // The nose: flat end at xFlat (towards the crosswalk), a half circle at xTip (towards the junction), z0..z1 across.
    // Points 0 and 1 are the flat end.
    public static List<Vector2> Nose(float xTip, float xFlat, float z0, float z1, int seg = 12)
    {
        float r = (z1 - z0) / 2f, zc = (z0 + z1) / 2f, dir = Mathf.Sign(xFlat - xTip);
        float xc = xTip + dir * r;
        var p = new List<Vector2> { new Vector2(xFlat, z0), new Vector2(xFlat, z1) };
        for (int i = 0; i <= seg; i++)
        {
            float a = Mathf.PI / 2f + Mathf.PI * i / seg;   // from the z1 side round the tip to the z0 side
            p.Add(new Vector2(xc + dir * Mathf.Cos(a) * r, zc + Mathf.Sin(a) * r));
        }
        return p;
    }

    // the nose cut into bands across the road, 0.5 m each, alternately yellow and black (yellow at the tip)
    public static IEnumerable<(List<Vector2> poly, bool yellow)> Stripes(List<Vector2> nose, float xTip, float xFlat, float step = .5f)
    {
        float lo = Mathf.Min(xTip, xFlat), hi = Mathf.Max(xTip, xFlat);
        int n = Mathf.CeilToInt((hi - lo) / step - 1e-3f);
        for (int i = 0; i < n; i++)
        {
            float a = lo + i * step, b = Mathf.Min(lo + (i + 1) * step, hi);
            var piece = Half(Half(nose, 1f, 0f, a), -1f, 0f, -b);
            // count the bands from the tip
            int k = xTip < xFlat ? i : n - 1 - i;
            if (piece.Count >= 3) yield return (piece, k % 2 == 0);
        }
    }

    // the white line on the road round the nose (not across its flat end): `gap` out from it, `w` wide, one quad per edge
    public static IEnumerable<List<Vector2>> Outline(List<Vector2> nose, float gap = .3f, float w = .15f)
    {
        int n = nose.Count;
        var c = Vector2.zero;
        foreach (var p in nose) c += p;
        c /= n;
        Vector2 Out(Vector2 a, Vector2 b)
        {
            var e = (b - a).normalized;
            var nn = new Vector2(e.y, -e.x);
            return Vector2.Dot(nn, (a + b) / 2f - c) < 0f ? -nn : nn;
        }
        List<Vector2> Off(float d)
        {
            var res = new List<Vector2>();
            for (int i = 0; i < n; i++)
            {
                Vector2 prev = nose[(i + n - 1) % n], cur = nose[i], next = nose[(i + 1) % n];
                Vector2 n1 = Out(prev, cur), n2 = Out(cur, next);
                // the flat end's corners follow the long side only, so the line stops level with the flat end
                Vector2 m = i == 0 ? n1 : i == 1 ? n2 : (n1 + n2).normalized;
                float k = i <= 1 ? 1f : Mathf.Max(.3f, Vector2.Dot(m, n1));
                res.Add(cur + m * d / k);
            }
            return res;
        }
        var inner = Off(gap); var outer = Off(gap + w);
        for (int i = 1; i < n; i++)
        {
            int j = (i + 1) % n;
            yield return new List<Vector2> { inner[i], inner[j], outer[j], outer[i] };
        }
    }

    // keeps the part of a convex polygon where a·x + b·y ≥ c
    static List<Vector2> Half(List<Vector2> poly, float a, float b, float c)
    {
        var res = new List<Vector2>();
        for (int i = 0; i < poly.Count; i++)
        {
            Vector2 p = poly[i], q = poly[(i + 1) % poly.Count];
            float dp = a * p.x + b * p.y - c, dq = a * q.x + b * q.y - c;
            if (dp >= 0f) res.Add(p);
            if ((dp >= 0f) != (dq >= 0f)) res.Add(Vector2.Lerp(p, q, dp / (dp - dq)));
        }
        return res;
    }
}
