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
/// （只留招牌用到的字，Assets/Fonts）。店名都是虛構的。
///
/// 位置（照片小地圖上的定位點換算成 z；|x| 從神農路中線算，人行道外緣 16.5）：
///   西側 B（公園路北）→ 原點：轉角 5 樓便利商店大樓＋一層樓店面（照片寬度縮成 0.85 倍） z -60 ~ -8
///   西側 原點（神農一街/二街）→ 校門十字路口：一長排一層樓小吃街（鐵皮屋頂），北端小公園  z 8 ~ 69
///   西側 校門十字路口 → 大學路：廣場公園＋停車場（依空拍圖；只重建這區：Tools → 神農路 → 重建大學路口西南角廣場與停車場） z 93 ~ 大學路
///   東側 B → 原點：轉角 4 樓便利商店大樓＋一層樓店面（照片寬度縮成 0.85 倍）          z -60 ~ -8
///   東側 原點 → 校門十字路口：果汁店、滷味、帳棚、雞排、鹽水雞、素食、條紋小亭        z 8 ~ 51
///   東側 校門十字路口 → 大學路：空地（還沒有照片）
///   西側 公園路南（C）往北：4 層紅磚拱廊大樓                                       z -179 ~ -113
///   東側 公園旁：兩層樓小吃店＋後面的 6 樓大樓、鳳梨田                              z -123 ~ -176
///   C–S 之間：西側 6 樓公寓＋空地；東側轉角塔樓、捲餅店、草地
///   三興路（S）東南角：5 樓便利商店大樓
///
/// 產生的東西放在 Assets/Prefabs/ShennongShops.prefab（網格在 Assets/Road/Meshes/ShennongShops_Meshes.asset），
/// 場景裡只放一個實例。重新執行會重建這個 Prefab，Prefab 裡的手動修改會被蓋掉；
/// 想微調位置的話，調整場景裡實例底下的物件（會變成 Prefab 覆寫），或改這支腳本再重新執行。
/// </summary>
public static class ShennongShopsBuilder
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
        tarpGreen, curtainPink, leaf, soilBrown, wood, blueWall, teal, grassLot;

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

        LoadW4Materials();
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
        font.atlasPopulationMode = AtlasPopulationMode.Dynamic;
        font.ClearFontAssetData(false);
    }

    static void FreezeFont()
    {
        font.atlasPopulationMode = AtlasPopulationMode.Static;
        EditorUtility.SetDirty(font);
        if (font.atlasTextures.Length > 0) EditorUtility.SetDirty(font.atlasTextures[0]);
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
            BuildArcade(Group("W3_拱廊大樓_公園路南以北_西側", root.transform));
            BuildParkEast(Group("E5_公園旁小吃與鳳梨田_東側", root.transform));
            BuildCToS(Group("CS_公園路南到三興路", root.transform));
            BuildSanxingCorner(Group("S_三興路東南角", root.transform));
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

    // ───────────────────────── mesh builder ─────────────────────────

    sealed class MB
    {
        readonly List<Vector3> v = new();
        readonly List<Vector3> n = new();
        readonly List<(Material m, List<int> t)> subs = new();
        Matrix4x4 M = Matrix4x4.identity;
        readonly Stack<Matrix4x4> stack = new();

        public Matrix4x4 Current => M;
        public void Push(Matrix4x4 m) { stack.Push(M); M = M * m; }
        public void Pop() => M = stack.Pop();

        List<int> T(Material m)
        {
            foreach (var s in subs) if (s.m == m) return s.t;
            var l = new List<int>();
            subs.Add((m, l));
            return l;
        }

        // a quad seen from its front has its corners clockwise: a bottom-left, b top-left, c top-right, d bottom-right
        public void Quad(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            a = M.MultiplyPoint3x4(a); b = M.MultiplyPoint3x4(b); c = M.MultiplyPoint3x4(c); d = M.MultiplyPoint3x4(d);
            var nn = Vector3.Cross(b - a, c - a);
            if (nn.sqrMagnitude < 1e-12f) nn = Vector3.Cross(c - a, d - a);
            nn.Normalize();
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            n.Add(nn); n.Add(nn); n.Add(nn); n.Add(nn);
            var t = T(m);
            t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);
        }

        public void Tri(Material m, Vector3 a, Vector3 b, Vector3 c)
        {
            a = M.MultiplyPoint3x4(a); b = M.MultiplyPoint3x4(b); c = M.MultiplyPoint3x4(c);
            var nn = Vector3.Cross(b - a, c - a).normalized;
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            n.Add(nn); n.Add(nn); n.Add(nn);
            var t = T(m);
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
        }

        public void TriFacing(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 dir)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), dir) >= 0f) Tri(m, a, b, c); else Tri(m, a, c, b);
        }

        public void QuadFacing(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 dir)
        {
            var nn = Vector3.Cross(b - a, c - a);
            if (nn.sqrMagnitude < 1e-12f) nn = Vector3.Cross(c - a, d - a);
            if (Vector3.Dot(nn, dir) >= 0f) Quad(m, a, b, c, d); else Quad(m, d, c, b, a);
        }

        public void Quad2(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Quad(m, a, b, c, d);
            Quad(m, d, c, b, a);
        }

        public void Box(Material m, float x0, float y0, float z0, float x1, float y1, float z1, bool bottom = true)
        {
            if (x1 < x0) (x0, x1) = (x1, x0);
            if (y1 < y0) (y0, y1) = (y1, y0);
            if (z1 < z0) (z0, z1) = (z1, z0);
            Quad(m, new(x0, y0, z0), new(x0, y1, z0), new(x1, y1, z0), new(x1, y0, z0));
            Quad(m, new(x1, y0, z1), new(x1, y1, z1), new(x0, y1, z1), new(x0, y0, z1));
            Quad(m, new(x0, y0, z1), new(x0, y1, z1), new(x0, y1, z0), new(x0, y0, z0));
            Quad(m, new(x1, y0, z0), new(x1, y1, z0), new(x1, y1, z1), new(x1, y0, z1));
            Quad(m, new(x0, y1, z0), new(x0, y1, z1), new(x1, y1, z1), new(x1, y1, z0));
            if (bottom) Quad(m, new(x0, y0, z1), new(x0, y0, z0), new(x1, y0, z0), new(x1, y0, z1));
        }

        // A corrugated sheet: the profile (a triangle wave) runs along u, the ridges along w; it faces 'up'.
        public void Corrugated(Material m, Vector3 o, Vector3 u, float uLen, Vector3 w, float wLen, Vector3 up,
                               float pitch = .2f, float depth = .035f, bool underside = false)
        {
            u.Normalize(); w.Normalize(); up.Normalize();
            int cnt = Mathf.Max(2, Mathf.RoundToInt(uLen / (pitch * .5f)));
            float step = uLen / cnt;
            for (int i = 0; i < cnt; i++)
            {
                var p0 = o + u * (i * step) + up * ((i % 2) * depth);
                var p1 = o + u * ((i + 1) * step) + up * (((i + 1) % 2) * depth);
                QuadFacing(m, p0, p0 + w * wLen, p1 + w * wLen, p1, up);
            }
            if (underside)
                QuadFacing(m, o, o + w * wLen, o + w * wLen + u * uLen, o + u * uLen, -up);
        }

        // Wall face in the plane z = zf facing -z: the rectangle [x0,x1]×[ys,yt] minus the upper half disc (cx, ys, r).
        public void ArchSpandrel(Material m, float x0, float x1, float ys, float yt, float cx, float r, float zf, int seg = 14)
        {
            if (cx - r > x0) Quad(m, new(x0, ys, zf), new(x0, yt, zf), new(cx - r, yt, zf), new(cx - r, ys, zf));
            if (x1 > cx + r) Quad(m, new(cx + r, ys, zf), new(cx + r, yt, zf), new(x1, yt, zf), new(x1, ys, zf));
            for (int i = 0; i < seg; i++)
            {
                float a0 = Mathf.PI * (1f - (float)i / seg), a1 = Mathf.PI * (1f - (float)(i + 1) / seg);
                var A0 = new Vector3(cx + r * Mathf.Cos(a0), ys + r * Mathf.Sin(a0), zf);
                var A1 = new Vector3(cx + r * Mathf.Cos(a1), ys + r * Mathf.Sin(a1), zf);
                Quad(m, A0, new(A0.x, yt, zf), new(A1.x, yt, zf), A1);
            }
        }

        // The arch's underside through the wall (z0..z1), facing the arch centre.
        public void Intrados(Material m, float cx, float ys, float r, float z0, float z1, int seg = 14)
        {
            for (int i = 0; i < seg; i++)
            {
                float a0 = Mathf.PI * (1f - (float)i / seg), a1 = Mathf.PI * (1f - (float)(i + 1) / seg);
                var A0 = new Vector3(cx + r * Mathf.Cos(a0), ys + r * Mathf.Sin(a0), 0f);
                var A1 = new Vector3(cx + r * Mathf.Cos(a1), ys + r * Mathf.Sin(a1), 0f);
                var mid = (A0 + A1) * .5f;
                QuadFacing(m, A0 + Vector3.forward * z0, A0 + Vector3.forward * z1, A1 + Vector3.forward * z1, A1 + Vector3.forward * z0,
                    new Vector3(cx, ys, 0f) - mid);
            }
        }

        // A moulding round an arch: the band between r and r + t, standing p proud of the wall plane zf.
        public void ArchRing(Material m, float cx, float ys, float r, float t, float zf, float p, int seg = 14)
        {
            float zp = zf - p;
            for (int i = 0; i < seg; i++)
            {
                float a0 = Mathf.PI * (1f - (float)i / seg), a1 = Mathf.PI * (1f - (float)(i + 1) / seg);
                Vector3 P(float a, float rad, float z) => new(cx + rad * Mathf.Cos(a), ys + rad * Mathf.Sin(a), z);
                QuadFacing(m, P(a0, r, zp), P(a0, r + t, zp), P(a1, r + t, zp), P(a1, r, zp), Vector3.back);
                var outward = P((a0 + a1) * .5f, 1f, 0f) - new Vector3(cx, ys, 0f);
                QuadFacing(m, P(a0, r + t, zp), P(a0, r + t, zf), P(a1, r + t, zf), P(a1, r + t, zp), outward);
                QuadFacing(m, P(a0, r, zp), P(a0, r, zf), P(a1, r, zf), P(a1, r, zp), -outward);
            }
        }

        // Half disc (cx, ys, r) in the plane z = zf, facing -z (an arched window's glass).
        public void HalfDisc(Material m, float cx, float ys, float r, float zf, int seg = 14)
        {
            var c = new Vector3(cx, ys, zf);
            for (int i = 0; i < seg; i++)
            {
                float a0 = Mathf.PI * (1f - (float)i / seg), a1 = Mathf.PI * (1f - (float)(i + 1) / seg);
                TriFacing(m, c, new(cx + r * Mathf.Cos(a0), ys + r * Mathf.Sin(a0), zf), new(cx + r * Mathf.Cos(a1), ys + r * Mathf.Sin(a1), zf), Vector3.back);
            }
        }

        public int VertexCount => v.Count;

        public Mesh ToMesh(string name, out Material[] materials)
        {
            var mesh = new Mesh { name = name };
            if (v.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) mesh.SetTriangles(subs[i].t, i);
            mesh.RecalculateBounds();
            materials = subs.Select(s => s.m).ToArray();
            return mesh;
        }
    }

    // ───────────────────────── buildings ─────────────────────────

    // A building in its own frame: local x runs along the street (0..L, left to right as seen from the road),
    // local z goes away from the street (front wall at z = 0, facing the road), y up.
    sealed class Bld
    {
        public GameObject Go;
        public readonly MB Mb = new();
        public float L, D;
        public Transform T => Go.transform;
    }

    // side -1: west of Shennong Rd (front faces +x), +1: east (front faces -x). The building covers zA..zB.
    static Bld NewBuilding(Transform parent, string name, int side, float xFront, float zA, float zB, float depth)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        if (side < 0)
        {
            go.transform.localPosition = new Vector3(-xFront, 0f, zA);
            go.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
        }
        else
        {
            go.transform.localPosition = new Vector3(xFront, 0f, zB);
            go.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
        }
        return new Bld { Go = go, L = zB - zA, D = depth };
    }

    static void Finish(Bld b, Vector3 colMin, Vector3 colMax)
    {
        var mesh = b.Mb.ToMesh(b.Go.name, out var mats);
        meshes.Add(mesh);
        b.Go.AddComponent<MeshFilter>().sharedMesh = mesh;
        b.Go.AddComponent<MeshRenderer>().sharedMaterials = mats;
        var col = b.Go.AddComponent<BoxCollider>();
        col.center = (colMin + colMax) * .5f;
        col.size = colMax - colMin;
    }

    static void Finish(Bld b, float height) => Finish(b, Vector3.zero, new Vector3(b.L, height, b.D));

    // Frames for the four outer faces of a building, so windows can be drawn the same way on each:
    // facade x runs left to right as seen from outside, facade -z points out of the building.
    static Matrix4x4 Face(int f, float L, float D) => f switch
    {
        0 => Matrix4x4.identity,                                                                     // front (street)
        1 => Matrix4x4.TRS(new Vector3(0f, 0f, D), Quaternion.Euler(0f, 90f, 0f), Vector3.one),      // left end (x = 0)
        2 => Matrix4x4.TRS(new Vector3(L, 0f, 0f), Quaternion.Euler(0f, -90f, 0f), Vector3.one),     // right end (x = L)
        _ => Matrix4x4.TRS(new Vector3(L, 0f, D), Quaternion.Euler(0f, 180f, 0f), Vector3.one),      // back
    };

    static float FaceWidth(int f, float L, float D) => f == 1 || f == 2 ? D : L;

    // ───────────────────────── text ─────────────────────────

    static TextMeshPro Text(Bld b, string s, Vector3 pos, Vector2 size, Color col, Matrix4x4? frame = null, bool vertical = false, float maxSize = 40f)
    {
        var f = frame ?? Matrix4x4.identity;
        var go = new GameObject("招牌_" + s.Replace("\n", " "));
        go.transform.SetParent(b.T, false);
        go.transform.localPosition = f.MultiplyPoint3x4(pos);
        go.transform.localRotation = Quaternion.LookRotation(f.MultiplyVector(Vector3.forward), f.MultiplyVector(Vector3.up));
        var t = go.AddComponent<TextMeshPro>();
        t.font = font;
        t.text = vertical ? string.Join("\n", s.ToCharArray()) : s;
        t.color = col;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.enableAutoSizing = true;
        t.fontSizeMin = .2f;
        t.fontSizeMax = maxSize;
        t.lineSpacing = vertical ? -28f : 0f;
        t.rectTransform.sizeDelta = size;
        t.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        t.ForceMeshUpdate();
        return t;
    }

    // A sign board standing out of facade plane z = 0 (frame = which face), with its text.
    static void Board(Bld b, Material m, string s, Color col, float x0, float y0, float x1, float y1, float z0 = -.12f,
                      Matrix4x4? frame = null, bool vertical = false, float pad = .12f, float maxSize = 40f)
    {
        var f = frame ?? Matrix4x4.identity;
        b.Mb.Push(f);
        b.Mb.Box(m, x0, y0, z0, x1, y1, 0f);
        b.Mb.Pop();
        if (!string.IsNullOrEmpty(s))
            Text(b, s, new Vector3((x0 + x1) * .5f, (y0 + y1) * .5f, z0 - .012f), new Vector2(x1 - x0 - 2 * pad, y1 - y0 - 2 * pad), col, f, vertical, maxSize);
    }

    // ───────────────────────── facade parts ─────────────────────────

    static void Window(MB mb, float x, float y, float w, float h, int cols = 2, Material frame = null, bool sill = true, bool arched = false)
    {
        frame ??= trim;
        const float ft = .07f, fz = -.06f;
        float top = arched ? y + h - w * .5f : y + h;     // arched: h is the total height including the half circle
        mb.Quad(glass, new(x, y, -.012f), new(x, top, -.012f), new(x + w, top, -.012f), new(x + w, y, -.012f));
        mb.Box(frame, x - ft, y - ft, fz, x + w + ft, y, 0f);
        mb.Box(frame, x - ft, y, fz, x, top, 0f);
        mb.Box(frame, x + w, y, fz, x + w + ft, top, 0f);
        if (arched)
        {
            mb.HalfDisc(glass, x + w * .5f, top, w * .5f, -.012f);
            mb.ArchRing(frame, x + w * .5f, top, w * .5f, ft + .05f, 0f, -fz);
            mb.Box(frame, x, top - .03f, fz * .7f, x + w, top + .03f, 0f);
        }
        else mb.Box(frame, x - ft, top, fz, x + w + ft, top + ft, 0f);
        for (int i = 1; i < cols; i++)
        {
            float mx = x + w * i / cols;
            mb.Box(frame, mx - .025f, y, fz * .6f, mx + .025f, top, 0f);
        }
        if (sill) mb.Box(frame, x - .12f, y - ft - .06f, -.14f, x + w + .12f, y - ft, 0f);
    }

    // Window bars (security grille) in front of a window, common on Taiwanese houses.
    static void Grille(MB mb, float x, float y, float w, float h)
    {
        for (float gx = x + .15f; gx < x + w - .05f; gx += .15f) mb.Box(railing, gx - .012f, y, -.14f, gx + .012f, y + h, -.11f);
        for (int i = 0; i <= 3; i++) { float gy = y + h * i / 3f; mb.Box(railing, x, gy - .015f, -.15f, x + w, gy + .015f, -.10f); }
    }

    static void Railing(MB mb, float x0, float x1, float y, float z, float h = 1.05f, float post = .12f, float gap = .14f, Material m = null)
    {
        m ??= railing;
        mb.Box(m, x0, y + h - .06f, z - .04f, x1, y + h, z + .04f);
        mb.Box(m, x0, y + .1f, z - .02f, x1, y + .14f, z + .02f);
        for (float px = x0; px <= x1 + .001f; px += gap) mb.Box(m, px - post * .15f, y, z - .015f, px + post * .15f, y + h - .06f, z + .015f);
    }

    static void ShutterDoor(MB mb, float x0, float x1, float y0, float y1, float z = .15f)
    {
        mb.Corrugated(shutter, new Vector3(x0, y0, z), Vector3.up, y1 - y0, Vector3.right, x1 - x0, Vector3.back, .1f, .02f);
        mb.Box(steel, x0 - .04f, y0, z - .05f, x0, y1, z + .05f);
        mb.Box(steel, x1, y0, z - .05f, x1 + .04f, y1, z + .05f);
        mb.Box(shutter, x0, y1 - .28f, z - .12f, x1, y1, z + .05f);    // roller housing
    }

    static void GlassFront(MB mb, float x0, float x1, float y0, float y1, float z = .2f, float mull = 1.3f)
    {
        mb.Quad(glass, new(x0, y0, z), new(x0, y1, z), new(x1, y1, z), new(x1, y0, z));
        int n = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / mull));
        for (int i = 0; i <= n; i++)
        {
            float mx = Mathf.Lerp(x0, x1, (float)i / n);
            mb.Box(steel, mx - .04f, y0, z - .06f, mx + .04f, y1, z);
        }
        mb.Box(steel, x0, y0, z - .06f, x1, y0 + .12f, z);
        mb.Box(steel, x0, y1 - .08f, z - .06f, x1, y1, z);
        mb.Box(steel, x0, y0 + 2.1f, z - .05f, x1, y0 + 2.16f, z);
    }

    // An open shop front: a dark recess with a stainless counter at the front.
    static void OpenFront(MB mb, float x0, float x1, float y0, float y1, float depth = 3.2f, bool counterTop = true)
    {
        mb.Quad(interior, new(x0, y0, depth), new(x0, y1, depth), new(x1, y1, depth), new(x1, y0, depth));
        mb.QuadFacing(interior, new(x0, y1, 0f), new(x0, y1, depth), new(x1, y1, depth), new(x1, y1, 0f), Vector3.down);
        mb.QuadFacing(interior, new(x0, y0, 0f), new(x0, y1, 0f), new(x0, y1, depth), new(x0, y0, depth), Vector3.right);
        mb.QuadFacing(interior, new(x1, y0, 0f), new(x1, y1, 0f), new(x1, y1, depth), new(x1, y0, depth), Vector3.left);
        if (counterTop)
        {
            float cw = Mathf.Min(x1 - x0 - .9f, 2.6f);
            mb.Box(counter, x0 + .25f, y0, .25f, x0 + .25f + cw, y0 + .9f, .85f);
            mb.Box(steel, x0 + .25f, y0 + .9f, .2f, x0 + .25f + cw, y0 + .95f, .9f);
            mb.Box(counter, x0 + .4f, y0 + .95f, .4f, x0 + .25f + cw - .2f, y0 + 1.45f, .7f);    // glass case / hot plate
        }
        // shelves at the back wall
        for (int i = 0; i < 3; i++) mb.Box(counter, x0 + .3f, y0 + .9f + i * .5f, depth - .45f, x1 - .3f, y0 + .94f + i * .5f, depth);
    }

    static void FlatAwning(MB mb, float x0, float x1, float yTop, float depth, float drop, Material a, Material b = null, float stripe = .45f, float valance = .22f)
    {
        b ??= a;
        int n = b == a ? 1 : Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / stripe));
        float yBot = yTop - drop;
        for (int i = 0; i < n; i++)
        {
            float s0 = Mathf.Lerp(x0, x1, (float)i / n), s1 = Mathf.Lerp(x0, x1, (float)(i + 1) / n);
            var m = i % 2 == 0 ? a : b;
            mb.QuadFacing(m, new(s0, yTop, 0f), new(s0, yBot, -depth), new(s1, yBot, -depth), new(s1, yTop, 0f), Vector3.up);
            mb.QuadFacing(m, new(s0, yTop - .03f, 0f), new(s0, yBot - .03f, -depth), new(s1, yBot - .03f, -depth), new(s1, yTop - .03f, 0f), Vector3.down);
            mb.QuadFacing(m, new(s0, yBot, -depth), new(s0, yBot - valance, -depth), new(s1, yBot - valance, -depth), new(s1, yBot, -depth), Vector3.back);
            mb.QuadFacing(m, new(s0, yBot, -depth + .01f), new(s0, yBot - valance, -depth + .01f), new(s1, yBot - valance, -depth + .01f), new(s1, yBot, -depth + .01f), Vector3.forward);
        }
        // side cheeks
        foreach (float sx in new[] { x0, x1 })
            mb.TriFacing(a, new(sx, yTop, 0f), new(sx, yBot, -depth), new(sx, yBot - valance, -depth), sx == x0 ? Vector3.left : Vector3.right);
        // supports
        mb.Box(steel, x0 + .05f, yBot - .02f, -depth + .05f, x0 + .1f, yTop, -.02f);
        mb.Box(steel, x1 - .1f, yBot - .02f, -depth + .05f, x1 - .05f, yTop, -.02f);
    }

    // Scalloped edge (hanging half-rounds) along x at height y, plane z.
    static void Scallops(MB mb, Material m, float x0, float x1, float y, float z, float w = .45f, float h = .18f)
    {
        int n = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / w));
        float sw = (x1 - x0) / n;
        for (int i = 0; i < n; i++)
        {
            float a = x0 + i * sw;
            for (int k = 0; k < 4; k++)
            {
                float t0 = k / 4f, t1 = (k + 1) / 4f;
                float y0 = y - h * Mathf.Sin(Mathf.PI * t0), y1 = y - h * Mathf.Sin(Mathf.PI * t1);
                mb.Quad2(m, new(a + sw * t0, y0, z), new(a + sw * t0, y, z), new(a + sw * t1, y, z), new(a + sw * t1, y1, z));
            }
        }
    }

    static void Plant(MB mb, float x, float z, float s = 1f, Material pot = null)
    {
        pot ??= concrete;
        mb.Box(pot, x - .25f * s, Walk, z - .25f * s, x + .25f * s, Walk + .45f * s, z + .25f * s);
        float h = Walk + .45f * s;
        mb.Push(Matrix4x4.TRS(new Vector3(x, h + .35f * s, z), Quaternion.Euler(35f, 45f, 20f), Vector3.one * s));
        mb.Box(leaf, -.33f, -.33f, -.33f, .33f, .33f, .33f);
        mb.Pop();
        mb.Push(Matrix4x4.TRS(new Vector3(x + .1f * s, h + .7f * s, z - .05f), Quaternion.Euler(10f, 20f, 40f), Vector3.one * s));
        mb.Box(leaf, -.22f, -.22f, -.22f, .22f, .22f, .22f);
        mb.Pop();
    }

    static float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    // ───────────────────────── one-storey shop rows ─────────────────────────

    enum Front { Open, Shutter, Glass, HalfShutter }
    enum Roof { Gable, Flat, Lean }
    enum Awn { None, Flat, Striped }

    sealed class Seg
    {
        public float W;
        public Front Front = Front.Open;
        public Material Wall;
        public Awn Awning = Awn.None;
        public Material AwnA, AwnB;
        public float AwnDepth = 2f;
        public string Sign; public Material SignMat; public Color SignCol = Color.white;
        public bool RoofSign;          // billboard standing on the roof instead of a fascia board
        public float RoofSignH = 1.8f;
        public string Vertical; public Material VertMat; public Color VertCol = Color.white;
        public int Plants;
    }

    // One continuous one-storey building made of shop units side by side.
    static Bld Row(Transform parent, string name, int side, float xFront, float zA, float depth, float eave, Roof roof,
                   Material roofMat, Material shell, params Seg[] segs)
    {
        float L = segs.Sum(s => s.W);
        var b = NewBuilding(parent, name, side, xFront, zA, zA + L, depth);
        var mb = b.Mb;
        const float pil = .25f, head = 2.8f;

        // shell: back and end walls
        mb.Box(shell, 0f, 0f, depth - .25f, L, eave, depth);
        mb.Box(shell, 0f, 0f, .25f, .25f, eave, depth - .25f);
        mb.Box(shell, L - .25f, 0f, .25f, L, eave, depth - .25f);

        float x = 0f;
        foreach (var s in segs)
        {
            var wall = s.Wall ?? shell;
            float x0 = x, x1 = x + s.W, o0 = x0 + pil, o1 = x1 - pil;
            mb.Box(wall, x0, 0f, 0f, o0, eave, .3f);
            mb.Box(wall, o1, 0f, 0f, x1, eave, .3f);
            mb.Box(wall, o0, head, 0f, o1, eave, .3f);
            switch (s.Front)
            {
                case Front.Open: OpenFront(mb, o0, o1, Walk, head); break;
                case Front.Shutter: ShutterDoor(mb, o0, o1, Walk, head); break;
                case Front.Glass: GlassFront(mb, o0, o1, Walk, head); break;
                case Front.HalfShutter:
                    float mid = (o0 + o1) * .5f;
                    ShutterDoor(mb, o0, mid, Walk, head);
                    OpenFront(mb, mid, o1, Walk, head);
                    break;
            }
            if (s.Awning != Awn.None)
                FlatAwning(mb, x0 + .1f, x1 - .1f, head + .05f, s.AwnDepth, .45f, s.AwnA ?? awnGreen, s.Awning == Awn.Striped ? s.AwnB ?? awnWhite : null);
            if (!string.IsNullOrEmpty(s.Sign) || s.SignMat != null)
            {
                if (s.RoofSign)
                {
                    float y0 = eave + .25f, y1 = y0 + s.RoofSignH;
                    Board(b, s.SignMat ?? signWhite, s.Sign, s.SignCol, x0 + .15f, y0, x1 - .15f, y1, -.2f, pad: .2f);
                    mb.Box(steel, x0 + .6f, eave, .1f, x0 + .7f, y0 + .2f, .6f);
                    mb.Box(steel, x1 - .7f, eave, .1f, x1 - .6f, y0 + .2f, .6f);
                }
                else Board(b, s.SignMat ?? signWhite, s.Sign, s.SignCol, x0 + .3f, head + .3f, x1 - .3f, eave - .08f, -.16f, pad: .1f);
            }
            if (!string.IsNullOrEmpty(s.Vertical))
                Board(b, s.VertMat ?? signRed, s.Vertical, s.VertCol, x1 - .95f, .9f, x1 - .3f, head - .1f, -.1f, vertical: true, pad: .06f);
            for (int i = 0; i < s.Plants; i++) Plant(mb, x0 + .6f + i * .8f, R(-1.6f, -.9f), R(.8f, 1.1f));
            x = x1;
        }

        float ov = .45f;
        switch (roof)
        {
            case Roof.Flat:
                mb.Box(concrete, 0f, eave - .12f, 0f, L, eave, depth);
                mb.Box(shell, 0f, eave, depth - .2f, L, eave + .45f, depth);
                mb.Box(shell, 0f, eave, 0f, .2f, eave + .45f, depth);
                mb.Box(shell, L - .2f, eave, 0f, L, eave + .45f, depth);
                x = 0f;
                foreach (var s in segs) { mb.Box(s.Wall ?? shell, x, eave, 0f, x + s.W, eave + .45f, .2f); x += s.W; }
                break;
            case Roof.Gable:
            {
                float half = depth * .5f, rise = half * .28f;
                float yR = eave + rise, yE = eave - ov * .28f;
                mb.Corrugated(roofMat, new Vector3(-.3f, yE, -ov), Vector3.right, L + .6f, new Vector3(0f, yR - yE, half + ov), new Vector3(0f, yR - yE, half + ov).magnitude,
                    new Vector3(0f, half + ov, -(yR - yE)), .22f, .035f, true);
                mb.Corrugated(roofMat, new Vector3(-.3f, yE, depth + ov), Vector3.right, L + .6f, new Vector3(0f, yR - yE, -(half + ov)), new Vector3(0f, yR - yE, half + ov).magnitude,
                    new Vector3(0f, half + ov, yR - yE), .22f, .035f, true);
                mb.Box(roofMat, -.3f, yR - .02f, half - .2f, L + .3f, yR + .1f, half + .2f);
                mb.TriFacing(shell, new(0f, eave, 0f), new(0f, yR, half), new(0f, eave, depth), Vector3.left);
                mb.TriFacing(shell, new(L, eave, 0f), new(L, yR, half), new(L, eave, depth), Vector3.right);
                mb.Box(shell, -.3f, yE - .2f, -ov - .02f, L + .3f, yE + .02f, -ov + .03f);      // fascia board
                break;
            }
            case Roof.Lean:
            {
                float yF = eave + .5f, yB = eave - .2f;
                mb.Corrugated(roofMat, new Vector3(-.3f, yF, -ov), Vector3.right, L + .6f, new Vector3(0f, yB - yF, depth + 2 * ov), new Vector3(0f, yB - yF, depth + 2 * ov).magnitude,
                    new Vector3(0f, depth + 2 * ov, yF - yB), .22f, .035f, true);
                x = 0f;
                foreach (var s in segs) { mb.Box(s.Wall ?? shell, x, eave, 0f, x + s.W, yF, .3f); x += s.W; }
                mb.Box(shell, 0f, eave, .3f, .25f, yF, depth);
                mb.Box(shell, L - .25f, eave, .3f, L, yF, depth);
                break;
            }
        }
        Finish(b, eave);
        return b;
    }

    // ───────────────────────── mid-rise with a store on the ground floor ─────────────────────────

    sealed class MidRise
    {
        public int Floors = 5;
        public float GroundH = 4.2f, FloorH = 3.1f;
        public Material Wall, Accent, Frame, Loggia;
        public string Store, StoreSub; public Material Band, StripeA, StripeB; public Color StoreCol = Color.white;
        public int CornerEnd;               // 1: the x = 0 end faces a side street, 2: the x = L end
        public float BaseH;                 // raised ground floor on a stone base (with steps)
        public bool HipRoof;
        public int Bays = 5;
        public bool Strips;                 // vertical accent strips between bays
        public bool Grilles;
    }

    static Bld BuildMidRise(Transform parent, string name, int side, float xFront, float zA, float zB, float depth, MidRise p)
    {
        var b = NewBuilding(parent, name, side, xFront, zA, zB, depth);
        var mb = b.Mb;
        float L = b.L, D = depth, g = p.GroundH, top = g + (p.Floors - 1) * p.FloorH;
        float floor0 = Walk + p.BaseH;

        // ground floor: glass store front, recessed .6 m, wrapping round the corner end
        if (p.BaseH > 0f)
        {
            mb.Box(stone, -.1f, 0f, -.1f, L + .1f, floor0, D);
            for (int i = 0; i < 3; i++)
            {
                float sh = floor0 * (i + 1) / 4f;
                mb.Box(stone, L * .35f, 0f, -1.4f + i * .4f, L * .65f, sh, -.1f);
            }
        }
        mb.Box(p.Wall, 0f, 0f, D - .3f, L, g, D);
        mb.Box(p.Wall, 0f, 0f, 0f, .6f, g, D);
        mb.Box(p.Wall, L - .6f, 0f, 0f, L, g, D);
        GlassFront(mb, .6f, L - .6f, floor0, g - 1.05f, .6f, 1.6f);
        mb.Quad(interior, new(.6f, g - 1.05f, .6f), new(.6f, g - .9f, .6f), new(L - .6f, g - .9f, .6f), new(L - .6f, g - 1.05f, .6f));
        if (p.CornerEnd != 0)
        {
            var f = Face(p.CornerEnd, L, D);
            mb.Push(f);
            GlassFront(mb, .8f, D - 2.5f, floor0, g - 1.05f, -.02f, 1.6f);
            mb.Pop();
        }
        // store band (fascia with two stripes) across the front and round the corner
        void StoreBand(int face)
        {
            float w = FaceWidth(face, L, D);
            var f = Face(face, L, D);
            mb.Push(f);
            mb.Box(p.Band, -.15f, g - 1.05f, -.35f, w + .15f, g - .05f, 0f);
            mb.Box(p.StripeA, -.15f, g - .45f, -.37f, w + .15f, g - .3f, -.35f);
            mb.Box(p.StripeB, -.15f, g - .3f, -.37f, w + .15f, g - .17f, -.35f);
            mb.Box(p.Frame ?? trim, -.2f, g - .05f, -.5f, w + .2f, g + .12f, 0f);       // slab edge / canopy
            mb.Pop();
            if (!string.IsNullOrEmpty(p.Store))
                Text(b, p.Store, new Vector3(w * .5f, g - .8f, -.37f), new Vector2(Mathf.Min(w - 1f, 7f), .42f), p.StoreCol, f);
        }
        StoreBand(0);
        if (p.CornerEnd != 0) StoreBand(p.CornerEnd);
        if (!string.IsNullOrEmpty(p.StoreSub))
        {
            // a pole sign beside the store, like the convenience stores in the photos
            float px = p.CornerEnd == 1 ? -1.4f : L + 1.4f;
            mb.Box(steel, px - .1f, 0f, -1.5f, px + .1f, 6.2f, -1.3f);
            mb.Box(p.Band, px - .9f, 6.2f, -1.55f, px + .9f, 7.6f, -1.25f);
            mb.Box(p.StripeA, px - .9f, 6.05f, -1.57f, px + .9f, 6.2f, -1.23f);
            Text(b, p.StoreSub, new Vector3(px, 7.15f, -1.565f), new Vector2(1.5f, .6f), p.StoreCol);
            Text(b, p.Store, new Vector3(px, 6.55f, -1.565f), new Vector2(1.6f, .4f), p.StoreCol);
        }

        // upper floors: solid mass + windows / loggias on every face
        mb.Box(p.Wall, 0f, g, 0f, L, top, D);
        for (int face = 0; face < 4; face++)
        {
            float w = FaceWidth(face, L, D);
            int bays = face == 0 ? p.Bays : Mathf.Max(1, Mathf.RoundToInt(w / 4.2f));
            float bw = w / bays;
            mb.Push(Face(face, L, D));
            for (int fl = 1; fl < p.Floors; fl++)
            {
                float y = g + (fl - 1) * p.FloorH;
                mb.Box(p.Frame ?? trim, -.02f, y - .08f, -.08f, w + .02f, y + .08f, 0f);
                for (int i = 0; i < bays; i++)
                {
                    float bx = i * bw;
                    bool loggia = face == 0 && p.Loggia != null && i % 2 == 1;
                    if (loggia)
                    {
                        float lx0 = bx + .35f, lx1 = bx + bw - .35f;
                        mb.Quad(p.Loggia, new(lx0, y + .1f, -.01f), new(lx0, y + p.FloorH - .35f, -.01f), new(lx1, y + p.FloorH - .35f, -.01f), new(lx1, y + .1f, -.01f));
                        mb.Box(p.Wall, lx0, y + .1f, -.35f, lx1, y + .2f, 0f);
                        Railing(mb, lx0, lx1, y + .2f, -.3f, 1f, .12f, .12f);
                    }
                    else
                    {
                        float ww = Mathf.Min(bw * .58f, 2.2f);
                        Window(mb, bx + (bw - ww) * .5f, y + .9f, ww, 1.45f, 2, p.Frame);
                        if (p.Grilles) Grille(mb, bx + (bw - ww) * .5f, y + .9f, ww, 1.45f);
                    }
                }
            }
            if (p.Strips && p.Accent != null)
                for (int i = 0; i <= bays; i++)
                {
                    float sx = Mathf.Clamp(i * bw, .3f, w - .3f);
                    mb.Box(p.Accent, sx - .3f, g, -.12f, sx + .3f, top + (p.HipRoof ? 0f : .9f), 0f);
                }
            mb.Pop();
        }

        if (p.HipRoof)
        {
            // steep tiled mansard round the top (visible from the street, like on the photo) with a flat roof inside
            float ov = .6f, inset = 1.3f, hgt = 2.4f;
            mb.Box(p.Frame ?? trim, -ov, top, -ov, L + ov, top + .35f, D + ov);
            float y0 = top + .35f, y1 = y0 + hgt;
            Vector3 A = new(-ov, y0, -ov), B = new(L + ov, y0, -ov), Cc = new(L + ov, y0, D + ov), Dd = new(-ov, y0, D + ov);
            Vector3 a = new(inset, y1, inset), bb = new(L - inset, y1, inset), c = new(L - inset, y1, D - inset), d = new(inset, y1, D - inset);
            mb.QuadFacing(roofTile, A, a, bb, B, new Vector3(0f, 1f, -1f));
            mb.QuadFacing(roofTile, B, bb, c, Cc, new Vector3(1f, 1f, 0f));
            mb.QuadFacing(roofTile, Cc, c, d, Dd, new Vector3(0f, 1f, 1f));
            mb.QuadFacing(roofTile, Dd, d, a, A, new Vector3(-1f, 1f, 0f));
            mb.QuadFacing(concrete, a, d, c, bb, Vector3.up);
            mb.Box(trim, inset - .1f, y1 - .05f, inset - .1f, L - inset + .1f, y1 + .12f, D - inset + .1f);
            // dormer like the one on the photo
            float dx = L * .45f, dz = (inset + ov) * .5f;
            mb.Box(p.Wall, dx, y0, dz - .2f, dx + 1.4f, y0 + 1.5f, inset + .5f);
            mb.Push(Matrix4x4.Translate(new Vector3(0f, 0f, dz - .2f)));
            Window(mb, dx + .35f, y0 + .4f, .7f, .8f, 1, p.Frame, false);
            mb.Pop();
            mb.QuadFacing(roofTile, new(dx - .2f, y0 + 1.4f, dz - .4f), new(dx + .7f, y0 + 2f, dz - .4f), new(dx + .7f, y0 + 2f, inset + .6f), new(dx - .2f, y0 + 1.4f, inset + .6f), new Vector3(-1f, 1f, 0f));
            mb.QuadFacing(roofTile, new(dx + .7f, y0 + 2f, dz - .4f), new(dx + 1.6f, y0 + 1.4f, dz - .4f), new(dx + 1.6f, y0 + 1.4f, inset + .6f), new(dx + .7f, y0 + 2f, inset + .6f), new Vector3(1f, 1f, 0f));
        }
        else
        {
            // parapet with a rail and a stair house on the roof
            mb.Box(p.Wall, 0f, top, 0f, L, top + .9f, .25f);
            mb.Box(p.Wall, 0f, top, D - .25f, L, top + .9f, D);
            mb.Box(p.Wall, 0f, top, 0f, .25f, top + .9f, D);
            mb.Box(p.Wall, L - .25f, top, 0f, L, top + .9f, D);
            mb.Box(concrete, 0f, top - .05f, 0f, L, top + .05f, D);
            Railing(mb, .1f, L - .1f, top + .9f, .12f, .8f, .1f, 1.2f);
            mb.Box(p.Wall, L * .6f, top, D * .45f, L * .6f + 3.2f, top + 2.8f, D * .45f + 4f);
            mb.Box(p.Frame ?? trim, L * .6f - .2f, top + 2.8f, D * .45f - .2f, L * .6f + 3.4f, top + 3f, D * .45f + 4.2f);
            mb.Box(steel, L * .25f, top, D * .6f, L * .25f + 1.2f, top + 1.6f, D * .6f + 1.2f);        // water tank stand
            mb.Box(railing, L * .25f + .1f, top + 1.6f, D * .6f + .1f, L * .25f + 1.1f, top + 2.5f, D * .6f + 1.1f);
        }
        Finish(b, new Vector3(0f, 0f, 0f), new Vector3(L, top, D));
        return b;
    }

    // forecourt slab between the sidewalk and the buildings (same height as the sidewalk)
    static void Forecourt(Transform parent, int side, float zA, float zB, float xOut, Material m = null, string name = "Forecourt")
    {
        var b = NewBuilding(parent, name, side, WalkEdge, zA, zB, xOut - WalkEdge);
        b.Mb.Box(m ?? concrete, 0f, 0f, 0f, b.L, Walk, b.D);
        Finish(b, Walk);
    }

    // ───────────────────────── W1: west, B (Park Rd North) → origin ─────────────────────────
    // The row stands one block south of the soy-milk row (across the origin's side street from it). The block B → origin
    // is only 60 m long, so the shop widths from the photos are scaled by ~0.85 to fit between the two side streets.

    static void BuildWestBToOrigin(Transform g)
    {
        const int W = -1;
        Forecourt(g, W, -60.4f, -7.6f, 40f);
        BuildMidRise(g, "好日子超商大樓", W, 18f, -59.7f, -44.5f, 15f, new MidRise
        {
            Floors = 5, GroundH = 4.2f, FloorH = 3.1f, Wall = greyTile, Accent = darkTile, Frame = trim, Loggia = interior,
            Store = "好日子超商", StoreSub = "24H", Band = signWhite, StripeA = signBlue, StripeB = signYellow, StoreCol = C(0x1D4FA0),
            CornerEnd = 1, Bays = 5, Strips = true,
        });
        Row(g, "綠蔭咖啡", W, 22f, -44.5f, 9f, 3.8f, Roof.Lean, roofBlue, wallWhite,
            new Seg { W = 6.8f, Front = Front.Open, Wall = wallWhite, Sign = "綠蔭咖啡", SignMat = signWhite, SignCol = C(0x2A8A5E), Plants = 7,
                      Awning = Awn.Flat, AwnA = awnBlue, AwnDepth = 2.6f });
        Row(g, "早晨食堂", W, 21f, -37.7f, 10f, 4.2f, Roof.Flat, null, blueWall,
            new Seg { W = 6.8f, Front = Front.Glass, Wall = blueWall, Sign = "早晨食堂 Morning", SignMat = signNavy, SignCol = Color.white,
                      Vertical = "早午餐", VertMat = signWhite, VertCol = C(0x1D4FA0) });
        Row(g, "清茶坊", W, 21f, -30.9f, 9f, 3.9f, Roof.Flat, null, wallCream,
            new Seg { W = 5.1f, Front = Front.Open, Wall = wallCream, Sign = "清茶坊", SignMat = signWhite, SignCol = C(0x1F7A55), RoofSign = true, RoofSignH = 1.6f,
                      Awning = Awn.Flat, AwnA = awnBlack, AwnDepth = 1.6f });
        Row(g, "小白文具", W, 21f, -25.8f, 9f, 3.8f, Roof.Flat, null, wallWhite,
            new Seg { W = 4.2f, Front = Front.Glass, Wall = wallWhite, Sign = "小白文具", SignMat = signWhite, SignCol = C(0x333333),
                      Awning = Awn.Flat, AwnA = awnGrey, AwnDepth = 1f });
        Row(g, "原葉茶舖", W, 21f, -21.6f, 9f, 3.9f, Roof.Flat, null, wallWhite,
            new Seg { W = 6.8f, Front = Front.Open, Wall = wallWhite, Sign = "原葉茶舖", SignMat = signGreen, SignCol = Color.white, RoofSign = true, RoofSignH = 2.2f,
                      Awning = Awn.Striped, AwnA = awnWhite, AwnB = awnGrey, AwnDepth = 2f, Plants = 1 });
        Row(g, "阿米小吃", W, 21f, -14.8f, 9f, 4.1f, Roof.Flat, null, wallWhite,
            new Seg { W = 6.5f, Front = Front.Shutter, Wall = wallWhite, Sign = "阿米小吃", SignMat = awnGrey, SignCol = Color.white, RoofSign = true, RoofSignH = 1.6f,
                      Vertical = "米粉湯", VertMat = signGreen, VertCol = Color.white });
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
            new Seg { W = 6.3f, Front = Front.Open, Wall = wallCream, Awning = Awn.Flat, AwnA = awnGreen, AwnDepth = 2.2f, Sign = "綠蓬小吃", SignMat = signGreen, SignCol = Color.white },
            new Seg { W = 5.6f, Front = Front.HalfShutter, Wall = wallCream, Sign = "紅記麵食", SignMat = signRed, SignCol = Color.white, Vertical = "水餃", VertMat = signWhite, VertCol = C(0xC8201B) },
            new Seg { W = 6.4f, Front = Front.Open, Wall = wallCream, Awning = Awn.Striped, AwnA = awnRed, AwnB = awnWhite, AwnDepth = 2f, Sign = "晨光早餐", SignMat = signGreen, SignCol = Color.white },
            new Seg { W = 5.6f, Front = Front.Shutter, Wall = wallCream, Sign = "七妹の店", SignMat = signRed, SignCol = C(0xFFE9A0) },
            new Seg { W = 6.0f, Front = Front.Shutter, Wall = wallCream, Sign = "蜀香園簡餐", SignMat = signRed, SignCol = C(0xFFE9A0), Awning = Awn.Flat, AwnA = awnWhite, AwnDepth = 1.2f },
            new Seg { W = 5.6f, Front = Front.Shutter, Wall = wallCream, Sign = "宏昇影印輸出", SignMat = signGreen, SignCol = Color.white },
            new Seg { W = 5.0f, Front = Front.Open, Wall = wallCream, Sign = "金董小吃", SignMat = signYellow, SignCol = C(0xC8201B), Awning = Awn.Flat, AwnA = awnRed, AwnDepth = 1.4f },
            new Seg { W = 8.5f, Front = Front.Glass, Wall = wallWhite, Sign = "陳家豆漿", SignMat = signWhite, SignCol = C(0xC8201B), RoofSign = true, RoofSignH = 1.3f,
                      Vertical = "燒餅油條", VertMat = signWhite, VertCol = C(0xC8201B) });

        // the soy-milk shop's long white canopy over its forecourt, like on the photo
        var canopy = NewBuilding(g, "陳家豆漿_雨棚", W, 21f, 134.9f + Dz, 143f + Dz, 3.2f);
        canopy.Mb.Corrugated(awnWhite, new Vector3(-.2f, 3.25f, 0f), Vector3.right, canopy.L + .4f, new Vector3(0f, -.35f, -3.2f), 3.22f, Vector3.up, .2f, .03f, true);
        for (float px = .3f; px < canopy.L; px += 3.9f) canopy.Mb.Box(steel, px - .05f, Walk, -3.05f, px + .05f, 2.9f, -2.95f);
        canopy.Mb.Box(steel, -.2f, 2.85f, -3.1f, canopy.L + .2f, 2.95f, -2.95f);
        Finish(canopy, Vector3.zero, Vector3.zero);
        Object.DestroyImmediate(canopy.Go.GetComponent<BoxCollider>());

        // round sign on a lattice tower over 金董小吃 (seen from far down the road on the photos)
        var tower = NewBuilding(g, "金董小吃_圓招牌", W, 24f, 128f + Dz, 131f + Dz, 3f);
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
        Text(tower, "金董", new Vector3(.8f, 9.15f, .58f), new Vector2(1.7f, .7f), Color.white);
        Text(tower, "小吃", new Vector3(.8f, 8.4f, .58f), new Vector2(1.5f, .6f), C(0xFFE9A0));
        Finish(tower, Vector3.zero, Vector3.zero);
        Object.DestroyImmediate(tower.Go.GetComponent<BoxCollider>());

        // small park between the soy-milk shop and the gate junction (trees, stone benches; on the street-view photos
        // it lies right next to the shop, with no road in between)
        var park = NewBuilding(g, "豆漿店旁小公園", W, WalkEdge, 143.2f + Dz, 69.4f, 18f);
        park.Mb.Box(concrete, 0f, 0f, 0f, park.L, Walk, park.D);
        Finish(park, Walk);
        if (treePf)
            foreach (var (tx, tz) in new[] { (-20f, 61f), (-26.5f, 64f), (-32.5f, 60.5f), (-21f, 67.5f), (-31f, 67.5f) })
                Place(treePf, g, new Vector3(tx, Walk, tz), R(0f, 360f), R(1f, 1.2f));
        if (benchPf)
        {
            Place(benchPf, g, new Vector3(-23.5f, Walk, 59.2f), 90f, 1f);
            Place(benchPf, g, new Vector3(-26.5f, Walk, 68f), 90f, 1f);
        }
    }

    // ───────────────────────── W4: west, gate junction → Daxue Rd: 廣場公園 and the car park ─────────────────────────
    // After the Google Maps aerial (scale bar 10 m), measured from Shennong's west sidewalk (x -16.5), the gate cross
    // street's north sidewalk (z 93.3) and Daxue Rd's south sidewalk (20° off square). The whole block west of Shennong:
    //   NE corner: paved plaza with a round paved circle (x -38 .. -16.5, z 120 .. Daxue Rd), Youbike side
    //   north: the park (廣場公園) — lawn and trees up to Daxue Rd, a dirt path across it, a hedge along its south edge
    //   middle: a dirt strip between the hedge and the car park wall
    //   south-west: walled car park (x -104.7 .. -50.3, z 93.3 .. 123.2): asphalt aisles, stall rows, gravel at the back
    //   south-east: a grove of trees between the car park and Shennong Rd
    // The aerial's car park opens onto the cross street at its west aisle, but the cross street here (the gate area's)
    // only reaches x -65, so its way in is the east aisle, over a ramp across the cross street's north sidewalk.
    // West of x -110 (more park, farm plots, Yunong Rd) lies past the end of Daxue Rd and is not built.

    const float W4West = -110f;                                    // west edge of what is built
    const float LotW = -104.7f, LotE = -50.3f, LotS = 93.3f, LotN = 123.2f;
    const float HedgeS = 130.4f, HedgeN = 131.3f;
    static readonly Vector2 Circle = new(-28.6f, 129.8f);         // the round paved circle in the plaza
    const float CircleR = 6.8f;

    static Material parkLawn, parkSoil, plazaPaving, lotGravel, hedge, lotAsphalt, lineWhite;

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
    }

    // Daxue Rd's south sidewalk, outer edge (kerb face through (0, 150), kerb .25 + sidewalk 4 m, see ShennongRoadBuilder)
    static float DaxueBack(float x)
    {
        float sin = Mathf.Sin(20f * Mathf.Deg2Rad), cos = Mathf.Cos(20f * Mathf.Deg2Rad);
        return 150f + (-4.25f - x * sin) / cos - .02f;
    }

    // one flat piece of ground as its own object (so the minimap can tell lawn from paving): a convex polygon in x–z,
    // from y 0 up to y1, with a mesh collider
    static GameObject Ground(Transform g, string name, Material m, float y1, params Vector2[] poly)
    {
        var mb = new MB();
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
        GroundRect(g, "泥土路", parkSoil, W4West, LotW, LotS, LotN);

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

        BuildW4CarPark(g);
        BuildW4Trees(g);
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

        // low walls: west, north, and south as far as the entrance (the east aisle opens onto the cross street)
        var wm = new MB();
        wm.Box(concrete, LotW, 0f, LotS, LotW + wallT, Walk + wallH, LotN);
        wm.Box(concrete, LotW, 0f, LotN - wallT, LotE, Walk + wallH, LotN);
        wm.Box(concrete, LotW, 0f, LotS, aisleE, Walk + wallH, LotS + wallT);
        var walls = Solid(lot, "圍牆", wm, false);
        foreach (var (c0, c1) in new[]
                 {
                     (new Vector3(LotW, Walk, LotS), new Vector3(LotW + wallT, Walk + wallH, LotN)),
                     (new Vector3(LotW, Walk, LotN - wallT), new Vector3(LotE, Walk + wallH, LotN)),
                     (new Vector3(LotW, Walk, LotS), new Vector3(aisleE, Walk + wallH, LotS + wallT)),
                 })
        {
            var bc = walls.AddComponent<BoxCollider>();
            bc.center = (c0 + c1) * .5f;
            bc.size = c1 - c0;
        }

        // ramp from the cross street (asphalt z .. 88.5, y .02) over its kerb onto the sidewalk (z 89.3, y .15)
        var rm = new MB();
        Vector3 a0 = new(aisleE, .02f, 87.6f), a1 = new(LotE, .02f, 87.6f), b0 = new(aisleE, .165f, 89.35f), b1 = new(LotE, .165f, 89.35f);
        rm.QuadFacing(concrete, a0, b0, b1, a1, Vector3.up);
        rm.QuadFacing(concrete, b0, b1, new Vector3(LotE, 0f, 89.35f), new Vector3(aisleE, 0f, 89.35f), Vector3.forward);
        rm.TriFacing(concrete, a0, b0, new Vector3(aisleE, 0f, 89.35f), Vector3.left);
        rm.TriFacing(concrete, a1, b1, new Vector3(LotE, 0f, 89.35f), Vector3.right);
        Solid(lot, "停車場入口坡道", rm);
    }

    // trees after the aerial: dense along Daxue Rd and in the park's west end, a big clump west of the plaza,
    // the grove south-east of the car park, a few scattered over the open lawn
    static void BuildW4Trees(Transform g)
    {
        if (!treePf) return;
        var placed = new List<Vector2>();
        bool Clear(Vector2 p, float gap)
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
    }

    static void Place(GameObject pf, Transform parent, Vector3 pos, float yaw, float scale)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, parent);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        go.transform.localScale = Vector3.one * scale;
    }

    // ───────────────────────── E1: east, B (Park Rd North) → origin ─────────────────────────
    // Like the west side, this row stands one block south of the photos' first guess. B → origin is only 60 m long,
    // so the shop widths are scaled by ~0.85 to fit between the two side streets.

    static void BuildEastBToOrigin(Transform g)
    {
        const int E = 1;
        Forecourt(g, E, -60.4f, -7.6f, 40f);
        BuildMidRise(g, "好鄰居便利店大樓", E, 18f, -59.7f, -46.2f, 14f, new MidRise
        {
            Floors = 4, GroundH = 4.2f, FloorH = 3.2f, Wall = beigeTile, Accent = brick, Frame = trim, Loggia = interior,
            Store = "好鄰居便利店", StoreSub = "24H", Band = signWhite, StripeA = signOrange, StripeB = signTeal, StoreCol = C(0xE9822B),
            CornerEnd = 2, Bays = 4, Strips = true, Grilles = true,
        });
        Row(g, "曉晨早午餐_極品麵館_丼丼屋", E, 21f, -46.2f, 9f, 4f, Roof.Gable, roofGrey, wallWhite,
            new Seg { W = 5.1f, Front = Front.Glass, Wall = wallWhite, Sign = "丼丼屋", SignMat = signNavy, SignCol = Color.white, Awning = Awn.Flat, AwnA = awnBlue, AwnDepth = 1.6f },
            new Seg { W = 5.9f, Front = Front.Open, Wall = signRed, Sign = "極品麵館", SignMat = signRed, SignCol = Color.white, RoofSign = true, RoofSignH = 1.5f, Awning = Awn.Flat, AwnA = awnRed, AwnDepth = 2.2f, Plants = 3 },
            new Seg { W = 5.1f, Front = Front.Open, Wall = wallWhite, Sign = "曉晨早午餐", SignMat = signRed, SignCol = C(0xFFE9A0), Awning = Awn.Flat, AwnA = awnRed, AwnDepth = 2f });
        Row(g, "味香早餐_健康鍋燒", E, 21f, -29.3f, 10f, 4.5f, Roof.Gable, roofGrey, greyTile,
            new Seg { W = 5.9f, Front = Front.Shutter, Wall = wallWhite, Sign = "小館便當", SignMat = signWhite, SignCol = C(0x1D4FA0) },
            new Seg { W = 5.9f, Front = Front.Glass, Wall = wallWhite, Sign = "健康鍋燒", SignMat = signWhite, SignCol = C(0x1F7A55), Awning = Awn.Flat, AwnA = awnGreen, AwnDepth = 1.4f },
            new Seg { W = 5.8f, Front = Front.Open, Wall = wallWhite, Sign = "味香早餐", SignMat = signYellow, SignCol = C(0xC8201B), Awning = Awn.Flat, AwnA = awnRed, AwnDepth = 2f,
                      Vertical = "早午餐", VertMat = signRed, VertCol = Color.white });
        Row(g, "空店面", E, 21f, -11.7f, 9f, 3.8f, Roof.Lean, roofRust, wallWhite,
            new Seg { W = 3.4f, Front = Front.Shutter, Wall = wallWhite });
    }

    // ───────────────────────── E2: east, origin → gate junction ─────────────────────────
    // First laid out one block further north (gate junction → Daxue Rd); Dz moves it here unchanged, starting at the
    // origin's corner. The striped kiosk that stood on the Daxue Rd corner now ends the row ~18 m short of the gate junction.

    static void BuildEastOriginToGate(Transform g)
    {
        const int E = 1;
        const float Dz = -86.2f;
        Forecourt(g, E, 93.8f + Dz, 137.6f + Dz, 32f);
        Row(g, "巧手果汁", E, 20.5f, 93.8f + Dz, 8f, 3.8f, Roof.Lean, roofGrey, wallWhite,
            new Seg { W = 4.5f, Front = Front.Open, Wall = wallWhite, Sign = "巧手果汁", SignMat = signGreen, SignCol = Color.white, RoofSign = true, RoofSignH = 1.6f });
        Row(g, "十里香滷味", E, 20.5f, 98.3f + Dz, 8f, 3.9f, Roof.Lean, roofGreen, wallWhite,
            new Seg { W = 7f, Front = Front.Open, Wall = signRed, Sign = "十里香滷味", SignMat = signRed, SignCol = Color.white,
                      Awning = Awn.Striped, AwnA = awnYellow, AwnB = awnWhite, AwnDepth = 2.4f, Vertical = "滷味", VertMat = signYellow, VertCol = C(0xC8201B) });

        // green tarp tent with a scalloped awning (阿仔滷味)
        {
            var b = NewBuilding(g, "阿仔滷味_帳棚", E, 20.5f, 105.3f + Dz, 113.8f + Dz, 7f);
            var mb = b.Mb; float L = b.L;
            mb.Box(tarpGreen, 0f, 0f, .2f, L, 2.6f, .25f);                     // tarp walls (rolled down)
            mb.Box(tarpGreen, 0f, 0f, 6.75f, L, 2.6f, 7f);
            mb.Box(tarpGreen, 0f, 0f, .25f, .05f, 2.6f, 6.75f);
            mb.Box(tarpGreen, L - .05f, 0f, .25f, L, 2.6f, 6.75f);
            for (int i = 1; i < 4; i++) mb.Box(awnGreen, L * i / 4f - .03f, 0f, .15f, L * i / 4f + .03f, 2.6f, .2f);  // seams
            mb.QuadFacing(tarpGreen, new(-.2f, 2.6f, -.6f), new(-.2f, 3.6f, 3.5f), new(L + .2f, 3.6f, 3.5f), new(L + .2f, 2.6f, -.6f), new Vector3(0f, 1f, -.25f));
            mb.QuadFacing(tarpGreen, new(-.2f, 2.6f, 7.4f), new(-.2f, 3.6f, 3.5f), new(L + .2f, 3.6f, 3.5f), new(L + .2f, 2.6f, 7.4f), new Vector3(0f, 1f, .25f));
            mb.QuadFacing(tarpGreen, new(-.2f, 2.58f, -.6f), new(-.2f, 3.58f, 3.5f), new(L + .2f, 3.58f, 3.5f), new(L + .2f, 2.58f, -.6f), Vector3.down);
            mb.TriFacing(tarpGreen, new(0f, 2.6f, .2f), new(0f, 3.55f, 3.5f), new(0f, 2.6f, 6.8f), Vector3.left);
            mb.TriFacing(tarpGreen, new(L, 2.6f, .2f), new(L, 3.55f, 3.5f), new(L, 2.6f, 6.8f), Vector3.right);
            Scallops(mb, awnGreen, -.2f, L + .2f, 2.6f, -.6f);
            Board(b, signRed, "阿仔滷味 滿60送10", C(0xFFE9A0), .4f, 2f, L - .4f, 2.55f, -.1f);
            Finish(b, 3.5f);
        }
        Row(g, "大學雞排", E, 20.5f, 113.8f + Dz, 8f, 3.8f, Roof.Lean, roofGreen, wallWhite,
            new Seg { W = 5.2f, Front = Front.Open, Wall = wallWhite, Sign = "大學雞排", SignMat = signNavy, SignCol = Color.white,
                      Awning = Awn.Flat, AwnA = awnGreen, AwnDepth = 2.2f });

        // big shed with pink curtains drawn (老王鹽水雞), rusty roof
        {
            var b = NewBuilding(g, "老王鹽水雞_棚子", E, 20.5f, 119f + Dz, 127f + Dz, 9f);
            var mb = b.Mb; float L = b.L;
            for (float px = 0f; px <= L + .01f; px += L / 3f) mb.Box(steel, px - .06f, 0f, -.06f, px + .06f, 3.2f, .06f);
            int folds = Mathf.RoundToInt(L / .35f);
            for (int i = 0; i < folds; i++)      // curtain folds
            {
                float a = L * i / folds, c = L * (i + 1) / folds, z = i % 2 == 0 ? .25f : .4f, z2 = i % 2 == 0 ? .4f : .25f;
                mb.QuadFacing(curtainPink, new(a, Walk, z), new(a, 2.95f, z), new(c, 2.95f, z2), new(c, Walk, z2), Vector3.back);
            }
            mb.Box(wallWhite, 0f, 0f, 8.7f, L, 3.2f, 9f);
            mb.Box(wallWhite, 0f, 0f, .4f, .1f, 3.2f, 8.7f);
            mb.Box(wallWhite, L - .1f, 0f, .4f, L, 3.2f, 8.7f);
            mb.Corrugated(roofRust, new Vector3(-.3f, 3.6f, -.8f), Vector3.right, L + .6f, new Vector3(0f, -.6f, 10.2f), 10.22f, new Vector3(0f, 10.2f, .6f), .22f, .035f, true);
            mb.Box(steel, -.3f, 2.95f, -.85f, L + .3f, 3.6f, -.75f);
            Board(b, signWhite, "老王鹽水雞", C(0xC8201B), L * .3f, 2.2f, L * .7f, 2.85f, -.05f);
            Finish(b, 3.2f);
        }

        // open shed with a yellow-green sign (靜好園素食) and the striped kiosk at the corner
        Row(g, "靜好園素食", E, 20.5f, 127f + Dz, 8f, 3.8f, Roof.Lean, roofGrey, wallWhite,
            new Seg { W = 6.3f, Front = Front.Open, Wall = wallWhite, Sign = "靜好園素食", SignMat = signLime, SignCol = C(0xC8201B),
                      Awning = Awn.Flat, AwnA = awnGreen, AwnDepth = 1.4f, Plants = 2 });
        {
            var b = NewBuilding(g, "條紋小亭", E, 17.4f, 133.8f + Dz, 137.2f + Dz, 2.6f);
            var mb = b.Mb; float L = b.L;
            mb.Box(wallWhite, 0f, 0f, .3f, L, 2.4f, 2.6f);
            mb.Box(counter, .3f, Walk, .1f, L - .3f, 1.05f, .3f);
            mb.Quad(interior, new(.3f, 1.05f, .31f), new(.3f, 2.2f, .31f), new(L - .3f, 2.2f, .31f), new(L - .3f, 1.05f, .31f));
            // barrel awning with black and yellow stripes running front to back
            int seg = 10, n = Mathf.RoundToInt(L / .38f);
            for (int i = 0; i < n; i++)
            {
                float a0 = -.3f + (L + .6f) * i / n, a1 = -.3f + (L + .6f) * (i + 1) / n;
                var m = i % 2 == 0 ? awnBlack : awnYellow;
                for (int k = 0; k < seg; k++)
                {
                    float t0 = Mathf.PI * k / seg, t1 = Mathf.PI * (k + 1) / seg;
                    Vector3 P(float x, float t) => new(x, 2.45f + .75f * Mathf.Sin(t), 1.1f - 1.5f * Mathf.Cos(t));
                    mb.QuadFacing(m, P(a0, t0), P(a0, t1), P(a1, t1), P(a1, t0), P(0f, (t0 + t1) * .5f) - new Vector3(0f, 2.45f, 1.1f));
                    mb.QuadFacing(m, P(a0, t0) + Vector3.down * .03f, P(a0, t1) + Vector3.down * .03f, P(a1, t1) + Vector3.down * .03f, P(a1, t0) + Vector3.down * .03f,
                        -(P(0f, (t0 + t1) * .5f) - new Vector3(0f, 2.45f, 1.1f)));
                }
            }
            Board(b, signWhite, "條紋茶飲", C(0x1E1E1E), .3f, 1.25f, L - .3f, 1.75f, .28f);
            Finish(b, 2.4f);
        }
    }

    // ───────────────────────── W3: arcade block north of Park Rd South (C) ─────────────────────────

    static void BuildArcade(Transform g)
    {
        const int W = -1;
        const float xFront = 20f, z0 = -178.8f, bay = 4.4f;
        const int bays = 15;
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
            // shop front at the back of the arcade
            float sx0 = x0 + .15f, sx1 = x1 - .15f, sz = wallT + arcadeD;
            mb.Box(trim, x0, 0f, sz, x0 + .15f, g1 - .4f, sz + .3f);
            int kind = (i * 7 + 3) % 5;
            mb.Push(Matrix4x4.Translate(new Vector3(0f, 0f, sz)));
            if (kind == 0 || kind == 3) ShutterDoor(mb, sx0, sx1, Walk, 3.4f, 0f);
            else if (kind == 1) GlassFront(mb, sx0, sx1, Walk, 3.4f, 0f);
            else OpenFront(mb, sx0, sx1, Walk, 3.4f, 4f);
            mb.Box(wallCream, sx0, 3.4f, 0f, sx1, g1 - .4f, .3f);
            mb.Pop();
        }
        mb.Box(trim, L - .15f, 0f, wallT + arcadeD, L, g1 - .4f, wallT + arcadeD + .3f);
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

        // signs: a few small green boards on the spandrels and a big red one, like on the photos
        Board(b, signRed, "168鹽水雞", Color.white, 13.4f, 3.1f, 17f, 4.95f, -.15f, pad: .15f);
        Board(b, signYellow, "四方水餃", C(0xC8201B), 31.1f, 3.6f, 33.9f, 4.4f, -.12f);
        Board(b, signWhite, "阿嬤牛肉麵", C(0xC8201B), 44.3f, 3.6f, 47.3f, 4.4f, -.12f);
        Board(b, signGreen, "中正牙醫", Color.white, 52.4f, 3.6f, 55.3f, 4.4f, -.12f);
        for (int i = 1; i < bays; i += 3)
            Board(b, signGreen, "美食", Color.white, i * bay + .9f, g1 + .45f, i * bay + 2.1f, g1 + .9f, -.25f);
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

    // ───────────────────────── E5: east, beside the park ─────────────────────────

    static void BuildParkEast(Transform g)
    {
        const int E = 1;
        Forecourt(g, E, -132f, -122.4f, 28f);
        // two-storey eatery (艾姐小館) with a slim six-storey block behind it
        var b = NewBuilding(g, "艾姐小館", E, 18.5f, -131f, -123f, 9f);
        var mb = b.Mb; float L = b.L, D = b.D;
        mb.Box(beigeTile, 0f, 0f, .3f, L, 6.6f, D);
        mb.Box(beigeTile, 0f, 0f, 0f, .4f, 3.4f, .3f);
        mb.Box(beigeTile, L - .4f, 0f, 0f, L, 3.4f, .3f);
        mb.Box(beigeTile, 3.6f, 0f, 0f, 4.2f, 3.4f, .3f);
        ShutterDoor(mb, .4f, 3.6f, Walk, 2.9f, .2f);
        GlassFront(mb, 4.2f, L - .4f, Walk, 2.9f, .2f);
        mb.Box(beigeTile, 0f, 2.9f, 0f, L, 3.4f, .3f);
        mb.Box(darkTile, -.3f, 3.35f, -.9f, L + .3f, 3.55f, .3f);                     // eave between the floors
        mb.Box(beigeTile, 0f, 3.55f, 0f, L, 6.6f, .3f);
        Window(mb, 1.6f, 4.4f, .7f, 1.4f, 1, darkTile);
        Window(mb, 3.6f, 4.4f, .7f, 1.4f, 1, darkTile);
        mb.Box(darkTile, -.2f, 6.6f, -.4f, L + .2f, 6.9f, D + .2f);
        Board(b, signWhite, "艾姐小館", C(0x1F7A55), .6f, 2.95f, 3.4f, 3.3f, -.1f);
        Board(b, signWhite, "艾姐小館", C(0x1F7A55), 4.5f, 2.95f, L - .6f, 3.3f, -.1f);
        Board(b, signWhite, "艾姐", C(0x1F7A55), 5.6f, 4.3f, 6.9f, 5.6f, -.15f, pad: .1f);
        Finish(b, 6.9f);

        var tall = NewBuilding(g, "後方六樓大樓", E, 27.6f, -131.5f, -123.5f, 9f);
        var t = tall.Mb; float tl = tall.L;
        float th = 6f * 3.2f;
        t.Box(beigeTile, 0f, 0f, 0f, tl, th, 9f);
        for (int f = 0; f < 4; f++)
        {
            t.Push(Face(f, tl, 9f));
            float w = FaceWidth(f, tl, 9f);
            for (int fl = 2; fl < 6; fl++)
            {
                float y = fl * 3.2f;
                Window(t, w * .2f, y + .8f, 1f, 1.6f, 1, darkTile);
                if (f == 0)
                {
                    t.Quad(interior, new(w * .55f, y + .2f, -.01f), new(w * .55f, y + 2.8f, -.01f), new(w * .9f, y + 2.8f, -.01f), new(w * .9f, y + 2.8f - 2.6f, -.01f));
                    t.Box(teal, w * .55f, y + .2f, -.3f, w * .9f, y + 1.2f, -.25f);
                }
            }
            t.Box(darkTile, w * .48f, 6.4f, -.15f, w * .52f, th, 0f);
            t.Pop();
        }
        t.Box(beigeTile, 0f, th, 0f, tl, th + 1f, .2f);
        Railing(t, 0f, tl, th, .1f, 1f);
        Finish(tall, th);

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

    // ───────────────────────── C–S: between Park Rd South and Sanxing Rd ─────────────────────────

    static void BuildCToS(Transform g)
    {
        // east: the narrow corner tower house with a fenced yard, then the wrap shop and a weedy lot
        {
            var b = NewBuilding(g, "轉角塔樓", 1, 18.6f, -207.5f, -202f, 7f);
            var mb = b.Mb; float L = b.L, D = b.D;
            float fh = 3.1f, top = 4 * fh;
            mb.Box(greyTile, 0f, 0f, 0f, L, top, D);
            ShutterDoor(mb, 1.2f, L - .8f, Walk, 2.7f, -.02f);
            for (int fl = 1; fl < 4; fl++)
            {
                float y = fl * fh;
                mb.Box(trim, -.25f, y - .1f, -.25f, L + .25f, y + .12f, D + .25f);       // floor bands round the tower
                Window(mb, L * .5f - .7f, y + .8f, 1.4f, 1.5f, 3, trim);
                Grille(mb, L * .5f - .7f, y + .8f, 1.4f, 1.5f);
                for (int f = 1; f < 3; f++)
                {
                    mb.Push(Face(f, L, D));
                    Window(mb, D * .5f - .6f, y + .8f, 1.2f, 1.4f, 2, trim);
                    mb.Pop();
                }
                mb.Box(stone, -.2f, y, -.2f, .25f, y + fh, .25f);                     // corner piers
                mb.Box(stone, L - .25f, y, -.2f, L + .2f, y + fh, .25f);
            }
            // set-back top floor with a sloping pergola roof
            mb.Box(greyTile, .6f, top, 1f, L - .6f, top + 2.6f, D - .5f);
            mb.Box(trim, -.2f, top, -.2f, L + .2f, top + .25f, D + .2f);
            Railing(mb, 0f, L, top + .25f, .1f, .9f);
            mb.QuadFacing(steel, new(-.4f, top + 2.6f, -.8f), new(-.4f, top + 3.4f, D * .6f), new(L + .4f, top + 3.4f, D * .6f), new(L + .4f, top + 2.6f, -.8f), Vector3.up);
            mb.QuadFacing(steel, new(-.4f, top + 2.58f, -.8f), new(-.4f, top + 3.38f, D * .6f), new(L + .4f, top + 3.38f, D * .6f), new(L + .4f, top + 2.58f, -.8f), Vector3.down);
            mb.Box(greyTile, L * .3f, top + 2.6f, D * .55f, L * .7f, top + 4.2f, D * .75f);   // little lookout on top
            // low wall + railing fence round the corner yard
            mb.Box(stone, -1.6f, 0f, -1.9f, L + .2f, .7f, -1.6f);
            mb.Box(stone, -1.9f, 0f, -1.9f, -1.6f, .7f, D);
            Railing(mb, -1.6f, L + .2f, .7f, -1.75f, .9f, .1f, .12f);
            mb.Push(Face(1, L, D));
            Railing(mb, 0f, D + 1.75f, .7f, 1.75f, .9f, .1f, .12f);
            mb.Pop();
            Finish(b, top + 2.6f);
        }
        {
            var b = NewBuilding(g, "食光捲餅", 1, 18.4f, -214.5f, -207.9f, 8f);
            var mb = b.Mb; float L = b.L, D = b.D;
            mb.Box(wallWhite, 0f, 0f, .3f, L, 4.2f, D);
            mb.Box(wallWhite, 0f, 0f, 0f, .5f, 3.1f, .3f);
            mb.Box(wallWhite, L - .5f, 0f, 0f, L, 3.1f, .3f);
            ShutterDoor(mb, .5f, L - .5f, Walk, 3.1f, .2f);
            mb.Box(signWhite, -.1f, 3.1f, -.15f, L + .1f, 6.4f, .3f);                   // tall sign facade
            mb.Box(steel, -.1f, 6.4f, -.15f, L + .1f, 6.5f, .3f);
            Text(b, "食光捲餅", new Vector3(L * .5f, 5.5f, -.17f), new Vector2(L - 1.2f, 1.1f), C(0x9B3B2E));
            Text(b, "Shiguang Wraps", new Vector3(L * .5f, 4.65f, -.17f), new Vector2(L - 2.4f, .5f), C(0x5E5E5E));
            Text(b, "早午餐 ‧ 捲餅 ‧ 蛋餅", new Vector3(L * .5f, 3.9f, -.17f), new Vector2(L - 2f, .45f), C(0x5E5E5E));
            Finish(b, 4.2f);
        }
        var weeds = NewBuilding(g, "空地_東", 1, WalkEdge, -232f, -214.8f, 22f);
        weeds.Mb.Box(grassLot, 0f, 0f, 0f, weeds.L, .04f, weeds.D);
        for (int i = 0; i < 26; i++)
        {
            float wx = R(.5f, weeds.L - .5f), wz = R(1f, weeds.D - 1f), s = R(.5f, 1.3f);
            weeds.Mb.Push(Matrix4x4.TRS(new Vector3(wx, .25f * s, wz), Quaternion.Euler(R(-10f, 10f), R(0f, 90f), 45f), Vector3.one * s));
            weeds.Mb.Box(leaf, -.4f, -.4f, -.4f, .4f, .4f, .4f);
            weeds.Mb.Pop();
        }
        Finish(weeds, Vector3.zero, Vector3.zero);
        Object.DestroyImmediate(weeds.Go.GetComponent<BoxCollider>());

        // west: six-storey apartment block with a glass sunroom on the ground floor, and a bare lot north of it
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
    }

    // ───────────────────────── S: south-east corner of Sanxing Rd ─────────────────────────

    static void BuildSanxingCorner(Transform g)
    {
        Forecourt(g, 1, -266f, -249.3f, 34f);
        BuildMidRise(g, "樂來便利店大樓", 1, 19.5f, -265f, -249.8f, 13f, new MidRise
        {
            Floors = 5, GroundH = 4.3f, FloorH = 3.1f, Wall = beigeTile, Accent = null, Frame = trim, Loggia = null,
            Store = "樂來便利店", StoreSub = "24H", Band = signWhite, StripeA = signPurple, StripeB = signRed, StoreCol = C(0x6B3FA0),
            CornerEnd = 1, BaseH = .7f, HipRoof = true, Bays = 4, Grilles = false,
        });
    }
}
