using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>One overlay per ride. Free rides create only the speedometer. Menus use unscaled UI events while simulation is stopped.
/// Follows docs/ai-reference/ui-design.md via UiKit: asphalt panels while riding, paper slips while stopped.</summary>
public sealed class DeliveryHUD : MonoBehaviour
{
    const float GaugeKmh = 80f;   // the speedometer's arc: 0–80 km/h (60 is the bike's top speed without treasures)
    const string YellowTag = "#FFC91F";
    static readonly Vector2 Mid = new(.5f,.5f), TL = new(0,1), Top = new(.5f,1);
    static readonly string[] Stops = { "a咖牛排", "校門口", "活動中心", "資工館正門" };
    TMP_FontAsset font;
    internal TMP_FontAsset StoryFont => font;
    TMP_SpriteAsset emoji;   // 🛐⚡ (DeliveryEmojiBuilder), for the characters the font doesn't have
    Texture2D gradient;
    RectTransform overlay, ride, destinationPanel, meals, timePanel, modal, toast, gauge, protectBanner, handoffPrompt;
    CanvasGroup protectGroup, toastGroup;
    TMP_Text destination, finishDistance, clock, countdown, title, body, action, notice, damage, protectNotice, handoffLabel, empty;
    Button button, firedButton, firstButton, wonRideButton;
    RectTransform card, fired;
    GameObject timeUp, mealsShort;
    TMP_Text firedReason;
    Image dim, clockIcon, timerHazard;
    RawImage edges, protectEdges;
    AudioSource sfxSource;
    AudioClip shieldClip, bounceClip, dodgeClip;
    DeliveryRun run;
    readonly List<RectTransform> boxes = new();
    readonly List<Image> boxIcons = new();
    readonly List<EffectRow> effects = new();
    bool speedOnly;
    MotorcycleController bike;
    Image speedFill;
    TMP_Text speedText;
    float shownKmh;
    int speedValue = -1;

    // one row per treasure in effect, bottom left: gift, what it does, then a countdown ring with the seconds left
    // (timed effects) or what is waiting to be used (shield, bounce...)
    sealed class EffectRow
    {
        public RectTransform root;
        public GameObject gift, timer;
        public TMP_Text effect, status, seconds;
        public Image left;
        public int shown = -1;
        public bool boosting;

        // Rows are reused when a treasure expires, so restore the full layout for other items.
        public void SetCompact(bool compact)
        {
            root.sizeDelta = new Vector2(compact ? 124 : 400, 45);
            gift.SetActive(!compact);
            effect.rectTransform.anchoredPosition = new Vector2(compact ? 12 : 50, 0);
            effect.rectTransform.sizeDelta = new Vector2(compact ? 64 : 254, 42);
            effect.alignment = compact ? TextAlignmentOptions.Center : TextAlignmentOptions.Left;
            effect.fontSize = compact ? 24 : 19;
        }
    }
    readonly Queue<TreasureData> arrivals = new();
    // null until the first Transition: the run starts at Order (the enum's default), so a plain DeliveryPhase would
    // look already shown and the order card would never be filled in
    DeliveryPhase? phase;
    int lastMeals = -1, second = -1, lastFrame = -1;
    int lastDistanceKind = -1, lastDistanceMetres = -1;
    bool lastHandoffShown;
    string lastCountdownText;
    float toastLeft, hitLeft, protectLeft, protectFlash;
    RectTransform grace;
    UnityEngine.UI.Image graceRing;
    TMP_Text graceTime;
    int graceTenths = -1;
    bool refresh = true;

    static RectTransform Rect(Transform parent, string name, Vector2 anchor, float x, float y, float w, float h)
    {
        var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        r.gameObject.layer = 5;
        r.SetParent(parent, false);
        r.anchorMax = r.anchorMin = anchor;
        r.sizeDelta = new Vector2(w,h);
        r.anchoredPosition = new Vector2(x,y);
        return r;
    }

    static RectTransform Full(Transform parent, string name)
    {
        var r = Rect(parent,name,Mid,0,0,0,0);
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        return r;
    }

    static Image Paint(RectTransform r, Color color)
    {
        var image = r.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    static RectTransform Tile(Transform parent, string name, Vector2 anchor, float x, float y, float w, float h,
        Color color, float radius = 14f)
    {
        var rect = Rect(parent, name, anchor, x, y, w, h);
        UiKit.Slice(Paint(rect, color), radius);
        return rect;
    }

    TMP_Text Label(Transform parent, string name, Vector2 anchor, float x, float y, float width, float height,
        float size, Color color, string text = "", TextAlignmentOptions alignment = TextAlignmentOptions.Center)
    {
        var t = Rect(parent,name,anchor,x,y,width,height).gameObject.AddComponent<TextMeshProUGUI>();
        t.font = font;
        t.spriteAsset = emoji;
        t.fontSize = size;
        t.alignment = alignment;
        t.color = color;
        t.raycastTarget = false;
        t.text = text;
        return t;
    }

    // a ring filled part of the way round: origin 0 = from the bottom, 2 = from the top; clockwise
    static Image Ring(Transform parent, string name, float size, Sprite sprite, Color color, float amount, float angle, int origin)
    {
        var r = Rect(parent,name,Mid,0,0,size,size);
        r.localRotation = Quaternion.Euler(0,0,angle);
        var image = Paint(r,color);
        image.sprite = sprite;
        image.type = Image.Type.Filled;
        image.fillMethod = Image.FillMethod.Radial360;
        image.fillOrigin = origin;
        image.fillClockwise = true;
        image.fillAmount = amount;
        return image;
    }

    static Vector2 RowAnchor => MobilePlatform.Active ? new Vector2(0, .38f) : Vector2.zero;
    static float RowY(int index) => MobilePlatform.Active ? 22 + index * 44 : 50 + index * 50;

    void Awake()
    {
        speedOnly = GameMode.IsFree;
        int atlasSize = speedOnly ? 512 : 2048;
        font = TMP_FontAsset.CreateFontAsset(Resources.Load<Font>("DeliveryTC"), 54, 6,
            UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, atlasSize, atlasSize);
        overlay = Full(transform, speedOnly ? "FreeRide" : "Delivery");
        var canvas = overlay.gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30;
        var scaler = overlay.gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600,900);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        ride = Full(overlay,"Ride");
        BuildSpeedometer();
        if (speedOnly) return;

        emoji = Resources.Load<TMP_SpriteAsset>("DeliveryEmoji");
        overlay.gameObject.AddComponent<GraphicRaycaster>();
        BuildRide();
        BuildMenu();
        MenuInput.EnsureEventSystem();
        TreasureInventory.Added += Added;
        TreasureInventory.Changed += Refresh;
    }

    void Start()
    {
        var old = FindAnyObjectByType<MotorcycleHUD>();
        if (old && old.transform.Find("Speedometer") is Transform dial) dial.gameObject.SetActive(false);
    }

    void OnDestroy()
    {
        if (!speedOnly)
        {
            TreasureInventory.Added -= Added;
            TreasureInventory.Changed -= Refresh;
        }
        if (run)
        {
            run.Damaged -= OnDamage;
            run.Protected -= OnProtected;
        }
        if (gradient) Destroy(gradient);
        foreach (var clip in new[] { shieldClip, bounceClip, dodgeClip }) if (clip) Destroy(clip);
        if (font) { Destroy(font.material); Destroy(font.atlasTexture); Destroy(font); }
    }

    void Refresh() => refresh = true;
    void Added(TreasureData item, TreasureSource from)
    {
        if (from == TreasureSource.Pickup) arrivals.Enqueue(item);
    }

    void BuildRide()
    {
        gradient = new Texture2D(128,128,TextureFormat.RGBA32,false) { wrapMode = TextureWrapMode.Clamp };
        for (int y=0;y<128;y++) for (int x=0;x<128;x++)
        {
            float d = Mathf.Max(Mathf.Abs(x-63.5f), Mathf.Abs(y-63.5f));
            gradient.SetPixel(x,y,new Color(1,1,1,Mathf.Pow(Mathf.InverseLerp(49,64,d),2)));
        }
        gradient.Apply(false,true);
        protectEdges = Full(ride,"ProtectionGlow").gameObject.AddComponent<RawImage>();
        protectEdges.texture = gradient;
        protectEdges.raycastTarget = false;
        protectEdges.enabled = false;
        edges = Full(ride,"Urgency").gameObject.AddComponent<RawImage>();
        edges.texture = gradient;
        edges.raycastTarget = false;
        var target = destinationPanel = Tile(overlay, "Stop", TL, 193, -70, 336, 92, UiKit.AsphaltPanel);
        UiKit.Picture(target, "Pin", UiKit.IconPin, UiKit.Orange, new Vector2(-134, 0), new Vector2(36, 36));
        var stopLabel = Label(target, "Label", Mid, 24, 29, 256, 20, 17, UiKit.OnDarkSoft, "目的地", TextAlignmentOptions.Left);
        stopLabel.textWrappingMode = TextWrappingModes.NoWrap;
        destination = Label(target, "Destination", Mid, 24, -10, 256, 34, 28, UiKit.OnDark, "", TextAlignmentOptions.Left);
        destination.textWrappingMode = TextWrappingModes.NoWrap;
        finishDistance = Label(target, "FinishDistance", Mid, 24, -27, 256, 26, 21, UiKit.Yellow, "", TextAlignmentOptions.Left);
        finishDistance.textWrappingMode = TextWrappingModes.NoWrap;
        finishDistance.gameObject.SetActive(false);

        meals = Tile(ride, "Lunchboxes", TL, 25, -124, 244, 56, UiKit.AsphaltPanel);
        meals.pivot = TL;
        empty = Label(meals, "Empty", TL, 122, -28, 212, 36, 22, UiKit.RedOnDark, "餐點已耗盡");
        empty.textWrappingMode = TextWrappingModes.NoWrap;

        timePanel = Tile(ride, "Timer", Top, 0, -66, 228, 84, UiKit.AsphaltPanel);
        clockIcon = UiKit.Picture(timePanel, "Clock", UiKit.IconClock, UiKit.OnDarkSoft, new Vector2(-80, 3), new Vector2(34, 34));
        clock = Label(timePanel, "Time", Mid, 22, 3, 156, 64, 52, UiKit.OnDark);
        clock.textWrappingMode = TextWrappingModes.NoWrap;
        timerHazard = UiKit.Picture(timePanel, "Hazard", UiKit.Hazard, UiKit.Yellow, Vector2.zero, Vector2.zero);
        timerHazard.type = Image.Type.Tiled;
        var hr = timerHazard.rectTransform;
        hr.anchorMin = Vector2.zero;
        hr.anchorMax = new Vector2(1, 0);
        hr.pivot = new Vector2(.5f, 0);
        hr.sizeDelta = new Vector2(-24, 8);
        hr.anchoredPosition = Vector2.zero;
        timerHazard.enabled = false;

        toast = Tile(ride, "Pickup", Top, 0, -177, 600, 114, UiKit.AsphaltPanel);
        toastGroup = toast.gameObject.AddComponent<CanvasGroup>();
        toastGroup.blocksRaycasts = false;
        var toastBadge = Tile(toast, "Gift", Mid, -256, 0, 48, 48, UiKit.AsphaltRaised, 10f);
        UiKit.Picture(toastBadge, "Icon", UiKit.IconGift, UiKit.Yellow, Vector2.zero, new Vector2(32, 32));
        notice = Label(toast, "Description", Mid, 34, 0, 496, 94, 21, UiKit.OnDark, "", TextAlignmentOptions.Left);
        notice.enableAutoSizing = true;
        notice.fontSizeMin = 17;
        notice.fontSizeMax = 21;
        toast.gameObject.SetActive(false);

        damage = Label(ride, "Damage", Mid, 0, 110, 430, 85, 44, UiKit.RedOnDark);
        damage.outlineWidth = .24f;
        damage.outlineColor = UiKit.Ink;
        damage.alpha = 0;

        protectBanner = Tile(ride, "Protection", Mid, 0, 126, 440, 66, UiKit.AsphaltPanel);
        protectGroup = protectBanner.gameObject.AddComponent<CanvasGroup>();
        protectGroup.alpha = 0;
        protectGroup.blocksRaycasts = false;
        UiKit.Picture(protectBanner, "Shield", UiKit.IconShield, UiKit.Yellow, new Vector2(-182, 0), new Vector2(30, 30));
        protectNotice = Label(protectBanner, "Text", Mid, 20, 1, 360, 54, 28, UiKit.Yellow);
        protectNotice.textWrappingMode = TextWrappingModes.NoWrap;
        protectBanner.gameObject.SetActive(false);

        handoffPrompt = Tile(ride, "HandoffPrompt", Mid, 0, MobilePlatform.Active ? -30 : -80, 320, 62, UiKit.AsphaltPanel);
        handoffLabel = Label(handoffPrompt, "Text", Mid, 0, 1, 296, 52, 28, UiKit.Yellow);
        handoffLabel.textWrappingMode = TextWrappingModes.NoWrap;
        handoffPrompt.gameObject.SetActive(false);

        BuildProtectionAudio();
        BuildHitGrace();
        countdown = Label(overlay, "Countdown", Mid, 0, 0, 700, 260, 150, UiKit.Yellow);
        countdown.outlineWidth = .22f;
        countdown.outlineColor = UiKit.Ink;
    }

    void BuildHitGrace()
    {
        grace = Tile(ride, "HitGrace", RowAnchor, 25, RowY(0) + (MobilePlatform.Active ? 4 : 5), 236, 55, UiKit.AsphaltPanel);
        grace.pivot = new Vector2(0, .5f);
        if (MobilePlatform.Active) grace.localScale = Vector3.one * .85f;
        var icon = Rect(grace, "Protection", new Vector2(0, .5f), 30, 0, 38, 38);
        Ring(icon, "Track", 38, UiKit.RingThick, UiKit.AsphaltRaised, 1, 0, 2);
        graceRing = Ring(icon, "Remaining", 38, UiKit.RingThick, UiKit.Yellow, 1, 0, 2);
        UiKit.Picture(icon, "Shield", UiKit.IconShield, UiKit.OnDark, Vector2.zero, new Vector2(18, 18));
        var titleLabel = Label(grace, "Title", new Vector2(0, .5f), 58, 0, 96, 42, 21, UiKit.OnDark, "碰撞無敵", TextAlignmentOptions.Left);
        titleLabel.rectTransform.pivot = new Vector2(0, .5f);
        titleLabel.textWrappingMode = TextWrappingModes.NoWrap;
        graceTime = Label(grace, "Seconds", new Vector2(1, .5f), -14, 0, 72, 42, 22, UiKit.Yellow, "", TextAlignmentOptions.Right);
        graceTime.rectTransform.pivot = new Vector2(1, .5f);
        graceTime.textWrappingMode = TextWrappingModes.NoWrap;
        grace.gameObject.SetActive(false);
    }

    void DrawHitGrace()
    {
        // Use the same scaled clock as damage rejection. Round up until protection ends.
        float left = run.HitGraceRemaining;
        if (left <= 0)
        {
            if (grace.gameObject.activeSelf) grace.gameObject.SetActive(false);
            return;
        }
        if (!grace.gameObject.activeSelf) grace.gameObject.SetActive(true);
        graceRing.fillAmount = left / DeliveryRules.HitGraceSeconds;
        int tenths = Mathf.CeilToInt(left * 10);
        if (tenths == graceTenths) return;
        graceTenths = tenths;
        graceTime.SetText("{0}.{1} 秒",(float)(tenths / 10),tenths % 10);
    }

    void BuildSpeedometer()
    {
        // speedometer, bottom right: asphalt dial, 270° arc from 7:30 round to 4:30 (0–80 km/h, ticks every 20),
        // orange normally, yellow while a treasure takes the bike past its normal 60 km/h
        gauge = Rect(ride, "Speedometer", new Vector2(1, 0), -124, 124, 200, 200);
        if (MobilePlatform.Active)
        {
            gauge.anchorMin = gauge.anchorMax = new Vector2(.5f, 0);
            gauge.anchoredPosition = new Vector2(0, 84);
            gauge.localScale = Vector3.one * .72f;
        }
        Paint(Rect(gauge, "Face", Mid, 0, 0, 200, 200), UiKit.AsphaltPanel).sprite = UiKit.Disc;
        Ring(gauge, "Track", 174, UiKit.Ring, UiKit.AsphaltRaised, .75f, -45, 0);
        speedFill = Ring(gauge, "Speed", 174, UiKit.Ring, UiKit.Orange, 0, -45, 0);
        for (int i = 0; i <= 4; i++)
        {
            float angle = 225 - 67.5f * i, rad = angle * Mathf.Deg2Rad;
            var tick = Rect(gauge, "Tick", Mid, Mathf.Cos(rad) * 64, Mathf.Sin(rad) * 64, 10, 3);
            tick.localRotation = Quaternion.Euler(0, 0, angle);
            Paint(tick, UiKit.OnDarkSoft);
        }
        speedText = Label(gauge, "Kmh", Mid, 0, 8, 150, 64, 56, UiKit.OnDark, "0");
        Label(gauge, "Unit", Mid, 0, -36, 120, 26, 18, UiKit.OnDarkSoft, "km/h");
    }

    // Delivery slip: paper card with torn bottom edge, title, dashed tear line, body and buttons. No eyebrow
    // (「中正外送 / 起點 > 終點」) since 2026/12/13: the user had it taken off every card.
    void BuildMenu()
    {
        modal = Full(overlay, "Intermission");
        dim = Paint(modal, UiKit.Scrim);
        dim.raycastTarget = true;
        card = MakeCard(modal, "Card", 760, TextAnchor.UpperLeft);
        title = Label(card, "Title", Mid, 0, 0, 0, 0, 54, UiKit.Ink, "", TextAlignmentOptions.Left);
        title.characterSpacing = 2;
        Fill(title.rectTransform);
        UiKit.DashLine(card, UiKit.Fade(UiKit.InkSoft, .45f));
        body = Label(card, "Body", Mid, 0, 0, 0, 0, 26, UiKit.Ink, "", TextAlignmentOptions.Left);
        body.lineSpacing = 12;
        Fill(body.rectTransform);
        Fixed(Rect(card, "Space", Mid, 0, 0, 0, 0), -1, 8);
        button = MainButton(card, out action);
        wonRideButton = RideButton(card);
        wonRideButton.gameObject.SetActive(false);
        BuildFired();
    }

    // The fired card: paper slip with top hazard strip, a sign of what went wrong (clock = out of time,
    // crossed meal = fewer than 6 meals), red title, dashed line, reason (only 配送超時 / 餐點太少) and two choices.
    void BuildFired()
    {
        fired = MakeCard(modal, "Fired", 640, TextAnchor.UpperCenter);
        var layout = fired.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(48, 48, 56, 40);
        layout.spacing = 16;

        var hazard = UiKit.Picture(fired, "Hazard", UiKit.Hazard, UiKit.Red, Vector2.zero, Vector2.zero);
        hazard.type = Image.Type.Tiled;
        var hr = hazard.rectTransform;
        hr.anchorMin = new Vector2(0, 1);
        hr.anchorMax = new Vector2(1, 1);
        hr.pivot = new Vector2(.5f, 1);
        hr.sizeDelta = new Vector2(-12, 16);
        hr.anchoredPosition = Vector2.zero;

        var sign = Rect(fired, "Sign", Mid, 0, 0, 116, 116);
        Fixed(sign, 116, 116);
        UiKit.Picture(sign, "Disc", UiKit.Disc, UiKit.Fade(UiKit.Red, .12f), Vector2.zero, new Vector2(116, 116));

        var clockGroup = Rect(sign, "TimeUp", Mid, 0, 0, 0, 0);
        timeUp = clockGroup.gameObject;
        UiKit.Picture(clockGroup, "Clock", UiKit.IconClock, UiKit.Red, Vector2.zero, new Vector2(72, 72));

        var mealsGroup = Rect(sign, "MealsShort", Mid, 0, 0, 0, 0);
        mealsShort = mealsGroup.gameObject;
        UiKit.Picture(mealsGroup, "Meal", UiKit.IconMeal, UiKit.Ink, Vector2.zero, new Vector2(76, 76));
        UiKit.Picture(mealsGroup, "Cross", UiKit.IconCross, UiKit.Red, new Vector2(34, -32), new Vector2(46, 46));

        var fire = Label(fired, "Title", Mid, 0, 0, 0, 0, 58, UiKit.Red, "You are fired!", TextAlignmentOptions.Center);
        fire.characterSpacing = 2;
        Fill(fire.rectTransform);
        UiKit.DashLine(fired, UiKit.Fade(UiKit.InkSoft, .45f));
        firedReason = Label(fired, "Reason", Mid, 0, 0, 0, 0, 32, UiKit.Ink, "", TextAlignmentOptions.Center);
        firedReason.characterSpacing = 2;
        Fill(firedReason.rectTransform);
        Fixed(Rect(fired, "Space", Mid, 0, 0, 0, 0), -1, 8);
        firedButton = MainButton(fired, out var label);
        label.text = "回遊戲大廳";
        label.alignment = TextAlignmentOptions.Center;
        RideButton(fired);
        fired.gameObject.SetActive(false);
    }

    RectTransform MakeCard(RectTransform parent, string name, float width, TextAnchor alignment)
    {
        var c = Tile(parent, name, Mid, 0, 0, width, 0, UiKit.Paper, 6f);
        UiKit.TornEdge(c, UiKit.Paper);
        var layout = c.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(48, 48, 48, 36);
        layout.spacing = 16;
        layout.childAlignment = alignment;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = layout.childForceExpandHeight = false;
        c.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        return c;
    }

    // Main action is Primary (orange); 隨便逛逛 is Secondary (shaded paper), both styled via UiKit.Dress.
    Button MainButton(RectTransform parent, out TMP_Text label, bool freeRide = false)
    {
        var cta = Rect(parent, freeRide ? "FreeRide" : "Continue", Mid, 0, 0, 0, 0);
        Fill(cta);
        Fixed(cta, -1, MobilePlatform.Active ? 120 : 72);
        var image = Paint(cta, Color.white);
        var b = cta.gameObject.AddComponent<Button>();
        b.onClick.AddListener(freeRide ? ContinueRiding : Advance);
        var content = Full(cta, "Content");
        content.offsetMin = new Vector2(28, 0);
        content.offsetMax = new Vector2(-28, 0);
        label = Label(content, "Action", Mid, 0, 0, 0, 0, 30, UiKit.Ink, "", TextAlignmentOptions.Left);
        label.characterSpacing = 2;
        var a = label.rectTransform;
        a.anchorMin = Vector2.zero;
        a.anchorMax = Vector2.one;
        a.sizeDelta = Vector2.zero;
        UiKit.Dress(b, image, freeRide ? UiKit.ButtonLook.Secondary : UiKit.ButtonLook.Primary,
            new[] { label }, content);
        return b;
    }

    Button RideButton(RectTransform parent)
    {
        var rideButton = MainButton(parent,out var label,true);
        label.text = "隨便逛逛";
        if (parent == fired) label.alignment = TextAlignmentOptions.Center;
        return rideButton;
    }

    // widen to the card's inner width
    static void Fill(RectTransform r) => Element(r).flexibleWidth = 1;

    static LayoutElement Element(RectTransform r) =>
        r.TryGetComponent<LayoutElement>(out var e) ? e : r.gameObject.AddComponent<LayoutElement>();

    // fixed size in the card's layout (< 0 = left to the layout)
    static void Fixed(RectTransform r, float width, float height)
    {
        var e = Element(r);
        if (width >= 0) e.minWidth = e.preferredWidth = width;
        if (height >= 0) e.minHeight = e.preferredHeight = height;
    }

    void Advance()
    {
        if (!run || PauseMenu.IsPaused || lastFrame == Time.frameCount || !modal.gameObject.activeSelf) return;
        lastFrame = Time.frameCount;
        if (phase is DeliveryPhase.Failed or DeliveryPhase.Won) BackToTitle();
        else run.Advance();
    }

    void ContinueRiding()
    {
        if (!run || PauseMenu.IsPaused || lastFrame == Time.frameCount ||
            run.Phase is not (DeliveryPhase.Won or DeliveryPhase.Failed)) return;
        lastFrame = Time.frameCount;
        FreeRide.ContinueFrom(run.GetComponent<Rigidbody>());
    }

    // 回遊戲大廳 uses the same path as the pause menu.
    static void BackToTitle()
    {
        var pause = FindAnyObjectByType<PauseMenu>();
        if (pause) pause.BackToTitle();
        else SceneManager.LoadScene("MainMenu");
    }

    void Transition()
    {
        var current = run.Phase;
        phase = current;
        int stage = run.Stage;
        bool playing = run.Running || run.WalkingToHandoff, starting = current == DeliveryPhase.Countdown;
        bool pickup = current == DeliveryPhase.PickupRide;
        ride.gameObject.SetActive(playing || pickup);
        timePanel.gameObject.SetActive(run.Running);
        gauge.gameObject.SetActive(!run.WalkingToHandoff);
        handoffPrompt.gameObject.SetActive(false);
        edges.enabled = false;
        timerHazard.enabled = false;
        countdown.gameObject.SetActive(starting);
        bool gate = current == DeliveryPhase.GateIntro || run.UsesStoryScreen;
        modal.gameObject.SetActive(!playing && !starting && !gate);
        hitLeft = toastLeft = protectLeft = protectFlash = 0;
        arrivals.Clear();
        second = -1;
        refresh = true;
        destinationPanel.gameObject.SetActive(pickup || playing || starting);
        destination.text = pickup ? Stops[0] : stage == 3 && !run.WalkingToHandoff ? "資工館小門" : Stops[stage];
        bool showFinishDistance = pickup || playing || starting;
        destination.rectTransform.anchoredPosition = new Vector2(24, showFinishDistance ? 3 : -10);
        finishDistance.gameObject.SetActive(showFinishDistance);
        if (playing || starting || gate) return;
        bool fail = current == DeliveryPhase.Failed;
        card.gameObject.SetActive(!fail);
        fired.gameObject.SetActive(fail);
        dim.color = UiKit.Scrim;
        wonRideButton.gameObject.SetActive(current == DeliveryPhase.Won);
        firstButton = fail ? firedButton : button;
        bool shortOfMeals = run.Failure == DeliveryFailure.MealsShort;
        timeUp.SetActive(fail && !shortOfMeals);
        mealsShort.SetActive(fail && shortOfMeals);
        title.color = UiKit.Ink;
        switch (current)
        {
            case DeliveryPhase.Order:
                title.text = "a咖牛排  >  資工館";
                body.text = "新訂單：香煎豬排套餐\n顧客備註：請依導航準時送達，勿無故停留\n<color=" + UiKit.OrangeInkTag +
                    ">從萊爾富出發，騎到 a咖 門口停車，步行進店取餐。</color>";
                action.text = "接受訂單";
                break;
            case DeliveryPhase.Tutorial:
                title.text = "準備上路";
                body.text = MobileControlHints.Pick("W / S   加速與煞車      A / D   轉向\n滑鼠轉頭      C 回正      空白鍵 喇叭      Esc 暫停\n閃避人車，撿起禮物盒，騎進光圈即可抵達。", "左手搖桿轉向，右手按住油門或煞車。\n滑動畫面轉頭，停車後按住煞車倒退。\n閃避人車，撿起禮物盒，騎進光圈即可抵達。");
                action.text = "出發";
                break;
            case DeliveryPhase.Cleared:
                title.text = "抵達" + Stops[stage];
                var reward = run.Reward;
                body.text = $"用時 {run.Duration-run.Remaining:0.0} 秒     剩餘 {PlayerStats.Deliveries} 份" +
                    (reward ? $"\n<color={UiKit.OrangeInkTag}>過關獎勵   {reward.displayName}</color>\n{reward.description}" : "");
                action.text = stage == 1 ? "進入校園" : "繼續前進";
                break;
            case DeliveryPhase.Won:
                title.text = "外送完成！";
                body.text = $"已將 <color={UiKit.OrangeInkTag}>{PlayerStats.Deliveries} 份</color> 餐點送達資工館。\n辛苦了，準時送達！";
                action.text = "回遊戲大廳";
                break;
            case DeliveryPhase.Failed:
                firedReason.text = shortOfMeals ? "餐點太少" : "配送超時";
                break;
            case DeliveryPhase.Countdown:
            case DeliveryPhase.Playing:
                break;   // no card (returned above)
        }
        MenuInput.SelectFirst(firstButton);
    }

    public static void Gift(RectTransform parent)
    {
        var icon = UiKit.Picture(parent, "Icon", UiKit.IconGift, UiKit.Yellow, Vector2.zero, Vector2.zero);
        icon.preserveAspect = true;
        var rt = icon.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(5, 5);
        rt.offsetMax = new Vector2(-5, -5);
    }

    void DrawMeals(int count)
    {
        lastMeals = count;
        empty.gameObject.SetActive(count == 0);
        int rows = Mathf.Max(1, (count + 4) / 5);
        meals.sizeDelta = new Vector2(244, 56 + (rows - 1) * 40);
        while (boxes.Count < count)
        {
            int i = boxes.Count;
            var box = Rect(meals, "Lunch", TL, 34 + i % 5 * 44, -(28 + i / 5 * 40), 36, 36);
            var icon = Paint(box, UiKit.Orange);
            icon.sprite = UiKit.IconMeal;
            icon.preserveAspect = true;
            boxes.Add(box);
            boxIcons.Add(icon);
        }
        bool low = count < DeliveryRules.MinMealsOnArrival;
        for (int i = 0; i < boxes.Count; i++)
        {
            bool active = i < count;
            boxes[i].gameObject.SetActive(active);
            if (!active) continue;
            boxIcons[i].color = low ? UiKit.RedOnDark : i >= PlayerStats.BaseMaxDeliveries ? UiKit.Yellow : UiKit.Orange;
        }
    }

    EffectRow AddEffectRow(int index)
    {
        // On mobile, anchor above the left joystick (38% screen height) so 4:3, 16:9 and 19.5:9 stay clear of both joystick and speedometer.
        var row = Tile(ride, "Effect", RowAnchor, 25, RowY(index), 400, 45, UiKit.AsphaltPanel);
        if (MobilePlatform.Active) row.localScale = Vector3.one * .85f;
        row.pivot = new Vector2(0, .5f);
        var gift = Tile(row, "Gift", new Vector2(0, .5f), 24, 0, 34, 34, UiKit.AsphaltRaised, 8f);
        Gift(gift);
        var e = new EffectRow { root = row, gift = gift.gameObject };
        e.effect = Label(row, "Effect", new Vector2(0, .5f), 50, 0, 254, 42, 19, UiKit.OnDark, "", TextAlignmentOptions.Left);
        e.effect.rectTransform.pivot = new Vector2(0, .5f);
        e.status = Label(row, "Status", new Vector2(1, .5f), -14, 0, 120, 42, 18, UiKit.Yellow, "", TextAlignmentOptions.Right);
        e.status.rectTransform.pivot = new Vector2(1, .5f);
        var timer = Rect(row, "Timer", new Vector2(1, .5f), -24, 0, 38, 38);
        e.timer = timer.gameObject;
        Ring(timer, "Track", 38, UiKit.RingThick, UiKit.AsphaltRaised, 1, 0, 2);
        e.left = Ring(timer, "Left", 38, UiKit.RingThick, UiKit.Yellow, 1, 0, 2);
        e.seconds = Label(timer, "Seconds", Mid, 0, 0, 38, 32, 17, UiKit.OnDark);
        return e;
    }

    // what each treasure's row says (team wording 2026/12/13); instant ones (only 外送 +N) have no row
    static string EffectText(OwnedTreasure item) => item.Data.id switch
    {
        "L1_S_PeaceCharm" => item.InvincibleLeft>0 ? "無敵" : "免傷",
        "L1_A_SpeedCamFilm" => "移動速度 +20%",
        "L1_B_IcedAmericano" => "移動速度 +10%",
        "L1_B_TaroBalls" => "撞開",
        "L1_C_FoggyMirror" => "移動速度 +5%",
        "L1_C_Raincoat" => "閃避率 +5%",
        "L1_C_CrossingGate" => "彈開 40%",
        "L2_S_Phone" => "無敵",
        "L2_A_PepTalk" => item.BoostLeft>0 ? "移動速度 +30%" : "移動速度 +20%",
        "L2_A_StrawberryMilk" => "前方行人減速 50%",
        "L2_A_PopcornChicken" => "酥脆護盾",
        "L2_B_FreeSeat" => "碰撞體積 -15%",
        "L2_B_ChickenRice" => "移動速度 -15%",
        "L2_C_SoupDumplings" => "速度 +5%   加速度 +10%",
        "L2_C_KimchiStew" => "轉向 +10%   閃避率 +5%",
        _ => item.Data.displayName
    };

    // what is waiting to be used, at the right end of a row without a countdown: 平安符 0/1, 芋圓 hits so far / the
    // hit that always bounces (0/5), nothing for a shield (酥脆護盾 says it), else 待命
    static string WaitingText(OwnedTreasure item)
    {
        if (item.GuardReady) return "0/1";
        if (item.BounceReady)
        {
            var e = item.Data.effect;
            int sure = e.obstacleBounceStep > 0 ? Mathf.CeilToInt((100-e.obstacleBounce)/e.obstacleBounceStep)+1 : 0;
            return sure > 0 ? $"{item.Misses}/{sure}" : "待命";
        }
        return item.Shields>0 ? "" : "待命";
    }

    // the countdown a row shows: the guard's invincibility, a咖's 2 s rage, or the treasure's own time
    static bool Countdown(OwnedTreasure item, out float left, out float full)
    {
        var e = item.Data.effect;
        if (item.InvincibleLeft>0) { left = item.InvincibleLeft; full = e.invincibleTime; return true; }
        if (item.BoostLeft>0) { left = item.BoostLeft; full = e.boostTime; return true; }
        left = item.TimeLeft;
        full = Mathf.Max(e.duration, item.TimeLeft);
        return item.Timed;
    }

    void DrawEffects()
    {
        var owned = TreasureInventory.Owned;
        grace.anchoredPosition = new Vector2(25, RowY(owned.Count) + (MobilePlatform.Active ? 4 : 5));
        while (effects.Count < owned.Count) effects.Add(AddEffectRow(effects.Count));
        for (int i=0;i<effects.Count;i++)
        {
            var row = effects[i];
            row.root.gameObject.SetActive(i<owned.Count);
            if (i>=owned.Count) continue;
            var item = owned[i];
            row.SetCompact(item.Data.id == "L3_S_ReportCard");
            bool timed = Countdown(item,out _,out _);
            row.timer.SetActive(timed);
            row.shown = -1;
            row.boosting = item.BoostLeft>0;
            row.effect.text = EffectText(item);
            row.status.text = timed ? "" : WaitingText(item);
        }
        refresh = false;
    }

    // every frame: the rings run down smoothly, the seconds change once a second
    void DrawTimers()
    {
        var owned = TreasureInventory.Owned;
        for (int i=0;i<effects.Count && i<owned.Count;i++)
        {
            var row = effects[i];
            var item = owned[i];
            if (row.boosting != item.BoostLeft>0) refresh = true;   // a咖's rage began or ended
            if (!row.timer.activeSelf || !Countdown(item,out float left,out float full)) continue;
            row.left.fillAmount = full>0 ? Mathf.Clamp01(left/full) : 1;
            int seconds = Mathf.CeilToInt(left);
            if (seconds == row.shown) continue;
            row.shown = seconds;
            row.seconds.SetText("{0}", seconds);
        }
    }

    void DrawSpeed()
    {
        if (!bike) bike = FindAnyObjectByType<MotorcycleController>();
        if (!bike) return;
        float kmh = Mathf.Abs(bike.SpeedKmh);
        shownKmh = Mathf.Lerp(shownKmh, kmh, Mathf.Min(1, Time.unscaledDeltaTime*12));
        speedFill.fillAmount = .75f*Mathf.Clamp01(shownKmh/GaugeKmh);
        speedFill.color = kmh > 61 ? UiKit.Yellow : UiKit.Orange;
        int value = Mathf.RoundToInt(kmh);
        if (value == speedValue) return;
        speedValue = value;
        speedText.SetText("{0}", value);
    }

    void BuildProtectionAudio()
    {
        sfxSource = gameObject.AddComponent<AudioSource>();
        sfxSource.playOnAwake = false;
        const int rate = 22050;

        // Rising triad chime for shield / charm / invincibility protection
        var chime = new float[(int)(rate * .36f)];
        for (int i = 0; i < chime.Length; i++)
        {
            float t = i / (float)rate;
            float env = Mathf.Clamp01(t * 90f) * Mathf.Exp(-t * 6.5f);
            float n1 = Mathf.Sin(2f * Mathf.PI * 523.25f * t);
            float n2 = t > .045f ? Mathf.Sin(2f * Mathf.PI * 659.25f * (t - .045f)) * Mathf.Clamp01((t - .045f) * 80f) : 0f;
            float n3 = t > .09f ? Mathf.Sin(2f * Mathf.PI * 783.99f * (t - .09f)) * Mathf.Clamp01((t - .09f) * 80f) : 0f;
            chime[i] = env * .11f * (n1 + n2 * .9f + n3 * .95f);
        }
        shieldClip = AudioClip.Create("TreasureShield", chime.Length, 1, rate, false);
        shieldClip.SetData(chime, 0);

        // Elastic upward sweep for bounce-away protection
        var bounce = new float[(int)(rate * .22f)];
        float phase = 0f;
        for (int i = 0; i < bounce.Length; i++)
        {
            float t = i / (float)rate;
            float u = t / .22f;
            float freq = Mathf.Lerp(260f, 740f, u * u);
            phase += 2f * Mathf.PI * freq / rate;
            float env = Mathf.Clamp01(t * 140f) * (1f - u) * (1f - u);
            bounce[i] = env * .22f * Mathf.Sin(phase);
        }
        bounceClip = AudioClip.Create("TreasureBounce", bounce.Length, 1, rate, false);
        bounceClip.SetData(bounce, 0);

        // Light airy whoosh-ping for dodge and e-bike pass-through
        var dodge = new float[(int)(rate * .16f)];
        phase = 0f;
        for (int i = 0; i < dodge.Length; i++)
        {
            float t = i / (float)rate;
            float u = t / .16f;
            float freq = Mathf.Lerp(740f, 1140f, u);
            phase += 2f * Mathf.PI * freq / rate;
            float env = Mathf.Clamp01(t * 120f) * Mathf.Exp(-t * 14f);
            dodge[i] = env * .16f * Mathf.Sin(phase);
        }
        dodgeClip = AudioClip.Create("TreasureDodge", dodge.Length, 1, rate, false);
        dodgeClip.SetData(dodge, 0);
    }

    void OnDamage(int amount)
    {
        protectLeft = 0;
        hitLeft = 1;
        damage.SetText("外送  -{0}", amount);
    }

    void OnProtected(HitResult result)
    {
        hitLeft = 0;
        protectLeft = 1.4f;
        protectFlash = .55f;
        protectNotice.text = result switch
        {
            HitResult.Guarded => "平安符發動！無敵 10 秒",
            HitResult.Shielded => "酥脆護盾擋下！",
            HitResult.Bounced => "成功彈開！",
            HitResult.Dodged => "閃避成功！",
            HitResult.PassedThrough => "電動車穿透！",
            HitResult.Invincible => "無敵免傷！",
            HitResult.Locked => "免傷護體！",
            _ => "免傷！"
        };
        if (!sfxSource) return;
        AudioClip clip = result switch
        {
            HitResult.Bounced => bounceClip,
            HitResult.Dodged or HitResult.PassedThrough => dodgeClip,
            _ => shieldClip
        };
        if (clip) sfxSource.PlayOneShot(clip, result == HitResult.Guarded ? .95f : .75f);
    }

    void LateUpdate()
    {
        if (speedOnly)
        {
            if (!PauseMenu.IsPaused) DrawSpeed();
            return;
        }
        if (!run)
        {
            run = DeliveryRun.Instance;
            if (!run) return;
            run.Damaged += OnDamage;
            run.Protected += OnProtected;
        }
        if (phase != run.Phase) Transition();
        if (PauseMenu.IsPaused) return;
        if (finishDistance.isActiveAndEnabled)
        {
            Transform walking = run.WalkingView;
            Vector3 offset = DeliveryRoute.PointsFor(run.Phase)[^1] - (walking ? walking.position : run.transform.position);
            offset.y = 0;
            int kind = run.CanHandOff ? 0
                : run.AtFinalParking && !run.CanParkAtCsie ? 1
                : run.WalkingToHandoff ? 2
                : run.RidingToStory ? 3
                : run.Stage == 3 ? 4 : 5;
            int metres = kind >= 2 ? Mathf.RoundToInt(offset.magnitude) : -1;
            if (kind != lastDistanceKind || metres != lastDistanceMetres)
            {
                lastDistanceKind = kind;
                lastDistanceMetres = metres;
                switch (kind)
                {
                    case 0: finishDistance.SetText(MobileControlHints.Pick("按 E / A 交餐", "點選互動交餐")); break;
                    case 1: finishDistance.SetText("靠邊煞停"); break;
                    case 2: finishDistance.SetText("步行  {0} m", metres); break;
                    case 3: finishDistance.SetText("先取餐  {0} m", metres); break;
                    case 4: finishDistance.SetText("停車格  {0} m", metres); break;
                    default: finishDistance.SetText("距終點  {0} m", metres); break;
                }
            }
        }
        bool showHandoff = run.CanHandOff;
        if (handoffPrompt.gameObject.activeSelf != showHandoff) handoffPrompt.gameObject.SetActive(showHandoff);
        if (showHandoff && !lastHandoffShown)
            handoffLabel.SetText(MobileControlHints.Pick("按 E 交餐", "點選互動交餐"));
        lastHandoffShown = showHandoff;
        if (phase == DeliveryPhase.GateIntro || (run.UsesStoryScreen && !run.RidingToStory)) return;
        if (modal.gameObject.activeSelf)
        {
            MenuInput.KeepSelection(firstButton);
            // The EventSystem submits the selected button. Only use the default when nothing is selected.
            if (EventSystem.current?.currentSelectedGameObject == null &&
                (Keyboard.current?.enterKey.wasPressedThisFrame == true ||
                 Gamepad.current?.buttonSouth.wasPressedThisFrame == true)) Advance();
            return;
        }
        if (phase == DeliveryPhase.Countdown)
        {
            string cd = run.CountdownText;
            if (cd != lastCountdownText) { lastCountdownText = cd; countdown.SetText(cd); }
            return;
        }
        if (timePanel.gameObject.activeSelf)
        {
            int now = Mathf.CeilToInt(run.Remaining);
            if (second != now)
            {
                second = now;
                bool urgent = now <= 10;
                clock.SetText("{0:00}:{1:00}", (float)(now / 60), (float)(now % 60));
                clock.color = urgent ? UiKit.RedOnDark : UiKit.OnDark;
                clockIcon.color = urgent ? UiKit.RedOnDark : UiKit.OnDarkSoft;
                timerHazard.enabled = urgent;
                refresh = true;
            }
            edges.enabled = now <= 10;
            if (edges.enabled) edges.color = new Color(UiKit.Red.r, UiKit.Red.g, UiKit.Red.b, .49f + .27f * Mathf.Sin(Time.time * 7));
        }
        bool auraActive = PlayerStats.Invincible || PlayerStats.Has(TreasureAbility.LockHealth);
        protectFlash = Mathf.Max(0, protectFlash - Time.deltaTime);
        float protectAlpha = Mathf.Max(
            protectFlash > 0 ? Mathf.Clamp01(protectFlash / .55f) * .82f : 0f,
            auraActive ? .26f + .16f * Mathf.Sin(Time.time * 6f) : 0f);
        protectEdges.enabled = protectAlpha > .01f;
        if (protectEdges.enabled) protectEdges.color = new Color(UiKit.Yellow.r, UiKit.Yellow.g, UiKit.Yellow.b, protectAlpha);
        int count = PlayerStats.Deliveries;
        if (count != lastMeals) DrawMeals(count);
        meals.anchoredPosition = new Vector2(25 + (count < DeliveryRules.MinMealsOnArrival ? 4 * Mathf.Sin(Time.time * 30) : 0), -124);
        if (refresh) DrawEffects();
        DrawTimers();
        DrawHitGrace();
        if (!run.WalkingToHandoff) DrawSpeed();
        hitLeft -= Time.deltaTime;
        damage.alpha = Mathf.Clamp01(hitLeft * 3);
        protectLeft -= Time.deltaTime;
        float protectFade = Mathf.Clamp01(protectLeft * 2.5f);
        protectBanner.gameObject.SetActive(protectFade > 0);
        if (protectFade > 0)
        {
            protectGroup.alpha = protectFade;
            float age = 1.4f - protectLeft;
            float pop = age < .16f ? Mathf.Lerp(1.16f, 1f, age / .16f) : 1f;
            protectBanner.localScale = Vector3.one * pop;
            protectBanner.anchoredPosition = new Vector2(0, 126 + Mathf.Min(age, .4f) * 28f);
        }
        toastLeft -= Time.deltaTime;
        if (toastLeft <= 0 && arrivals.Count > 0)
        {
            var t = arrivals.Dequeue();
            notice.text = $"<color={YellowTag}>{t.displayName}</color>\n{t.description}";
            toastLeft = 3;
        }
        toast.gameObject.SetActive(toastLeft > 0);
        float toastAlpha = Mathf.Clamp01(toastLeft * 3);
        notice.alpha = toastAlpha;
        toastGroup.alpha = toastAlpha;
    }
}
