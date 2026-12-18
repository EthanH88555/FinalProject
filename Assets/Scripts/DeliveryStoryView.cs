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
    // the scooter, the boss race); every other line keeps 下一句 (2026/12/18, asked for). Only the first, the order
    // before riding to a咖, reads 開始遊戲; every later one reads 繼續遊戲 (2026/12/18, asked for).
    public const string StartGame = "開始遊戲";
    public const string ContinueGame = "繼續遊戲";
    public static readonly Color Paper = new(.97f,.95f,.89f);
    public static readonly Color Ink = new(.08f,.15f,.14f);
    public static readonly Color Accent = new(.65f,.23f,.16f);
    public static readonly Color Gold = new(1f,.75f,.35f);
    public RectTransform Root { get; private set; }
    public TMP_FontAsset Font { get; private set; }
    RectTransform panel;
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
    bool toGame;   // play follows this dialogue (its last line or skipTo starts it)
    string playLabel;   // 開始遊戲 / 繼續遊戲 on the button that jumps into play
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
        subtitleBacking = Block(Root,"騎乘字幕底板",new(.5f,0),new(0,195),new(740,86),new Color(.04f,.08f,.07f,.81f));
        subtitle = Label(subtitleBacking.transform, "騎乘字幕", new(.5f,.5f), Vector2.zero, new(710,82), 28, Paper);
        subtitle.alignment = TextAlignmentOptions.Center;
        subtitle.outlineWidth = .25f;
        subtitleBacking.gameObject.SetActive(false);
        backdrop = Block(Root,"章節黑幕",new(.5f,.5f),Vector2.zero,Vector2.zero,new Color(.025f,.036f,.032f));
        backdrop.rectTransform.anchorMin = Vector2.zero;
        backdrop.rectTransform.anchorMax = Vector2.one;
        backdrop.gameObject.SetActive(false);
        panel = Block(Root, "對話", new(.5f,0), new(0,179), new(1260,306), Ink).rectTransform;
        Block(panel, "Line", new(0,1), new(143,-61), new(218,3), Gold);
        speaker = Label(panel, "說話者", new(.5f,.5f), new(0,115), new(1188,49), 31, Gold);
        message = Label(panel, "台詞", new(.5f,.5f), new(0,26), new(1188,128), 37, Paper);
        next = MakeButton(panel, "下一句", new(483,-100), new(210,60), Next);
        skip = MakeButton(panel, StartGame, new(254,-100), new(210,60), Skip);
        choices = new[]
        {
            MakeButton(panel, "", new(-300,-100), new(540,68), () => Pick(0)),
            MakeButton(panel, "", new(300,-100), new(540,68), () => Pick(1))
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

    public Button MakeButton(Transform parent, string title, Vector2 pos, Vector2 size, Action select)
    {
        var fill = Block(parent,title,new(.5f,.5f),pos,size,Accent);
        fill.raycastTarget = true;
        var button = fill.gameObject.AddComponent<Button>();
        button.targetGraphic = fill;
        button.onClick.AddListener(() => { if (!PauseMenu.IsPaused) select(); });
        var label = Label(fill.transform,"Label",new(.5f,.5f),Vector2.zero,size,25,Paper);
        label.text = title;
        label.alignment = TextAlignmentOptions.Center;
        return button;
    }

    // skipTo: where 開始遊戲／繼續遊戲 goes when the dialogue is followed by more story before play (a choice, a title card); it
    // starts the game directly (2026/12/18, asked for). Without it, skipping ends the dialogue like its last line.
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
        toGame = skipTo != null || lastButton == StartGame || lastButton == ContinueGame;
        playLabel = lastButton == StartGame ? StartGame : ContinueGame;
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
        panel.anchoredPosition = new Vector2(0,450);
    }

    void Present()
    {
        var line = lines[index];
        speaker.text = line.Speaker;
        message.text = line.Text;
        next.GetComponentInChildren<TMP_Text>().text = index == lines.Length-1 && finalAction != null ? finalAction : "下一句";
        // Before play: while story is left (more lines, or a choice / title card after them) 開始遊戲／繼續遊戲 sits beside
        // 下一句 and jumps straight into play; on the last line only that button is left (2026/12/18, asked for). The ending has no play
        // after it and keeps 跳過已讀 for dialogues already seen.
        skip.gameObject.SetActive(toGame ? index < lines.Length-1 || skipped != null : PlayerPrefs.GetInt(seenKey) == 1);
        skip.GetComponentInChildren<TMP_Text>().text = toGame ? playLabel : "跳過已讀";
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
        speaker.text = "主角";
        message.text = prompt;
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
        // Cues (e.g. boss music) still run when replaying with skip.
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
        panel.anchoredPosition = new Vector2(0,179);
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
