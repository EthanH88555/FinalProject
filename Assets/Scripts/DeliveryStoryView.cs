using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>Shared, unscaled dialogue, chapter cards and riding subtitles.</summary>
public sealed class DeliveryStoryView : MonoBehaviour
{
    public readonly struct Line
    {
        public readonly string Speaker, Text;
        public readonly Action Cue;
        public Line(string speaker, string text, Action cue = null) { Speaker = speaker; Text = text; Cue = cue; }
    }

    // The last line's button when the game goes on right after the dialogue (riding, the pickup game, walking back to
    // the scooter); every other line keeps 下一句.
    public const string StartActionLabel = "開始";
    const string SkipDialogue = "跳過";
    public static readonly Color Paper = UiKit.Paper;
    public static readonly Color Ink = UiKit.Ink;
    public static readonly Color Accent = UiKit.Orange;
    public static readonly Color Gold = UiKit.Yellow;
    const float PanelBottomY = 172f, MobilePanelBottomY = 196f;
    const float ButtonY = -84f;
    public RectTransform Root { get; private set; }
    public TMP_FontAsset Font { get; private set; }
    RectTransform panel, speakerTab, board;   // board: asphalt behind a line written in gold, unreadable on paper
    Image backdrop;
    TMP_Text speaker, message, subtitle;
    Image subtitleBacking;
    Button next, skip;
    Button[] choices;
    Line[] lines;
    Action complete, skipped;
    Action<int> choose;
    string seenKey;
    string finalAction;
    string lastSpeaker;
    bool toGame;   // play follows this dialogue (its last line or skipTo starts it)
    int index, lastInputFrame;
    float reveal, subtitleLeft;
    bool fullyShown;
    public bool Talking => lines != null || choose != null;

    void Awake()
    {
        var hud = FindAnyObjectByType<DeliveryHUD>();
        Font = hud ? hud.StoryFont : TMP_Settings.defaultFontAsset;
        Root = new GameObject("Story UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)).GetComponent<RectTransform>();
        Root.SetParent(transform, false);
        var canvas = Root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 48;
        var scaler = Root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 900);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        bool mobile = MobilePlatform.Active;
        float subWidth = mobile ? 640f : 760f;
        float subHeight = mobile ? 76f : 72f;
        subtitleBacking = Block(Root, "騎乘字幕底板", new(.5f, 0), new(0, mobile ? 316f : 166f), new(subWidth, subHeight), UiKit.AsphaltPanel);
        UiKit.Slice(subtitleBacking, 14f);
        subtitle = Label(subtitleBacking.transform, "騎乘字幕", new(.5f, .5f), Vector2.zero, new(subWidth - 40f, subHeight - 10f), mobile ? 24 : 27, UiKit.OnDark);
        subtitle.alignment = TextAlignmentOptions.Center;
        subtitleBacking.gameObject.SetActive(false);

        backdrop = Block(Root, "章節黑幕", new(.5f, .5f), Vector2.zero, Vector2.zero, UiKit.Asphalt);
        backdrop.rectTransform.anchorMin = Vector2.zero;
        backdrop.rectTransform.anchorMax = Vector2.one;
        backdrop.gameObject.SetActive(false);

        float panelHeight = mobile ? 340f : 276f;
        var slip = Block(Root, "對話", new(.5f, 0), new(0, mobile ? MobilePanelBottomY : PanelBottomY), new(1240f, panelHeight), UiKit.Paper);
        UiKit.Slice(slip, 6f);
        panel = slip.rectTransform;
        UiKit.TornEdge(panel, UiKit.Paper);

        var tab = Block(panel, "說話者標籤", new(0, 1), new(36f, 0f), new(180f, 48f), UiKit.Asphalt);
        UiKit.Slice(tab, 8f);
        speakerTab = tab.rectTransform;
        speakerTab.pivot = new Vector2(0f, .5f);
        speaker = Label(speakerTab, "說話者", new(.5f, .5f), Vector2.zero, Vector2.zero, 26, UiKit.Yellow);
        speaker.rectTransform.anchorMin = Vector2.zero;
        speaker.rectTransform.anchorMax = Vector2.one;
        speaker.rectTransform.offsetMin = new Vector2(22f, 0f);
        speaker.rectTransform.offsetMax = new Vector2(-22f, 0f);
        speaker.textWrappingMode = TextWrappingModes.NoWrap;

        var boardImage = Block(panel, "金字底板", new(.5f, .5f), Vector2.zero, Vector2.zero, UiKit.Asphalt);
        UiKit.Slice(boardImage, 8f);
        board = boardImage.rectTransform;
        board.pivot = new Vector2(0f, .5f);
        board.gameObject.SetActive(false);
        message = Label(panel, "台詞", new(.5f, .5f), new(0, mobile ? 70f : 40f), new(1144f, mobile ? 120f : 116f), 35, UiKit.Ink);
        message.lineSpacing = 8f;

        var dash = UiKit.DashLine(panel, UiKit.Fade(UiKit.InkSoft, .35f));
        dash.rectTransform.anchorMin = dash.rectTransform.anchorMax = new Vector2(.5f, .5f);
        dash.rectTransform.anchoredPosition = new Vector2(0, mobile ? -6f : -32f);
        dash.rectTransform.sizeDelta = new Vector2(1144f, 4f);

        next = MakeButton(panel, "下一句", new(462f, ButtonY), new(220f, 58f), Next);
        skip = MakeButton(panel, SkipDialogue, new(237f, ButtonY), new(190f, 58f), Skip, secondary: true);
        choices = new[]
        {
            MakeButton(panel, "", new(-292f, ButtonY), new(560f, 58f), () => Pick(0), secondary: true),
            MakeButton(panel, "", new(292f, ButtonY), new(560f, 58f), () => Pick(1), secondary: true)
        };
        panel.gameObject.SetActive(false);
        MenuInput.EnsureEventSystem();
    }

    public RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = anchor;
        rect.anchoredPosition = pos;
        rect.sizeDelta = size;
        return rect;
    }

    public Image Block(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color color)
    {
        var image = Rect(parent,name,anchor,pos,size).gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    public TMP_Text Label(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, float fontSize, Color color)
    {
        var label = Rect(parent,name,anchor,pos,size).gameObject.AddComponent<TextMeshProUGUI>();
        label.font = Font;
        label.fontSize = fontSize;
        label.color = color;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.raycastTarget = false;
        return label;
    }

    public Button MakeButton(Transform parent, string title, Vector2 pos, Vector2 size, Action select,
        bool secondary = false, bool onDark = false)
    {
        if (MobilePlatform.Active)
        {
            size.y = 120;
            if (parent == panel) pos.y = ButtonY;
        }
        var fill = Block(parent, title, new(.5f, .5f), pos, size, Color.white);
        var button = fill.gameObject.AddComponent<Button>();
        button.onClick.AddListener(() => { if (!PauseMenu.IsPaused) select(); });
        var label = Label(fill.transform, "Label", new(.5f, .5f), Vector2.zero, size - new Vector2(24f, 8f),
            MobilePlatform.Active ? 29 : 25, UiKit.Ink);
        label.text = title;
        label.alignment = TextAlignmentOptions.Center;
        UiKit.Dress(button, fill, secondary ? UiKit.ButtonLook.Secondary : UiKit.ButtonLook.Primary,
            new[] { label }, label.rectTransform, onDark);
        return button;
    }

    void SetSpeaker(string name)
    {
        bool hasName = !string.IsNullOrEmpty(name);
        speakerTab.gameObject.SetActive(hasName);
        if (name == lastSpeaker) return;
        lastSpeaker = name;
        speaker.text = name ?? "";
        if (!hasName) return;
        float width = Mathf.Clamp(speaker.GetPreferredValues(name).x + 48f, 112f, 1168f);
        speakerTab.sizeDelta = new Vector2(width, 48f);
    }

    void ShowBoard(string text)
    {
        bool gold = text.StartsWith("<color=");
        board.gameObject.SetActive(gold);
        if (!gold) return;
        var area = message.rectTransform;
        float width = Mathf.Min(message.GetPreferredValues(text).x, area.sizeDelta.x);
        board.anchoredPosition = new Vector2(area.anchoredPosition.x - area.sizeDelta.x / 2 - 20f, area.anchoredPosition.y);
        board.sizeDelta = new Vector2(width + 40f, 72f);
    }

    // skipTo bypasses any intervening story, such as a dialogue choice. Otherwise skipping uses the normal completion.
    public void Say(string key, Line[] script, Action done, string lastButton = null, Action skipTo = null)
    {
        Subtitle("",0);
        choose = null;
        lines = script;
        complete = done;
        skipped = skipTo;
        seenKey = "DeliveryStory." + key;
        finalAction = lastButton;
        index = 0;
        panel.gameObject.SetActive(true);
        next.gameObject.SetActive(true);
        toGame = skipTo != null || lastButton == StartActionLabel;
        foreach (var choice in choices) choice.gameObject.SetActive(false);
        lastInputFrame = Time.frameCount;
        Present();
        MenuInput.SelectFirst(next);
    }

    public void ChapterCard(string key, Line line, Action done, string button = null)
    {
        Say(key,new[] {line},done,button);
        skip.gameObject.SetActive(false);   // one line: its own button already does what skipping would
        backdrop.gameObject.SetActive(true);
        panel.anchorMin = panel.anchorMax = new Vector2(.5f, .5f);
        panel.anchoredPosition = Vector2.zero;
    }

    void Present()
    {
        var line = lines[index];
        SetSpeaker(line.Speaker);
        message.text = line.Text;
        ShowBoard(line.Text);
        next.GetComponentInChildren<TMP_Text>().text = index == lines.Length-1 && finalAction != null ? finalAction : "下一句";
        // Show 跳過 while story remains (or on seen ending dialogues). On the final line, 開始 continues into play.
        skip.gameObject.SetActive(toGame ? index < lines.Length-1 || skipped != null : PlayerPrefs.GetInt(seenKey) == 1);
        skip.GetComponentInChildren<TMP_Text>().text = SkipDialogue;
        message.maxVisibleCharacters = 0;
        message.ForceMeshUpdate();
        reveal = 0;
        fullyShown = false;
        line.Cue?.Invoke();
    }

    public void Choose(string prompt, string first, string second, Action<int> done)
    {
        Subtitle("",0);
        choose = done;
        SetSpeaker("主角");
        message.text = prompt;
        ShowBoard(prompt);
        message.maxVisibleCharacters = int.MaxValue;
        panel.gameObject.SetActive(true);
        next.gameObject.SetActive(false);
        skip.gameObject.SetActive(false);
        choices[0].GetComponentInChildren<TMP_Text>().text = first;
        choices[1].GetComponentInChildren<TMP_Text>().text = second;
        foreach (var choice in choices) choice.gameObject.SetActive(true);
        MenuInput.SelectFirst(choices[0]);
    }

    void Pick(int choice)
    {
        if (choose == null || Time.frameCount == lastInputFrame) return;
        lastInputFrame = Time.frameCount;
        var callback = choose;
        Clear();
        callback(choice);
    }

    void Next()
    {
        if (lines == null || Time.frameCount == lastInputFrame || PauseMenu.IsPaused) return;
        lastInputFrame = Time.frameCount;
        if (!fullyShown) { message.maxVisibleCharacters = int.MaxValue; fullyShown = true; return; }
        if (++index < lines.Length) Present();
        else Finish();
    }

    void Skip()
    {
        if (lines == null || !skip.gameObject.activeSelf) return;
        // Replay cues even when skipping seen dialogue.
        for (int i = index + 1; i < lines.Length; i++) lines[i].Cue?.Invoke();
        if (skipped == null) { Finish(); return; }
        var callback = skipped;
        PlayerPrefs.SetInt(seenKey, 1);
        Clear();
        callback();
    }

    void Finish()
    {
        var callback = complete;
        PlayerPrefs.SetInt(seenKey, 1);
        Clear();
        callback?.Invoke();
    }

    public void Clear()
    {
        choose = null;
        lines = null;
        complete = skipped = null;
        backdrop.gameObject.SetActive(false);
        panel.anchorMin = panel.anchorMax = new Vector2(.5f, 0f);
        panel.anchoredPosition = new Vector2(0, MobilePlatform.Active ? MobilePanelBottomY : PanelBottomY);
        panel.gameObject.SetActive(false);
    }

    public void Subtitle(string text, float seconds = 3f)
    {
        subtitle.text = text;
        subtitleLeft = seconds;
        subtitleBacking.gameObject.SetActive(seconds > 0);
    }

    void Update()
    {
        if (PauseMenu.IsPaused) return;
        if (subtitleLeft > 0 && (subtitleLeft -= Time.unscaledDeltaTime) <= 0) subtitleBacking.gameObject.SetActive(false);
        if (choose != null) MenuInput.KeepSelection(choices[0]);
        if (lines == null) return;
        MenuInput.KeepSelection(next);
        if (!fullyShown)
        {
            reveal += 52 * Time.unscaledDeltaTime;
            message.maxVisibleCharacters = (int)reveal;
            fullyShown = reveal >= message.textInfo.characterCount;
        }
        if (Keyboard.current?.enterKey.wasPressedThisFrame == true &&
            UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject == null) Next();
    }
}
