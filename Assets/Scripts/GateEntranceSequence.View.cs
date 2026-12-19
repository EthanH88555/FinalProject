using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class GateEntranceSequence
{
    static readonly Color Cream = new Color32(249, 246, 235, 255), Ink = new Color32(30, 59, 42, 255),
        Accent = new Color32(196, 82, 63, 255), Gold = new Color32(249, 190, 73, 255);
    static readonly Vector2 Middle = new(.5f, .5f);
    RectTransform ui, cinema, balancePanel, resultPanel, tray, slider, brakePanel;
    RectTransform[] mealIcons;
    TMP_Text subtitle, chapter, hint, balanceTime, score, resultTitle, resultBody, brakeText;
    Image brakeFill, timeFill;
    Button continueButton;
    TMP_FontAsset gateFont;
    int shownSecond = -1;

    RectTransform Box(Transform parent, string name, float x, float y, float w, float h, Color? colour = null)
    {
        var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        r.gameObject.layer = 5;
        r.SetParent(parent, false);
        r.anchorMin = r.anchorMax = Middle;
        r.anchoredPosition = new Vector2(x, y);
        r.sizeDelta = new Vector2(w, h);
        if (colour.HasValue)
        {
            var image = r.gameObject.AddComponent<Image>();
            image.color = colour.Value;
            image.raycastTarget = false;
        }
        return r;
    }

    TMP_Text Words(Transform parent, string name, float x, float y, float w, float h, float size, string words, Color? colour = null)
    {
        var t = Box(parent, name, x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
        t.font = gateFont;
        t.text = words;
        t.fontSize = size;
        t.color = colour ?? Cream;
        t.alignment = TextAlignmentOptions.Center;
        t.raycastTarget = false;
        return t;
    }

    Button Choice(Transform parent, string name, float x, float y, string words, UnityEngine.Events.UnityAction action)
    {
        var r = Box(parent, name, x, y, 440, MobilePlatform.Active ? 116 : 76, Accent);
        var image = r.GetComponent<Image>();
        image.raycastTarget = true;
        var b = r.gameObject.AddComponent<Button>();
        b.targetGraphic = image;
        var colours = b.colors;
        colours.highlightedColor = new Color(.55f, .82f, .6f);
        colours.selectedColor = colours.highlightedColor;
        colours.disabledColor = new Color(.45f, .45f, .45f, .65f);
        b.colors = colours;
        b.onClick.AddListener(action);
        Words(r, "Label", 0, 0, 420, 65, 30, words);
        return b;
    }

    void BuildView()
    {
        resultApplied = false;
        bikePlaced = false;
        shownSecond = -1;
        var source = Resources.Load<Font>("DeliveryTC");
        gateFont = TMP_FontAsset.CreateFontAsset(source, 54, 6,
            UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 2048, 2048);
        ui = Box(transform, "GateEntrance_UI_Runtime", 0, 0, 1600, 900);
        var canvas = ui.gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 45; // below the existing pause menu (100)
        var scaler = ui.gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 900);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        ui.gameObject.AddComponent<GraphicRaycaster>();
        MenuInput.EnsureEventSystem();
        cinema = Box(ui, "Cinematic", 0, 0, 1600, 900);
        Box(cinema, "TopLetterbox", 0, 408, 1600, 84, new Color(0, 0, 0, .9f));
        Box(cinema, "BottomLetterbox", 0, -356, 1600, 188, new Color(0, 0, 0, .88f));
        chapter = Words(cinema, "Chapter", 0, 405, 1450, 65, 29, "第二關序章 / 校門口的默契");
        subtitle = Words(cinema, "Subtitle", 0, -323, 1450, 76, 46, "快到了嗎？我在校內等", Cream);
        hint = Words(cinema, "Hint", 0, -402, 1450, 55, 26, MobileControlHints.Pick("Esc 暫停", "右上角暫停"));
        brakePanel = Box(ui, "BrakePrompt", 0, -125, 840, 145, new Color(.06f, .1f, .08f, .94f));
        brakeText = Words(brakePanel, "BrakeText", 0, 27, 810, 62, 38, MobileControlHints.Pick("按住 S 煞車！", "按住煞車！"), Gold);
        Box(brakePanel, "BrakeTrack", 0, -38, 720, 20, new Color(.25f, .3f, .27f));
        var fillRect = Box(brakePanel, "BrakeFill", -360, -38, 720, 20, Gold);
        fillRect.pivot = new Vector2(0, .5f);
        brakeFill = fillRect.GetComponent<Image>();

        balancePanel = Box(ui, "MealBalance", 0, MobilePlatform.Active ? 88 : -120, 1160, 550, Cream);
        if (MobilePlatform.Active) balancePanel.localScale = Vector3.one * .86f;
        Words(balancePanel, "Instructions", 0, 196, 1100, 48, 29, MobileControlHints.Pick("A / D 或 ← / → 傾斜托盤，把餐點留在袋子裡!", "左右推動搖桿傾斜托盤，把餐點留在袋子裡!"), Ink);
        balanceTime = Words(balancePanel, "Time", 0, 108, 1000, 45, 29, "救餐倒數 10 秒", Accent);
        Box(balancePanel, "BagInterior", 0, -18, 1000, 205, new Color32(222, 230, 211, 255));
        tray = Box(balancePanel, "BalanceTray", 0, -30, 930, 22, Ink);
        Box(tray, "TrayTop", 0, 13, 930, 7, Gold);
        Box(tray, "LeftRim", -460, 24, 14, 60, Ink);
        Box(tray, "RightRim", 460, 24, 14, 60, Ink);
        mealIcons = new RectTransform[GateMealBalance.ItemCount];
        mealIcons[0] = FoodIcon(tray, 0, "便當", new Color32(199, 112, 63, 255));
        mealIcons[1] = FoodIcon(tray, 1, "飲料", new Color32(110, 167, 163, 255));
        mealIcons[2] = FoodIcon(tray, 2, "湯碗", new Color32(190, 145, 80, 255));
        var balanceTrack = Box(balancePanel, "ProgressTrack", 0, -170, 960, 14, new Color32(210, 218, 201, 255));
        var progress = Box(balanceTrack, "Progress", -480, 0, 960, 14, Accent);
        progress.pivot = new Vector2(0, .5f);
        timeFill = progress.GetComponent<Image>();
        Box(balancePanel, "MeterTrack", 0, -214, 580, 9, new Color32(210, 218, 201, 255));
        slider = Box(balancePanel, "TiltIndicator", 0, -214, 24, 24, Accent);
        score = Words(balancePanel, "Saved", 0, -255, 1040, 40, 25, MobileControlHints.Pick("餐點 3 / 3　　Esc 暫停", "餐點 3 / 3　　右上角暫停"), Ink);

        resultPanel = Box(ui, "Result", 0, 0, 1110, 630, Cream);
        Words(resultPanel, "Eyebrow", 0, 242, 1000, 50, 27, "校門口突發事件 / 結算", Accent);
        resultTitle = Words(resultPanel, "ResultTitle", 0, 152, 1020, 100, 46, "", Ink);
        resultBody = Words(resultPanel, "ResultBody", 0, 15, 1000, 160, 31, "", Ink);
        Choice(resultPanel, "Retry", -245, MobilePlatform.Active ? -168 : -178, MobileControlHints.Pick("R 重試救餐", "重試救餐"), Retry);
        continueButton = Choice(resultPanel, "Continue", 245, MobilePlatform.Active ? -168 : -178, MobileControlHints.Pick("Enter 進入校園", "進入校園"), Continue);
        Words(resultPanel, "Footnote", 0, MobilePlatform.Active ? -268 : -260, 1030, 50, 24, "確認後才計算灑掉的份數 重試不扣餐點", Ink);
    }

    RectTransform FoodIcon(Transform parent, int kind, string name, Color colour)
    {
        var icon = Box(parent, name, 0, 50, 96, 78);
        if (kind == 1)
        {
            Box(icon, "Cup", 0, 0, 44, 62, colour);
            Box(icon, "Lid", 0, 34, 56, 9, Ink);
            Box(icon, "Straw", 9, 54, 7, 35, Accent);
            Box(icon, "CupLabel", 0, 0, 44, 18, Cream);
        }
        else
        {
            Box(icon, "Container", 0, 0, kind == 0 ? 87 : 76, kind == 0 ? 46 : 54, colour);
            Box(icon, "Lid", 0, 29, kind == 0 ? 96 : 86, 12, Ink);
            Box(icon, "Strap", 0, 5, 15, 56, Cream);
        }
        Words(icon, "Name", 0, -88, 130, 28, 22, name, Ink);
        return icon;
    }

    void RefreshView()
    {
        if (!ui) return;
        bool balancing = Current == Moment.Balance;
        bool result = Current == Moment.Result;
        cinema.gameObject.SetActive(!result);
        subtitle.gameObject.SetActive(!balancing && !(MobilePlatform.Active && Current == Moment.Brake));
        hint.gameObject.SetActive(!balancing);
        balancePanel.gameObject.SetActive(balancing);
        resultPanel.gameObject.SetActive(result);
        brakePanel.gameObject.SetActive(Current == Moment.Brake);
        switch (Current)
        {
            case Moment.Approach: subtitle.text = "快到了嗎？我在校內等"; break;
            case Moment.NearMiss: subtitle.text = "欸！！！"; break;
            case Moment.Freeze: subtitle.text = "他們閃過了"; break;
            case Moment.Brake:
                subtitle.text = "換你了";
                hint.text = MobileControlHints.Pick("按住 S 煞車，填滿黃色進度！", "按住煞車，填滿黃色進度！");
                break;
            case Moment.Ready:
                subtitle.text = "啊!!";
                hint.text = MobileControlHints.Pick("準備 A / D 控制托盤；往餐點滑動的反方向傾斜", "準備用搖桿控制托盤；往餐點滑動的反方向傾斜");
                break;
            case Moment.Balance:
                subtitle.text = "穩住！穩住！";
                hint.text = MobileControlHints.Pick("Esc 暫停", "右上角暫停");
                break;
            case Moment.Result:
                resultTitle.text = BrakeFailed ? "煞車太晚，再來一次！" : Game.Lost == 0
                    ? "幸好沒灑出來" : Game.Lost == 1 ? "我的飲料怎麼剩半杯？" : "湯汁限定坐墊，解鎖";
                resultBody.text = BrakeFailed ? MobileControlHints.Pick("按住 S，讓煞車進度填滿!\n這次不扣餐點，可以直接重試。", "按住煞車，讓煞車進度填滿!\n這次不扣餐點，可以直接重試。") :
                    $"保住 {3 - Game.Lost} / 3 件餐點　　灑掉 {Game.Lost} 份\n確認後剩餘 {Mathf.Max(0, originalMeals - Game.Lost)} 份，進入校園。" +
                    (originalMeals < DeliveryRules.MinMealsOnArrival && Game.Lost == 0 ? "\n沿路撿寶物補餐，到站至少需要 6 份。" :
                    CanContinue ? "\n第二關與寶物倒數尚未開始。" : "\n第二關至少需要 6 份，請重試保住更多餐點。");
                continueButton.interactable = CanContinue;
                MenuInput.SelectFirst(continueButton.interactable ? continueButton : resultPanel.Find("Retry").GetComponent<Button>());
                break;
        }
    }

    void AnimateView()
    {
        if (Current == Moment.Brake)
        {
            brakeFill.rectTransform.sizeDelta = new Vector2(720 * BrakeAmount, 20);
            brakeText.SetText(MobileControlHints.Pick("按住 S 煞車！ {0:0}%", "按住煞車！ {0:0}%"), BrakeAmount * 100);
        }
        if (Current != Moment.Balance) return;
        tray.localRotation = Quaternion.Euler(0, 0, -Game.Tilt * 8);
        slider.anchoredPosition = new Vector2(Game.Tilt * 270, -214);
        timeFill.rectTransform.sizeDelta = new Vector2(960 * Game.Elapsed / GateMealBalance.Duration, 14);
        int second = Mathf.CeilToInt(Game.Remaining);
        if (shownSecond != second)
        {
            shownSecond = second;
            balanceTime.SetText("救餐倒數 {0} 秒", second);
        }
        for (int i = 0; i < mealIcons.Length; i++)
        {
            mealIcons[i].gameObject.SetActive(!Game.Fallen[i]);
            mealIcons[i].anchoredPosition = new Vector2(Game.Position[i] * 500, 50);
            mealIcons[i].localRotation = Quaternion.Euler(0, 0, Mathf.Clamp(-Game.Velocity[i] * 14, -20, 20));
        }
        score.SetText(MobileControlHints.Pick("餐點 {0} / 3　　Esc 暫停", "餐點 {0} / 3　　右上角暫停"), 3 - Game.Lost);
    }

    void DestroyView()
    {
        if (ui) Destroy(ui.gameObject);
        if (gateFont)
        {
            foreach (var atlas in gateFont.atlasTextures) if (atlas) Destroy(atlas);
            if (gateFont.material) Destroy(gateFont.material);
            Destroy(gateFont);
        }
    }
}
