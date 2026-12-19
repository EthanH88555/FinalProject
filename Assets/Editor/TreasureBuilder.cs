using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// Tools → 寶物 → 建立寶物資料與道具: makes everything the treasure system needs from the table below.
///  - one TreasureData per treasure in Assets/Treasures/, and Assets/Resources/TreasureDatabase.asset (draw odds)
///  - the pickup on the road (Assets/Prefabs/TreasurePickup.prefab, materials in Assets/Materials/Treasure/)
///  - Assets/Resources/TreasureSystem.prefab: drops + HUD; spawned by itself in the game scene (no scene change)
///  - the font asset for the treasure texts (Assets/Fonts/NotoSansTC-Bold-Treasure*)
/// Running it again overwrites those (the data keeps its GUIDs). To change a treasure, change Treasures() and run it.
///
/// The treasure texts use their own font subset. After adding a character that isn't in it, re-cut the subset:
///   python3 (collect chars) → Assets/Fonts/NotoSansTC-Bold-Treasure-chars.txt, then
///   pyftsubset NotoSansTC-Bold.otf --text-file=Assets/Fonts/NotoSansTC-Bold-Treasure-chars.txt
///     --text="(ASCII)" --output-file=Assets/Fonts/NotoSansTC-Bold-Treasure.otf --layout-features='*'
/// The builder warns in the Console about every missing character (see AGENTS.md).
/// </summary>
public static class TreasureBuilder
{
    const string DataDir = "Assets/Treasures";
    const string DatabasePath = "Assets/Resources/TreasureDatabase.asset";
    const string MatDir = "Assets/Materials/Treasure";
    const string BeamTexPath = MatDir + "/TreasureBeamFade.png";
    const string PickupPath = "Assets/Prefabs/TreasurePickup.prefab";
    const string SystemPath = "Assets/Resources/TreasureSystem.prefab";
    const string FontFile = "Assets/Fonts/NotoSansTC-Bold-Treasure.otf";
    const string FontAssetPath = "Assets/Fonts/NotoSansTC-Bold-Treasure SDF.asset";
    const string FontCharsPath = "Assets/Fonts/NotoSansTC-Bold-Treasure-chars.txt";
    const string CirclePath = "Assets/UI/Minimap/MinimapCircle.png";

    // ───────────────────────── the treasures (中正交通地獄_開發規格書, reworked by the team 2026/12/9) ─────────────────────────
    // Timed parts by tier: S 20 s, A 15 s, B 10 s, C 5 s. 「外送 +N」 is added once, at once (may go over the limit).
    // Texts reworded by the team 2026/12/13 (short, 「外送」 for meals). 豪緯's 「無敵」 and a咖's 「移動速度」 are the team's
    // wording only: the effects stay e-bike pass-through and top speed / acceleration rage (team decision, same day).

    const float TimeS = 20f, TimeA = 15f, TimeB = 10f, TimeC = 5f;

    sealed class T
    {
        public string id, name, text;
        public int level;
        public TreasureTier tier;
        public bool oncePerRun;
        public float levelStartDrop;
        public TreasureEffect e = new();
    }

    static T Make(string id, int level, TreasureTier tier, string name, string text, Action<TreasureEffect> effect)
    {
        var t = new T { id = id, level = level, tier = tier, name = name, text = text };
        effect(t.e);
        return t;
    }

    static T[] Treasures() => new[]
    {
        // level 1: start (萊爾富) → 大吃
        Make("L1_S_PeaceCharm", 1, TreasureTier.S, "大士爺的庇護平安符", "第一次撞到時完全免傷，接著無敵 10 秒",
            e => { e.abilities = TreasureAbility.CrashGuard; e.invincibleTime = 10f; }).Once(),
        Make("L1_A_Goose", 1, TreasureTier.A, "正宗民雄鵝肉半隻", "外送 +3",
            e => e.deliveries = 3),
        Make("L1_A_SpeedCamFilm", 1, TreasureTier.A, "大學路測速照相機底片", "基礎移動速度+20%，持續 15 秒",
            e => { e.speed = 20; e.duration = TimeA; }),
        Make("L1_B_IcedAmericano", 1, TreasureTier.B, "民雄星巴克的冰美式", "移動速度 +10%，按喇叭時前方 15 公尺內的車輛會往旁邊讓開，持續 10 秒",
            e => { e.speed = 10; e.abilities = TreasureAbility.HornPush; e.hornPushDistance = 15f; e.duration = TimeB; }),
        Make("L1_B_TaroBalls", 1, TreasureTier.B, "照記芋圓", "碰撞時有機率不扣外送，機率累加，第 5 次必定觸發",
            e => { e.obstacleBounce = 20; e.obstacleBounceStep = 20; }),
        Make("L1_B_MeatBun", 1, TreasureTier.B, "羅記民雄肉包", "外送 +1",
            e => e.deliveries = 1),
        Make("L1_C_TeaEgg", 1, TreasureTier.C, "站前超商的茶葉蛋", "外送 +1",
            e => e.deliveries = 1),
        Make("L1_C_FoggyMirror", 1, TreasureTier.C, "忘了除霧的後照鏡", "移動速度 +5%，持續 5 秒",
            e => { e.speed = 5; e.duration = TimeC; }),
        Make("L1_C_Raincoat", 1, TreasureTier.C, "二手輕便雨衣", "閃避率 +5%，持續 5 秒",
            e => { e.dodge = 5; e.duration = TimeC; }),
        Make("L1_C_CrossingGate", 1, TreasureTier.C, "平交道放下的柵欄", "第一次撞到時，有 40% 機率彈開、不扣外送",
            e => e.pedestrianBounce = 40),

        // level 2: 大吃 → 活動中心
        Make("L2_S_Phone", 2, TreasureTier.S, "在豪緯可以玩的手機", "外送+2，無敵 20 秒",
            e => { e.deliveries = 2; e.abilities = TreasureAbility.EBikeImmune; e.duration = TimeS; }),
        Make("L2_A_PepTalk", 2, TreasureTier.A, "a咖阿姨的精神喊話", "移動速度 +20%，持續 15 秒。被撞時扣外送並進入 2 秒的加速暴走（移動速度 +30%）",
            e => { e.topSpeed = 20; e.abilities = TreasureAbility.HitBoost; e.boostTime = 2f; e.boostAcceleration = 50; e.duration = TimeA; }),
        Make("L2_A_StrawberryMilk", 2, TreasureTier.A, "果真的草莓牛奶", "外送 +1。香氣光環：機車前方的「行人」走路速度減半，持續 15 秒",
            e => { e.deliveries = 1; e.pedestrianSlow = 50; e.duration = TimeA; }),
        Make("L2_A_PopcornChicken", 2, TreasureTier.A, "中正雞場的鹹酥雞", "外送 +1，得到一層酥脆護盾，可以擋下一次碰撞",
            e => { e.deliveries = 1; e.shields = 1; }),
        Make("L2_B_FreeSeat", 2, TreasureTier.B, "七里香的空位", "見縫插針：機車的碰撞判定體積縮小 15%，持續 10 秒",
            e => { e.hitbox = -15; e.duration = TimeB; }),
        Make("L2_B_ChickenRice", 2, TreasureTier.B, "赤炸鍋碳烤雞排飯", "外送 +3，但吃太飽，移動速度 -15%，持續 10 秒",
            e => { e.deliveries = 3; e.speed = -15; e.duration = TimeB; }),
        Make("L2_C_Eggplant", 2, TreasureTier.C, "渝香園的茄子", "外送 +2",
            e => e.deliveries = 2),
        Make("L2_C_SoupDumplings", 2, TreasureTier.C, "阿湯哥湯包", "燙到舌頭催油門：移動速度 +5%、起步加速度 +10%，持續 5 秒。",
            e => { e.speed = 5; e.acceleration = 10; e.duration = TimeC; }),
        Make("L2_C_KimchiStew", 2, TreasureTier.C, "ㄎㄎ韓食無肉泡菜鍋", "車重減輕：轉向靈活度 +10%、閃避率 +5%，持續 5 秒。",
            e => { e.steering = 10; e.dodge = 5; e.duration = TimeC; }),

        // level 3: 活動中心 → 工學院 (only one; drops only by a 60 % roll when the level starts, never a level reward)
        Make("L3_S_ReportCard", 3, TreasureTier.S, "⚡🛐", "移動速度 +30%，不扣外送，持續 20 秒\n附近的車輛和行人會往兩側退開",
            e => { e.speed = 30; e.abilities = TreasureAbility.MosesAura | TreasureAbility.LockHealth; e.duration = TimeS; }).LevelStartDrop(60f),
    };

    static T Once(this T t) { t.oncePerRun = true; return t; }
    static T LevelStartDrop(this T t, float chance) { t.levelStartDrop = chance; return t; }

    // texts on screen besides the treasures (keep in step with TreasureHUD.cs)
    static readonly string[] UiTexts = { "寶物", "外送 份", "過關獎勵！抽到寶物", "撿到寶物！", "秒", "無敵 秒", "彈開 %", "護盾", "待命" };

    // ───────────────────────── menu ─────────────────────────

    [MenuItem("Tools/寶物/建立寶物資料與道具")]
    static void Build()
    {
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("寶物", "請先停止 Play 模式再執行。", "OK");
            return;
        }
        var table = Treasures();
        var font = LoadFont(table);
        var data = BuildData(table);
        BuildDatabase(data);
        var pickup = BuildPickup(font);
        BuildSystem(pickup, font);
        AssetDatabase.SaveAssets();
        Debug.Log($"寶物：{data.Count} 個寶物、掉落道具與 HUD 已建立（{SystemPath}，進入遊戲場景會自動產生，不用放進場景）。");
    }

    [MenuItem("Tools/寶物/測試：在附近掉一個寶物")]
    static void TestDrop()
    {
        var drops = TreasureDrops.Instance;
        var bike = Object.FindAnyObjectByType<MotorcycleController>();
        if (!drops || !bike) { Debug.LogWarning("寶物：場景裡沒有 TreasureSystem 或機車。"); return; }
        if (!drops.TryDrop(bike.transform.position, 12f, 45f, null, true)) Debug.LogWarning("寶物：沒掉出來（這一關沒有能掉的寶物，或地圖上已經滿了）。");
    }

    [MenuItem("Tools/寶物/測試：直接拿到一個寶物")]
    static void TestGive()
    {
        var db = TreasureDatabase.Load();
        var t = db ? db.Draw(GameProgress.Level) : null;
        if (t) TreasureInventory.Add(t, TreasureSource.Debug);
        else Debug.LogWarning("寶物：這一關的寶物都拿到了。");
    }

    [MenuItem("Tools/寶物/測試：過關（抽一個寶物、進下一關）")]
    static void TestCompleteLevel()
    {
        if (DeliveryRun.Instance) { DeliveryRun.Instance.TestArrival(); return; }
        int level = GameProgress.Level;
        var t = GameProgress.CompleteLevel();
        GameProgress.StartLevel();
        Debug.Log($"寶物：第 {level} 關過關，抽到 {(t ? t.displayName : "（沒有）")}；現在第 {GameProgress.Level} 關{(GameProgress.Finished ? "（全破）" : "")}。");
    }

    [MenuItem("Tools/寶物/測試：被汽車撞一下（扣 2 份）")]
    static void TestHitCar() => TestHit(HitKind.Car);

    [MenuItem("Tools/寶物/測試：撞到行人（扣 1 份）")]
    static void TestHitPedestrian() => TestHit(HitKind.Pedestrian);

    [MenuItem("Tools/寶物/測試：撞到電動自行車（扣 1 份）")]
    static void TestHitEBike() => TestHit(HitKind.EBike);

    static void TestHit(HitKind kind)
    {
        if (DeliveryRun.Instance) { DeliveryRun.Instance.Hit(kind); return; }
        var r = PlayerStats.TakeHit(kind, kind == HitKind.Car ? 2 : 1);
        Debug.Log($"寶物：{kind} 撞擊 → {r}，外送剩 {PlayerStats.Deliveries} 份。");
    }

    [MenuItem("Tools/寶物/測試：清空寶物、回到第 1 關")]
    static void TestReset()
    {
        if (DeliveryRun.Instance) DeliveryRun.Instance.Restart();
        else { GameProgress.NewGame(); GameProgress.StartLevel(); }
    }

    [MenuItem("Tools/寶物/測試：在附近掉一個寶物", true)]
    [MenuItem("Tools/寶物/測試：直接拿到一個寶物", true)]
    [MenuItem("Tools/寶物/測試：過關（抽一個寶物、進下一關）", true)]
    [MenuItem("Tools/寶物/測試：清空寶物、回到第 1 關", true)]
    [MenuItem("Tools/寶物/測試：被汽車撞一下（扣 2 份）", true)]
    [MenuItem("Tools/寶物/測試：撞到行人（扣 1 份）", true)]
    [MenuItem("Tools/寶物/測試：撞到電動自行車（扣 1 份）", true)]
    static bool PlayingOnly() => EditorApplication.isPlaying;

    // ───────────────────────── font ─────────────────────────

    static TMP_FontAsset LoadFont(T[] table)
    {
        var src = AssetDatabase.LoadAssetAtPath<Font>(FontFile) ?? throw new Exception("找不到字型 " + FontFile);
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
        if (!font)
        {
            font = TMP_FontAsset.CreateFontAsset(src, 56, 6, GlyphRenderMode.SDFAA, 2048, 1024, AtlasPopulationMode.Dynamic, false);
            font.name = "NotoSansTC-Bold-Treasure SDF";
            AssetDatabase.CreateAsset(font, FontAssetPath);
            font.atlasTextures[0].name = font.name + " Atlas";
            AssetDatabase.AddObjectToAsset(font.atlasTextures[0], font);
            font.material.name = font.name + " Material";
            AssetDatabase.AddObjectToAsset(font.material, font);
        }
        font.atlasPopulationMode = AtlasPopulationMode.Dynamic;
        font.ClearFontAssetData(false);

        var chars = new StringBuilder();
        for (char c = ' '; c <= '~'; c++) chars.Append(c);
        string listed = File.Exists(FontCharsPath) ? File.ReadAllText(FontCharsPath).Replace("\n", "").Replace("\r", "") : "";
        chars.Append(listed);
        font.TryAddCharacters(chars.ToString(), out string missing);
        if (!string.IsNullOrWhiteSpace(missing)) Debug.LogWarning("寶物字型缺字（會顯示成方框）：" + missing);

        // every character the treasures and the HUD use must be in the chars file (and so in the subset)
        var notListed = new HashSet<char>();
        // 🛐⚡ are pictures from Assets/Resources/DeliveryEmoji.asset (DeliveryEmojiBuilder), not font glyphs
        void Check(string s) { foreach (char c in s) if (c > '~' && !char.IsSurrogate(c) && c != '\u26A1' && listed.IndexOf(c) < 0) notListed.Add(c); }
        foreach (var t in table) { Check(t.name); Check(t.text); }
        foreach (var s in UiTexts) Check(s);
        if (notListed.Count > 0)
            Debug.LogWarning("寶物字型：這些字不在 " + FontCharsPath + "，要加進去並重新擷取字型子集（見 AGENTS.md）：" + new string(new List<char>(notListed).ToArray()));

        font.atlasPopulationMode = AtlasPopulationMode.Static;
        EditorUtility.SetDirty(font);
        if (font.atlasTextures.Length > 0) EditorUtility.SetDirty(font.atlasTextures[0]);
        return font;
    }

    // ───────────────────────── data ─────────────────────────

    static List<TreasureData> BuildData(T[] table)
    {
        Directory.CreateDirectory(DataDir);
        var list = new List<TreasureData>();
        foreach (var t in table)
        {
            string path = $"{DataDir}/{t.id}.asset";
            var d = AssetDatabase.LoadAssetAtPath<TreasureData>(path);
            if (!d)
            {
                d = ScriptableObject.CreateInstance<TreasureData>();
                AssetDatabase.CreateAsset(d, path);
            }
            d.id = t.id;
            d.displayName = t.name;
            d.tier = t.tier;
            d.level = t.level;
            d.description = t.text;
            d.oncePerRun = t.oncePerRun;
            d.levelStartDropChance = t.levelStartDrop;
            d.effect = t.e;
            EditorUtility.SetDirty(d);
            list.Add(d);
        }

        // treasures no longer in the table (removed, or renamed when D became C)
        var keep = new HashSet<string>();
        foreach (var t in table) keep.Add($"{DataDir}/{t.id}.asset");
        foreach (var guid in AssetDatabase.FindAssets("t:TreasureData", new[] { DataDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (keep.Contains(path)) continue;
            AssetDatabase.DeleteAsset(path);
            Debug.Log("寶物：刪除已經不在寶物表的 " + path);
        }
        return list;
    }

    static void BuildDatabase(List<TreasureData> data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath));
        var db = AssetDatabase.LoadAssetAtPath<TreasureDatabase>(DatabasePath);
        if (!db)
        {
            db = ScriptableObject.CreateInstance<TreasureDatabase>();
            AssetDatabase.CreateAsset(db, DatabasePath);
        }
        db.treasures = data.ToArray();   // the tier weights are kept (tune them on the asset)
        EditorUtility.SetDirty(db);
    }

    // ───────────────────────── pickup on the road ─────────────────────────

    static TreasurePickup BuildPickup(TMP_FontAsset font)
    {
        Directory.CreateDirectory(MatDir);
        var fade = BeamTexture();
        var body = new Material[4];
        var beam = new Material[4];
        var ring = new Material[4];
        for (int i = 0; i < 4; i++)
        {
            var tier = (TreasureTier)i;
            var c = TreasureData.ColorOf(tier);
            body[i] = LitMat($"TreasureBox_{tier}", c, c * .9f);
            beam[i] = GlowMat($"TreasureBeam_{tier}", new Color(c.r, c.g, c.b, .5f), fade);
            ring[i] = GlowMat($"TreasureRing_{tier}", new Color(c.r, c.g, c.b, .55f), null);
        }
        var gold = LitMat("TreasureRibbon", new Color(1f, .85f, .35f), new Color(.35f, .27f, .08f));

        var root = new GameObject("TreasurePickup");
        try
        {
            var spinner = new GameObject("Spinner").transform;
            spinner.SetParent(root.transform, false);
            spinner.localPosition = new Vector3(0f, 1f, 0f);

            var box = Prim(PrimitiveType.Cube, "Box", spinner, Vector3.zero, Vector3.one * .7f, body[1]);
            Prim(PrimitiveType.Cube, "Lid", spinner, new Vector3(0f, .38f, 0f), new Vector3(.8f, .14f, .8f), gold);
            var bowL = Prim(PrimitiveType.Cube, "BowL", spinner, new Vector3(-.12f, .52f, 0f), new Vector3(.26f, .14f, .1f), gold);
            bowL.localRotation = Quaternion.Euler(0f, 0f, 35f);
            var bowR = Prim(PrimitiveType.Cube, "BowR", spinner, new Vector3(.12f, .52f, 0f), new Vector3(.26f, .14f, .1f), gold);
            bowR.localRotation = Quaternion.Euler(0f, 0f, -35f);

            // mystery mark on all four sides
            var labels = new List<TMP_Text>();
            for (int k = 0; k < 4; k++)
            {
                float a = k * 90f;
                var go = new GameObject("Letter_" + k, typeof(RectTransform));
                go.transform.SetParent(spinner, false);
                var rot = Quaternion.Euler(0f, a, 0f);
                go.transform.localRotation = rot * Quaternion.Euler(0f, 180f, 0f);   // TMP faces -z
                go.transform.localPosition = rot * new Vector3(0f, -.04f, .352f);
                var tmp = go.AddComponent<TextMeshPro>();
                tmp.font = font;
                tmp.text = "?";
                tmp.fontSize = 5f;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.color = Color.white;
                tmp.rectTransform.sizeDelta = new Vector2(.7f, .6f);
                tmp.textWrappingMode = TextWrappingModes.NoWrap;
                labels.Add(tmp);
            }

            var beamT = Prim(PrimitiveType.Cylinder, "Beam", root.transform, new Vector3(0f, 7f, 0f), new Vector3(.45f, 7f, .45f), beam[1]);
            var ringT = Prim(PrimitiveType.Cylinder, "Ring", root.transform, new Vector3(0f, .03f, 0f), new Vector3(2.4f, .005f, 2.4f), ring[1]);
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = r.transform == box || r.transform.parent == spinner ? ShadowCastingMode.On : ShadowCastingMode.Off;
                r.receiveShadows = false;
            }

            var pk = root.AddComponent<TreasurePickup>();
            var so = new SerializedObject(pk);
            so.FindProperty("spinner").objectReferenceValue = spinner;
            so.FindProperty("body").objectReferenceValue = box.GetComponent<Renderer>();
            so.FindProperty("beam").objectReferenceValue = beamT.GetComponent<Renderer>();
            so.FindProperty("ring").objectReferenceValue = ringT.GetComponent<Renderer>();
            SetArray(so.FindProperty("labels"), labels.ToArray());
            SetArray(so.FindProperty("bodyByTier"), body);
            SetArray(so.FindProperty("beamByTier"), beam);
            SetArray(so.FindProperty("ringByTier"), ring);
            so.ApplyModifiedPropertiesWithoutUndo();

            return PrefabUtility.SaveAsPrefabAsset(root, PickupPath).GetComponent<TreasurePickup>();
        }
        finally { Object.DestroyImmediate(root); }
    }

    static Transform Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material m)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = m;
        return go.transform;
    }

    static Material LitMat(string name, Color c, Color emission)
    {
        var m = LoadOrNewMat(name, "Universal Render Pipeline/Lit");
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", .55f);
        m.SetColor("_EmissionColor", emission);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        m.SetKeyword(new LocalKeyword(m.shader, "_EMISSION"), true);   // EnableKeyword(string) didn't stick here
        EditorUtility.SetDirty(m);
        return m;
    }

    // see-through in the tier colour (alpha blended: additive would turn pink against the blue sky); both sides drawn
    static Material GlowMat(string name, Color c, Texture2D tex)
    {
        var m = LoadOrNewMat(name, "Universal Render Pipeline/Unlit");
        m.SetColor("_BaseColor", c);
        m.SetTexture("_BaseMap", tex);
        m.SetFloat("_Surface", 1f);   // transparent
        m.SetFloat("_Blend", 0f);     // alpha
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Cull", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material LoadOrNewMat(string name, string shader)
    {
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        var sh = Shader.Find(shader);
        if (!m)
        {
            m = new Material(sh) { name = name };
            AssetDatabase.CreateAsset(m, path);
        }
        else if (m.shader != sh) m.shader = sh;
        return m;
    }

    // the beam fades out upwards
    static Texture2D BeamTexture()
    {
        if (!File.Exists(BeamTexPath))
        {
            var tex = new Texture2D(4, 64, TextureFormat.RGBA32, false);
            for (int y = 0; y < 64; y++)
            {
                float v = y / 63f;
                float a = Mathf.Pow(1f - v, 1.6f) * Mathf.Clamp01(v * 12f);   // soft at the very bottom too
                for (int x = 0; x < 4; x++) tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            File.WriteAllBytes(BeamTexPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(BeamTexPath);
            var ti = (TextureImporter)AssetImporter.GetAtPath(BeamTexPath);
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = false;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(BeamTexPath);
    }

    // ───────────────────────── system prefab: drops + HUD ─────────────────────────

    static readonly Color Panel = new(.08f, .09f, .12f, .72f);
    static readonly Color Gold = new(1f, .84f, .35f);

    static void BuildSystem(TreasurePickup pickup, TMP_FontAsset font)
    {
        var circle = AssetDatabase.LoadAssetAtPath<Sprite>(CirclePath);
        if (!circle) Debug.LogWarning("寶物：找不到 " + CirclePath + "（小地圖上不會標出寶物）。先執行 Tools → 小地圖 → 重新產生小地圖。");

        var root = new GameObject("TreasureSystem");
        try
        {
            var drops = root.AddComponent<TreasureDrops>();
            var so = new SerializedObject(drops);
            so.FindProperty("pickupPrefab").objectReferenceValue = pickup;
            so.FindProperty("markerSprite").objectReferenceValue = circle;
            so.ApplyModifiedPropertiesWithoutUndo();

            var canvasGo = new GameObject("TreasureHUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasGo.layer = 5;
            canvasGo.transform.SetParent(root.transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20;   // over the minimap (10), under the pause menu (100)
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = .5f;

            // ── list, top left (the minimap, MinimapBuilder, is in the top-right corner) ──
            var list = Rect("List", canvasGo.transform);
            list.anchorMin = list.anchorMax = list.pivot = new Vector2(0f, 1f);
            list.anchoredPosition = new Vector2(36f, -36f);
            list.sizeDelta = new Vector2(430f, 0f);
            list.gameObject.AddComponent<Image>().color = Panel;
            var vl = list.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(18, 18, 12, 14);
            vl.spacing = 6f;
            vl.childControlWidth = vl.childControlHeight = true;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;
            list.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var head = Rect("Header", list);
            head.gameObject.AddComponent<LayoutElement>().preferredHeight = 40f;
            var title = Text(head, "Title", font, "寶物", 30f, Gold, TextAlignmentOptions.Left);
            Fill(title.rectTransform);
            var summary = Text(head, "Summary", font, "外送 10 份", 24f, Color.white, TextAlignmentOptions.Right);
            Fill(summary.rectTransform);

            var rows = Rect("Rows", list);
            var rl = rows.gameObject.AddComponent<VerticalLayoutGroup>();
            rl.spacing = 6f;
            rl.childControlWidth = rl.childControlHeight = true;
            rl.childForceExpandWidth = true;
            rl.childForceExpandHeight = false;

            var row = Rect("RowTemplate", rows);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 36f;
            var chip = Rect("Chip", row);
            chip.anchorMin = new Vector2(0f, .5f); chip.anchorMax = new Vector2(0f, .5f); chip.pivot = new Vector2(0f, .5f);
            chip.sizeDelta = new Vector2(34f, 34f);
            chip.anchoredPosition = Vector2.zero;
            chip.gameObject.AddComponent<Image>().color = TreasureData.ColorOf(TreasureTier.S);
            var letter = Text(chip, "Letter", font, "S", 24f, Color.white, TextAlignmentOptions.Center);
            Fill(letter.rectTransform);
            var status = Text(row, "Status", font, "10 秒", 22f, Gold, TextAlignmentOptions.Right);
            Fill(status.rectTransform);
            status.textWrappingMode = TextWrappingModes.NoWrap;
            var name = Text(row, "Name", font, "寶物", 24f, Color.white, TextAlignmentOptions.Left);
            Fill(name.rectTransform);
            name.rectTransform.offsetMin = new Vector2(46f, 0f);
            name.rectTransform.offsetMax = new Vector2(-104f, 0f);   // room for the status
            name.textWrappingMode = TextWrappingModes.NoWrap;
            name.overflowMode = TextOverflowModes.Ellipsis;

            // ── banner, top centre ──
            var banner = Rect("Banner", canvasGo.transform);
            banner.anchorMin = banner.anchorMax = banner.pivot = new Vector2(.5f, 1f);
            banner.anchoredPosition = new Vector2(0f, -40f);
            banner.sizeDelta = new Vector2(860f, 190f);
            banner.gameObject.AddComponent<Image>().color = new Color(.06f, .07f, .1f, .85f);
            var group = banner.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;

            var bChip = Rect("Chip", banner);
            bChip.anchorMin = bChip.anchorMax = bChip.pivot = new Vector2(0f, .5f);
            bChip.anchoredPosition = new Vector2(28f, 0f);
            bChip.sizeDelta = new Vector2(128f, 128f);
            var bChipImg = bChip.gameObject.AddComponent<Image>();
            bChipImg.color = TreasureData.ColorOf(TreasureTier.S);
            var bLetter = Text(bChip, "Letter", font, "S", 96f, Color.white, TextAlignmentOptions.Center);
            Fill(bLetter.rectTransform);

            var bHeader = Text(banner, "Header", font, "撿到寶物！", 28f, Gold, TextAlignmentOptions.TopLeft);
            Band(bHeader.rectTransform, 182f, 20f, 40f);
            var bName = Text(banner, "Name", font, "寶物", 44f, Color.white, TextAlignmentOptions.TopLeft);
            Band(bName.rectTransform, 182f, 58f, 56f);
            bName.textWrappingMode = TextWrappingModes.NoWrap;
            bName.enableAutoSizing = true; bName.fontSizeMin = 28f; bName.fontSizeMax = 44f;
            var bDesc = Text(banner, "Description", font, "", 24f, new Color(.85f, .88f, .93f), TextAlignmentOptions.TopLeft);
            Band(bDesc.rectTransform, 182f, 116f, 64f);

            var hud = root.AddComponent<TreasureHUD>();
            var h = new SerializedObject(hud);
            h.FindProperty("listPanel").objectReferenceValue = list.gameObject;
            h.FindProperty("listRows").objectReferenceValue = rows;
            h.FindProperty("rowTemplate").objectReferenceValue = row.gameObject;
            h.FindProperty("summary").objectReferenceValue = summary;
            h.FindProperty("banner").objectReferenceValue = group;
            h.FindProperty("bannerChip").objectReferenceValue = bChipImg;
            h.FindProperty("bannerLetter").objectReferenceValue = bLetter;
            h.FindProperty("bannerHeader").objectReferenceValue = bHeader;
            h.FindProperty("bannerName").objectReferenceValue = bName;
            h.FindProperty("bannerDescription").objectReferenceValue = bDesc;
            h.ApplyModifiedPropertiesWithoutUndo();

            list.gameObject.SetActive(false);
            banner.gameObject.SetActive(false);
            PrefabUtility.SaveAsPrefabAsset(root, SystemPath);
        }
        finally { Object.DestroyImmediate(root); }
    }

    static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform)) { layer = 5 };
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    static TextMeshProUGUI Text(Transform parent, string name, TMP_FontAsset font, string text, float size, Color color, TextAlignmentOptions align)
    {
        var t = Rect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.raycastTarget = false;
        return t;
    }

    static void Fill(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    // a strip of the banner: from x left to the right edge (24 in), top at y from the top, h high
    static void Band(RectTransform rt, float left, float top, float h)
    {
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(.5f, 1f);
        rt.offsetMin = new Vector2(left, -top - h);
        rt.offsetMax = new Vector2(-24f, -top);
    }

    static void SetArray(SerializedProperty p, Object[] items)
    {
        p.arraySize = items.Length;
        for (int i = 0; i < items.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
    }
}
