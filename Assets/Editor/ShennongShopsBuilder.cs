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

/// <summary>
/// 神農路兩側的店家與建築，依 Reference/ 資料夾的街景照片製作。
/// 選單：Tools → 神農路 → 建立路邊店家
///
/// 全部用模型做出來，不用照片貼圖：鐵皮屋頂的波浪、鐵捲門的橫紋、拱廊的拱門、窗框、欄杆都是網格；
/// 材質只有純色（Assets/Materials/Shops）。招牌的字用 TextMeshPro，字型是開源的 Noto Sans TC
/// （只留招牌用到的字，Assets/Fonts）。有實拍照片的店用真實店名與配色，其他店名還是虛構的。
///
/// 位置（照片小地圖上的定位點換算成 z；|x| 從神農路中線算，人行道外緣 16.5）：
///   西側 B（公園路北）→ 原點：轉角 7-ELEVEN／蝦皮店到店大樓＋一層樓店面（照片寬度縮成 0.85 倍） z -60 ~ -8
///   西側 原點（神農一街/二街）→ 校門十字路口：一長排一層樓小吃街（鐵皮屋頂），北端小公園  z 8 ~ 69
///   西側 校門十字路口 → 大學路：廣場公園＋停車場（依空拍圖；只重建這區：Tools → 神農路 → 重建大學路口西南角廣場與停車場） z 93 ~ 大學路
///   東側 B → 原點：轉角 5 樓全家便利商店大樓＋一層樓店面（照片寬度縮成 0.85 倍）          z -60 ~ -8
///   東側 原點 → 186 巷：依 2026/12/6 實拍照片，由北到南 農閒時刻、地瓜球攤車、靜心園、豪記/果真、清火堂、
///     七里香、阿湯哥、鹽酥雞、條紋帳棚雞排攤、巧味                                       z 7.6 ~ 56.7
///   神農一街東段（原點往東到公園一街）：依實拍照片＋Apple 地圖。北側 富成屋拉麵（只有地圖）、格子小店、紅邊白鐵皮屋、
///     豐正食堂、停車場入口、5 樓鹿初 Brunch 大樓；南側 a咖美食／阿梅、雞蛋糕、海派鹽酥雞、好味軒廚房、住興、意素佳、
///     旺記、吳家紅茶冰
///   東側 校門十字路口 → 大學路：空地（還沒有照片）
///   西側 公園路南（C）往北：4 層紅磚拱廊大樓                                       z -179 ~ -113
///   東側 公園旁：兩層樓小吃店＋後面的 6 樓大樓、鳳梨田                              z -123 ~ -176
///   C–S 之間：西側 6 樓公寓＋空地；東側轉角塔樓、食凡捲餅、空地；街區後面一直到富農路旁的農地（ShennongShopsBuilder.SanxingBlock.cs）
///   三興路（S）東北角：萊爾富（轉角一層店面，6 層斜屋頂大樓退在空地後方）；東南角：草地
///
/// 產生的東西放在 Assets/Prefabs/ShennongShops.prefab（網格在 Assets/Road/Meshes/ShennongShops_Meshes.asset），
/// 場景裡只放一個實例。重新執行會重建這個 Prefab，Prefab 裡的手動修改會被蓋掉；
/// 想微調位置的話，調整場景裡實例底下的物件（會變成 Prefab 覆寫），或改這支腳本再重新執行。
/// </summary>
public static partial class ShennongShopsBuilder
{
    const string ScenePath = "Assets/Scenes/FirstPerson_CCU_Gate.unity";
    const string PrefabPath = "Assets/Prefabs/ShennongShops.prefab";
    const string MeshPath = "Assets/Road/Meshes/ShennongShops_Meshes.asset";
    const string MatDir = "Assets/Materials/Shops";
    const string FontFile = "Assets/Fonts/NotoSansTC-Bold-Shops.otf";
    const string FontAssetPath = "Assets/Fonts/NotoSansTC-Bold-Shops SDF.asset";
    const string InstanceName = "ShennongShops";
    const float Walk = .15f;        // sidewalk / forecourt height
    const float WalkEdge = 16.5f;   // outer edge of the sidewalk (|x|)

    static readonly List<Mesh> meshes = new();
    static TMP_FontAsset font;
    static GameObject treePf, benchPf;
    static System.Random rng;

    // ───────────────────────── materials (plain colours, no textures) ─────────────────────────

    static Material wallWhite, wallCream, beigeTile, greyTile, darkTile, brick, trim, concrete, stone,
        roofGrey, roofGreen, roofBlue, roofRust, roofTile, glass, interior, shutter, steel, counter, railing,
        awnGreen, awnRed, awnYellow, awnWhite, awnBlack, awnBlue, awnGrey,
        signRed, signGreen, signWhite, signBlue, signYellow, signNavy, signOrange, signTeal, signPurple, signLime,
        taupeTile, mauveTile, navyTile, granite,
        lightGranite, stoneVeneer, frosted, panelPink, panelMint, panelSky, panelGreen,
        famGreen, famBlue, famAwning, paleTaupe, s711Orange, s711Green, s711Red, slateGrey, winTeal, storeGlass,
        hlRed, hlPink, quoin, billBeige, brownTrim,
        tarpGreen, curtainPink, leaf, soilBrown, wood, blueWall, teal, grassLot,
        signDarkTeal, signMint, signVermilion, signSky, signLavender, menuYellow, blackMetal, awnCharcoal, awnCream, tarpNavy,
        shutterBlue, shutterNavy, shutterGreen, beigeStucco, creamStone, tanTile, tanBrick, sidingCream, curtainBrown,
        aisiTile, aisiStone, aisiPale, apronTan, counterTan, chillNavy, chillCream, rustPanel;

    static Material Mat(string name, Color c, float smooth = .12f, float metal = 0f)
    {
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Color C(int hex) => new Color(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f);

    static void LoadAssets()
    {
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Materials", "Shops");
        wallWhite = Mat("Shop_WallWhite", C(0xE9E8E2));
        wallCream = Mat("Shop_WallCream", C(0xE2D7BD));
        beigeTile = Mat("Shop_BeigeTile", C(0xD3C2A3), .2f);
        greyTile = Mat("Shop_GreyTile", C(0xA9AAA8), .2f);
        darkTile = Mat("Shop_DarkTile", C(0x4B4D50), .2f);
        brick = Mat("Shop_Brick", C(0xA9573D));
        trim = Mat("Shop_Trim", C(0xE6E0D0));
        concrete = Mat("Shop_Concrete", C(0x9C9C97));
        stone = Mat("Shop_Stone", C(0x8E8B84));
        roofGrey = Mat("Shop_RoofGrey", C(0x7D8A92), .35f, .3f);
        roofGreen = Mat("Shop_RoofGreen", C(0x6F9283), .35f, .3f);
        roofBlue = Mat("Shop_RoofBlue", C(0x2F78B5), .35f, .3f);
        roofRust = Mat("Shop_RoofRust", C(0x8C6A55), .2f, .2f);
        roofTile = Mat("Shop_RoofTile", C(0x2E3640), .25f);
        glass = Mat("Shop_Glass", C(0x2F4149), .9f);
        interior = Mat("Shop_Interior", C(0x2A2826));
        shutter = Mat("Shop_Shutter", C(0xB9BCBC), .45f, .4f);
        steel = Mat("Shop_Steel", C(0x3B3E42), .4f, .5f);
        counter = Mat("Shop_Counter", C(0xD9DADB), .6f, .6f);
        railing = Mat("Shop_Railing", C(0xE4E4E0), .3f);
        awnGreen = Mat("Shop_AwningGreen", C(0x2A8A5E));
        awnRed = Mat("Shop_AwningRed", C(0xC23A2E));
        awnYellow = Mat("Shop_AwningYellow", C(0xF0C93A));
        awnWhite = Mat("Shop_AwningWhite", C(0xF1F0EA));
        awnBlack = Mat("Shop_AwningBlack", C(0x1E1E1E));
        awnBlue = Mat("Shop_AwningBlue", C(0x2E6FB7));
        awnGrey = Mat("Shop_AwningGrey", C(0x8E9496));
        signRed = Mat("Shop_SignRed", C(0xC8201B));
        signGreen = Mat("Shop_SignGreen", C(0x1F7A55));
        signWhite = Mat("Shop_SignWhite", C(0xF7F6F0));
        signBlue = Mat("Shop_SignBlue", C(0x1D4FA0));
        signYellow = Mat("Shop_SignYellow", C(0xF5D33F));
        signNavy = Mat("Shop_SignNavy", C(0x1B2A55));
        signOrange = Mat("Shop_SignOrange", C(0xE9822B));
        signTeal = Mat("Shop_SignTeal", C(0x1E9A9A));
        signPurple = Mat("Shop_SignPurple", C(0x6B3FA0));
        signLime = Mat("Shop_SignLime", C(0xB9D45A));
        tarpGreen = Mat("Shop_TarpGreen", C(0x3E9A5A), .25f);
        curtainPink = Mat("Shop_CurtainPink", C(0xD39A8C));
        leaf = Mat("Shop_Leaf", C(0x3F6B2C));
        soilBrown = Mat("Shop_Soil", C(0x8A6A4A));
        wood = Mat("Shop_Wood", C(0x7A5536));
        blueWall = Mat("Shop_BlueWall", C(0x2457A6));
        teal = Mat("Shop_BalconyGlass", C(0x6FB8B0), .8f);
        grassLot = Mat("Shop_WeedLot", C(0x7E8F4E));
        taupeTile = Mat("Shop_TaupeTile", C(0xCDB9AC), .2f);    // 全家便利商店大樓: pinkish beige tiles
        mauveTile = Mat("Shop_MauveTile", C(0x8C716D), .2f);    //   its greyish mauve pilasters
        navyTile = Mat("Shop_NavyTile", C(0x2C3240), .3f);      //   dark tiles round the store
        granite = Mat("Shop_Granite", C(0xB4B1AA), .25f);       //   steps and a pier
        lightGranite = Mat("Shop_LightGranite", C(0xC9C8C3), .25f); // 7-ELEVEN大樓: light grey stone cladding
        stoneVeneer = Mat("Shop_StoneVeneer", C(0xA8A296), .1f);    //   stacked-stone panels between the windows
        frosted = Mat("Shop_FrostedGlass", C(0xD3E5E1), .55f);      //   frosted shop windows
        panelPink = Mat("Shop_PanelPink", C(0xE7BCC4), .6f);        //   coloured glass balcony panels
        panelMint = Mat("Shop_PanelMint", C(0xB5E0CF), .6f);
        panelSky = Mat("Shop_PanelSky", C(0x9FCDE8), .6f);
        panelGreen = Mat("Shop_PanelGreen", C(0x9FD08A), .6f);
        slateGrey = Mat("Shop_SlateGrey", C(0x62676B), .2f);        //   dark pilasters and fins
        winTeal = Mat("Shop_WindowTeal", C(0x9CCFD3), .85f);        //   pale blue-green window glass
        storeGlass = Mat("Shop_StoreGlass", C(0x9DAEB3), .85f);     // convenience stores: glass with the lit shop behind
        hlRed = Mat("Shop_HiLifeRed", C(0xE60023));                 // 萊爾富: the heart, step edges
        hlPink = Mat("Shop_HiLifePink", C(0xE8799A));               //   fascia stripe
        quoin = Mat("Shop_QuoinBrown", C(0x5B4A40), .2f);           //   dark corner stones on the tower
        billBeige = Mat("Shop_BillboardBeige", C(0xE6DCC3));        // 食凡捲餅: billboard
        brownTrim = Mat("Shop_BrownTrim", C(0x6B4E36));             //   its line drawings and frame
        s711Orange = Mat("Shop_711Orange", C(0xF0782A));            //   7-ELEVEN fascia stripes and mark
        s711Green = Mat("Shop_711Green", C(0x00805E));
        s711Red = Mat("Shop_711Red", C(0xE0262B));
        famGreen = Mat("Shop_FamilyGreen", C(0x1E9B5A));            // 全家: fascia stripe, sign
        famBlue = Mat("Shop_FamilyBlue", C(0x1F67B1));
        famAwning = Mat("Shop_FamilyAwning", C(0x3FA9A3));
        paleTaupe = Mat("Shop_PaleTaupe", C(0xD8D0C6), .2f);        //   the paler side street face
        // after the photos of 2026-12-06 (origin → Lane 186 east side, the origin's east side street, TEAS row)
        signDarkTeal = Mat("Shop_SignDarkTeal", C(0x1C5E5C));      // 丫米簡速餐
        signMint = Mat("Shop_SignMint", C(0x3BAA92));              // TEAS原味
        signVermilion = Mat("Shop_SignVermilion", C(0xE2482A));    // 七里香
        signSky = Mat("Shop_SignSky", C(0x2F7BD6));                // 吳家紅茶冰, Baking House
        signLavender = Mat("Shop_SignLavender", C(0x8E6BB8));      // purple fascia on the side street
        menuYellow = Mat("Shop_MenuYellow", C(0xE6D68A));          // 旺記's menu strip
        blackMetal = Mat("Shop_BlackMetal", C(0x2B2D30), .3f, .3f); // 清火堂 / 豪記: black corrugated walls
        awnCharcoal = Mat("Shop_AwningCharcoal", C(0x3E3F42));     // 農閒時刻, a咖: dark and cream stripes
        awnCream = Mat("Shop_AwningCream", C(0xE8E2CC));
        tarpNavy = Mat("Shop_TarpNavy", C(0x3B4F8F), .25f);        // blue-and-white striped tarp
        shutterBlue = Mat("Shop_ShutterBlue", C(0x2F63A8), .45f, .3f);
        shutterNavy = Mat("Shop_ShutterNavy", C(0x22344F), .45f, .3f);
        shutterGreen = Mat("Shop_ShutterGreen", C(0x2C4A44), .45f, .3f);
        beigeStucco = Mat("Shop_BeigeStucco", C(0xD9CDB3), .15f);  // 鹿初 Brunch block: walls
        creamStone = Mat("Shop_CreamStone", C(0xE8DDBB), .15f);    //   stone-faced pilasters
        tanTile = Mat("Shop_TanTile", C(0xCBA77E), .2f);           //   the tile band over the shops
        tanBrick = Mat("Shop_TanBrick", C(0xD2AE88), .2f);         // 豐正食堂: brick-tile ground floor
        sidingCream = Mat("Shop_SidingCream", C(0xE8E4D0), .3f, .2f); //   cream metal siding upstairs
        curtainBrown = Mat("Shop_CurtainBrown", C(0x4A3832));
        aisiTile = Mat("Shop_AisiTile", C(0xDCC6A6), .2f);          // 艾絲 (Apple Maps look around, Google 2024/2): warm beige tiles
        aisiStone = Mat("Shop_AisiStone", C(0x9C9893), .2f);        //   grey stone tiles round the ground floor
        aisiPale = Mat("Shop_AisiPale", C(0xE4E0D8), .2f);          //   the pale tiles of the long south wall
        apronTan = Mat("Shop_ApronTan", C(0xC8A47A));               //   tan concrete apron with scooter bays
        counterTan = Mat("Shop_CounterTan", C(0xC99A57), .3f);      //   wooden counter of the open kitchen       // 拱廊大樓 (2026-12-05 photos): Mabs Home Care's curtain
        chillNavy = Mat("Shop_SignChillNavy", C(0x2A3243));          // Chill Bowl 笑杯 (2026-12-20 night photo): slate navy fabric banner
        chillCream = Mat("Shop_SignChillCream", C(0xEDE3C6));        //   its cream crescent moon and lettering
        rustPanel = Mat("Shop_RustPanel", C(0x6B4631), .25f, .35f);  //   rusty steel screen in front of the glass

        LoadW4Materials();
        LoadYunongMaterials();
        LoadSanxingBlockMaterials();
        treePf = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Tree.prefab");
        benchPf = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/StoneBench.prefab");
    }

    // ───────────────────────── font ─────────────────────────

    // The font asset stays dynamic while the shops are built (TMP adds every glyph the signs use),
    // then it is switched to static so the build only carries those glyphs.
    static void LoadFont()
    {
        var src = AssetDatabase.LoadAssetAtPath<Font>(FontFile) ?? throw new Exception("找不到字型 " + FontFile);
        font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
        if (!font)
        {
            font = TMP_FontAsset.CreateFontAsset(src, 56, 6, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, false);
            font.name = "NotoSansTC-Bold-Shops SDF";
            AssetDatabase.CreateAsset(font, FontAssetPath);
            font.atlasTextures[0].name = font.name + " Atlas";
            AssetDatabase.AddObjectToAsset(font.atlasTextures[0], font);
            font.material.name = font.name + " Material";
            AssetDatabase.AddObjectToAsset(font.material, font);
        }
        EnsureAtlasSize();
        font.atlasPopulationMode = AtlasPopulationMode.Dynamic;
        font.ClearFontAssetData(false);
    }

    // 1024 x 1024 held only ~230 glyphs: the signs outgrew it (2026-12-06), so the atlas is 2048 wide
    static void EnsureAtlasSize()
    {
        if (font.atlasWidth == 2048 && font.atlasHeight == 1024) return;
        var so = new SerializedObject(font);
        so.FindProperty("m_AtlasWidth").intValue = 2048;
        so.FindProperty("m_AtlasHeight").intValue = 1024;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void FreezeFont()
    {
        font.atlasPopulationMode = AtlasPopulationMode.Static;
        EditorUtility.SetDirty(font);
        if (font.atlasTextures.Length > 0) EditorUtility.SetDirty(font.atlasTextures[0]);
    }

    // For the one-area menus, which leave the frozen font as it is (new characters would show as boxes): renders the
    // atlas again with every character it holds now plus every character of the prefab's signs, and freezes it.
    // Nothing else is rebuilt. New characters must be in the OTF subset first (pyftsubset from the full Noto Sans TC
    // Bold with the subset's own characters plus the new ones; docs/ai-reference/shops.md).
    [MenuItem("Tools/神農路/更新招牌字型圖集（保留既有字）")]
    static void RefreshFontMenu()
    {
        try { Debug.Log(RefreshFont()); }
        catch (Exception e) { EditorUtility.DisplayDialog("招牌字型", e.Message, "OK"); throw; }
    }

    public static string RefreshFont()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath) ?? throw new Exception("找不到 " + FontAssetPath + "，請先執行「建立路邊店家」。");
        var chars = new HashSet<uint>(font.characterTable.Select(c => c.unicode));
        int before = chars.Count;
        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            foreach (var t in root.GetComponentsInChildren<TMP_Text>(true))
            {
                if (t.font != font || string.IsNullOrEmpty(t.text)) continue;
                for (int i = 0; i < t.text.Length; i += char.IsSurrogatePair(t.text, i) ? 2 : 1)
                {
                    int cp = char.ConvertToUtf32(t.text, i);
                    if (cp >= 0x20) chars.Add((uint)cp);
                }
            }
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        EnsureAtlasSize();
        font.atlasPopulationMode = AtlasPopulationMode.Dynamic;
        font.ClearFontAssetData(false);
        font.TryAddCharacters(chars.OrderBy(c => c).ToArray(), out uint[] missing);
        FreezeFont();
        AssetDatabase.SaveAssets();
        string msg = $"招牌字型圖集：{font.characterTable.Count} 個字（原有 {before} 個，招牌新用到 {chars.Count - before} 個）";
        if (missing != null && missing.Length > 0)
        {
            msg += "；加不進去的字：" + string.Concat(missing.Select(u => char.ConvertFromUtf32((int)u))) + "（字型子集沒有，或圖集滿了）";
            Debug.LogWarning(msg);
        }
        return msg;
    }

    // ───────────────────────── entry ─────────────────────────

    [MenuItem("Tools/神農路/建立路邊店家")]
    static void Menu()
    {
        try { Debug.Log(Build()); }
        catch (Exception e) { EditorUtility.DisplayDialog("神農路店家", e.Message, "OK"); throw; }
    }

    // Rebuilds only the W4 group (park, plaza, grove, car park) inside the existing prefab; nothing else in it changes.
    [MenuItem("Tools/神農路/重建大學路口西南角廣場與停車場")]
    static void W4Menu()
    {
        try
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
            LoadAssets();
            font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath) ?? throw new Exception("找不到 " + FontAssetPath);
            rng = new System.Random(20261130);
            meshes.Clear();
            const string name = "W4_校門路口到大學路_西側廣場";
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var old = root.transform.Find(name) ?? throw new Exception(PrefabPath + " 裡找不到 " + name + "，請先執行「建立路邊店家」。");
                int index = old.GetSiblingIndex();
                var oldMeshes = old.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh)
                    .Where(m => m && AssetDatabase.GetAssetPath(m) == MeshPath).Distinct().ToList();
                Object.DestroyImmediate(old.gameObject);
                var g = Group(name, root.transform);
                g.SetSiblingIndex(index);
                BuildWestGatePlaza(g);
                var container = AssetDatabase.LoadMainAssetAtPath(MeshPath);
                foreach (var m in oldMeshes) if (m != container) Object.DestroyImmediate(m, true);
                foreach (var m in meshes) AssetDatabase.AddObjectToAsset(m, container);
                AssetDatabase.SaveAssets();
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
                if (!ok) throw new Exception("Prefab 存檔失敗：" + PrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            Debug.Log($"大學路口西南角廣場與停車場完成：{meshes.Count} 個網格（{PrefabPath} → {name}）");
            meshes.Clear();
        }
        catch (Exception e) { EditorUtility.DisplayDialog("西南角廣場與停車場", e.Message, "OK"); throw; }
    }

    [MenuItem("Tools/神農路/重建全家便利商店大樓")]
    static void FamilyMartMenu() => RebuildOneBuilding("E1_B到原點_東側", FamilyMartName, BuildFamilyMart);

    [MenuItem("Tools/神農路/重建7-ELEVEN大樓")]
    static void SevenElevenMenu() => RebuildOneBuilding("W1_B到原點_西側", SevenElevenName, BuildSevenEleven);

    // Also finds the row under its name before Chill Bowl took over 小館便當 and 健康鍋燒 (2026-12-20).
    [MenuItem("Tools/神農路/重建Chill Bowl與味芳早餐")]
    static void ChillBowlMenu() => RebuildOneBuilding("E1_B到原點_東側", ChillBowlRowName, BuildChillBowlRow, ChillBowlRowOldName);

    [MenuItem("Tools/神農路/重建萊爾富大樓")]
    static void HiLifeMenu()
    {
        RebuildOneBuilding("S_三興路路口", HiLifeName, BuildHiLife);
        // the forecourt in front of the store and the lot north of it end where the store's Shennong Rd front does
        RebuildOneBuilding("S_三興路路口", "Forecourt", HiLifeForecourt);
        rng ??= new System.Random(20261130);
        RebuildOneBuilding("S_三興路路口", HiLifeLotName, HiLifeLot);
    }

    // Rebuilds one building in place (same parent, same sibling index) and swaps its mesh in the mesh asset;
    // the rest of the prefab is untouched. The builder must not draw random numbers.
    static void RebuildOneBuilding(string group, string name, Func<Transform, Bld> build, string oldName = null)
    {
        try
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
            LoadAssets();
            // use the shop font as it is: LoadFont() would clear its atlas down to this building's glyphs
            // (only the full rebuild fills it with every sign's characters and freezes it)
            font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath) ?? throw new Exception("找不到 " + FontAssetPath + "，請先執行「建立路邊店家」。");
            meshes.Clear();
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var g = root.transform.Find(group) ?? throw new Exception(PrefabPath + " 裡找不到 " + group + "，請先執行「建立路邊店家」。");
                var old = g.Find(name) ?? (oldName != null ? g.Find(oldName) : null) ?? throw new Exception(group + " 裡找不到 " + name);
                int index = old.GetSiblingIndex();
                var oldMeshes = old.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh)
                    .Where(m => m && AssetDatabase.GetAssetPath(m) == MeshPath).Distinct().ToList();
                Object.DestroyImmediate(old.gameObject);
                build(g).T.SetSiblingIndex(index);
                var container = AssetDatabase.LoadMainAssetAtPath(MeshPath);
                foreach (var m in oldMeshes) if (m != container) Object.DestroyImmediate(m, true);
                foreach (var m in meshes) AssetDatabase.AddObjectToAsset(m, container);
                AssetDatabase.SaveAssets();
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
                if (!ok) throw new Exception("Prefab 存檔失敗：" + PrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            Debug.Log($"{name} 重建完成（{PrefabPath} → {group}）");
            meshes.Clear();
        }
        catch (Exception e) { EditorUtility.DisplayDialog(name, e.Message, "OK"); throw; }
    }

    public static string Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath) throw new Exception("請先打開 " + ScenePath + " 再執行。");
        LoadAssets();
        LoadFont();
        rng = new System.Random(20261130);
        meshes.Clear();

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("建立神農路店家");
        int group = Undo.GetCurrentGroup();
        var old = scene.GetRootGameObjects().FirstOrDefault(g => g.name == InstanceName);
        if (old) Undo.DestroyObjectImmediate(old);

        var root = new GameObject(InstanceName);
        try
        {
            BuildWestBToOrigin(Group("W1_B到原點_西側", root.transform));
            BuildWestOriginToGate(Group("W2_原點到校門路口_西側", root.transform));
            BuildWestGatePlaza(Group("W4_校門路口到大學路_西側廣場", root.transform));
            BuildEastBToOrigin(Group("E1_B到原點_東側", root.transform));
            BuildEastOriginToGate(Group("E2_原點到校門路口_東側", root.transform));
            BuildSideStreetEast(Group("N1_神農一街東段_北側", root.transform), Group("N2_神農一街東段_南側", root.transform));
            {
                // own rng (redone from the 2026-12-05 photos); the shared one skips the 45 numbers the old 15-bay
                // version drew, so the groups after it come out as before
                var shared = rng;
                rng = new System.Random(20261205);
                try { BuildArcade(Group("W3_拱廊大樓_公園路南以北_西側", root.transform)); }
                finally { rng = shared; }
                for (int k = 0; k < (treePf ? 45 : 24); k++) rng.NextDouble();
            }
            BuildParkEast(Group("E5_公園旁小吃與鳳梨田_東側", root.transform));
            BuildCToS(Group("CS_公園路南到三興路", root.transform));
            BuildSanxingCorner(Group("S_三興路路口", root.transform));
            {
                var shared = rng;
                rng = new System.Random(20261206);
                try { BuildLinPark(Group("P1_林清江紀念公園_神農路側", root.transform)); }
                finally { rng = shared; }
            }
            BuildGateEastCarPark(Group("E4_校門路口東段_停車場", root.transform));
            BuildYunongBlock(Group(YunongGroupName, root.transform));   // own random numbers
            BuildSanxingBlock(Group(SanxingBlockGroupName, root.transform));   // own random numbers (the corner tower is in it)
            FreezeFont();
            SavePrefab(root);
        }
        finally { Object.DestroyImmediate(root); }

        var inst = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath), scene);
        Undo.RegisterCreatedObjectUndo(inst, "建立神農路店家");
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
        AssetDatabase.SaveAssets();
        return $"神農路店家完成：{meshes.Count} 個網格，Prefab {PrefabPath}";
    }

    static Transform Group(string name, Transform parent)
    {
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        return g.transform;
    }

    static void SavePrefab(GameObject root)
    {
        var existing = AssetDatabase.LoadAllAssetsAtPath(MeshPath).OfType<Mesh>().ToList();
        Object container = AssetDatabase.LoadMainAssetAtPath(MeshPath);
        if (container == null)
        {
            var holder = new Mesh { name = "ShennongShops_Meshes" };
            AssetDatabase.CreateAsset(holder, MeshPath);
            container = holder;
        }
        foreach (var m in existing) if (m != container) Object.DestroyImmediate(m, true);
        foreach (var m in meshes) AssetDatabase.AddObjectToAsset(m, container);
        AssetDatabase.SaveAssets();
        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
    }

    // ───────────────────────── W4: west, gate junction → Daxue Rd: 廣場公園 and the car park ─────────────────────────
    // After the Google Maps aerial (scale bar 10 m), measured from Shennong's west sidewalk (x -16.5), the gate cross
    // street's north sidewalk (z 93.3) and Daxue Rd's south sidewalk (20° off square). The whole block west of Shennong:
    //   NE corner: paved plaza with a round paved circle (x -38 .. -16.5, z 120 .. Daxue Rd), Youbike side
    //   north: the park (廣場公園) — lawn and trees up to Daxue Rd, a dirt path across it, a hedge along its south edge
    //   middle: a dirt strip between the hedge and the car park wall
    //   south-west: walled car park (x -104.7 .. -50.3, z 93.3 .. 123.2): asphalt aisles, stall rows, gravel at the back
    //   south-east: a grove of trees between the car park and Shennong Rd
    // The car park is one-way (arrows on the aerial): in at the south-west corner up the west aisle, east along the
    // north aisle, out down the east aisle. The gate area's cross street only reached x -65, so this block carries it on
    // west to the west aisle (x -97), the way it runs on the aerial; the exit is a ramp over its north sidewalk.
    // West of x -110 (more park, farm plots, Yunong Rd) and the cross street's last few metres to the lane at x -106 are
    // built by DistrictRoadsBuilder.

    const float W4West = -110f;                                    // west edge of what is built
    const float LotW = -104.7f, LotE = -50.3f, LotS = 93.3f, LotN = 123.2f;
    const float HedgeS = 130.4f, HedgeN = 131.3f;
    static readonly Vector2 Circle = new(-28.6f, 129.8f);         // the round paved circle in the plaza
    const float CircleR = 6.8f;

    static Material parkLawn, parkSoil, plazaPaving, lotGravel, hedge, lotAsphalt, lineWhite, crossSlabs, crossCurb;

    // ───────────────────────── P1: 林清江紀念公園, the Shennong Rd side (B → the arcade) ─────────────────────────
    // After Google street view (2024-02): the lawn and its random trees come from DistrictRoadsBuilder (公園_林清江紀念公園,
    // which keeps its trees off the plaza, paths and playground below: LinParkClear there, keep the two in step). Here:
    //   the B corner: a red stamped-concrete quarter circle, a grey round plaza behind it with a dark red oval stone
    //     「清江公園」 on a ring of grass; a paved path along Shennong Rd from the plaza to the playground, a path west
    //     across the park to Park Rd's west leg with a branch south, and one along the playground;
    //   by the arcade's north end: a playground (tower with a domed roof, red slide, yellow stairs, a low deck, a spring
    //     rider) on the lawn; square wooden tree benches, green mushroom lamps, stone benches; bare soil under the
    //     trees on the west side. DistrictRoads' lawn stops at z -111 east of x -37, so the strip down to the arcade is
    //     laid here.
    static readonly Vector2 LinCorner = new(-16.5f, -81.25f), LinCircle = new(-28f, -93f), LinPlay = new(-29f, -117.5f);
    const float LinCornerR = 11.5f, LinCircleR = 5f, LinPathY = .06f;
    static readonly (Vector2 a, Vector2 b, float w)[] LinPaths =
    {
        (new(-19.75f, -91f), new(-19.75f, -110.5f), 3.5f),     // along Shennong Rd
        (new(-32.6f, -95f), new(-50f, -101f), 2.5f),            // west across the park
        (new(-50f, -101f), new(-70f, -103.5f), 2.5f),
        (new(-70f, -103.5f), new(-86f, -104f), 2.5f),
        (new(-50f, -101f), new(-50f, -129.8f), 2.5f),           // branch south
        (new(-21.5f, -110.5f), new(-50f, -110.5f), 2.5f),       // along the playground
    };
    static readonly Vector2[] LinTreeBenches = { new(-24f, -98f), new(-24f, -104.5f), new(-41f, -106.5f), new(-38.5f, -114.5f) };

    static Material linRed, linPaving, linSignRed, playBlue, playOrange, playGreen, playRed, playYellow, playTerracotta, seatWood, parkLampGreen;

    static void ParkingArrow(MB mb, Vector2 start, Vector2 forward, float height, bool bend = false)
    {
        var right = new Vector2(forward.y, -forward.x);
        var end = start + forward * 3.1f;
        Paint(mb, lineWhite, start, end, .30f, height);
        if (bend)
        {
            var turn = end + forward * .85f + right * .85f;
            Paint(mb, lineWhite, end - forward * .06f, turn, .30f, height);
            forward = (turn - end).normalized;
            right = new Vector2(forward.y, -forward.x);
            end = turn;
        }
        Vector3 P(Vector2 p) => new(p.x, height, p.y);
        mb.TriFacing(lineWhite, P(end - right * .63f), P(end + right * .63f),
                     P(end + forward * 1.65f), Vector3.up);
    }
}
