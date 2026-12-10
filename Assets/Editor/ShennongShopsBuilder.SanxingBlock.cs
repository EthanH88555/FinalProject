using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// 食凡、萊爾富那一個街區（神農路以東、公園路南與三興路之間，到富農路旁的農地 x 139.5）的房子，
/// 依 2026/12/9 的 Apple 地圖街景截圖與 Google 空拍圖做（照片的方位看截圖右下角的指南針字母）：
///   公園路南側（西→東）：轉角塔樓（22.37.57，歐式山牆、圓窗、綠色採光罩）、深灰色 4 樓透天一排（22.38.47，日式瓦片屋簷、
///   二樓黑色鐵架陽台）、彩色鐵皮圍籬與米色山牆大屋、鮭魚色 6 樓（屋頂棚架，前面一棵松樹）、米色 4 樓（山牆窗飾）（22.39.14）、
///   瀚澤學生宿舍（只有空拍圖）
///   三興路北側（西→東）：萊爾富大樓東邊的雜草空地（22.40.49）、淺藍灰 4 樓、粉紅磚 4 樓（陽光室、紅色鐵門、綠色車棚）、
///   米色磁磚 5 樓（22.41.23）、米蘭（只有空拍圖）、鮭魚色 7 樓（白色鐵窗，22.42.02）
/// 公園路、三興路都沒有人行道：房子前面到柏油之間鋪水泥前庭。這一組用自己的亂數，其他組不受影響。
public static partial class ShennongShopsBuilder
{
    const string SanxingBlockGroupName = "CS2_食凡萊爾富街區_公園路到三興路";

    const float ParkEdgeZ = -199.75f;    // 公園路 (south side): edge of the asphalt
    const float ParkFrontZ = -201f;      //   house fronts
    const float SanxingEdgeZ = -232.25f; // 三興路 (north side): edge of the asphalt
    const float SanxingFrontZ = -231.2f; //   house fronts (in line with the Hi-Life store)
    const float BlockEastX = 138f;       // the farmland next to 富農路 starts at x 139.5

    static Material sbGreyWall, sbCharcoal, sbTileRoof, sbBeige, sbBeigeLine, sbSalmon, sbSalmonDeep, sbBlueGrey, sbBlueGreyDark,
        sbPinkTile, sbPinkBrick, sbRedGate, sbCanopy, sbHall, sbHallRoof, sbQuoin, sbGreenGlass, sbDorm, sbMilan, sbPine, sbBark,
        sbFenceYellow;

    static void LoadSanxingBlockMaterials()
    {
        sbGreyWall = Mat("Shop_SB_GreyWall", C(0xC4C6C3), .2f);        // townhouse row: light grey upper walls
        sbCharcoal = Mat("Shop_SB_Charcoal", C(0x3C3D42), .25f);       //   charcoal piers and balcony frames
        sbTileRoof = Mat("Shop_SB_TileRoof", C(0x7F8E8C), .3f);        //   grey-green Japanese tiles
        sbBeige = Mat("Shop_SB_BeigeTile", C(0xCFC6B4), .25f);         // beige tiled blocks
        sbBeigeLine = Mat("Shop_SB_BeigeLine", C(0xA89E8C), .2f);      //   their grout lines and gable motifs
        sbSalmon = Mat("Shop_SB_Salmon", C(0xE3B79D), .15f);           // salmon apartment blocks
        sbSalmonDeep = Mat("Shop_SB_SalmonDeep", C(0xD4A687), .15f);
        sbBlueGrey = Mat("Shop_SB_BlueGrey", C(0xBCC5D2), .2f);        // pale blue-grey four-storey
        sbBlueGreyDark = Mat("Shop_SB_BlueGreyDark", C(0x8D97A6), .2f);
        sbPinkTile = Mat("Shop_SB_PinkTile", C(0xE3B2AC), .2f);        // pink house
        sbPinkBrick = Mat("Shop_SB_PinkBrick", C(0xC98B86), .15f);
        sbRedGate = Mat("Shop_SB_RedGate", C(0x8A2E2A), .35f, .3f);
        sbCanopy = Mat("Shop_SB_CanopyGreen", C(0x3D6A5F), .4f, .3f);
        sbHall = Mat("Shop_SB_HallCream", C(0xE5DACB), .15f);          // big gabled house
        sbHallRoof = Mat("Shop_SB_HallRoof", C(0x9FA9A6), .25f);
        sbQuoin = Mat("Shop_SB_Quoin", C(0xB8AC95), .2f);              // corner tower: stone quoins
        sbGreenGlass = Mat("Shop_SB_GreenGlass", C(0x5FA88A), .7f);    //   green glass canopy
        sbDorm = Mat("Shop_SB_DormBeige", C(0xE2DCCD), .15f);          // 瀚澤學生宿舍
        sbMilan = Mat("Shop_SB_MilanWhite", C(0xD9D8D2), .15f);        // 米蘭
        sbPine = Mat("Shop_SB_PineLeaf", C(0x2F4A2C));
        sbBark = Mat("Shop_SB_Bark", C(0x5A4636));
        sbFenceYellow = Mat("Shop_SB_FenceYellow", C(0xE8D58A), .4f, .2f);
    }

    // ───────────────────────── menu: rebuild only this block ─────────────────────────

    [MenuItem("Tools/神農路/重建食凡、萊爾富街區的房子")]
    static void SanxingBlockMenu()
    {
        try
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
            LoadAssets();
            font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath) ?? throw new Exception("找不到 " + FontAssetPath + "，請先執行「建立路邊店家」。");
            meshes.Clear();
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var oldMeshes = new List<Mesh>();
                void Drop(Transform t)
                {
                    if (!t) return;
                    oldMeshes.AddRange(t.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh)
                        .Where(m => m && AssetDatabase.GetAssetPath(m) == MeshPath));
                    Object.DestroyImmediate(t.gameObject);
                }
                Drop(root.transform.Find("CS_公園路南到三興路/轉角塔樓"));   // the corner tower used to be built with the C–S group
                var old = root.transform.Find(SanxingBlockGroupName);
                int index = old ? old.GetSiblingIndex() : root.transform.childCount;
                Drop(old);
                var g = Group(SanxingBlockGroupName, root.transform);
                g.SetSiblingIndex(Mathf.Min(index, root.transform.childCount - 1));
                BuildSanxingBlock(g);
                var container = AssetDatabase.LoadMainAssetAtPath(MeshPath);
                foreach (var m in oldMeshes.Distinct()) if (m != container) Object.DestroyImmediate(m, true);
                foreach (var m in meshes) AssetDatabase.AddObjectToAsset(m, container);
                AssetDatabase.SaveAssets();
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
                if (!ok) throw new Exception("Prefab 存檔失敗：" + PrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            Debug.Log($"食凡、萊爾富街區的房子完成：{meshes.Count} 個網格（{PrefabPath} → {SanxingBlockGroupName}）");
            meshes.Clear();
        }
        catch (Exception e) { EditorUtility.DisplayDialog("食凡、萊爾富街區", e.Message, "OK"); throw; }
    }

    static void BuildSanxingBlock(Transform g)
    {
        var shared = rng;
        rng = new System.Random(20261209);   // its own numbers: the other groups don't move
        try
        {
            BuildCornerTower(g);
            BuildTownhouseRow(g);
            BuildGabledHallAndFence(g);
            BuildSalmonSix(g);
            BuildGableMotifBlock(g);
            BuildDorm(g);
            BuildBlueGreyBlock(g);
            BuildPinkHouse(g);
            BuildBeigeTileBlock(g);
            BuildMilan(g);
            BuildSalmonSeven(g);
            BuildBlockGrounds(g);
        }
        finally { rng = shared; }
    }

    // A house on 公園路's south side (front faces north): local x runs from xEast to the west.
    static Bld ParkHouse(Transform g, string name, float xWest, float xEast, float depth, float front = ParkFrontZ)
        => NewBldAt(g, name, new Vector2(xEast, front), new Vector2(0f, 1f), xEast - xWest, depth);

    // A house on 三興路's north side (front faces south): local x runs from xWest to the east.
    static Bld SanxingHouse(Transform g, string name, float xWest, float xEast, float depth, float front = SanxingFrontZ)
        => NewBldAt(g, name, new Vector2(xWest, front), new Vector2(0f, -1f), xEast - xWest, depth);

    // ───────────────────────── shared parts ─────────────────────────

    sealed class Apt
    {
        public int Floors = 5;
        public float G = 3.3f, Fh = 3f;
        public Material Wall, Base, Band, Frame, Pier;
        public int Bays = 3, SideBays = 3, BackBays = -1;
        public float WinW = 1.4f, WinH = 1.5f, Ac = .4f;
        public int Style;          // 0 plain windows, 1 flat window bars, 2 white window cages
        public bool FrontWins = true;
    }

    static float Top(Apt s) => s.G + (s.Floors - 1) * s.Fh;

    // The block of an apartment house: ground floor, upper floors, floor bands, corner piers, windows on all four faces.
    static float AptBody(Bld b, Apt s)
    {
        var mb = b.Mb; float L = b.L, D = b.D, top = Top(s);
        mb.Box(s.Base ?? s.Wall, 0f, 0f, 0f, L, s.G, D);
        mb.Box(s.Wall, 0f, s.G, 0f, L, top, D);
        if (s.Band != null)
            for (int fl = 2; fl <= s.Floors; fl++)
            {
                float y = s.G + (fl - 2) * s.Fh;
                mb.Box(s.Band, -.06f, y - .12f, -.06f, L + .06f, y + .06f, D + .06f);
            }
        mb.Box(s.Band ?? s.Wall, -.12f, top - .05f, -.12f, L + .12f, top + .2f, D + .12f);     // cornice
        if (s.Pier != null)
            foreach (var (px, pz) in new[] { (0f, 0f), (L, 0f), (0f, D), (L, D) })
                mb.Box(s.Pier, px - .22f, s.G, pz - .22f, px + .22f, top, pz + .22f);
        for (int f = 0; f < 4; f++)
        {
            if (f == 0 && !s.FrontWins) continue;
            int n = f == 0 ? s.Bays : f == 3 ? (s.BackBays < 0 ? s.Bays : s.BackBays) : s.SideBays;
            if (n <= 0) continue;
            WinRows(mb, Face(f, L, D), s.G, s.Fh, 2, s.Floors, Spread(0f, FaceWidth(f, L, D), n), s.WinW, s.WinH, s.Frame ?? railing,
                    f == 3 && s.Style == 2 ? 1 : s.Style, s.Ac);
        }
        return top;
    }

    // n evenly spread centres between a and b
    static float[] Spread(float a, float b, int n) => Enumerable.Range(0, n).Select(i => a + (b - a) * (i + .5f) / n).ToArray();

    // Rows of windows on face frame f, for floors fl0..fl1 (floor 2 starts at G); xs are the window centres.
    static void WinRows(MB mb, Matrix4x4 f, float G, float Fh, int fl0, int fl1, float[] xs, float w, float h, Material frame, int style, float ac)
    {
        mb.Push(f);
        for (int fl = fl0; fl <= fl1; fl++)
        {
            float y = G + (fl - 2) * Fh + .85f;
            foreach (var cx in xs)
            {
                Window(mb, cx - w * .5f, y, w, h, 2, frame, style != 2);
                if (style == 1) Grille(mb, cx - w * .5f, y, w, h);
                if (style == 2) Cage(mb, cx - w * .5f, y, w, h);
                if (rng.NextDouble() < ac) AC(mb, cx - .4f, y - .85f);
            }
        }
        mb.Pop();
    }

    // The white window cages (鐵窗) that stick out of Taiwanese apartment windows.
    static void Cage(MB mb, float x, float y, float w, float h, float d = .32f, Material m = null)
    {
        m ??= railing;
        float x0 = x - .1f, x1 = x + w + .1f, y0 = y - .15f, y1 = y + h + .1f;
        mb.Box(m, x0, y0 - .05f, -d, x1, y0, 0f);
        mb.Box(m, x0 - .04f, y1, -d - .06f, x1 + .04f, y1 + .07f, 0f);
        int n = Mathf.Max(3, Mathf.RoundToInt((x1 - x0) / .14f));
        for (int i = 0; i <= n; i++)
        {
            float gx = Mathf.Lerp(x0, x1, (float)i / n);
            mb.Box(m, gx - .012f, y0, -d, gx + .012f, y1, -d + .025f);
        }
        for (int i = 1; i <= 2; i++)
        {
            float gy = Mathf.Lerp(y0, y1, i / 3f);
            mb.Box(m, x0, gy - .015f, -d - .01f, x1, gy + .015f, -d + .03f);
            foreach (var sx in new[] { x0, x1 }) mb.Box(m, sx - .012f, gy - .012f, -d, sx + .012f, gy + .012f, 0f);
        }
        foreach (var sx in new[] { x0, x1 }) mb.Box(m, sx - .012f, y0, -d * .5f - .012f, sx + .012f, y1, -d * .5f + .012f);
    }

    // an air conditioner hanging on the wall, its rack underneath
    static void AC(MB mb, float x, float y)
    {
        mb.Box(acGrey, x, y, -.4f, x + .8f, y + .55f, -.03f);
        mb.Box(steel, x + .06f, y + .07f, -.41f, x + .5f, y + .48f, -.4f);
        mb.Box(steel, x + .05f, y - .05f, -.35f, x + .75f, y, -.03f);
    }

    // A tiled pent roof (the little tile skirts over each floor of Taiwanese / Japanese style houses), along the front.
    static void Skirt(MB mb, Material m, float x0, float x1, float y, float outD = .85f, float rise = .4f)
    {
        var w = new Vector3(0f, rise, outD);
        var up = new Vector3(0f, outD, -rise).normalized;
        mb.Corrugated(m, new Vector3(x0, y, -outD), Vector3.right, x1 - x0, w, w.magnitude, up, .3f, .05f);
        mb.QuadFacing(m, new(x0, y, -outD), new(x0, y + rise, 0f), new(x1, y + rise, 0f), new(x1, y, -outD), new Vector3(0f, -outD, rise));
        mb.TriFacing(m, new(x0, y, -outD), new(x0, y + rise, 0f), new(x0, y, 0f), Vector3.left);
        mb.TriFacing(m, new(x1, y, -outD), new(x1, y + rise, 0f), new(x1, y, 0f), Vector3.right);
        mb.Box(m, x0, y - .08f, -outD - .04f, x1, y + .03f, -outD + .06f);
    }

    // A hip roof over x0..x1, z0..z1 (either way round), eaves at y.
    static void Hip(MB mb, Material m, float x0, float x1, float z0, float z1, float y, float pitch = .55f)
    {
        float wx = x1 - x0, wz = z1 - z0;
        if (wx < wz) { HipRoof(mb, m, x0, x1, z0, z1 - .4f, y, pitch); return; }
        float hw = wz * .5f, cz = (z0 + z1) * .5f, yr = y + hw * pitch;
        Vector3 A = new(x0, y, z0), B = new(x1, y, z0), Cc = new(x1, y, z1), Dd = new(x0, y, z1);
        Vector3 R0 = new(x0 + hw, yr, cz), R1 = new(x1 - hw, yr, cz);
        mb.QuadFacing(m, A, R0, R1, B, new Vector3(0f, 1f, -1f));
        mb.QuadFacing(m, Cc, R1, R0, Dd, new Vector3(0f, 1f, 1f));
        mb.TriFacing(m, Dd, R0, A, new Vector3(-1f, 1f, 0f));
        mb.TriFacing(m, B, R1, Cc, new Vector3(1f, 1f, 0f));
        mb.QuadFacing(m, A, B, Cc, Dd, Vector3.down);
        mb.Box(m, x0 + hw, yr - .08f, cz - .12f, x1 - hw, yr + .1f, cz + .12f);
    }

    // a parapet round a flat roof
    static void Parapet(MB mb, Material m, float L, float D, float y, float h = .9f, float t = .2f)
    {
        mb.Box(m, -.05f, y, -.05f, L + .05f, y + h, t);
        mb.Box(m, -.05f, y, D - t, L + .05f, y + h, D + .05f);
        mb.Box(m, -.05f, y, t, t, y + h, D - t);
        mb.Box(m, L - t, y, t, L + .05f, y + h, D - t);
    }

    // a stair house and water tanks on a flat roof
    static void RoofHut(MB mb, Material m, float x0, float z0, float y, float w = 3.2f, float d = 3.6f)
    {
        mb.Box(m, x0, y, z0, x0 + w, y + 2.6f, z0 + d);
        mb.Box(m, x0 - .15f, y + 2.6f, z0 - .15f, x0 + w + .15f, y + 2.75f, z0 + d + .15f);
        mb.Box(steel, x0 + .4f, y + 2.75f, z0 + .5f, x0 + 1.4f, y + 3.6f, z0 + 1.5f);
        mb.Box(acGrey, x0 + 1.7f, y + 2.75f, z0 + .5f, x0 + 2.7f, y + 3.5f, z0 + 1.5f);
    }

    // a garage on the ground floor: a rolling shutter with a door beside it
    static void Garage(MB mb, float x0, float x1, float y1 = 2.8f, Material m = null)
    {
        ShutterDoor(mb, x0 + .3f, x1 - 1.3f, 0f, y1, .12f, m);
        mb.Box(steel, x1 - 1.15f, 0f, .05f, x1 - .25f, 2.2f, .1f);
        mb.Box(railing, x1 - 1.2f, 2.2f, .02f, x1 - .2f, 2.3f, .1f);
    }

    // a figure drawn with thin boxes from a to b on a facade (z = 0 outwards)
    static void Stroke(MB mb, Material m, Vector2 a, Vector2 b, float t = .08f, float z = -.04f)
    {
        var d = b - a;
        mb.Push(Matrix4x4.TRS(new Vector3(a.x, a.y, 0f), Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg), Vector3.one));
        mb.Box(m, 0f, -t * .5f, z, d.magnitude, t * .5f, 0f);
        mb.Pop();
    }

    // a round window (two half discs) with a frame ring
    static void RoundWindow(MB mb, float cx, float cy, float r, Material frame)
    {
        mb.HalfDisc(glass, cx, cy, r, -.03f);
        mb.Push(Matrix4x4.TRS(new Vector3(cx, cy, 0f), Quaternion.Euler(0f, 0f, 180f), Vector3.one));
        mb.HalfDisc(glass, 0f, 0f, r, -.03f);
        mb.ArchRing(frame, 0f, 0f, r, .1f, 0f, .08f);
        mb.Pop();
        mb.ArchRing(frame, cx, cy, r, .1f, 0f, .08f);
    }

    // ───────────────────────── 公園路 (south side) ─────────────────────────

    // 轉角塔樓 (22.37.57): a five-storey beige house in a European style on the 公園路 corner: stone quoins, white window frames,
    // two gables with round windows over the 公園路 front, a taller middle bay, a green glass canopy on the top floor at the
    // Shennong Rd end, green awnings over the ground-floor windows; a stone and railing fence round its yard.
    static void BuildCornerTower(Transform g)
    {
        var b = ParkHouse(g, "轉角塔樓", 18.6f, 31.4f, 6f, -201.8f);
        var mb = b.Mb; float L = b.L, D = b.D;
        var s = new Apt { Floors = 5, G = 3.3f, Fh = 3f, Wall = beigeTile, Base = beigeTile, Band = trim, Frame = trim,
                          Bays = 4, SideBays = 2, BackBays = 3, WinW = 1.2f, WinH = 1.45f, Style = 0, Ac = .35f };
        float top = AptBody(b, s);
        // the rear wing east of 食凡捲餅 (local x 0..4.8 is the east end)
        mb.Box(beigeTile, .2f, 0f, D, 4.8f, top - s.Fh, D + 5.4f);
        mb.Box(trim, .1f, top - s.Fh - .05f, D, 4.9f, top - s.Fh + .2f, D + 5.5f);
        WinRows(mb, Matrix4x4.TRS(new Vector3(.2f, 0f, D + 5.4f), Quaternion.Euler(0f, 0f, 0f), Vector3.one) * Face(3, 4.6f, 0f),
                s.G, s.Fh, 2, 4, Spread(0f, 4.6f, 1), 1.2f, 1.4f, trim, 0, .4f);
        // quoins up every corner
        foreach (var (px, pz) in new[] { (0f, 0f), (L, 0f), (0f, D), (L, D) })
            for (float y = .3f; y < top - .3f; y += .7f)
            {
                bool wide = ((int)(y / .7f)) % 2 == 0;
                mb.Box(sbQuoin, px - (wide ? .35f : .22f), y, pz - (wide ? .35f : .22f), px + (wide ? .35f : .22f), y + .32f, pz + (wide ? .35f : .22f));
            }
        // ground floor: arched windows under green awnings, the entrance at the west end
        for (int k = 0; k < 3; k++)
        {
            float x = 1.2f + k * 2.9f;
            Window(mb, x, .9f, 1.3f, 1.9f, 2, trim, true, true);
            mb.QuadFacing(awnGreen, new(x - .25f, 3.05f, -.9f), new(x - .25f, 3.25f, 0f), new(x + 1.55f, 3.25f, 0f), new(x + 1.55f, 3.05f, -.9f), new Vector3(0f, 1f, -.3f));
        }
        GlassFront(mb, L - 2.6f, L - .8f, 0f, 2.5f, -.02f, .9f);
        // the gables over the front: two at the ends, a taller middle bay with its own gable
        void Gable(float x0, float x1, float y, float h)
        {
            float cx = (x0 + x1) * .5f;
            mb.TriFacing(beigeTile, new(x0, y, 0f), new(cx, y + h, 0f), new(x1, y, 0f), Vector3.back);
            mb.TriFacing(beigeTile, new(x0, y, .3f), new(cx, y + h, .3f), new(x1, y, .3f), Vector3.forward);
            mb.QuadFacing(beigeTile, new(x0, y, 0f), new(x0, y, .3f), new(cx, y + h, .3f), new(cx, y + h, 0f), new Vector3(-h, x1 - x0, 0f));
            mb.QuadFacing(beigeTile, new(cx, y + h, 0f), new(cx, y + h, .3f), new(x1, y, .3f), new(x1, y, 0f), new Vector3(h, x1 - x0, 0f));
            Stroke(mb, trim, new Vector2(x0 - .2f, y), new Vector2(cx, y + h + .15f), .2f, -.1f);
            Stroke(mb, trim, new Vector2(cx, y + h + .15f), new Vector2(x1 + .2f, y), .2f, -.1f);
            RoundWindow(mb, cx, y + h * .42f, .42f, trim);
        }
        Gable(.3f, 3.8f, top + .2f, 2.2f);
        Gable(L - 3.8f, L - .3f, top + .2f, 2.2f);
        float mx0 = L * .5f - 1.8f, mx1 = L * .5f + 1.8f;
        mb.Box(beigeTile, mx0, top, 0f, mx1, top + 2.8f, D * .6f);
        mb.Box(trim, mx0 - .1f, top + 2.8f, -.1f, mx1 + .1f, top + 3f, D * .6f + .1f);
        Window(mb, mx0 + 1.2f, top + .7f, 1.2f, 1.4f, 2, trim);
        Gable(mx0, mx1, top + 3f, 1.8f);
        Parapet(mb, trim, L, D, top + .2f, .7f);
        // green glass canopy on the roof at the Shennong Rd (west) end
        mb.QuadFacing(sbGreenGlass, new(L - 4f, top + 2.4f, .3f), new(L - 4f, top + 3.1f, D * .5f), new(L + .2f, top + 3.1f, D * .5f), new(L + .2f, top + 2.4f, .3f), Vector3.up);
        mb.QuadFacing(sbGreenGlass, new(L - 4f, top + 3.1f, D * .5f), new(L - 4f, top + 2.4f, D - .3f), new(L + .2f, top + 2.4f, D - .3f), new(L + .2f, top + 3.1f, D * .5f), Vector3.up);
        foreach (var (px, pz) in new[] { (L - 3.9f, .4f), (L + .1f, .4f), (L - 3.9f, D - .4f), (L + .1f, D - .4f) })
            mb.Box(steel, px - .05f, top + .2f, pz - .05f, px + .05f, top + 2.45f, pz + .05f);
        // fence: stone base, block piers and railings along 公園路 and Shennong Rd
        float fz = -(ParkEdgeZ - (-201.8f)) + .25f;   // just inside the asphalt edge (local z is negative out front)
        mb.Box(stone, -.5f, 0f, fz - .3f, L + 1.9f, .7f, fz);
        Railing(mb, -.5f, L + 1.9f, .7f, fz - .15f, .8f, .1f, .12f);
        for (float px = -.5f; px <= L + 1.95f; px += 2.4f) mb.Box(sbQuoin, px - .25f, 0f, fz - .4f, px + .25f, 1.7f, fz + .1f);
        mb.Box(stone, L + 1.6f, 0f, fz, L + 1.9f, .7f, D + 5.6f);
        mb.Push(Face(2, L, D));
        Railing(mb, fz, D + 5.6f, .7f, -1.75f, .8f, .1f, .12f);
        mb.Pop();
        Finish(b, Vector3.zero, new Vector3(L, top, D));
        var wing = b.Go.AddComponent<BoxCollider>();
        wing.center = new Vector3(2.5f, (top - s.Fh) * .5f, D + 2.7f);
        wing.size = new Vector3(4.6f, top - s.Fh, 5.4f);
        foreach (var (c, sz) in new[] { (new Vector3(L * .5f + .7f, .85f, fz - .15f), new Vector3(L + 2.4f, 1.7f, .5f)),
                                        (new Vector3(L + 1.75f, .85f, (fz + D + 5.6f) * .5f), new Vector3(.4f, 1.7f, D + 5.6f - fz)) })
        {
            var col = b.Go.AddComponent<BoxCollider>();
            col.center = c; col.size = sz;
        }
    }

    // 22.38.47: six dark-grey four-storey townhouses: charcoal piers, white rolling shutters and gates downstairs, a black
    // steel frame with glass round the first-floor balconies, grey-green tile skirts over each floor and a tiled hip roof.
    static void BuildTownhouseRow(Transform g)
    {
        var b = ParkHouse(g, "深灰透天一排", 32.2f, 58f, 13f);
        var mb = b.Mb; float L = b.L, D = b.D;
        const int n = 6;
        float w = L / n, G = 3.3f, fh = 3.1f, top = G + 3 * fh;
        mb.Box(sbGreyWall, 0f, 0f, .4f, L, top, D);
        mb.Box(sbCharcoal, 0f, 0f, 0f, L, .25f, .4f);
        for (int i = 0; i < n; i++)
        {
            float x0 = i * w, x1 = x0 + w;
            if (i % 3 == 1)
            {
                // a white lattice gate in front of a recessed porch
                mb.Quad(interior, new(x0, 0f, 1.6f), new(x0, 2.8f, 1.6f), new(x1, 2.8f, 1.6f), new(x1, 0f, 1.6f));
                for (float gx = x0 + .5f; gx < x1 - .4f; gx += .22f) mb.Box(railing, gx - .02f, .25f, .3f, gx + .02f, 2.6f, .34f);
                for (int k = 0; k < 6; k++) mb.Box(railing, x0 + .4f, .4f + k * .42f, .28f, x1 - .4f, .44f + k * .42f, .36f);
            }
            else Garage(mb, x0 + .2f, x1 - .2f, 2.85f, railing);
            mb.Box(sbCharcoal, x0, 2.85f, 0f, x1, G, .4f);
            // first floor: glass behind a black steel frame with cross braces at the top
            mb.Quad(glass, new(x0, G, .2f), new(x0, G + fh, .2f), new(x1, G + fh, .2f), new(x1, G, .2f));
            mb.Box(sbCharcoal, x0, G, -.45f, x1, G + .12f, .4f);
            for (int k = 0; k <= 3; k++) { float mx = Mathf.Lerp(x0 + .3f, x1 - .3f, k / 3f); mb.Box(sbCharcoal, mx - .05f, G, -.45f, mx + .05f, G + fh - .2f, -.35f); }
            mb.Box(sbCharcoal, x0, G + 1.05f, -.47f, x1, G + 1.15f, -.35f);
            mb.Box(sbCharcoal, x0, G + fh - .5f, -.47f, x1, G + fh - .2f, -.35f);
            for (int k = 0; k < 3; k++)
            {
                float a = Mathf.Lerp(x0 + .3f, x1 - .3f, k / 3f), c = Mathf.Lerp(x0 + .3f, x1 - .3f, (k + 1) / 3f);
                mb.Push(Matrix4x4.Translate(new Vector3(0f, 0f, -.36f)));
                Stroke(mb, sbCharcoal, new Vector2(a, G + 1.15f), new Vector2(c, G + fh - .5f), .06f, -.06f);
                Stroke(mb, sbCharcoal, new Vector2(a, G + fh - .5f), new Vector2(c, G + 1.15f), .06f, -.06f);
                mb.Pop();
            }
            for (int k = 0; k < 4; k++) mb.Box(railing, x0 + .35f + k * .25f, G + .12f, -.38f, x0 + .37f + k * .25f, G + 1.05f, -.36f);   // laundry rack
            // upper floors
            for (int fl = 3; fl <= 4; fl++)
            {
                float y = G + (fl - 2) * fh + .8f;
                Window(mb, x0 + .55f, y, w - 1.1f, 1.5f, 3, railing);
                if (rng.NextDouble() < .5) AC(mb, x0 + w * .5f - .4f, y - .85f);
            }
        }
        for (int i = 0; i <= n; i++) mb.Box(sbCharcoal, i * w - .22f, 0f, -.3f, i * w + .22f, G + fh, .4f);   // piers between the houses
        Skirt(mb, sbTileRoof, -.3f, L + .3f, G + fh, .9f, .45f);
        Skirt(mb, sbTileRoof, -.3f, L + .3f, G + 2 * fh, .8f, .4f);
        Hip(mb, sbTileRoof, -.7f, L + .7f, -.8f, D + .6f, top, .45f);
        // the east end wall: a few windows
        WinRows(mb, Face(1, L, D), G, fh, 2, 4, Spread(1f, D - 1f, 2), 1.2f, 1.4f, railing, 1, .4f);
        Finish(b, top);
    }

    // 22.39.14: a colourful corrugated fence along 公园路 and behind it a large two-storey cream house with a big gable
    // (white lines on it) facing the street and a pale grey-green roof.
    static void BuildGabledHallAndFence(Transform g)
    {
        var b = ParkHouse(g, "米色山牆大屋", 59.5f, 74.5f, 14f, -206f);
        var mb = b.Mb; float L = b.L, D = b.D;
        float eave = 6.2f, ridge = eave + L * .5f * .55f;
        mb.Box(sbHall, 0f, 0f, 0f, L, eave, D);
        mb.Box(sbHall, -.05f, 0f, -.05f, L + .05f, .8f, D + .05f);
        // front and back gables
        foreach (var f in new[] { 0, 3 })
        {
            mb.Push(Face(f, L, D));
            mb.TriFacing(sbHall, new(0f, eave, 0f), new(L * .5f, ridge, 0f), new(L, eave, 0f), Vector3.back);
            mb.Pop();
        }
        Stroke(mb, trim, new Vector2(.6f, eave - .2f), new Vector2(L * .5f, ridge - .6f), .14f);
        Stroke(mb, trim, new Vector2(L * .5f, ridge - .6f), new Vector2(L - .6f, eave - .2f), .14f);
        Stroke(mb, trim, new Vector2(L * .5f - 2.5f, .9f), new Vector2(L * .5f, eave - .6f), .12f);
        Stroke(mb, trim, new Vector2(L * .5f, eave - .6f), new Vector2(L * .5f + 2.5f, .9f), .12f);
        mb.Box(trim, 0f, eave - .15f, -.05f, L, eave + .05f, 0f);
        Window(mb, L * .5f - .6f, .1f, 1.2f, 2.2f, 2, trim, false);
        // pale roof, overhanging the gables
        Vector3 E0 = new(-.6f, eave - .1f, -.6f), E1 = new(-.6f, eave - .1f, D + .6f), R0 = new(L * .5f, ridge + .1f, -.6f), R1 = new(L * .5f, ridge + .1f, D + .6f);
        Vector3 F0 = new(L + .6f, eave - .1f, -.6f), F1 = new(L + .6f, eave - .1f, D + .6f);
        mb.QuadFacing(sbHallRoof, E0, R0, R1, E1, new Vector3(-1f, 1f, 0f));
        mb.QuadFacing(sbHallRoof, R0, F0, F1, R1, new Vector3(1f, 1f, 0f));
        mb.QuadFacing(sbHallRoof, E0, R0, R1, E1, new Vector3(1f, -1f, 0f));
        mb.QuadFacing(sbHallRoof, R0, F0, F1, R1, new Vector3(-1f, -1f, 0f));
        foreach (int f in new[] { 1, 2 })
        {
            mb.Push(Face(f, L, D));
            foreach (var x in Spread(1f, D - 1f, 4)) Window(mb, x - .6f, 3.6f, 1.2f, 1.3f, 2, trim);
            mb.Pop();
        }
        Finish(b, eave);

        // the fence: corrugated sheets in pastel colours along the street
        var fm = new MB();
        var cols = new[] { panelMint, panelSky, wallWhite, panelPink, sbFenceYellow, panelGreen, panelSky, wallWhite };
        float fx0 = 58.6f, fx1 = 76f, fz = ParkFrontZ + .1f;
        int k = 0;
        for (float x = fx0; x < fx1 - .01f; x += 1.8f, k++)
        {
            float x1 = Mathf.Min(x + 1.8f, fx1);
            fm.Corrugated(cols[k % cols.Length], new Vector3(x, 0f, fz), Vector3.right, x1 - x, Vector3.up, 2.2f, Vector3.forward, .2f, .03f);
            fm.Corrugated(cols[k % cols.Length], new Vector3(x1, 0f, fz - .04f), Vector3.left, x1 - x, Vector3.up, 2.2f, Vector3.back, .2f, .03f);
        }
        fm.Box(steel, fx0, 2.15f, fz - .06f, fx1, 2.25f, fz + .06f);
        for (float x = fx0; x <= fx1 + .01f; x += 3.6f) fm.Box(steel, x - .04f, 0f, fz - .1f, x + .04f, 2.3f, fz - .02f);
        var fence = Solid(g, "彩色鐵皮圍籬", fm, false);
        var fc = fence.AddComponent<BoxCollider>();
        fc.center = new Vector3((fx0 + fx1) * .5f, 1.1f, fz - .02f);
        fc.size = new Vector3(fx1 - fx0, 2.2f, .2f);
    }

    // 22.39.14: a salmon six-storey block set back from the street behind a white wall, with balconies, window bars,
    // and a flat roof floating on posts over the roof terrace; a tall pine in front.
    static void BuildSalmonSix(Transform g)
    {
        var b = ParkHouse(g, "鮭魚色六樓", 76.8f, 92f, 12f, -204.5f);
        var mb = b.Mb; float L = b.L, D = b.D;
        var s = new Apt { Floors = 6, G = 3.2f, Fh = 3f, Wall = sbSalmon, Base = sbSalmonDeep, Band = sbSalmonDeep, Frame = railing,
                          Bays = 4, SideBays = 3, WinW = 1.2f, WinH = 1.4f, Style = 1, Ac = .55f };
        float top = AptBody(b, s);
        Garage(mb, .5f, 4.5f);
        Garage(mb, L - 4.5f, L - .5f);
        GlassFront(mb, 6f, L - 6f, 0f, 2.6f, -.02f, 1.1f);
        // balconies in the middle two bays
        for (int fl = 2; fl <= 6; fl++)
        {
            float y = s.G + (fl - 2) * s.Fh;
            mb.Box(sbSalmonDeep, L * .5f - 3.2f, y - .12f, -1f, L * .5f + 3.2f, y + .05f, 0f);
            Railing(mb, L * .5f - 3.2f, L * .5f + 3.2f, y + .05f, -.95f, 1f, .08f, .15f, steel);
        }
        // roof terrace under a flat roof on posts
        Parapet(mb, sbSalmon, L, D, top + .2f, 1f);
        mb.Box(sbSalmonDeep, 1f, top, D - 4.5f, 5f, top + 2.6f, D - .5f);
        mb.Box(roofGrey, -.8f, top + 3.4f, -.8f, L + .8f, top + 3.55f, D + .8f);
        foreach (var px in Spread(0f, L, 4)) foreach (var pz in new[] { .2f, D - .2f })
            mb.Box(steel, px - .07f, top + .2f, pz - .07f, px + .07f, top + 3.4f, pz + .07f);
        Finish(b, top);

        // white wall and gate along 公園路, a pale pink gate box
        var wm = new MB();
        float wz = ParkFrontZ - .1f;
        wm.Box(wallWhite, 76.8f, 0f, wz - .2f, 85f, 1.3f, wz);
        wm.Box(wallWhite, 88f, 0f, wz - .2f, 92f, 1.3f, wz);
        wm.Box(wallWhite, 84.6f, 0f, wz - .4f, 85.2f, 2.6f, wz + .2f);
        wm.Box(wallWhite, 87.8f, 0f, wz - .4f, 88.4f, 2.6f, wz + .2f);
        wm.Box(sbCanopy, 84.4f, 2.6f, wz - .6f, 88.6f, 2.75f, wz + .4f);
        wm.Box(panelPink, 82f, 0f, wz - .25f, 83.8f, 1.9f, wz - .2f);
        var wall = Solid(g, "鮭魚色六樓_圍牆", wm, false);
        foreach (var (x0, x1) in new[] { (76.8f, 85.2f), (87.8f, 92f) })
        {
            var c = wall.AddComponent<BoxCollider>();
            c.center = new Vector3((x0 + x1) * .5f, .65f, wz - .1f);
            c.size = new Vector3(x1 - x0, 1.3f, .3f);
        }
        Pine(g, "松樹", new Vector3(80.5f, 0f, -203.2f), 14f);
    }

    // a tall pine: a trunk and tiers of dark needles
    static void Pine(Transform g, string name, Vector3 at, float h)
    {
        var mb = new MB();
        mb.Box(sbBark, at.x - .18f, 0f, at.z - .18f, at.x + .18f, h * .9f, at.z + .18f);
        int tiers = 9;
        for (int i = 0; i < tiers; i++)
        {
            float t = (float)i / (tiers - 1), y = Mathf.Lerp(2.4f, h - 1.2f, t), r = Mathf.Lerp(2.1f, .5f, t);
            for (int k = 0; k < 2; k++)
            {
                mb.Push(Matrix4x4.TRS(new Vector3(at.x, y, at.z), Quaternion.Euler(0f, 45f * k + i * 17f, 0f), Vector3.one));
                mb.TriFacing(sbPine, new(-r, 0f, 0f), new(0f, 1.6f, 0f), new(r, 0f, 0f), Vector3.back);
                mb.TriFacing(sbPine, new(r, 0f, 0f), new(0f, 1.6f, 0f), new(-r, 0f, 0f), Vector3.forward);
                mb.TriFacing(sbPine, new(0f, 0f, -r), new(0f, 1.6f, 0f), new(0f, 0f, r), Vector3.left);
                mb.TriFacing(sbPine, new(0f, 0f, r), new(0f, 1.6f, 0f), new(0f, 0f, -r), Vector3.right);
                mb.Pop();
            }
        }
        var go = Solid(g, name, mb, false);
        var c = go.AddComponent<CapsuleCollider>();
        c.center = new Vector3(at.x, 1.5f, at.z); c.radius = .25f; c.height = 3f;
    }

    // 22.39.14 / 22.41.23: a beige-grey tiled four-storey with white window bars and gable-shaped mouldings over the windows.
    static void BuildGableMotifBlock(Transform g)
    {
        var b = ParkHouse(g, "米色山牆窗飾四樓", 92.8f, 104.6f, 13f, -201.4f);
        var mb = b.Mb; float L = b.L, D = b.D;
        var s = new Apt { Floors = 4, G = 3.3f, Fh = 3.1f, Wall = sbBeige, Base = sbBeige, Band = sbBeigeLine, Frame = railing,
                          Bays = 3, SideBays = 3, WinW = 1.6f, WinH = 1.5f, Style = 1, Ac = .4f };
        float top = AptBody(b, s);
        TileLines(mb, L, D, s.G, top);
        foreach (var x in Spread(0f, L, 3))
            for (int fl = 2; fl <= 4; fl++)
            {
                float y = s.G + (fl - 2) * s.Fh + .85f + s.WinH + .2f;
                Stroke(mb, sbBeigeLine, new Vector2(x - 1.1f, y), new Vector2(x, y + .55f), .1f, -.06f);
                Stroke(mb, sbBeigeLine, new Vector2(x, y + .55f), new Vector2(x + 1.1f, y), .1f, -.06f);
            }
        Garage(mb, .4f, 5.4f, 2.8f, railing);
        Garage(mb, 6.2f, L - .4f, 2.8f, railing);
        Parapet(mb, sbBeige, L, D, top + .2f, .8f);
        RoofHut(mb, sbBeige, L - 4.2f, D - 4.4f, top + .2f);
        Finish(b, top);
    }

    // tile grout lines over the front and the two ends of a tiled block
    static void TileLines(MB mb, float L, float D, float y0, float y1, float step = 1.2f)
    {
        for (int f = 0; f < 3; f++)
        {
            float W = FaceWidth(f, L, D);
            mb.Push(Face(f, L, D));
            for (float y = y0 + step; y < y1 - .2f; y += step) mb.Box(sbBeigeLine, 0f, y - .02f, -.015f, W, y + .02f, 0f);
            for (float x = step; x < W - .2f; x += step) mb.Box(sbBeigeLine, x - .02f, y0, -.015f, x + .02f, y1, 0f);
            mb.Pop();
        }
    }

    // 瀚澤學生宿舍 (from the satellite view only): a long five-storey dormitory, windows with air conditioners all along.
    static void BuildDorm(Transform g)
    {
        var b = ParkHouse(g, "瀚澤學生宿舍", 106.2f, BlockEastX, 14f, -201.3f);
        var mb = b.Mb; float L = b.L, D = b.D;
        var s = new Apt { Floors = 5, G = 3.4f, Fh = 3f, Wall = sbDorm, Base = greyTile, Band = trim, Pier = trim, Frame = steel,
                          Bays = 10, SideBays = 4, WinW = 1.3f, WinH = 1.4f, Style = 1, Ac = .7f };
        float top = AptBody(b, s);
        for (int k = 0; k < 5; k++) Garage(mb, 1f + k * 3.4f, 4f + k * 3.4f, 2.8f, railing);
        GlassFront(mb, L - 13f, L - 7f, 0f, 2.8f, -.02f, 1.2f);
        mb.Box(sbCanopy, L - 13.4f, 2.9f, -1.6f, L - 6.6f, 3.05f, 0f);
        Parapet(mb, sbDorm, L, D, top + .2f, 1f);
        RoofHut(mb, sbDorm, L * .5f - 1.6f, D - 4.2f, top + .2f);
        Finish(b, top);
    }

    // ───────────────────────── 三興路 (north side) ─────────────────────────

    // 22.41.23: a pale blue-grey four-storey with darker frames round the front, small barred windows, and a dark corrugated
    // carport canopy over its yard.
    static void BuildBlueGreyBlock(Transform g)
    {
        var b = SanxingHouse(g, "淺藍灰四樓", 56.4f, 70f, 13f, -228f);
        var mb = b.Mb; float L = b.L, D = b.D;
        var s = new Apt { Floors = 4, G = 3.2f, Fh = 3.1f, Wall = sbBlueGrey, Base = sbBlueGrey, Band = null, Frame = steel,
                          Bays = 4, SideBays = 4, WinW = 1f, WinH = 1.4f, Style = 1, Ac = .3f };
        float top = AptBody(b, s);
        mb.Box(sbBlueGreyDark, -.1f, s.G, -.25f, 1.2f, top, 0f);
        mb.Box(sbBlueGreyDark, L - 1.2f, s.G, -.25f, L + .1f, top, 0f);
        mb.Box(sbBlueGreyDark, -.1f, top - 1f, -.25f, L + .1f, top, 0f);
        mb.Box(sbBlueGreyDark, -.1f, top - .2f, -.15f, L + .1f, top + 1.2f, D + .1f);      // dark grey top floor band
        mb.Box(roofGrey, -.3f, top + 1.2f, -.3f, L + .3f, top + 1.35f, D + .3f);
        GlassFront(mb, 1f, 4f, 0f, 2.6f, -.02f, 1f);
        Garage(mb, 5f, L - .6f, 2.8f, railing);
        // carport: corrugated dark roof on posts out to the yard's front wall
        float cz = SanxingFrontZ - -228f + .2f;   // local z of the yard's front (negative: local z points north)
        mb.Corrugated(roofGrey, new Vector3(-.2f, 2.9f, cz), Vector3.right, L + .4f, new Vector3(0f, .25f, -cz), new Vector3(0f, .25f, -cz).magnitude, new Vector3(0f, 1f, -.08f).normalized, .25f, .04f, true);
        foreach (var px in Spread(0f, L, 4)) mb.Box(steel, px - .06f, 0f, cz - .06f, px + .06f, 2.9f, cz + .06f);
        mb.Box(wallWhite, -.2f, 0f, cz - .2f, 4f, 1f, cz);
        Finish(b, top + 1.2f);
    }

    // 22.41.23: a pink four-storey house: pink brick lower floors, a glass sunroom with a red tile roof on the first floor,
    // pink tiles and a beige band above, a small tiled gable on top; a red wrought-iron gate under a green arched canopy.
    static void BuildPinkHouse(Transform g)
    {
        var b = SanxingHouse(g, "粉紅磚四樓", 70.6f, 79.4f, 12f, -228.6f);
        var mb = b.Mb; float L = b.L, D = b.D;
        float G = 3.2f, fh = 3f, top = G + 3 * fh;
        mb.Box(sbPinkBrick, 0f, 0f, 0f, L, G + fh, D);
        mb.Box(sbPinkTile, 0f, G + fh, 0f, L, top, D);
        mb.Box(beigeTile, -.05f, G + 2 * fh + .2f, -.08f, L + .05f, G + 2 * fh + 1f, D + .05f);
        for (float y = .4f; y < G + fh; y += .6f) mb.Box(sbPinkTile, -.02f, y, -.02f, L + .02f, y + .05f, 0f);   // brick courses
        GlassFront(mb, .6f, 2.8f, 0f, 2.6f, -.02f, 1.1f);
        ShutterDoor(mb, 3.2f, L - .6f, 0f, 2.7f, -.02f);
        // sunroom on the first floor, sticking out over the yard
        float sx0 = .8f, sx1 = L - 1.2f, sd = 1.3f, y0 = G;
        mb.Box(sbPinkBrick, sx0, y0 - .1f, -sd, sx1, y0 + .9f, 0f);
        mb.Quad(glass, new(sx0, y0 + .9f, -sd - .01f), new(sx0, y0 + 2.4f, -sd - .01f), new(sx1, y0 + 2.4f, -sd - .01f), new(sx1, y0 + .9f, -sd - .01f));
        for (float mx = sx0; mx <= sx1 + .01f; mx += (sx1 - sx0) / 6f) mb.Box(railing, mx - .04f, y0 + .9f, -sd - .06f, mx + .04f, y0 + 2.4f, -sd + .02f);
        mb.Box(railing, sx0, y0 + 2.35f, -sd - .06f, sx1, y0 + 2.45f, 0f);
        Skirt(mb, yRoofRed, sx0 - .3f, sx1 + .3f, y0 + 2.45f, sd + .4f, .55f);
        // windows upstairs
        WinRows(mb, Face(0, L, D), G, fh, 3, 4, Spread(0f, L, 2), 1.4f, 1.4f, trim, 0, .6f);
        foreach (int f in new[] { 1, 2 }) WinRows(mb, Face(f, L, D), G, fh, 2, 4, Spread(1f, D - 1f, 3), 1f, 1.3f, trim, 0, .4f);
        // tiled gable roof on top (ridge across the front)
        float ridge = top + 2.2f;
        mb.TriFacing(sbPinkTile, new(0f, top, .1f), new(L * .5f, ridge, .1f), new(L, top, .1f), Vector3.back);
        mb.Box(beigeTile, L * .5f - .9f, top + .3f, .05f, L * .5f + .9f, top + 1.2f, .1f);
        Vector3 E0 = new(-.5f, top - .1f, -.5f), E1 = new(-.5f, top - .1f, D + .5f), R0 = new(L * .5f, ridge + .1f, -.5f), R1 = new(L * .5f, ridge + .1f, D + .5f);
        Vector3 F0 = new(L + .5f, top - .1f, -.5f), F1 = new(L + .5f, top - .1f, D + .5f);
        mb.QuadFacing(sbTileRoof, E0, R0, R1, E1, new Vector3(-1f, 1f, 0f));
        mb.QuadFacing(sbTileRoof, R0, F0, F1, R1, new Vector3(1f, 1f, 0f));
        mb.QuadFacing(sbTileRoof, E0, R0, R1, E1, new Vector3(1f, -1f, 0f));
        mb.QuadFacing(sbTileRoof, R0, F0, F1, R1, new Vector3(-1f, -1f, 0f));
        // yard wall with a red gate, under a green arched canopy
        float gz = SanxingFrontZ - -228.6f + .15f;
        mb.Box(beigeTile, -.2f, 0f, gz - .2f, 1f, 1.6f, gz);
        mb.Box(beigeTile, L - 1.2f, 0f, gz - .2f, L + .2f, 1.6f, gz);
        foreach (var px in new[] { 1f, L - 1.2f }) mb.Box(beigeTile, px - .25f, 0f, gz - .3f, px + .25f, 2.1f, gz + .1f);
        mb.Box(sbRedGate, 1.25f, .05f, gz - .14f, L - 1.45f, 1.9f, gz - .08f);
        for (float x = 1.5f; x < L - 1.5f; x += .45f)
            mb.ArchRing(goldText, x + .2f, 1.3f, .18f, .04f, gz - .2f, .06f, 8);
        float zc = gz * .5f, rz = -gz * .5f + .1f;
        Vector3 P(float a, float x) => new(x, 2.5f + Mathf.Sin(a) * .5f, zc + Mathf.Cos(a) * rz);
        for (int k = 0; k < 10; k++)
        {
            float a0 = Mathf.PI * k / 10f, a1 = Mathf.PI * (k + 1) / 10f;
            mb.QuadFacing(sbCanopy, P(a0, -.3f), P(a1, -.3f), P(a1, L + .3f), P(a0, L + .3f), Vector3.up);
            mb.QuadFacing(sbCanopy, P(a0, -.3f), P(a1, -.3f), P(a1, L + .3f), P(a0, L + .3f), Vector3.down);
        }
        Finish(b, top);
        var gc = b.Go.AddComponent<BoxCollider>();
        gc.center = new Vector3(L * .5f, .95f, gz - .1f);
        gc.size = new Vector3(L + .4f, 1.9f, .3f);
    }

    // 22.41.23 (right) / 22.42.02: a beige tiled five-storey with white window bars and a grey-green tile skirt round the top.
    static void BuildBeigeTileBlock(Transform g)
    {
        var b = SanxingHouse(g, "米色磁磚五樓", 80.2f, 94.4f, 13f);
        var mb = b.Mb; float L = b.L, D = b.D;
        var s = new Apt { Floors = 5, G = 3.3f, Fh = 3f, Wall = sbBeige, Base = greyTile, Band = trim, Frame = railing,
                          Bays = 3, SideBays = 3, WinW = 1.7f, WinH = 1.5f, Style = 1, Ac = .45f };
        float top = AptBody(b, s);
        TileLines(mb, L, D, s.G, top);
        Garage(mb, .5f, 6.5f, 2.8f, railing);
        GlassFront(mb, 7.5f, L - .6f, 0f, 2.7f, -.02f, 1.2f);
        Skirt(mb, sbTileRoof, -.4f, L + .4f, top + .2f, .9f, .5f);
        Parapet(mb, sbBeige, L, D, top + .2f, .9f);
        RoofHut(mb, sbBeige, 1f, D - 4.4f, top + .2f);
        Finish(b, top);
    }

    // 米蘭 (from the satellite view only): a wide five-storey block with balconies and a dark tiled hip roof.
    static void BuildMilan(Transform g)
    {
        var b = SanxingHouse(g, "米蘭", 96f, 119.8f, 15f);
        var mb = b.Mb; float L = b.L, D = b.D;
        var s = new Apt { Floors = 5, G = 3.4f, Fh = 3f, Wall = sbMilan, Base = darkTile, Band = greyTile, Frame = steel,
                          Bays = 6, SideBays = 4, WinW = 1.4f, WinH = 1.5f, Style = 0, Ac = .5f };
        float top = AptBody(b, s);
        for (int k = 0; k < 4; k++) Garage(mb, .6f + k * 3.6f, 3.9f + k * 3.6f, 2.8f, railing);
        GlassFront(mb, L - 8.5f, L - .6f, 0f, 2.8f, -.02f, 1.3f);
        foreach (var cx in Spread(0f, L, 3))
            for (int fl = 2; fl <= 5; fl++)
            {
                float y = s.G + (fl - 2) * s.Fh;
                mb.Box(greyTile, cx - 2.6f, y - .12f, -1.1f, cx + 2.6f, y + .05f, 0f);
                Railing(mb, cx - 2.6f, cx + 2.6f, y + .05f, -1.05f, 1f, .08f, .15f, railing);
            }
        Hip(mb, roofTile, -.8f, L + .8f, -.8f, D + .8f, top + .2f, .4f);
        Finish(b, top);
    }

    // 22.42.02: a salmon seven-storey with white window cages, a grey ground floor, a little room and water tank on the roof
    // under a wide-eaved dark tile roof.
    static void BuildSalmonSeven(Transform g)
    {
        var b = SanxingHouse(g, "鮭魚色七樓", 121.4f, BlockEastX, 15f);
        var mb = b.Mb; float L = b.L, D = b.D;
        var s = new Apt { Floors = 7, G = 3.4f, Fh = 3f, Wall = sbSalmonDeep, Base = sbGreyWall, Band = sbSalmon, Frame = railing,
                          Bays = 4, SideBays = 4, WinW = 1.4f, WinH = 1.5f, Style = 2, Ac = .5f };
        float top = AptBody(b, s);
        Garage(mb, .5f, 5.5f, 2.8f, railing);
        Garage(mb, 6f, 11f, 2.8f, railing);
        GlassFront(mb, 11.6f, L - .5f, 0f, 2.7f, -.02f, 1.1f);
        mb.Box(roofGrey, -.2f, 2.95f, -1.4f, L + .2f, 3.1f, 0f);
        Hip(mb, roofTile, -1.2f, L + 1.2f, -1.2f, D + 1.2f, top + .2f, .3f);
        mb.Box(sbSalmon, L * .5f - 2f, top + 1.2f, D * .5f - 1.5f, L * .5f + 2f, top + 4f, D * .5f + 2f);
        mb.Box(roofTile, L * .5f - 2.4f, top + 4f, D * .5f - 1.9f, L * .5f + 2.4f, top + 4.2f, D * .5f + 2.4f);
        mb.Box(steel, L * .5f + 2.3f, top + 1.5f, D * .5f, L * .5f + 3.5f, top + 2.9f, D * .5f + 1.2f);
        Finish(b, top);
    }

    // ───────────────────────── grounds ─────────────────────────

    // concrete aprons from the asphalt to the house fronts on both streets, the yards in front of the set-back houses,
    // the weedy lot east of the Hi-Life tower with its low block wall, scooters parked along the fronts.
    static void BuildBlockGrounds(Transform g)
    {
        var mb = new MB();
        const float y = .05f;
        mb.Box(concrete, 31.4f, 0f, ParkFrontZ, BlockEastX, y, ParkEdgeZ);                       // 公園路
        mb.Box(concrete, 16.5f, 0f, -201.8f, 31.4f, y, ParkEdgeZ);                                //   the corner tower's yard
        mb.Box(concrete, 76.8f, 0f, -204.5f, 92f, y, ParkFrontZ);                                 //   the salmon six-storey's yard
        mb.Box(concrete, 56f, 0f, SanxingEdgeZ, BlockEastX, y, SanxingFrontZ);                    // 三興路
        mb.Box(concrete, 56.4f, 0f, SanxingFrontZ, 79.4f, y, -228f);                              //   yards of the two set-back houses
        // weedy lot east of the Hi-Life tower, behind a low block wall
        var lot = new MB();
        float lx0 = 39.6f, lx1 = 56f, lz0 = SanxingFrontZ, lz1 = -214.6f;
        lot.Box(grassLot, lx0, 0f, lz0, lx1, .04f, lz1);
        for (int i = 0; i < 22; i++)
        {
            float wx = R(lx0 + .5f, lx1 - .5f), wz = R(lz0 + 1f, lz1 - .5f), s = R(.5f, 1.3f);
            lot.Push(Matrix4x4.TRS(new Vector3(wx, .25f * s, wz), Quaternion.Euler(R(-10f, 10f), R(0f, 90f), 45f), Vector3.one * s));
            lot.Box(leaf, -.4f, -.4f, -.4f, .4f, .4f, .4f);
            lot.Pop();
        }
        lot.Box(concrete, 36.5f, 0f, SanxingEdgeZ, lx1, y, lz0);   // from the Hi-Life's own apron
        lot.Box(concrete, lx0, 0f, lz0, lx1, .9f, lz0 + .2f);
        for (float x = lx0; x <= lx1; x += 3f) lot.Box(concrete, x - .15f, 0f, lz0 - .05f, x + .15f, 1.1f, lz0 + .25f);
        Solid(g, "前庭_街區", mb, false);
        var lotGo = Solid(g, "空地_萊爾富東側", lot, false);
        var lc = lotGo.AddComponent<BoxCollider>();
        lc.center = new Vector3((lx0 + lx1) * .5f, .45f, lz0 + .1f);
        lc.size = new Vector3(lx1 - lx0, .9f, .3f);

        var scooter = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Scooter.prefab");
        if (scooter)
            foreach (var (sx, sz, yaw) in new[] { (60f, -229.6f, 170f), (61f, -229.6f, 175f), (62.1f, -229.5f, 168f), (72f, -230.3f, 180f),
                                                  (83f, -231.75f, 0f), (84f, -231.75f, 5f), (100f, -231.75f, 0f), (101.1f, -231.75f, -6f),
                                                  (126f, -231.75f, 0f), (127f, -231.75f, 4f), (128.1f, -231.75f, 0f),
                                                  (36f, -200.4f, 180f), (37f, -200.4f, 176f), (95f, -200.4f, 180f), (110f, -200.4f, 184f), (111.1f, -200.4f, 180f) })
                Place(scooter, g, new Vector3(sx, y, sz), yaw, 1f);
    }
}
