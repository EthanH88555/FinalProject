using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class GateEntranceSequence
{
    static readonly Vector2 Middle = new(.5f, .5f);
    const float BrakeBarHeight = 28f;
    RectTransform ui, cinema, balancePanel, resultPanel, tray, slider, brakePanel;
    RectTransform[] mealIcons;
    TMP_Text subtitle, chapter, hint, balanceTime, score, resultTitle, resultBody, brakeText;
    Image brakeFill, timeFill, resultScrim;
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
        t.color = colour ?? UiKit.OnDark;
        t.alignment = TextAlignmentOptions.Center;
        t.raycastTarget = false;
        return t;
    }

    Button Choice(Transform parent, string name, float x, float y, string words,
        UnityEngine.Events.UnityAction action, bool secondary = false)
    {
        float h = MobilePlatform.Active ? 116 : 78;
        var r = Box(parent, name, x, y, 428, h, Color.white);
        var image = r.GetComponent<Image>();
        var b = r.gameObject.AddComponent<Button>();
        b.onClick.AddListener(action);
        var label = Words(r, "Label", 0, 0, 396, h - 12, 29, words, UiKit.Ink);
        UiKit.Dress(b, image, secondary ? UiKit.ButtonLook.Secondary : UiKit.ButtonLook.Primary,
            new[] { label }, label.rectTransform);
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

        cinema = Box(ui, "Cinematic", 0, 0, 0, 0);
        cinema.anchorMin = Vector2.zero;
        cinema.anchorMax = Vector2.one;
        var topBar = Box(cinema, "TopLetterbox", 0, 0, 0, 84, UiKit.Fade(Color.black, .9f));
        topBar.anchorMin = new Vector2(0f, 1f);
        topBar.anchorMax = new Vector2(1f, 1f);
        topBar.pivot = new Vector2(.5f, 1f);
        var bottomBar = Box(cinema, "BottomLetterbox", 0, 0, 0, 188, UiKit.Fade(Color.black, .88f));
        bottomBar.anchorMin = new Vector2(0f, 0f);
        bottomBar.anchorMax = new Vector2(1f, 0f);
        bottomBar.pivot = new Vector2(.5f, 0f);
        chapter = Words(cinema, "Chapter", 0, -42, 1450, 56, 22, "第二關序章 / 校門口的默契", UiKit.OnDarkSoft);
        chapter.rectTransform.anchorMin = chapter.rectTransform.anchorMax = new Vector2(.5f, 1f);
        subtitle = Words(cinema, "Subtitle", 0, 126, 1450, 72, 44, "快到了嗎？我在校內等", UiKit.OnDark);
        subtitle.rectTransform.anchorMin = subtitle.rectTransform.anchorMax = new Vector2(.5f, 0f);
        hint = Words(cinema, "Hint", 0, 46, 1450, 48, 22, MobileControlHints.Pick("Esc 暫停", "右上角暫停"), UiKit.OnDarkSoft);
        hint.rectTransform.anchorMin = hint.rectTransform.anchorMax = new Vector2(.5f, 0f);

        bool mobile = MobilePlatform.Active;
        brakePanel = Box(ui, "BrakePrompt", 0, mobile ? -76 : -110, 840, 168, UiKit.AsphaltPanel);
        UiKit.Slice(brakePanel.GetComponent<Image>(), 14f);
        var brakeHazard = UiKit.Picture(brakePanel, "Hazard", UiKit.Hazard, UiKit.Yellow, Vector2.zero, Vector2.zero);
        brakeHazard.type = Image.Type.Tiled;
        brakeHazard.rectTransform.anchorMin = new Vector2(0f, 1f);
        brakeHazard.rectTransform.anchorMax = new Vector2(1f, 1f);
        brakeHazard.rectTransform.pivot = new Vector2(.5f, 1f);
        brakeHazard.rectTransform.sizeDelta = new Vector2(-24f, 16f);
        brakeText = Words(brakePanel, "BrakeText", 0, 22, 780, 56, 38, MobileControlHints.Pick("按住 S 煞車！", "按住煞車！"), UiKit.Yellow);
        var brakeTrack = Box(brakePanel, "BrakeTrack", 0, -40, 720, BrakeBarHeight, UiKit.AsphaltRaised);
        UiKit.Slice(brakeTrack.GetComponent<Image>(), 8f);
        var fillRect = Box(brakePanel, "BrakeFill", -360, -40, 720, BrakeBarHeight, UiKit.Yellow);
        fillRect.pivot = new Vector2(0, .5f);
        brakeFill = UiKit.Slice(fillRect.GetComponent<Image>(), 8f);

        balancePanel = Box(ui, "MealBalance", 0, mobile ? 96 : -96, 1160, 576, UiKit.Paper);
        UiKit.Slice(balancePanel.GetComponent<Image>(), 6f);
        UiKit.TornEdge(balancePanel, UiKit.Paper);
        if (mobile) balancePanel.localScale = Vector3.one * .82f;
        Words(balancePanel, "Instructions", 0, 224, 1064, 44, 27, MobileControlHints.Pick("A / D 或 ← / → 傾斜托盤，把餐點留在袋子裡!", "左右推動搖桿傾斜托盤，把餐點留在袋子裡!"), UiKit.Ink);
        balanceTime = Words(balancePanel, "Time", 0, 166, 600, 44, 32, "救餐倒數 10 秒", UiKit.OrangeInk);
        var balanceDash = UiKit.DashLine(balancePanel, UiKit.Fade(UiKit.InkSoft, .30f));
        balanceDash.rectTransform.anchorMin = balanceDash.rectTransform.anchorMax = Middle;
        balanceDash.rectTransform.anchoredPosition = new Vector2(0, 134);
        balanceDash.rectTransform.sizeDelta = new Vector2(1000, 4);
        var bag = Box(balancePanel, "BagInterior", 0, -8, 1000, 220, UiKit.PaperShade);
        UiKit.Slice(bag.GetComponent<Image>(), 12f);
        tray = Box(balancePanel, "BalanceTray", 0, -24, 930, 22, UiKit.Asphalt);
        UiKit.Slice(tray.GetComponent<Image>(), 6f);
        Box(tray, "TrayTop", 0, 11, 924, 6, UiKit.Orange);
        UiKit.Slice(Box(tray, "LeftRim", -458, 22, 14, 58, UiKit.Asphalt).GetComponent<Image>(), 4f);
        UiKit.Slice(Box(tray, "RightRim", 458, 22, 14, 58, UiKit.Asphalt).GetComponent<Image>(), 4f);
        mealIcons = new RectTransform[GateMealBalance.ItemCount];
        mealIcons[0] = FoodIcon(tray, 0, "便當", UiKit.Orange);
        mealIcons[1] = FoodIcon(tray, 1, "飲料", UiKit.Green);
        mealIcons[2] = FoodIcon(tray, 2, "湯碗", UiKit.Yellow);
        var balanceTrack = Box(balancePanel, "ProgressTrack", 0, -162, 960, 14, UiKit.PaperShade);
        UiKit.Slice(balanceTrack.GetComponent<Image>(), 7f);
        var progress = Box(balanceTrack, "Progress", -480, 0, 960, 14, UiKit.Orange);
        progress.pivot = new Vector2(0, .5f);
        timeFill = UiKit.Slice(progress.GetComponent<Image>(), 7f);
        var meterTrack = Box(balancePanel, "MeterTrack", 0, -214, 580, 10, UiKit.PaperShade);
        UiKit.Slice(meterTrack.GetComponent<Image>(), 5f);
        Box(balancePanel, "MeterCenter", 0, -214, 4, 22, UiKit.InkSoft);
        slider = Box(balancePanel, "TiltIndicator", 0, -214, 26, 26, UiKit.Orange);
        slider.GetComponent<Image>().sprite = UiKit.Disc;
        score = Words(balancePanel, "Saved", 0, -254, 1040, 36, 23, MobileControlHints.Pick("餐點 3 / 3　　Esc 暫停", "餐點 3 / 3　　右上角暫停"), UiKit.InkSoft);

        var scrimRect = Box(ui, "ResultScrim", 0, 0, 0, 0, UiKit.Scrim);
        scrimRect.anchorMin = Vector2.zero;
        scrimRect.anchorMax = Vector2.one;
        resultScrim = scrimRect.GetComponent<Image>();
        resultScrim.raycastTarget = true;

        resultPanel = Box(ui, "Result", 0, 0, 1100, 630, UiKit.Paper);
        UiKit.Slice(resultPanel.GetComponent<Image>(), 6f);
        UiKit.TornEdge(resultPanel, UiKit.Paper);
        Words(resultPanel, "Eyebrow", 0, 250, 1004, 38, 23, "校門口突發事件 / 結算", UiKit.OrangeInk);
        resultTitle = Words(resultPanel, "ResultTitle", 0, 174, 1004, 84, 48, "", UiKit.Ink);
        var resultDash = UiKit.DashLine(resultPanel, UiKit.Fade(UiKit.InkSoft, .35f));
        resultDash.rectTransform.anchorMin = resultDash.rectTransform.anchorMax = Middle;
        resultDash.rectTransform.anchoredPosition = new Vector2(0, 114);
        resultDash.rectTransform.sizeDelta = new Vector2(920, 4);
        resultBody = Words(resultPanel, "ResultBody", 0, 8, 1004, 168, 29, "", UiKit.Ink);
        resultBody.lineSpacing = 10f;
        Choice(resultPanel, "Retry", -232, mobile ? -156 : -168, MobileControlHints.Pick("R 重試救餐", "重試救餐"), Retry, secondary: true);
        continueButton = Choice(resultPanel, "Continue", 232, mobile ? -156 : -168, MobileControlHints.Pick("Enter 進入校園", "進入校園"), Continue, secondary: false);
        Words(resultPanel, "Footnote", 0, mobile ? -258 : -254, 1004, 42, 21, "確認後才計算灑掉的份數 重試不扣餐點", UiKit.InkSoft);
    }

    RectTransform FoodIcon(Transform parent, int kind, string name, Color colour)
    {
        var icon = Box(parent, name, 0, 50, 96, 78);
        if (kind == 1)
        {
            UiKit.Slice(Box(icon, "Cup", 0, 0, 44, 62, colour).GetComponent<Image>(), 8f);
            UiKit.Slice(Box(icon, "Lid", 0, 34, 56, 10, UiKit.Asphalt).GetComponent<Image>(), 4f);
            UiKit.Slice(Box(icon, "Straw", 9, 54, 7, 34, UiKit.Orange).GetComponent<Image>(), 3f);
            Box(icon, "CupLabel", 0, 0, 44, 18, UiKit.Paper);
        }
        else
        {
            float w = kind == 0 ? 87 : 76, h = kind == 0 ? 46 : 54;
            UiKit.Slice(Box(icon, "Container", 0, 0, w, h, colour).GetComponent<Image>(), kind == 0 ? 10f : 14f);
            UiKit.Slice(Box(icon, "Lid", 0, 29, kind == 0 ? 96 : 86, 12, UiKit.Asphalt).GetComponent<Image>(), 5f);
            UiKit.Slice(Box(icon, "Strap", 0, 5, 14, 54, UiKit.Paper).GetComponent<Image>(), 3f);
        }
        Words(icon, "Name", 0, -88, 130, 28, 22, name, UiKit.Ink);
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
        resultScrim.gameObject.SetActive(result);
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
                resultTitle.color = BrakeFailed ? UiKit.Red : UiKit.Ink;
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
            brakeFill.rectTransform.sizeDelta = new Vector2(720 * BrakeAmount, BrakeBarHeight);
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
            balanceTime.color = second <= 3 ? UiKit.Red : UiKit.OrangeInk;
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
