using System;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

/// <summary>
/// Tools → 首頁 → 建立首頁與暫停選單
///
/// Builds the title screen scene (Assets/Scenes/MainMenu.unity, first in the build list) and the pause menu
/// prefab (Assets/Resources/PauseMenu.prefab, spawned automatically in the game scene).
/// Re-running rebuilds both, so manual edits to them are overwritten: change this script instead.
/// The background is Reference/homePage.jpg (copied to Assets/UI/MainMenu/homePage.jpg).
///
/// Every Chinese character the menus show must be in Assets/Fonts/NotoSansTC-Bold-UI-chars.txt and in the
/// font subset NotoSansTC-Bold-UI.otf (see AGENTS.md), otherwise it shows up as a box.
/// </summary>
public static class MainMenuBuilder
{
    // ───────────────────────── texts (change here) ─────────────────────────

    const string GameTitle = "中正外送地獄";
    const string GameSubtitle = "CCU  DELIVERY  HELL";

    // 開始遊戲 opens the mode page (2026/12/13 group decision): 闖關模式 plays all three levels in a row (no level select),
    // 自由模式 is riding around the map with no order, timer or treasures (FreeRide)
    const string ModeTitle = "選擇模式";
    const string ChallengeLabel = "闖關模式";
    const string FreeLabel = "自由模式";

    const string LoadingEyebrow = "出發送餐！";
    const string LoadingTitle = "第 1 關";
    const string FreeLoadingEyebrow = "自由騎乘";
    const string FreeLoadingTitle = "自由模式";

    // action, keyboard, gamepad
    static readonly (string action, string keys, string pad)[] Controls =
    {
        ("油門", "W / ↑", "RT"),
        ("煞車／倒退", "S / ↓", "LT"),
        ("轉向", "A D / ← →", "左搖桿"),
        ("轉頭看", "滑鼠", "右搖桿"),
        ("視角回正", "C", "—"),
        ("喇叭", "空白鍵 / H", "X"),   // 2026/12/13: Space moved from brake to the horn
        ("暫停選單", "Esc", "Start"),
    };

    // ───────────────────────── paths ─────────────────────────

    const string Dir = "Assets/UI/MainMenu";
    const string BackgroundPath = Dir + "/homePage.jpg";
    const string ScenePath = "Assets/Scenes/MainMenu.unity";
    const string PausePrefabPath = "Assets/Resources/PauseMenu.prefab";
    const string FontFile = "Assets/Fonts/NotoSansTC-Bold-UI.otf";
    const string FontAssetPath = "Assets/Fonts/NotoSansTC-Bold-UI SDF.asset";
    const string FontCharsPath = "Assets/Fonts/NotoSansTC-Bold-UI-chars.txt";

    // ───────────────────────── style ─────────────────────────

    static readonly Color DashColor = UiKit.Fade(UiKit.Ink, 0.24f);
    static readonly Color SliderTrackColor = Color.Lerp(UiKit.PaperShade, UiKit.Ink, 0.14f);

    static TMP_FontAsset font;
    static Sprite photo;

    // ───────────────────────── entry ─────────────────────────

    [MenuItem("Tools/首頁/建立首頁與暫停選單")]
    static void Menu()
    {
        try { Debug.Log(Build()); }
        catch (Exception e) { EditorUtility.DisplayDialog("首頁", e.Message, "OK"); throw; }
    }

    public static string Build()
    {
        if (Application.isPlaying) throw new Exception("請先離開 Play 模式再執行（Play 模式中的修改都會消失）。");

        ImportBackground();
        LoadFont();

        var previous = SceneManager.GetActiveScene();
        var scene = OpenMenuScene(out bool wasOpen);
        SceneManager.SetActiveScene(scene);

        BuildPausePrefab();
        BuildTitleScreen();

        EditorSceneManager.SaveScene(scene, ScenePath);
        if (!wasOpen && previous.IsValid() && previous != scene)
        {
            SceneManager.SetActiveScene(previous);
            EditorSceneManager.CloseScene(scene, true);
        }
        AddToBuildList();
        EditorUtility.SetDirty(font);
        AssetDatabase.SaveAssets();
        return $"首頁：已建立 {ScenePath}（建置清單第一個）與 {PausePrefabPath}。";
    }

    static Scene OpenMenuScene(out bool wasOpen)
    {
        var scene = SceneManager.GetSceneByPath(ScenePath);
        wasOpen = scene.IsValid() && scene.isLoaded;
        if (wasOpen)
        {
            foreach (var go in scene.GetRootGameObjects()) UnityEngine.Object.DestroyImmediate(go);
            return scene;
        }
        return EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
    }

    static void AddToBuildList()
    {
        var list = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        list.RemoveAll(s => s.path == ScenePath);
        list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = list.ToArray();
    }

    // ───────────────────────── assets ─────────────────────────

    static void ImportBackground()
    {
        if (!File.Exists(BackgroundPath))
        {
            Directory.CreateDirectory(Dir);
            File.Copy("Reference/homePage.jpg", BackgroundPath);
            AssetDatabase.ImportAsset(BackgroundPath);
        }
        var ti = (TextureImporter)AssetImporter.GetAtPath(BackgroundPath);
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.mipmapEnabled = false;
        ti.maxTextureSize = 2048;
        ti.textureCompression = TextureImporterCompression.CompressedHQ;
        var web = ti.GetPlatformTextureSettings("WebGL");
        web.name = "WebGL";
        web.overridden = true;
        web.maxTextureSize = 1024;
        web.textureCompression = TextureImporterCompression.Compressed;
        web.format = TextureImporterFormat.Automatic;
        ti.SetPlatformTextureSettings(web);
        ti.SaveAndReimport();
        photo = AssetDatabase.LoadAssetAtPath<Sprite>(BackgroundPath);
    }

    // Filled with every character in the chars file, then switched to static so the build only carries those glyphs.
    static void LoadFont()
    {
        var src = AssetDatabase.LoadAssetAtPath<Font>(FontFile) ?? throw new Exception("找不到字型 " + FontFile);
        font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
        if (!font)
        {
            font = TMP_FontAsset.CreateFontAsset(src, 48, 5, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, false);
            font.name = "NotoSansTC-Bold-UI SDF";
            AssetDatabase.CreateAsset(font, FontAssetPath);
            font.atlasTextures[0].name = font.name + " Atlas";
            AssetDatabase.AddObjectToAsset(font.atlasTextures[0], font);
            font.material.name = font.name + " Material";
            AssetDatabase.AddObjectToAsset(font.material, font);
        }
        font.atlasPopulationMode = AtlasPopulationMode.Dynamic;
        font.ClearFontAssetData(false);

        var chars = new System.Text.StringBuilder();
        for (char c = ' '; c <= '~'; c++) chars.Append(c);
        chars.Append(File.ReadAllText(FontCharsPath).Replace("\n", "").Replace("\r", ""));
        font.TryAddCharacters(chars.ToString(), out string missing);
        if (!string.IsNullOrWhiteSpace(missing)) Debug.LogWarning("首頁字型缺字（會顯示成方框）：" + missing);

        font.atlasPopulationMode = AtlasPopulationMode.Static;
        EditorUtility.SetDirty(font);
        if (font.atlasTextures.Length > 0) EditorUtility.SetDirty(font.atlasTextures[0]);
    }

    // ───────────────────────── title screen ─────────────────────────

    static void BuildTitleScreen()
    {
        var camGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        camGo.tag = "MainCamera";
        var cam = camGo.GetComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        cam.cullingMask = 0; // only the overlay UI is drawn

        new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

        var canvas = MakeCanvas("TitleScreen", 0);
        var menu = canvas.gameObject.AddComponent<MainMenu>();

        // background photo, cropped to fill the screen
        var bgRoot = Rect("Background", canvas.transform);
        Stretch(bgRoot);
        bgRoot.gameObject.AddComponent<RectMask2D>();
        var bg = Img(bgRoot, "Photo", Color.white, photo);
        bg.raycastTarget = false;
        var fit = bg.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        fit.aspectRatio = photo.rect.width / photo.rect.height;
        bg.rectTransform.pivot = new Vector2(0.3f, 0.6f); // crop more from the right and the top, keeping the CCU letters

        // right-side menu column (64 margin keeps the 480 title slip clear of the CCU letters)
        var column = Rect("Menu", canvas.transform);
        column.anchorMin = new Vector2(1f, 0f);
        column.anchorMax = new Vector2(1f, 1f);
        column.pivot = new Vector2(1f, 0.5f);
        column.sizeDelta = new Vector2(720f, 0f);
        column.anchoredPosition = new Vector2(-64f, 0f);

        // ── main page: delivery slip fed out of the top edge
        var mainImg = Img(column, "MainPage", UiKit.Paper);
        UiKit.Slice(mainImg, 6f);
        mainImg.raycastTarget = false;
        var main = mainImg.rectTransform;
        main.anchorMin = main.anchorMax = main.pivot = new Vector2(1f, 1f);
        main.sizeDelta = new Vector2(480f, 0f);
        main.anchoredPosition = new Vector2(0f, 16f); // tucked above the top edge so it looks printer-fed
        var mainLayout = VLayout(main.gameObject, 16f, new RectOffset(48, 48, 56, 36));
        mainLayout.childAlignment = TextAnchor.UpperLeft;
        mainLayout.childForceExpandWidth = true;
        main.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        UiKit.TornEdge(main, UiKit.Paper);

        // Two-line lockup derived from GameTitle, optically equal width (~366 px in 384 px content width).
        var titleTop = Txt(main, "Title", GameTitle.Substring(0, 4), 88, UiKit.Ink, TextAlignmentOptions.Left, spacing: 6);
        titleTop.textWrappingMode = TextWrappingModes.NoWrap;
        titleTop.overflowMode = TextOverflowModes.Overflow;
        Size(titleTop.gameObject, -1, 90);

        var titleBig = Txt(main, "TitleBig", GameTitle.Substring(4), 172, UiKit.OrangeInk, TextAlignmentOptions.Left, spacing: 12);
        titleBig.textWrappingMode = TextWrappingModes.NoWrap;
        titleBig.overflowMode = TextOverflowModes.Overflow;
        Size(titleBig.gameObject, -1, 166);

        var subtitle = Txt(main, "Subtitle", GameSubtitle, 20, UiKit.InkSoft, TextAlignmentOptions.Left, spacing: 10);
        subtitle.textWrappingMode = TextWrappingModes.NoWrap;
        Size(subtitle.gameObject, -1, 32);

        UiKit.DashLine(main, DashColor, "DashTop");

        // Room for four buttons once TreasureCatalogue clones 操作說明 at runtime.
        var start = MakeButton(main, "開始遊戲", primary: true, width: -1, height: 78);
        var controls = MakeButton(main, "操作說明", width: -1, height: 72);
        var settings = MakeButton(main, "設定", width: -1, height: 72);
        On(start, menu.ShowModes);
        On(controls, menu.ShowControls);
        On(settings, menu.ShowSettings);


        // ── mode select
        var modePage = CardPage(column, "ModePage");
        Header(modePage, null, ModeTitle);
        var challenge = MakeButton(modePage, ChallengeLabel, primary: true, width: -1, height: 96, fontSize: 34);
        var free = MakeButton(modePage, FreeLabel, width: -1, height: 96, fontSize: 34);
        Space(modePage, 6);
        UiKit.DashLine(modePage, DashColor, "DashBottom");
        var modeBack = BackButton(modePage);
        On(challenge, menu.StartChallenge);
        On(free, menu.StartFree);
        On(modeBack, menu.ShowMain);

        // ── controls / settings
        var controlsPage = CardPage(column, "ControlsPage", spacing: 10f);
        var controlsBack = BuildControls(controlsPage, null);
        On(controlsBack, menu.ShowMain);

        var settingsPage = CardPage(column, "SettingsPage");
        var (settingsFirst, settingsBack) = BuildSettings(settingsPage, null);
        On(settingsBack, menu.ShowMain);

        // ── loading
        var loading = CardPage(column, "LoadingPage", spacing: 14f);
        var loadingEyebrow = Txt(loading, "Eyebrow", LoadingEyebrow, 24, UiKit.OrangeInk, spacing: 6);
        Size(loadingEyebrow.gameObject, -1, 30);
        Flex(loadingEyebrow, 1);
        var loadingTitle = Txt(loading, "Level", LoadingTitle, 84, UiKit.Ink);
        Size(loadingTitle.gameObject, -1, 96);
        Flex(loadingTitle, 1);
        UiKit.DashLine(loading, DashColor);
        Space(loading, 6);
        var row = HRow(loading, "Status", 38);
        Flex(Txt(row, "Label", "載入中…", 26, UiKit.InkSoft), 1);
        var percent = Txt(row, "Percent", "0%", 28, UiKit.Ink, TextAlignmentOptions.Right);
        Size(percent.gameObject, 110, -1);

        // Road progress bar: Asphalt strip with white lane dashes, covered by the Orange fill as it loads.
        var bar = Img(loading, "Bar", UiKit.Asphalt);
        UiKit.Slice(bar, 4f);
        bar.raycastTarget = false;
        bar.gameObject.AddComponent<RectMask2D>();
        Size(bar.gameObject, -1, 28);
        Flex(bar.gameObject, 1);

        var lane = UiKit.Picture(bar.transform, "LaneDash", UiKit.Dash, UiKit.Fade(UiKit.OnDark, 0.85f), Vector2.zero, Vector2.zero);
        lane.type = Image.Type.Tiled;
        lane.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        lane.rectTransform.anchorMax = new Vector2(1f, 0.5f);
        lane.rectTransform.sizeDelta = new Vector2(-16f, 4f);

        // Oversize vertically so RectMask2D crops to the flat middle band of UiKit.Panel (no stretched corners).
        var fill = Img(bar.transform, "Fill", UiKit.Orange, UiKit.Panel);
        fill.raycastTarget = false;
        fill.rectTransform.anchorMin = Vector2.zero;
        fill.rectTransform.anchorMax = Vector2.one;
        fill.rectTransform.offsetMin = new Vector2(0f, -56f);
        fill.rectTransform.offsetMax = new Vector2(0f, 56f);
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
        fill.fillOrigin = (int)Image.OriginHorizontal.Left;
        fill.fillAmount = 0f;

        Set(menu, so =>
        {
            so.FindProperty("mainPage").objectReferenceValue = main.gameObject;
            so.FindProperty("modePage").objectReferenceValue = modePage.gameObject;
            so.FindProperty("modeFirst").objectReferenceValue = challenge;
            so.FindProperty("controlsPage").objectReferenceValue = controlsPage.gameObject;
            so.FindProperty("settingsPage").objectReferenceValue = settingsPage.gameObject;
            so.FindProperty("loadingPage").objectReferenceValue = loading.gameObject;
            so.FindProperty("mainFirst").objectReferenceValue = start;
            so.FindProperty("controlsFirst").objectReferenceValue = controlsBack;
            so.FindProperty("settingsFirst").objectReferenceValue = settingsFirst;
            so.FindProperty("loadingFill").objectReferenceValue = fill;
            so.FindProperty("loadingPercent").objectReferenceValue = percent;
            so.FindProperty("loadingEyebrow").objectReferenceValue = loadingEyebrow;
            so.FindProperty("loadingTitle").objectReferenceValue = loadingTitle;
            so.FindProperty("freeEyebrow").stringValue = FreeLoadingEyebrow;
            so.FindProperty("freeTitle").stringValue = FreeLoadingTitle;
        });

        foreach (var p in new[] { modePage, controlsPage, settingsPage, loading }) p.gameObject.SetActive(false);
    }

    // ───────────────────────── pause menu ─────────────────────────

    static void BuildPausePrefab()
    {
        var canvas = MakeCanvas("PauseMenu", 100);
        var pause = canvas.gameObject.AddComponent<PauseMenu>();

        var overlay = Rect("Overlay", canvas.transform);
        Stretch(overlay);
        var dim = Img(overlay, "Dim", UiKit.Scrim);
        Stretch(dim.rectTransform); // also blocks clicks on anything behind

        var card = Img(overlay, "Card", UiKit.Paper);
        UiKit.Slice(card, 6f);
        card.raycastTarget = false;
        var cardRt = card.rectTransform;
        cardRt.anchorMin = cardRt.anchorMax = cardRt.pivot = new Vector2(0.5f, 0.5f);
        cardRt.sizeDelta = new Vector2(720f, 0f);
        cardRt.anchoredPosition = new Vector2(0f, UiKit.ZigzagHeight * 0.5f);
        var cardLayout = VLayout(card.gameObject, 0, new RectOffset());
        cardLayout.childAlignment = TextAnchor.UpperCenter;
        cardLayout.childForceExpandWidth = true;
        card.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        UiKit.TornEdge(cardRt, UiKit.Paper);

        var body = Rect("Body", card.transform);
        VLayout(body.gameObject, 0, new RectOffset(48, 48, 44, 44)).childForceExpandWidth = true;

        var pausePage = Page(body, "PausePage", fitParent: false, spacing: 14f);
        Header(pausePage, null, "暫停中");
        var resume = MakeButton(pausePage, "繼續騎車", primary: true, width: -1, height: 76);
        var controls = MakeButton(pausePage, "操作說明", width: -1, height: 70);
        var settings = MakeButton(pausePage, "設定", width: -1, height: 70);
        var title = MakeButton(pausePage, "回遊戲大廳", width: -1, height: 70); // back to the title screen (was 退出 before 2026/12/13)
        On(resume, pause.Resume);
        On(controls, pause.ShowControls);
        On(settings, pause.ShowSettings);
        On(title, pause.BackToTitle);

        var controlsPage = Page(body, "ControlsPage", fitParent: false, spacing: 10f);
        var controlsBack = BuildControls(controlsPage, null);
        On(controlsBack, pause.ShowPause);

        var settingsPage = Page(body, "SettingsPage", fitParent: false, spacing: 16f);
        var (settingsFirst, settingsBack) = BuildSettings(settingsPage, null);
        On(settingsBack, pause.ShowPause);

        Set(pause, so =>
        {
            so.FindProperty("overlay").objectReferenceValue = overlay.gameObject;
            so.FindProperty("pausePage").objectReferenceValue = pausePage.gameObject;
            so.FindProperty("controlsPage").objectReferenceValue = controlsPage.gameObject;
            so.FindProperty("settingsPage").objectReferenceValue = settingsPage.gameObject;
            so.FindProperty("pauseFirst").objectReferenceValue = resume;
            so.FindProperty("controlsFirst").objectReferenceValue = controlsBack;
            so.FindProperty("settingsFirst").objectReferenceValue = settingsFirst;
        });

        controlsPage.gameObject.SetActive(false);
        settingsPage.gameObject.SetActive(false);

        Directory.CreateDirectory(Path.GetDirectoryName(PausePrefabPath));
        PrefabUtility.SaveAsPrefabAsset(canvas.gameObject, PausePrefabPath);
        UnityEngine.Object.DestroyImmediate(canvas.gameObject);
    }

    // ───────────────────────── shared pages ─────────────────────────

    // Returns the back button (also the page's first selectable).
    static Button BuildControls(RectTransform page, string eyebrow)
    {
        Header(page, eyebrow, "操作說明");

        var head = HRow(page, "Head", 32, padX: 12);
        Size(Txt(head, "Action", "動作", 22, UiKit.InkSoft).gameObject, 176, -1);
        Size(Txt(head, "Keys", "鍵盤＋滑鼠", 22, UiKit.InkSoft).gameObject, 248, -1);
        Size(Txt(head, "Pad", "手把", 22, UiKit.InkSoft).gameObject, 144, -1);

        for (int i = 0; i < Controls.Length; i++)
        {
            var (action, keys, pad) = Controls[i];
            var row = HRow(page, action, 50, padX: 12);
            if (i % 2 == 0)
            {
                var bg = row.gameObject.AddComponent<Image>();
                UiKit.Slice(bg, 8f);
                bg.color = UiKit.PaperShade;
                bg.raycastTarget = false;
            }
            Size(Txt(row, "Action", action, 26, UiKit.Ink).gameObject, 176, -1);
            Chip(row, keys, 248);
            Chip(row, pad, 144);
        }
        Space(page, 8);
        return BackButton(page);
    }

    static void Chip(RectTransform row, string text, float width)
    {
        var box = Rect("Key", row);
        Size(box.gameObject, width, -1);
        bool empty = text == "—";
        var chip = Img(box, "Chip", empty ? Color.clear : UiKit.Asphalt);
        UiKit.Slice(chip, 8f);
        chip.raycastTarget = false;
        chip.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        chip.rectTransform.anchorMax = new Vector2(0f, 0.5f);
        chip.rectTransform.pivot = new Vector2(0f, 0.5f);
        var label = Txt(chip.transform, "Label", text, 22, empty ? UiKit.InkSoft : UiKit.OnDark, TextAlignmentOptions.Center);
        Stretch(label.rectTransform);
        chip.rectTransform.sizeDelta = new Vector2(Mathf.Min(width - 8f, label.preferredWidth + 28f), 40f);
    }

    // Returns (first selectable, back button).
    static (Selectable, Button) BuildSettings(RectTransform page, string eyebrow)
    {
        Header(page, eyebrow, "設定");

        var volume = SliderRow(page, "主音量", out var volumeValue);
        var sensitivity = SliderRow(page, "滑鼠靈敏度", out var sensitivityValue);

        var row = HRow(page, "全螢幕", 64);
        Size(Txt(row, "Label", "全螢幕", 28, UiKit.Ink).gameObject, 190, -1);
        var full = MakeButton(row, "關閉", width: 200, height: 62);
        var fullLabel = full.GetComponentInChildren<TMP_Text>();

        var note = Txt(page, "Note", "設定會自動儲存。網頁版切換全螢幕後可按 Esc 離開。", 20, UiKit.InkSoft);
        Flex(note, 1);
        Space(page, 6);
        var back = BackButton(page);

        var panel = page.gameObject.AddComponent<SettingsPanel>();
        Set(panel, so =>
        {
            so.FindProperty("volumeSlider").objectReferenceValue = volume;
            so.FindProperty("volumeValue").objectReferenceValue = volumeValue;
            so.FindProperty("sensitivitySlider").objectReferenceValue = sensitivity;
            so.FindProperty("sensitivityValue").objectReferenceValue = sensitivityValue;
            so.FindProperty("fullscreenButton").objectReferenceValue = full;
            so.FindProperty("fullscreenValue").objectReferenceValue = fullLabel;
        });
        return (volume, back);
    }

    static Slider SliderRow(RectTransform page, string label, out TMP_Text value)
    {
        var row = HRow(page, label, 68);
        Size(Txt(row, "Label", label, 28, UiKit.Ink).gameObject, 190, -1);

        var go = DefaultControls.CreateSlider(new DefaultControls.Resources { standard = UiKit.Panel, background = UiKit.Panel, knob = UiKit.Disc });
        go.name = "Slider";
        go.transform.SetParent(row, false);
        SetLayer(go);
        Size(go, -1, 32);
        Flex(go, 1);
        var slider = go.GetComponent<Slider>();
        // thin track and a round disc knob, both centred vertically whatever height the row gives the slider
        var track = (RectTransform)go.transform.Find("Background");
        var trackImg = track.GetComponent<Image>();
        UiKit.Slice(trackImg, 6f);
        trackImg.color = SliderTrackColor;
        CenterBand(track, 12f);

        CenterBand((RectTransform)go.transform.Find("Fill Area"), 12f);
        var fillImg = go.transform.Find("Fill Area/Fill").GetComponent<Image>();
        UiKit.Slice(fillImg, 6f);
        fillImg.color = UiKit.Orange;
        fillImg.raycastTarget = false;

        // the Slider resets the handle's anchors every frame, so size the area it slides in instead
        CenterBand((RectTransform)go.transform.Find("Handle Slide Area"), 32f);
        var handle = (RectTransform)go.transform.Find("Handle Slide Area/Handle");
        handle.sizeDelta = new Vector2(32f, 0f);
        var handleImg = handle.GetComponent<Image>();
        handleImg.sprite = UiKit.Disc;
        handleImg.type = Image.Type.Simple;
        handleImg.color = Color.white;
        var cb = slider.colors;
        cb.normalColor = UiKit.Ink;
        cb.highlightedColor = UiKit.Orange;
        cb.selectedColor = UiKit.Orange;
        cb.pressedColor = UiKit.OrangeInk;
        cb.disabledColor = UiKit.Fade(UiKit.Ink, 0.38f);
        cb.colorMultiplier = 1f;
        slider.colors = cb;

        value = Txt(row, "Value", "100%", 28, UiKit.Ink, TextAlignmentOptions.Right);
        Size(value.gameObject, 96, -1);
        return slider;
    }

    static void CenterBand(RectTransform rt, float height)
    {
        rt.anchorMin = new Vector2(rt.anchorMin.x, 0.5f);
        rt.anchorMax = new Vector2(rt.anchorMax.x, 0.5f);
        rt.sizeDelta = new Vector2(rt.sizeDelta.x, height);
    }

    static void Header(RectTransform page, string eyebrow, string title)
    {
        if (eyebrow != null)
        {
            var eb = Txt(page, "Eyebrow", eyebrow, 24, UiKit.OrangeInk, spacing: 6);
            Size(eb.gameObject, -1, 30);
            Flex(eb, 1);
        }
        var t = Txt(page, "Title", title, 60, UiKit.Ink, spacing: 2);
        Size(t.gameObject, -1, 68);
        Flex(t, 1);
        UiKit.DashLine(page, DashColor);
        Space(page, 4);
    }

    static Button BackButton(RectTransform page) => MakeButton(page, "← 返回", width: 220, height: 64);

    // ───────────────────────── widgets ─────────────────────────

    static Canvas MakeCanvas(string name, int order)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        go.layer = 5;
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = order;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        return canvas;
    }

    static RectTransform Page(RectTransform parent, string name, bool fitParent = true, float spacing = 16f)
    {
        var rt = Rect(name, parent);
        if (fitParent) Stretch(rt);
        var v = VLayout(rt.gameObject, spacing, new RectOffset());
        v.childAlignment = fitParent ? TextAnchor.MiddleLeft : TextAnchor.UpperLeft;
        return rt;
    }

    // Delivery slip card for the sub pages, vertically centred in the right column.
    static RectTransform CardPage(RectTransform parent, string name, float spacing = 16f)
    {
        var img = Img(parent, name, UiKit.Paper);
        UiKit.Slice(img, 6f);
        img.raycastTarget = false;
        var rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0.5f);
        rt.sizeDelta = new Vector2(720f, 0f);
        rt.anchoredPosition = new Vector2(0f, UiKit.ZigzagHeight * 0.5f);
        var v = VLayout(img.gameObject, spacing, new RectOffset(48, 48, 44, 44));
        v.childAlignment = TextAnchor.UpperLeft;
        img.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        UiKit.TornEdge(rt, UiKit.Paper);
        return rt;
    }

    static Button MakeButton(Transform parent, string text, bool primary = false, float width = 460, float height = 72, float fontSize = 30)
    {
        var img = Img(parent, text, Color.white);
        Size(img.gameObject, width, height);
        if (width < 0) Flex(img.gameObject, 1);
        var button = img.gameObject.AddComponent<Button>();

        var content = Rect("Content", img.transform);
        Stretch(content, 28, 0, 24, 0);
        var label = Txt(content, "Label", text, fontSize, UiKit.Ink, TextAlignmentOptions.Left, spacing: 2);
        Stretch(label.rectTransform);

        UiKit.Dress(button, img, primary ? UiKit.ButtonLook.Primary : UiKit.ButtonLook.Secondary,
            new[] { label }, content);
        return button;
    }

    static TMP_Text Txt(Transform parent, string name, string text, float size, Color color,
        TextAlignmentOptions align = TextAlignmentOptions.Left, float spacing = 0f, float lineSpacing = 0f)
    {
        var rt = Rect(name, parent);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.characterSpacing = spacing;
        t.lineSpacing = lineSpacing;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.Normal;
        return t;
    }

    static RectTransform HRow(RectTransform parent, string name, float height, int padX = 0)
    {
        var rt = Rect(name, parent);
        Size(rt.gameObject, -1, height);
        Flex(rt.gameObject, 1);
        var h = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.spacing = 16;
        if (padX > 0) h.padding = new RectOffset(padX, padX, 0, 0);
        h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = h.childControlHeight = true;
        h.childForceExpandWidth = false;
        h.childForceExpandHeight = true;
        return rt;
    }

    static void Space(RectTransform parent, float height) => Size(Rect("Space", parent).gameObject, -1, height);

    static VerticalLayoutGroup VLayout(GameObject go, float spacing, RectOffset padding)
    {
        var v = go.AddComponent<VerticalLayoutGroup>();
        v.spacing = spacing;
        v.padding = padding;
        v.childControlWidth = v.childControlHeight = true;
        v.childForceExpandWidth = v.childForceExpandHeight = false;
        return v;
    }

    static Image Img(Transform parent, string name, Color color, Sprite sprite = null, bool sliced = false)
    {
        var img = Rect(name, parent).gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        if (sliced) img.type = Image.Type.Sliced;
        return img;
    }

    static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform)) { layer = 5 };
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    // width / height < 0 = leave to the layout
    static void Size(GameObject go, float width, float height)
    {
        var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
        if (width >= 0) { le.preferredWidth = width; le.minWidth = width; }
        if (height >= 0) { le.preferredHeight = height; le.minHeight = height; }
    }

    static void Flex(Component c, float w) => Flex(c.gameObject, w);
    static void Flex(GameObject go, float w)
    {
        var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
        le.flexibleWidth = w;
    }

    static void Stretch(RectTransform rt, float left = 0, float bottom = 0, float right = 0, float top = 0)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
    }

    static void SetLayer(GameObject go)
    {
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 5;
    }

    static void On(Button b, UnityAction action) => UnityEventTools.AddPersistentListener(b.onClick, action);

    static void Set(UnityEngine.Object target, Action<SerializedObject> edit)
    {
        var so = new SerializedObject(target);
        edit(so);
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
