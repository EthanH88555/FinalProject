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

// ShennongShopsBuilder, part: W3 arcade, E5 (艾絲), P1 林清江紀念公園 and the playground. Moved unchanged from ShennongShopsBuilder.cs.
public static partial class ShennongShopsBuilder
{
    // ───────────────────────── W3: arcade block north of Park Rd South (C) ─────────────────────────

    static void BuildArcade(Transform g)
    {
        const int W = -1;
        // 12 arches, one shop each (2026-12-05 photos; footprint from Apple Maps: z -177.6 .. -124.2)
        const float xFront = 20f, z0 = -177.6f, bay = 4.45f;
        const int bays = 12;
        float zEnd = z0 + bays * bay;
        Forecourt(g, W, z0 - .4f, zEnd + .4f, 36f);
        var b = NewBuilding(g, "紅磚拱廊大樓", W, xFront, z0, zEnd, 15f);
        var mb = b.Mb; float L = b.L, D = b.D;
        const float g1 = 5f, fh = 3.25f, arcadeD = 3f, wallT = .5f;
        float top = g1 + 3 * fh, r = 1.75f, spring = 2.75f;

        // ground floor: arches along the front, an arcade behind them, shop fronts at the back of the arcade
        for (int i = 0; i < bays; i++)
        {
            float x0 = i * bay, x1 = x0 + bay, cx = (x0 + x1) * .5f;
            mb.Box(brick, x0, 0f, 0f, cx - r, spring, wallT);
            mb.Box(brick, cx + r, 0f, 0f, x1, spring, wallT);
            mb.Box(trim, x0 - .02f, 0f, -.04f, cx - r, .45f, wallT);                    // pier plinths
            mb.Box(trim, cx + r, 0f, -.04f, x1 + .02f, .45f, wallT);
            mb.Box(trim, cx - r - .12f, spring - .2f, -.08f, cx - r + .02f, spring, wallT);  // imposts
            mb.Box(trim, cx + r - .02f, spring - .2f, -.08f, cx + r + .12f, spring, wallT);
            mb.ArchSpandrel(brick, x0, x1, spring, g1, cx, r, 0f);
            mb.Intrados(trim, cx, spring, r, 0f, wallT);
            mb.ArchRing(trim, cx, spring, r, .22f, 0f, .07f);
            mb.Box(trim, cx - .16f, spring + r - .05f, -.12f, cx + .16f, spring + r + .35f, 0f);   // keystone
            // inner sides of the piers
            mb.QuadFacing(brick, new(cx - r, 0f, 0f), new(cx - r, spring, 0f), new(cx - r, spring, wallT), new(cx - r, 0f, wallT), Vector3.right);
            mb.QuadFacing(brick, new(cx + r, 0f, 0f), new(cx + r, spring, 0f), new(cx + r, spring, wallT), new(cx + r, 0f, wallT), Vector3.left);
            mb.Push(Matrix4x4.TRS(new Vector3(0f, 0f, wallT), Quaternion.identity, new Vector3(1f, 1f, -1f)));
            mb.ArchSpandrel(brick, x0, x1, spring, g1 - .4f, cx, r, 0f);                // back face of the arch wall (mirrored: faces the arcade)
            mb.Pop();
            // grey stone column on the pier between two arches
            mb.Box(granite, x0 - .26f, .45f, -.1f, x0 + .26f, spring - .2f, 0f);
            // shop front at the back of the arcade: brick, a shutter (or a lit glass front) and the shop's sign above it
            float sx0 = x0 + .15f, sx1 = x1 - .15f, sz = wallT + arcadeD;
            mb.Box(trim, x0, 0f, sz, x0 + .15f, g1 - .4f, sz + .3f);
            var shop = ArcadeShops[i];
            mb.Push(Matrix4x4.Translate(new Vector3(0f, 0f, sz)));
            if (shop.Glass)
            {
                GlassFront(mb, sx0 + .4f, sx1 - .4f, Walk, 2.7f, 0f, 1.2f, storeGlass);
                mb.Box(brick, sx0, Walk, 0f, sx0 + .4f, 2.7f, .3f);
                mb.Box(brick, sx1 - .4f, Walk, 0f, sx1, 2.7f, .3f);
                mb.Box(menuYellow, sx0 + .4f, 2.75f, -.08f, sx1 - .4f, 3.3f, 0f);          // lit picture panels
                mb.Box(brick, sx0, 2.7f, 0f, sx1, 3.35f, .3f);
            }
            else
            {
                ShutterDoor(mb, sx0 + .35f, sx1 - .35f, Walk, 3.3f, 0f);
                mb.Box(brick, sx0, Walk, 0f, sx0 + .35f, 3.35f, .3f);
                mb.Box(brick, sx1 - .35f, Walk, 0f, sx1, 3.35f, .3f);
                if (shop.Curtain) mb.Box(curtainBrown, sx0 + .6f, 2.6f, -.05f, sx1 - .6f, 3.4f, 0f);
            }
            mb.Box(brick, sx0, 3.35f, 0f, sx1, g1 - .4f, .3f);
            mb.Pop();
            if (shop.Sign != null)
            {
                var f = Matrix4x4.Translate(new Vector3(0f, 0f, sz));
                Board(b, shop.Sign, shop.Text, shop.Ink, sx0 + .45f, 3.42f, sx1 - .45f, 4.42f, -.1f, f, pad: .14f);
                if (shop.Band != null)   // coloured strip along the bottom of the sign
                {
                    b.Mb.Push(f);
                    b.Mb.Box(shop.Band, sx0 + .45f, 3.42f, -.11f, sx1 - .45f, 3.58f, -.1f);
                    b.Mb.Pop();
                }
            }
        }
        mb.Box(trim, L - .15f, 0f, wallT + arcadeD, L, g1 - .4f, wallT + arcadeD + .3f);
        mb.Box(granite, L - .26f, .45f, -.1f, L + .26f, spring - .2f, 0f);               // the last pier's column
        mb.QuadFacing(wallCream, new(0f, g1 - .4f, wallT), new(0f, g1 - .4f, wallT + arcadeD), new(L, g1 - .4f, wallT + arcadeD), new(L, g1 - .4f, wallT), Vector3.down);
        // closed ends of the arcade
        mb.Box(brick, 0f, 0f, wallT, .3f, g1, D);
        mb.Box(brick, L - .3f, 0f, wallT, L, g1, D);
        mb.Box(brick, 0f, 0f, D - .3f, L, g1, D);

        // upper floors: brick panels between paired white pilasters, a window per bay, arched on the top floor
        mb.Box(brick, 0f, g1, 0f, L, top, D);
        mb.Box(trim, -.1f, g1 - .1f, -.3f, L + .1f, g1 + .3f, 0f);                     // first-floor cornice
        for (int fl = 0; fl < 3; fl++)
        {
            float y = g1 + fl * fh;
            mb.Box(trim, 0f, y + fh - .12f, -.12f, L, y + fh + .05f, 0f);
            for (int i = 0; i < bays; i++)
            {
                float cx = i * bay + bay * .5f, ww = 1.5f;
                Window(mb, cx - ww * .5f, y + .85f, ww, fl == 2 ? 2.05f : 1.6f, 2, trim, true, fl == 2);
            }
        }
        for (int i = 0; i <= bays; i++)
        {
            float px = Mathf.Clamp(i * bay, .35f, L - .35f);
            mb.Box(trim, px - .35f, g1 + .3f, -.2f, px - .08f, top, 0f);
            mb.Box(trim, px + .08f, g1 + .3f, -.2f, px + .35f, top, 0f);
            mb.Box(trim, px - .42f, g1 + .3f, -.26f, px + .42f, g1 + .7f, 0f);        // pilaster bases
        }
        // cornice and balustrade on the roof edge
        mb.Box(trim, -.2f, top, -.45f, L + .2f, top + .45f, D);
        float by = top + .45f;
        for (int i = 0; i <= bays; i++)
        {
            float px = Mathf.Clamp(i * bay, .3f, L - .3f);
            mb.Box(trim, px - .3f, by, -.4f, px + .3f, by + 1.25f, .2f);
            mb.Box(trim, px - .36f, by + 1.25f, -.46f, px + .36f, by + 1.4f, .26f);
        }
        mb.Box(trim, 0f, by + .95f, -.32f, L, by + 1.08f, .12f);
        mb.Box(trim, 0f, by, -.32f, L, by + .14f, .12f);
        for (int i = 0; i < bays; i++)
            for (float px = i * bay + .55f; px < (i + 1) * bay - .4f; px += .32f)
            {
                mb.Box(trim, px - .07f, by + .14f, -.2f, px + .07f, by + .95f, 0f);
                mb.Box(trim, px - .1f, by + .4f, -.23f, px + .1f, by + .65f, .03f);
            }
        // the two short ends: brick with a column of windows
        foreach (int face in new[] { 1, 2 })
        {
            mb.Push(Face(face, L, D));
            for (int fl = 0; fl < 3; fl++)
                for (int k = 0; k < 3; k++)
                    Window(mb, 2.4f + k * 4.2f, g1 + fl * fh + .85f, 1.3f, fl == 2 ? 1.95f : 1.5f, 2, trim, true, fl == 2);
            mb.Box(trim, -.05f, g1 - .1f, -.3f, D + .05f, g1 + .3f, 0f);
            mb.Pop();
        }
        // rooftop pavilions with dark tiled hip roofs at both ends
        foreach (float px in new[] { 2.5f, L - 8.5f })
        {
            float ph = 3.2f, py = top;
            mb.Box(brick, px, py, 2.5f, px + 6f, py + ph, 8.5f);
            mb.Push(Matrix4x4.Translate(new Vector3(0f, 0f, 2.5f)));
            Window(mb, px + 1f, py + .9f, 1.2f, 1.4f, 2, trim);
            Window(mb, px + 3.8f, py + .9f, 1.2f, 1.4f, 2, trim);
            mb.Pop();
            float ov = .6f, y0 = py + ph;
            mb.Box(trim, px - ov, y0, 2.5f - ov, px + 6f + ov, y0 + .25f, 8.5f + ov);
            Vector3 A = new(px - ov, y0 + .25f, 2.5f - ov), B = new(px + 6f + ov, y0 + .25f, 2.5f - ov), Cc = new(px + 6f + ov, y0 + .25f, 8.5f + ov), Dd = new(px - ov, y0 + .25f, 8.5f + ov);
            var apex = new Vector3(px + 3f, y0 + 2.4f, 5.5f);
            mb.TriFacing(roofTile, A, apex, B, Vector3.back + Vector3.up);
            mb.TriFacing(roofTile, B, apex, Cc, Vector3.right + Vector3.up);
            mb.TriFacing(roofTile, Cc, apex, Dd, Vector3.forward + Vector3.up);
            mb.TriFacing(roofTile, Dd, apex, A, Vector3.left + Vector3.up);
        }
        mb.Box(concrete, 0f, top + .4f, 0f, L, top + .46f, D);

        // light green 「套房出租」 boards on the brick between the arches, and 早叁's small lightbox on its pier
        foreach (int i in new[] { 1, 3, 5, 7, 10 })
            Board(b, signLime, "套房出租", C(0xC8201B), i * bay - .62f, 4.05f, i * bay + .62f, 4.8f, -.06f, pad: .08f);
        Board(b, signWhite, "早叁", C(0x2B2B2B), 11 * bay - .3f, 2.15f, 11 * bay + .3f, 2.75f, -.45f, pad: .06f);
        Finish(b, Vector3.zero, new Vector3(L, top, D));

        // trees and planters in the forecourt
        if (treePf)
            for (int i = 1; i < bays; i += 2)
                Place(treePf, g, new Vector3(-18.2f, Walk, z0 + i * bay + R(-.6f, .6f)), R(0f, 360f), R(.9f, 1.15f));
        var pots = NewBuilding(g, "拱廊盆栽", W, WalkEdge, z0, zEnd, 3.5f);
        for (int i = 0; i < bays; i++)
            if (i % 2 == 0) Plant(pots.Mb, i * bay + R(1f, 3.4f), R(1.2f, 2.6f), R(.9f, 1.3f));
        Finish(pots, Vector3.zero, Vector3.zero);
        Object.DestroyImmediate(pots.Go.GetComponent<BoxCollider>());
    }

    sealed class ArcadeShop
    {
        public Material Sign, Band;    // Sign null: no sign
        public string Text;
        public Color Ink;
        public bool Glass, Curtain;
    }

    // the arcade's shops from south (bay 0) to north (bay 11), after the 2026-12-05 photos; 八方雲集 is the yellow sign
    // with the red strip that the photo shows blurred (named by the team)
    static ArcadeShop[] ArcadeShops => new[]
    {
        new ArcadeShop { Sign = signWhite, Text = "ㄎㄎ韓食 Korean Kitchen", Ink = C(0x5B3A2E) },
        new ArcadeShop { Sign = blackMetal, Text = "牛筋伯爵", Ink = C(0xF2EEDC), Glass = true },
        new ArcadeShop { Sign = menuYellow, Text = "米六里 複合式餐館", Ink = C(0x1E1E1E), Glass = true },
        new ArcadeShop { Sign = creamStone, Text = "PHỞ ĐuĐu 越南河粉", Ink = C(0x3A2A20), Band = brownTrim },
        new ArcadeShop { Sign = billBeige, Text = "" },                                            // hair salon poster
        new ArcadeShop { Sign = signWhite, Text = "Mabs Home Care", Ink = C(0x5B4636), Curtain = true },
        new ArcadeShop { Sign = signWhite, Text = "蔬芙 Sufood Salad", Ink = C(0x5BA532) },
        new ArcadeShop { Sign = signBlue, Text = "神農美食坊", Ink = Color.white },
        new ArcadeShop(),                                                                          // empty unit
        new ArcadeShop { Sign = signYellow, Text = "八方雲集", Ink = C(0x1E1E1E), Band = signRed },
        new ArcadeShop { Sign = counter, Text = "Good Morning 早叁 早午餐", Ink = C(0x2B2B2B) },
        new ArcadeShop { Sign = signWhite, Text = "薩克廚房 ZACK'S KITCHEN", Ink = C(0x1E1E1E), Band = signRed },
    };

    // ───────────────────────── E5: east, beside the park ─────────────────────────

    static void BuildParkEast(Transform g)
    {
        const int E = 1;
        Forecourt(g, E, -132f, -122.4f, 28f);
        BuildAisi(g);

        // pineapple field south of the eatery: soil with rows of spiky mounds
        var field = NewBuilding(g, "鳳梨田", E, 17.2f, -176f, -134f, 26f);
        var fm = field.Mb;
        fm.Box(soilBrown, 0f, 0f, 0f, field.L, .05f, field.D);
        for (float rz = .8f; rz < field.D - .5f; rz += 1.1f)
        {
            fm.QuadFacing(leaf, new(.5f, .05f, rz - .35f), new(.5f, .55f, rz), new(field.L - .5f, .55f, rz), new(field.L - .5f, .05f, rz - .35f), Vector3.back + Vector3.up);
            fm.QuadFacing(leaf, new(.5f, .05f, rz + .35f), new(.5f, .55f, rz), new(field.L - .5f, .55f, rz), new(field.L - .5f, .05f, rz + .35f), Vector3.forward + Vector3.up);
            for (float sx = .7f; sx < field.L - .6f; sx += .9f)   // spiky tufts on top of the rows
            {
                float h = R(.75f, .95f), jx = sx + R(-.1f, .1f);
                fm.TriFacing(leaf, new(jx - .25f, .5f, rz), new(jx, h, rz + R(-.1f, .1f)), new(jx + .25f, .5f, rz), Vector3.back);
                fm.TriFacing(leaf, new(jx - .25f, .5f, rz), new(jx, h, rz + R(-.1f, .1f)), new(jx + .25f, .5f, rz), Vector3.forward);
            }
        }
        Finish(field, Vector3.zero, Vector3.zero);
        Object.DestroyImmediate(field.Go.GetComponent<BoxCollider>());
    }

    // 艾絲, after the Apple Maps look-around and Google street view (2024-02): a two-storey shop in beige tiles over a grey stone ground floor,
    // a dark canopy on tie rods, the café's glass front on the left and an open kitchen with a wooden counter on the right,
    // granite steps and a tan apron with scooter bays in front; a slim six-storey tower rises from the back of its south
    // half (teal glass balconies and dark louvres either side of a plain tiled panel with a dark stripe).
    // Local x runs north → south (left → right from the road); no random numbers, so the pineapple field keeps its own.
    static void BuildAisi(Transform g)
    {
        var b = NewBuilding(g, "艾絲", 1, 19.6f, -131.5f, -123f, 9f);
        var mb = b.Mb; float L = b.L, D = b.D;
        const float floor = Walk + .45f, gTop = 3.95f, top = 7.2f;
        const float tx0 = 2.9f, tz0 = 3.2f, tz1 = 21f, fh = 3.15f, ty0 = 7.45f;   // the tower is ~18 m deep (Google street view)
        const int tFloors = 4;
        float tTop = ty0 + tFloors * fh;

        // apron, scooter bays and the three steps up to the shop floor
        mb.Box(apronTan, 0f, Walk, -3.1f, L, Walk + .01f, -1.05f);
        for (int i = 0; i <= 4; i++)
            mb.Box(signWhite, 2.4f + i * 1.05f - .04f, Walk + .01f, -3f, 2.4f + i * 1.05f + .04f, Walk + .015f, -1.15f);
        mb.Box(signWhite, 2.4f - .04f, Walk + .01f, -1.23f, 2.4f + 4 * 1.05f + .04f, Walk + .015f, -1.15f);
        for (int i = 0; i < 3; i++)
            mb.Box(granite, 0f, Walk, -1.05f + i * .35f, L, Walk + .15f * (i + 1), 0f);

        // body: tiled box, stone-tiled ground floor front
        mb.Box(aisiTile, 0f, 0f, .3f, L, top, D);
        mb.Box(aisiStone, 0f, 0f, 0f, .4f, gTop, .3f);
        mb.Box(aisiStone, 4.1f, 0f, 0f, 4.6f, gTop, .3f);
        mb.Box(aisiStone, L - .4f, 0f, 0f, L, gTop, .3f);
        mb.Box(aisiStone, 0f, 3f, 0f, L, gTop, .3f);
        mb.Box(aisiStone, 0f, 0f, -.05f, L, floor, .3f);
        // both bays: glass fronts with a frosted band (the right one was the bento shop's open kitchen, now glazed like the café)
        foreach (var (x0, x1) in new[] { (.4f, 4.1f), (4.6f, L - .4f) })
        {
            GlassFront(mb, x0, x1, floor, 3f, .2f, 1.25f);
            mb.Quad(frosted, new(x0, floor + .12f, .19f), new(x0, floor + 1.1f, .19f), new(x1, floor + 1.1f, .19f), new(x1, floor + .12f, .19f));
        }
        // upper floor front: tiles and two tall slim windows
        mb.Box(aisiTile, 0f, gTop, 0f, L, top, .3f);
        Window(mb, 3.6f, 4.9f, .5f, 1.55f, 1, darkTile);
        Window(mb, 4.75f, 4.9f, .5f, 1.55f, 1, darkTile);
        // shallow tiled roof along the front, flat behind
        mb.QuadFacing(roofTile, new(-.25f, top, -.35f), new(-.25f, top + .55f, 1.2f), new(L + .25f, top + .55f, 1.2f), new(L + .25f, top, -.35f), Vector3.up + Vector3.back);
        mb.TriFacing(roofTile, new(-.25f, top, -.35f), new(-.25f, top + .55f, 1.2f), new(-.25f, top, 1.2f), Vector3.left);
        mb.TriFacing(roofTile, new(L + .25f, top, -.35f), new(L + .25f, top + .55f, 1.2f), new(L + .25f, top, 1.2f), Vector3.right);
        mb.Box(aisiTile, 0f, top, 1.2f, L, top + .55f, D);
        // canopy on tie rods
        mb.Box(darkTile, -.6f, gTop, -2.3f, L + .1f, gTop + .12f, 0f);
        for (float rx = .9f; rx < L; rx += 1.6f)
        {
            Vector3 a = new(rx, gTop + .1f, -2.2f), c = new(rx, gTop + 1.5f, 0f);
            mb.Push(Matrix4x4.TRS(a, Quaternion.LookRotation(c - a), Vector3.one));
            mb.Box(steel, -.025f, -.025f, 0f, .025f, .025f, (c - a).magnitude);
            mb.Pop();
        }
        // pill-shaped name boards over both bays (艾絲 has taken over the bento shop next door, so the kitchen is theirs too)
        foreach (float cx in new[] { 2.25f, 6.35f })
        {
            Board(b, signWhite, "艾絲", C(0x3E4A56), cx - .8f, 3.06f, cx + .8f, 3.86f, -.1f, pad: .06f);
            foreach (var (x, rot) in new[] { (cx - .8f, 90f), (cx + .8f, -90f) })
            {
                mb.Push(Matrix4x4.TRS(new Vector3(x, 3.46f, 0f), Quaternion.Euler(0f, 0f, rot), Vector3.one));
                mb.HalfDisc(signWhite, 0f, 0f, .4f, -.1f);
                mb.Pop();
            }
        }
        // round sign on a bracket at the north corner, square to the street
        mb.Box(steel, .05f, 6.05f, -1.65f, .12f, 6.12f, 0f);
        mb.Box(steel, .05f, 4.6f, -.5f, .12f, 4.67f, 0f);
        for (int side = 0; side < 2; side++)
        {
            var f = Matrix4x4.TRS(new Vector3(.08f, 5.35f, -.95f), Quaternion.Euler(0f, side == 0 ? 90f : -90f, 0f), Vector3.one);
            mb.Push(f);
            const int sg = 24; const float r = .6f;
            for (int i = 0; i < sg; i++)
            {
                float a0 = Mathf.PI * 2f * i / sg, a1 = Mathf.PI * 2f * (i + 1) / sg;
                Vector3 P(float a, float rad, float z) => new(Mathf.Cos(a) * rad, Mathf.Sin(a) * rad, z);
                mb.TriFacing(signWhite, new(0f, 0f, -.05f), P(a0, r, -.05f), P(a1, r, -.05f), Vector3.back);
                mb.QuadFacing(steel, P(a0, r, -.05f), P(a0, r, 0f), P(a1, r, 0f), P(a1, r, -.05f), P((a0 + a1) * .5f, 1f, 0f));
            }
            mb.Pop();
            Text(b, "艾絲", new Vector3(0f, 0f, -.062f), new Vector2(.8f, .7f), C(0x3E4A56), f);
        }
        Plant(mb, .35f, -1.6f, 1.1f, wood);
        Plant(mb, L - .4f, -.75f, .9f, wood);
        Plant(mb, L - 1.1f, -1.5f, .8f, wood);

        // south side: small dark windows and an air conditioner (the tower's side is flush with it)
        mb.Push(Face(2, L, D));
        Window(mb, 1.6f, 1.3f, .55f, 1.4f, 1, darkTile);
        Window(mb, 5.2f, 1.3f, .55f, 1.4f, 1, darkTile);
        Window(mb, 3.2f, 4.8f, .55f, 1.5f, 1, darkTile);
        mb.Box(counter, 2.3f, 1.4f, -.35f, 3.1f, 2.05f, 0f);
        mb.Pop();

        // the tower
        mb.Box(aisiTile, tx0, top, tz0, L, tTop, tz1);
        mb.Box(aisiTile, tx0, 0f, D, L, top, tz1);
        float tw = L - tx0;
        for (int fl = 0; fl < tFloors; fl++)
        {
            float y = ty0 + fl * fh;
            foreach (float bx in new[] { tx0 + .25f, L - 1.55f })   // two balcony bays, recessed .8 m
            {
                float bx1 = bx + 1.3f;
                mb.Quad(greyTile, new(bx, y, tz0 - .01f), new(bx, y + fh, tz0 - .01f), new(bx1, y + fh, tz0 - .01f), new(bx1, y, tz0 - .01f));
                mb.Quad(glass, new(bx + .25f, y + .12f, tz0 - .02f), new(bx + .25f, y + 2.4f, tz0 - .02f), new(bx1 - .25f, y + 2.4f, tz0 - .02f), new(bx1 - .25f, y + .12f, tz0 - .02f));
                mb.Box(greyTile, bx, y - .35f, tz0 - .8f, bx1, y + .12f, tz0);                  // grey slab band
                mb.Box(teal, bx + .05f, y + .12f, tz0 - .78f, bx1 - .05f, y + 1.1f, tz0 - .72f);  // glass railing
                mb.Box(slateGrey, bx - .02f, y + .12f, tz0 - .8f, bx + .05f, y + fh - .12f, tz0); // side wall edges
                mb.Box(slateGrey, bx1 - .05f, y + .12f, tz0 - .8f, bx1 + .02f, y + fh - .12f, tz0);
            }
        }
        for (float fx = tx0; fx < tx0 + .25f; fx += .08f)                                 // dark louvres on both edges
            mb.Box(darkTile, fx, ty0 - .2f, tz0 - .85f, fx + .04f, tTop - .3f, tz0);
        for (float fx = L - .25f; fx < L; fx += .08f)
            mb.Box(darkTile, fx, ty0 - .2f, tz0 - .85f, fx + .04f, tTop - .3f, tz0);
        mb.Box(darkTile, tx0 + 2.75f, ty0 + .5f, tz0 - .03f, tx0 + 2.85f, tTop - .9f, tz0);   // the stripe on the plain panel
        // roof: glass railings over the balconies, a small stair house at the back
        mb.Box(aisiTile, tx0, tTop, tz0, L, tTop + .3f, tz1);
        mb.Box(teal, tx0 + .25f, tTop + .3f, tz0 - .8f, tx0 + 1.55f, tTop + 1.3f, tz0 - .72f);
        mb.Box(teal, L - 1.55f, tTop + .3f, tz0 - .8f, L - .25f, tTop + 1.3f, tz0 - .72f);
        mb.Box(aisiTile, tx0 + 1.2f, tTop + .3f, tz1 - 4f, L - 1f, tTop + 2.9f, tz1 - .5f);
        mb.Box(steel, L - 1.6f, tTop + .3f, tz0 + 1f, L - 1.5f, tTop + 2.2f, tz0 + 1.1f);     // antenna mast
        // the long south face (pale tiles, flush with the shop's side): stepped dark grooves and slits, small windows;
        // north face: a column of windows
        mb.Push(Face(2, L, tz1));
        mb.Quad(aisiPale, new(.3f, 0f, -.004f), new(.3f, top + .55f, -.004f), new(tz0, top + .55f, -.004f), new(tz0, 0f, -.004f));
        mb.Quad(aisiPale, new(tz0, 0f, -.004f), new(tz0, tTop + .3f, -.004f), new(tz1, tTop + .3f, -.004f), new(tz1, 0f, -.004f));
        for (int fl = 1; fl < 7; fl++)
        {
            float y = fl * fh, gx = 6f + fl * 1.3f;
            if (y + 2.6f > tTop) break;
            mb.Box(darkTile, gx, y + 2.3f, -.03f, tz1 - 1.2f, y + 2.42f, 0f);                    // groove
            mb.Box(darkTile, gx, y - .4f, -.03f, gx + .12f, y + 2.42f, 0f);
            mb.Box(darkTile, gx - 2.2f, y + .6f, -.03f, gx - 1.95f, y + 1.9f, 0f);              // slit
            Window(mb, 4.2f, y + .9f, .35f, 1.2f, 1, darkTile);
        }
        mb.Pop();
        mb.Push(Matrix4x4.TRS(new Vector3(tx0, 0f, tz1), Quaternion.Euler(0f, 90f, 0f), Vector3.one));
        for (int fl = 0; fl < tFloors; fl++)
        {
            Window(mb, 3.5f, ty0 + fl * fh + .8f, .9f, 1.4f, 1, darkTile);
            Window(mb, 6.5f, ty0 + fl * fh + .8f, .9f, 1.4f, 1, darkTile);
        }
        mb.Pop();
        Finish(b, Vector3.zero, new Vector3(L, tTop, tz1));
    }

    static void BuildLinPark(Transform g)
    {
        linRed = Mat("Shop_RedPaving", C(0xB8665A), .1f);
        linPaving = Mat("Shop_ParkPaving", C(0xA19C93), .1f);
        linSignRed = Mat("Shop_SignStoneRed", C(0x7A2420), .3f);
        playBlue = Mat("Shop_PlayBlue", C(0x2747A0), .4f);
        playOrange = Mat("Shop_PlayOrange", C(0xE8742A), .3f);
        playGreen = Mat("Shop_PlayGreen", C(0x2F8C5A), .3f);
        playRed = Mat("Shop_PlayRed", C(0xC9302A), .4f);
        playYellow = Mat("Shop_PlayYellow", C(0xF2C230), .4f);
        playTerracotta = Mat("Shop_PlayTerracotta", C(0xB06A4E), .3f);
        seatWood = Mat("Shop_SeatWood", C(0x6E4B3A), .2f);
        parkLampGreen = Mat("Shop_ParkLampGreen", C(0x3E8263), .4f, .3f);

        Vector2[] Ring(Vector2 c, float r, int seg, float a0 = 0f, float a1 = 360f)
        {
            var pts = new List<Vector2>();
            for (int i = 0; i <= seg; i++)
            {
                if (Mathf.Approximately(a1 - a0, 360f) && i == seg) break;
                float a = Mathf.Lerp(a0, a1, (float)i / seg) * Mathf.Deg2Rad;
                pts.Add(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
            }
            return pts.ToArray();
        }

        // ── ground: the lawn strip down to the arcade, bare soil under the western trees ──
        GroundRect(g, "公園草地", parkLawn, -36f, -16.5f, -123.8f, -111f, .03f);
        GroundRect(g, "公園草地", parkLawn, -17.5f, -16.5f, -111f, -92.5f, .03f);
        GroundRect(g, "樹下泥土地", parkSoil, -86f, -52f, -129.5f, -105.5f, .035f);
        GroundRect(g, "樹下泥土地", parkSoil, -86f, -52f, -99f, -82f, .035f);

        // ── the corner: red stamped concrete, the grey round plaza, the stone ──
        Ground(g, "轉角廣場", linRed, Walk, new[] { LinCorner }.Concat(Ring(LinCorner, LinCornerR, 16, 180f, 270f)).ToArray());
        {
            var mb = new MB();
            mb.Box(crossCurb, LinCorner.x - LinCornerR, 0f, LinCorner.y - .25f, LinCorner.x, .16f, LinCorner.y);   // kerb along 公園路北
            Solid(g, "轉角路緣石", mb);
        }
        Ground(g, "圓形廣場", linPaving, Walk + .005f, Ring(LinCircle, LinCircleR, 32));
        Ground(g, "圓形廣場草地", parkLawn, Walk + .01f, Ring(LinCircle, 1.8f, 24));
        {
            var b = new Bld { Go = new GameObject("清江公園石碑"), L = 0f, D = 0f };
            b.Go.transform.SetParent(g, false);
            var toCorner = (LinCorner - LinCircle).normalized;
            b.Go.transform.localPosition = new Vector3(LinCircle.x, Walk + .01f, LinCircle.y);
            b.Go.transform.localRotation = Quaternion.LookRotation(new Vector3(-toCorner.x, 0f, -toCorner.y));   // front (-z) faces the corner
            var mb = b.Mb;
            mb.Box(stone, -.7f, 0f, -.3f, .7f, .35f, .3f);                                  // grey stone base
            const int sg = 28; const float rx = .75f, ry = .62f, cy = 1.05f;
            for (int i = 0; i < sg; i++)
            {
                float a0 = Mathf.PI * 2f * i / sg, a1 = Mathf.PI * 2f * (i + 1) / sg;
                Vector3 P(float a, float z) => new(Mathf.Cos(a) * rx, cy + Mathf.Sin(a) * ry, z);
                mb.TriFacing(linSignRed, new(0f, cy, -.14f), P(a0, -.14f), P(a1, -.14f), Vector3.back);
                mb.TriFacing(linSignRed, new(0f, cy, .14f), P(a0, .14f), P(a1, .14f), Vector3.forward);
                mb.QuadFacing(linSignRed, P(a0, -.14f), P(a0, .14f), P(a1, .14f), P(a1, -.14f), P((a0 + a1) * .5f, 0f) - new Vector3(0f, cy, 0f));
            }
            Text(b, "清江\n公園", new Vector3(0f, cy, -.152f), new Vector2(.95f, .9f), C(0xE9D9B5));
            Finish(b, new Vector3(-.7f, 0f, -.3f), new Vector3(.7f, 1.7f, .3f));
        }

        // ── paths ──
        foreach (var (a, b2, w) in LinPaths)
        {
            var d = (b2 - a).normalized; var n = new Vector2(-d.y, d.x) * (w * .5f);
            Ground(g, "步道", linPaving, LinPathY, a - n, b2 - n, b2 + n, a + n);
            Ground(g, "步道", linPaving, LinPathY, Ring(b2, w * .5f, 12));
        }

        // ── square wooden tree benches ──
        foreach (var c in LinTreeBenches)
        {
            var mb = new MB();
            const float o = 1.25f, t = .42f;
            for (int k = 0; k < 4; k++)
            {
                mb.Push(Matrix4x4.TRS(new Vector3(c.x, 0f, c.y), Quaternion.Euler(0f, 90f * k, 0f), Vector3.one));
                mb.Box(seatWood, -o, .4f, o - t, o - t, .5f, o);
                foreach (float lx in new[] { -o + .1f, 0f, o - t - .1f })
                    mb.Box(concrete, lx - .12f, .03f, o - t + .06f, lx + .12f, .4f, o - .06f);
                mb.Pop();
            }
            mb.Box(parkSoil, c.x - o + t, .03f, c.y - o + t, c.x + o - t, .08f, c.y + o - t);
            var go = Solid(g, "樹木座椅", mb, false);
            var bc = go.AddComponent<BoxCollider>();
            bc.center = new Vector3(c.x, .25f, c.y); bc.size = new Vector3(2 * o, .5f, 2 * o);
            if (treePf) Place(treePf, g, new Vector3(c.x, .03f, c.y), R(0f, 360f), R(.9f, 1.1f));
        }

        // ── mushroom lamps and stone benches ──
        {
            var mb = new MB();
            foreach (var p in new Vector2[] { new(-22.2f, -90f), new(-22.2f, -108f), new(-38f, -98.6f), new(-58f, -100.4f), new(-76f, -101.9f), new(-52.2f, -120f), new(-33f, -108.4f) })
            {
                mb.Box(parkLampGreen, p.x - .07f, .03f, p.y - .07f, p.x + .07f, 3.4f, p.y + .07f);
                mb.Box(parkLampGreen, p.x - .12f, .03f, p.y - .12f, p.x + .12f, .5f, p.y + .12f);
                const int sg = 12;
                for (int i = 0; i < sg; i++)
                {
                    float a0 = Mathf.PI * 2f * i / sg, a1 = Mathf.PI * 2f * (i + 1) / sg;
                    Vector3 P(float a, float r, float y) => new(p.x + Mathf.Cos(a) * r, y, p.y + Mathf.Sin(a) * r);
                    mb.TriFacing(parkLampGreen, new(p.x, 3.8f, p.y), P(a0, .55f, 3.35f), P(a1, .55f, 3.35f), Vector3.up);
                    mb.TriFacing(signWhite, new(p.x, 3.33f, p.y), P(a0, .5f, 3.33f), P(a1, .5f, 3.33f), Vector3.down);
                }
            }
            Solid(g, "公園路燈", mb, false);
        }
        if (benchPf)
            foreach (var (x, z, yaw) in new[] { (-44f, -97.2f, 71f), (-63f, -100.6f, 83f), (-44f, -112.6f, 0f), (-47.6f, -122f, 90f) })
                Place(benchPf, g, new Vector3(x, LinPathY, z), yaw, 1f);

        BuildPlayground(g, LinPlay);
    }

    // a small playground: a tower with a domed roof, a red slide, yellow stairs, a lower deck and a spring rider
    static void BuildPlayground(Transform g, Vector2 c)
    {
        var mb = new MB();
        mb.Push(Matrix4x4.Translate(new Vector3(c.x, .03f, c.y)));
        const float h = 1.3f, s = 1.1f, top = 2.75f;
        mb.Box(playOrange, -s, h - .1f, -s, s, h, s);                                       // deck
        foreach (var (x, z) in new[] { (-s, -s), (s, -s), (s, s), (-s, s) })
            mb.Box(playBlue, x - .07f, 0f, z - .07f, x + .07f, top, z + .07f);                // posts
        mb.Box(playOrange, -s, h + .1f, s - .04f, s, h + .9f, s);                           // panels: north orange, west green
        mb.Box(playGreen, -s, h + .1f, -s, -s + .04f, h + .9f, s);
        mb.Box(playOrange, s - .04f, h + .1f, -s, s, h + .9f, -.2f);                        // east: half panel beside the stairs
        // domed roof: eight segments, green and terracotta, on a rim
        mb.Box(playBlue, -s - .1f, top, -s - .1f, s + .1f, top + .12f, s + .1f);
        const int sg = 8;
        for (int i = 0; i < sg; i++)
        {
            float a0 = Mathf.PI * 2f * i / sg + Mathf.PI / 8f, a1 = Mathf.PI * 2f * (i + 1) / sg + Mathf.PI / 8f;
            Vector3 P(float a, float r, float y) => new(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
            var m = i % 2 == 0 ? playGreen : playTerracotta;
            mb.QuadFacing(m, P(a0, 1.7f, top + .12f), P(a0, 1.05f, top + .75f), P(a1, 1.05f, top + .75f), P(a1, 1.7f, top + .12f), P((a0 + a1) * .5f, 1f, .6f));
            mb.TriFacing(m, P(a0, 1.05f, top + .75f), new(0f, top + 1.15f, 0f), P(a1, 1.05f, top + .75f), P((a0 + a1) * .5f, 1f, 1.2f));
            mb.TriFacing(playBlue, P(a0, 1.7f, top + .11f), P(a1, 1.7f, top + .11f), new(0f, top + .11f, 0f), Vector3.down);
        }
        mb.Box(brownTrim, -.12f, top + 1.1f, -.12f, .12f, top + 1.45f, .12f);                 // finial
        // red slide down to the south
        {
            float w = .55f; Vector3 a = new(-w, h, -s), b = new(w, h, -s), cc = new(w, .25f, -s - 3.2f), d = new(-w, .25f, -s - 3.2f);
            mb.QuadFacing(playRed, a, b, cc, d, Vector3.up + Vector3.back * .3f);
            mb.QuadFacing(playRed, a, b, cc, d, Vector3.down);
            foreach (float x in new[] { -w, w })
                mb.QuadFacing(playRed, new(x, h, -s), new(x, h + .35f, -s), new(x, .6f, -s - 3.2f), new(x, .25f, -s - 3.2f), new Vector3(x, 0f, 0f));
            mb.Box(playRed, -w, 0f, -s - 3.4f, w, .25f, -s - 3f);
        }
        // yellow stairs up from the east (the Shennong Rd side)
        for (int k = 0; k < 5; k++)
        {
            float x0 = s + .45f * (4 - k), y = h * (k + 1) / 5f;
            mb.Box(darkTile, x0, y - .06f, -.05f, x0 + .45f, y, .95f);
        }
        foreach (float z in new[] { -.05f, .95f })
        {
            mb.Push(Matrix4x4.TRS(new Vector3(s + 2.25f, .45f, z), Quaternion.Euler(0f, 0f, -Mathf.Atan2(h, 2.25f) * Mathf.Rad2Deg), Vector3.one));
            mb.Box(playYellow, -2.6f, .7f, -.04f, .1f, .78f, .04f);
            mb.Box(playYellow, -2.6f, 0f, -.04f, -2.55f, .78f, .04f);
            mb.Pop();
        }
        // a lower deck to the west with a green panel
        mb.Box(playGreen, -s - 1.8f, .7f, -.6f, -s, .8f, 1.2f);
        foreach (var (x, z) in new[] { (-s - 1.8f, -.6f), (-s - 1.8f, 1.2f) })
            mb.Box(playBlue, x - .06f, 0f, z - .06f, x + .06f, 1.9f, z + .06f);
        mb.Box(playGreen, -s - 1.8f, .9f, 1.16f, -s, 1.6f, 1.2f);
        mb.Box(playOrange, -s - 1.84f, .9f, -.6f, -s - 1.8f, 1.6f, 1.2f);
        mb.Pop();
        // spring rider
        var sp = new Vector3(c.x - 6f, .03f, c.y - 2f);
        mb.Box(darkTile, sp.x - .3f, sp.y, sp.z - .3f, sp.x + .3f, sp.y + .05f, sp.z + .3f);
        mb.Box(steel, sp.x - .08f, sp.y + .05f, sp.z - .08f, sp.x + .08f, sp.y + .45f, sp.z + .08f);
        mb.Box(playBlue, sp.x - .2f, sp.y + .45f, sp.z - .45f, sp.x + .2f, sp.y + .8f, sp.z + .45f);
        mb.Box(playBlue, sp.x - .15f, sp.y + .8f, sp.z + .25f, sp.x + .15f, sp.y + 1.15f, sp.z + .45f);
        var go = Solid(g, "兒童遊戲場", mb, false);
        var bc = go.AddComponent<BoxCollider>();
        bc.center = new Vector3(c.x - .9f, 2f, c.y - 1f); bc.size = new Vector3(5.5f, 4f, 6f);
    }
}
