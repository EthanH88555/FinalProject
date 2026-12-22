using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class MobileControls : MonoBehaviour
{
    const int LookSortingOrder = -100;
    const int ControlsSortingOrder = 50;
    const float RefWidth = 1280f;
    const float RefHeight = 720f;

    const float CircleDiscInset = 0.026f;
    const float CircleDiscScale = 1f - 2f * CircleDiscInset;

    static readonly Color GlassFill = UiKit.Fade(UiKit.Asphalt, 0.55f);

    static readonly ButtonPalette SecondaryPalette = new(
        GlassFill,
        UiKit.Fade(UiKit.AsphaltRaised, 0.92f),
        UiKit.Fade(UiKit.OnDark, 0.28f),
        UiKit.Fade(UiKit.OnDark, 0.88f),
        UiKit.Fade(UiKit.OnDark, 0.92f),
        UiKit.OnDark,
        UiKit.OnDark);

    static readonly ButtonPalette ThrottlePalette = new(
        UiKit.Fade(UiKit.Orange, 0.86f),
        UiKit.OrangeHot,
        UiKit.Fade(UiKit.OrangeHot, 0.72f),
        UiKit.Fade(UiKit.OnDark, 0.92f),
        UiKit.Ink,
        UiKit.Ink,
        UiKit.Orange);

    static readonly ButtonPalette BrakePalette = new(
        GlassFill,
        UiKit.Red,
        UiKit.Fade(UiKit.RedOnDark, 0.88f),
        UiKit.Fade(UiKit.OnDark, 0.92f),
        UiKit.Fade(UiKit.OnDark, 0.95f),
        UiKit.OnDark,
        UiKit.RedOnDark);

    static readonly ButtonPalette InteractPalette = new(
        UiKit.Fade(UiKit.Yellow, 0.88f),
        Color.Lerp(UiKit.Yellow, UiKit.OnDark, 0.22f),
        UiKit.Yellow,
        UiKit.OnDark,
        UiKit.Ink,
        UiKit.Ink,
        UiKit.Yellow);

    static readonly ButtonPalette BigBrakePalette = new(
        UiKit.Fade(UiKit.Red, 0.85f),
        UiKit.RedOnDark,
        UiKit.Fade(UiKit.Yellow, 0.88f),
        UiKit.OnDark,
        UiKit.OnDark,
        UiKit.OnDark,
        UiKit.Yellow);

    readonly struct ButtonPalette
    {
        public readonly Color IdleFill;
        public readonly Color PressedFill;
        public readonly Color IdleBorder;
        public readonly Color PressedBorder;
        public readonly Color IdleContent;
        public readonly Color PressedContent;
        public readonly Color PulseAccent;

        public ButtonPalette(
            Color idleFill,
            Color pressedFill,
            Color idleBorder,
            Color pressedBorder,
            Color idleContent,
            Color pressedContent,
            Color pulseAccent)
        {
            IdleFill = idleFill;
            PressedFill = pressedFill;
            IdleBorder = idleBorder;
            PressedBorder = pressedBorder;
            IdleContent = idleContent;
            PressedContent = pressedContent;
            PulseAccent = pulseAccent;
        }
    }


    Canvas lookCanvas;
    Canvas controlsCanvas;
    CanvasScaler controlsScaler;
    RectTransform safeAreaRoot;
    GameObject lookHitObject;
    GameObject stickRootObject;
    GameObject rideClusterObject;
    GameObject interactObject;
    GameObject bigBrakeObject;
    GameObject pauseObject;

    RectTransform interactRect;
    TextMeshProUGUI interactLabel;
    string appliedInteractLabel;
    MobileStickVisual stickVisual;

    MobileControlMode appliedMode = (MobileControlMode)(-1);
    bool appliedLook;
    bool appliedStick;
    bool appliedRide;
    bool appliedInteract;
    bool appliedBigBrake;
    bool appliedPause;
    bool appliedControlsCanvas;

    Rect lastSafeArea;
    int lastScreenWidth;
    int lastScreenHeight;

    public static MobileControls Install(PauseMenu menu, TMP_FontAsset font)
    {
        if (!MobilePlatform.Active || !menu) return null;
        if (menu.TryGetComponent<MobileControls>(out var existing)) return existing;
        var controls = menu.gameObject.AddComponent<MobileControls>();
        controls.Initialize(font);
        return controls;
    }

    void Initialize(TMP_FontAsset font)
    {
        BuildLookLayer();
        BuildControlsLayer(font);
        RefreshLayoutMetrics(true);
        SyncState(true);
    }

    void OnDestroy()
    {
        if (lookCanvas) Destroy(lookCanvas.gameObject);
        if (controlsCanvas) Destroy(controlsCanvas.gameObject);
    }

    void Update()
    {
        if (!MobilePlatform.Active) return;
        RefreshLayoutMetrics(false);
        SyncState(false);
        if (appliedStick && stickVisual)
            stickVisual.UpdateTelemetry(MobileInput.Move);
    }

    void RefreshLayoutMetrics(bool force)
    {
        if (!safeAreaRoot) return;
        int w = Screen.width;
        int h = Screen.height;
        Rect sa = MobileSafeArea.Pixels;
        if (!force && w == lastScreenWidth && h == lastScreenHeight && sa == lastSafeArea)
            return;

        lastScreenWidth = w;
        lastScreenHeight = h;
        lastSafeArea = sa;

        if (controlsScaler && h > 0)
        {
            // Keep height-matched like Minimap, DeliveryHUD and DeliveryStoryView so cross-canvas gaps match on iPad and phones.
            controlsScaler.matchWidthOrHeight = 1f;
        }

        MobileSafeArea.Apply(safeAreaRoot);
    }

    void SyncState(bool force)
    {
        var mode = MobileInput.Mode;
        bool blocked = PauseMenu.IsPaused || MobilePlatform.Portrait;

        bool showPause = !blocked && MobileInput.CanPause;
        bool showLook = !blocked && (mode == MobileControlMode.Ride || mode == MobileControlMode.Walk);
        bool showStick = !blocked && (mode == MobileControlMode.Ride || mode == MobileControlMode.Walk ||
                                      mode == MobileControlMode.Pickup || mode == MobileControlMode.Balance);
        bool showRide = !blocked && mode == MobileControlMode.Ride;
        bool showInteract = !blocked && MobileInput.CanInteract &&
                            (mode == MobileControlMode.Ride || mode == MobileControlMode.Walk);
        bool showBigBrake = !blocked && mode == MobileControlMode.Brake;
        bool showAnyControl = showPause || showStick || showRide || showInteract || showBigBrake;

        if (force || showLook != appliedLook)
        {
            appliedLook = showLook;
            if (lookHitObject) lookHitObject.SetActive(showLook);
            if (lookCanvas) lookCanvas.enabled = showLook;
        }

        if (force || showAnyControl != appliedControlsCanvas)
        {
            appliedControlsCanvas = showAnyControl;
            if (controlsCanvas) controlsCanvas.enabled = showAnyControl;
        }

        if (force || mode != appliedMode)
        {
            appliedMode = mode;
            ApplyModePresentation(mode);
        }

        if (force || showStick != appliedStick)
        {
            appliedStick = showStick;
            if (stickRootObject) stickRootObject.SetActive(showStick);
        }

        if (force || showRide != appliedRide)
        {
            appliedRide = showRide;
            if (rideClusterObject) rideClusterObject.SetActive(showRide);
        }

        if (force || showInteract != appliedInteract)
        {
            appliedInteract = showInteract;
            if (interactObject) interactObject.SetActive(showInteract);
        }

        string label = MobileInput.InteractLabel;
        if (interactLabel && (force || label != appliedInteractLabel))
        {
            appliedInteractLabel = label;
            interactLabel.SetText(label);
        }

        if (force || showBigBrake != appliedBigBrake)
        {
            appliedBigBrake = showBigBrake;
            if (bigBrakeObject) bigBrakeObject.SetActive(showBigBrake);
        }

        if (force || showPause != appliedPause)
        {
            appliedPause = showPause;
            if (pauseObject) pauseObject.SetActive(showPause);
        }
    }

    void ApplyModePresentation(MobileControlMode mode)
    {
        if (stickVisual)
        {
            stickVisual.SetMode(mode);
            var stick = (RectTransform)stickRootObject.transform;
            stick.anchoredPosition = mode switch
            {
                MobileControlMode.Pickup => new Vector2(108, 128),
                MobileControlMode.Balance => new Vector2(126, 108),
                _ => new Vector2(144,145)
            };
        }

        if (interactRect)
        {
            if (mode == MobileControlMode.Walk)
            {
                interactRect.anchoredPosition = new Vector2(-114f, 124f);
                interactRect.sizeDelta = new Vector2(132f, 132f);
                if (interactLabel) interactLabel.fontSize = 24f;
            }
            else
            {
                interactRect.anchoredPosition = new Vector2(-324f, 338f);
                interactRect.sizeDelta = new Vector2(116f, 116f);
                if (interactLabel) interactLabel.fontSize = 21f;
            }
        }
    }

    void BuildLookLayer()
    {
        var canvasGo = new GameObject("MobileLookCanvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));

        lookCanvas = canvasGo.GetComponent<Canvas>();
        lookCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        lookCanvas.overrideSorting = true;
        lookCanvas.sortingOrder = LookSortingOrder;

        lookHitObject = new GameObject("LookTouchArea", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        var lookRect = lookHitObject.GetComponent<RectTransform>();
        lookRect.SetParent(canvasGo.transform, false);
        StretchFull(lookRect);

        var lookImage = lookHitObject.GetComponent<Image>();
        lookImage.color = Color.clear;
        lookImage.raycastTarget = true;

        MobilePointer.Bind(lookRect, MobileAction.Look);
    }

    void BuildControlsLayer(TMP_FontAsset font)
    {
        var canvasGo = new GameObject("MobileControlsCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));

        controlsCanvas = canvasGo.GetComponent<Canvas>();
        controlsCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        controlsCanvas.overrideSorting = true;
        controlsCanvas.sortingOrder = ControlsSortingOrder;

        controlsScaler = canvasGo.GetComponent<CanvasScaler>();
        controlsScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        controlsScaler.referenceResolution = new Vector2(RefWidth, RefHeight);
        controlsScaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        controlsScaler.matchWidthOrHeight = 1f;

        var safeGo = new GameObject("SafeAreaRoot", typeof(RectTransform));
        safeAreaRoot = safeGo.GetComponent<RectTransform>();
        safeAreaRoot.SetParent(canvasGo.transform, false);
        StretchFull(safeAreaRoot);

        BuildJoystick(safeAreaRoot, font);
        BuildRideCluster(safeAreaRoot, font);
        BuildInteractButton(safeAreaRoot, font);
        BuildBigBrakeButton(safeAreaRoot, font);
        BuildPauseButton(safeAreaRoot);
    }

    void BuildJoystick(RectTransform parent, TMP_FontAsset font)
    {
        stickRootObject = new GameObject("Joystick", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        var stickRect = stickRootObject.GetComponent<RectTransform>();
        stickRect.SetParent(parent, false);
        stickRect.anchorMin = Vector2.zero;
        stickRect.anchorMax = Vector2.zero;
        stickRect.pivot = new Vector2(0.5f, 0.5f);
        stickRect.anchoredPosition = new Vector2(144f, 145f);
        stickRect.sizeDelta = new Vector2(216f, 216f);

        var hitImage = stickRootObject.GetComponent<Image>();
        hitImage.color = Color.clear;
        hitImage.raycastTarget = true;

        // Circular pad visuals (Ride & Walk)
        var circleGroup = CreateGroup("CirclePad", stickRect, new Vector2(204f, 204f));
        float padDiscSize = 204f * CircleDiscScale;
        var circleBg = CreateSpriteImage("Bg", circleGroup, UiKit.Disc, UiKit.Fade(UiKit.Asphalt, 0.50f), Vector2.zero, new Vector2(padDiscSize, padDiscSize));
        var circleRing = CreateSpriteImage("Ring", circleGroup, MobileUiSprites.CircleRing, UiKit.Fade(UiKit.OnDark, 0.36f), Vector2.zero, new Vector2(204f, 204f));
        CreateSpriteImage("InnerGuide", circleGroup, MobileUiSprites.CircleRing, UiKit.Fade(UiKit.OnDark, 0.14f), Vector2.zero, new Vector2(102f, 102f));

        var chevUp = CreateChevron("Up", circleGroup, new Vector2(0f, 76f), 24f, 0f);
        var chevDown = CreateChevron("Down", circleGroup, new Vector2(0f, -76f), 24f, 180f);
        var chevLeft = CreateChevron("Left", circleGroup, new Vector2(-76f, 0f), 24f, 90f);
        var chevRight = CreateChevron("Right", circleGroup, new Vector2(76f, 0f), 24f, -90f);

        // Vertical rail visuals (Pickup)
        var verticalGroup = CreateGroup("VerticalRail", stickRect, new Vector2(216f, 216f));
        var verticalBg = CreateSlicedImage("Bg", verticalGroup, MobileUiSprites.PillFill, UiKit.Fade(UiKit.Asphalt, 0.54f), Vector2.zero, new Vector2(96f, 212f));
        var verticalRing = CreateSlicedImage("Ring", verticalGroup, MobileUiSprites.PillOutline, UiKit.Fade(UiKit.Yellow, 0.68f), Vector2.zero, new Vector2(96f, 212f));
        CreateKitSlicedImage("CenterMark", verticalGroup, 2f, false, UiKit.Fade(UiKit.OnDark, 0.24f), Vector2.zero, new Vector2(36f, 4f));
        var vUp = CreateChevron("Up", verticalGroup, new Vector2(0f, 76f), 28f, 0f);
        var vDown = CreateChevron("Down", verticalGroup, new Vector2(0f, -76f), 28f, 180f);
        CreateKitSlicedImage("HintBg", verticalGroup, 8f, false, UiKit.Fade(UiKit.Asphalt, 0.65f), new Vector2(0f, 126f), new Vector2(68f, 30f));
        CreateLabel("Hint", verticalGroup, font, "上下", 20f, new Vector2(0f, 126f), new Vector2(120f, 30f), UiKit.Yellow);

        // Horizontal rail visuals (Balance)
        var horizontalGroup = CreateGroup("HorizontalRail", stickRect, new Vector2(216f, 216f));
        var horizontalBg = CreateSlicedImage("Bg", horizontalGroup, MobileUiSprites.PillFill, UiKit.Fade(UiKit.Asphalt, 0.54f), Vector2.zero, new Vector2(216f, 96f));
        var horizontalRing = CreateSlicedImage("Ring", horizontalGroup, MobileUiSprites.PillOutline, UiKit.Fade(UiKit.Yellow, 0.68f), Vector2.zero, new Vector2(216f, 96f));
        CreateKitSlicedImage("CenterMark", horizontalGroup, 2f, false, UiKit.Fade(UiKit.OnDark, 0.24f), Vector2.zero, new Vector2(4f, 36f));
        var hLeft = CreateChevron("Left", horizontalGroup, new Vector2(-78f, 0f), 28f, 90f);
        var hRight = CreateChevron("Right", horizontalGroup, new Vector2(78f, 0f), 28f, -90f);
        CreateKitSlicedImage("HintBg", horizontalGroup, 8f, false, UiKit.Fade(UiKit.Asphalt, 0.65f), new Vector2(0f, 72f), new Vector2(68f, 30f));
        CreateLabel("Hint", horizontalGroup, font, "左右", 20f, new Vector2(0f, 72f), new Vector2(120f, 30f), UiKit.Yellow);

        // Centered knob passed to MobilePointer.Bind
        var knobGo = new GameObject("Knob", typeof(RectTransform));
        var knobRect = knobGo.GetComponent<RectTransform>();
        knobRect.SetParent(stickRect, false);
        knobRect.anchorMin = new Vector2(0.5f, 0.5f);
        knobRect.anchorMax = new Vector2(0.5f, 0.5f);
        knobRect.pivot = new Vector2(0.5f, 0.5f);
        knobRect.anchoredPosition = Vector2.zero;
        knobRect.sizeDelta = new Vector2(84f, 84f);

        var knobVisualRoot = CreateGroup("Visual", knobRect, new Vector2(84f, 84f));
        float knobCapSize = 82f * CircleDiscScale;
        var knobGlow = CreateSpriteImage("Glow", knobVisualRoot, MobileUiSprites.SoftGlow, UiKit.Fade(UiKit.OnDark, 0.14f), Vector2.zero, new Vector2(114f, 114f));
        var knobCap = CreateSpriteImage("Cap", knobVisualRoot, UiKit.Disc, UiKit.Fade(UiKit.OnDark, 0.90f), Vector2.zero, new Vector2(knobCapSize, knobCapSize));
        var knobRim = CreateSpriteImage("Rim", knobVisualRoot, MobileUiSprites.CircleRing, UiKit.Fade(UiKit.OnDark, 0.92f), Vector2.zero, new Vector2(82f, 82f));
        CreateSpriteImage("Dimple", knobVisualRoot, UiKit.Disc, UiKit.Fade(UiKit.Ink, 0.48f), Vector2.zero, new Vector2(28f, 28f));

        stickVisual = stickRootObject.AddComponent<MobileStickVisual>();
        stickVisual.Setup(
            knobRect,
            knobVisualRoot,
            circleGroup.gameObject,
            verticalGroup.gameObject,
            horizontalGroup.gameObject,
            circleBg,
            circleRing,
            verticalBg,
            verticalRing,
            horizontalBg,
            horizontalRing,
            knobGlow,
            knobCap,
            knobRim,
            chevUp,
            chevDown,
            chevLeft,
            chevRight,
            vUp,
            vDown,
            hLeft,
            hRight,
            UiKit.Yellow,
            UiKit.Yellow);

        MobilePointer.Bind(stickRect, MobileAction.Stick, knobRect);
    }

    void BuildRideCluster(RectTransform parent, TMP_FontAsset font)
    {
        rideClusterObject = new GameObject("RideCluster", typeof(RectTransform));
        var clusterRect = rideClusterObject.GetComponent<RectTransform>();
        clusterRect.SetParent(parent, false);
        StretchFull(clusterRect);

        CreateCircleActionButton(
            clusterRect,
            "ThrottleButton",
            MobileAction.Throttle,
            new Vector2(1f, 0f),
            new Vector2(-104f, 108f),
            128f,
            ThrottlePalette,
            MobileUiSprites.ThrottleIcon,
            40f,
            font,
            "油門",
            22f,
            false);

        CreateCircleActionButton(
            clusterRect,
            "BrakeButton",
            MobileAction.Brake,
            new Vector2(1f, 0f),
            new Vector2(-246f, 98f),
            114f,
            BrakePalette,
            MobileUiSprites.BrakeIcon,
            36f,
            font,
            "煞車",
            21f,
            false);

        CreateCircleActionButton(
            clusterRect,
            "ResetViewButton",
            MobileAction.ResetView,
            new Vector2(1f, 0f),
            new Vector2(-96f, 246f),
            100f,
            SecondaryPalette,
            MobileUiSprites.ResetIcon,
            32f,
            font,
            "回正",
            18f,
            false);

        CreateCircleActionButton(
            clusterRect,
            "HornButton",
            MobileAction.Horn,
            new Vector2(1f, 0f),
            new Vector2(-220f, 226f),
            100f,
            SecondaryPalette,
            MobileUiSprites.HornIcon,
            32f,
            font,
            "喇叭",
            18f,
            false);
    }

    void BuildInteractButton(RectTransform parent, TMP_FontAsset font)
    {
        var btn = CreateCircleActionButton(
            parent,
            "InteractButton",
            MobileAction.Interact,
            new Vector2(1f, 0f),
            new Vector2(-319f, 324f),
            116f,
            InteractPalette,
            MobileUiSprites.InteractIcon,
            36f,
            font,
            MobileInput.DefaultInteractLabel,
            21f,
            true);

        interactObject = btn.gameObject;
        interactRect = btn.GetComponent<RectTransform>();
        interactLabel = btn.Label;
    }

    void BuildBigBrakeButton(RectTransform parent, TMP_FontAsset font)
    {
        bigBrakeObject = new GameObject("BigBrakeButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        var rect = bigBrakeObject.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0.5f, 0f);
        rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(0f, 124f);
        rect.sizeDelta = new Vector2(288f, 124f);

        var hitImage = bigBrakeObject.GetComponent<Image>();
        hitImage.color = Color.clear;
        hitImage.raycastTarget = true;

        var visualRoot = CreateStretchGroup("Visual", rect);
        var pulseRing = CreateKitSlicedImage("PulseRing", visualRoot, 14f, true, UiKit.Fade(BigBrakePalette.PulseAccent, 0.65f), Vector2.zero, Vector2.zero);
        StretchFull(pulseRing.rectTransform);

        var fill = CreateKitSlicedImage("Fill", visualRoot, 14f, false, BigBrakePalette.IdleFill, Vector2.zero, Vector2.zero);
        StretchFull(fill.rectTransform);

        var border = CreateKitSlicedImage("Border", visualRoot, 14f, true, BigBrakePalette.IdleBorder, Vector2.zero, Vector2.zero);
        StretchFull(border.rectTransform);

        var icon = CreateSpriteImage("Icon", visualRoot, MobileUiSprites.BrakeIcon, BigBrakePalette.IdleContent, new Vector2(-62f, 0f), new Vector2(54f, 54f));
        var label = CreateLabel("Label", visualRoot, font, "煞車", 34f, new Vector2(30f, 0f), new Vector2(140f, 52f), BigBrakePalette.IdleContent);

        var visual = bigBrakeObject.AddComponent<MobileButtonVisual>();
        visual.Setup(
            visualRoot,
            fill,
            border,
            icon,
            label,
            pulseRing,
            BigBrakePalette.IdleFill,
            BigBrakePalette.PressedFill,
            BigBrakePalette.IdleBorder,
            BigBrakePalette.PressedBorder,
            BigBrakePalette.PulseAccent,
            0.92f,
            true,
            BigBrakePalette.IdleContent,
            BigBrakePalette.PressedContent);

        MobilePointer.Bind(rect, MobileAction.Brake);
    }

    void BuildPauseButton(RectTransform parent)
    {
        pauseObject = new GameObject("PauseButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        var rect = pauseObject.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.one;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(-70f, -68f);
        rect.sizeDelta = new Vector2(108f, 108f);

        var hitImage = pauseObject.GetComponent<Image>();
        hitImage.color = Color.clear;
        hitImage.raycastTarget = true;

        var visualRoot = CreateStretchGroup("Visual", rect);
        var fill = CreateKitSlicedImage("Fill", visualRoot, 12f, false, SecondaryPalette.IdleFill, Vector2.zero, Vector2.zero);
        StretchFull(fill.rectTransform);

        var border = CreateKitSlicedImage("Border", visualRoot, 12f, true, SecondaryPalette.IdleBorder, Vector2.zero, Vector2.zero);
        StretchFull(border.rectTransform);

        var icon = CreateSpriteImage("Icon", visualRoot, MobileUiSprites.PauseIcon, SecondaryPalette.IdleContent, Vector2.zero, new Vector2(40f, 40f));

        var visual = pauseObject.AddComponent<MobileButtonVisual>();
        visual.Setup(
            visualRoot,
            fill,
            border,
            icon,
            null,
            null,
            SecondaryPalette.IdleFill,
            SecondaryPalette.PressedFill,
            SecondaryPalette.IdleBorder,
            SecondaryPalette.PressedBorder,
            SecondaryPalette.PulseAccent,
            0.90f,
            false,
            SecondaryPalette.IdleContent,
            SecondaryPalette.PressedContent);

        MobilePointer.Bind(rect, MobileAction.Pause);
    }

    MobileButtonVisual CreateCircleActionButton(
        RectTransform parent,
        string name,
        MobileAction action,
        Vector2 anchor,
        Vector2 position,
        float diameter,
        ButtonPalette palette,
        Sprite iconSprite,
        float iconSize,
        TMP_FontAsset font,
        string labelText,
        float fontSize,
        bool pulse)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(diameter, diameter);

        var hitImage = go.GetComponent<Image>();
        hitImage.color = Color.clear;
        hitImage.raycastTarget = true;

        var visualRoot = CreateStretchGroup("Visual", rect);

        Image pulseRing = null;
        if (pulse)
        {
            pulseRing = CreateSpriteImage("PulseRing", visualRoot, MobileUiSprites.CircleRing, UiKit.Fade(palette.PulseAccent, 0.65f), Vector2.zero, Vector2.zero);
            StretchFull(pulseRing.rectTransform);
        }

        var fill = CreateSpriteImage("Fill", visualRoot, UiKit.Disc, palette.IdleFill, Vector2.zero, Vector2.zero);
        StretchInset(fill.rectTransform, CircleDiscInset);

        var border = CreateSpriteImage("Border", visualRoot, MobileUiSprites.CircleRing, palette.IdleBorder, Vector2.zero, Vector2.zero);
        StretchFull(border.rectTransform);

        var icon = CreateSpriteImage("Icon", visualRoot, iconSprite, palette.IdleContent, new Vector2(0f, diameter * 0.13f), new Vector2(iconSize, iconSize));
        var label = CreateLabel("Label", visualRoot, font, labelText, fontSize, new Vector2(0f, -diameter * 0.22f), new Vector2(diameter * 0.90f, fontSize + 10f), palette.IdleContent);

        var visual = go.AddComponent<MobileButtonVisual>();
        visual.Setup(
            visualRoot,
            fill,
            border,
            icon,
            label,
            pulseRing,
            palette.IdleFill,
            palette.PressedFill,
            palette.IdleBorder,
            palette.PressedBorder,
            palette.PulseAccent,
            0.90f,
            pulse,
            palette.IdleContent,
            palette.PressedContent);

        MobilePointer.Bind(rect, action);
        return visual;
    }

    static RectTransform CreateGroup(string name, RectTransform parent, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = size;
        return rect;
    }

    static RectTransform CreateStretchGroup(string name, RectTransform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        StretchFull(rect);
        return rect;
    }

    static Image CreateSpriteImage(string name, RectTransform parent, Sprite sprite, Color color, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = pos;
        rect.sizeDelta = size;

        var img = go.GetComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    static Image CreateSlicedImage(string name, RectTransform parent, Sprite sprite, Color color, Vector2 pos, Vector2 size)
    {
        var img = CreateSpriteImage(name, parent, sprite, color, pos, size);
        img.type = Image.Type.Sliced;
        return img;
    }

    static Image CreateKitSlicedImage(string name, RectTransform parent, float radius, bool outline, Color color, Vector2 pos, Vector2 size)
    {
        var img = CreateSpriteImage(name, parent, null, color, pos, size);
        return UiKit.Slice(img, radius, outline);
    }

    static Image CreateChevron(string name, RectTransform parent, Vector2 pos, float size, float angleZ)
    {
        var img = CreateSpriteImage(name, parent, MobileUiSprites.Chevron, UiKit.Fade(UiKit.OnDark, 0.42f), pos, new Vector2(size, size));
        img.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angleZ);
        return img;
    }

    static TextMeshProUGUI CreateLabel(string name, RectTransform parent, TMP_FontAsset font, string text, float fontSize, Vector2 pos, Vector2 size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = pos;
        rect.sizeDelta = size;

        var tmp = go.GetComponent<TextMeshProUGUI>();
        if (font) tmp.font = font;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = color;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.raycastTarget = false;
        return tmp;
    }

    static void StretchFull(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    static void StretchInset(RectTransform rect, float insetFraction)
    {
        rect.anchorMin = new Vector2(insetFraction, insetFraction);
        rect.anchorMax = new Vector2(1f - insetFraction, 1f - insetFraction);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

}

internal sealed class MobileButtonVisual : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    RectTransform visualRoot;
    Image fillImage;
    Image borderImage;
    Image iconImage;
    TextMeshProUGUI labelText;
    Image pulseRing;

    Color idleFill;
    Color pressedFill;
    Color idleBorder;
    Color pressedBorder;
    Color idleContent = UiKit.Fade(UiKit.OnDark, 0.94f);
    Color pressedContent = UiKit.OnDark;
    Color accentColor;
    float pressedScale;
    bool enablePulse;

    int activePointerId = int.MinValue;
    bool isPressed;
    float pressBlend;

    public TextMeshProUGUI Label => labelText;

    public void Setup(
        RectTransform root,
        Image fill,
        Image border,
        Image icon,
        TextMeshProUGUI label,
        Image pulse,
        Color idleFillColor,
        Color pressedFillColor,
        Color idleBorderColor,
        Color pressedBorderColor,
        Color accent,
        float scaleOnPress,
        bool usePulse,
        Color? idleContentColor = null,
        Color? pressedContentColor = null)
    {
        visualRoot = root;
        fillImage = fill;
        borderImage = border;
        iconImage = icon;
        labelText = label;
        pulseRing = pulse;
        idleFill = idleFillColor;
        pressedFill = pressedFillColor;
        idleBorder = idleBorderColor;
        pressedBorder = pressedBorderColor;
        idleContent = idleContentColor ?? UiKit.Fade(UiKit.OnDark, 0.94f);
        pressedContent = pressedContentColor ?? UiKit.OnDark;
        accentColor = accent;
        pressedScale = scaleOnPress;
        enablePulse = usePulse;
        ResetImmediate();
    }

    void OnEnable()
    {
        MobileInput.Cancelled += HandleCancelled;
        ResetImmediate();
    }

    void OnDisable()
    {
        MobileInput.Cancelled -= HandleCancelled;
        ResetImmediate();
    }

    void OnApplicationFocus(bool focus) { if (!focus) HandleCancelled(); }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (activePointerId != int.MinValue || MobilePointer.Ignored(eventData)) return;
        activePointerId = eventData.pointerId;
        isPressed = true;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (eventData.pointerId != activePointerId) return;
        activePointerId = int.MinValue;
        isPressed = false;
    }

    void HandleCancelled()
    {
        activePointerId = int.MinValue;
        isPressed = false;
    }

    void ResetImmediate()
    {
        activePointerId = int.MinValue;
        isPressed = false;
        pressBlend = 0f;
        ApplyVisual(0f);
    }

    void Update()
    {
        float target = isPressed ? 1f : 0f;
        float dt = Time.unscaledDeltaTime;
        if (!Mathf.Approximately(pressBlend, target))
        {
            float speed = isPressed ? 26f : 16f;
            pressBlend = Mathf.MoveTowards(pressBlend, target, dt * speed);
            ApplyVisual(pressBlend);
        }

        if (enablePulse && pulseRing)
        {
            float phase = Mathf.Repeat(Time.unscaledTime * 0.9f, 1f);
            float scale = Mathf.Lerp(1.00f, 1.24f, phase);
            float alpha = (1f - phase) * (1f - phase) * 0.58f * (1f - pressBlend);
            pulseRing.rectTransform.localScale = new Vector3(scale, scale, 1f);
            pulseRing.color = UiKit.Fade(accentColor, alpha);
        }
    }

    void ApplyVisual(float t)
    {
        if (visualRoot)
        {
            float s = Mathf.Lerp(1f, pressedScale, t);
            visualRoot.localScale = new Vector3(s, s, 1f);
        }
        if (fillImage) fillImage.color = Color.Lerp(idleFill, pressedFill, t);
        if (borderImage) borderImage.color = Color.Lerp(idleBorder, pressedBorder, t);
        Color content = Color.Lerp(idleContent, pressedContent, t);
        if (iconImage) iconImage.color = content;
        if (labelText) labelText.color = content;
    }
}

internal sealed class MobileStickVisual : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    RectTransform knobRect;
    RectTransform knobVisualRoot;
    GameObject circleGroup;
    GameObject verticalGroup;
    GameObject horizontalGroup;

    Image circleBg;
    Image circleRing;
    Image verticalBg;
    Image verticalRing;
    Image horizontalBg;
    Image horizontalRing;
    Image knobGlow;
    Image knobCap;
    Image knobRim;

    Image chevUp;
    Image chevDown;
    Image chevLeft;
    Image chevRight;
    Image vertUp;
    Image vertDown;
    Image horizLeft;
    Image horizRight;

    Color pickupAccent;
    Color balanceAccent;

    MobileControlMode mode = MobileControlMode.Ride;
    int activePointerId = int.MinValue;
    bool isHeld;
    float activeBlend;
    Vector2 lastMove;
    float appliedBlend = -1f;
    Vector2 appliedMove;
    MobileControlMode appliedMode = (MobileControlMode)(-1);

    public void Setup(
        RectTransform knob,
        RectTransform knobVisual,
        GameObject circle,
        GameObject vertical,
        GameObject horizontal,
        Image cBg,
        Image cRing,
        Image vBg,
        Image vRing,
        Image hBg,
        Image hRing,
        Image kGlow,
        Image kCap,
        Image kRim,
        Image cUp,
        Image cDown,
        Image cLeft,
        Image cRight,
        Image vUp,
        Image vDown,
        Image hLeft,
        Image hRight,
        Color pickupColor,
        Color balanceColor)
    {
        knobRect = knob;
        knobVisualRoot = knobVisual;
        circleGroup = circle;
        verticalGroup = vertical;
        horizontalGroup = horizontal;
        circleBg = cBg;
        circleRing = cRing;
        verticalBg = vBg;
        verticalRing = vRing;
        horizontalBg = hBg;
        horizontalRing = hRing;
        knobGlow = kGlow;
        knobCap = kCap;
        knobRim = kRim;
        chevUp = cUp;
        chevDown = cDown;
        chevLeft = cLeft;
        chevRight = cRight;
        vertUp = vUp;
        vertDown = vDown;
        horizLeft = hLeft;
        horizRight = hRight;
        pickupAccent = pickupColor;
        balanceAccent = balanceColor;
        SetMode(MobileControlMode.Ride);
        ResetImmediate();
    }

    public void SetMode(MobileControlMode newMode)
    {
        mode = newMode;
        bool isPickup = mode == MobileControlMode.Pickup;
        bool isBalance = mode == MobileControlMode.Balance;
        bool isCircle = !isPickup && !isBalance;

        if (circleGroup) circleGroup.SetActive(isCircle);
        if (verticalGroup) verticalGroup.SetActive(isPickup);
        if (horizontalGroup) horizontalGroup.SetActive(isBalance);

        ResetImmediate();
    }

    void OnEnable()
    {
        MobileInput.Cancelled += HandleCancelled;
        ResetImmediate();
    }

    void OnDisable()
    {
        MobileInput.Cancelled -= HandleCancelled;
        ResetImmediate();
    }

    void OnApplicationFocus(bool focus) { if (!focus) HandleCancelled(); }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (activePointerId != int.MinValue || MobilePointer.Ignored(eventData)) return;
        activePointerId = eventData.pointerId;
        isHeld = true;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (eventData.pointerId != activePointerId) return;
        activePointerId = int.MinValue;
        isHeld = false;
    }

    void HandleCancelled()
    {
        activePointerId = int.MinValue;
        isHeld = false;
        lastMove = Vector2.zero;
        if (knobRect) knobRect.anchoredPosition = Vector2.zero;
    }

    void ResetImmediate()
    {
        activePointerId = int.MinValue;
        isHeld = false;
        activeBlend = 0f;
        lastMove = Vector2.zero;
        if (knobRect) knobRect.anchoredPosition = Vector2.zero;
        ApplyVisual();
    }

    public void UpdateTelemetry(Vector2 move)
    {
        lastMove = move;
    }

    void Update()
    {
        float target = isHeld || lastMove.sqrMagnitude > 0.0025f ? 1f : 0f;
        activeBlend = Mathf.MoveTowards(activeBlend, target, Time.unscaledDeltaTime * (target > 0.5f ? 22f : 14f));
        if (!Mathf.Approximately(activeBlend, appliedBlend) || lastMove != appliedMove || mode != appliedMode)
            ApplyVisual();
    }

    void LateUpdate()
    {
        if (!knobRect) return;
        if (mode == MobileControlMode.Pickup)
        {
            var p = knobRect.anchoredPosition;
            if (p.x != 0f) knobRect.anchoredPosition = new Vector2(0f, p.y);
        }
        else if (mode == MobileControlMode.Balance)
        {
            var p = knobRect.anchoredPosition;
            if (p.y != 0f) knobRect.anchoredPosition = new Vector2(p.x, 0f);
        }
    }

    void ApplyVisual()
    {
        appliedBlend = activeBlend;
        appliedMove = lastMove;
        appliedMode = mode;
        Color accent = mode == MobileControlMode.Pickup
            ? pickupAccent
            : mode == MobileControlMode.Balance ? balanceAccent : UiKit.OnDark;

        if (knobVisualRoot)
        {
            float s = Mathf.Lerp(1f, 1.08f, activeBlend);
            knobVisualRoot.localScale = new Vector3(s, s, 1f);
        }

        if (knobGlow)
            knobGlow.color = UiKit.Fade(accent, Mathf.Lerp(0.14f, 0.40f, activeBlend));

        if (knobCap)
            knobCap.color = Color.Lerp(UiKit.Fade(UiKit.OnDark, 0.90f), Color.Lerp(UiKit.OnDark, accent, 0.22f), activeBlend);

        if (knobRim)
            knobRim.color = UiKit.Fade(UiKit.OnDark, Mathf.Lerp(0.92f, 1f, activeBlend));

        if (mode == MobileControlMode.Pickup)
        {
            if (verticalBg) verticalBg.color = UiKit.Fade(UiKit.Asphalt, Mathf.Lerp(0.54f, 0.72f, activeBlend));
            if (verticalRing) verticalRing.color = UiKit.Fade(pickupAccent, Mathf.Lerp(0.68f, 0.98f, activeBlend));
            SetChevron(vertUp, pickupAccent, 0.50f, Mathf.Clamp01(lastMove.y));
            SetChevron(vertDown, pickupAccent, 0.50f, Mathf.Clamp01(-lastMove.y));
        }
        else if (mode == MobileControlMode.Balance)
        {
            if (horizontalBg) horizontalBg.color = UiKit.Fade(UiKit.Asphalt, Mathf.Lerp(0.54f, 0.72f, activeBlend));
            if (horizontalRing) horizontalRing.color = UiKit.Fade(balanceAccent, Mathf.Lerp(0.68f, 0.98f, activeBlend));
            SetChevron(horizLeft, balanceAccent, 0.50f, Mathf.Clamp01(-lastMove.x));
            SetChevron(horizRight, balanceAccent, 0.50f, Mathf.Clamp01(lastMove.x));
        }
        else
        {
            if (circleBg) circleBg.color = UiKit.Fade(UiKit.Asphalt, Mathf.Lerp(0.50f, 0.68f, activeBlend));
            if (circleRing) circleRing.color = UiKit.Fade(UiKit.OnDark, Mathf.Lerp(0.36f, 0.85f, activeBlend));

            float verticalBase = mode == MobileControlMode.Ride ? 0.16f : 0.40f;
            float horizontalBase = mode == MobileControlMode.Ride ? 0.50f : 0.40f;
            SetChevron(chevUp, UiKit.OnDark, verticalBase, Mathf.Clamp01(lastMove.y));
            SetChevron(chevDown, UiKit.OnDark, verticalBase, Mathf.Clamp01(-lastMove.y));
            SetChevron(chevLeft, UiKit.OnDark, horizontalBase, Mathf.Clamp01(-lastMove.x));
            SetChevron(chevRight, UiKit.OnDark, horizontalBase, Mathf.Clamp01(lastMove.x));
        }
    }

    static void SetChevron(Image img, Color tint, float baseAlpha, float boost)
    {
        if (!img) return;
        float alpha = Mathf.Clamp01(Mathf.Lerp(baseAlpha, 1f, boost));
        img.color = UiKit.Fade(tint, alpha);
    }
}

internal static class MobileUiSprites
{
    static Sprite circleRing;
    static Sprite softGlow;
    static Sprite pillFill;
    static Sprite pillOutline;
    static Sprite chevron;
    static Sprite throttleIcon;
    static Sprite brakeIcon;
    static Sprite hornIcon;
    static Sprite resetIcon;
    static Sprite interactIcon;
    static Sprite pauseIcon;

    public static Sprite CircleRing => circleRing ? circleRing : circleRing = BuildCircleRing(128);
    public static Sprite SoftGlow => softGlow ? softGlow : softGlow = BuildSoftGlow(128);
    public static Sprite PillFill => pillFill ? pillFill : pillFill = BuildRoundedRect(128, 0.92f, false, 62f);
    public static Sprite PillOutline => pillOutline ? pillOutline : pillOutline = BuildRoundedRect(128, 0.92f, true, 62f);
    public static Sprite Chevron => chevron ? chevron : chevron = BuildChevron(64);
    public static Sprite ThrottleIcon => throttleIcon ? throttleIcon : throttleIcon = BuildThrottleIcon(64);
    public static Sprite BrakeIcon => brakeIcon ? brakeIcon : brakeIcon = BuildBrakeIcon(64);
    public static Sprite HornIcon => hornIcon ? hornIcon : hornIcon = BuildHornIcon(64);
    public static Sprite ResetIcon => resetIcon ? resetIcon : resetIcon = BuildResetIcon(64);
    public static Sprite InteractIcon => interactIcon ? interactIcon : interactIcon = BuildInteractIcon(64);
    public static Sprite PauseIcon => pauseIcon ? pauseIcon : pauseIcon = BuildPauseIcon(64);

    static Sprite BuildCircleRing(int size)
    {
        return BuildSprite(size, Vector4.zero, (u, v, aa) =>
        {
            float d = Mathf.Abs(Mathf.Sqrt(u * u + v * v) - 0.90f) - 0.042f;
            return new Color(1f, 1f, 1f, SdfAlpha(d, aa));
        });
    }

    static Sprite BuildSoftGlow(int size)
    {
        return BuildSprite(size, Vector4.zero, (u, v, aa) =>
        {
            float r = Mathf.Clamp01(Mathf.Sqrt(u * u + v * v));
            float a = (1f - r) * (1f - r);
            return new Color(1f, 1f, 1f, a);
        });
    }

    static Sprite BuildRoundedRect(int size, float radius, bool outlineOnly, float borderPx)
    {
        var border = new Vector4(borderPx, borderPx, borderPx, borderPx);
        return BuildSprite(size, border, (u, v, aa) =>
        {
            float d = SdRoundedBox(new Vector2(u, v), new Vector2(0.94f, 0.94f), radius);
            if (outlineOnly)
            {
                float ring = Mathf.Abs(d + 0.038f) - 0.040f;
                return new Color(1f, 1f, 1f, SdfAlpha(ring, aa));
            }
            float a = SdfAlpha(d, aa);
            float sheen = Mathf.Lerp(0.88f, 1.00f, (v + 1f) * 0.5f);
            return new Color(sheen, sheen, sheen, a);
        });
    }

    static Sprite BuildChevron(int size)
    {
        return BuildSprite(size, Vector4.zero, (u, v, aa) =>
        {
            var p = new Vector2(u, v);
            float d = Mathf.Min(
                SdSegment(p, new Vector2(-0.44f, -0.18f), new Vector2(0f, 0.28f)),
                SdSegment(p, new Vector2(0.44f, -0.18f), new Vector2(0f, 0.28f))) - 0.11f;
            return new Color(1f, 1f, 1f, SdfAlpha(d, aa));
        });
    }

    static Sprite BuildThrottleIcon(int size)
    {
        return BuildSprite(size, Vector4.zero, (u, v, aa) =>
        {
            var p = new Vector2(u, v);
            float top = Mathf.Min(
                SdSegment(p, new Vector2(-0.44f, 0.06f), new Vector2(0f, 0.50f)),
                SdSegment(p, new Vector2(0.44f, 0.06f), new Vector2(0f, 0.50f)));
            float bottom = Mathf.Min(
                SdSegment(p, new Vector2(-0.44f, -0.40f), new Vector2(0f, 0.04f)),
                SdSegment(p, new Vector2(0.44f, -0.40f), new Vector2(0f, 0.04f)));
            float d = Mathf.Min(top, bottom) - 0.095f;
            return new Color(1f, 1f, 1f, SdfAlpha(d, aa));
        });
    }

    static Sprite BuildBrakeIcon(int size)
    {
        return BuildSprite(size, Vector4.zero, (u, v, aa) =>
        {
            var p = new Vector2(u, v);
            float ring = Mathf.Abs(p.magnitude - 0.34f) - 0.085f;
            float rightShoe = SdArc(p, Vector2.zero, 0.62f, -0.72f, 0.72f) - 0.085f;
            float leftShoe = SdArc(p, Vector2.zero, 0.62f, Mathf.PI - 0.72f, Mathf.PI + 0.72f) - 0.085f;
            float dot = p.magnitude - 0.11f;
            float d = Mathf.Min(Mathf.Min(ring, dot), Mathf.Min(leftShoe, rightShoe));
            return new Color(1f, 1f, 1f, SdfAlpha(d, aa));
        });
    }

    static Sprite BuildHornIcon(int size)
    {
        return BuildSprite(size, Vector4.zero, (u, v, aa) =>
        {
            var p = new Vector2(u, v);
            float body = SdRoundedBox(p - new Vector2(-0.46f, 0f), new Vector2(0.16f, 0.22f), 0.05f);
            float cone = SdConvexQuad(
                p,
                new Vector2(-0.34f, -0.20f),
                new Vector2(0.06f, -0.50f),
                new Vector2(0.06f, 0.50f),
                new Vector2(-0.34f, 0.20f)) - 0.03f;
            float wave1 = SdArc(p, new Vector2(-0.04f, 0f), 0.34f, -0.68f, 0.68f) - 0.065f;
            float wave2 = SdArc(p, new Vector2(-0.04f, 0f), 0.58f, -0.78f, 0.78f) - 0.065f;
            float d = Mathf.Min(Mathf.Min(body, cone), Mathf.Min(wave1, wave2));
            return new Color(1f, 1f, 1f, SdfAlpha(d, aa));
        });
    }

    static Sprite BuildResetIcon(int size)
    {
        const float startRad = 75f * Mathf.Deg2Rad;
        const float endRad = 365f * Mathf.Deg2Rad;
        Vector2 rDir = new(Mathf.Cos(startRad), Mathf.Sin(startRad));
        Vector2 tDir = new(Mathf.Sin(startRad), -Mathf.Cos(startRad));
        Vector2 tip = rDir * 0.48f + tDir * 0.08f;
        Vector2 wing1 = tip - tDir * 0.25f + rDir * 0.19f;
        Vector2 wing2 = tip - tDir * 0.25f - rDir * 0.19f;

        return BuildSprite(size, Vector4.zero, (u, v, aa) =>
        {
            var p = new Vector2(u, v);
            float arc = SdArc(p, Vector2.zero, 0.48f, startRad, endRad) - 0.08f;
            float arrow = Mathf.Min(SdSegment(p, tip, wing1), SdSegment(p, tip, wing2)) - 0.075f;
            float dot = p.magnitude - 0.14f;
            float d = Mathf.Min(Mathf.Min(arc, arrow), dot);
            return new Color(1f, 1f, 1f, SdfAlpha(d, aa));
        });
    }

    static Sprite BuildInteractIcon(int size)
    {
        return BuildSprite(size, Vector4.zero, (u, v, aa) =>
        {
            var p = new Vector2(u, v);
            float ring = Mathf.Abs(p.magnitude - 0.58f) - 0.075f;
            float diamond = (Mathf.Abs(p.x) + Mathf.Abs(p.y) - 0.34f) * 0.70710678f - 0.03f;
            float d = Mathf.Min(ring, diamond);
            return new Color(1f, 1f, 1f, SdfAlpha(d, aa));
        });
    }

    static Sprite BuildPauseIcon(int size)
    {
        return BuildSprite(size, Vector4.zero, (u, v, aa) =>
        {
            var p = new Vector2(u, v);
            float left = SdSegment(p, new Vector2(-0.24f, -0.44f), new Vector2(-0.24f, 0.44f)) - 0.125f;
            float right = SdSegment(p, new Vector2(0.24f, -0.44f), new Vector2(0.24f, 0.44f)) - 0.125f;
            return new Color(1f, 1f, 1f, SdfAlpha(Mathf.Min(left, right), aa));
        });
    }

    static Sprite BuildSprite(int size, Vector4 border, Func<float, float, float, Color> pixelFunc)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave
        };

        var pixels = new Color32[size * size];
        float aa = 2.6f / size;
        for (int y = 0; y < size; y++)
        {
            float v = (y + 0.5f) / size * 2f - 1f;
            int row = y * size;
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                pixels[row + x] = pixelFunc(u, v, aa);
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, true);

        var sprite = Sprite.Create(
            tex,
            new Rect(0f, 0f, size, size),
            new Vector2(0.5f, 0.5f),
            100f,
            0u,
            SpriteMeshType.FullRect,
            border);
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }

    static float SdfAlpha(float d, float aa)
    {
        return Mathf.Clamp01(0.5f - d / aa);
    }

    static float SdRoundedBox(Vector2 p, Vector2 halfSize, float radius)
    {
        float r = Mathf.Min(radius, Mathf.Min(halfSize.x, halfSize.y));
        Vector2 q = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)) - halfSize + new Vector2(r, r);
        Vector2 maxQ = new(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f));
        return maxQ.magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - r;
    }

    static float SdSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 pa = p - a;
        Vector2 ba = b - a;
        float denom = Vector2.Dot(ba, ba);
        float h = denom > 1e-6f ? Mathf.Clamp01(Vector2.Dot(pa, ba) / denom) : 0f;
        return (pa - ba * h).magnitude;
    }

    static float SdArc(Vector2 p, Vector2 center, float radius, float startRad, float endRad)
    {
        Vector2 q = p - center;
        float mid = 0.5f * (startRad + endRad);
        float halfSpan = 0.5f * (endRad - startRad);
        float angle = Mathf.Atan2(q.y, q.x);
        float delta = Mathf.DeltaAngle(mid * Mathf.Rad2Deg, angle * Mathf.Rad2Deg) * Mathf.Deg2Rad;
        if (Mathf.Abs(delta) <= halfSpan)
            return Mathf.Abs(q.magnitude - radius);
        float clamped = mid + Mathf.Sign(delta) * halfSpan;
        Vector2 endPt = center + new Vector2(Mathf.Cos(clamped), Mathf.Sin(clamped)) * radius;
        return Vector2.Distance(p, endPt);
    }

    static float SdConvexQuad(Vector2 p, Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        float d0 = SdSegment(p, a, b);
        float d1 = SdSegment(p, b, c);
        float d2 = SdSegment(p, c, d);
        float d3 = SdSegment(p, d, a);
        float dist = Mathf.Min(Mathf.Min(d0, d1), Mathf.Min(d2, d3));
        bool inside =
            Cross(b - a, p - a) >= 0f &&
            Cross(c - b, p - b) >= 0f &&
            Cross(d - c, p - c) >= 0f &&
            Cross(a - d, p - d) >= 0f;
        return inside ? -dist : dist;
    }

    static float Cross(Vector2 u, Vector2 v)
    {
        return u.x * v.y - u.y * v.x;
    }
}
