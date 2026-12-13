using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// ShennongRoadBuilder, part: junctions B / C / S, their signals, templates and rounded corners. Moved unchanged from ShennongRoadBuilder.cs.
public static partial class ShennongRoadBuilder
{
    // ───────────────────────── 3. junctions ─────────────────────────

    static void BuildJunction(Junction j, Transform root)
    {
        var g = Group("Junction_" + j.Name, root);
        float z = j.Z, hw = j.Hw, sw = j.Sw, end = 10.25f + CrossLen;
        foreach (int s in new[] { -1, 1 })
        {
            if (!Applies(j, s)) continue;
            float aw = j.NoSidewalk ? hw + 3.25f : hw;
            Box("Asphalt_Cross", g, s * 9.8f, s * end, 0f, .02f, z - aw, z + aw, asphalt);
            SeamFill(g, s, z - aw, z + aw);
            foreach (int n in new[] { -1, 1 })   // n = +1 north edge of the side street, -1 south edge
            {
                if (j.CornerR > 0f)
                {
                    if (!j.NoSidewalk)
                        Slab("Sidewalk_Cross", g, s * 16.5f, s * end, 0f, .15f, z + n * (hw + .25f), z + n * (hw + 3.25f), sidewalk);
                    BuildRoundCorner(Group("RoundCorner", g), j, s, n);
                }
                else if (j.NoSidewalk)
                {
                    // the main road's sidewalk stops square at the side street's asphalt edge, with a kerb across its end
                    Box("Curb_Cross", g, s * 10.5f, s * 16.5f, 0f, .16f, z + n * sw, z + n * (sw + .25f), curb);
                }
                else
                {
                    Box("Curb_Cross", g, s * 10.5f, s * end, 0f, .16f, z + n * hw, z + n * (hw + .25f), curb);
                    Slab("Sidewalk_Cross", g, s * 16.5f, s * end, 0f, .15f, z + n * (hw + .25f), z + n * (hw + 3.25f), sidewalk);
                }
                if (j.CornerR <= 0f)
                {
                    Slab("CornerLanding", g, s * 10.5f, s * 12.75f, 0f, .15f, z + n * (sw + .25f), z + n * (hw + 5f), sidewalk);
                    Box("Tactile", g, s * 11.3f, s * 15f, .15f, .16f, z + n * (sw + .3f), z + n * (sw + .9f), tactile, false);
                    if (j.Full) Box("Tactile", g, s * 10.6f, s * 11.2f, .15f, .16f, z + n * (sw + .5f), z + n * (sw + 4.5f), tactile, false);   // ends of the crosswalk across the main road
                }
                Box("Cross_Edge", g, s * 15.3f, s * end, .025f, .035f, z + n * (hw - .375f), z + n * (hw - .225f), white, false);
                Box("Cross_Center", g, s * 16.6f, s * end, .025f, .035f, z + n * .08f, z + n * .23f, yellow, false);
                if (hw >= 6f)   // lane lines: 4 m dash, 6 m gap (Taiwan standard, same as the main road)
                    for (float x = 16.4f; x + DashLen <= end; x += DashLen + DashGap)
                        Box("Cross_Dash", g, s * x, s * (x + DashLen), .025f, .035f, z + n * (hw / 2f - .075f), z + n * (hw / 2f + .075f), white, false);
            }
            // traffic keeps right: the east arm's inbound (westbound) half is the north half, and vice versa
            Box("Stop_Cross", g, s * 16f, s * 16.4f, .025f, .035f, z + s * .15f, z + s * (hw - .22f), white, false);
            int bars = Mathf.FloorToInt(2f * (sw - .6f) / .85f) + 1;   // reaches the sidewalks (over the asphalt apron, if any)
            float first = z - (bars - 1) * .85f / 2f;
            for (int i = 0; i < bars; i++)
                Box("Crosswalk_Bar", g, s * 11f, s * 15f, .025f, .035f, first + i * .85f - .225f, first + i * .85f + .225f, white, false);
            Place(streetLightPf, g, new Vector3(s * 34f, j.NoSidewalk ? .02f : .15f, z - (hw + 1.05f)), 0f, 1f);
        }
        if (j.Crossing)
        {
            // mid-block crosswalk (like the one beside the park): one 4 m crosswalk across the whole road, the median
            // opened with a nose on each side (see GapHalf), a stop line 2 m before it in each direction,
            // and tactile paving on both sidewalks where people step off the curb
            float dc = j.CrossOuter - 8.5f;   // the original crosswalks/stop lines sit at |z| 4.5–8.5 / 10.5–10.9
            Copy("/Road/Markings/Crosswalks/Crosswalk_North", g, z - (8.5f - hw));
            Copy("/Road/Markings/StopLines/Stop_Northbound", g, z - dc);
            Copy("/Road/Markings/StopLines/Stop_Southbound", g, z + dc);
            foreach (int s in new[] { -1, 1 })
                Box("Tactile", g, s * 10.6f, s * 11.2f, .15f, .16f, z - hw, z + hw, tactile, false);
            return;
        }
        if (!j.Full) return;

        // markings across the main road: copies of the original junction's, moved to this one (crosswalk sw + .5 .. sw + 4.5)
        float d = sw - 4f;
        Copy("/Road/Markings/Crosswalks/Crosswalk_North", g, z + d);
        Copy("/Road/Markings/Crosswalks/Crosswalk_South", g, z - d);
        Copy("/Road/Markings/StopLines/Stop_Northbound", g, z - d);
        Copy("/Road/Markings/StopLines/Stop_Southbound", g, z + d);
        Copy("/Road/Markings/Arrows/Northbound_Inner_StraightLeft", g, z - d);
        Copy("/Road/Markings/Arrows/Northbound_Outer_StraightRight", g, z - d);
        Copy("/Road/Markings/Arrows/Southbound_Inner_StraightLeft", g, z + d);
        Copy("/Road/Markings/Arrows/Southbound_Outer_StraightRight", g, z + d);
        if (j.Lights)
        {
            var src = FindTemplate("/StreetFurniture/TrafficLights");
            var tl = Object.Instantiate(src, g);
            tl.name = "TrafficLights";
            tl.SetActive(true);
            tl.transform.position = new Vector3(0f, 0f, z);
            BuildJunctionSignals(tl.transform, j);
        }
    }

    // Junctions B, C and S after the street view photos (Google 2024/2: 129 神農路 for the median, 302 公園路 for the
    // kerbside poles); parts from SignalKit. Rebuilds everything under the junction's TrafficLights (the controller keeps
    // its timing and lens materials).
    //   Median noses (MedianSignals): a pole on each nose with a T top. The long arm reaches over the lanes on the pole's
    //   own side of the junction, one head over their middle facing the traffic coming up to it (north nose → southbound
    //   lanes, facing north: the photo); the short arm over the other lanes carries one head facing the other way (far
    //   side for that traffic). A head on the pole for the side street (north nose faces east, for the westbound traffic;
    //   south nose faces west, for the eastbound), and a control cabinet on a yellow-and-black base behind the pole.
    //   Side street (kerbside poles): the pole bends into one long arm over the side street's lanes, a head at its tip with
    //   lights on both faces (both ways of the side street). Two poles, on the south-east and north-west corners.
    //   CornerSignals (C): a pole on each of the four corners instead, beside both crosswalks: south-east / north-west arm
    //   over the side street as above, north-east / south-west arm over the main road's lanes leaving the junction (heads
    //   facing the main road's traffic, both faces); on every pole two pedestrian heads, one facing across each crosswalk.
    static void BuildJunctionSignals(Transform tl, Junction j)
    {
        foreach (Transform c in tl.Cast<Transform>().ToList()) Object.DestroyImmediate(c.gameObject);
        var k = SignalKit.Begin(tl.GetComponent<TrafficLightController>());
        float sw = j.Sw, hw = j.Hw;
        Transform KerbPole(string name, Vector3 pos, Vector3 armDir, float armLen, Vector3 face, string group)
        {
            var p = SignalKit.Pole(k, tl, name, pos);
            SignalKit.Arm(k, p, "Arm", armDir, armLen);
            SignalKit.Head(k, p, "SignalHead_0", SignalKit.Under(armDir, armLen - .45f), face, group, group);
            return p;
        }
        if (j.MedianSignals)
        {
            float nose = sw + 5.5f + .6f;                  // on the median nose, just past the crosswalk and stop line
            foreach (int n in new[] { 1, -1 })            // 1: north nose
            {
                var p = SignalKit.Pole(k, tl, n > 0 ? "Signal_NorthNose" : "Signal_SouthNose", new Vector3(0f, .2f, n * nose));
                Vector3 face = new Vector3(0f, 0f, n), longDir = new Vector3(-n, 0f, 0f);
                SignalKit.Arm(k, p, "Arm_Long", longDir, 5.75f);
                SignalKit.Head(k, p, "SignalHead_0", SignalKit.Under(longDir, 5.25f), face, "mainRoad");   // over the lane line 5.25
                SignalKit.Arm(k, p, "Arm_Short", -longDir, 2.5f);
                SignalKit.Head(k, p, "SignalHead_Near", SignalKit.Under(-longDir, 2.05f), -face, "mainRoad");
                SignalKit.Cabinet(k, tl, new Vector3(0f, .2f, n * (nose + 1.7f)), Vector3.forward);
            }
        }
        else
        {
            // on the kerbs beside the far crosswalk, an arm over the lanes coming up to it
            foreach (int n in new[] { 1, -1 })
                KerbPole(n > 0 ? "Signal_Northbound" : "Signal_Southbound", new Vector3(n * 10.9f, .15f, n * (sw + 4.75f)),
                         new Vector3(-n, 0f, 0f), 6.4f, new Vector3(0f, 0f, -n), "mainRoad");
        }
        if (j.CornerSignals)
        {
            const float c = 11.1f;                         // on the corner, between the two crosswalks' ends
            foreach (var (sx, sz) in new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) })
            {
                string name = $"Signal_{(sz > 0 ? "North" : "South")}{(sx > 0 ? "East" : "West")}";
                // a rounded corner has no room on the corner itself (that is asphalt now): the pole stands where the kerb
                // runs straight again, past the crosswalk's end, on the side its arm reaches over
                float px = c, pz = c;
                if (j.CornerR > 0f)
                {
                    if (sx == -sz) { px = Mathf.Min(KerbX + j.CornerR - .25f, 16.1f); pz = sw + .65f; }   // arm over the side street
                    else { px = KerbX + .65f; pz = sw + j.CornerR + .3f; }                                // arm over the main road
                }
                var pos = new Vector3(sx * px, .15f, sz * pz);
                var p = sx == -sz
                    ? KerbPole(name, pos, new Vector3(0f, 0f, -sz), pz - hw / 2f + .45f, new Vector3(-sx, 0f, 0f), "crossStreet")
                    : KerbPole(name, pos, new Vector3(-sx, 0f, 0f), px - 5.25f + .45f, new Vector3(0f, 0f, -sz), "mainRoad");
                SignalKit.PedHead(k, p, "PedHead_SideStreet", 2.75f, new Vector3(0f, 0f, -sz), "pedWithMain");
                SignalKit.PedHead(k, p, "PedHead_MainRoad", 2.75f, new Vector3(-sx, 0f, 0f), "pedWithCross");
            }
        }
        else
        {
            // no side street sidewalk: on the main road's sidewalk, just past the side street's asphalt
            float sx = j.NoSidewalk ? 16.1f : 17.3f, sz = j.NoSidewalk ? sw + .6f : hw + 1.5f;
            KerbPole("Signal_SouthEast", new Vector3(sx, .15f, -sz), Vector3.forward, sz - hw / 2f + .45f, Vector3.left, "crossStreet");
            KerbPole("Signal_NorthWest", new Vector3(-sx, .15f, sz), Vector3.back, sz - hw / 2f + .45f, Vector3.right, "crossStreet");
        }
        SignalKit.End(k);
    }

    // Rebuilds the signals of B, C, S and the 大學路口 in the existing prefab, and the parts of the StreetLight / MedianLight
    // prefabs; nothing else in the prefab or the scene changes.
    [MenuItem("Tools/神農路/重建紅綠燈與路燈（街景樣式）")]
    static void SignalsMenu()
    {
        try
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
            SignalKit.ResetMeshes();
            SignalKit.StyleMaterials();
            SignalKit.RebuildStreetLights();
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            var done = new List<string>();
            try
            {
                foreach (var j in Junctions.Where(j => j.Lights))
                {
                    var tl = root.GetComponentsInChildren<Transform>(true)
                                 .FirstOrDefault(t => t.name == "TrafficLights" && t.parent && t.parent.name == "Junction_" + j.Name)
                             ?? throw new Exception($"{PrefabPath} 裡找不到 Junction_{j.Name}/TrafficLights。");
                    BuildJunctionSignals(tl, j);
                    done.Add(j.Name.Substring(0, 1));
                }
                var daxue = root.transform.Find("DaxueRoad_Sec1");
                if (daxue)
                {
                    foreach (Transform c in daxue.Cast<Transform>().ToList())
                        if (c.name == DaxueSignalGroup) Object.DestroyImmediate(c.gameObject);
                    BuildDaxueSignals(daxue);
                    done.Add("大學路口");
                }
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
                if (!ok) throw new Exception("Prefab 存檔失敗：" + PrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            Debug.Log($"紅綠燈與路燈完成：{string.Join("、", done)} 的紅綠燈（{PrefabPath}），路燈 Prefab（StreetLight、MedianLight）。車流要重新執行 Tools → 交通 → 只更新路網。");
        }
        catch (Exception e) { EditorUtility.DisplayDialog("紅綠燈與路燈", e.Message, "OK"); throw; }
    }

    static void Copy(string path, Transform parent, float dz, bool clipToRoad = true)
    {
        var src = FindTemplate(path);
        var c = Object.Instantiate(src, parent);
        c.name = src.name;
        c.SetActive(true);
        c.transform.position = src.transform.position + new Vector3(0f, 0f, dz);
        if (!clipToRoad) return;
        var b = WorldBounds(c.transform);
        if (b.max.z > NorthClip + .01f || b.min.z < RoadEnd - .01f) Object.DestroyImmediate(c);   // would hang off the road
    }

    // The original junction's markings and signals are the templates for every new junction. At the origin itself the
    // crosswalks across Shennong, its stop lines, arrows and signals are switched off (the median runs through, see
    // Origin), so the templates may be inactive: GameObject.Find would miss them.
    static GameObject FindTemplate(string path)
    {
        var parts = path.Trim('/').Split('/');
        var root = EditorSceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == parts[0]);
        var t = root ? (parts.Length > 1 ? root.transform.Find(string.Join("/", parts.Skip(1))) : root.transform) : null;
        return t ? t.gameObject : throw new Exception("找不到 " + path);
    }

    // ───────────────────────── rounded corners (2026/12/9) ─────────────────────────
    // A junction with CornerR > 0 has its four corners rounded: the main road's kerb turns into the side street's edge on
    // an arc of radius CornerR, its centre CornerR out from both kerb lines, so it runs alongside the NPC right-turn paths.
    // The sidewalk, kerb, gutter and tactile paving follow the arc and the square of asphalt it leaves is filled in. The
    // crosswalks stay where they are: their ends now meet the arc (the tactile paving runs along it there).

    const float KerbX = 10.25f;   // |x| of the main road's kerb face
    const int ArcSegments = 24;   // per quarter circle

    // sideBarStart: centre of the first extra stripe of the crosswalk across the side street (default: continues the
    // stripes BuildJunction lays out; the origin's own crosswalks are centred on the junction, so it passes its own)
    static void BuildRoundCorner(Transform g, Junction j, int s, int n, float sideBarStart = -1f)
    {
        float R = j.CornerR, kz = j.Sw, cu = KerbX + R, cv = kz + R, quarter = Mathf.PI / 2f;
        if (R > 16.5f - KerbX - .25f) throw new Exception($"{j.Name} 的轉角半徑 {R} m 比人行道寬，放不下。");
        // canonical corner (u = |x|, v = |z - Z|, both growing away from the junction) → local x, z
        Vector2 W(float u, float v) => new Vector2(s * u, j.Z + n * v);
        // a point on a circle round the arc's centre: phi 0 = towards the main road (kerb tangent), pi/2 = towards the side street
        Vector2 Arc(float r, float phi) => new Vector2(cu - r * Mathf.Cos(phi), cv - r * Mathf.Sin(phi));

        // kerb on the arc, then straight along the side street's edge to the end of the main road's sidewalk
        ArcBand("Curb_Corner", g, W, Arc, R - .25f, R, 0f, quarter, 0f, .16f, curb, true);
        float sideEnd = j.NoSidewalk ? 16.5f : KerbX + CrossLen;
        Box("Curb_Cross", g, s * cu, s * sideEnd, 0f, .16f, j.Z + n * kz, j.Z + n * (kz + .25f), curb);
        // the main road's gutter carries on round the arc
        ArcBand("Gutter_Corner", g, W, Arc, R, R + .5f, 0f, quarter, 0f, .022f, gutter, true);
        // asphalt where the square corner was (fanned from the old corner point: every arc point is in sight of it)
        float phiS = Mathf.Asin(R / (R + .5f));   // the gutter's outer edge meets the side street's edge here
        var wedge = new List<Vector2> { W(9.75f, kz) };
        for (int i = 0; i <= ArcSegments; i++)
        {
            var p = Arc(R + .5f, phiS * (1f - i / (float)ArcSegments));
            wedge.Add(W(p.x, p.y));
        }
        Prism("Asphalt_Corner", g, wedge, 0f, .02f, asphalt);
        // the sidewalk inside the arc: walking tiles, and the red storefront tiles in the outer 1.5 m like the main road
        var walk = new List<Vector2>();
        for (int i = 0; i <= ArcSegments; i++) walk.Add(Arc(R - .25f, quarter * i / ArcSegments));
        walk.Add(new Vector2(16.5f, kz + .25f));
        walk.Add(new Vector2(16.5f, cv));
        Prism("Sidewalk_Corner", g, Clip(walk, -1f, 0f, -15f).Select(p => W(p.x, p.y)).ToList(), 0f, .15f, sidewalk);
        Prism("StorefrontBand_Corner", g, Clip(walk, 1f, 0f, 15f).Select(p => W(p.x, p.y)).ToList(), 0f, .15f, storefront);
        // tactile paving 0.3–0.9 m behind the kerb, along the stretch of arc where the crosswalks come in
        float lo = quarter, hi = 0f;
        void Span(float a, float b) { lo = Mathf.Min(lo, Mathf.Min(a, b)); hi = Mathf.Max(hi, Mathf.Max(a, b)); }
        float AtV(float v) => Mathf.Asin(Mathf.Clamp01((cv - v) / R));   // arc angle where the kerb reaches v
        float AtU(float u) => Mathf.Acos(Mathf.Clamp01((cu - u) / R));   // ... and u
        Span(AtU(11f), AtU(15f));                                         // crosswalk across the side street (x 11–15)
        if (j.Full) Span(AtV(kz + .5f), AtV(kz + 4.5f));                  // crosswalk across the main road
        if (hi > lo) ArcBand("Tactile", g, W, Arc, R - 1.15f, R - .55f, lo, hi, .15f, .16f, tactile, false);

        // the crosswalks carry on over the new asphalt up to the arc (stripes cut along it, clear of the gutter)
        float clear = R + .5f + .15f;
        float MaxV(float u) => cu - u >= clear ? float.MaxValue : cv - Mathf.Sqrt(clear * clear - (cu - u) * (cu - u));
        float MaxU(float v) => cv - v >= clear ? float.MaxValue : cu - Mathf.Sqrt(clear * clear - (cv - v) * (cv - v));
        Vector3 L(float u, float v) => new Vector3(s * u, 0f, j.Z + n * v);
        void Stripe(string name, float u0, float u1, float v0, float v1)
        {
            var a = L(u0, v0); var b = L(u1, v1);
            Box(name, g, Mathf.Min(a.x, b.x), Mathf.Max(a.x, b.x), .025f, .035f, Mathf.Min(a.z, b.z), Mathf.Max(a.z, b.z), white, false);
        }
        // across the side street: the stripes run x 11–15, stacked along z (as BuildJunction lays them out)
        int bars = Mathf.FloorToInt(2f * (j.Sw - .6f) / .85f) + 1;
        for (float vc = sideBarStart > 0f ? sideBarStart : (bars - 1) * .85f / 2f + .85f; vc - .225f < cv; vc += .85f)
        {
            float u1 = Mathf.Min(15f, MaxU(vc + .225f));
            if (u1 - 11f >= 1f) Stripe("Crosswalk_Bar_Corner", 11f, u1, vc - .225f, vc + .225f);
        }
        // across the main road (the copies of the original junction's, 0.45 m stripes every 0.9 m out to |x| 9.68)
        if (j.Full)
            for (float uc = 9.455f + .9f; uc - .225f < cu; uc += .9f)
            {
                float v1 = Mathf.Min(kz + 4.5f, MaxV(uc + .225f));
                if (v1 - (kz + .5f) >= 1f) Stripe("Crosswalk_Bar_Corner", uc - .225f, uc + .225f, kz + .5f, v1);
            }
    }

    // A curved band between radii r0 and r1, angles a0 to a1, from y0 to y1 (top tiled in local x–z like the sidewalks).
    static GameObject ArcBand(string name, Transform parent, Func<float, float, Vector2> W, Func<float, float, Vector2> arc,
                              float r0, float r1, float a0, float a1, float y0, float y1, Material m, bool collider)
    {
        int segs = Mathf.Max(2, Mathf.CeilToInt(ArcSegments * Mathf.Abs(a1 - a0) / (Mathf.PI / 2f)));
        var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
        Vector3 P(float r, float a, float y) { var c = arc(r, a); var w = W(c.x, c.y); return new Vector3(w.x, y, w.y); }
        void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 n, bool top, float run0, float run1)
        {
            int k = verts.Count;
            foreach (var p in new[] { p0, p1, p2, p3 })
            {
                verts.Add(p); norms.Add(n);
                uvs.Add(top ? new Vector2(p.x / Tile, p.z / Tile) : Vector2.zero);
            }
            if (!top)
            {
                uvs[k] = new Vector2(run0 / Tile, p0.y / Tile); uvs[k + 1] = new Vector2(run1 / Tile, p1.y / Tile);
                uvs[k + 2] = new Vector2(run1 / Tile, p2.y / Tile); uvs[k + 3] = new Vector2(run0 / Tile, p3.y / Tile);
            }
            bool front = Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), n) > 0f;
            tris.AddRange(front ? new[] { k, k + 1, k + 2, k, k + 2, k + 3 } : new[] { k, k + 2, k + 1, k, k + 3, k + 2 });
        }
        Vector3 Out(float a) { var d = P(r1, a, 0f) - P(r0, a, 0f); return d.normalized; }   // away from the centre
        float run = 0f;
        for (int i = 0; i < segs; i++)
        {
            float a = Mathf.Lerp(a0, a1, i / (float)segs), b = Mathf.Lerp(a0, a1, (i + 1) / (float)segs), mid = (a + b) * .5f;
            float len = Vector3.Distance(P(r1, a, 0f), P(r1, b, 0f));
            Quad(P(r0, a, y1), P(r1, a, y1), P(r1, b, y1), P(r0, b, y1), Vector3.up, true, 0f, 0f);
            Quad(P(r1, a, y0), P(r1, b, y0), P(r1, b, y1), P(r1, a, y1), Out(mid), false, run, run + len);
            Quad(P(r0, a, y0), P(r0, b, y0), P(r0, b, y1), P(r0, a, y1), -Out(mid), false, run, run + len);
            run += len;
        }
        foreach (var (a, other) in new[] { (a0, a1), (a1, a0) })   // end caps, facing away from the band
        {
            var n = P(r0, a, 0f) - P(r0, Mathf.Lerp(a, other, .01f), 0f);
            n.y = 0f;
            Quad(P(r0, a, y0), P(r1, a, y0), P(r1, a, y1), P(r0, a, y1), n.normalized, false, 0f, r1 - r0);
        }
        var mesh = new Mesh { name = name };
        mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds(); mesh.RecalculateTangents();
        meshes.Add(mesh);
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = m;
        if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
        return go;
    }

    // Rounds the corners of the junctions that have CornerR in the existing prefab: replaces the square corner pieces
    // under Junction_* with the round ones, shortens the main road's kerb, gutter and sidewalk strips next to them,
    // and moves the corner signal poles. Nothing else in the prefab or the scene changes.
    [MenuItem("Tools/神農路/路口轉角修成圓角（有設定 CornerR 的路口）")]
    static void RoundCornersMenu()
    {
        try
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
            var (done, trimmed) = RoundCornersInPrefab(j => j.CornerR > 0f, true);
            Debug.Log($"路口轉角修成圓角：{string.Join("、", done)} 路口（{PrefabPath}），截短主要道路的路緣石／水溝／人行道 {trimmed} 段。" +
                      "之後請執行 Tools → 交通 → 只更新路網、Tools → 小地圖 → 重新產生小地圖。");
        }
        catch (Exception e) { EditorUtility.DisplayDialog("路口轉角修成圓角", e.Message, "OK"); throw; }
    }

    // The prefab part of rounding corners: the junctions picked (with CornerR > 0) and, if daxue, Shennong's mouth on Daxue Rd.
    static (List<string> done, int trimmed) RoundCornersInPrefab(Func<Junction, bool> which, bool daxueToo)
    {
        LoadAssets();
        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        var done = new List<string>();
        int trimmed = 0;
        try
        {
            meshes.Clear();
            var oldMeshes = new List<Mesh>();
            void Drop(GameObject go)
            {
                oldMeshes.AddRange(go.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh)
                    .Where(m => m && AssetDatabase.GetAssetPath(m) == MeshPath));
                Object.DestroyImmediate(go);
            }
            var strips = new HashSet<string> { "Gutter", "Curb_Road", "Sidewalk_Inner", "Walkway", "StorefrontBand" };
            foreach (var j in Junctions.Where(j => j.CornerR > 0f && which(j)))
            {
                var g = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Junction_" + j.Name)
                        ?? throw new Exception($"{PrefabPath} 裡找不到 Junction_{j.Name}。");
                foreach (Transform c in g.Cast<Transform>().ToList())
                    if (c.name == "CornerLanding" || c.name == "Tactile" || c.name == "Curb_Cross" || c.name == "Sidewalk_Cross" || c.name == "RoundCorner" || c.name == "Crosswalk_Bar_Corner")
                        Drop(c.gameObject);
                foreach (int s in new[] { -1, 1 })
                {
                    if (!Applies(j, s)) continue;
                    foreach (int n in new[] { -1, 1 })
                    {
                        if (!j.NoSidewalk)
                            Slab("Sidewalk_Cross", g, s * 16.5f, s * (10.25f + CrossLen), 0f, .15f, j.Z + n * (j.Hw + .25f), j.Z + n * (j.Hw + 3.25f), sidewalk);
                        BuildRoundCorner(Group("RoundCorner", g), j, s, n);
                    }
                }
                // the main road's strips stop where the arcs begin
                float h = j.Sw + j.CornerR;
                foreach (var t in root.GetComponentsInChildren<Transform>(true).Where(t => strips.Contains(t.name)).ToList())
                {
                    if (!t || t.IsChildOf(g)) continue;
                    var b = WorldBounds(t);
                    if (b.size.x > 3f || b.min.x * b.max.x < 0f) continue;   // only the strips along one side of the main road
                    if ((b.center.x < 0f && !j.West) || (b.center.x > 0f && !j.East)) continue;
                    var mf = t.GetComponent<MeshFilter>();
                    var before = mf ? mf.sharedMesh : null;
                    if (!Trim(t, b, j.Z - h, j.Z + h)) continue;
                    trimmed++;
                    if (before && AssetDatabase.GetAssetPath(before) == MeshPath) oldMeshes.Add(before);
                }
                var tl = g.Find("TrafficLights");
                if (tl && j.CornerSignals) BuildJunctionSignals(tl, j);
                done.Add(j.Name.Substring(0, 1));
            }
            // Shennong's mouth on Daxue Rd: its north end, Daxue's south side and the two corners
            var approach = root.transform.Find("MainRoad_RoundaboutApproach");
            var daxue = root.transform.Find("DaxueRoad_Sec1");
            if (daxueToo && approach && daxue)
            {
                var north = new HashSet<string> { "Gutter", "Curb_Road", "Sidewalk_Inner", "Walkway", "StorefrontBand", "Tactile" };
                foreach (Transform c in approach.Cast<Transform>().ToList())
                    if (north.Contains(c.name) && WorldBounds(c).max.z > 130f) Drop(c.gameObject);
                BuildApproachNorthEnd(approach);
                var south = new HashSet<string> { "Gutter", "Curb_Road", "Sidewalk", "Tactile" };
                foreach (Transform c in daxue.Cast<Transform>().ToList())
                    if (c.name == "RoundCorners" || (south.Contains(c.name) && daxue.InverseTransformPoint(WorldBounds(c).center).z < 1f))
                        Drop(c.gameObject);
                BuildDaxueSouthSide(daxue);
                BuildDaxueMouthCorners(daxue);
                done.Add("大學");
            }

            // keep every mesh the prefab now uses in the mesh asset; drop the ones it no longer uses
            var used = new HashSet<Mesh>(root.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh).Where(m => m));
            foreach (var m in used.Where(m => string.IsNullOrEmpty(AssetDatabase.GetAssetPath(m))))
                AssetDatabase.AddObjectToAsset(m, MeshPath);
            foreach (var m in oldMeshes.Distinct().Where(m => !used.Contains(m)))
            {
                AssetDatabase.RemoveObjectFromAsset(m);
                Object.DestroyImmediate(m, true);
            }
            KeepMainMesh();
            AssetDatabase.SaveAssets();
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
            if (!ok) throw new Exception("Prefab 存檔失敗：" + PrefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); meshes.Clear(); }
        return (done, trimmed);
    }
}
