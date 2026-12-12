using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// 裕農路以西那一塊（大學路南側、裕農路西側的 L 形店面，L 裡面的嘉義富野渡假酒店），
/// 店面依 Google 地圖空拍（Reference/Screenshot 2026-12-12 at 22.12.49、22.13.56、22.14.10、22.14.31：店名、位置、
/// 開間寬度、屋頂），飯店依 Apple 地圖空拍（… 2026-12-07 at 23.41.04）與飯店照片（… 23.43.38，從升學路那側的空地拍）。
/// 店面沒有街景照片：樓層數（4 層）、米白色立面與招牌配色是推測的。
/// 只重建這一區：Tools → 神農路 → 重建裕農路以西店面與富野渡假酒店
/// </summary>
public static partial class ShennongShopsBuilder
{
    const string YunongGroupName = "Y1_裕農路以西_L形店面與富野渡假酒店";

    // Daxue Rd's frame, as in DistrictRoadsBuilder: x' along the road (east-south-east), z' across (0 = south kerb face).
    static readonly float YS = Mathf.Sin(20f * Mathf.Deg2Rad), YC = Mathf.Cos(20f * Mathf.Deg2Rad);
    static Vector2 YDW(float xp, float zp) => new(xp * YC + zp * YS, 150f - xp * YS + zp * YC);
    static float YZOnDaxue(float x, float zp) => 150f + (zp - x * YS) / YC;   // world z of the point on line z' at x

    // the sidewalk edges round the block (DistrictRoadsBuilder's roads)
    const float YDaxueFront = -4.25f;      // z' of Daxue Rd's south sidewalk edge
    const float YYunongFront = -183.75f;   // x of Yunong Rd's west sidewalk edge
    const float YWenxueEdge = 84.25f;      // z of Wenxue Rd's north sidewalk edge
    const float YShengxueEdge = -295.25f;  // x' of Shengxue Rd's east sidewalk edge
    const float YSx1Edge = -231.15f;       // x of Shengxue 1st St's east sidewalk edge (its N–S leg)
    const float YSx1EdgeZp = -50.75f;      // z' of its north sidewalk edge (the leg along Daxue Rd)

    // the shop rows: 4-storey townhouses 13.5 m deep, red tiled hip roofs behind a parapet (aerial)
    const float YRowD = 13.5f, YCornerZ = 199f;
    const float YG = 4.2f, YFH = 3.2f;
    const int YFloors = 4;
    static float YEave => YG + (YFloors - 1) * YFH;
    const float YParapet = .6f;   // the front wall rises this far over the eaves (low enough to see the red roofs)
    // the Daxue row ends (east) where its back meets the Yunong row's back
    static float YRowEastXp => (YYunongFront - YRowD - (YDaxueFront - YRowD) * YS) / YC;

    // the hotel: a 7-storey block along Shengxue 1st St (6 m forecourt), a 5-storey wing along the street's leg parallel
    // to Daxue Rd; between them and the shops a service yard
    const float HFrontX = -225f, HBackX = -208.5f, HSouthZ = 85f;
    const float HWingFront = -44.75f, HWingBack = -28.25f, HWingWest = -293f;
    const float HG = 4.5f, HFH = 3.2f;
    static float HBlockNorthZ => YZOnDaxue(HBackX, HWingBack);   // the block's back meets the wing's back here

    static Material yCream, yWhite, yRoofRed, yDeck, yTan, acGrey, hCream, hWhite, hOrnament, hSolar, hPave, hYard, hOrange,
        palmTrunk, palmLeaf, smRed, mwdGreen, potRed, goldText;

    static void LoadYunongMaterials()
    {
        yCream = Mat("Shop_YunongCream", C(0xE9E1CF), .15f);
        yWhite = Mat("Shop_YunongWhite", C(0xF4F1EA), .15f);
        yRoofRed = Mat("Shop_RoofRedTile", C(0xB0523C), .2f);
        yDeck = Mat("Shop_YunongRoofDeck", C(0xBDB8B0), .1f);    // 大學路側: flat concrete roofs before and between the red roofs (aerial)
        yTan = Mat("Shop_YunongRoofTan", C(0xCDBDA2), .15f);     //   the back rooms' beige roofs
        acGrey = Mat("Shop_AirConditioner", C(0xD4D5D1), .3f);
        hCream = Mat("Shop_HoyaCream", C(0xEDE5D1), .15f);         // 富野渡假酒店: cream walls
        hWhite = Mat("Shop_HoyaWhite", C(0xF8F5EE), .15f);         //   white pilasters, cornices, window frames
        hOrnament = Mat("Shop_HoyaOrnament", C(0x707672), .2f);    //   the square ornament panels beside the windows
        hSolar = Mat("Shop_SolarPanel", C(0x1E2734), .8f, .3f);    //   solar panels over the roof
        hPave = Mat("Shop_HoyaPaving", C(0xCFC8BA), .15f);         //   forecourt
        hYard = Mat("Shop_HoyaYardPaving", C(0x9A9890), .1f);     //   service yard behind ("Paving": the minimap draws it as pavement)
        hOrange = Mat("Shop_HoyaOrange", C(0xEE7A22));
        palmTrunk = Mat("Shop_PalmTrunk", C(0x857A68));
        palmLeaf = Mat("Shop_PalmLeaf", C(0x58714A));
        smRed = Mat("Shop_SimpleMartRed", C(0xE2422B));
        mwdGreen = Mat("Shop_MWDGreen", C(0x1F5A3A));   // 麥味登: dark green (guess, no photo)
        potRed = Mat("Shop_PotRed", C(0x9E1B1B));
        goldText = Mat("Shop_GoldenSpoonGold", C(0xE8C66A));
    }

    // ───────────────────────── menu: rebuild only this group ─────────────────────────

    [MenuItem("Tools/神農路/重建裕農路以西店面與富野渡假酒店")]
    static void YunongMenu()
    {
        try
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
            LoadAssets();
            // the shop font as it is (only the full rebuild refills and freezes it)
            font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath) ?? throw new Exception("找不到 " + FontAssetPath + "，請先執行「建立路邊店家」。");
            meshes.Clear();
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var old = root.transform.Find(YunongGroupName);
                int index = old ? old.GetSiblingIndex() : root.transform.childCount;
                var oldMeshes = old ? old.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh)
                    .Where(m => m && AssetDatabase.GetAssetPath(m) == MeshPath).Distinct().ToList() : new List<Mesh>();
                if (old) Object.DestroyImmediate(old.gameObject);
                var g = Group(YunongGroupName, root.transform);
                g.SetSiblingIndex(index);
                BuildYunongBlock(g);
                var container = AssetDatabase.LoadMainAssetAtPath(MeshPath);
                foreach (var m in oldMeshes) if (m != container) Object.DestroyImmediate(m, true);
                foreach (var m in meshes) AssetDatabase.AddObjectToAsset(m, container);
                AssetDatabase.SaveAssets();
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
                if (!ok) throw new Exception("Prefab 存檔失敗：" + PrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            Debug.Log($"裕農路以西店面與富野渡假酒店完成：{meshes.Count} 個網格（{PrefabPath} → {YunongGroupName}）");
            meshes.Clear();
        }
        catch (Exception e) { EditorUtility.DisplayDialog("裕農路以西店面", e.Message, "OK"); throw; }
    }

    // ───────────────────────── Y1 ─────────────────────────

    static void BuildYunongBlock(Transform g)
    {
        var shared = rng;
        rng = new System.Random(20261207);   // its own numbers: the other groups don't move
        try
        {
            BuildYunongRow(g);
            BuildDaxueRow(g);
            BuildCornerStore(g);
            BuildHotel(g);
            BuildHotelGrounds(g);
        }
        finally { rng = shared; }
    }

    // A building frame anywhere: front-left corner (as seen from the street) and the front's outward normal (x, z).
    // Local x runs left → right along the front, z goes into the building, as in the other builders.
    static Bld NewBldAt(Transform parent, string name, Vector2 frontLeft, Vector2 outward, float L, float D)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(frontLeft.x, 0f, frontLeft.y);
        go.transform.localRotation = Quaternion.LookRotation(new Vector3(-outward.x, 0f, -outward.y));
        return new Bld { Go = go, L = L, D = D };
    }

    // A frame on a face from a to b (building-local x, z), left → right as seen from outside; +z goes inwards.
    static Matrix4x4 FaceFrame(Vector2 a, Vector2 b)
    {
        Vector2 u = (b - a).normalized;
        var m = Matrix4x4.identity;
        m.SetColumn(0, new Vector4(u.x, 0f, u.y, 0f));
        m.SetColumn(1, new Vector4(0f, 1f, 0f, 0f));
        m.SetColumn(2, new Vector4(-u.y, 0f, u.x, 0f));
        m.SetColumn(3, new Vector4(a.x, 0f, a.y, 1f));
        return m;
    }

    static void ColliderBox(Transform parent, string name, Vector3 pos, Quaternion rot, Vector3 min, Vector3 max)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;
        var c = go.AddComponent<BoxCollider>();
        c.center = (min + max) * .5f;
        c.size = max - min;
    }

    // a convex slab (world x, z corners in any order round the outline)
    static void Slab(MB mb, Material m, IList<Vector2> p, float y0, float y1)
    {
        Vector2 c = Vector2.zero;
        foreach (var q in p) c += q;
        c /= p.Count;
        for (int i = 1; i + 1 < p.Count; i++)
            mb.TriFacing(m, new(p[0].x, y1, p[0].y), new(p[i].x, y1, p[i].y), new(p[i + 1].x, y1, p[i + 1].y), Vector3.up);
        for (int i = 0; i < p.Count; i++)
        {
            Vector2 a = p[i], b = p[(i + 1) % p.Count], mid = (a + b) * .5f - c;
            mb.QuadFacing(m, new(a.x, y0, a.y), new(a.x, y1, a.y), new(b.x, y1, b.y), new(b.x, y0, b.y), new Vector3(mid.x, 0f, mid.y));
        }
    }

    // a window flat on a wall (frame, pane, one mullion)
    static void SimpleWin(MB mb, float x, float y, float w, float h, Material frame)
    {
        mb.Box(frame, x - .1f, y - .1f, -.04f, x + w + .1f, y + h + .1f, 0f, false);
        mb.Quad(glass, new(x, y, -.045f), new(x, y + h, -.045f), new(x + w, y + h, -.045f), new(x + w, y, -.045f));
        mb.Box(frame, x + w * .5f - .03f, y, -.07f, x + w * .5f + .03f, y + h, -.045f, false);
    }

    // A hip roof over x0..x1, z0..z1 (deeper than wide: the ridge runs along z), eaves at y, overhanging at the back.
    static void HipRoof(MB mb, Material m, float x0, float x1, float z0, float z1, float y, float pitch = .9f, float overhang = .4f)
    {
        z1 += overhang;
        float hw = (x1 - x0) * .5f, cx = (x0 + x1) * .5f, yr = y + hw * pitch;
        Vector3 A = new(x0, y, z0), B = new(x1, y, z0), Cc = new(x1, y, z1), Dd = new(x0, y, z1);
        Vector3 R0 = new(cx, yr, z0 + hw), R1 = new(cx, yr, z1 - hw);
        mb.TriFacing(m, A, R0, B, new Vector3(0f, 1f, -1f));
        mb.TriFacing(m, Cc, R1, Dd, new Vector3(0f, 1f, 1f));
        mb.QuadFacing(m, Dd, R1, R0, A, new Vector3(-1f, 1f, 0f));
        mb.QuadFacing(m, B, R0, R1, Cc, new Vector3(1f, 1f, 0f));
        mb.QuadFacing(m, A, B, Cc, Dd, Vector3.down);
        mb.Box(m, cx - .12f, yr - .08f, z0 + hw, cx + .12f, yr + .1f, z1 - hw);   // ridge tiles
    }

    // ───────────────────────── the townhouse rows ─────────────────────────

    sealed class YU
    {
        public float W;
        public Front Front;
        public string Sign;
        public Material SignMat, Pane, Shutter;
        public Color SignCol = Color.white;
        public Action<Bld, Matrix4x4, float, float> Fascia;   // a chain store's own sign band over x0 .. x1 (instead of the board)
        public YU(float w, Front f, string sign = null, Material signMat = null, Color? col = null, Material pane = null, Material shutterMat = null)
        { W = w; Front = f; Sign = sign; SignMat = signMat; SignCol = col ?? Color.white; Pane = pane; Shutter = shutterMat; }
    }

    const float YSignY0 = 3.15f, YSignY1 = YG - .1f;   // the sign band over the shop fronts

    // One unit's street front (in frame f, x0 .. x0 + w): shop front with a canopy and a sign board, three floors
    // of windows with air conditioners, a parapet hiding the foot of the roof.
    static void TownFacade(Bld b, Matrix4x4 f, float x0, float w, YU u)
    {
        var mb = b.Mb;
        float x1 = x0 + w, o0 = x0 + .35f, o1 = x1 - .35f, top = YEave + YParapet;
        const float head = 3f;
        mb.Push(f);
        mb.Box(yWhite, x0, 0f, -.1f, o0, top, .3f);
        mb.Box(yWhite, o1, 0f, -.1f, x1, top, .3f);
        mb.Box(yCream, o0, head, 0f, o1, top, .3f);
        mb.Box(concrete, o0, 0f, 0f, o1, Walk, 3.4f);
        switch (u.Front)
        {
            case Front.Open: OpenFront(mb, o0, o1, Walk, head); break;
            case Front.Shutter: ShutterDoor(mb, o0, o1, Walk, head, .15f, u.Shutter); break;
            case Front.HalfShutter:
            {
                float mid = (o0 + o1) * .5f;
                ShutterDoor(mb, o0, mid, Walk, head, .15f, u.Shutter);
                GlassFront(mb, mid, o1, Walk, head, .3f, 1.3f, u.Pane ?? glass);
                break;
            }
            default: GlassFront(mb, o0, o1, Walk, head, .3f, 1.3f, u.Pane ?? glass); break;
        }
        mb.Box(yWhite, x0, head - .05f, -1f, x1, head + .08f, 0f);      // canopy over the shop front

        int nWin = Mathf.Max(1, Mathf.RoundToInt(w / 4.6f));
        float sw = w / nWin;
        for (int fl = 1; fl < YFloors; fl++)
        {
            float y = YG + (fl - 1) * YFH;
            mb.Box(yWhite, o0, y - .1f, -.12f, o1, y + .06f, 0f);
            for (int k = 0; k < nWin; k++)
            {
                float c = x0 + (k + .5f) * sw, ww = Mathf.Min(sw - 2.6f, 3.2f);
                Window(mb, c - ww * .5f - .3f, y + .85f, ww, 1.6f, 3, yWhite);
                mb.Box(acGrey, c + ww * .5f - .15f, y + .45f, -.45f, c + ww * .5f + .55f, y + .95f, 0f);
            }
        }
        mb.Box(yWhite, o0, YEave - .15f, -.15f, o1, YEave + .1f, 0f);   // cornice line
        mb.Box(yWhite, x0 - .02f, top, -.25f, x1 + .02f, top + .2f, .35f);   // coping
        mb.Pop();
        if (u.Fascia != null) u.Fascia(b, f, o0, o1);
        else if (!string.IsNullOrEmpty(u.Sign) || u.SignMat != null)
            Board(b, u.SignMat ?? signWhite, u.Sign, u.SignCol, o0 + .1f, YSignY0, o1 - .1f, YSignY1, -.18f, f, pad: .1f);
    }

    // 7-ELEVEN's sign band, as on its Shennong Rd building: white, red / green / orange stripes, the mark on a raised
    // panel in the middle.
    static void SevenFascia(Bld b, Matrix4x4 f, float x0, float x1)
    {
        var mb = b.Mb;
        float y0 = YSignY0, y1 = YSignY1, z = -.25f, mid = (x0 + x1) * .5f, l0 = mid - .9f, l1 = mid + .9f;
        mb.Push(f);
        mb.Box(signWhite, x0, y0, z, x1, y1, 0f);
        foreach (var (m, s0, s1) in new[] { (s711Red, .13f, .24f), (s711Green, .34f, .54f), (s711Orange, .64f, .75f) })
            foreach (var (a, c) in new[] { (x0, l0), (l1, x1) })
                mb.Quad(m, new(a, y0 + s0, z - .006f), new(a, y0 + s1, z - .006f), new(c, y0 + s1, z - .006f), new(c, y0 + s0, z - .006f));
        mb.Box(signWhite, l0, y0 + .02f, z - .08f, l1, y1 - .02f, z);
        mb.Pop();
        SevenMark(b, f * Matrix4x4.Translate(new Vector3(mid, (y0 + y1) * .5f, z - .08f)), .8f);
    }

    // 全家's sign band, as on its Shennong Rd building: white, a thin blue line, the green band at the top,
    // 「全家 FamilyMart」 in blue.
    static void FamilyFascia(Bld b, Matrix4x4 f, float x0, float x1)
    {
        var mb = b.Mb;
        float y0 = YSignY0, y1 = YSignY1, z = -.25f;
        mb.Push(f);
        mb.Box(signWhite, x0, y0, z, x1, y1, 0f);
        mb.Box(famBlue, x0, y0 + .12f, z - .01f, x1, y0 + .19f, z);
        mb.Box(famGreen, x0, y1 - .3f, z - .01f, x1, y1, z);
        mb.Pop();
        float t0 = y0 + .22f, t1 = y1 - .33f;
        Text(b, "全家 FamilyMart", new Vector3((x0 + x1) * .5f, (t0 + t1) * .5f, z - .022f), new Vector2(x1 - x0 - 1f, t1 - t0), C(0x1F67B1), f, false, 80f);
    }

    // A row of units along the front (x 0..L), the back with windows, end walls (or a shop front on an end facing a
    // street: end1 at x = 0, end2 at x = L), one red hip roof per unit (the aerial).
    // 裕農路 (decks false): the roof covers the whole unit; white coping on the party walls between the roofs.
    // 大學路 (decks true): the roof stands 1 m in from the party walls, behind a flat strip at the front and before
    // the back rooms' beige roofs; flat concrete between the roofs.
    static void TownRow(Bld b, YU[] units, YU end1, YU end2, bool decks)
    {
        var mb = b.Mb;
        float L = b.L, D = b.D, eave = YEave;
        float sum = units.Sum(u => u.W);
        if (Mathf.Abs(sum - L) > .05f) throw new Exception($"{b.Go.name}：店面寬度合計 {sum:0.00} m，與店面排長度 {L:0.00} m 不符");
        mb.Box(yCream, 0f, 0f, D - .3f, L, eave, D);
        if (end1 == null) mb.Box(yCream, 0f, 0f, 0f, .3f, eave, D);
        else TownFacade(b, Face(1, L, D), 0f, D, end1);
        if (end2 == null) mb.Box(yCream, L - .3f, 0f, 0f, L, eave, D);
        else TownFacade(b, Face(2, L, D), 0f, D, end2);

        const float deckFront = 2.2f, deckBack = 2.6f, deckSide = 1f, pitch = .7f;
        float x = 0f;
        for (int i = 0; i < units.Length; i++)
        {
            var u = units[i];
            float x1 = x + u.W;
            TownFacade(b, Matrix4x4.identity, x, u.W, u);
            if (decks)
            {
                mb.Box(yDeck, x, eave - .1f, .3f, x1, eave + .04f, D - deckBack);
                mb.Box(yTan, x, eave - .1f, D - deckBack, x1, eave + .15f, D);
                HipRoof(mb, yRoofRed, x + deckSide, x1 - deckSide, deckFront, D - deckBack, eave + .05f, pitch, 0f);
                if (i > 0) mb.Box(yWhite, x - .12f, eave, .3f, x + .12f, eave + .4f, D);   // low wall on the party line
            }
            else
            {
                HipRoof(mb, yRoofRed, x + .12f, x1 - .12f, .3f, D, eave, pitch);
                if (i > 0) mb.Box(yWhite, x - .12f, eave - .1f, .3f, x + .12f, eave + .3f, D + .4f);
            }
            // back windows
            int n = Mathf.Max(1, Mathf.RoundToInt(u.W / 4.6f));
            float sw = u.W / n;
            mb.Push(Face(3, L, D));
            for (int k = 0; k < n; k++)
            {
                float c = L - x - (k + .5f) * sw;
                SimpleWin(mb, c - .6f, 1.1f, 1.2f, 1.2f, yWhite);
                for (int fl = 1; fl < YFloors; fl++) SimpleWin(mb, c - .9f, YG + (fl - 1) * YFH + .9f, 1.8f, 1.3f, yWhite);
            }
            mb.Pop();
            x = x1;
        }
        Finish(b, Vector3.zero, new Vector3(L, eave + YParapet, D));
    }

    // 裕農路 west side, Wenxue Rd → the corner store (local x runs south → north), one unit per red roof on the aerial
    // (about 11 m each): 麥味登 on the 文學路 corner (a bigger building), 8鍋, (no name), A-bao 阿寶早午餐, (no name),
    // 高點文理短期補習班中正班, 花圓巧芋, 明發影印行, 美廉社 民雄裕農店, 三米藍 (義大利料理) next to the corner store.
    static void BuildYunongRow(Transform g)
    {
        var b = NewBldAt(g, "裕農路側店面", new Vector2(YYunongFront, YWenxueEdge), Vector2.right, YCornerZ - YWenxueEdge, YRowD);
        var white = Color.white;
        const float w = 11.25f;   // after 麥味登's 13.5 m, 9 units fill the row to the corner store
        TownRow(b, new[]
        {
            new YU(13.5f, Front.Glass, "麥味登", mwdGreen, white, storeGlass),
            new YU(w, Front.Glass, "8鍋", potRed, C(0xFFE7A8), storeGlass),
            new YU(w, Front.Shutter, shutterMat: shutterBlue),
            new YU(w, Front.Open, "A-bao 阿寶早午餐", signYellow, C(0x8A3B12)),
            new YU(w, Front.HalfShutter),
            new YU(w, Front.Glass, "高點文理補習班　中正班", signBlue, white, storeGlass),
            new YU(w, Front.Open, "花圓巧芋", signPurple, white),
            new YU(w, Front.Glass, "明發影印行", signWhite, C(0x1D4FA0), storeGlass),
            new YU(w, Front.Glass, "美廉社　Simple Mart", smRed, white, storeGlass),
            new YU(w, Front.Glass, "三米藍　義大利料理", C2(0x1F3F7A), white, storeGlass),
        }, new YU(YRowD, Front.Glass, "麥味登", mwdGreen, white, storeGlass), null, false);
    }

    // 大學路 south side, from the corner store west to Shengxue Rd (local x runs east → west), one unit per red roof
    // on the aerial (about 9.4 m each): 麥香堡, 中正偉文, 百田中西式早午餐, 麻舍24h自助桌遊, 誠石火鍋, 中正蔬果攤,
    // YAMAHA 中正車坊, 123活力早餐屋, 全家 民雄旺萊店; west of 全家 a one-storey 果然有貓 where the aerial shows trees
    // next to 升學路. (The Golden Spoon is on the hotel wing's 升學路 end.)
    const float YDaxueUnit = 9.4f;

    static void BuildDaxueRow(Transform g)
    {
        float xe = YRowEastXp;
        var white = Color.white;
        var units = new[]
        {
            new YU(YDaxueUnit, Front.Open, "麥香堡", signYellow, C(0xC8201B)),
            new YU(YDaxueUnit, Front.Glass, "中正偉文", signWhite, C(0x1D4FA0), storeGlass),
            new YU(YDaxueUnit, Front.Open, "百田中西式早午餐", C2(0xF4E6C0), C(0xB0452A)),
            new YU(YDaxueUnit, Front.Glass, "麻舍24h自助桌遊", signLavender, white, storeGlass),
            new YU(YDaxueUnit, Front.Glass, "誠石火鍋", C2(0x3A2620), C(0xF0C46A), storeGlass),
            new YU(YDaxueUnit, Front.Open, "中正蔬果攤", signGreen, white),
            new YU(YDaxueUnit, Front.Open, "YAMAHA 中正車坊", signBlue, white),
            new YU(YDaxueUnit, Front.Open, "123活力早餐屋", signOrange, white),
            new YU(YDaxueUnit, Front.Glass, pane: storeGlass) { Fascia = FamilyFascia },
        };
        float rowL = units.Sum(u => u.W), lot = xe - YShengxueEdge - rowL;
        if (lot < 4f) throw new Exception($"大學路側店面：升學路那頭只剩 {lot:0.00} m");
        var b = NewBldAt(g, "大學路側店面", YDW(xe, YDaxueFront), new Vector2(YS, YC), rowL, YRowD);
        TownRow(b, units, null, null, true);
        BuildCatShop(g, xe - rowL, lot);
    }

    // 果然有貓 (小菜) at the 升學路 end of the 大學路 row: one storey with planters on its roof (the aerial shows trees
    // there), the shop front on 升學路, a window to 大學路. Local x runs east → west like the row; xp0 = x' of its east
    // side (全家's end wall, so it has no wall of its own there).
    static void BuildCatShop(Transform g, float xp0, float w)
    {
        var b = NewBldAt(g, "果然有貓", YDW(xp0, YDaxueFront), new Vector2(YS, YC), w, YRowD);
        var mb = b.Mb;
        float L = b.L, D = b.D, h = YG, top = h + .8f;
        var ink = C(0x5A3A22);
        var board = C2(0xF2E3C6);
        mb.Box(yCream, 0f, 0f, D - .3f, L, top, D);                 // back wall and parapet
        mb.Box(concrete, 0f, h - .2f, .3f, L - .3f, h, D - .3f);    // roof
        // 大學路 side: a window under a name band
        mb.Box(yWhite, 0f, 0f, -.1f, .35f, top, .3f);
        mb.Box(yWhite, L - .35f, 0f, -.1f, L, top, .3f);
        mb.Box(yCream, .35f, 0f, 0f, L - .35f, .9f, .3f);
        mb.Box(yCream, .35f, 2.9f, 0f, L - .35f, top, .3f);
        GlassFront(mb, .35f, L - .35f, .9f, 2.9f, .15f, 1.4f, storeGlass);
        mb.Box(yWhite, -.02f, top, -.25f, L, top + .15f, .35f);
        Board(b, board, "果然有貓", ink, 1f, 3.05f, L - 1f, 3.95f, -.12f, pad: .08f);
        // 升學路 side (the right end, x = L): an open shop front under a canopy, the name board above it
        var e = Face(2, L, D);
        mb.Push(e);
        mb.Box(yWhite, 0f, 0f, -.1f, .35f, top, .3f);
        mb.Box(yWhite, D - .35f, 0f, -.1f, D, top, .3f);
        mb.Box(yCream, .35f, 3f, 0f, D - .35f, top, .3f);
        mb.Box(concrete, .35f, 0f, 0f, D - .35f, Walk, 3.4f);
        OpenFront(mb, .35f, D - .35f, Walk, 3f);
        mb.Box(yWhite, 0f, 2.95f, -1f, D, 3.08f, 0f);               // canopy
        mb.Box(yWhite, 0f, top, -.25f, D + .02f, top + .15f, .35f);
        mb.Pop();
        Board(b, board, "果然有貓", ink, 1.2f, 3.25f, D - 1.2f, h + .5f, -.15f, e, pad: .1f);
        // planters on the roof
        foreach (var (px, pz, s) in new[] { (1.7f, 2.4f, 1.3f), (4.4f, 4.6f, 1.6f), (2.2f, 8f, 1.5f), (4.9f, 10.8f, 1.2f) })
        {
            float cx = Mathf.Min(px, L - 1.2f);
            mb.Box(concrete, cx - s * .6f, h, pz - s * .6f, cx + s * .6f, h + .45f, pz + s * .6f);
            mb.Box(leaf, cx - s * .52f, h + .45f, pz - s * .52f, cx + s * .52f, h + .45f + s * .8f, pz + s * .52f);
        }
        Finish(b, Vector3.zero, new Vector3(L, top, D));
    }

    // The corner store (7-ELEVEN 中正大學門市 on the Google map) between the two rows: a five-sided plan with shop
    // fronts on Yunong Rd and Daxue Rd and a hipped roof.
    static void BuildCornerStore(Transform g)
    {
        var b = NewBldAt(g, "7-ELEVEN轉角店面", new Vector2(YYunongFront, YCornerZ), Vector2.right, 0f, YRowD);
        var mb = b.Mb;
        Vector2 Loc(Vector2 w) => new(w.y - YCornerZ, YYunongFront - w.x);
        float xe = YRowEastXp, eave = YEave;
        var q = new[]
        {
            Vector2.zero,
            Loc(new Vector2(YYunongFront, YZOnDaxue(YYunongFront, YDaxueFront))),   // the street corner
            Loc(YDW(xe, YDaxueFront)),
            Loc(YDW(xe, YDaxueFront - YRowD)),
            new Vector2(0f, YRowD),
        };
        b.L = q[1].x;
        TownFacade(b, Matrix4x4.identity, 0f, q[1].x, new YU(q[1].x, Front.Glass, pane: storeGlass) { Fascia = SevenFascia });
        float wd = (q[2] - q[1]).magnitude;
        TownFacade(b, FaceFrame(q[1], q[2]), 0f, wd, new YU(wd, Front.Glass, pane: storeGlass) { Fascia = SevenFascia });
        // the back (towards the yard)
        float wb = (q[4] - q[3]).magnitude;
        mb.Push(FaceFrame(q[3], q[4]));
        mb.Box(yCream, 0f, 0f, 0f, wb, eave, .3f);
        for (int fl = 0; fl < YFloors; fl++) SimpleWin(mb, wb * .5f - .7f, fl == 0 ? 1.1f : YG + (fl - 1) * YFH + .9f, 1.4f, 1.3f, yWhite);
        mb.Pop();
        // hipped roof up to a point over the middle
        Vector2 c = Vector2.zero;
        foreach (var p in q) c += p;
        c /= q.Length;
        var apex = new Vector3(c.x, eave + 3.4f, c.y);
        for (int i = 0; i < q.Length; i++)
        {
            Vector2 a = q[i], bb = q[(i + 1) % q.Length];
            mb.TriFacing(yRoofRed, new(a.x, eave, a.y), new(bb.x, eave, bb.y), apex, Vector3.up);
            mb.TriFacing(yRoofRed, new(a.x, eave - .01f, a.y), new(bb.x, eave - .01f, bb.y), new(c.x, eave - .01f, c.y), Vector3.down);
        }
        Finish(b, Vector3.zero, new Vector3(q[1].x, eave + YParapet, YRowD));
        // the wedge on the Daxue side
        Vector2 u = (q[2] - q[1]).normalized;
        ColliderBox(b.T, "Collider_大學路側", new Vector3(q[1].x, 0f, q[1].y), Quaternion.LookRotation(new Vector3(-u.y, 0f, u.x)),
            new Vector3(0f, 0f, 0f), new Vector3(wd, eave + YParapet, 7f));
    }

    // ───────────────────────── 嘉義富野渡假酒店 (HOYA Resort Hotel Chiayi) ─────────────────────────
    // From the photo: cream walls, white pilasters every few bays, windows with a square ornament panel beside each
    // and air conditioners, glass shops on the ground floor under a thin canopy; a 7-storey block (the long side to
    // Shengxue 1st St) and a 5-storey wing; solar panels on steel frames over the roofs; big orange letters
    // 「嘉義富野渡假酒店」 standing on the block's roof at its north end, a yellow banner 「嘉義第一綠能飯店」;
    // a tower one floor higher at the Wenxue Rd end with a small white pavilion on top.

    static void HotelFace(MB mb, Matrix4x4 f, float x0, float x1, int floors, bool shops, bool ornaments)
    {
        float w = x1 - x0, top = HG + (floors - 1) * HFH;
        mb.Push(f);
        if (shops)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(w / 6.4f));
            float cw = w / n;
            for (int i = 0; i < n; i++)
            {
                float c0 = x0 + i * cw;
                mb.Box(hWhite, c0, 0f, -.45f, c0 + .6f, HG - .2f, 0f);
                GlassFront(mb, c0 + .6f, c0 + cw, Walk, HG - 1.15f, -.02f, 1.6f, storeGlass);
            }
            mb.Box(hWhite, x1 - .6f, 0f, -.45f, x1, HG - .2f, 0f);
            mb.Box(hWhite, x0, HG - 1.15f, -1.6f, x1, HG - .95f, 0f);      // canopy
        }
        else
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(w / 4f));
            float cw = w / n;
            for (int i = 0; i < n; i++) SimpleWin(mb, x0 + (i + .5f) * cw - .9f, 1.2f, 1.8f, 1.4f, hWhite);
        }
        mb.Box(hWhite, x0, HG - .2f, -.2f, x1, HG + .05f, 0f);
        int bays = Mathf.Max(1, Mathf.RoundToInt(w / 3.4f));
        float bw = w / bays;
        for (int fl = 1; fl < floors; fl++)
        {
            float y = HG + (fl - 1) * HFH;
            for (int i = 0; i < bays; i++)
            {
                float cx = x0 + (i + .5f) * bw;
                if (ornaments)
                {
                    SimpleWin(mb, cx - 1.15f, y + .7f, 1.25f, 1.8f, hWhite);
                    mb.Box(hWhite, cx + .3f, y + 1f, -.03f, cx + 1.2f, y + 1.9f, 0f, false);
                    mb.Box(hOrnament, cx + .4f, y + 1.1f, -.05f, cx + 1.1f, y + 1.8f, -.03f, false);
                    if ((i * 7 + fl * 3) % 4 == 0) mb.Box(acGrey, cx - 1.05f, y + .2f, -.5f, cx - .25f, y + .65f, 0f);
                }
                else SimpleWin(mb, cx - .7f, y + .8f, 1.4f, 1.6f, hWhite);
            }
        }
        for (int i = 0; i <= bays; i += 4)
        {
            float sx = Mathf.Clamp(x0 + i * bw, x0 + .3f, x1 - .3f);
            mb.Box(hWhite, sx - .3f, HG, -.25f, sx + .3f, top, 0f);
        }
        mb.Pop();
    }

    // cornice and parapet round a roof x0..x1, z0..z1 at height top
    static void HotelParapet(MB mb, float x0, float x1, float z0, float z1, float top)
    {
        mb.Box(hWhite, x0 - .35f, top - .4f, z0 - .35f, x1 + .35f, top, z1 + .35f);
        mb.Box(hCream, x0, top, z0, x1, top + 1.1f, z0 + .3f);
        mb.Box(hCream, x0, top, z1 - .3f, x1, top + 1.1f, z1);
        mb.Box(hCream, x0, top, z0 + .3f, x0 + .3f, top + 1.1f, z1 - .3f);
        mb.Box(hCream, x1 - .3f, top, z0 + .3f, x1, top + 1.1f, z1 - .3f);
        mb.Box(hWhite, x0 - .05f, top + 1.1f, z0 - .05f, x1 + .05f, top + 1.25f, z1 + .05f, false);
        mb.Box(concrete, x0 + .3f, top, z0 + .3f, x1 - .3f, top + .03f, z1 - .3f);
    }

    // solar panels on steel frames over the roof (x0..x1, z0..z1), the rows tilted along x
    static void SolarCanopy(MB mb, float x0, float x1, float z0, float z1, float y)
    {
        float top = y - 3f;
        int np = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / 7f));
        foreach (float pz in new[] { z0 + 1.5f, z1 - 1.5f })
        {
            for (int i = 0; i <= np; i++)
            {
                float px = Mathf.Lerp(x0 + .2f, x1 - .2f, (float)i / np);
                mb.Box(steel, px - .1f, top, pz - .1f, px + .1f, y, pz + .1f);
            }
            mb.Box(steel, x0, y - .25f, pz - .1f, x1, y - .05f, pz + .1f);
        }
        for (float x = x0; x + 2.2f <= x1 + .01f; x += 2.3f)
            mb.Quad2(hSolar, new(x, y + .35f, z0), new(x, y + .35f, z1), new(x + 2.2f, y, z1), new(x + 2.2f, y, z0));
    }

    static void BuildHotel(Transform g)
    {
        // ── the 7-storey block along Shengxue 1st St (local x runs north → south) ──
        float zN = HBlockNorthZ;
        var b = NewBldAt(g, "嘉義富野渡假酒店_主樓", new Vector2(HFrontX, zN), Vector2.left, zN - HSouthZ, HBackX - HFrontX);
        var mb = b.Mb;
        const int floors = 7;
        const float towerLen = 14f, towerOut = 1.2f;
        float L = b.L, D = b.D, top = HG + (floors - 1) * HFH, tx0 = L - towerLen, tTop = top + HFH;
        mb.Box(hCream, 0f, 0f, 0f, L, top, D);
        HotelFace(mb, Matrix4x4.identity, 0f, tx0, floors, true, true);
        HotelFace(mb, Face(1, L, D), 0f, D, floors, false, false);
        HotelFace(mb, Face(3, L, D), towerLen, L, floors, false, false);
        HotelParapet(mb, 0f, tx0, 0f, D, top);
        SolarCanopy(mb, 1.2f, tx0 - 1f, 1f, D - 1f, top + 3f);

        // the tower at the Wenxue Rd end: one floor higher, standing out of the front
        mb.Box(hCream, tx0, 0f, -towerOut, L, tTop, D);
        HotelFace(mb, Matrix4x4.Translate(new Vector3(0f, 0f, -towerOut)), tx0, L, floors + 1, true, true);
        HotelFace(mb, Face(2, L, D), -towerOut, D, floors + 1, true, true);
        HotelFace(mb, Face(3, L, D), 0f, towerLen, floors + 1, false, false);
        HotelParapet(mb, tx0, L, -towerOut, D, tTop);
        {
            float px = tx0 + towerLen * .5f, pz = D * .45f, y0 = tTop + .03f, y1 = y0 + 2.6f;
            mb.Box(hWhite, px - 2f, y0, pz - 2f, px + 2f, y1, pz + 2f);
            for (int s = 0; s < 4; s++)
            {
                mb.Push(Matrix4x4.TRS(new Vector3(px, 0f, pz), Quaternion.Euler(0f, 90f * s, 0f), Vector3.one));
                mb.Quad(glass, new(-1.4f, y0 + .8f, -2.01f), new(-1.4f, y0 + 2f, -2.01f), new(1.4f, y0 + 2f, -2.01f), new(1.4f, y0 + .8f, -2.01f));
                mb.Pop();
            }
            mb.Box(hWhite, px - 2.4f, y1, pz - 2.4f, px + 2.4f, y1 + .2f, pz + 2.4f);
            var apex = new Vector3(px, y1 + 2.2f, pz);
            Vector3[] r = { new(px - 2.4f, y1 + .2f, pz - 2.4f), new(px + 2.4f, y1 + .2f, pz - 2.4f), new(px + 2.4f, y1 + .2f, pz + 2.4f), new(px - 2.4f, y1 + .2f, pz + 2.4f) };
            for (int i = 0; i < 4; i++) mb.TriFacing(hWhite, r[i], r[(i + 1) % 4], apex, Vector3.up);
            mb.Box(hWhite, px - .08f, apex.y - .1f, pz - .08f, px + .08f, apex.y + 1f, pz + .08f);
        }

        // big orange letters on a steel frame at the block's north end (seen from the lot across the street)
        {
            float x0 = 13.5f, x1 = 41f, y0 = top + .4f, y1 = top + 3.8f;
            mb.Box(steel, x0, y0 - .1f, .1f, x1, y0 + .05f, .3f);
            mb.Box(steel, x0, y1 - .05f, .1f, x1, y1 + .1f, .3f);
            for (float x = x0; x <= x1 + .01f; x += 2.75f) mb.Box(steel, x - .06f, top, .12f, x + .06f, y1, .28f);
            mb.Box(hOrange, x0 - 2.6f, y0 + .4f, -.25f, x0 - .4f, y1 - .4f, -.12f);     // the logo before the name (a plain block)
            var t = Text(b, "嘉義富野渡假酒店", new Vector3((x0 + x1) * .5f, (y0 + y1) * .5f, -.15f), new Vector2(x1 - x0, y1 - y0), C(0xEE7A22));
            t.characterSpacing = 18f;
        }
        Board(b, signYellow, "嘉義第一綠能飯店", C(0x1F5C2E), 47.2f, HG + 2f * HFH + .3f, 48.9f, HG + 5f * HFH + .2f, -.3f, vertical: true, pad: .12f);

        // the entrance: a porte-cochère over the forecourt
        {
            float ex = 62f;
            mb.Box(hWhite, ex - 5f, 4f, -5.6f, ex + 5f, 4.6f, 0f);
            foreach (float cx in new[] { ex - 4.4f, ex + 4.4f })
            {
                mb.Box(hWhite, cx - .3f, 0f, -5.4f, cx + .3f, 4f, -4.8f);
                ColliderBox(b.T, "Collider_車道柱", new Vector3(cx, 0f, -5.1f), Quaternion.identity, new Vector3(-.3f, 0f, -.3f), new Vector3(.3f, 4f, .3f));
            }
            Text(b, "HOYA RESORT HOTEL CHIAYI", new Vector3(ex, 4.3f, -5.62f), new Vector2(9.4f, .5f), C(0xEE7A22));
        }
        // 艾爾美自然美學 in the tower's shop on Wenxue Rd
        Board(b, C2(0x6FA58E), "艾爾美自然美學", Color.white, 1.5f, HG - .9f, 9.5f, HG - .28f, -.15f, Face(2, L, D), pad: .06f);
        Finish(b, new Vector3(0f, 0f, 0f), new Vector3(L, top, D));
        ColliderBox(b.T, "Collider_塔樓", Vector3.zero, Quaternion.identity, new Vector3(tx0, 0f, -towerOut), new Vector3(L, tTop, 0f));

        // ── the 5-storey wing along the street's leg parallel to Daxue Rd (local x runs west → east) ──
        float xEnd = HBackX * YC - (zN - 150f) * YS;    // its back meets the block's back
        var w = NewBldAt(g, "嘉義富野渡假酒店_側翼", YDW(HWingWest, HWingFront), new Vector2(-YS, -YC), xEnd - HWingWest, HWingBack - HWingFront);
        var wm = w.Mb;
        const int wf = 5;
        float wTop = HG + (wf - 1) * HFH;
        wm.Box(hCream, 0f, 0f, 0f, w.L, wTop, w.D);
        HotelFace(wm, Matrix4x4.identity, 0f, w.L, wf, true, true);
        HotelFace(wm, Face(1, w.L, w.D), 0f, w.D, wf, true, true);
        // The Golden Spoon 金湯匙 (Halal) in the shop on the 升學路 end (Google map): in front of the pilasters and
        // high enough over the 1.6 m canopy to be read from the street
        Board(w, signGreen, "The Golden Spoon 金湯匙", C(0xE8C66A), 1.5f, HG - .75f, w.D - 1.5f, HG - .05f, -.6f, Face(1, w.L, w.D), pad: .08f);
        HotelFace(wm, Face(3, w.L, w.D), 0f, w.L, wf, false, false);
        HotelParapet(wm, 0f, w.L, 0f, w.D, wTop);
        SolarCanopy(wm, 1.2f, w.L - 1.5f, 1f, w.D - 1f, wTop + 3f);
        Finish(w, Vector3.zero, new Vector3(w.L, wTop, w.D));
    }

    static readonly Dictionary<int, Material> extraSignMats = new();
    static Material C2(int hex)
    {
        if (!extraSignMats.TryGetValue(hex, out var m) || !m) extraSignMats[hex] = m = Mat($"Shop_Sign_{hex:X6}", C(hex));
        return m;
    }

    // forecourt and yard paving, palms on the weedy lot (photo), 財哥鹹酥雞's food truck (aerial)
    static void BuildHotelGrounds(Transform g)
    {
        var b = NewBldAt(g, "飯店前庭與後院", Vector2.zero, new Vector2(0f, -1f), 0f, 0f);
        var mb = b.Mb;
        float zH2 = YZOnDaxue(HFrontX, HWingFront), zF = YZOnDaxue(YSx1Edge, YSx1EdgeZp);
        // forecourt along Shengxue 1st St and round the bend (level with the sidewalk)
        Slab(mb, hPave, new[] { new Vector2(YSx1Edge, YWenxueEdge), new Vector2(HFrontX, YWenxueEdge), new Vector2(HFrontX, zH2), new Vector2(YSx1Edge, zF) }, 0f, Walk);
        Slab(mb, hPave, new[] { new Vector2(YSx1Edge, zF), new Vector2(HFrontX, zH2), YDW(YShengxueEdge, HWingFront), YDW(YShengxueEdge, YSx1EdgeZp) }, 0f, Walk);
        Slab(mb, hPave, new[] { new Vector2(HFrontX, YWenxueEdge), new Vector2(HBackX, YWenxueEdge), new Vector2(HBackX, HSouthZ + .5f), new Vector2(HFrontX, HSouthZ + .5f) }, 0f, Walk);
        // the service yard between the hotel and the shops
        Slab(mb, hYard, new[] { new Vector2(HBackX - 1.5f, YWenxueEdge), new Vector2(YYunongFront - YRowD, YWenxueEdge), new Vector2(YYunongFront - YRowD, 203f), new Vector2(HBackX - 1.5f, 203f) }, 0f, .03f);
        Slab(mb, hYard, new[] { YDW(YShengxueEdge, HWingFront), YDW(-200f, HWingFront), YDW(-200f, YDaxueFront - YRowD), YDW(YShengxueEdge, YDaxueFront - YRowD) }, 0f, .03f);

        var mesh = mb.ToMesh(b.Go.name, out var mats);
        meshes.Add(mesh);
        b.Go.AddComponent<MeshFilter>().sharedMesh = mesh;
        b.Go.AddComponent<MeshRenderer>().sharedMaterials = mats;
        b.Go.AddComponent<MeshCollider>().sharedMesh = mesh;

        // palms on the lot across the street (the photo), a loose line; "Trees" in the name: the minimap leaves them out
        var pb = NewBldAt(g, "棕櫚樹 PalmTrees", Vector2.zero, new Vector2(0f, -1f), 0f, 0f);
        for (int i = 0; i < 10; i++)
        {
            float t = i / 9f;
            var p = Vector2.Lerp(new Vector2(-252f, 97f), new Vector2(-268f, 163f), t) + new Vector2(R(-3f, 3f), R(-2.5f, 2.5f));
            Palm(pb.Mb, new Vector3(p.x, 0f, p.y), R(8.5f, 13.5f), R(-.6f, .6f), R(-.6f, .6f));
            ColliderBox(pb.T, "Collider_棕櫚樹", new Vector3(p.x, 0f, p.y), Quaternion.identity, new Vector3(-.25f, 0f, -.25f), new Vector3(.25f, 4f, .25f));
        }
        var pm = pb.Mb.ToMesh(pb.Go.name, out var pmats);
        meshes.Add(pm);
        pb.Go.AddComponent<MeshFilter>().sharedMesh = pm;
        pb.Go.AddComponent<MeshRenderer>().sharedMaterials = pmats;

        FoodTruck(g);
    }

    static void Palm(MB mb, Vector3 p, float h, float leanX, float leanZ)
    {
        var top = p + new Vector3(leanX, h, leanZ);
        var rot = Quaternion.FromToRotation(Vector3.up, top - p);
        float len = (top - p).magnitude;
        const int seg = 6;
        for (int i = 0; i < seg; i++)
        {
            float t0 = (float)i / seg, t1 = (float)(i + 1) / seg, r = Mathf.Lerp(.22f, .15f, t0);
            mb.Push(Matrix4x4.TRS(p, rot, Vector3.one));
            mb.Box(palmTrunk, -r, len * t0, -r, r, len * t1 + .05f, r, false);
            mb.Box(palmTrunk, -r - .03f, len * t1 - .06f, -r - .03f, r + .03f, len * t1, r + .03f, false);   // leaf scars
            mb.Pop();
        }
        mb.Box(palmLeaf, top.x - .35f, top.y - .4f, top.z - .35f, top.x + .35f, top.y + .25f, top.z + .35f);
        float a0 = R(0f, 360f);
        for (int k = 0; k < 11; k++)
        {
            float pitch = k < 3 ? R(-55f, -35f) : R(-10f, 15f), yaw = a0 + k * (360f / 11f) + R(-8f, 8f), s = R(.85f, 1.15f);
            mb.Push(Matrix4x4.TRS(top, Quaternion.Euler(pitch, yaw, 0f), Vector3.one * s));
            mb.Quad2(palmLeaf, new(-.08f, 0f, 0f), new(-.55f, .05f, 1.6f), new(.55f, .05f, 1.6f), new(.08f, 0f, 0f));
            mb.Quad2(palmLeaf, new(-.55f, .05f, 1.6f), new(-.1f, -1.1f, 3.4f), new(.1f, -1.1f, 3.4f), new(.55f, .05f, 1.6f));
            mb.Pop();
        }
    }

    // 財哥鹹酥雞: a small kitchen truck on the forecourt by the wing (the aerial shows it on the street there)
    static void FoodTruck(Transform g)
    {
        var b = NewBldAt(g, "財哥鹹酥雞餐車", YDW(-266f, -50.1f), new Vector2(-YS, -YC), 5.2f, 2f);
        var mb = b.Mb;
        float y = Walk;
        foreach (float wx in new[] { .7f, 4.2f })
            foreach (float wz in new[] { .05f, 1.75f })
                mb.Box(interior, wx - .35f, y, wz, wx + .35f, y + .7f, wz + .2f);
        mb.Box(wallWhite, 3.85f, y + .45f, 0f, 5.2f, y + 2.2f, 2f);                     // cab
        mb.Quad(glass, new(5.21f, y + 1.3f, .15f), new(5.21f, y + 2.05f, .15f), new(5.21f, y + 2.05f, 1.85f), new(5.21f, y + 1.3f, 1.85f));
        mb.Quad(glass, new(4f, y + 1.3f, -.01f), new(4f, y + 2.05f, -.01f), new(5f, y + 2.05f, -.01f), new(5f, y + 1.3f, -.01f));
        mb.Box(wallWhite, 0f, y + .55f, 0f, 3.8f, y + 2.9f, 2f);                         // kitchen box
        mb.Quad(interior, new(.3f, y + 1.3f, -.01f), new(.3f, y + 2.3f, -.01f), new(3.5f, y + 2.3f, -.01f), new(3.5f, y + 1.3f, -.01f));
        mb.Box(counter, .3f, y + 1.25f, -.35f, 3.5f, y + 1.32f, 0f);
        mb.Box(awnRed, .2f, y + 2.4f, -.9f, 3.6f, y + 2.46f, 0f);                       // flap held open
        Board(b, signRed, "財哥鹹酥雞", C(0xFFE04A), .1f, y + 2.95f, 3.7f, y + 3.65f, -.05f, pad: .08f);
        Finish(b, new Vector3(0f, 0f, 0f), new Vector3(5.2f, y + 2.9f, 2f));
    }
}
