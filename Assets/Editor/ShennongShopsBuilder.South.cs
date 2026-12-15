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

// ShennongShopsBuilder, part: C–S and the Sanxing Rd junction (萊爾富). Moved unchanged from ShennongShopsBuilder.cs.
public static partial class ShennongShopsBuilder
{
    // ───────────────────────── C–S: between Park Rd South and Sanxing Rd ─────────────────────────

    static void BuildCToS(Transform g)
    {
        // east: 食凡捲餅 (the corner tower north of it is built with the block behind, BuildSanxingBlock; the Hi-Life on the
        // Sanxing Rd corner is in BuildSanxingCorner)
        {
            // 食凡捲餅 (Chivien's), after its street-view photo: a one-storey shop with a rolling shutter half down over glass
            // doors, under a big beige billboard that also wraps the north side (where the name sits in a framed square)
            var b = NewBuilding(g, "食凡捲餅", 1, 18.4f, -214.5f, -207.9f, 8f);
            var mb = b.Mb; float L = b.L, D = b.D;
            var brown = C(0x5A3E2B);
            mb.Box(wallWhite, 0f, 0f, .3f, L, 3.4f, D);
            mb.Box(wallWhite, 0f, 0f, 0f, .5f, 3.4f, .3f);
            mb.Box(wallWhite, L - .5f, 0f, 0f, L, 3.4f, .3f);
            GlassFront(mb, .5f, L - .5f, Walk, 3f, .25f, 1.4f, storeGlass);
            ShutterDoor(mb, .5f, L - .5f, 1.9f, 3f, .15f);                                  // shutter half down
            mb.Box(wallWhite, .5f, 3f, 0f, L - .5f, 3.4f, .3f);
            Board(b, signWhite, "", Color.white, .1f, 1.2f, .45f, 2.6f, -.08f);            // small hanging sign
            Text(b, "食凡", new Vector3(.275f, 1.9f, -.09f), new Vector2(.28f, 1.1f), brown, null, true);
            // billboard: front and north side
            mb.Box(billBeige, -.15f, 3.4f, -.2f, L + .1f, 6.6f, 0f);
            mb.Box(brownTrim, -.15f, 3.4f, -.22f, L + .1f, 3.5f, -.2f);
            mb.Push(Face(1, L, D));
            mb.Box(billBeige, 1f, 3.4f, -.2f, D + .15f, 6.6f, 0f);
            mb.Box(brownTrim, D - 3.6f, 4.2f, -.22f, D - 1.4f, 6.2f, -.2f);                 // framed square with the name
            mb.Box(billBeige, D - 3.5f, 4.3f, -.24f, D - 1.5f, 6.1f, -.22f);
            mb.Pop();
            Text(b, "食凡\n捲餅", new Vector3(D - 2.5f, 5.2f, -.25f), new Vector2(1.8f, 1.7f), brown, Face(1, L, D));
            Text(b, "食凡捲餅", new Vector3(L * .62f, 5.9f, -.21f), new Vector2(L * .55f, .65f), brown);
            Text(b, "Chivien's", new Vector3(L * .62f, 5.3f, -.21f), new Vector2(L * .4f, .4f), brown);
            // line-drawn food on the billboard, kept to a few simple brown outlines
            foreach (var (cx, cy, rr) in new[] { (.9f, 4.4f, .35f), (1.9f, 5.3f, .3f), (2.6f, 4.2f, .28f), (4.3f, 4.25f, .32f), (5.6f, 4.4f, .3f) })
                for (int k = 0; k < 12; k++)
                {
                    float a0 = Mathf.PI * 2f * k / 12, a1 = Mathf.PI * 2f * (k + 1) / 12;
                    Vector3 P(float a, float rad) => new(cx + Mathf.Cos(a) * rad, cy + Mathf.Sin(a) * rad, -.205f);
                    mb.Quad(brownTrim, P(a0, rr - .035f), P(a0, rr), P(a1, rr), P(a1, rr - .035f));
                }
            Finish(b, 3.4f);
        }
        // West: matching six-storey apartments with glass sunrooms facing Shennong Rd.
        {
            var b = NewBuilding(g, "六樓公寓", -1, 21f, -231.8f, -217.8f, 13f);
            var mb = b.Mb; float L = b.L, D = b.D;
            float g1 = 3.6f, fh = 3f, top = g1 + 5 * fh;
            mb.Box(wallWhite, 0f, 0f, 0f, L, top, D);
            mb.Box(wallWhite, 0f, top, 0f, L, top + 1f, D * .4f);
            for (int fl = 0; fl < 5; fl++)
            {
                float y = g1 + fl * fh;
                for (int k = 0; k < 3; k++)
                {
                    float bx = .8f + k * 4.4f;
                    mb.Box(darkTile, bx, y + .2f, -.25f, bx + 3.6f, y + fh - .1f, 0f);       // dark frame round each pair of windows
                    mb.Push(Matrix4x4.Translate(new Vector3(0f, 0f, -.25f)));
                    Window(mb, bx + .3f, y + .7f, 1.4f, 1.6f, 1, steel, false);
                    Window(mb, bx + 1.9f, y + .7f, 1.4f, 1.6f, 1, steel, false);
                    mb.Pop();
                    if (k == 1) mb.Box(wallWhite, bx + 2.4f, y + .3f, -.75f, bx + 3.3f, y + .9f, -.25f);   // air conditioner
                }
                mb.Box(greyTile, 0f, y - .1f, -.3f, L, y + .1f, 0f);
            }
            // sunroom
            float sx0 = 2f, sx1 = L - 2f, sd = 3.5f;
            mb.Box(wallWhite, sx0, 0f, -sd, sx1, .8f, 0f);
            mb.Quad(glass, new(sx0, .8f, -sd - .01f), new(sx0, 2.6f, -sd - .01f), new(sx1, 2.6f, -sd - .01f), new(sx1, .8f, -sd - .01f));
            for (float mx = sx0; mx <= sx1 + .01f; mx += (sx1 - sx0) / 8f) mb.Box(railing, mx - .04f, .8f, -sd - .06f, mx + .04f, 2.6f, -sd + .02f);
            mb.Box(railing, sx0, 2.55f, -sd - .06f, sx1, 2.65f, 0f);
            mb.QuadFacing(roofGreen, new(sx0 - .2f, 2.65f, -sd - .2f), new(sx0 - .2f, 3.5f, -sd * .5f), new(sx1 + .2f, 3.5f, -sd * .5f), new(sx1 + .2f, 2.65f, -sd - .2f), Vector3.up + Vector3.back);
            mb.QuadFacing(roofGreen, new(sx0 - .2f, 3.5f, -sd * .5f), new(sx0 - .2f, 2.65f, 0f), new(sx1 + .2f, 2.65f, 0f), new(sx1 + .2f, 3.5f, -sd * .5f), Vector3.up + Vector3.forward);
            mb.TriFacing(glass, new(sx0, 2.65f, -sd), new(sx0, 3.45f, -sd * .5f), new(sx0, 2.65f, 0f), Vector3.left);
            mb.TriFacing(glass, new(sx1, 2.65f, -sd), new(sx1, 3.45f, -sd * .5f), new(sx1, 2.65f, 0f), Vector3.right);
            mb.Quad(glass, new(sx0, .8f, -sd), new(sx0, 2.6f, -sd), new(sx0, 2.6f, 0f), new(sx0, .8f, 0f));
            mb.QuadFacing(glass, new(sx1, .8f, -sd), new(sx1, 2.6f, -sd), new(sx1, 2.6f, 0f), new(sx1, .8f, 0f), Vector3.right);
            // a white wall along the forecourt
            mb.Box(wallWhite, -1f, 0f, -4.3f, L + .5f, 1.1f, -4.1f);
            Finish(b, Vector3.zero, new Vector3(L, top, D));
        }
        Forecourt(g, -1, -232.2f, -217.4f, 25.6f, concrete, "Forecourt_公寓");
        // Keep the original lot as a disabled template and preserve later shops' random sequence.
        var lot = NewBuilding(g, "空地_西", -1, WalkEdge, -217.4f, -200.2f, 22f);
        lot.Mb.Box(soilBrown, 0f, 0f, 0f, lot.L, .03f, lot.D);
        for (int i = 0; i < 14; i++)
        {
            float wx = R(.5f, lot.L - .5f), wz = R(4f, lot.D - .5f), s = R(.4f, 1f);
            lot.Mb.Push(Matrix4x4.TRS(new Vector3(wx, .2f * s, wz), Quaternion.Euler(R(-10f, 10f), R(0f, 90f), 45f), Vector3.one * s));
            lot.Mb.Box(leaf, -.4f, -.4f, -.4f, .4f, .4f, .4f);
            lot.Mb.Pop();
        }
        Finish(lot, Vector3.zero, Vector3.zero);
        Object.DestroyImmediate(lot.Go.GetComponent<BoxCollider>());
        AddNorthApartment(g);
    }

    static void AddNorthApartment(Transform block)
    {
        foreach (string name in new[] { "六樓公寓", "Forecourt_公寓" })
        {
            var original = block.Find(name);
            var copy = Object.Instantiate(original, block, false);
            copy.name = name + "_北棟";
            copy.localPosition = original.localPosition + Vector3.forward * 16.2f;
        }
        block.Find("空地_西").gameObject.SetActive(false);
    }

    // ───────────────────────── S: Sanxing Rd junction ─────────────────────────
    // North-east corner, after the street-view photos: south of 食凡捲餅 a weedy lot, then the Hi-Life (萊爾富) on the
    // corner, its six-storey tower standing back behind the lot. South-east corner: a weedy lot.

    static Bld WeedLot(Transform g, string name, float zA, float zB, float depth, int n)
    {
        var lot = NewBuilding(g, name, 1, WalkEdge, zA, zB, depth);
        lot.Mb.Box(grassLot, 0f, 0f, 0f, lot.L, .04f, lot.D);
        for (int i = 0; i < n; i++)
        {
            float wx = R(.5f, lot.L - .5f), wz = R(1f, lot.D - 1f), s = R(.5f, 1.3f);
            lot.Mb.Push(Matrix4x4.TRS(new Vector3(wx, .25f * s, wz), Quaternion.Euler(R(-10f, 10f), R(0f, 90f), 45f), Vector3.one * s));
            lot.Mb.Box(leaf, -.4f, -.4f, -.4f, .4f, .4f, .4f);
            lot.Mb.Pop();
        }
        Finish(lot, Vector3.zero, Vector3.zero);
        Object.DestroyImmediate(lot.Go.GetComponent<BoxCollider>());
        return lot;
    }

    const string HiLifeLotName = "空地_萊爾富北側";
    static Bld HiLifeForecourt(Transform g) => Forecourt(g, 1, -231.7f, HiLifeNorth, 18.2f);
    static Bld HiLifeLot(Transform g) => WeedLot(g, HiLifeLotName, HiLifeNorth, -214.6f, 8.5f, 18);

    static void BuildSanxingCorner(Transform g)
    {
        HiLifeForecourt(g);
        HiLifeLot(g);
        BuildHiLife(g);
        WeedLot(g, "空地_東南角", -266f, -249.3f, 22f, 26);
    }

    // The Hi-Life heart, s wide, centred on (cx, cy) in the plane z (facing -z), "Hi-Life" across it.
    static void HiLifeHeart(Bld b, Matrix4x4 f, float cx, float cy, float z, float s)
    {
        var mb = b.Mb;
        mb.Push(f);
        foreach (float ox in new[] { -.25f, .25f })
        {
            const int seg = 16;
            var c = new Vector3(cx + ox * s, cy + .1f * s, z);
            for (int i = 0; i < seg; i++)
            {
                float a0 = Mathf.PI * 2f * i / seg, a1 = Mathf.PI * 2f * (i + 1) / seg;
                mb.TriFacing(hlRed, c, c + new Vector3(Mathf.Cos(a0), Mathf.Sin(a0)) * .27f * s, c + new Vector3(Mathf.Cos(a1), Mathf.Sin(a1)) * .27f * s, Vector3.back);
            }
        }
        mb.TriFacing(hlRed, new(cx - .51f * s, cy + .02f * s, z), new(cx + .51f * s, cy + .02f * s, z), new(cx, cy - .55f * s, z), Vector3.back);
        mb.Pop();
        Text(b, "Hi-Life", new Vector3(cx, cy + .04f * s, z - .006f), new Vector2(.75f * s, .22f * s), Color.white, f);
    }

    // The Hi-Life on the north-east corner of Sanxing Rd, after its street-view photos. The store is a one-storey strip
    // along Sanxing Rd (10 m on Shennong Rd, 20 m on Sanxing Rd) on a stacked-stone base, its rounded fascia (white, pink
    // stripe, thin blue line) wrapping the corner, the heart logo on the Sanxing Rd side. Two doors (photos 2026/12/9):
    // on Shennong Rd between two windows, up four steps with orange nosings; on Sanxing Rd near the corner, level with a
    // tiled landing that ramps down to the pavement, an ATM sign beside it and a railed seating terrace further east
    // (the Shennong Rd front was 6 m with a window only; the photo shows window, door, window). The six-storey tower (beige tiles, dark brown quoins, white window cages
    // on the Sanxing Rd face, hipped roof with wide eaves and a roof house) stands 7 m back from Shennong Rd, behind the
    // weedy lot, and runs 10 m further north than the store. Pole signs: one in the lot north of the store, one on the
    // Sanxing Rd pavement. Local frame (NewBuilding): x along Shennong Rd, 0 = the store's north end, L = the corner;
    // z away from Shennong Rd (z 0 = the store front). Draws no random numbers.
    const string HiLifeName = "萊爾富大樓";
    const float HiLifeNorth = -221.2f;   // the store's north end on Shennong Rd (the corner is at z -231.2)
    const float ApronW = 1.05f, ApronY = .05f;   // concrete apron on 三興路 out to the asphalt (z -232.25), its height

    static Bld BuildHiLife(Transform parent)
    {
        var b = NewBuilding(parent, HiLifeName, 1, 18f, -231.2f, HiLifeNorth, 20f);
        var mb = b.Mb;
        float L = b.L, D = b.D;
        const float baseH = .45f, glassTop = 3.15f, bandB = 3.3f, bandT = 4.3f, podium = 4.45f, fh = 3.1f;
        const int towerFloors = 5;                         // above the store
        float f0 = Walk + baseH, top = podium + towerFloors * fh;
        float tx0 = L - 16f, tx1 = L - 1.5f, tz0 = 7f, tz1 = 20.5f;   // tower footprint
        float TW = tx1 - tx0, TD = tz1 - tz0;
        var blue = C(0x1D4FA0);

        // ── store ──
        mb.Box(stoneVeneer, 0f, 0f, 0f, L, f0, D);
        void Base(float x0, float x1) // a stacked-stone base under a window
        {
            mb.Box(stoneVeneer, x0, 0f, -.05f, x1, 1.25f, .3f);
            for (float gy = .2f; gy < 1.2f; gy += .17f) mb.Quad(stone, new(x0, gy, -.052f), new(x0, gy + .02f, -.052f), new(x1, gy + .02f, -.052f), new(x1, gy, -.052f));
            mb.Box(trim, x0 - .03f, 1.25f, -.12f, x1 + .03f, 1.33f, .3f);
            GlassFront(mb, x0, x1, 1.33f, glassTop, .2f, 1.4f, storeGlass);
            mb.Box(wallWhite, x0, glassTop, 0f, x1, bandB, .3f);
        }
        void Pier(float x0, float x1) => mb.Box(wallWhite, x0, f0, -.04f, x1, bandB, .3f);
        // Shennong Rd face: a window, the front door up four steps with orange nosings, a window over a stone planter
        const float dx0 = 3.8f, dx1 = 6.9f, sx0 = 3.5f, sx1 = 7.2f;     // door glazing; steps
        mb.Box(stoneVeneer, 0f, 0f, -.08f, .5f, bandB, .3f);
        Base(.5f, 3.4f); Pier(3.4f, dx0);
        GlassFront(mb, dx0, dx1, f0, glassTop, .25f, .78f, storeGlass);                      // double door and side lights
        mb.Box(wallWhite, dx0, glassTop, 0f, dx1, bandB, .3f);
        mb.Box(hlRed, dx0 + .35f, glassTop - .5f, .17f, dx1 - .35f, glassTop - .15f, .19f);     // promotion banner over the door
        mb.Box(signWhite, dx0 + .15f, f0 + .4f, .17f, dx0 + .6f, f0 + 1.9f, .19f);             // posters on the side lights
        mb.Box(signWhite, dx1 - .6f, f0 + .4f, .17f, dx1 - .15f, f0 + 1.9f, .19f);
        mb.Box(stoneVeneer, dx1, 0f, -.08f, dx1 + .5f, bandB, .3f);
        Base(dx1 + .5f, L - .8f);
        mb.Box(stoneVeneer, L - .8f, 0f, -.08f, L, bandB, .3f);
        for (int i = 0; i < 4; i++)
        {
            float y = Walk + baseH * (i + 1) / 4f, z0 = -1.24f + i * .31f;
            mb.Box(granite, sx0, 0f, z0, sx1, y, 0f);
            mb.Box(signOrange, sx0, y - .05f, z0 - .004f, sx1, y + .003f, z0 + .07f);            // orange nosings
        }
        foreach (float rx in new[] { sx0 + .08f, sx1 - .08f })                                   // handrails, sloping with the steps
        {
            mb.Box(steel, rx - .03f, 0f, -1.17f, rx + .03f, Walk + .9f, -1.11f);
            mb.Box(steel, rx - .03f, f0 - .05f, -.12f, rx + .03f, f0 + .9f, -.06f);
            var a = new Vector3(rx, Walk + .9f, -1.14f); var c = new Vector3(rx, f0 + .9f, -.09f);
            mb.Push(Matrix4x4.TRS(a, Quaternion.LookRotation(c - a), Vector3.one));
            mb.Box(steel, -.03f, -.03f, 0f, .03f, .03f, (c - a).magnitude);
            mb.Pop();
        }
        mb.Box(stoneVeneer, dx1 + .6f, 0f, -.8f, L - .15f, .75f, -.05f);                        // planter under the south window
        for (int i = 0; i < 4; i++) mb.Box(leaf, dx1 + .75f + i * .55f, .75f, -.7f, dx1 + 1.2f + i * .55f, 1.3f - (i % 2) * .2f, -.15f);
        mb.Box(wallWhite, 0f, f0, 0f, .3f, podium, tz0 + .2f);                              // north end, facing the lot
        mb.Box(wallWhite, tx1, f0, D - .3f, L, podium, D);                                   // back end
        // Sanxing Rd face (face 2: facade x = 0 at the corner, D at the back)
        var sanxing = Face(2, L, D);
        mb.Push(sanxing);
        mb.Box(stoneVeneer, 0f, 0f, -.08f, .8f, bandB, .3f);
        GlassFront(mb, .8f, 2.9f, f0, glassTop, .25f, 1.05f, storeGlass);                    // the side door
        mb.Box(wallWhite, .8f, glassTop, 0f, 2.9f, bandB, .3f);
        mb.Box(signGreen, .14f, f0 + 1.45f, -.2f, .7f, f0 + 2.05f, -.08f);                   // ATM sign beside the door
        GlassFront(mb, 2.9f, 6.4f, f0, glassTop, .2f, 1.2f, storeGlass);
        mb.Box(wallWhite, 2.9f, glassTop, 0f, 6.4f, bandB, .3f);
        mb.Box(signWhite, 5.3f, f0 + .5f, .17f, 6.05f, f0 + 2f, .19f);                       // posters on the glass
        mb.Box(hlRed, 3.1f, f0 + 2.1f, .17f, 4.3f, f0 + 2.5f, .19f);
        Pier(6.4f, 7.4f);                                                                     // a broad white-tiled pier
        GlassFront(mb, 7.4f, 17f, f0, glassTop, .2f, 1.6f, storeGlass);                      // the seating area
        mb.Box(wallWhite, 7.4f, glassTop, 0f, 17f, bandB, .3f);
        mb.Box(wallWhite, 17f, f0, -.04f, D, bandB, .3f);
        // 三興路 has no sidewalk (2026/12/9): a concrete apron from the road's edge (z -232.25, 1.05 m out) to the store,
        // where the scooters park; on it a tiled landing in front of the door, a ramp down east of it, orange edge lines
        mb.Box(concrete, -1.5f, 0f, -ApronW, D, ApronY, 0f);
        mb.Box(darkTile, .3f, 0f, -1f, 3.1f, f0, 0f);
        mb.Box(signOrange, .3f, f0, -1f, 3.1f, f0 + .004f, -.9f);
        mb.Box(signOrange, .3f, f0, -1f, .4f, f0 + .004f, 0f);
        mb.QuadFacing(darkTile, new(3.1f, f0, -1f), new(3.1f, f0, 0f), new(6.3f, ApronY, 0f), new(6.3f, ApronY, -1f), Vector3.up);
        mb.QuadFacing(darkTile, new(3.1f, 0f, -1f), new(3.1f, f0, -1f), new(6.3f, ApronY, -1f), new(6.3f, 0f, -1f), Vector3.back);
        mb.QuadFacing(signOrange, new(3.1f, f0 + .004f, -1f), new(3.1f, f0 + .004f, -.9f), new(6.3f, ApronY + .004f, -.9f), new(6.3f, ApronY + .004f, -1f), Vector3.up);
        // seating terrace behind a stainless railing
        mb.Box(darkTile, 7.3f, 0f, -1f, 17f, f0, 0f);
        mb.Box(signOrange, 7.3f, f0, -1f, 17f, f0 + .004f, -.9f);
        Railing(mb, 7.35f, 17f, f0, -.95f, .95f, .12f, 1.2f, steel);
        mb.Push(Matrix4x4.TRS(new Vector3(7.35f, 0f, -.95f), Quaternion.Euler(0f, -90f, 0f), Vector3.one));
        Railing(mb, 0f, .9f, f0, 0f, .95f, .12f, 1.2f, steel);
        mb.Pop();
        mb.Pop();
        mb.Box(concrete, 0f, bandB, 0f, L, podium - .02f, D);                               // store roof

        // fascia round the corner: white, thin blue line, white, pink stripe, white; white cap
        const float r = .55f;
        void Layer(Material m, float y0, float y1, float rr)
        {
            mb.Box(m, 0f, y0, -rr, L, y1, 0f);
            mb.Box(m, L, y0, 0f, L + rr, y1, D - .3f);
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
        Layer(signWhite, bandB, bandB + .2f, r);
        Layer(signBlue, bandB + .2f, bandB + .27f, r + .005f);
        Layer(signWhite, bandB + .27f, bandB + .37f, r);
        Layer(hlPink, bandB + .37f, bandB + .68f, r + .005f);
        Layer(signWhite, bandB + .68f, bandT, r);
        Layer(trim, bandT, podium, r + .05f);
        {
            var side = Face(2, L, D);
            mb.Push(side);
            mb.Box(signWhite, 5f, bandB - .1f, -r - .08f, 6.2f, bandT + .05f, -r);
            mb.Pop();
            HiLifeHeart(b, side, 5.6f, bandT - .38f, -r - .09f, .75f);
            Text(b, "萊爾富", new Vector3(5.6f, bandB + .12f, -r - .095f), new Vector2(1f, .22f), C(0xE60023), side);
            Text(b, "ATM", new Vector3(.42f, f0 + 1.62f, -.205f), new Vector2(.5f, .2f), Color.white, side);
        }

        // ── tower ──
        mb.Box(beigeTile, tx0, 0f, tz0, tx1, top, tz1);
        mb.Box(trim, tx0 - .05f, podium - .05f, tz0 - .1f, 0f, podium + .12f, tz1);          // ledge over the ground floor
        var west = Matrix4x4.Translate(new Vector3(tx0, 0f, tz0));
        var south = Matrix4x4.TRS(new Vector3(tx1, 0f, tz0), Quaternion.Euler(0f, -90f, 0f), Vector3.one);
        var north = Matrix4x4.TRS(new Vector3(tx0, 0f, tz1), Quaternion.Euler(0f, 90f, 0f), Vector3.one);
        var back = Matrix4x4.TRS(new Vector3(tx1, 0f, tz1), Quaternion.Euler(0f, 180f, 0f), Vector3.one);
        for (int fl = 0; fl < towerFloors; fl++)
        {
            float y = podium + fl * fh;
            // west face (over the lot): narrow and wide windows in pairs
            mb.Push(west);
            for (int i = 0; i < 4; i++)
            {
                float x = .9f + i * 3.6f;
                Window(mb, x, y + .85f, .6f, 1.5f, 1, trim);
                Window(mb, x + 1.1f, y + .85f, 1.8f, 1.5f, 2, trim);
            }
            mb.Pop();
            // Sanxing Rd face: white window cages, small windows and air conditioners between them
            mb.Push(south);
            for (int i = 0; i < 4; i++)
            {
                float cx = 1f + i * 3.2f;
                Window(mb, cx, y + .8f, 1.6f, 1.5f, 2, trim, false);
                mb.Box(railing, cx - .1f, y + .65f, -.55f, cx + 1.7f, y + .75f, 0f);         // cage floor
                mb.Box(railing, cx - .1f, y + 2.4f, -.55f, cx + 1.7f, y + 2.48f, 0f);        // cage top
                for (float gx = cx - .1f; gx <= cx + 1.71f; gx += .15f) mb.Box(railing, gx - .015f, y + .75f, -.56f, gx + .015f, y + 2.4f, -.53f);
                if (i < 3)
                {
                    Window(mb, cx + 2.1f, y + 1.7f, .6f, .6f, 1, trim, false);
                    mb.Box(railing, cx + 2f, y + .9f, -.45f, cx + 2.8f, y + 1.45f, 0f);       // air conditioner
                }
            }
            mb.Pop();
            foreach (var (fr, w) in new[] { (north, TD), (back, TW) })
            {
                mb.Push(fr);
                int n = Mathf.Max(1, Mathf.RoundToInt(w / 3.4f));
                for (int i = 0; i < n; i++) Window(mb, i * w / n + (w / n - 1.3f) * .5f, y + .85f, 1.3f, 1.4f, 2, trim);
                mb.Pop();
            }
        }
        // ground floor of the tower facing the lot: a plain wall with a door
        mb.Push(west);
        mb.Box(stoneVeneer, 0f, 0f, -.05f, -tx0, 1f, 0f);                                // stone base along the lot
        mb.Quad(steel, new(3f, Walk, -.06f), new(3f, 2.3f, -.06f), new(4.2f, 2.3f, -.06f), new(4.2f, Walk, -.06f));
        mb.Pop();
        // dark brown quoins up the three visible corners
        foreach (var (cx, cz, sx, sz) in new[] { (tx0, tz0, 1f, 1f), (tx1, tz0, -1f, 1f), (tx1, tz1, -1f, -1f) })
            for (int k = 0; k * .55f + podium < top - .1f; k++)
            {
                float y0 = podium + .15f + k * .55f, a = k % 2 == 0 ? .55f : .3f, c2 = k % 2 == 0 ? .3f : .55f;
                mb.Box(quoin, cx - (sx < 0 ? a : 0f), y0, cz - .04f * sz, cx + (sx > 0 ? a : 0f), y0 + .45f, cz);   // on the face along x
                mb.Box(quoin, cx - .04f * sx, y0, cz + (sz > 0 ? 0f : -c2), cx, y0 + .45f, cz + (sz > 0 ? c2 : 0f));  // on the face along z
            }

        // hipped roof with wide eaves, and a small roof house with its own hipped roof
        void Hip(float x0, float z0, float x1, float z1, float y, float ov, float rise, float inset)
        {
            mb.Box(trim, x0 - ov, y, z0 - ov, x1 + ov, y + .3f, z1 + ov);
            float y0 = y + .3f, y1 = y0 + rise;
            Vector3 A = new(x0 - ov, y0, z0 - ov), B = new(x1 + ov, y0, z0 - ov), Cc = new(x1 + ov, y0, z1 + ov), Dd = new(x0 - ov, y0, z1 + ov);
            Vector3 a = new(x0 + inset, y1, z0 + inset), bb = new(x1 - inset, y1, z0 + inset), c = new(x1 - inset, y1, z1 - inset), d = new(x0 + inset, y1, z1 - inset);
            mb.QuadFacing(roofTile, A, a, bb, B, new Vector3(0f, 1f, -1f));
            mb.QuadFacing(roofTile, B, bb, c, Cc, new Vector3(1f, 1f, 0f));
            mb.QuadFacing(roofTile, Cc, c, d, Dd, new Vector3(0f, 1f, 1f));
            mb.QuadFacing(roofTile, Dd, d, a, A, new Vector3(-1f, 1f, 0f));
            mb.QuadFacing(roofTile, a, d, c, bb, Vector3.up);
        }
        Hip(tx0, tz0, tx1, tz1, top, .9f, 2.2f, 4f);
        float hx = tx0 + 2f, hz = tz0 + 2.5f;
        mb.Box(beigeTile, hx, top + 1f, hz, hx + 3.2f, top + 3.8f, hz + 3f);
        mb.Push(Matrix4x4.Translate(new Vector3(0f, 0f, hz)));
        Window(mb, hx + 1f, top + 2.3f, 1.1f, 1f, 2, trim, false);
        mb.Pop();
        Hip(hx, hz, hx + 3.2f, hz + 3f, top + 3.8f, .45f, .8f, 1.2f);

        // ── pole signs ──
        void PoleSign(Matrix4x4 at)
        {
            mb.Push(at);
            mb.Box(steel, -.12f, 0f, -.12f, .12f, 5.4f, .12f);
            mb.Box(signBlue, -.7f, 5.4f, -.18f, .7f, 7.9f, .18f);
            mb.Pop();
            foreach (var side in new[] { at, at * Matrix4x4.Rotate(Quaternion.Euler(0f, 180f, 0f)) })
            {
                mb.Push(side);
                mb.Box(signWhite, -.6f, 6.8f, -.19f, .6f, 7.8f, -.18f);
                mb.Box(signWhite, -.6f, 5.5f, -.19f, .6f, 5.95f, -.18f);
                mb.Pop();
                HiLifeHeart(b, side, 0f, 7.3f, -.195f, .85f);
                Text(b, "萊爾富", new Vector3(0f, 6.38f, -.19f), new Vector2(1.15f, .48f), Color.white, side);
                Text(b, "ATM", new Vector3(0f, 5.72f, -.196f), new Vector2(.8f, .3f), blue, side);
            }
        }
        var poleN = new Vector3(-1.6f, 0f, 3f);                                              // in the lot, north of the store
        var poleS = Face(2, L, D).MultiplyPoint3x4(new Vector3(18.6f, 0f, -.55f));           // on the Sanxing Rd apron, east of the terrace
        PoleSign(Matrix4x4.TRS(poleN, Quaternion.Euler(0f, 60f, 0f), Vector3.one));
        PoleSign(Matrix4x4.TRS(poleS, Quaternion.Euler(0f, -40f, 0f), Vector3.one));
        // braces from the north sign back to the tower, like on the photo
        mb.Push(Matrix4x4.TRS(poleN + new Vector3(0f, 5.6f, 0f), Quaternion.LookRotation(new Vector3(0f, -1.2f, tz0 - poleN.z)), Vector3.one));
        mb.Box(steel, -.04f, -.04f, 0f, .04f, .04f, new Vector3(0f, -1.2f, tz0 - poleN.z).magnitude);
        mb.Pop();

        Finish(b, Vector3.zero, new Vector3(L, podium, D));
        var tower = b.Go.AddComponent<BoxCollider>();
        tower.center = new Vector3((tx0 + tx1) * .5f, top * .5f, (tz0 + tz1) * .5f);
        tower.size = new Vector3(TW, top, TD);
        // the Shennong Rd steps; on Sanxing Rd (face 2 maps (x', z') to (L - z', x')) the landing, the terrace and the ramp
        foreach (var (c, sz) in new[] { (new Vector3((sx0 + sx1) * .5f, f0 * .5f, -.62f), new Vector3(sx1 - sx0, f0, 1.24f)),
                                        (new Vector3(L + .5f, f0 * .5f, 1.7f), new Vector3(1f, f0, 2.8f)),
                                        (new Vector3(L + .5f, f0 * .5f, 12.15f), new Vector3(1f, f0, 9.7f)) })
        {
            var col = b.Go.AddComponent<BoxCollider>();
            col.center = c; col.size = sz;
        }
        {
            var ramp = new GameObject("Ramp_Collider");
            ramp.transform.SetParent(b.T, false);
            float run = 3.2f, rise = f0 - ApronY, ang = Mathf.Atan2(rise, run) * Mathf.Rad2Deg;
            ramp.transform.localPosition = new Vector3(L + .5f, (f0 + ApronY) * .5f - .1f, 3.1f + run * .5f);
            ramp.transform.localRotation = Quaternion.Euler(ang, 0f, 0f);
            ramp.AddComponent<BoxCollider>().size = new Vector3(1f, .2f, Mathf.Sqrt(run * run + rise * rise));
        }
        foreach (var px in new[] { poleN, poleS })
        {
            var pole = b.Go.AddComponent<BoxCollider>();
            pole.center = px + new Vector3(0f, 2.7f, 0f);
            pole.size = new Vector3(.25f, 5.4f, .25f);
        }
        return b;
    }
}
