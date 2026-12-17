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

// ShennongShopsBuilder, part: W1 (7-ELEVEN), W2, W4 (廣場公園, car park, trees). Moved unchanged from ShennongShopsBuilder.cs.
public static partial class ShennongShopsBuilder
{
    // ───────────────────────── W1: west, B (Park Rd North) → origin ─────────────────────────
    // The row stands one block south of the soy-milk row (across the origin's side street from it). The block B → origin
    // is only 60 m long, so the shop widths from the photos are scaled by ~0.85 to fit between the two side streets.

    static void BuildWestBToOrigin(Transform g)
    {
        const int W = -1;
        Forecourt(g, W, -60.4f, -7.6f, 40f);
        BuildSevenEleven(g);
        Row(g, "地中海美食", W, 22f, -44.5f, 9f, 3.8f, Roof.Lean, roofBlue, wallWhite,
            new Seg { W = 6.8f, Front = Front.Open, Wall = wallWhite, Sign = "地中海美食", SignMat = signWhite, SignCol = C(0x2A8A5E), Plants = 7,
                      Awning = Awn.Flat, AwnA = awnBlue, AwnDepth = 2.6f });
        // north end, after the photos of 2026-12-06 (from the east side of Shennong Rd): 晨間廚房 in its blue building,
        // 鮮茶道, a pasta shop, TEAS原味 and 丫米簡速餐 on the origin corner
        Row(g, "晨間廚房", W, 21f, -37.7f, 10f, 4.2f, Roof.Flat, null, blueWall,
            new Seg { W = 6.8f, Front = Front.Glass, Wall = blueWall, Sign = "晨間廚房 LaMorning", SignMat = signBlue, SignCol = Color.white,
                      Vertical = "早午餐", VertMat = signYellow, VertCol = C(0x1D4FA0) });
        Row(g, "鮮茶道", W, 21f, -30.9f, 9f, 3.9f, Roof.Flat, null, wallCream,
            new Seg { W = 5.1f, Front = Front.Open, Wall = wallCream, Sign = "鮮茶道", SignMat = signWhite, SignCol = C(0x222222), RoofSign = true, RoofSignH = 1.4f,
                      Awning = Awn.Flat, AwnA = awnBlack, AwnDepth = 1.6f });
        Row(g, "義大利麵", W, 21f, -25.8f, 9f, 3.8f, Roof.Flat, null, wallWhite,
            new Seg { W = 4.2f, Front = Front.Glass, Wall = wallWhite, Sign = "V pasta 義大利麵", SignMat = signWhite, SignCol = C(0x333333), RoofSign = true, RoofSignH = 1.1f,
                      Awning = Awn.Striped, AwnA = awnWhite, AwnB = slateGrey, AwnDepth = 1.2f });
        Row(g, "TEAS原味", W, 21f, -21.6f, 9f, 3.9f, Roof.Flat, null, wallWhite,
            new Seg { W = 6.8f, Front = Front.Open, Wall = wallWhite, Sign = "TEAS原味", SignMat = signMint, SignCol = Color.white, RoofSign = true, RoofSignH = 1.3f,
                      Awning = Awn.Striped, AwnA = awnWhite, AwnB = slateGrey, AwnDepth = 2f, Plants = 1,
                      Vertical = "原味", VertMat = signMint, VertCol = Color.white });
        Row(g, "丫米簡速餐", W, 21f, -14.8f, 9f, 4.1f, Roof.Flat, null, wallWhite,
            new Seg { W = 6.5f, Front = Front.Shutter, Wall = wallWhite, Sign = "丫米  簡速餐", SignMat = signDarkTeal, SignCol = Color.white, RoofSign = true, RoofSignH = 1.3f });
    }

    // B corner: 7-ELEVEN on 神農路, apartment entry and 蝦皮店到店 behind it on 公園路北.
    // Local frame (NewBuilding, west side): x along the street, 0 = the corner on the B side street (south), L = north end;
    // z into the building, front at z = 0. Draws no random numbers.
    const string SevenElevenName = "7-ELEVEN大樓";

    // The 7-ELEVEN mark, h tall, centred on the origin of frame f in its z = 0 plane, facing -z.
    static void SevenMark(Bld b, Matrix4x4 f, float h)
    {
        var mb = b.Mb;
        mb.Push(f);
        const float z = -.006f;
        // the 7: an orange bar, a slanted stem (orange above the lettering, red below)
        mb.Quad(s711Orange, new(-.38f * h, .3f * h, z), new(-.38f * h, .5f * h, z), new(.38f * h, .5f * h, z), new(.38f * h, .3f * h, z));
        float XR(float y) => (.38f - (.3f - y) / .8f * .5f) * h;
        void Stem(Material m, float ya, float yb) =>
            mb.Quad(m, new(XR(ya) - .26f * h, ya * h, z), new(XR(yb) - .26f * h, yb * h, z), new(XR(yb), yb * h, z), new(XR(ya), ya * h, z));
        Stem(s711Orange, .1f, .3f);
        Stem(s711Red, -.5f, -.14f);
        mb.Pop();
        Text(b, "ELEVEn", new Vector3(0f, -.02f * h, -.012f), new Vector2(.95f * h, .22f * h), C(0x00805E), f);
    }

    static Bld BuildSevenEleven(Transform parent)
    {
        var b = NewBuilding(parent, SevenElevenName, -1, 18f, -59.7f, -44.5f, 22f);
        var mb = b.Mb;
        float L = b.L, D = b.D;
        const int floors = 5; // shop + four full residential floors, with a separate attic
        const float baseH = .45f, glassTop = 3.45f, bandB = 3.6f, bandT = 4.55f, g = 5f, fh = 3f;
        float top = g + (floors - 1) * fh, f0 = Walk + baseH;
        const float door0 = 9.8f, door1 = 12.4f;          // the door; a glass panel follows up to 13.9

        // ── plinth, entrance steps with yellow nosings ──
        mb.Box(lightGranite, 0f, 0f, 0f, L, f0, D);
        for (int i = 0; i < 3; i++)
        {
            float y = Walk + baseH * (i + 1) / 3f, z0 = -1.2f + i * .4f;
            mb.Box(lightGranite, door0 - .3f, 0f, z0, L, y, 0f);
            mb.Box(signYellow, door0 - .3f, y - .004f, z0 - .004f, L, y + .006f, z0 + .07f);
        }

        // ── ground floor ──
        void Frosted(float x0, float x1, int panels, bool decal)
        {
            mb.Quad(frosted, new(x0, f0, .15f), new(x0, glassTop, .15f), new(x1, glassTop, .15f), new(x1, f0, .15f));
            for (int i = 0; i <= panels; i++)
            {
                float mx = Mathf.Lerp(x0, x1, (float)i / panels);
                mb.Box(railing, mx - .05f, f0, .08f, mx + .05f, glassTop, .15f);
            }
            mb.Box(railing, x0, f0, .08f, x1, f0 + .08f, .15f);
            mb.Box(railing, x0, glassTop - .08f, .08f, x1, glassTop, .15f);
            if (!decal) return;
            // white line drawing of cups and buildings along the bottom of the glass, "Take a break" under it
            const float lw = .03f, zd = .145f;
            void H(float ax, float bx, float y) => mb.Quad(signWhite, new(ax, y - lw, zd), new(ax, y + lw, zd), new(bx, y + lw, zd), new(bx, y - lw, zd));
            void V(float x, float ay, float by) => mb.Quad(signWhite, new(x - lw, ay, zd), new(x - lw, by, zd), new(x + lw, by, zd), new(x + lw, ay, zd));
            float baseY = f0 + .55f;
            H(x0 + .1f, x1 - .1f, baseY);
            float[] hs = { .25f, .45f, .15f, .6f, .35f, .2f, .5f, .3f, .4f, .15f, .55f, .3f };
            float prev = 0f;
            int k = 0;
            for (float x = x0 + .25f; x + .45f <= x1 - .2f; x += .45f, k++)
            {
                float hh = hs[k % hs.Length];
                V(x, baseY + Mathf.Min(prev, hh), baseY + Mathf.Max(prev, hh));
                H(x, x + .45f, baseY + hh);
                prev = hh;
            }
            int n = panels / 2;
            for (int i = 0; i < n; i++)
            {
                float cx = Mathf.Lerp(x0, x1, (i * 2 + 1f) / (n * 2));
                Text(b, "Take a break", new Vector3(cx, f0 + .3f, .14f), new Vector2(1.4f, .16f), Color.white);
            }
        }
        mb.Box(lightGranite, 0f, f0, -.06f, 1.3f, bandB, .3f);                          // corner pier with a notice case
        mb.Box(signWhite, .25f, f0 + .7f, -.08f, 1.05f, f0 + 2.2f, -.06f);
        Frosted(1.3f, 8.9f, 4, true);
        mb.Box(lightGranite, 1.3f, glassTop, 0f, 8.9f, bandB, .3f);
        mb.Box(lightGranite, 8.9f, f0, -.06f, door0, bandB, .3f);
        mb.Box(signWhite, 9.05f, f0 + .7f, -.08f, 9.65f, f0 + 2.2f, -.06f);
        GlassFront(mb, door0, door1, f0, 3.3f, .25f, 1.3f, storeGlass);
        GlassFront(mb, door1, 13.9f, f0, 3.3f, .25f, 1.5f, storeGlass);
        mb.Box(signNavy, door1 + .1f, f0 + .1f, .17f, 13.8f, f0 + 1.1f, .19f);       // coffee poster behind the glass
        Text(b, "CITY PRIMA", new Vector3((door1 + 13.8f) * .5f, f0 + .78f, .165f), new Vector2(1.2f, .2f), C(0xF2C230));
        Text(b, "精品咖啡", new Vector3((door1 + 13.8f) * .5f, f0 + .45f, .165f), new Vector2(1f, .22f), Color.white);
        mb.Box(lightGranite, door0, 3.3f, 0f, 13.9f, bandB, .3f);
        mb.Box(lightGranite, 13.9f, f0, -.06f, L, bandB, .3f);
        mb.Box(railing, door0 - .8f, 3.38f, -1.3f, L + .2f, 3.48f, 0f);              // thin canopy over the door
        mb.Box(steel, door0 - .8f, 3.34f, -1.32f, L + .2f, 3.38f, -1.25f);
        mb.Box(lightGranite, 0f, f0, D - .3f, L, g, D);                               // back wall
        mb.Box(lightGranite, L - .3f, f0, 0f, L, g, D);                               // north end
        // The long face on 公園路北, left to right from across the road.
        SevenSide(b, f0, g);

        // ── fascia: white, orange / green / red stripes, the mark on a raised panel in the middle; grey cap ──
        const float fx0 = -.05f, logo0 = 7.4f, logo1 = 9.2f, fz = -.3f;
        float fx1 = L - .5f;
        mb.Box(signWhite, fx0, bandB, fz, fx1, bandT, 0f);
        mb.Box(railing, fx0 - .02f, bandT, fz - .05f, fx1, bandT + .06f, 0f);
        var stripes = new[] { (s711Red, .13f, .24f), (s711Green, .34f, .54f), (s711Orange, .64f, .75f) };
        foreach (var (m, s0, s1) in stripes)
        {
            foreach (var (x0, x1) in new[] { (fx0, logo0), (logo1, fx1) })
                mb.Quad(m, new(x0, bandB + s0, fz - .006f), new(x0, bandB + s1, fz - .006f), new(x1, bandB + s1, fz - .006f), new(x1, bandB + s0, fz - .006f));
            mb.QuadFacing(m, new(fx0 - .006f, bandB + s0, fz), new(fx0 - .006f, bandB + s1, fz), new(fx0 - .006f, bandB + s1, 0f), new(fx0 - .006f, bandB + s0, 0f), Vector3.left);
        }
        foreach (float sx in new[] { 2.4f, 4.9f, 11.2f, 13.1f })                       // panel joints
            mb.Quad(trim, new(sx - .015f, bandB, fz - .008f), new(sx - .015f, bandT, fz - .008f), new(sx + .015f, bandT, fz - .008f), new(sx + .015f, bandB, fz - .008f));
        mb.Box(signWhite, logo0, bandB + .02f, fz - .08f, logo1, bandT - .02f, fz);
        SevenMark(b, Matrix4x4.Translate(new Vector3((logo0 + logo1) * .5f, (bandB + bandT) * .5f, fz - .08f)), .8f);

        // ── upper floors ──
        mb.Box(lightGranite, 0f, g, 0f, L, top, D);
        var panels = new[] { panelGreen, panelPink, panelSky, panelMint, panelPink, panelGreen, panelMint, panelSky };
        foreach (float m0 in new[] { .9f, 8.4f })                                       // the two modules, 6.1 m wide
        {
            mb.Box(slateGrey, m0, g - .28f, -.08f, m0 + 6.1f, g + .02f, 0f);
            var bays = new (char t, float x0, float x1)[]
            {
                ('W', 0f, 1.7f), ('P', 1.7f, 1.9f), ('B', 1.9f, 2.9f), ('F', 2.9f, 3.6f), ('B', 3.6f, 4.6f), ('P', 4.6f, 4.8f), ('W', 4.8f, 6.1f),
            };
            int bi = m0 > 1f ? 2 : 0;
            foreach (var (t, a0, a1) in bays)
            {
                float x0 = m0 + a0, x1 = m0 + a1;
                switch (t)
                {
                    case 'P':
                        mb.Box(slateGrey, x0, g - .28f, -.12f, x1, top + .6f, 0f);
                        break;
                    case 'F':
                        for (int i = 0; i < 4; i++) { float fx = x0 + .06f + i * .17f; mb.Box(slateGrey, fx, g - .28f, -.5f, fx + .08f, top + .6f, 0f); }
                        break;
                    case 'W':
                        mb.Box(stoneVeneer, x0, g + .02f, -.06f, x1, top, 0f);
                        for (float gy = g + .27f; gy < top; gy += .25f)
                            mb.Quad(stone, new(x0, gy, -.062f), new(x0, gy + .02f, -.062f), new(x1, gy + .02f, -.062f), new(x1, gy, -.062f));
                        for (int fl = 1; fl < floors; fl++)
                        {
                            float y = g + (fl - 1) * fh, ww = Mathf.Min(x1 - x0 - .3f, 1.5f);
                            mb.Push(Matrix4x4.Translate(new Vector3(0f, 0f, -.06f)));
                            Window(mb, x0 + (x1 - x0 - ww) * .5f, y + .85f, ww, 1.55f, 2, railing, true, false, winTeal);
                            mb.Pop();
                        }
                        break;
                    default:                                                           // recessed balcony
                        bi++;
                        for (int fl = 1; fl < floors; fl++)
                        {
                            float y = g + (fl - 1) * fh;
                            mb.Quad(concrete, new(x0, y, -.005f), new(x0, y + fh, -.005f), new(x1, y + fh, -.005f), new(x1, y, -.005f));
                            mb.Quad(glass, new(x0 + .1f, y + .1f, -.01f), new(x0 + .1f, y + 2.3f, -.01f), new(x1 - .1f, y + 2.3f, -.01f), new(x1 - .1f, y + .1f, -.01f));
                            if ((fl + bi) % 3 != 0) mb.Box(railing, x0 + .1f, y + fh - .85f, -.35f, x0 + .85f, y + fh - .3f, -.05f);   // air conditioner
                            if (fl == 1) continue;                                     // the first floor's balcony is open in the photo
                            mb.Box(lightGranite, x0, y - .08f, -.45f, x1, y + .04f, 0f);                                         // slab edge
                            mb.Box(panels[(fl * 3 + bi) % panels.Length], x0 + .03f, y - .8f, -.46f, x1 - .03f, y - .1f, -.42f); // coloured glass
                            mb.Box(winTeal, x0 + .03f, y + .06f, -.44f, x1 - .03f, y + .95f, -.41f);                              // glass railing
                            mb.Box(railing, x0, y + .95f, -.45f, x1, y + 1f, -.4f);
                        }
                        break;
                }
            }
        }
        // The ridge runs into the block from the centre of the 公園路北 elevation.
        SevenGable(b, g, fh, top);
        // north end (above the next shop) and back: plain windows
        foreach (int face in new[] { 2, 3 })
        {
            float w = FaceWidth(face, L, D);
            int n = Mathf.Max(1, Mathf.RoundToInt(w / 3.4f));
            float bw = w / n;
            mb.Push(Face(face, L, D));
            for (int fl = 1; fl < floors; fl++)
                for (int i = 0; i < n; i++) Window(mb, i * bw + (bw - 1.4f) * .5f, g + (fl - 1) * fh + .85f, 1.4f, 1.5f, 2, railing, true, false, winTeal);
            mb.Pop();
        }

        // Upright blades at two heights, readable from both intersecting streets.
        void Blade(Matrix4x4 face, float x, float y, float z, float size)
        {
            float half = size*.5f;
            mb.Push(face);
            foreach(float h in new[]{ y-size*.32f, y+size*.32f })
                mb.Box(steel,x-.052f,h-.05f,z+half,x+.052f,h+.05f,0);
            mb.Box(s711Green,x-.14f,y-half,z-half,x+.14f,y+half,z+half);
            mb.Box(signWhite,x-.15f,y-half+.09f,z-half+.09f,x+.15f,y+half-.09f,z+half-.09f);
            mb.Pop();
            foreach(int dir in new[]{-1,1})
                SevenMark(b,face*Matrix4x4.TRS(new(x+dir*.151f,y,z),Quaternion.Euler(0,-90*dir,0),Vector3.one),size*.71f);
        }
        Blade(Face(1,L,D),D-.65f,6.1f,-1.62f,1.24f);
        Blade(Matrix4x4.identity,.68f,8.65f,-1.96f,1.92f);
        Finish(b, Vector3.zero, new Vector3(L, top, D));
        var steps = b.Go.AddComponent<BoxCollider>();
        steps.center = new Vector3((door0 - .3f + L) * .5f, f0 * .5f, -.6f);
        steps.size = new Vector3(L - door0 + .3f, f0, 1.2f);
        var sideSteps = b.Go.AddComponent<BoxCollider>();
        sideSteps.center = new(-.32f, Walk+.15f, D-5.4f);
        sideSteps.size = new(.64f, .30f, 8.6f);
        return b;
    }

    // 公園路北. All glazing is recessed behind the piers. The small projecting
    // sign has a separate face for each direction of approach.
    static void SevenSide(Bld b, float floor, float ceiling)
    {
        var mb = b.Mb;
        var side = Face(1,b.L,b.D);
        mb.Push(side);
        mb.Box(lightGranite,0,3.56f,0,b.D,ceiling,.35f);
        // Two shallow treads contained within the 70 cm paved apron.
        mb.Box(granite,1.1f,Walk,-.64f,9.7f,Walk+.15f,0);
        mb.Box(lightGranite,1.1f,Walk+.15f,-.32f,9.7f,Walk+.30f,0);
        foreach (var (left,right) in new[] { (0f,1.3f),(6.8f,7.24f),(9.5f,9.88f),(12.6f,13f),(17.4f,18.7f),(21.36f,22f) })
            mb.Box(lightGranite,left,floor,-.06f,right,3.56f,.4f);
        // 蝦皮店到店, glazed doors with a waist stripe, orange lower panels and overhead lights.
        GlassFront(mb,1.3f,6.8f,floor,3.56f,.18f,1.35f,frosted);
        mb.Box(signVermilion,1.34f,1.52f,.102f,6.76f,1.59f,.118f);
        for (int i=0;i<4;i++)
        {
            float x=1.38f+1.375f*i;
            mb.Box(signVermilion,x,.79f,.15f,x+1.2f,1.08f,.17f);
            mb.Box(signWhite,x+.17f,.89f,.14f,x+1.03f,.94f,.15f);
        }
        foreach (float x in new[]{3.94f,4.16f})
            mb.Box(steel,x-.023f,1.25f,.02f,x+.023f,1.93f,.12f);

        void Bag(Matrix4x4 frame, float x, float y, float z, float scale)
        {
            mb.Push(frame*Matrix4x4.TRS(new Vector3(x,y,z),Quaternion.identity,Vector3.one*scale));
            mb.Box(signWhite,-.34f,-.35f,-.01f,.34f,.18f,0);
            mb.ArchRing(signWhite,0,.18f,.17f,.04f,-.01f,.015f);
            mb.Pop();
        }
        mb.Box(steel,1.17f,3.39f,-.32f,6.93f,4.48f,0);
        mb.Box(signVermilion,1.21f,3.43f,-.35f,6.89f,4.44f,-.31f);
        Bag(Matrix4x4.identity,2.15f,3.94f,-.36f,.93f);
        Text(b,"蝦皮店到店",new(4.25f,3.94f,-.37f),new(3.64f,.91f),Color.white,side);
        foreach (float x in new[]{1.85f,4.04f,6.15f})
        {
            mb.Box(steel,x-.03f,4.51f,-.68f,x+.03f,4.56f,0);
            mb.Box(signWhite,x-.18f,4.43f,-.73f,x+.18f,4.53f,-.55f);
        }
        foreach (float y in new[]{4.28f,5.26f})
            mb.Box(steel,6.54f,y,-.85f,6.62f,y+.07f,0);
        mb.Box(steel,6.43f,4.07f,-1.92f,6.73f,5.56f,-.65f);
        foreach (int dir in new[]{-1,1})
        {
            var frame=Matrix4x4.TRS(new(6.58f+dir*.16f,4.815f,-1.285f),Quaternion.Euler(0,-90*dir,0),Vector3.one);
            mb.Push(frame);
            mb.Box(signVermilion,-.59f,-.7f,-.02f,.59f,.7f,0);
            mb.Pop();
            Bag(frame,-.36f,.21f,-.032f,.49f);
            Text(b,"蝦皮",new(.19f,.22f,-.04f),new(.69f,.52f),Color.white,side*frame);
            Text(b,"店到店",new(0,-.22f,-.04f),new(1.08f,.54f),Color.white,side*frame);
        }

        // Apartment entry, bronze double doors, transom, canopy and mail slots.
        mb.Box(steel,7.24f,floor,.14f,9.5f,3.56f,.32f);
        foreach (float x in new[]{7.36f,8.39f})
        {
            mb.Box(brownTrim,x,floor,.08f,x+.98f,3.46f,.14f);
            mb.Box(interior,x+.085f,.92f,.05f,x+.895f,3.25f,.08f);
            for (int i=0;i<6;i++)
                mb.Box(signYellow,x+.13f+i*.14f,1f,.034f,x+.15f+i*.14f,3.17f,.05f);
            mb.Box(wood,x+.06f,2.68f,.02f,x+.92f,2.77f,.07f);
        }
        mb.Box(steel,7,3.52f,-.85f,9.75f,3.62f,.02f);
        for (int i=0;i<5;i++) mb.Box(steel,6.87f,1.16f+.14f*i,-.1f,7.17f,1.27f+.14f*i,-.06f);
        GlassFront(mb,9.88f,12.6f,floor,3.56f,.16f,1.35f,storeGlass);
        GlassFront(mb,13f,17.4f,floor,3.56f,.16f,1.47f,storeGlass);
        GlassFront(mb,18.7f,21.36f,floor,3.56f,.16f,1.33f,frosted);
        mb.Box(granite,9.88f,floor,.03f,21.36f,.89f,.13f);
        for (float x=10.05f;x<21.32f;x+=.35f)
            if (x<17.4f || x>18.7f) mb.Box(steel,x,1.58f,.06f,x+.055f,1.63f,.09f);
        mb.Box(signWhite,17.44f,.9f,-.08f,18.66f,3.5f,-.06f);
        Text(b,"CITY PRIMA",new(18.05f,2.92f,-.1f),new(1.11f,.26f),C(0x292622),side);
        Text(b,"精品咖啡",new(18.05f,2.63f,-.1f),new(1.02f,.35f),C(0x292622),side);
        mb.Box(panelGreen,17.45f,.9f,-.09f,18.65f,1.83f,-.08f);
        foreach(float x in new[]{10.1f,12.8f,17.48f,18.58f,21.65f})
            mb.Box(steel,x-.095f,3.66f,-.19f,x+.095f,3.8f,0);
        mb.Pop();
    }

    static void SevenGable(Bld b, float baseY, float storey, float top)
    {
        var mb=b.Mb;
        float width=b.D, mid=width/2, depth=b.L;
        mb.Push(Face(1,b.L,b.D));
        // Stone spandrels between paired window bays and deep fins.
        for (int i=0;i<7;i++)
        {
            float x=.65f+i*2.45f;
            if(i!=2 && i!=5)
            {
                mb.Box(stoneVeneer,x,baseY,-.08f,x+2.13f,top,0);
                for (int j=0;j<4;j++)
                {
                    float y=baseY+j*storey;
                    mb.Push(Matrix4x4.Translate(new Vector3(0,0,-.08f)));
                    Window(mb,x+.13f,y+.66f,1.87f,1.65f,2,trim,false,false,(i+j*3)%6==0 ? storeGlass : glass);
                    mb.Pop();
                    for(int k=0;k<4;k++) mb.Box(granite,x,y+.04f+k*.13f,-.1f,x+2.13f,y+.074f+k*.13f,-.08f);
                }
                continue;
            }
            mb.Box(slateGrey,x-.1f,baseY,-.22f,x+2.24f,top,-.11f);
            for(int j=0;j<4;j++)
            {
                float y=baseY+j*storey;
                mb.Box(glass,x,y+.24f,-.24f,x+2.12f,y+storey-.06f,-.22f);
                mb.Box(teal,x,y+.24f,-.26f,x+2.12f,y+.96f,-.24f);
            }
            foreach(float dx in new[]{-.13f,.82f,1.06f,1.3f,2.12f})
                mb.Box(steel,x+dx,baseY,-.51f,x+dx+.1f,top,0);
        }
        mb.Box(slateGrey,.44f,baseY-.2f,-.32f,17.6f,baseY,.01f);
        mb.Box(slateGrey,17.96f,baseY,-.24f,18.87f,top,0);
        for(int i=0;i<8;i++) mb.Box(steel,18.03f+i*.1f,baseY+.18f,-.29f,18.07f+i*.1f,top-.08f,-.24f);
        for(int j=0;j<4;j++)
            Window(mb,19.35f,baseY+.67f+j*storey,2.19f,1.58f,2,trim,false,false,glass);

        float eave=top+1.53f, ridge=eave+2.93f;
        mb.Box(lightGranite,0,top,0,width,eave,depth);
        mb.Box(slateGrey,0,top,-.18f,width,top+.15f,0);
        for(int i=0;i<7;i++)
            Window(mb,2.2f+i*2.54f,top+.47f,i%2==0 ? 1.14f : 1.94f,i%2==0 ? .73f : 1.26f,2,trim,false,false,glass);
        foreach(float z in new[]{0f,depth})
            mb.TriFacing(lightGranite,new(0,eave,z),new(mid,ridge,z),new(width,eave,z),z==0 ? Vector3.back : Vector3.forward);
        foreach(float edge in new[]{0f,width})
        {
            var outer=new Vector3(edge,eave,0);
            var peak=new Vector3(mid,ridge,0);
            var back=Vector3.forward*depth;
            var lip=Vector3.up*.18f;
            mb.QuadFacing(trim,outer,peak,peak+lip,outer+lip,Vector3.back);
            mb.QuadFacing(roofGrey,outer+lip,peak+lip,peak+lip+back,outer+lip+back,Vector3.up);
            mb.QuadFacing(trim,outer+back,peak+back,peak+lip+back,outer+lip+back,Vector3.forward);
            mb.QuadFacing(trim,outer,outer+lip,outer+lip+back,outer+back,edge==0 ? Vector3.left : Vector3.right);
        }
        mb.Pop();
    }

    // ───────────────────────── W2: west, origin → gate junction ─────────────────────────
    // Street view, going south: out of the roundabout, across Daxue Rd → the big plaza (W4) → over the gate junction's
    // crosswalk → a small park → the soy-milk shop at the north end of this row.
    // The row was first laid out one block further north (gate junction → Daxue Rd); Dz moves it here unchanged.

    static void BuildWestOriginToGate(Transform g)
    {
        const int W = -1;
        const float Dz = -85.9f;
        Forecourt(g, W, 93.8f + Dz, 143.2f + Dz, 32f);
        // one long shed with a grey corrugated roof; every unit has its own awning or sign
        Row(g, "大學口小吃街", W, 21f, 94.2f + Dz, 9.5f, 4f, Roof.Gable, roofGrey, wallCream,
            new Seg { W = 6.3f, Front = Front.Open, Wall = wallCream, Awning = Awn.Flat, AwnA = awnGreen, AwnDepth = 2.2f, Sign = "花漾廚房", SignMat = signGreen, SignCol = Color.white },
            new Seg { W = 5.6f, Front = Front.HalfShutter, Wall = wallCream, Sign = "品味香", SignMat = signRed, SignCol = Color.white, Vertical = "水餃", VertMat = signWhite, VertCol = C(0xC8201B) },
            new Seg { W = 6.4f, Front = Front.Open, Wall = wallCream, Awning = Awn.Striped, AwnA = awnRed, AwnB = awnWhite, AwnDepth = 2f, Sign = "早安山丘", SignMat = signGreen, SignCol = Color.white },
            new Seg { W = 5.6f, Front = Front.Shutter, Wall = wallCream, Sign = "六妹の店", SignMat = signRed, SignCol = C(0xFFE9A0) },
            new Seg { W = 6.0f, Front = Front.Shutter, Wall = wallCream, Sign = "渝香園簡餐", SignMat = signRed, SignCol = C(0xFFE9A0), Awning = Awn.Flat, AwnA = awnWhite, AwnDepth = 1.2f },
            new Seg { W = 5.6f, Front = Front.Shutter, Wall = wallCream, Sign = "鴻昇數位輸出", SignMat = signGreen, SignCol = Color.white },
            new Seg { W = 5.0f, Front = Front.Open, Wall = wallCream, Sign = "豪豪吃早餐", SignMat = signYellow, SignCol = C(0xC8201B), Awning = Awn.Flat, AwnA = awnRed, AwnDepth = 1.4f },
            new Seg { W = 8.5f, Front = Front.Glass, Wall = wallWhite, Sign = "楊家豆漿", SignMat = signWhite, SignCol = C(0xC8201B), RoofSign = true, RoofSignH = 1.3f,
                      Vertical = "燒餅油條", VertMat = signWhite, VertCol = C(0xC8201B) });

        // the soy-milk shop's long white canopy over its forecourt, like on the photo
        var canopy = NewBuilding(g, "楊家豆漿_雨棚", W, 21f, 134.9f + Dz, 143f + Dz, 3.2f);
        canopy.Mb.Corrugated(awnWhite, new Vector3(-.2f, 3.25f, 0f), Vector3.right, canopy.L + .4f, new Vector3(0f, -.35f, -3.2f), 3.22f, Vector3.up, .2f, .03f, true);
        for (float px = .3f; px < canopy.L; px += 3.9f) canopy.Mb.Box(steel, px - .05f, Walk, -3.05f, px + .05f, 2.9f, -2.95f);
        canopy.Mb.Box(steel, -.2f, 2.85f, -3.1f, canopy.L + .2f, 2.95f, -2.95f);
        Finish(canopy, Vector3.zero, Vector3.zero);
        Object.DestroyImmediate(canopy.Go.GetComponent<BoxCollider>());

        // round sign on a lattice tower over 豪豪吃早餐 (seen from far down the road on the photos; the shop names in this
        // row and on this sign were changed on 2026/12/18 as asked: 金董小吃, 七妹, 晨光早餐, 紅記麵食, 綠蓬小吃, 蜀香園簡餐 before)
        var tower = NewBuilding(g, "豪豪吃早餐_圓招牌", W, 24f, 128f + Dz, 131f + Dz, 3f);
        var mb = tower.Mb;
        for (int i = 0; i < 4; i++)
        {
            float cx = i % 2 == 0 ? .3f : 1.3f, cz = i < 2 ? .3f : 1.3f;
            mb.Box(steel, cx - .05f, 3.4f, cz - .05f, cx + .05f, 9.5f, cz + .05f);
        }
        for (float y = 4f; y < 9.5f; y += .9f) { mb.Box(steel, .3f, y, .27f, 1.3f, y + .05f, .33f); mb.Box(steel, .3f, y, 1.27f, 1.3f, y + .05f, 1.33f); }
        mb.Push(Matrix4x4.TRS(new Vector3(.8f, 8.8f, .8f), Quaternion.identity, Vector3.one));
        int sg = 20;
        for (int i = 0; i < sg; i++)
        {
            float a0 = Mathf.PI * 2f * i / sg, a1 = Mathf.PI * 2f * (i + 1) / sg;
            Vector3 P(float a, float z) => new(Mathf.Cos(a) * 1.3f, Mathf.Sin(a) * 1.3f, z);
            mb.TriFacing(signRed, new(0f, 0f, -.2f), P(a0, -.2f), P(a1, -.2f), Vector3.back);
            mb.TriFacing(signRed, new(0f, 0f, .2f), P(a0, .2f), P(a1, .2f), Vector3.forward);
            mb.QuadFacing(signWhite, P(a0, -.2f), P(a0, .2f), P(a1, .2f), P(a1, -.2f), P((a0 + a1) * .5f, 0f));
        }
        mb.Pop();
        Text(tower, "豪豪吃", new Vector3(.8f, 9.15f, .58f), new Vector2(1.7f, .7f), Color.white);
        Text(tower, "早餐", new Vector3(.8f, 8.4f, .58f), new Vector2(1.5f, .6f), C(0xFFE9A0));
        Finish(tower, Vector3.zero, Vector3.zero);
        Object.DestroyImmediate(tower.Go.GetComponent<BoxCollider>());

        // small park between the soy-milk shop and the gate junction (trees, stone benches; on the street-view photos
        // it lies right next to the shop, with no road in between)
        var park = NewBuilding(g, "豆漿店旁小公園", W, WalkEdge, 143.2f + Dz, 69.4f, 18f);
        park.Mb.Box(concrete, 0f, 0f, 0f, park.L, Walk, park.D);
        Finish(park, Walk);
        if (treePf)
            foreach (var (tx, tz) in new[] { (-19.3f, 64.4f), (-29.3f, 64.4f), (-33f, 65.8f), (-21f, 67.5f), (-31f, 67.5f) })
                Place(treePf, g, new Vector3(tx, Walk, tz), R(0f, 360f), R(1f, 1.2f));
        if (benchPf)
        {
            Place(benchPf, g, new Vector3(-23.5f, Walk, 65.4f), 90f, 1f);
            Place(benchPf, g, new Vector3(-26.5f, Walk, 68f), 90f, 1f);
        }
    }

    static void BuildWestGatePlaza(Transform g)
    {
        // keep the random numbers the later groups draw the same as before this block was rebuilt (it used to draw 84)
        for (int i = 0; i < 84; i++) rng.NextDouble();
        var saved = rng;
        rng = new System.Random(2026120);
        try { BuildW4(g); }
        finally { rng = saved; }
    }

    static void LoadW4Materials()
    {
        parkLawn = Mat("Shop_ParkLawn", C(0x7A8A4C));
        parkSoil = Mat("Shop_ParkSoil", C(0x9C7F5E));
        plazaPaving = Mat("Shop_PlazaPaving", C(0xB79C8C), .15f);
        lotGravel = Mat("Shop_LotGravel", C(0xA79C88));
        hedge = Mat("Shop_Hedge", C(0x2F5427), .1f);
        lotAsphalt = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Asphalt.mat") ?? throw new Exception("找不到 Assets/Materials/Asphalt.mat");
        lineWhite = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/LineWhite.mat") ?? throw new Exception("找不到 Assets/Materials/LineWhite.mat");
        crossCurb = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Curb.mat") ?? throw new Exception("找不到 Assets/Materials/Curb.mat");
        // the same slabs as the cross street's sidewalks in CCU_Gate_Additions
        const string slabs = "Assets/CCU_Gate_Additions/EntranceRefit/Materials/Gray_Stone_Slabs.mat";
        crossSlabs = AssetDatabase.LoadAssetAtPath<Material>(slabs) ?? throw new Exception("找不到 " + slabs);
    }

    // Daxue Rd's south sidewalk, outer edge (kerb face through (0, 150), kerb .25 + sidewalk 4 m, see ShennongRoadBuilder)
    static float DaxueBack(float x)
    {
        float sin = Mathf.Sin(20f * Mathf.Deg2Rad), cos = Mathf.Cos(20f * Mathf.Deg2Rad);
        return 150f + (-4.25f - x * sin) / cos - .02f;
    }

    // one flat piece of ground as its own object (so the minimap can tell lawn from paving): a convex polygon in x–z,
    // from y 0 up to y1, with a mesh collider
    static Vector2 groundUVOffset;   // world-UV offset for Ground (see MB.WorldUV)

    static GameObject Ground(Transform g, string name, Material m, float y1, params Vector2[] poly)
    {
        var mb = new MB { WorldUV = true, UVOffset = groundUVOffset };
        Vector3 P(Vector2 p, float y) => new(p.x, y, p.y);
        for (int i = 1; i + 1 < poly.Length; i++) mb.TriFacing(m, P(poly[0], y1), P(poly[i], y1), P(poly[i + 1], y1), Vector3.up);
        var c = poly.Aggregate(Vector2.zero, (a, b) => a + b) / poly.Length;
        for (int i = 0; i < poly.Length; i++)
        {
            Vector2 a = poly[i], b = poly[(i + 1) % poly.Length], mid = (a + b) * .5f - c;
            mb.QuadFacing(m, P(a, 0f), P(a, y1), P(b, y1), P(b, 0f), new Vector3(mid.x, 0f, mid.y));
        }
        return Solid(g, name, mb);
    }

    static GameObject GroundRect(Transform g, string name, Material m, float x0, float x1, float z0, float z1, float y1 = Walk) =>
        Ground(g, name, m, y1, new Vector2(x0, z0), new Vector2(x1, z0), new Vector2(x1, z1), new Vector2(x0, z1));

    static GameObject Solid(Transform g, string name, MB mb, bool collider = true)
    {
        var go = new GameObject(name);
        go.transform.SetParent(g, false);
        var mesh = mb.ToMesh(name, out var mats);
        meshes.Add(mesh);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = mats;
        if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
        return go;
    }

    // a flat painted strip from a to b lying just on top of the ground
    static void Paint(MB mb, Material m, Vector2 a, Vector2 b, float w, float y = Walk + .006f)
    {
        var d = (b - a).normalized;
        var n = new Vector2(-d.y, d.x) * (w * .5f);
        Vector3 P(Vector2 p) => new(p.x, y, p.y);
        mb.QuadFacing(m, P(a - n), P(a + n), P(b + n), P(b - n), Vector3.up);
    }

    static void BuildW4(Transform g)
    {
        float nW = DaxueBack(W4West);

        // ── ground ──
        // plaza (NE corner): paving from z 120 up to Daxue Rd
        Ground(g, "廣場鋪面", plazaPaving, Walk,
            new Vector2(-16.5f, 120f), new Vector2(-38f, 120f), new Vector2(-38f, 152f), new Vector2(-33f, DaxueBack(-33f)), new Vector2(-16.5f, DaxueBack(-16.5f)));
        // park: lawn north of the hedge, up to Daxue Rd
        Ground(g, "公園草地", parkLawn, Walk,
            new Vector2(W4West, HedgeN), new Vector2(-38f, HedgeN), new Vector2(-38f, 152f), new Vector2(-33f, DaxueBack(-33f)), new Vector2(W4West, nW));
        // grove: south-east, between the car park and Shennong Rd, and on north to the hedge beside the plaza
        GroundRect(g, "樹林草地", parkLawn, LotE, -16.5f, LotS, 120f);
        GroundRect(g, "樹林草地", parkLawn, LotE, -38f, 120f, HedgeN);
        // dirt strip between the hedge and the car park, and the strip west of the car park
        GroundRect(g, "泥土路", parkSoil, W4West, LotE, LotN, HedgeN);
        GroundRect(g, "泥土路", parkSoil, W4West, LotW, DistrictRoadsBuilder.FarmLaneEnd, LotN);

        // ── the round paved circle in the plaza, benches around it ──
        {
            var mb = new MB();
            var c = new Vector3(Circle.x, Walk + .008f, Circle.y);
            const int seg = 40;
            for (int i = 0; i < seg; i++)
            {
                float a0 = Mathf.PI * 2f * i / seg, a1 = Mathf.PI * 2f * (i + 1) / seg;
                Vector3 P(float a, float r) => c + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                mb.QuadFacing(stone, P(a0, CircleR - 1.2f), P(a0, CircleR), P(a1, CircleR), P(a1, CircleR - 1.2f), Vector3.up);
                mb.QuadFacing(stone, P(a0, 1.6f), P(a0, 2.2f), P(a1, 2.2f), P(a1, 1.6f), Vector3.up);
                mb.TriFacing(concrete, c + Vector3.down * .002f, P(a0, CircleR - 1.2f) + Vector3.down * .002f, P(a1, CircleR - 1.2f) + Vector3.down * .002f, Vector3.up);
            }
            Solid(g, "圓形廣場", mb, false);
            if (benchPf)
                foreach (var (dx, dz, yaw) in new[] { (0f, -8.2f, 0f), (0f, 8.2f, 0f), (-8.2f, 0f, 90f), (8.2f, 0f, 90f) })
                    Place(benchPf, g, new Vector3(Circle.x + dx, Walk, Circle.y + dz), yaw, 1f);
        }

        // ── dirt path across the park (light trodden line on the aerial), from the plaza to the west edge ──
        {
            var mb = new MB();
            Paint(mb, parkSoil, new(-38f, 141f), new(-66f, 146.5f), 1.6f);
            Paint(mb, parkSoil, new(-66f, 146.5f), new(W4West + .5f, 138f), 1.6f);
            Solid(g, "公園步道", mb, false);
        }

        // ── hedge along the park's south edge ──
        {
            var mb = new MB();
            mb.Box(hedge, W4West, Walk, HedgeS, -42f, Walk + 1.1f, HedgeN);
            var go = Solid(g, "綠籬", mb, false);
            var bc = go.AddComponent<BoxCollider>();
            bc.center = new Vector3((W4West - 42f) * .5f, Walk + .55f, (HedgeS + HedgeN) * .5f);
            bc.size = new Vector3(-42f - W4West, 1.1f, HedgeN - HedgeS);
        }

        BuildW4CrossStreet(g);
        BuildW4CarPark(g);
        BuildW4Trees(g);
        rng = new System.Random(20261216);  // keep frontage colours and parked vehicles independent of the park
        BuildYunongFirstStreet(Group("裕農一街", g));
    }

    // The gate junction's cross street (CCU_Gate_Additions/Garden_Paving_And_New_Signal_Junction) stops at x -65; on the
    // aerial it runs on west to the car park's west aisle. Same cross-section: asphalt z 74.5 .. 88.5 (centre 81.5),
    // kerbs z 73.7 .. 73.9 and 89.1 .. 89.3 (0.16 high), 4 m slab sidewalks. The painted centre line ends before the exit ramp.
    // Here the asphalt runs kerb to kerb (73.9 .. 89.1); the gate area left a 0.6 m strip of bare ground between its
    // asphalt and kerbs, which is filled along its length too (x 13 .. 65 on both sides of Shennong Rd).
    const float CrossW = -97f;                                     // west end: the car park's west aisle, x -97 .. -91
    const float CrossS = 73.9f, CrossN = 89.1f, CrossKerb = .2f, CrossKerbH = .16f, CrossWalk = 4f, CrossRoadY = .022f;

    static void BuildW4CrossStreet(Transform g)
    {
        var st = new GameObject("橫向道路延伸").transform;
        st.SetParent(g, false);
        const float joinX = -65f, entryE = -91f;
        // the gate area's paving UVs are in its own frame, 34.5 m north of world z: match them so the slabs line up
        groundUVOffset = new Vector2(0f, 34.5f);
        try { BuildCrossStreetPieces(st, joinX, entryE); }
        finally { groundUVOffset = Vector2.zero; }
    }

    static void BuildCrossStreetPieces(Transform st, float joinX, float entryE)
    {

        GroundRect(st, "橫向道路_柏油", lotAsphalt, CrossW, joinX, CrossS, CrossN, CrossRoadY);
        foreach (float side in new[] { -1f, 1f })
        {
            float x0 = side < 0 ? -65f : 13f, x1 = side < 0 ? -13f : 65f;
            GroundRect(st, "橫向道路_補縫", lotAsphalt, x0, x1, CrossS, 74.5f, CrossRoadY);
            GroundRect(st, "橫向道路_補縫", lotAsphalt, x0, x1, 88.5f, CrossN, CrossRoadY);
        }

        // sidewalks and kerbs; the north side stops at the car park entrance (x -97 .. -91)
        GroundRect(st, "橫向道路_人行道", crossSlabs, entryE, joinX, CrossN + CrossKerb, CrossN + CrossKerb + CrossWalk);
        GroundRect(st, "橫向道路_人行道", crossSlabs, CrossW, joinX, CrossS - CrossKerb - CrossWalk, CrossS - CrossKerb);
        GroundRect(st, "橫向道路_路緣石", crossCurb, entryE, joinX, CrossN, CrossN + CrossKerb, CrossKerbH);
        GroundRect(st, "橫向道路_路緣石", crossCurb, CrossW, joinX, CrossS - CrossKerb, CrossS, CrossKerbH);
        // The apron continues to the parking wall at x -102.5.

        // entrance: asphalt rising from the street (y .022 at the kerb line) to the car park (y .15 at z 93.3)
        {
            var mb = new MB { WorldUV = true, UVOffset = groundUVOffset };
            float zA = CrossN, zB = LotS;
            Vector3 a0 = new(CrossW, CrossRoadY, zA), a1 = new(entryE, CrossRoadY, zA), b0 = new(CrossW, Walk, zB), b1 = new(entryE, Walk, zB);
            mb.QuadFacing(lotAsphalt, a0, b0, b1, a1, Vector3.up);
            mb.QuadFacing(lotAsphalt, a0, new Vector3(CrossW, 0f, zA), new Vector3(CrossW, 0f, zB), b0, Vector3.left);
            mb.QuadFacing(lotAsphalt, a1, b1, new Vector3(entryE, 0f, zB), new Vector3(entryE, 0f, zA), Vector3.right);
            Solid(st, "停車場入口", mb);
        }

        Solid(st, "橫向道路_中線", W4TrafficPaint(), false);
    }

    // The aerial shows two opposing arrows between the car park exit and Shennong Rd.
    // The three arrows inside the car park follow the one-way drive around the stalls.
    static MB W4TrafficPaint()
    {
        var mb = new MB();
        const float roadY = CrossRoadY + .012f, lotY = Walk + .008f;
        const float centre = (CrossS + CrossN) / 2f;
        for (float x = -20.5f; x >= -40.5f; x -= 10f)
            Paint(mb, lineWhite, new(x - 2f, centre), new(x + 2f, centre), .16f, roadY);

        ParkingArrow(mb, new(-28.125f, centre + 2.8f), Vector2.left, roadY);
        ParkingArrow(mb, new(-32.875f, centre - 2.8f), Vector2.right, roadY);
        ParkingArrow(mb, new(-94f, 100f), Vector2.up, lotY);
        ParkingArrow(mb, new(-64f, 116.25f), Vector2.right, lotY, true);
        ParkingArrow(mb, new(-53.15f, 101f), Vector2.down, lotY);
        return mb;
    }

    static void BuildW4CarPark(Transform g)
    {
        var lot = new GameObject("停車場").transform;
        lot.SetParent(g, false);
        const float wallT = .2f, wallH = .9f;
        const float aisleW = -97f, aisleE = -56f;          // west aisle x -97 .. -91, east aisle x -56 .. LotE
        const float gravelS = 118.5f;                       // gravel at the back, z 118.5 .. LotN

        // surfaces: asphalt for the aisles and stalls, gravel along the back and the west side (light on the aerial)
        GroundRect(lot, "停車場_柏油", lotAsphalt, aisleW, LotE, LotS, gravelS);
        GroundRect(lot, "停車場_碎石", lotGravel, LotW + wallT, LotE, gravelS, LotN - wallT);
        GroundRect(lot, "停車場_碎石", lotGravel, LotW + wallT, aisleW, LotS + wallT, gravelS);

        // stall lines (white, 0.1 m): stalls 2.5 m wide, 5 m deep
        var mb = new MB();
        float y = Walk + .006f;
        void Line(float x0, float z0, float x1, float z1) => Paint(mb, lineWhite, new(x0, z0), new(x1, z1), .1f, y);
        // double row facing the north aisle (z 108 .. 113) and the middle aisle (z 103 .. 108)
        const float rowW = -91f, rowE = -63.5f;
        for (float x = rowW; x <= rowE + .01f; x += 2.5f) Line(x, 103f, x, 113f);
        Line(rowW, 108f, rowE, 108f);
        // single row along the south wall, facing the middle aisle (z 93.5 .. 98)
        for (float x = rowW; x <= rowE + .01f; x += 2.5f) Line(x, LotS + wallT, x, 98f);
        // a row along the east aisle, facing east (x -61 .. -56), z 98 .. 113
        for (float z = 98f; z <= 113.01f; z += 2.5f) Line(-61f, z, aisleE, z);
        Line(-61f, 98f, -61f, 113f);
        Solid(lot, "停車格線", mb, false);

        // low walls: west, north, and along the south between the entrance (west aisle) and the exit (east aisle)
        const float entryE = -91f;
        var wm = new MB();
        wm.Box(concrete, LotW, 0f, LotS, LotW + wallT, Walk + wallH, LotN);
        wm.Box(concrete, LotW, 0f, LotN - wallT, LotE, Walk + wallH, LotN);
        wm.Box(concrete, LotW, 0f, LotS, aisleW, Walk + wallH, LotS + wallT);
        wm.Box(concrete, entryE, 0f, LotS, aisleE, Walk + wallH, LotS + wallT);
        var walls = Solid(lot, "圍牆", wm, false);
        foreach (var (c0, c1) in new[]
                 {
                     (new Vector3(LotW, Walk, LotS), new Vector3(LotW + wallT, Walk + wallH, LotN)),
                     (new Vector3(LotW, Walk, LotN - wallT), new Vector3(LotE, Walk + wallH, LotN)),
                     (new Vector3(LotW, Walk, LotS), new Vector3(aisleW, Walk + wallH, LotS + wallT)),
                     (new Vector3(entryE, Walk, LotS), new Vector3(aisleE, Walk + wallH, LotS + wallT)),
                 })
        {
            var bc = walls.AddComponent<BoxCollider>();
            bc.center = (c0 + c1) * .5f;
            bc.size = c1 - c0;
        }

        // exit ramp from the east aisle down over the sidewalk and kerb to the cross street (asphalt z .. 89.1, y .022)
        var rm = new MB();
        // Let the slope clear the kerb before meeting the level sidewalk.
        Vector3 a0 = new(aisleE, CrossRoadY, 85.7f), a1 = new(LotE, CrossRoadY, 85.7f);
        Vector3 b0 = new(aisleE, .165f, CrossN), b1 = new(LotE, .165f, CrossN);
        rm.QuadFacing(concrete, b0, new(aisleE, .165f, 89.35f), new(LotE, .165f, 89.35f), b1, Vector3.up);
        rm.QuadFacing(concrete, new(aisleE, .165f, 89.35f), new(aisleE, Walk, 91.35f),
            new(LotE, Walk, 91.35f), new(LotE, .165f, 89.35f), Vector3.up);
        rm.QuadFacing(concrete, a0, b0, b1, a1, Vector3.up);
        rm.QuadFacing(concrete, b0, b1, new Vector3(LotE, 0f, CrossN), new Vector3(aisleE, 0f, CrossN), Vector3.forward);
        rm.TriFacing(concrete, a0, b0, new Vector3(aisleE, 0f, CrossN), Vector3.left);
        rm.TriFacing(concrete, a1, b1, new Vector3(LotE, 0f, CrossN), Vector3.right);
        Solid(lot, "停車場出口坡道", rm);
    }

    // trees after the aerial: dense along Daxue Rd and in the park's west end, a big clump west of the plaza,
    // the grove south-east of the car park, a few scattered over the open lawn
    static void BuildW4Trees(Transform g)
    {
        if (!treePf) return;
        var placed = new List<Vector2>();
        bool Clear(Vector2 p, float gap) => W4TreeClear(p, gap, placed);
        void Zone(float x0, float x1, float z0, float z1, float step, float keep, Func<Vector2, bool> inside = null)
        {
            for (float z = z0; z <= z1; z += step)
                for (float x = x0; x <= x1; x += step)
                {
                    var p = new Vector2(x + R(-.35f, .35f) * step, z + R(-.35f, .35f) * step);
                    if (rng.NextDouble() > keep || (inside != null && !inside(p)) || !Clear(p, step * .7f)) continue;
                    placed.Add(p);
                    Place(treePf, g, new Vector3(p.x, Walk, p.y), R(0f, 360f), R(.95f, 1.35f));
                }
        }
        Zone(W4West, -38f, 150f, 192f, 5f, .9f, p => p.y > DaxueBack(p.x) - 9f);       // band along Daxue Rd
        Zone(W4West, -90f, 132f, 192f, 5f, .85f);                                        // the park's west end
        Zone(-62f, -38f, 120f, 158f, 5f, .9f);                                           // clump west of the plaza
        Zone(LotE, -18f, LotS, 119f, 5.5f, .85f);                                        // the grove
        Zone(-90f, -62f, 132f, 175f, 11f, .55f);                                         // scattered over the lawn
        BuildW4MovedTrees(g, placed);
    }

    // a tree may stand at p: on the park's ground (not the plaza paving, its circle, the hedge, the dirt strip, the car
    // park or 大學路's sidewalk) and gap from those already placed
    static bool W4TreeClear(Vector2 p, float gap, List<Vector2> placed)
    {
        if ((p - Circle).magnitude < CircleR + 2.5f) return false;                  // the round circle and its benches
        if (p.x > -38.5f && p.y > 119f) return false;                                // the plaza paving
        if (p.y > DaxueBack(p.x) - 1.2f || p.x < W4West + 1f || p.x > -17.5f) return false;
        if (p.y > HedgeS - 1.2f && p.y < HedgeN + 1.2f) return false;              // the hedge
        if (p.y > LotN - .5f && p.y < HedgeS && p.x < LotE) return false;           // the dirt strip
        if (p.x < LotE + 1f && p.y < LotN + .5f) return false;                       // the car park
        if (p.y < LotS + 1.2f) return false;
        return placed.All(q => (q - p).magnitude >= gap);
    }

    // 小組 2026/12/11：大學路廣場那側人行道上的行道樹移除，改種在公園裡. ShennongRoadBuilder no longer plants the 10 street
    // trees on the south sidewalk west of the junction; as many go on the park's lawn instead (north of the hedge, off
    // the path across it, clear of the trees already there). Their own random numbers, so the rest of the park (and
    // whatever is built after it) is as it was.
    const int W4MovedTreeCount = 10;

    static List<(Vector2 p, float yaw, float scale)> W4MovedTreeSpots(List<Vector2> placed)
    {
        var r = new System.Random(20261211);
        float F(float a, float b) => a + (float)r.NextDouble() * (b - a);
        Vector2[] path = { new(-38f, 141f), new(-66f, 146.5f), new(W4West + .5f, 138f) };   // 公園步道 (BuildW4)
        bool OffPath(Vector2 p)
        {
            for (int i = 0; i + 1 < path.Length; i++)
            {
                Vector2 a = path[i], d = path[i + 1] - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / d.sqrMagnitude);
                if ((a + d * t - p).magnitude < 2.5f) return false;
            }
            return true;
        }
        var spots = new List<(Vector2, float, float)>();
        for (int tries = 0; spots.Count < W4MovedTreeCount && tries < 5000; tries++)
        {
            var p = new Vector2(F(W4West + 2f, -40f), F(HedgeN + 2.5f, 186f));
            float yaw = F(0f, 360f), scale = F(.95f, 1.25f);
            if (!OffPath(p) || !W4TreeClear(p, 6.5f, placed)) continue;
            placed.Add(p);
            spots.Add((p, yaw, scale));
        }
        return spots;
    }

    static void BuildW4MovedTrees(Transform g, List<Vector2> placed)
    {
        foreach (var (p, yaw, scale) in W4MovedTreeSpots(placed))
        {
            var before = g.childCount;
            Place(treePf, g, new Vector3(p.x, Walk, p.y), yaw, scale);
            g.GetChild(before).name = "Tree_從大學路移來";
        }
    }

    // Plants those trees in the existing prefab (the park is otherwise left as it is, with any changes made to it), once:
    // trees already planted this way are left alone. Returns how many were added.
    public static int AddW4MovedTrees()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        // only the tree (LoadAssets would write the shops' materials again)
        treePf = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Tree.prefab") ?? throw new Exception("找不到 Assets/Prefabs/Tree.prefab");
        const string name = "W4_校門路口到大學路_西側廣場";
        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        int n = 0;
        try
        {
            var g = root.transform.Find(name) ?? throw new Exception(PrefabPath + " 裡找不到 " + name);
            if (g.Cast<Transform>().Any(t => t.name == "Tree_從大學路移來")) return 0;
            var placed = g.Cast<Transform>().Where(t => PrefabUtility.GetCorrespondingObjectFromOriginalSource(t.gameObject) == treePf)
                .Select(t => new Vector2(t.localPosition.x, t.localPosition.z)).ToList();
            int before = g.childCount;
            BuildW4MovedTrees(g, placed);
            n = g.childCount - before;
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
            if (!ok) throw new Exception("Prefab 存檔失敗：" + PrefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        return n;
    }

    static void Place(GameObject pf, Transform parent, Vector3 pos, float yaw, float scale)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, parent);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        go.transform.localScale = Vector3.one * scale;
    }
}
