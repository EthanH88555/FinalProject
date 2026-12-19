using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>One overlay per ride. Free rides create only the speedometer. Menus use unscaled UI events while simulation is stopped.
/// Same look as the title screen and the pause menu (MainMenuBuilder): white rounded cards, deep green text, the red of
/// the CCU letters for accents, a red main button that turns green on hover (MenuButtonFx).</summary>
public sealed class DeliveryHUD : MonoBehaviour
{
    // the menus' palette (MainMenuBuilder)
    static readonly Color Red = new Color32(0xC4,0x52,0x3F,255), Green = new Color32(0x1E,0x3B,0x2A,255),
        Ink = new Color32(0x26,0x33,0x2B,255), Card = new Color(1,1,1,.94f), Dim = new Color32(0x0B,0x14,0x0F,153),
        FiredDim = new Color32(0x2B,0x0D,0x09,180),
        Gold = new Color32(255,199,73,255), Food = new Color32(255,113,66,255), White = Color.white,
        Grey = new Color32(0x5E,0x6B,0x63,255), Track = new Color32(0xDD,0xE8,0xE0,255);
    const float GaugeKmh = 80f;   // the speedometer's arc: 0–80 km/h (60 is the bike's top speed without treasures)
    const string Accent = "#C4523F";
    static readonly Vector2 Mid = new(.5f,.5f), TL = new(0,1), Top = new(.5f,1);
    static readonly string[] Stops = { "a咖牛排", "校門口", "活動中心", "資工館正門" };
    TMP_FontAsset font;
    internal TMP_FontAsset StoryFont => font;
    TMP_SpriteAsset emoji;   // 🛐⚡ (DeliveryEmojiBuilder), for the characters the font doesn't have
    Sprite round;
    Texture2D corners, gradient, discTexture, thinTexture, thickTexture;
    Sprite disc, thinRing, thickRing;
    RectTransform overlay, ride, destinationPanel, meals, timePanel, modal, toast, gauge, protectBanner, handoffPrompt;
    CanvasGroup protectGroup;
    TMP_Text destination, finishDistance, clock, countdown, title, body, action, notice, damage, protectNotice, handoffLabel, empty;
    Button button, firedButton, firstButton, wonRideButton;
    RectTransform card, fired;
    GameObject timeUp, mealsShort;
    TMP_Text firedReason;
    Image dim;
    RawImage edges, protectEdges;
    AudioSource sfxSource;
    AudioClip shieldClip, bounceClip, dodgeClip;
    DeliveryRun run;
    readonly List<RectTransform> boxes = new();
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
            root.sizeDelta = new Vector2(compact ? 124 : 414,45);
            gift.SetActive(!compact);
            effect.rectTransform.anchoredPosition = new Vector2(compact ? 37 : 193,0);
            effect.rectTransform.sizeDelta = new Vector2(compact ? 74 : 300,42);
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

    RectTransform Tile(Transform parent, string name, Vector2 anchor, float x, float y, float w, float h, Color color)
    {
        var rect = Rect(parent,name,anchor,x,y,w,h);
        var image = Paint(rect,color);
        image.sprite = round;
        image.type = Image.Type.Sliced;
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

    // anti-aliased white disc (thickness 0) or ring, in texture pixels
    static Sprite Circle(int size, float thickness, out Texture2D texture)
    {
        texture = new Texture2D(size,size,TextureFormat.RGBA32,false) { wrapMode = TextureWrapMode.Clamp };
        float c = (size-1)*.5f, outer = size*.5f-1, inner = thickness>0 ? outer-thickness : -1;
        var pixels = new Color32[size*size];
        for (int y=0;y<size;y++) for (int x=0;x<size;x++)
        {
            float d = Mathf.Sqrt((x-c)*(x-c)+(y-c)*(y-c));
            float a = Mathf.Clamp01(outer-d+.5f)*(inner<0 ? 1 : Mathf.Clamp01(d-inner+.5f));
            pixels[y*size+x] = new Color32(255,255,255,(byte)(a*255));
        }
        texture.SetPixels32(pixels);
        texture.Apply(false,true);
        return Sprite.Create(texture,new Rect(0,0,size,size),Mid,100);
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

    void Awake()
    {
        speedOnly = GameMode.IsFree;
        int atlasSize = speedOnly ? 512 : 2048;
        font = TMP_FontAsset.CreateFontAsset(Resources.Load<Font>("DeliveryTC"), 54, 6,
            UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, atlasSize, atlasSize);
        disc = Circle(256,0,out discTexture);
        thinRing = Circle(256,18,out thinTexture);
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
        // A single nine-slice for panels and the lunchbox silhouettes.
        corners = new Texture2D(32,32,TextureFormat.RGBA32,false) { wrapMode = TextureWrapMode.Clamp };
        for (int y=0;y<32;y++) for (int x=0;x<32;x++)
        {
            float dx = Mathf.Max(0, Mathf.Abs(x-15.5f)-2);
            float dy = Mathf.Max(0, Mathf.Abs(y-15.5f)-2);
            corners.SetPixel(x,y,new Color(1,1,1,Mathf.Clamp01(14-Mathf.Sqrt(dx*dx+dy*dy))));
        }
        corners.Apply(false,true);
        round = Sprite.Create(corners,new Rect(0,0,32,32),Mid,100,0,SpriteMeshType.FullRect,Vector4.one*15);
        thickRing = Circle(128,15,out thickTexture);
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
        Destroy(round);
        Destroy(corners);
        Destroy(gradient);
        foreach (var clip in new[] { shieldClip, bounceClip, dodgeClip }) if (clip) Destroy(clip);
        foreach (var sprite in new[] { disc, thinRing, thickRing }) Destroy(sprite);
        Destroy(discTexture);
        Destroy(thinTexture);
        Destroy(thickTexture);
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
        var target = destinationPanel = Tile(overlay,"Stop",TL,147,-53,242,58,Card);
        Label(target,"Label",Mid,-70,0,88,46,20,Red,"目的地");
        destination = Label(target,"Destination",Mid,38,0,146,46,27,Green);
        finishDistance = Label(target,"FinishDistance",Mid,38,-16,146,20,17,Green);
        finishDistance.gameObject.SetActive(false);
        meals = Rect(ride,"Lunchboxes",TL,49,-145,0,0);
        empty = Label(meals,"Empty",Mid,97,15,240,44,23,Red,"餐點已耗盡");
        timePanel = Tile(ride,"Timer",Top,0,-62,186,78,Card);
        clock = Label(timePanel,"Time",Mid,0,2,184,76,48,Green);
        toast = Tile(ride,"Pickup",Top,0,-175,620,114,Card);
        notice = Label(toast,"Description",Mid,0,0,586,104,21,Ink);
        notice.enableAutoSizing = true;
        notice.fontSizeMin = 16;
        notice.fontSizeMax = 21;
        damage = Label(ride,"Damage",Mid,0,110,430,85,42,Red);
        damage.outlineWidth = .22f;
        damage.outlineColor = White;
        protectBanner = Tile(ride,"Protection",Mid,0,126,440,66,new Color(Green.r,Green.g,Green.b,.92f));
        protectGroup = protectBanner.gameObject.AddComponent<CanvasGroup>();
        protectGroup.alpha = 0;
        protectGroup.blocksRaycasts = false;
        protectBanner.gameObject.SetActive(false);
        protectNotice = Label(protectBanner,"Text",Mid,0,1,416,58,31,Gold);
        handoffPrompt = Tile(ride,"HandoffPrompt",Mid,0,MobilePlatform.Active ? -30 : -80,320,62,new Color(Green.r,Green.g,Green.b,.92f));
        handoffLabel = Label(handoffPrompt,"Text",Mid,0,1,300,54,30,Gold);
        handoffPrompt.gameObject.SetActive(false);
        BuildProtectionAudio();
        BuildHitGrace();
        countdown = Label(overlay,"Countdown",Mid,0,0,700,260,150,Red);
        countdown.outlineWidth = .18f;
        countdown.outlineColor = White;
    }

    void BuildHitGrace()
    {
        grace = Tile(ride,"HitGrace",Vector2.zero,143,55,236,55,Green);
        var icon = Rect(grace,"Protection",Mid,-88,0,38,38);
        Ring(icon,"Track",38,thickRing,new Color(1,1,1,.2f),1,0,2);
        graceRing = Ring(icon,"Remaining",38,thickRing,Gold,1,0,2);
        Paint(Rect(icon,"Tick",Mid,-5,-2,9,3),White).rectTransform.localRotation = Quaternion.Euler(0,0,-45);
        Paint(Rect(icon,"Tick",Mid,3,0,15,3),White).rectTransform.localRotation = Quaternion.Euler(0,0,45);
        Label(grace,"Title",Mid,-14,0,100,42,22,White,"碰撞無敵");
        graceTime = Label(grace,"Seconds",Mid,68,0,74,42,23,Gold);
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
        // speedometer, bottom right: a white dial like the minimap's, the speed on a 270° arc from 7:30 round to
        // 4:30 (0–80 km/h, ticks every 20), red, gold while a treasure takes the bike past its normal 60 km/h
        gauge = Rect(ride,"Speedometer",new Vector2(1,0),-124,124,200,200);
        if (MobilePlatform.Active)
        {
            gauge.anchorMin = gauge.anchorMax = new Vector2(.5f,0);
            gauge.anchoredPosition = new Vector2(0,84);
            gauge.localScale = Vector3.one * .72f;
        }
        Paint(Rect(gauge,"Face",Mid,0,0,200,200),Card).sprite = disc;
        Ring(gauge,"Track",172,thinRing,Track,.75f,-45,0);
        speedFill = Ring(gauge,"Speed",172,thinRing,Red,0,-45,0);
        for (int i=0;i<=4;i++)
        {
            float angle = 225-67.5f*i, rad = angle*Mathf.Deg2Rad;
            var tick = Rect(gauge,"Tick",Mid,Mathf.Cos(rad)*64,Mathf.Sin(rad)*64,10,3);
            tick.localRotation = Quaternion.Euler(0,0,angle);
            Paint(tick,Grey);
        }
        speedText = Label(gauge,"Kmh",Mid,0,10,150,64,56,Green,"0");
        Label(gauge,"Unit",Mid,0,-36,120,26,18,Grey,"km/h");
    }

    // Laid out like the pause menu's card: title, red rule, text, then the main button across the card. No eyebrow
    // (「中正外送 / 起點 > 終點」) since 2026/12/13: the user had it taken off every card.
    void BuildMenu()
    {
        modal = Full(overlay,"Intermission");
        dim = Paint(modal,Dim);
        dim.raycastTarget = true;
        card = MakeCard(modal,"Card",760,TextAnchor.UpperLeft);
        title = Label(card,"Title",Mid,0,0,0,0,56,Green,"",TextAlignmentOptions.Left);
        title.characterSpacing = 2;
        Fill(title.rectTransform);
        Rule(card);
        body = Label(card,"Body",Mid,0,0,0,0,25,Ink,"",TextAlignmentOptions.Left);
        body.lineSpacing = 12;
        Fill(body.rectTransform);
        Fixed(Rect(card,"Space",Mid,0,0,0,0),-1,6);
        button = MainButton(card,out action);
        wonRideButton = RideButton(card);
        wonRideButton.gameObject.SetActive(false);
        BuildFired();
    }

    // The fired card: a sign of what went wrong (a clock = out of time, a crossed-out lunchbox = fewer than 6 meals),
    // the title and red rule, then the reason in a few words (2026/12/17, the user asked for only 配送超時 / 餐點太少)
    // and the two end-of-run choices.
    void BuildFired()
    {
        fired = MakeCard(modal,"Fired",560,TextAnchor.UpperCenter);
        var layout = fired.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(48,48,52,44);
        layout.spacing = 20;
        var sign = Rect(fired,"Sign",Mid,0,0,132,132);
        Fixed(sign,132,132);
        Paint(Rect(sign,"Disc",Mid,0,0,132,132),new Color(Red.r,Red.g,Red.b,.12f)).sprite = disc;

        var clock = Rect(sign,"TimeUp",Mid,0,0,0,0);
        timeUp = clock.gameObject;
        Ring(clock,"Face",80,thickRing,Red,1,0,2);
        Hand(clock,28,0);      // 12 o'clock
        Hand(clock,20,-90);    // 3 o'clock
        Paint(Rect(clock,"Pin",Mid,0,0,12,12),Red).sprite = disc;

        var meals = Rect(sign,"MealsShort",Mid,0,0,0,0);
        mealsShort = meals.gameObject;
        Lunchbox(meals,0,0,Food).localScale = Vector3.one*1.5f;
        Ring(meals,"No",96,thickRing,Red,1,0,2);
        var slash = Rect(meals,"Slash",Mid,0,0,9,90);
        slash.localRotation = Quaternion.Euler(0,0,45);
        Paint(slash,Red);

        var fire = Label(fired,"Title",Mid,0,0,0,0,66,Red,"You are fired!",TextAlignmentOptions.Center);
        fire.characterSpacing = 2;
        Fill(fire.rectTransform);
        Rule(fired);
        firedReason = Label(fired,"Reason",Mid,0,0,0,0,34,Green,"",TextAlignmentOptions.Center);
        firedReason.characterSpacing = 2;
        Fill(firedReason.rectTransform);
        Fixed(Rect(fired,"Space",Mid,0,0,0,0),-1,8);
        firedButton = MainButton(fired,out var label);
        label.text = "回遊戲大廳";
        label.alignment = TextAlignmentOptions.Center;
        RideButton(fired);
        fired.gameObject.SetActive(false);
    }

    RectTransform MakeCard(RectTransform parent, string name, float width, TextAnchor alignment)
    {
        var c = Tile(parent,name,Mid,0,0,width,0,new Color(1,1,1,.97f));
        c.GetComponent<Image>().pixelsPerUnitMultiplier = .6f;
        var layout = c.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(48,48,44,44);
        layout.spacing = 16;
        layout.childAlignment = alignment;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = layout.childForceExpandHeight = false;
        c.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        return c;
    }

    static void Rule(RectTransform card)
    {
        var rule = Rect(card,"Rule",Mid,0,0,96,7);
        Paint(rule,Red);
        Fixed(rule,96,7);
    }

    static void Hand(Transform clock, float length, float angle)
    {
        var hand = Rect(clock,"Hand",Mid,0,0,8,length);
        hand.pivot = new Vector2(.5f,.12f);
        hand.anchoredPosition = Vector2.zero;
        hand.localRotation = Quaternion.Euler(0,0,angle);
        Paint(hand,Red);
    }

    // the main button across the card: red, deep green with the red bar on hover / select (as in the menus)
    Button MainButton(RectTransform parent, out TMP_Text label, bool freeRide = false)
    {
        var cta = Tile(parent,freeRide ? "FreeRide" : "Continue",Mid,0,0,0,0,Red);
        Fill(cta);
        Fixed(cta,-1,MobilePlatform.Active ? 120 : 74);
        var image = cta.GetComponent<Image>();
        image.raycastTarget = true;
        var b = cta.gameObject.AddComponent<Button>();
        b.transition = Selectable.Transition.None;
        b.targetGraphic = image;
        b.onClick.AddListener(freeRide ? ContinueRiding : Advance);
        var accent = Rect(cta,"Accent",Vector2.zero,0,0,8,-16);
        accent.anchorMax = new Vector2(0,1);
        accent.pivot = new Vector2(0,.5f);
        Paint(accent,Red);
        var content = Full(cta,"Content");
        content.offsetMin = new Vector2(30,0);
        content.offsetMax = new Vector2(-20,0);
        label = Label(content,"Action",Mid,0,0,0,0,30,White,"",TextAlignmentOptions.Left);
        label.characterSpacing = 2;
        var a = label.rectTransform;
        a.anchorMin = Vector2.zero;
        a.anchorMax = Vector2.one;
        a.sizeDelta = Vector2.zero;
        cta.gameObject.AddComponent<MenuButtonFx>().Configure(image,new[] {label},accent,content,Red,White);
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
        destination.rectTransform.anchoredPosition = new Vector2(38,showFinishDistance ? 8 : 0);
        finishDistance.gameObject.SetActive(showFinishDistance);
        if (playing || starting || gate) return;
        bool fail = current == DeliveryPhase.Failed;
        card.gameObject.SetActive(!fail);
        fired.gameObject.SetActive(fail);
        dim.color = fail ? FiredDim : Dim;
        wonRideButton.gameObject.SetActive(current == DeliveryPhase.Won);
        firstButton = fail ? firedButton : button;
        bool shortOfMeals = run.Failure == DeliveryFailure.MealsShort;
        timeUp.SetActive(fail && !shortOfMeals);
        mealsShort.SetActive(fail && shortOfMeals);
        title.color = Green;
        switch (current)
        {
            case DeliveryPhase.Order:
                title.text = "a咖牛排  >  資工館";
                body.text = "新訂單：香煎豬排套餐\n顧客備註：請依導航準時送達，勿無故停留\n<color=" + Accent +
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
                    (reward ? $"\n<color={Accent}>過關獎勵   {reward.displayName}</color>\n{reward.description}" : "");
                action.text = stage == 1 ? "進入校園" : "繼續前進";
                break;
            case DeliveryPhase.Won:
                title.text = "外送完成！";
                body.text = $"已將 <color={Accent}>{PlayerStats.Deliveries} 份</color> 餐點送達資工館。\n辛苦了，準時送達！";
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
        Paint(Rect(parent,"Parcel",Mid,0,-2,16,12),Gold);
        Paint(Rect(parent,"Lid",Mid,0,4,20,4),Gold);
        Paint(Rect(parent,"Ribbon",Mid,0,0,4,17),White);
        for (int side=-1;side<=1;side+=2)
        {
            var bow = Rect(parent,"Bow",Mid,side*3,8,7,3);
            Paint(bow,White);
            bow.localRotation = Quaternion.Euler(0,0,side*32);
        }
    }

    RectTransform Lunchbox(Transform parent, float x, float y, Color shell)
    {
        var box = Tile(parent,"Lunch",Mid,x,y,43,34,Green);
        Tile(box,"Tray",Mid,0,-4,34,17,shell);
        Tile(box,"Handle",Mid,0,11,16,6,White);
        Tile(box,"Lid",Mid,0,5,38,7,White);
        Tile(box,"Clasp",Mid,0,-3,8,8,White);
        return box;
    }

    void DrawMeals(int count)
    {
        lastMeals = count;
        empty.gameObject.SetActive(count==0);
        while (boxes.Count < count)
        {
            int i = boxes.Count;
            boxes.Add(Lunchbox(meals,i%5*47,28-i/5*42,i>=PlayerStats.BaseMaxDeliveries ? Gold : Food));
        }
        for (int i=0;i<boxes.Count;i++) boxes[i].gameObject.SetActive(i<count);
    }

    EffectRow AddEffectRow(int index)
    {
        // On mobile, stack treasure rows between the lunchboxes and the left joystick so 4:3, 16:9 and 19.5:9 never touch the speedometer.
        var row = Tile(ride,"Effect",Vector2.zero,25,MobilePlatform.Active ? 340+index*44 : 50+index*50,414,45,Card);
        if (MobilePlatform.Active) row.localScale = Vector3.one * .85f;
        row.pivot = new Vector2(0,.5f);
        var gift = Tile(row,"Gift",Mid,-182,0,34,34,Green);
        Gift(gift);
        var e = new EffectRow { root = row, gift = gift.gameObject };
        e.effect = Label(row,"Effect",row.pivot,193,0,300,42,19,Ink,"",TextAlignmentOptions.Left);
        e.status = Label(row,"Status",Mid,124,0,140,42,18,Red,"",TextAlignmentOptions.Right);
        var timer = Rect(row,"Timer",new Vector2(1,.5f),-27,0,40,40);
        e.timer = timer.gameObject;
        Ring(timer,"Track",40,thickRing,Track,1,0,2);
        e.left = Ring(timer,"Left",40,thickRing,Red,1,0,2);
        e.seconds = Label(timer,"Seconds",Mid,0,0,40,32,17,Green);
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
        grace.anchoredPosition = new Vector2(143,MobilePlatform.Active ? 345 + owned.Count*44 : 55 + owned.Count*50);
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
        speedFill.color = kmh > 61 ? Gold : Red;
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
                clock.SetText("{0:00}:{1:00}", (float)(now / 60), (float)(now % 60));
                clock.color = now<=10 ? Red : Green;
                refresh = true;
            }
            edges.enabled = now<=10;
            if (edges.enabled) edges.color = new Color(Red.r,Red.g,Red.b,.49f+.27f*Mathf.Sin(Time.time*7));
        }
        bool auraActive = PlayerStats.Invincible || PlayerStats.Has(TreasureAbility.LockHealth);
        protectFlash = Mathf.Max(0, protectFlash - Time.deltaTime);
        float protectAlpha = Mathf.Max(
            protectFlash > 0 ? Mathf.Clamp01(protectFlash / .55f) * .82f : 0f,
            auraActive ? .26f + .16f * Mathf.Sin(Time.time * 6f) : 0f);
        protectEdges.enabled = protectAlpha > .01f;
        if (protectEdges.enabled) protectEdges.color = new Color(Gold.r,Gold.g,Gold.b,protectAlpha);
        int count = PlayerStats.Deliveries;
        if (count != lastMeals) DrawMeals(count);
        meals.anchoredPosition = new Vector2(49+(count<DeliveryRules.MinMealsOnArrival ? 4*Mathf.Sin(Time.time*30) : 0),-145);
        if (refresh) DrawEffects();
        DrawTimers();
        DrawHitGrace();
        if (!run.WalkingToHandoff) DrawSpeed();
        hitLeft -= Time.deltaTime;
        damage.alpha = Mathf.Clamp01(hitLeft*3);
        protectLeft -= Time.deltaTime;
        float protectFade = Mathf.Clamp01(protectLeft*2.5f);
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
        if (toastLeft<=0 && arrivals.Count>0)
        {
            var t = arrivals.Dequeue();
            notice.text = $"<color={Accent}>{t.displayName}</color>\n{t.description}";
            toastLeft = 3;
        }
        toast.gameObject.SetActive(toastLeft>0);
        notice.alpha = Mathf.Clamp01(toastLeft*3);
    }
}
