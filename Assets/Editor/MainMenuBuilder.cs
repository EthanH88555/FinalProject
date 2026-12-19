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
    const string GradientPath = Dir + "/MenuGradient.png";
    const string ScenePath = "Assets/Scenes/MainMenu.unity";
    const string PausePrefabPath = "Assets/Resources/PauseMenu.prefab";
    const string FontFile = "Assets/Fonts/NotoSansTC-Bold-UI.otf";
    const string FontAssetPath = "Assets/Fonts/NotoSansTC-Bold-UI SDF.asset";
    const string FontCharsPath = "Assets/Fonts/NotoSansTC-Bold-UI-chars.txt";

    // ───────────────────────── style ─────────────────────────

    static Color C(int hex, float a = 1f) => new(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f, a);

    static readonly Color Red = C(0xC4523F);       // the red of the CCU letters in the photo
    static readonly Color Green = C(0x1E3B2A);     // deep leaf green
    static readonly Color GreenDark = C(0x13271B);
    static readonly Color Ink = C(0x26332B);
    static readonly Color Grey = C(0x5E6B63);
    static readonly Color Paper = C(0xE8EFEA, 0.95f);

    static TMP_FontAsset font;
    static Sprite rounded, knob, photo, gradient;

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
        MakeGradient();
        LoadFont();
        rounded = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");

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

    // White haze over the sky in the upper right, behind the title; fades out to the left and downwards
    // so the lawn and all three CCU letters stay clear.
    static void MakeGradient()
    {
        const int n = 128;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float a = 0.9f * Smooth(0f, 0.6f, x / (n - 1f)) * Smooth(0.3f, 0.75f, y / (n - 1f));
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        File.WriteAllBytes(GradientPath, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(GradientPath);
        static float Smooth(float a, float b, float t) { t = Mathf.Clamp01((t - a) / (b - a)); return t * t * (3f - 2f * t); }
        var ti = (TextureImporter)AssetImporter.GetAtPath(GradientPath);
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single; // the project started from the 2D template, whose default is Multiple
        ti.mipmapEnabled = false;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.alphaIsTransparency = true;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.SaveAndReimport();
        gradient = AssetDatabase.LoadAssetAtPath<Sprite>(GradientPath);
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

        var fade = Img(canvas.transform, "Gradient", Color.white, gradient);
        fade.raycastTarget = false;
        Anchor(fade.rectTransform, new Vector2(0.4f, 0f), Vector2.one);

        // the menu column on the right, over the bright sky
        var column = Rect("Menu", canvas.transform);
        column.anchorMin = new Vector2(1f, 0f);
        column.anchorMax = new Vector2(1f, 1f);
        column.pivot = new Vector2(1f, 0.5f);
        column.sizeDelta = new Vector2(720f, -140f);
        column.anchoredPosition = new Vector2(-80f, 0f);

        // ── main page
        var main = Page(column, "MainPage");
        main.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.MiddleRight;
        const TextAlignmentOptions right = TextAlignmentOptions.Right;
        Txt(main, "Title", GameTitle, 116, Green, right, spacing: 4);
        Txt(main, "Subtitle", GameSubtitle, 26, Grey, right, spacing: 12);
        Rule(main);
        Space(main, 30);
        var start = MakeButton(main, "開始遊戲", primary: true, width: 440);
        var controls = MakeButton(main, "操作說明", width: 440);
        var settings = MakeButton(main, "設定", width: 440);
        On(start, menu.ShowModes);
        On(controls, menu.ShowControls);
        On(settings, menu.ShowSettings);

        // ── mode select
        var modePage = CardPage(column, "ModePage");
        Header(modePage, null, ModeTitle);
        var challenge = MakeButton(modePage, ChallengeLabel, width: -1);
        var free = MakeButton(modePage, FreeLabel, width: -1);
        Space(modePage, 6);
        var modeBack = BackButton(modePage);
        On(challenge, menu.StartChallenge);
        On(free, menu.StartFree);
        On(modeBack, menu.ShowMain);

        // ── controls / settings
        var controlsPage = CardPage(column, "ControlsPage");
        var controlsBack = BuildControls(controlsPage, null);
        On(controlsBack, menu.ShowMain);

        var settingsPage = CardPage(column, "SettingsPage");
        var (settingsFirst, settingsBack) = BuildSettings(settingsPage, null);
        On(settingsBack, menu.ShowMain);

        // ── loading
        var loading = CardPage(column, "LoadingPage");
        var loadingEyebrow = Txt(loading, "Eyebrow", LoadingEyebrow, 26, Red, spacing: 6);
        var loadingTitle = Txt(loading, "Level", LoadingTitle, 80, Green);
        Rule(loading);
        Space(loading, 10);
        var row = HRow(loading, "Status", 40);
        Flex(Txt(row, "Label", "載入中…", 26, Ink), 1);
        var percent = Txt(row, "Percent", "0%", 26, Ink, TextAlignmentOptions.Right);
        var bar = Img(loading, "Bar", C(0x000000, 0.10f), rounded, sliced: true);
        Size(bar.gameObject, 560, 16);
        var fill = Img(bar.transform, "Fill", Red, rounded);
        Stretch(fill.rectTransform);
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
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
        var dim = Img(overlay, "Dim", C(0x0B140F, 0.6f));
        Stretch(dim.rectTransform); // also blocks clicks on anything behind

        var card = Img(overlay, "Card", C(0xFFFFFF, 0.97f), rounded, sliced: true);
        card.pixelsPerUnitMultiplier = 0.4f; // larger corner radius
        var cardRt = card.rectTransform;
        cardRt.anchorMin = cardRt.anchorMax = cardRt.pivot = new Vector2(0.5f, 0.5f);
        cardRt.sizeDelta = new Vector2(760f, 0f);
        var cardLayout = VLayout(card.gameObject, 0, new RectOffset());
        cardLayout.childAlignment = TextAnchor.UpperCenter;
        cardLayout.childForceExpandWidth = true;
        card.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var body = Rect("Body", card.transform);
        VLayout(body.gameObject, 16, new RectOffset(48, 48, 44, 44)).childForceExpandWidth = true;

        var pausePage = Page(body, "PausePage", fitParent: false);
        Header(pausePage, null, "暫停中");
        var resume = MakeButton(pausePage, "繼續騎車", primary: true, width: -1);
        var controls = MakeButton(pausePage, "操作說明", width: -1);
        var settings = MakeButton(pausePage, "設定", width: -1);
        var title = MakeButton(pausePage, "回遊戲大廳", width: -1); // back to the title screen (was 退出 before 2026/12/13)
        On(resume, pause.Resume);
        On(controls, pause.ShowControls);
        On(settings, pause.ShowSettings);
        On(title, pause.BackToTitle);

        var controlsPage = Page(body, "ControlsPage", fitParent: false);
        var controlsBack = BuildControls(controlsPage, null);
        On(controlsBack, pause.ShowPause);

        var settingsPage = Page(body, "SettingsPage", fitParent: false);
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

        var head = HRow(page, "Head", 34);
        Size(Txt(head, "Action", "動作", 22, Grey).gameObject, 190, -1);
        Size(Txt(head, "Keys", "鍵盤＋滑鼠", 22, Grey).gameObject, 250, -1);
        Size(Txt(head, "Pad", "手把", 22, Grey).gameObject, 150, -1);

        foreach (var (action, keys, pad) in Controls)
        {
            var row = HRow(page, action, 50);
            Size(Txt(row, "Action", action, 26, Ink).gameObject, 190, -1);
            Chip(row, keys, 250);
            Chip(row, pad, 150);
        }
        Space(page, 6);
        return BackButton(page);
    }

    static void Chip(RectTransform row, string text, float width)
    {
        var box = Rect("Key", row);
        Size(box.gameObject, width, -1);
        var chip = Img(box, "Chip", C(0x1E3B2A, 0.09f), rounded, sliced: true);
        chip.pixelsPerUnitMultiplier = 0.5f;
        chip.raycastTarget = false;
        chip.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        chip.rectTransform.anchorMax = new Vector2(0f, 0.5f);
        chip.rectTransform.pivot = new Vector2(0f, 0.5f);
        var label = Txt(chip.transform, "Label", text, 22, Green, TextAlignmentOptions.Center);
        Stretch(label.rectTransform);
        chip.rectTransform.sizeDelta = new Vector2(Mathf.Min(width - 16f, label.preferredWidth + 32f), 40f);
    }

    // Returns (first selectable, back button).
    static (Selectable, Button) BuildSettings(RectTransform page, string eyebrow)
    {
        Header(page, eyebrow, "設定");

        var volume = SliderRow(page, "主音量", out var volumeValue);
        var sensitivity = SliderRow(page, "滑鼠靈敏度", out var sensitivityValue);

        var row = HRow(page, "全螢幕", 60);
        Size(Txt(row, "Label", "全螢幕", 28, Ink).gameObject, 190, -1);
        var full = MakeButton(row, "關閉", width: 200, height: 60);
        var fullLabel = full.GetComponentInChildren<TMP_Text>();

        Txt(page, "Note", "設定會自動儲存。網頁版切換全螢幕後可按 Esc 離開。", 20, Grey);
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
        var row = HRow(page, label, 64);
        Size(Txt(row, "Label", label, 28, Ink).gameObject, 190, -1);

        var go = DefaultControls.CreateSlider(new DefaultControls.Resources { standard = rounded, background = rounded, knob = knob });
        go.name = "Slider";
        go.transform.SetParent(row, false);
        SetLayer(go);
        Size(go, -1, 32);
        Flex(go, 1);
        var slider = go.GetComponent<Slider>();
        // thin track and a round knob, both centred vertically whatever height the row gives the slider
        var track = (RectTransform)go.transform.Find("Background");
        track.GetComponent<Image>().color = C(0x000000, 0.12f);
        CenterBand(track, 12f);
        CenterBand((RectTransform)go.transform.Find("Fill Area"), 12f);
        go.transform.Find("Fill Area/Fill").GetComponent<Image>().color = Red;
        // the Slider resets the handle's anchors every frame, so size the area it slides in instead
        CenterBand((RectTransform)go.transform.Find("Handle Slide Area"), 32f);
        var handle = (RectTransform)go.transform.Find("Handle Slide Area/Handle");
        handle.sizeDelta = new Vector2(32f, 0f);
        handle.GetComponent<Image>().color = Green;
        var cb = slider.colors;
        cb.highlightedColor = C(0xDDE8E0);
        cb.selectedColor = C(0xDDE8E0);
        cb.pressedColor = C(0xB9CDBF);
        slider.colors = cb;

        value = Txt(row, "Value", "100%", 26, Green, TextAlignmentOptions.Right);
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
        if (eyebrow != null) Txt(page, "Eyebrow", eyebrow, 26, Red, spacing: 6);
        Txt(page, "Title", title, 64, Green, spacing: 2);
        Rule(page);
        Space(page, 6);
    }

    static Button BackButton(RectTransform page) => MakeButton(page, "← 返回", width: 220, height: 62);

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

    static RectTransform Page(RectTransform parent, string name, bool fitParent = true)
    {
        var rt = Rect(name, parent);
        if (fitParent) Stretch(rt);
        var v = VLayout(rt.gameObject, 16, new RectOffset());
        v.childAlignment = fitParent ? TextAnchor.MiddleLeft : TextAnchor.UpperLeft;
        return rt;
    }

    // White card for the sub pages, so they read over any part of the photo.
    static RectTransform CardPage(RectTransform parent, string name)
    {
        var img = Img(parent, name, C(0xFFFFFF, 0.94f), rounded, sliced: true);
        img.pixelsPerUnitMultiplier = 0.4f;
        var rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0.5f);
        rt.sizeDelta = new Vector2(720f, 0f);
        var v = VLayout(img.gameObject, 16, new RectOffset(44, 44, 40, 44));
        v.childAlignment = TextAnchor.UpperLeft;
        img.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        return rt;
    }

    static Button MakeButton(Transform parent, string text, bool primary = false, float width = 460, float height = 74, string sub = null)
    {
        var img = Img(parent, text, primary ? Red : Paper, rounded, sliced: true);
        img.pixelsPerUnitMultiplier = 0.4f;
        Size(img.gameObject, width, height);
        if (width < 0) Flex(img.gameObject, 1);
        var button = img.gameObject.AddComponent<Button>();
        button.transition = Selectable.Transition.None;
        button.targetGraphic = img;

        var accent = Img(img.transform, "Accent", Red);
        accent.raycastTarget = false;
        var art = accent.rectTransform;
        art.anchorMin = Vector2.zero;
        art.anchorMax = new Vector2(0f, 1f);
        art.pivot = new Vector2(0f, 0.5f);
        art.sizeDelta = new Vector2(8f, -16f);
        art.anchoredPosition = new Vector2(0f, 0f);
        art.localScale = new Vector3(0f, 1f, 1f);

        var content = Rect("Content", img.transform);
        Stretch(content, 30, 0, 20, 0);
        var labels = new System.Collections.Generic.List<TMP_Text>();
        if (sub == null)
        {
            var label = Txt(content, "Label", text, 30, primary ? Color.white : Green, TextAlignmentOptions.Left, spacing: 2);
            Stretch(label.rectTransform);
            labels.Add(label);
        }
        else
        {
            var v = VLayout(content.gameObject, 2, new RectOffset());
            v.childAlignment = TextAnchor.MiddleLeft;
            labels.Add(Txt(content, "Label", text, 32, Green, spacing: 2));
            labels.Add(Txt(content, "Sub", "<alpha=#B8>" + sub, 22, Green));
        }

        var fx = img.gameObject.AddComponent<MenuButtonFx>();
        Set(fx, so =>
        {
            so.FindProperty("background").objectReferenceValue = img;
            var arr = so.FindProperty("labels");
            arr.arraySize = labels.Count;
            for (int i = 0; i < labels.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = labels[i];
            so.FindProperty("accent").objectReferenceValue = art;
            so.FindProperty("slide").objectReferenceValue = content;
            so.FindProperty("normalBackground").colorValue = primary ? Red : Paper;
            so.FindProperty("hoverBackground").colorValue = Green;
            so.FindProperty("pressedBackground").colorValue = GreenDark;
            so.FindProperty("normalText").colorValue = primary ? Color.white : Green;
            so.FindProperty("hoverText").colorValue = Color.white;
        });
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

    static void Rule(RectTransform page)
    {
        var rule = Img(page, "Rule", Red);
        rule.raycastTarget = false;
        Size(rule.gameObject, 96, 7);
    }

    static RectTransform HRow(RectTransform parent, string name, float height)
    {
        var rt = Rect(name, parent);
        Size(rt.gameObject, -1, height);
        Flex(rt.gameObject, 1);
        var h = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.spacing = 16;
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

    static void Anchor(RectTransform rt, Vector2 min, Vector2 max)
    {
        rt.anchorMin = min;
        rt.anchorMax = max;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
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
