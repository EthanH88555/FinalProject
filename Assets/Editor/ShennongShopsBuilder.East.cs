using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TextCore.LowLevel;
using Object = UnityEngine.Object;

// ShennongShopsBuilder, part: E1 (全家), E2, 神農一街 east, E4 car park. Moved unchanged from ShennongShopsBuilder.cs.
public static partial class ShennongShopsBuilder
{
    // ───────────────────────── E1: east, B (Park Rd North) → origin ─────────────────────────
    // Like the west side, this row stands one block south of the photos' first guess. B → origin is only 60 m long,
    // so the shop widths are scaled by ~0.85 to fit between the two side streets.

    static void BuildEastBToOrigin(Transform g)
    {
        const int E = 1;
        Forecourt(g, E, -60.4f, -7.6f, 40f);
        BuildFamilyMart(g);
        Row(g, "東方美_紅樓極麵_丼飽處", E, 21f, -46.2f, 9f, 4f, Roof.Gable, roofGrey, wallWhite,
            new Seg { W = 5.1f, Front = Front.Glass, Wall = wallWhite, Sign = "丼飽處", SignMat = signNavy, SignCol = Color.white, Awning = Awn.Flat, AwnA = awnBlue, AwnDepth = 1.6f },
            new Seg { W = 5.9f, Front = Front.Open, Wall = signRed, Sign = "紅樓極麵", SignMat = signRed, SignCol = Color.white, RoofSign = true, RoofSignH = 1.5f, Awning = Awn.Flat, AwnA = awnRed, AwnDepth = 2.2f, Plants = 3 },
            new Seg { W = 5.1f, Front = Front.Open, Wall = wallWhite, Sign = "東方美", SignMat = signRed, SignCol = C(0xFFE9A0), Awning = Awn.Flat, AwnA = awnRed, AwnDepth = 2f });
        BuildChillBowlRow(g);
        Row(g, "空店面", E, 21f, -11.7f, 9f, 3.8f, Roof.Lean, roofRust, wallWhite,
            new Seg { W = 3.4f, Front = Front.Shutter, Wall = wallWhite });
    }

    // Chill Bowl 笑杯 and 味芳早餐 (2026-12-20 night photo). The two west units (小館便當, 健康鍋燒) became one shop,
    // Chill Bowl: a long slate navy fabric banner with cream "Chill Bowl", a crescent moon holding 笑杯 and the line
    // 輕食沙拉碗專賣, over a glass front half hidden behind a rusty steel screen. 味芳早餐 is unchanged.
    // Draws no random numbers (rebuilt alone by RebuildOneBuilding).
    const string ChillBowlRowName = "ChillBowl笑杯_味芳早餐", ChillBowlRowOldName = "味芳早餐_健康鍋燒";

    static Bld BuildChillBowlRow(Transform g) =>
        Row(g, ChillBowlRowName, 1, 21f, -29.3f, 10f, 4.5f, Roof.Gable, roofGrey, greyTile,
            new Seg { W = 11.8f, Front = Front.Glass, Wall = wallWhite, Extra = ChillBowlFront },
            new Seg { W = 5.8f, Front = Front.Open, Wall = wallWhite, Sign = "味芳早餐", SignMat = signYellow, SignCol = C(0xC8201B), Awning = Awn.Flat, AwnA = awnRed, AwnDepth = 2f,
                      Vertical = "早午餐", VertMat = signRed, VertCol = Color.white });

    static void ChillBowlFront(Bld b, float x0, float x1)
    {
        var mb = b.Mb;
        const float head = 2.8f, eave = 4.5f;
        float bx0 = x0 + .1f, bx1 = x1 - .1f, by0 = head + .02f, by1 = eave - .1f, bz = -.22f;
        // the banner, with a sloped valance on top like the canvas over the photo's sign
        mb.Box(chillNavy, bx0, by0, bz, bx1, by1, 0f);
        mb.Box(chillNavy, bx0, by1, bz - .05f, bx1, by1 + .06f, .1f);

        float cy = (by0 + by1) * .5f, h = by1 - by0;
        // "Chill Bowl" over the left half
        Text(b, "Chill Bowl", new Vector3(bx0 + 2.35f, cy + .02f, bz - .012f), new Vector2(3.9f, h * .62f), C(0xEDE3C6));

        // the crescent moon: a cream disc cut by a navy disc toward the upper left, 笑杯 in the cream lower right
        float mx = bx0 + 5.1f, my = cy - .02f, r = h * .4f;
        Disc(mb, chillCream, mx, my, r, bz - .01f);
        Disc(mb, chillNavy, mx - r * .5f, my + r * .45f, r * .68f, bz - .016f);
        Text(b, "笑杯", new Vector3(mx + r * .3f, my - r * .25f, bz - .024f), new Vector2(r * .62f, r * 1.2f), C(0x2A3243), vertical: true);

        // 輕食沙拉碗專賣 over the right half
        Text(b, "輕食沙拉碗專賣", new Vector3((mx + r + .35f + bx1 - .3f) * .5f, cy - .02f, bz - .012f),
            new Vector2(bx1 - .3f - (mx + r + .35f), h * .3f), C(0xEDE3C6));

        // rusty steel screen standing in front of the right part of the glass, with a top rail
        float px0 = x0 + 4.4f, px1 = x1 - .35f, py1 = Walk + 1.3f;
        mb.Box(rustPanel, px0, Walk, -.32f, px1, py1, -.27f);
        mb.Box(rustPanel, px0 - .02f, py1, -.34f, px1 + .02f, py1 + .04f, -.25f);
        for (float x = px0 + .02f; x < px1; x += 2.4f) mb.Box(rustPanel, x, Walk, -.27f, x + .05f, py1, -.2f);
    }

    // A full disc (cx, cy, r) in the plane z = zf, facing -z.
    static void Disc(MB mb, Material m, float cx, float cy, float r, float zf, int seg = 28)
    {
        var c = new Vector3(cx, cy, zf);
        for (int i = 0; i < seg; i++)
        {
            float a0 = 2f * Mathf.PI * i / seg, a1 = 2f * Mathf.PI * (i + 1) / seg;
            mb.TriFacing(m, c, new(cx + r * Mathf.Cos(a0), cy + r * Mathf.Sin(a0), zf), new(cx + r * Mathf.Cos(a1), cy + r * Mathf.Sin(a1), zf), Vector3.back);
        }
    }

    // The corner FamilyMart at B (east side), after its street-view photo: a 5-storey block in pinkish beige tiles with
    // greyish mauve pilasters; on the front a louvred loggia and two recessed balconies (white ledges), a slim window, then
    // plain tiles to the corner; the side street face is paler, with recessed windows, louvres and air conditioners.
    // The store: dark tiles on a raised floor, granite steps along the front and round the corner, the deep white fascia
    // (green top stripe, thin blue line) rounding the corner, a teal awning over the door, a square sign on the side wall.
    // Local frame (NewBuilding): x along the street, 0 = north end (next to 東方美), L = the corner on the B side
    // street; z into the building, front at z = 0. Draws no random numbers (the full rebuild's sequence stays the same).
    const string FamilyMartName = "全家便利商店大樓";

    static Bld BuildFamilyMart(Transform parent)
    {
        var b = NewBuilding(parent, FamilyMartName, 1, 18f, -59.7f, -46.2f, 14f);
        var mb = b.Mb;
        float L = b.L, D = b.D;
        const int floors = 5;
        const float baseH = .5f, glassTop = 3.45f, bandB = 3.6f, g = 5.15f, fh = 3.1f;
        float top = g + (floors - 1) * fh, f0 = Walk + baseH;
        var blueCol = C(0x1F67B1);

        // ── raised floor and granite steps (three along the front, wrapping the corner) ──
        mb.Box(granite, 0f, 0f, 0f, L, f0, D);
        for (int i = 0; i < 3; i++)
        {
            float y = Walk + baseH * (i + 1) / 3f;
            mb.Box(granite, 0f, 0f, -1.2f + i * .4f, L, y, 0f);
            mb.Box(granite, L, 0f, -1.2f + i * .4f, L + .66f - i * .22f, y, 4f);
        }

        // ── ground floor: dark tile piers, the glass front by the door, one big window, a granite pier at the north end ──
        void Pier(Material m, float x0, float x1, float z0 = 0f) => mb.Box(m, x0, f0, z0, x1, bandB, .3f);
        Pier(navyTile, 0f, .3f);
        Pier(granite, .3f, 1.25f, -.06f);
        Pier(navyTile, 1.25f, 1.55f);
        Pier(navyTile, 8.45f, 9.5f);
        Pier(navyTile, 12.65f, L);
        foreach (var (x0, x1, mull) in new[] { (1.55f, 8.45f, 1.4f), (9.5f, 12.65f, 3.2f) })
        {
            GlassFront(mb, x0, x1, f0, glassTop, .25f, mull, storeGlass);
            mb.Box(navyTile, x0, glassTop, 0f, x1, bandB, .3f);
        }
        mb.Box(steel, 8.62f, f0 + .85f, -.05f, 9.33f, f0 + 2.1f, 0f);                   // poster case on the pier
        mb.Box(signWhite, 8.67f, f0 + .9f, -.06f, 9.28f, f0 + 2.05f, -.05f);
        mb.Box(navyTile, 0f, f0, D - .3f, L, g, D);                                    // back wall
        mb.Box(navyTile, 0f, f0, 0f, .3f, g, D);                                       // north end (against the next shop)
        // corner side: a pier, a window, then wall to the back
        mb.Push(Face(2, L, D));
        mb.Box(navyTile, 0f, f0, 0f, 1.2f, bandB, .3f);
        GlassFront(mb, 1.2f, 4.2f, f0, glassTop, .25f, 1.5f, storeGlass);
        mb.Box(navyTile, 1.2f, glassTop, 0f, 4.2f, bandB, .3f);
        mb.Box(navyTile, 4.2f, f0, 0f, D, g, .3f);
        mb.Pop();

        // teal awning over the door, "FamilyMart" on its valance
        const float awnTop = bandB - .05f, awnDepth = 1.3f, awnDrop = .5f, awnVal = .32f;
        FlatAwning(mb, 1.9f, 8.85f, awnTop, awnDepth, awnDrop, famAwning, null, .45f, awnVal);
        Text(b, "FamilyMart", new Vector3(5.4f, awnTop - awnDrop - awnVal * .5f, -awnDepth - .015f), new Vector2(3.4f, .24f), Color.white);

        // ── the fascia: white lip, thin blue line, white board, green stripe, grey cap; round at the corner ──
        const float r = .6f;
        void Layer(Material m, float y0, float y1, float rr)
        {
            mb.Box(m, 0f, y0, -rr, L, y1, 0f);
            mb.Box(m, L, y0, 0f, L + rr, y1, D - .4f);
            const int seg = 8;
            for (int k = 0; k < seg; k++)
            {
                float a0 = Mathf.Lerp(-90f, 0f, (float)k / seg) * Mathf.Deg2Rad, a1 = Mathf.Lerp(-90f, 0f, (float)(k + 1) / seg) * Mathf.Deg2Rad;
                Vector3 P(float a, float y) => new(L + Mathf.Cos(a) * rr, y, Mathf.Sin(a) * rr);
                mb.TriFacing(m, new Vector3(L, y1, 0f), P(a0, y1), P(a1, y1), Vector3.up);
                mb.TriFacing(m, new Vector3(L, y0, 0f), P(a0, y0), P(a1, y0), Vector3.down);
                mb.QuadFacing(m, P(a0, y0), P(a0, y1), P(a1, y1), P(a1, y0), P((a0 + a1) * .5f, 0f) - new Vector3(L, 0f, 0f));
            }
        }
        Layer(signWhite, bandB, bandB + .14f, r);
        Layer(famBlue, bandB + .14f, bandB + .21f, r + .005f);
        Layer(signWhite, bandB + .21f, g - .38f, r);
        Layer(famGreen, g - .38f, g - .08f, r + .005f);
        Layer(trim, g - .08f, g, r + .04f);
        Text(b, "全家 FamilyMart", new Vector3(5.05f, (bandB + .21f + g - .38f) * .5f, -r - .012f), new Vector2(4.4f, .66f), blueCol, null, false, 80f);

        // ── square sign out from the side wall, 2 m behind the corner, readable from Shennong Rd both ways ──
        {
            var side = Face(2, L, D);
            mb.Push(side);
            const float sx0 = 1.9f, sx1 = 2.2f, sz0 = -1.95f, sz1 = -.65f, sy0 = 5.4f, sy1 = 6.75f;
            mb.Box(signWhite, sx0, sy0, sz0, sx1, sy0 + .08f, sz1);
            mb.Box(famBlue, sx0, sy0 + .08f, sz0, sx1, sy0 + .18f, sz1);
            mb.Box(signWhite, sx0, sy0 + .18f, sz0, sx1, sy1 - .52f, sz1);
            mb.Box(famGreen, sx0, sy1 - .52f, sz0, sx1, sy1, sz1);
            foreach (float by in new[] { sy0 + .3f, sy0 + .8f })
                mb.Box(steel, (sx0 + sx1) * .5f - .03f, by - .03f, sz1, (sx0 + sx1) * .5f + .03f, by + .03f, 0f);
            mb.Pop();
            float ty = (sy0 + .18f + sy1 - .52f) * .5f, tz = (sz0 + sz1) * .5f;
            Text(b, "FamilyMart", Vector3.zero, new Vector2(1.15f, .3f), blueCol, side * Matrix4x4.TRS(new Vector3(sx0 - .012f, ty, tz), Quaternion.Euler(0f, 90f, 0f), Vector3.one));
            Text(b, "FamilyMart", Vector3.zero, new Vector2(1.15f, .3f), blueCol, side * Matrix4x4.TRS(new Vector3(sx1 + .012f, ty, tz), Quaternion.Euler(0f, -90f, 0f), Vector3.one));
        }

        // ── upper floors ──
        mb.Box(taupeTile, 0f, g, 0f, L, top, D);
        mb.Push(Face(2, L, D));                                                          // the paler side street face
        mb.Quad(paleTaupe, new(1f, g, -.01f), new(1f, top, -.01f), new(D, top, -.01f), new(D, g, -.01f));
        mb.Pop();
        for (int fl = 1; fl < floors; fl++)
        {
            float y = g + (fl - 1) * fh, open0 = y + 1.12f, open1 = y + fh - .45f;
            // front: louvred loggia and a balcony behind one white ledge, a second balcony, a slim window
            foreach (var (x0, x1) in new[] { (.85f, 2.75f), (3.5f, 4.85f) })
            {
                mb.Quad(concrete, new(x0, open0, -.01f), new(x0, open1, -.01f), new(x1, open1, -.01f), new(x1, open0, -.01f));
                mb.Quad(glass, new(x0 + .15f, open0, -.015f), new(x0 + .15f, open1 - .15f, -.015f), new(x1 - .15f, open1 - .15f, -.015f), new(x1 - .15f, open0, -.015f));
                mb.Box(signWhite, x0 - .04f, y + 1f, -.14f, x1 + .04f, open0, 0f);
            }
            for (float sx = .93f; sx < 1.7f; sx += .15f) mb.Box(shutter, sx - .03f, open0, -.12f, sx + .03f, open1, -.04f);
            Window(mb, 5.7f, y + 1.05f, .5f, 1.6f, 1, steel, true, false);
            // side street face: recessed windows, louvres on one side, an air conditioner below some
            mb.Push(Face(2, L, D));
            for (int i = 0; i < 4; i++)
            {
                float wx = 2.2f + i * 3f;
                mb.Quad(concrete, new(wx, y + .9f, -.02f), new(wx, y + 2.5f, -.02f), new(wx + 1.5f, y + 2.5f, -.02f), new(wx + 1.5f, y + .9f, -.02f));
                mb.Quad(glass, new(wx + .75f, y + .95f, -.025f), new(wx + .75f, y + 2.4f, -.025f), new(wx + 1.4f, y + 2.4f, -.025f), new(wx + 1.4f, y + .95f, -.025f));
                mb.Box(trim, wx - .1f, y + .8f, -.12f, wx + 1.6f, y + .9f, 0f);
                for (float sx = wx + .08f; sx < wx + .7f; sx += .15f) mb.Box(shutter, sx - .03f, y + .9f, -.1f, sx + .03f, y + 2.5f, -.03f);
                if ((i + fl) % 2 == 0) mb.Box(railing, wx + .75f, y + .25f, -.4f, wx + 1.45f, y + .78f, 0f);
            }
            mb.Pop();
            // north end (above the next shop) and back: plain windows
            foreach (int face in new[] { 1, 3 })
            {
                float w = FaceWidth(face, L, D);
                int n = Mathf.Max(1, Mathf.RoundToInt(w / 3.4f));
                float bw = w / n;
                mb.Push(Face(face, L, D));
                for (int i = 0; i < n; i++) Window(mb, i * bw + (bw - 1.4f) * .5f, y + .9f, 1.4f, 1.4f, 2, trim);
                mb.Pop();
            }
        }
        // mauve pilasters on the front, up through the parapet; the corner one wraps onto the side street face
        foreach (var (x0, x1) in new[] { (0f, .85f), (2.75f, 3.5f), (8.65f, 9.35f), (12.6f, L) })
            mb.Box(mauveTile, x0, g, -.12f, x1, top + .9f, 0f);
        mb.Box(mauveTile, L - .12f, g, 0f, L + .12f, top + .9f, 1f);

        // ── roof: parapet with small caps along the side street, stair house, water tank ──
        mb.Box(taupeTile, 0f, top, 0f, L, top + .9f, .25f);
        mb.Box(taupeTile, 0f, top, D - .25f, L, top + .9f, D);
        mb.Box(taupeTile, 0f, top, 0f, .25f, top + .9f, D);
        mb.Box(paleTaupe, L - .25f, top, 0f, L, top + .9f, D);
        mb.Box(concrete, 0f, top - .05f, 0f, L, top + .05f, D);
        mb.Push(Face(2, L, D));
        for (float cx = 2.95f; cx < D - .5f; cx += 3f) mb.Box(trim, cx - .25f, top + .45f, -.3f, cx + .25f, top + 1.05f, 0f);
        mb.Pop();
        mb.Box(taupeTile, L * .4f, top, D * .45f, L * .4f + 3.2f, top + 2.8f, D * .45f + 4f);
        mb.Box(trim, L * .4f - .2f, top + 2.8f, D * .45f - .2f, L * .4f + 3.4f, top + 3f, D * .45f + 4.2f);
        mb.Box(steel, L * .2f, top, D * .6f, L * .2f + 1.2f, top + 1.6f, D * .6f + 1.2f);
        mb.Box(railing, L * .2f + .1f, top + 1.6f, D * .6f + .1f, L * .2f + 1.1f, top + 2.5f, D * .6f + 1.1f);

        Finish(b, Vector3.zero, new Vector3(L, top, D));
        // the steps get their own colliders (the building's box starts at the front wall)
        var steps = b.Go.AddComponent<BoxCollider>();
        steps.center = new Vector3(L * .5f, f0 * .5f, -.6f);
        steps.size = new Vector3(L, f0, 1.2f);
        var sideSteps = b.Go.AddComponent<BoxCollider>();
        sideSteps.center = new Vector3(L + .33f, f0 * .5f, 1.4f);
        sideSteps.size = new Vector3(.66f, f0, 5.2f);
        return b;
    }

    // ───────────────────────── E2: east, origin → Lane 186 ─────────────────────────
    // After the photos of 2026-12-06 (walking south from Lane 186, z 56.7, to the origin's side street):
    //   農閒時刻 — open lean-to, then a shed under a dark / cream striped barrel awning, round sign on a steel frame
    //   a little 地瓜球 cart in the gap
    //   靜心園 — carport-like open shed with a yellow awning, tall billboard on a tower over the roof
    //   豪記 / 果真 — black corrugated shed with two small signs
    //   清火堂 — black corrugated walls, wood below the counter, white noren, box sign on the roof
    //   七里香 — beige shutter, red-orange fascia
    //   one long steel shed: 阿湯哥 (big white billboard), 鹽酥雞 (navy sign, green awnings)
    //   the blue-and-white striped tarp stall under the round 雞排 sign, and 巧味 (green) at the corner
    // Built with its own random sequence; afterwards the shared one moves on by the 4 numbers the old row drew,
    // so the groups built after this one come out as before.

    static void BuildEastOriginToGate(Transform g)
    {
        var shared = rng;
        rng = new System.Random(20261206);
        try { BuildE2(g); }
        finally { rng = shared; }
        for (int i = 0; i < 4; i++) rng.NextDouble();
    }

    // 神農路校門路口. The real car park is deeper than this one. Keep the
    // trunks on grass, either side of the existing east-west access lane.
    const string GateGrove = "校門路口東側樹群";

    static void BuildGateGrove(Transform east)
    {
        if (!treePf) return;
        var trees = Group(GateGrove, east);
        var points = new (float x, float z, float scale)[]
        {
            // South of the parking spaces, on the narrow verge.
            (20,66,1.02f), (25,67,1.18f), (30,65.7f,1.1f), (35,67.4f,1.12f),
            (40,65.6f,1.21f), (45,67,1.05f), (53,66,1.23f), (58,67.2f,1.2f),
            (63,65.8f,1.08f), (68.5f,67,1.12f), (74,66,1.04f),
            // A broken canopy behind the shop row, clear of the alley.
            (51,52,1.27f), (57,53,1.4f), (62,51,1.21f), (68,53.2f,1.08f),
            (54,46.8f,1.32f), (60,45,1.16f), (66,47,1.3f), (71.5f,48,1.04f),
            (55.6f,41,1.03f), (61,39,1.31f), (67,40.8f,1.32f), (73,41,1.04f),
            (58,34,1.12f), (64,34.5f,1.17f), (70,35,1.14f),
            // Infill on the north lawn, between the existing trees.
            (48,98,1.08f), (57.8f,97,1.21f), (63,95.8f,1.19f), (69.7f,95.6f,1.22f),
            (76,97,1.15f), (82.5f,96.2f,1.2f), (67.5f,105.5f,1.13f),
            (76,103.6f,1.16f), (56.3f,110,1.07f), (51,107.9f,1.23f)
        };
        for (int i=0; i<points.Length; i++)
        {
            var (x,z,scale) = points[i];
            Place(treePf, trees, new Vector3(x,0,z), i*137.5f, scale);
        }
    }

    static void BuildE2(Transform g)
    {
        BuildGateGrove(g);
        const int E = 1;
        Forecourt(g, E, 7.6f, 56.7f, 32f);

        Row(g, "巧味", E, 20.5f, 7.6f, 7f, 3.4f, Roof.Lean, roofGrey, wallWhite,
            new Seg { W = 3f, Front = Front.Open, Sign = "巧味", SignMat = signGreen, SignCol = Color.white, RoofSign = true, RoofSignH = .9f,
                      Awning = Awn.Flat, AwnA = awnGreen, AwnDepth = 1.6f, Plants = 1 });

        // the striped tarp stall: blue-and-white tarp drawn down, grey / white awning with a green flap, round 雞排 sign
        {
            var b = NewBuilding(g, "雞排攤_條紋帳棚", E, 20.5f, 10.6f, 14.8f, 7f);
            var mb = b.Mb; float L = b.L;
            int n = Mathf.RoundToInt(L / .3f);
            for (int i = 0; i < n; i++)
            {
                float a = L * i / n, c = L * (i + 1) / n;
                mb.QuadFacing(i % 2 == 0 ? tarpNavy : awnWhite, new(a, Walk, .3f), new(a, 2.75f, .3f), new(c, 2.75f, .3f), new(c, Walk, .3f), Vector3.back);
            }
            mb.Box(counter, 0f, 0f, 6.75f, L, 3.4f, 7f);
            mb.Box(counter, 0f, 0f, .3f, .08f, 3.4f, 6.75f);
            mb.Box(counter, L - .08f, 0f, .3f, L, 3.4f, 6.75f);
            mb.Box(counter, 0f, 2.75f, .1f, L, 3.4f, .3f);
            FlatAwning(mb, .1f, L - .1f, 3.1f, 1.7f, .55f, awnWhite, awnGrey, .45f, .3f);
            mb.Box(tarpGreen, .1f, 1.95f, -1.73f, L - .1f, 2.25f, -1.68f);
            LeanRoof(mb, L, 7f, 3.6f, 3.3f, roofGrey);
            RoundSign(b, new Vector3(L * .5f, 5.4f, 1.2f), .85f, 3.5f, signWhite, awnBlack, "雞排", C(0xC8201B));
            Finish(b, 3.4f);
        }

        // one long steel shed: 阿湯哥 (north), 鹽酥雞 (south); east side rows run north → south
        Row(g, "阿湯哥_鹽酥雞", E, 20.5f, 14.8f, 8f, 3.6f, Roof.Lean, roofGrey, counter,
            new Seg { W = 5f, Front = Front.Shutter, Wall = counter, Sign = "阿湯哥\n爆漿湯包專賣店", SignMat = signWhite, SignCol = C(0x1E1E1E), RoofSign = true, RoofSignH = 1.9f },
            new Seg { W = 4.8f, Front = Front.Shutter, Wall = counter, Sign = "鹽酥雞", SignMat = signNavy, SignCol = C(0xF0503C), RoofSign = true, RoofSignH = 1.4f, SignW = 2.2f,
                      Awning = Awn.Flat, AwnA = awnGreen, AwnDepth = 1.8f });

        Row(g, "七里香", E, 20.5f, 24.6f, 8f, 4f, Roof.Lean, roofGrey, wallCream,
            new Seg { W = 3.8f, Front = Front.Shutter, Wall = wallCream, ShutterMat = awnCream, Sign = "七里香", SignMat = signVermilion, SignCol = Color.white,
                      Extra = (b, x0, x1) => b.Mb.Box(brownTrim, x0 + .3f, Walk, .08f, x1 - .3f, 1.15f, .13f) });   // brown lower half of the shutter

        Row(g, "清火堂", E, 20.5f, 28.4f, 8f, 3.6f, Roof.Lean, blackMetal, blackMetal,
            new Seg { W = 6f, Front = Front.Open, Wall = blackMetal, Sign = "黑糖刨冰　清火堂　燒仙草", SignMat = awnWhite, SignCol = C(0x1E1E1E),
                      Vertical = "燒仙草紅豆湯", VertMat = signWhite, VertCol = C(0xC8201B),
                      Extra = (b, x0, x1) =>
                      {
                          b.Mb.Box(wood, x0 + .25f, Walk, -.03f, x1 - .25f, 1.05f, .05f);           // wood slats under the counter
                          for (float sx = x0 + .4f; sx < x1 - .3f; sx += .12f) b.Mb.Box(brownTrim, sx - .015f, Walk, -.05f, sx + .015f, 1.05f, -.03f);
                          b.Mb.Box(wood, x0 + .25f, 1.05f, -.35f, x1 - .25f, 1.1f, .05f);            // counter ledge
                          RoofBox(b, "清火堂", signWhite, C(0x1D3A6B), x0 + .5f, 4.3f, x0 + 1.8f, 5.9f, 3.6f);
                      } });

        Row(g, "豪記_果真", E, 20.5f, 34.4f, 8f, 3.5f, Roof.Lean, blackMetal, blackMetal,
            new Seg { W = 3.6f, Front = Front.Shutter, Wall = blackMetal, ShutterMat = steel, Sign = "果真 現打果汁", SignMat = signYellow, SignCol = C(0xC8201B),
                      Extra = (b, x0, x1) => RoofBox(b, "豪記", signWhite, C(0x1D4FA0), x0 + .4f, 4.3f, x1 - .4f, 5.2f, 3.5f) });

        Row(g, "靜心園", E, 20.5f, 38f, 8f, 3.9f, Roof.Lean, roofGrey, wallWhite,
            new Seg { W = 6.5f, Front = Front.Open, Wall = wallWhite, Sign = "靜心園　手調茶飲店", SignMat = awnYellow, SignCol = C(0xC2185B),
                      Awning = Awn.Flat, AwnA = awnYellow, AwnDepth = 2.4f,
                      Extra = (b, x0, x1) =>
                      {
                          // billboard on a steel tower standing on the roof
                          var f = Matrix4x4.Translate(new Vector3(0f, 0f, 2f));
                          float bx0 = x0 + 1.6f, bx1 = x0 + 4.3f;
                          b.Mb.Push(f);
                          for (int i = 0; i < 2; i++)
                          {
                              float px = i == 0 ? bx0 + .4f : bx1 - .4f;
                              b.Mb.Box(steel, px - .07f, 3.9f, .2f, px + .07f, 5.4f, .34f);
                              b.Mb.Box(steel, px - .05f, 3.9f, 1.6f, px + .05f, 5.2f, 1.7f);    // back legs
                              b.Mb.Box(steel, px - .04f, 4.5f, .3f, px + .04f, 4.58f, 1.65f);
                          }
                          b.Mb.Box(signBlue, bx0, 5.2f, -.2f, bx1, 5.75f, 0f);                  // blue strip at the bottom
                          b.Mb.Pop();
                          Board(b, wallCream, "靜心園\n珍珠奶茶 綠豆冰沙\n泡沫紅/綠/青茶", C(0x1D3A6B), bx0, 5.75f, bx1, 8.9f, -.2f, f, pad: .25f);
                      } });

        // 地瓜球 cart in the gap
        {
            var b = NewBuilding(g, "地瓜球_攤車", E, 21.2f, 44.8f, 46.7f, 1.4f);
            var mb = b.Mb; float L = b.L;
            mb.Box(brownTrim, .05f, Walk + .3f, 0f, L - .05f, 1.9f, 1.4f);                     // brown tarp over the cart
            mb.Box(steel, 0f, Walk, 0f, L, Walk + .3f, 1.4f);
            mb.Box(steel, .1f, 1.9f, .1f, .16f, 2.4f, .16f);
            mb.Box(steel, L - .16f, 1.9f, .1f, L - .1f, 2.4f, .16f);
            Board(b, signYellow, "地瓜球", C(0x3A2A1A), .05f, 2.4f, L - .05f, 2.85f, -.05f);
            Finish(b, 2.85f);
        }

        // 農閒時刻: x = 0 is the north end (Lane 186); an open lean-to, then the shop under the striped barrel awning
        {
            var b = NewBuilding(g, "農閒時刻", E, 20.5f, 47f, 56.5f, 9f);
            var mb = b.Mb; float L = b.L, D = b.D;
            const float lean = 3.5f, eave = 3.2f;
            mb.Box(wallCream, 0f, 0f, D - .25f, L, eave, D);                                     // back wall
            mb.Box(wallCream, 0f, 0f, .3f, .2f, eave, D - .25f);                                  // north end
            mb.Box(steel, .02f, 0f, -.4f, .14f, eave, -.28f);                                     // lean-to posts
            mb.Box(steel, lean - .2f, 0f, -.4f, lean - .08f, eave, -.28f);
            mb.Box(wallCream, lean - .08f, 0f, .3f, lean + .2f, eave, D - .25f);                  // shop's side wall
            mb.Box(wallCream, lean, 0f, 0f, lean + .3f, eave, .3f);
            mb.Box(wallCream, L - .3f, 0f, 0f, L, eave, D);
            mb.Box(wallCream, lean + .3f, 2.75f, 0f, L - .3f, eave, .3f);
            ShutterDoor(mb, lean + .3f, L - .3f, Walk, 2.75f, .15f);
            LeanRoof(mb, L, D, eave + .3f, eave - .1f, roofGrey);
            // barrel awning, stripes running front to back
            int segs = 12, n = Mathf.RoundToInt((L - lean + .3f) / .45f);
            Vector3 P(float x, float t) => new(x, 3f + 1.05f * Mathf.Sin(t), 1f - 1.75f * Mathf.Cos(t));
            var axis = new Vector3(0f, 3f, 1f);
            for (int i = 0; i < n; i++)
            {
                float a0 = lean - .1f + (L - lean + .3f) * i / n, a1 = lean - .1f + (L - lean + .3f) * (i + 1) / n;
                var m = i % 2 == 0 ? awnCharcoal : awnCream;
                for (int k = 0; k < segs; k++)
                {
                    float t0 = Mathf.PI * k / segs, t1 = Mathf.PI * (k + 1) / segs;
                    var mid = P(0f, (t0 + t1) * .5f) - axis; mid.x = 0f;
                    mb.QuadFacing(m, P(a0, t0), P(a0, t1), P(a1, t1), P(a1, t0), mid);
                    mb.QuadFacing(m, P(a0, t0) + Vector3.down * .03f, P(a0, t1) + Vector3.down * .03f, P(a1, t1) + Vector3.down * .03f, P(a1, t0) + Vector3.down * .03f, -mid);
                }
            }
            for (int k = 0; k < segs; k++)                                                        // end caps
            {
                float t0 = Mathf.PI * k / segs, t1 = Mathf.PI * (k + 1) / segs;
                foreach (float ex in new[] { lean - .1f, L + .2f })
                    mb.TriFacing(awnCharcoal, new(ex, 3f, 1f), P(ex, t0), P(ex, t1), ex < L ? Vector3.left : Vector3.right);
            }
            RoundSign(b, new Vector3(lean + 1.6f, 6.4f, 1.6f), 1.15f, 4f, signWhite, awnBlack, "農閒\n時刻", C(0x6B1E1A));
            // tall black stand sign 「鍋序」 out front
            Board(b, awnBlack, "鍋序", C(0xD8B45A), 0f, Walk, .9f, 2.3f, -.25f, Matrix4x4.Translate(new Vector3(1.3f, 0f, -1.4f)), vertical: true);
            Finish(b, eave);
        }
    }

    // Corrugated lean-to roof over a depth-D building, high at the front.
    static void LeanRoof(MB mb, float L, float D, float yF, float yB, Material m, float ov = .45f)
    {
        var w = new Vector3(0f, yB - yF, D + 2 * ov);
        mb.Corrugated(m, new Vector3(-.3f, yF, -ov), Vector3.right, L + .6f, w, w.magnitude, new Vector3(0f, D + 2 * ov, yF - yB), .22f, .035f, true);
    }

    // A box sign standing on a roof (eave height) on two legs.
    static void RoofBox(Bld b, string s, Material m, Color col, float x0, float y0, float x1, float y1, float eave, float z = .4f)
    {
        var f = Matrix4x4.Translate(new Vector3(0f, 0f, z));
        b.Mb.Push(f);
        b.Mb.Box(steel, x0 + .2f, eave, .05f, x0 + .3f, y0, .15f);
        b.Mb.Box(steel, x1 - .3f, eave, .05f, x1 - .2f, y0, .15f);
        b.Mb.Box(m, x0, y0, .15f, x1, y1, .5f);                                                  // the box behind the face
        b.Mb.Pop();
        Board(b, m, s, col, x0, y0, x1, y1, -.12f, f, pad: .15f);
    }

    // A round light-box sign (disc radius r, .4 m thick) on a steel frame rising from frameBase; c = disc centre.
    static void RoundSign(Bld b, Vector3 c, float r, float frameBase, Material face, Material rim, string s, Color col)
    {
        var mb = b.Mb;
        for (int i = -1; i <= 1; i += 2)
        {
            float px = c.x + i * r * .55f;
            mb.Box(steel, px - .06f, frameBase, c.z + .2f, px + .06f, c.y + r * .3f, c.z + .32f);
        }
        for (float y = frameBase + .45f; y < c.y - r * .4f; y += .6f)
            mb.Box(steel, c.x - r * .55f, y, c.z + .22f, c.x + r * .55f, y + .05f, c.z + .3f);
        const int sg = 24;
        for (int i = 0; i < sg; i++)
        {
            float a0 = Mathf.PI * 2f * i / sg, a1 = Mathf.PI * 2f * (i + 1) / sg;
            Vector3 P(float a, float rad, float z) => new(c.x + Mathf.Cos(a) * rad, c.y + Mathf.Sin(a) * rad, c.z + z);
            mb.TriFacing(face, new(c.x, c.y, c.z - .2f), P(a0, r * .9f, -.2f), P(a1, r * .9f, -.2f), Vector3.back);
            mb.QuadFacing(rim, P(a0, r * .9f, -.205f), P(a0, r, -.205f), P(a1, r, -.205f), P(a1, r * .9f, -.205f), Vector3.back);
            mb.TriFacing(face, new(c.x, c.y, c.z + .2f), P(a0, r, .2f), P(a1, r, .2f), Vector3.forward);
            mb.QuadFacing(rim, P(a0, r, -.2f), P(a0, r, .2f), P(a1, r, .2f), P(a1, r, -.2f), P((a0 + a1) * .5f, 1f, 0f) - c);
        }
        Text(b, s, new Vector3(c.x, c.y, c.z - .215f), new Vector2(r * 1.3f, r * 1.2f), col);
    }

    // ───────────────────────── 神農一街 east of Shennong Rd (the origin's east side street) ─────────────────────────
    // After the photos of 2026-12-06 and Apple Maps (shop positions). The street has 3 m sidewalks (|z| 4.25 .. 7.25)
    // up to 公園一街 (x 100); the buildings stand at |z| 7.6 on a slab at sidewalk height.
    //   north side, west → east: 富成屋拉麵 (Apple Maps only, no photo), a shop with white lattice, a white shed with red
    //     trim, 豐正食堂 (two storeys, cream siding), the car park entrance, the 5-storey block of 鹿初 Brunch to 公園一街
    //   south side, west → east: a咖美食 and 阿梅 under one striped awning, 阿麥&阿Q雞蛋糕, 海派鹽酥雞, 好味軒廚房,
    //     the purple-fascia shop, 意素佳, 旺記, 吳家紅茶冰
    // Built with its own random sequence (the rest of the shops keep theirs).

    static void BuildSideStreetEast(Transform north, Transform south)
    {
        var shared = rng;
        rng = new System.Random(20261207);
        try { BuildSideNorth(north); BuildSideSouth(south); }
        finally { rng = shared; }
        DropToRoad(north); DropToRoad(south);
    }

    // 神農一街東段 has no sidewalk (2024 street view): the road runs up to the shops' concrete apron (|z| > SideWalkEdge).
    // Anything modelled standing on Walk in front of the apron (plants, stand signs, awning posts) gets its feet
    // lowered onto the road surface.
    const float RoadTop = .02f;
    static void DropToRoad(Transform group)
    {
        foreach (var mf in group.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.name == "Forecourt") continue;
            var mesh = mf.sharedMesh;
            var v = mesh.vertices;
            bool changed = false;
            for (int i = 0; i < v.Length; i++)
            {
                var w = mf.transform.TransformPoint(v[i]);
                if (Mathf.Abs(w.y - Walk) > 1e-3f || Mathf.Abs(w.z) > SideWalkEdge - 1e-3f) continue;
                w.y = RoadTop;
                v[i] = mf.transform.InverseTransformPoint(w);
                changed = true;
            }
            if (!changed) continue;
            mesh.vertices = v;
            mesh.RecalculateBounds();
        }
    }

    static void ForecourtX(Transform parent, int side, float xA, float xB, float depth)
    {
        var b = NewBuildingX(parent, "Forecourt", side, xA, xB, depth, SideWalkEdge);
        b.Mb.Box(concrete, 0f, 0f, 0f, b.L, Walk, b.D);
        Finish(b, Walk);
    }

    // A white shed with its gable to the street, red trim on the rakes and along the eave, a shutter in front.
    static Bld RedTrimShed(Transform g, string name, int side, float xA, float xB, float depth, Material shutterMat)
    {
        var b = NewBuildingX(g, name, side, xA, xB, depth);
        var mb = b.Mb; float L = b.L, D = b.D;
        const float eave = 3.3f, ov = .3f;
        float yR = eave + (L * .5f + ov) * .32f, yE = eave - ov * .32f;
        mb.Box(wallWhite, 0f, 0f, D - .2f, L, eave, D);
        mb.Box(wallWhite, 0f, 0f, 0f, .2f, eave, D);
        mb.Box(wallWhite, L - .2f, 0f, 0f, L, eave, D);
        mb.Box(wallWhite, .2f, 0f, 0f, .5f, eave, .3f);
        mb.Box(wallWhite, L - .5f, 0f, 0f, L - .2f, eave, .3f);
        mb.Box(wallWhite, .5f, 2.75f, 0f, L - .5f, eave, .3f);
        ShutterDoor(mb, .5f, L - .5f, Walk, 2.75f, .15f, shutterMat);
        foreach (float zz in new[] { 0f, D })                                                 // gable ends
            mb.TriFacing(wallWhite, new(0f, eave, zz), new(L * .5f, yR - .05f, zz), new(L, eave, zz), zz == 0f ? Vector3.back : Vector3.forward);
        var wl = new Vector3(L * .5f + ov, yR - yE, 0f);                                      // the two slopes, ribs down the slope
        mb.Corrugated(awnWhite, new Vector3(-ov, yE, -.6f), Vector3.forward, D + .9f, wl, wl.magnitude, new Vector3(-(yR - yE), L * .5f + ov, 0f), .22f, .035f, true);
        var wr = new Vector3(-(L * .5f + ov), yR - yE, 0f);
        mb.Corrugated(awnWhite, new Vector3(L + ov, yE, -.6f), Vector3.forward, D + .9f, wr, wr.magnitude, new Vector3(yR - yE, L * .5f + ov, 0f), .22f, .035f, true);
        // red rake boards and a red band along the front
        foreach (var (ax, bx) in new[] { (-ov, L * .5f), (L + ov, L * .5f) })
        {
            mb.Quad2(signRed, new(ax, yE - .28f, -.62f), new(ax, yE + .04f, -.62f), new(bx, yR + .04f, -.62f), new(bx, yR - .28f, -.62f));
        }
        mb.Box(signRed, -ov, 2.75f, -.7f, L + ov, 3.05f, 0f);
        mb.Box(wallWhite, -ov, 2.72f, -.7f, L + ov, 2.75f, 0f);
        Finish(b, eave);
        return b;
    }

    static void BuildSideNorth(Transform g)
    {
        const int N = 1;
        ForecourtX(g, N, 28.5f, 100f, 14.5f);
        RowX(g, "富成屋拉麵", N, 29f, 9f, 3.8f, Roof.Flat, null, wallWhite,
            new Seg { W = 7.5f, Front = Front.Glass, Wall = wallWhite, Sign = "富成屋拉麵", SignMat = signWhite, SignCol = C(0xC8201B), Awning = Awn.Flat, AwnA = awnBlack, AwnDepth = 1.2f },
            new Seg { W = 7.5f, Front = Front.Shutter, Wall = wallWhite });
        RowX(g, "格子小店", N, 44f, 9f, 3.4f, Roof.Lean, roofGrey, wallWhite,
            new Seg { W = 5.5f, Front = Front.Open, Wall = wallWhite, Plants = 2,
                      Extra = (b, x0, x1) =>
                      {
                          for (float lx = x0 + .4f; lx <= x0 + 2.8f; lx += .3f) b.Mb.Box(railing, lx - .02f, Walk + .1f, -.08f, lx + .02f, 1.9f, -.04f);
                          for (float ly = Walk + .1f; ly <= 1.9f; ly += .3f) b.Mb.Box(railing, x0 + .4f, ly - .02f, -.09f, x0 + 2.8f, ly + .02f, -.05f);
                          b.Mb.Box(signRed, x1 - 1.5f, Walk, -.7f, x1 - .7f, 1.95f, .1f);           // red vending machine
                          b.Mb.Box(signWhite, x1 - 1.4f, .9f, -.71f, x1 - .8f, 1.7f, -.7f);
                      } });
        RedTrimShed(g, "白色鐵皮屋_紅邊", N, 49.5f, 55.5f, 9f, null);
        BuildFengZheng(g);
        // car park entrance with two yellow barriers 「出入口 請勿停車」
        {
            var b = NewBuildingX(g, "停車場入口_路障", N, 63.5f, 68.5f, 1f, SideWalkEdge + .5f);
            var mb = b.Mb;
            foreach (float bx in new[] { .3f, 2.7f })
            {
                mb.Box(signYellow, bx, Walk, -.05f, bx + .06f, 1.1f, .05f);
                mb.Box(signYellow, bx + 1.94f, Walk, -.05f, bx + 2f, 1.1f, .05f);
                mb.Box(signYellow, bx, 1.05f, -.05f, bx + 2f, 1.11f, .05f);
                mb.Box(signYellow, bx - .15f, Walk, -.3f, bx + .2f, Walk + .05f, .3f);
                mb.Box(signYellow, bx + 1.8f, Walk, -.3f, bx + 2.15f, Walk + .05f, .3f);
                Board(b, signWhite, "出入口 請勿停車", C(0xC8201B), bx + .1f, .5f, bx + 1.9f, 1f, -.03f);
            }
            Finish(b, Vector3.zero, Vector3.zero);
            Object.DestroyImmediate(b.Go.GetComponent<BoxCollider>());
        }
        BuildLuChuBlock(g);
    }

    // 豐正食堂: two storeys — brick-tile ground floor with a glass door under a small canopy, cream metal siding above,
    // a roof sloping down to the west; a white stand sign in front.
    static void BuildFengZheng(Transform g)
    {
        var b = NewBuildingX(g, "豐正食堂", 1, 55.5f, 62.5f, 10f);
        var mb = b.Mb; float L = b.L, D = b.D;
        const float g1 = 3.3f, top = 6.4f, hi = 7.6f;
        mb.Box(tanBrick, 0f, 0f, 0f, L, g1, D);
        GlassFront(mb, 1.4f, 4.4f, Walk, 2.75f, -.02f, 1f, glass);
        mb.Box(roofGrey, -.1f, 2.95f, -1.1f, L + .1f, 3.05f, 0f);                                // canopy
        mb.Box(sidingCream, 0f, g1, 0f, L, top, D);
        Window(mb, 3.9f, 4.1f, 1.3f, 1.3f, 2, trim);
        Grille(mb, 3.9f, 4.1f, 1.3f, 1.3f);
        mb.Box(railing, 2.9f, 3.4f, -.5f, 3.7f, 4f, 0f);                                          // air conditioner
        // mono-pitch roof: low on the west (x = 0), high on the east
        mb.TriFacing(sidingCream, new(0f, top, 0f), new(L, hi, 0f), new(L, top, 0f), Vector3.back);
        mb.TriFacing(sidingCream, new(0f, top, D), new(L, hi, D), new(L, top, D), Vector3.forward);
        mb.Quad(sidingCream, new(L, top, 0f), new(L, hi, 0f), new(L, hi, D), new(L, top, D));
        mb.Corrugated(sidingCream, new Vector3(L, g1, -.01f), Vector3.forward, D, Vector3.up, hi - g1, Vector3.right, .25f, .03f);   // ribbed east wall
        float s = (hi - top) / L;
        var w = new Vector3(L + .6f, (L + .6f) * s, 0f);
        mb.Corrugated(roofGrey, new Vector3(-.3f, top - .3f * s + .02f, -.4f), Vector3.forward, D + .8f, w, w.magnitude, new Vector3(-s, 1f, 0f), .22f, .035f, true);
        Board(b, signWhite, "豐正食堂", C(0x6B1E1A), 4.8f, .35f, 5.7f, 2.5f, -.2f, Matrix4x4.Translate(new Vector3(0f, 0f, -1.1f)), vertical: true);
        Finish(b, Vector3.zero, new Vector3(L, hi, D));
    }

    // The 5-storey block of 鹿初 Brunch on the corner of 公園一街: beige walls, cream stone pilasters with dark fins between
    // some of them, recessed balconies on floors 2–4, a glazed top floor set back, and over the six shops a tan tile band
    // with pale ornament panels. Shops, west → east: 愛師傅 (red fascia), Baking House 烘焙工房 (blue box sign), a shop
    // with red lanterns, 榕樹下 (red / green striped awning), 鹿初 Brunch (cream / dark striped awning), a closed shop.
    static void BuildLuChuBlock(Transform g)
    {
        var b = NewBuildingX(g, "鹿初Brunch大樓", 1, 72.5f, 99.5f, 13f);
        var mb = b.Mb; float L = b.L, D = b.D;
        const int units = 6, upper = 3;
        const float g1 = 3.5f, band = 5.3f, fh = 3.1f, rec = 1.2f;
        float top3 = band + upper * fh, top = top3 + 2.9f, uw = L / units;

        // ── ground floor ──
        mb.Box(granite, -.1f, 0f, -.5f, L + .1f, Walk + .1f, 0f);
        mb.Box(beigeStucco, 0f, 0f, D - .3f, L, g1, D);
        mb.Box(beigeStucco, 0f, 0f, 0f, .3f, g1, D);
        mb.Box(beigeStucco, L - .3f, 0f, 0f, L, g1, D);
        for (int i = 0; i < units; i++)
        {
            float x0 = i * uw, x1 = x0 + uw, o0 = x0 + .25f, o1 = x1 - .25f;
            mb.Box(steel, x0 - .2f, 0f, -.05f, x0 + .25f, g1, .35f);                              // stainless meter posts
            mb.Box(darkTile, x0, 2.6f, 0f, x1, g1, .35f);                                         // dark header
            if (i == 2 || i == 4) GlassFront(mb, o0, o1, Walk + .1f, 2.6f, .35f, 1.2f);
            else if (i == 3) OpenFront(mb, o0, o1, Walk + .1f, 2.6f, 3f, false);
            else ShutterDoor(mb, o0, o1, Walk + .1f, 2.6f, .3f, i == 5 ? awnCream : null);
        }
        mb.Box(steel, L - .25f, 0f, -.05f, L + .2f, g1, .35f);
        Material[] awnA = { awnBlack, awnBlack, awnBlack, awnRed, awnCream, awnCream };
        Material[] awnB = { null, null, null, signLime, awnCharcoal, awnCharcoal };
        for (int i = 0; i < units; i++)
            FlatAwning(mb, i * uw + .2f, (i + 1) * uw - .2f, g1 - .05f, i == 3 ? 1.9f : 1.4f, .5f, awnA[i], awnB[i], .4f, .2f);
        Board(b, signRed, "愛師傅", Color.white, .4f, 2.62f, uw - .4f, 3.02f, -.05f);
        Board(b, awnBlack, "BAKING HOUSE 烘焙工房", C(0xB0B0B0), uw + .4f, 2.62f, 2 * uw - .4f, 3.02f, -.05f);
        Board(b, signSky, "BAKING HOUSE\n烘焙工房", Color.white, uw + 1.3f, 3.9f, 2 * uw - 1.1f, 5.05f, -.3f);
        for (int k = 0; k < 2; k++)                                                               // red lanterns
            mb.Box(signRed, 2 * uw + 1.2f + k * 2.1f, 2.1f, -.25f, 2 * uw + 1.55f + k * 2.1f, 2.7f, .1f);
        mb.Box(awnBlue, 3 * uw + .8f, Walk + .1f, -.3f, 3 * uw + 2.6f, 1.2f, .6f);                // cart under a blue cover
        Board(b, signGreen, "榕樹下", Color.white, 3 * uw + 2.9f, .3f, 3 * uw + 3.6f, 1.9f, -.15f, Matrix4x4.Translate(new Vector3(0f, 0f, -1.3f)), vertical: true);
        Board(b, signWhite, "鹿初 Brunch", C(0xC23A2E), 4 * uw + .5f, 2.1f, 5 * uw - .5f, 2.55f, -.06f);

        // ── tile band with ornament panels, granite ledge ──
        mb.Box(tanTile, 0f, g1, 0f, L, band, D);
        for (int i = 0; i < units; i++)
            for (int k = 0; k < 2; k++)
            {
                float px = i * uw + .5f + k * (uw * .5f - .1f), pw = uw * .5f - .8f;
                mb.Box(lightGranite, px, g1 + .55f, -.1f, px + pw, g1 + 1.15f, 0f);
                mb.Box(granite, px + .1f, g1 + .65f, -.12f, px + pw - .1f, g1 + 1.05f, -.1f);
            }
        mb.Box(granite, -.15f, band - .18f, -.35f, L + .15f, band, D);

        // ── floors 2–4: recessed balconies between pilasters ──
        mb.Box(beigeStucco, 0f, band, rec, L, top3, D);
        for (int k = 0; k <= units; k++)
        {
            float xb = k * uw;
            if (k == 0) mb.Box(creamStone, 0f, band, -.2f, .7f, top3 + .5f, rec);
            else if (k == units) mb.Box(creamStone, L - .7f, band, -.2f, L, top3 + .5f, rec);
            else if (k % 2 == 1)
            {
                mb.Box(creamStone, xb - 1f, band, -.2f, xb - .45f, top3 + .5f, rec);
                mb.Box(creamStone, xb + .45f, band, -.2f, xb + 1f, top3 + .5f, rec);
                mb.Box(darkTile, xb - .45f, band, .9f, xb + .45f, top3, rec);
                for (int f = 0; f < 4; f++)
                {
                    float fx = xb - .34f + f * .227f;
                    mb.Box(slateGrey, fx - .05f, band, -.1f, fx + .05f, top3 + .3f, .9f);
                }
            }
            else mb.Box(creamStone, xb - .5f, band, -.2f, xb + .5f, top3 + .5f, rec);
        }
        for (int fl = 0; fl < upper; fl++)
        {
            float y = band + fl * fh;
            if (fl > 0) mb.Box(beigeStucco, 0f, y - .12f, -.05f, L, y + .15f, rec);             // slab edges
            for (int i = 0; i < units; i++)
            {
                float x0 = i * uw + (i == 0 ? .7f : i % 2 == 1 ? .5f : 1f), x1 = (i + 1) * uw - (i == units - 1 ? .7f : i % 2 == 0 ? 1f : .5f);
                Railing(mb, x0, x1, y + .15f, .05f, 1f, .1f, .13f, steel);
                mb.Push(Matrix4x4.Translate(new Vector3(0f, 0f, rec)));
                float cx = (x0 + x1) * .5f;
                Window(mb, cx - .8f, y + .3f, 1.6f, 2.2f, 2, trim, false);
                mb.Pop();
                if ((i + fl) % 3 == 0) mb.Box(railing, cx + .9f, y + 2.2f, rec - .45f, cx + 1.6f, y + 2.7f, rec);   // air conditioner
            }
        }
        // the ends and the back: plain walls with windows
        foreach (int face in new[] { 1, 2, 3 })
        {
            float w = FaceWidth(face, L, D);
            int n = Mathf.Max(1, Mathf.RoundToInt(w / 4f));
            mb.Push(Face(face, L, D));
            for (int fl = 0; fl < upper; fl++)
                for (int i = 0; i < n; i++)
                    if (face != 1 || i > 0) Window(mb, (i + .5f) * w / n - .7f, band + fl * fh + .9f, 1.4f, 1.4f, 2, trim);
            mb.Pop();
        }

        // ── glazed top floor, set back; parapet ──
        mb.Box(beigeStucco, 0f, top3, -.25f, L, top3 + .45f, rec);
        mb.Box(beigeStucco, .4f, top3, rec, L - .4f, top, D - .4f);
        mb.Quad(winTeal, new(.8f, top3 + .6f, rec - .01f), new(.8f, top - .45f, rec - .01f), new(L - .8f, top - .45f, rec - .01f), new(L - .8f, top3 + .6f, rec - .01f));
        for (float mx = .8f; mx <= L - .79f; mx += 1.2f) mb.Box(trim, mx - .04f, top3 + .6f, rec - .06f, mx + .04f, top - .45f, rec);
        mb.Box(trim, .2f, top, rec - .2f, L - .2f, top + .25f, D - .2f);
        mb.Box(steel, L * .3f, top + .25f, D * .55f, L * .3f + 1.2f, top + 1.8f, D * .55f + 1.2f);   // water tank

        Finish(b, Vector3.zero, new Vector3(L, top, D));
    }

    static void BuildSideSouth(Transform g)
    {
        const int S = -1;
        ForecourtX(g, S, 31f, 100f, 12f);
        // south side: units listed east → west (left to right as seen from the street)
        RowX(g, "a咖美食_阿梅簡餐", S, 32f, 10f, 3.6f, Roof.Flat, null, wallWhite,
            new Seg { W = 6f, Front = Front.Shutter, Wall = wallWhite, Awning = Awn.Striped, AwnA = awnCharcoal, AwnB = awnCream, AwnDepth = 1.4f, Plants = 1 },
            new Seg { W = 6f, Front = Front.Shutter, ShutterMat = shutterBlue, Wall = wallWhite, Awning = Awn.Striped, AwnA = awnCharcoal, AwnB = awnCream, AwnDepth = 1.4f, Plants = 2,
                      Extra = (b, x0, x1) => Board(b, signRed, "阿梅\n簡餐 便當", Color.white, x0 + .6f, .3f, x0 + 1.6f, 1.95f, -.15f, Matrix4x4.Translate(new Vector3(0f, 0f, -.9f))) },
            new Seg { W = 8f, Front = Front.Glass, Wall = wallWhite, Awning = Awn.Striped, AwnA = awnCharcoal, AwnB = awnCream, AwnDepth = 1.4f,
                      Extra = (b, x0, x1) => Board(b, signYellow, "a咖美食\n平價牛排", C(0x1E1E1E), x0 + 1f, .3f, x0 + 2.1f, 2f, -.2f, Matrix4x4.Translate(new Vector3(0f, 0f, -.9f))) });
        RowX(g, "阿麥阿Q雞蛋糕", S, 52f, 9f, 3.5f, Roof.Lean, roofGreen, wallWhite,
            new Seg { W = 6f, Front = Front.Shutter, Wall = wallWhite, Awning = Awn.Flat, AwnA = tarpGreen, AwnDepth = 1.5f },
            new Seg { W = 6f, Front = Front.Open, Wall = wallWhite, Sign = "阿麥&阿Q雞蛋糕", SignMat = signWhite, SignCol = C(0xE9822B), Awning = Awn.Flat, AwnA = awnGreen, AwnDepth = 1.6f });
        RowX(g, "海派鹽酥雞", S, 64f, 9f, 3.5f, Roof.Lean, roofGreen, wallWhite,
            new Seg { W = 5f, Front = Front.Glass, Wall = wallWhite, Sign = "", SignMat = signLavender,
                      Extra = (b, x0, x1) =>
                      {
                          // rainbow banner on a stand
                          var f = Matrix4x4.Translate(new Vector3(0f, 0f, -1f));
                          b.Mb.Push(f);
                          Material[] bands = { hlPink, signYellow, signLime, panelSky };
                          for (int k = 0; k < 4; k++) b.Mb.Box(bands[k], x0 + .8f + k * .7f, .9f, -.05f, x0 + 1.5f + k * .7f, 1.8f, 0f);
                          b.Mb.Box(steel, x0 + .8f, Walk, -.03f, x0 + .85f, .9f, .03f);
                          b.Mb.Box(steel, x0 + 3.55f, Walk, -.03f, x0 + 3.6f, .9f, .03f);
                          b.Mb.Pop();
                          Text(b, "海派鹽酥雞", new Vector3(x0 + 2.2f, 1.35f, -1.065f), new Vector2(2.6f, .6f), C(0x1B2A55));
                      } });
        RedTrimShed(g, "好味軒廚房", S, 69f, 76f, 9f, shutterNavy);
        {
            var b = NewBuildingX(g, "好味軒廚房_立牌", S, 69f, 76f, .3f, SideFront - 1.3f);
            Board(b, signWhite, "好味軒廚房", C(0xC8201B), 4.6f, .35f, 5.4f, 2.3f, -.06f, null, vertical: true);
            b.Mb.Box(signRed, 4.52f, .3f, -.04f, 5.48f, 2.38f, .08f);
            Finish(b, Vector3.zero, Vector3.zero);
            Object.DestroyImmediate(b.Go.GetComponent<BoxCollider>());
        }
        RowX(g, "住興_紫色招牌", S, 76f, 9f, 3.7f, Roof.Lean, roofGreen, blackMetal,
            new Seg { W = 6f, Front = Front.Shutter, ShutterMat = shutterGreen, Wall = blackMetal, Sign = "住興機車行", SignMat = signLavender, SignCol = Color.white,
                      Extra = (b, x0, x1) =>
                      {
                          b.Mb.Box(shutterGreen, x0 + .4f, Walk, -.5f, x0 + 2.8f, 1.7f, -.45f);     // green metal fence
                          b.Mb.Box(shutterGreen, x0 + 3.9f, Walk, -.5f, x1 - .4f, 1.7f, -.45f);
                          for (int k = 0; k < 3; k++) b.Mb.Box(signRed, x0 + 2.9f, Walk, -.45f + k * .3f, x0 + 3.8f, Walk + .2f * (k + 1), .3f);   // red steps
                          b.Mb.Box(signRed, x0 + 1f, 2.1f, -.3f, x0 + 1.4f, 2.7f, .1f);           // lantern
                      } });
        RowX(g, "意素佳", S, 82f, 9f, 3.6f, Roof.Lean, roofGrey, blackMetal,
            new Seg { W = 6f, Front = Front.Shutter, ShutterMat = shutterNavy, Wall = blackMetal, Plants = 4,
                      Extra = (b, x0, x1) =>
                      {
                          var f = Matrix4x4.Translate(new Vector3(0f, 0f, -.6f));
                          Board(b, signWhite, "意素佳　創意料理小館", C(0x3D7A2A), x0 + .3f, .2f, x1 - .3f, 2f, -.06f, f, pad: .35f);
                          b.Mb.Push(f);
                          for (int k = 0; k < 3; k++) b.Mb.Box(leaf, x0 + .5f + k * .25f, .25f, -.07f, x0 + .56f + k * .25f, 1.95f, -.06f);   // painted bamboo
                          b.Mb.Pop();
                      } });
        RowX(g, "旺記", S, 88f, 9f, 3.5f, Roof.Lean, roofGrey, wallWhite,
            new Seg { W = 5f, Front = Front.Shutter, ShutterMat = shutterNavy, Wall = wallWhite, Sign = "旺記", SignMat = menuYellow, SignCol = C(0x3A2A1A),
                      Extra = (b, x0, x1) =>
                      {
                          b.Mb.Box(brick, x1 - 2.6f, 0f, -1f, x1 - .3f, 1.25f, -.7f);              // red brick wall round the stove
                          b.Mb.Box(signRed, x0, 3.4f, -.45f, x1, 3.6f, .3f);                      // red flashing
                          Board(b, signWhite, "旺記", C(0x1E1E1E), x1 - 3.4f, .35f, x1 - 2.75f, 2f, -.25f, Matrix4x4.Translate(new Vector3(0f, 0f, -1f)), vertical: true);
                      } });
        RowX(g, "吳家紅茶冰", S, 93f, 9f, 3.6f, Roof.Lean, roofGrey, wallWhite,
            new Seg { W = 6.5f, Front = Front.Shutter, Wall = wallWhite, Sign = "吳家紅茶冰", SignMat = signSky, SignCol = Color.white, RoofSign = true, RoofSignH = 1.2f,
                      Awning = Awn.Flat, AwnA = awnGrey, AwnDepth = 1.2f });
    }

    // ───────────────────────── E4: the gate junction's east leg is a car park (Apple Maps aerial, 2026/12/7) ─────────────────────────
    // Past the junction the cross street (asphalt z 73.9 .. 89.1, kerb to kerb; CCU_Gate_Additions up to x 65, then
    // DistrictRoads to the kerb at x 96.7) is the aisle of a car park: a row of perpendicular stalls along each kerb
    // (south from x 33, north from x 50.5, 2.5 x 5 m, white lines), the yellow centre dashes stay down the aisle, and a
    // blue P sign at the entrance on the north sidewalk. Only paint and the sign: the road itself is not touched.
    const float CarParkEnd = 95.5f, StallW = 2.5f, StallD = 5f, AisleS = 73.9f, AisleN = 89.1f;

    static MB EastCarParkPaint()
    {
        var mb = new MB();
        const float y = .034f;
        foreach (var (x0, z0, z1) in new[] { (33f, AisleS, AisleS + StallD), (50.5f, AisleN - StallD, AisleN) })
        {
            for (float x = x0; x <= CarParkEnd + .01f; x += StallW)
                Paint(mb, lineWhite, new(x, z0), new(x, z1), .12f, y);
            float edge = z0 == AisleS ? z1 : z0;   // the stall ends along the aisle
            Paint(mb, lineWhite, new(x0 - .06f, edge), new(CarParkEnd + .06f, edge), .12f, y);
        }
        const float centre = (AisleS + AisleN) / 2f;
        ParkingArrow(mb, new(24.875f, centre + 2.8f), Vector2.left, y);
        ParkingArrow(mb, new(20.125f, centre - 2.8f), Vector2.right, y);
        return mb;
    }

    static void BuildGateEastCarPark(Transform g)
    {
        Solid(g, "停車格", EastCarParkPaint(), false);

        // P sign on the north sidewalk at the entrance, facing the junction
        var b = new Bld { Go = new GameObject("停車場標誌"), L = 0f, D = 0f };
        b.Go.transform.SetParent(g, false);
        b.Go.transform.localPosition = new Vector3(48.6f, Walk, 90f);
        b.Go.transform.localRotation = Quaternion.LookRotation(Vector3.right);   // front (-z) faces west, towards Shennong Rd
        b.Mb.Box(steel, -.05f, 0f, -.05f, .05f, 3.3f, .05f);
        Board(b, signBlue, "P", Color.white, -.4f, 2.5f, .4f, 3.3f, -.06f, pad: .1f);
        Finish(b, new Vector3(-.4f, 0f, -.1f), new Vector3(.4f, 3.3f, .1f));
    }
}
