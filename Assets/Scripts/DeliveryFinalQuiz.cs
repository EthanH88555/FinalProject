using System;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static DeliveryStoryView;

/// <summary>The three-question handoff exam. The run stays in Story throughout, including retries.</summary>
public sealed class DeliveryFinalQuiz : MonoBehaviour
{
    public const string Title = "最終對決｜資工館收餐資格考";
    public enum QuizState { Closed, Question, Correct, Wrong, Failed }
    public QuizState State { get; private set; }
    public int CurrentQuestion { get; private set; }

    readonly struct Question
    {
        public readonly string Prompt, Code;
        public readonly string[] Options;
        public readonly int Correct;
        public Question(string prompt, string code, int correct, params string[] options)
        { Prompt = prompt; Code = code; Correct = correct; Options = options; }
    }

    static readonly Question[] Questions =
    {
        new("以下程式片段會發生什麼事？",
            "int i = 0;\n\nwhile (i<3){\n    printf(\"%d\",i);\n}", 1,
            "印出 012，然後結束", "不斷印出 0，形成無限迴圈", "只印出一次 0，然後結束"),
        new("以下程式最後會印出什麼？",
            "int price = 180;\nint *p = &price;\n\n*p = 120;\n\nprintf(\"%d\", price);", 2,
            "180", "記憶體位址", "120"),
        new("請問王銘宏教授帥嗎？", "", 0, "帥", "不帥")
    };

    const int BurstCount = 18;
    const float FeedbackSeconds = .85f;
    static readonly Color CorrectColor = UiKit.Green;
    static readonly Color WrongColor = UiKit.Red;
    static readonly Vector2 BurstOrigin = new(0, -304);
    DeliveryStoryView view;
    RectTransform root, card, failed, codeBox, feedback;
    TMP_Text progress, prompt, code, feedbackText, controls;
    readonly Button[] answers = new Button[3];
    readonly Image[] shards = new Image[BurstCount];
    readonly Vector2[] velocities = new Vector2[BurstCount];
    Image flash, feedbackFill;
    RectTransform markA, markB;
    Button retry, home;
    Action passed;
    AudioSource sound;
    AudioClip correctSound, wrongSound;
    float feedbackClock;
    int inputFrame;

    public void Begin(DeliveryStoryView dialogue, Action onPassed)
    {
        view = dialogue;
        passed = onPassed;
        view.Clear();
        if (!root) Build();
        root.gameObject.SetActive(true);
        root.SetAsLastSibling();
        Restart();
    }

    void Build()
    {
        root = view.Rect(view.Root, "資工館收餐資格考", new(.5f, .5f), Vector2.zero, Vector2.zero);
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        var dim = root.gameObject.AddComponent<Image>();
        dim.color = UiKit.Scrim;

        var examImage = view.Block(root, "Exam", new(.5f, .5f), Vector2.zero, new(1400, 820), UiKit.Paper);
        UiKit.Slice(examImage, 6f);
        card = examImage.rectTransform;
        UiKit.TornEdge(card, UiKit.Paper);

        var title = Text(card, "Title", Title, new(-132, 344), new(1040, 64), 42, UiKit.Ink);
        title.alignment = TextAlignmentOptions.MidlineLeft;
        var chip = view.Block(card, "ProgressChip", new(.5f, .5f), new(MobilePlatform.Active ? 440 : 552, 344), new(200, 48), UiKit.Asphalt);   // clear of the touch pause button
        UiKit.Slice(chip, 8f);
        progress = Text(chip.transform, "Progress", "", Vector2.zero, new(184, 44), 24, UiKit.Yellow);

        var dash = UiKit.DashLine(card, UiKit.Fade(UiKit.InkSoft, .35f));
        dash.rectTransform.anchorMin = dash.rectTransform.anchorMax = new Vector2(.5f, .5f);
        dash.rectTransform.anchoredPosition = new Vector2(0, 296);
        dash.rectTransform.sizeDelta = new Vector2(1304, 4);

        prompt = Text(card, "Question", "", new(0, 236), new(1304, 68), 36, UiKit.Ink);
        var codePanel = view.Block(card, "CodePanel", new(.5f, .5f), new(-316, -24), new(672, 412), UiKit.Asphalt);
        UiKit.Slice(codePanel, 14f);
        codeBox = codePanel.rectTransform;
        code = Text(codeBox, "C", "", Vector2.zero, new(608, 352), 28, UiKit.OnDark);
        code.richText = false; // C's < comparison must remain literal text.
        code.alignment = TextAlignmentOptions.TopLeft;
        code.lineSpacing = 8f;

        for (int i = 0; i < answers.Length; i++)
        {
            int index = i;
            answers[i] = Button(card, "", Vector2.zero, new(570, 96), () => Submit(index), secondary: true);
            answers[i].name = "Answer" + i;
            answers[i].GetComponentInChildren<TMP_Text>().alignment = TextAlignmentOptions.MidlineLeft;
        }
        controls = Text(card, "Controls", "滑鼠點選／方向鍵選擇／Enter 確認／手把 A 確認", new(0, -366), new(1304, 44), 22, UiKit.InkSoft);

        var failedImage = view.Block(root, "Fired", new(.5f, .5f), Vector2.zero, new(1120, 620), UiKit.Paper);
        UiKit.Slice(failedImage, 6f);
        failed = failedImage.rectTransform;
        UiKit.TornEdge(failed, UiKit.Paper);
        var hazard = UiKit.Picture(failed, "Hazard", UiKit.Hazard, UiKit.Red, Vector2.zero, Vector2.zero);
        hazard.type = Image.Type.Tiled;
        hazard.rectTransform.anchorMin = new Vector2(0f, 1f);
        hazard.rectTransform.anchorMax = new Vector2(1f, 1f);
        hazard.rectTransform.pivot = new Vector2(.5f, 1f);
        hazard.rectTransform.sizeDelta = new Vector2(-12f, 24f);
        Text(failed, "Title", "YOU ARE FIRED!", new(0, 142), new(1024, 112), 72, WrongColor);
        var failedDash = UiKit.DashLine(failed, UiKit.Fade(UiKit.InkSoft, .35f));
        failedDash.rectTransform.anchorMin = failedDash.rectTransform.anchorMax = new Vector2(.5f, .5f);
        failedDash.rectTransform.anchoredPosition = new Vector2(0, 62);
        failedDash.rectTransform.sizeDelta = new Vector2(960, 4);
        Text(failed, "Reason", "收餐資格考未通過。", new(0, -8), new(1024, 72), 36, UiKit.Ink);
        retry = Button(failed, "重考", new(-236, -172), new(420, 86), Restart, secondary: false);
        home = Button(failed, "回首頁", new(236, -172), new(420, 86), ReturnHome, secondary: true);

        flash = view.Block(root, "AnswerFlash", new(.5f, .5f), Vector2.zero, Vector2.zero, Color.clear);
        flash.rectTransform.anchorMin = Vector2.zero;
        flash.rectTransform.anchorMax = Vector2.one;
        feedbackFill = view.Block(root, "AnswerFeedback", new(.5f, .5f), BurstOrigin, new(460, 96), CorrectColor);
        UiKit.Slice(feedbackFill, 14f);
        feedback = feedbackFill.rectTransform;
        feedbackText = Text(feedback, "Result", "", new(32, 0), new(320, 88), 54, UiKit.OnDark);
        markA = view.Block(feedback, "MarkA", new(.5f, .5f), Vector2.zero, new(30, 9), UiKit.OnDark).rectTransform;
        markB = view.Block(feedback, "MarkB", new(.5f, .5f), Vector2.zero, new(60, 9), UiKit.OnDark).rectTransform;
        for (int i = 0; i < shards.Length; i++)
            shards[i] = view.Block(root, "AnswerSpark", new(.5f, .5f), BurstOrigin, new(9, 17), UiKit.Yellow);
        sound = gameObject.AddComponent<AudioSource>();
        sound.playOnAwake = false;
        sound.spatialBlend = 0;
        sound.volume = .4f;
        sound.priority = 80;
        correctSound = Tone(true);
        wrongSound = Tone(false);
    }

    TMP_Text Text(Transform parent, string name, string text, Vector2 pos, Vector2 size, float points, Color color)
    {
        var label = view.Label(parent, name, new(.5f, .5f), pos, size, points, color);
        label.text = text;
        label.alignment = TextAlignmentOptions.Center;
        return label;
    }

    Button Button(Transform parent, string title, Vector2 pos, Vector2 size, Action action, bool secondary = false)
    {
        var button = view.MakeButton(parent, title, pos, size, action, secondary, onDark: false);
        var label = button.GetComponentInChildren<TMP_Text>();
        label.fontSize = 30;
        label.rectTransform.sizeDelta = ((RectTransform)button.transform).sizeDelta - new Vector2(48, 10);
        return button;
    }

    void Restart()
    {
        if (PauseMenu.IsPaused) return;
        CurrentQuestion = 0;
        failed.gameObject.SetActive(false);
        card.gameObject.SetActive(true);
        ResetEffects();
        PresentQuestion();
    }

    void PresentQuestion()
    {
        State = QuizState.Question;
        controls.gameObject.SetActive(true);
        inputFrame = Time.frameCount;
        var question = Questions[CurrentQuestion];
        bool hasCode = question.Code.Length > 0;
        progress.text = $"第 {CurrentQuestion + 1}／3 題";
        prompt.text = question.Prompt;
        prompt.alignment = hasCode ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Center;
        prompt.fontSize = hasCode ? 36 : 40;
        prompt.rectTransform.anchoredPosition = new Vector2(0, hasCode ? 236 : 168);
        codeBox.gameObject.SetActive(hasCode);
        code.text = question.Code;
        for (int i = 0; i < answers.Length; i++)
        {
            var button = answers[i];
            button.gameObject.SetActive(i < question.Options.Length);
            if (i >= question.Options.Length) continue;
            button.interactable = true;
            var rt = (RectTransform)button.transform;
            rt.anchoredPosition = hasCode ? new(367, 106 - i * 130) : new(0, 34 - i * 138);
            rt.sizeDelta = hasCode ? new(570, 96) : new(920, 108);
            var label = button.GetComponentInChildren<TMP_Text>();
            label.rectTransform.sizeDelta = rt.sizeDelta - new Vector2(48, 10);
            label.text = $"{(char)('A' + i)}　{question.Options[i]}";
            var navigation = button.navigation;
            navigation.mode = Navigation.Mode.Explicit;
            navigation.selectOnUp = answers[(i + question.Options.Length - 1) % question.Options.Length];
            navigation.selectOnDown = answers[(i + 1) % question.Options.Length];
            button.navigation = navigation;
        }
        MenuInput.SelectFirst(answers[0]);
    }

    void Submit(int choice)
    {
        if (PauseMenu.IsPaused || State != QuizState.Question || Time.frameCount == inputFrame ||
            choice < 0 || choice >= Questions[CurrentQuestion].Options.Length) return;
        inputFrame = Time.frameCount;
        bool correct = choice == Questions[CurrentQuestion].Correct;
        State = correct ? QuizState.Correct : QuizState.Wrong;
        controls.gameObject.SetActive(false);
        foreach (var button in answers) button.interactable = false;
        feedbackClock = 0;
        feedback.gameObject.SetActive(true);
        feedbackFill.color = correct ? CorrectColor : WrongColor;
        feedbackText.text = correct ? "答對！" : "答錯！";
        markA.sizeDelta = new(correct ? 28 : 58, 9);
        markB.sizeDelta = new(58, 9);
        markA.anchoredPosition = correct ? new(-158, -4) : new(-146, 0);
        markB.anchoredPosition = correct ? new(-134, 7) : new(-146, 0);
        markA.localRotation = Quaternion.Euler(0, 0, -45);
        markB.localRotation = Quaternion.Euler(0, 0, 45);
        for (int i = 0; i < shards.Length; i++)
        {
            float angle = i * Mathf.PI * 2 / shards.Length;
            velocities[i] = new Vector2(Mathf.Cos(angle) * (170 + i % 3 * 45), Mathf.Sin(angle) * 160 + 180);
            shards[i].rectTransform.anchoredPosition = BurstOrigin;
            shards[i].rectTransform.sizeDelta = correct ? new(9, 17) : new(20, 4);
            shards[i].color = correct ? (i % 2 == 0 ? UiKit.Yellow : CorrectColor) : WrongColor;
            shards[i].gameObject.SetActive(true);
        }
        flash.color = new Color(feedbackFill.color.r, feedbackFill.color.g, feedbackFill.color.b, .2f);
        sound.clip = correct ? correctSound : wrongSound;
        sound.Play();
    }

    void Update()
    {
        if (State == QuizState.Closed || PauseMenu.IsPaused || !Application.isFocused) return;
        if (State == QuizState.Question) { MenuInput.KeepSelection(answers[0]); return; }
        if (State == QuizState.Failed) { MenuInput.KeepSelection(retry); return; }
        feedbackClock += Mathf.Min(Time.unscaledDeltaTime, .08f);
        float t = feedbackClock;
        var color = flash.color;
        color.a = .2f * Mathf.Clamp01(1 - t / .4f);
        flash.color = color;
        feedback.localScale = Vector3.one * (1 + .12f * Mathf.Sin(Mathf.Clamp01(t / .35f) * Mathf.PI));
        if (State == QuizState.Wrong)
            card.anchoredPosition = new(Mathf.Sin(t * 66) * 14 * Mathf.Clamp01(1 - t / .55f), 0);
        for (int i = 0; i < shards.Length; i++)
        {
            shards[i].rectTransform.anchoredPosition = BurstOrigin + velocities[i] * t + Vector2.down * (210 * t * t);
            shards[i].rectTransform.localRotation = Quaternion.Euler(0, 0, i * 31 + t * 170);
            shards[i].canvasRenderer.SetAlpha(Mathf.Clamp01(1 - t / FeedbackSeconds));
        }
        if (t < FeedbackSeconds) return;
        bool correct = State == QuizState.Correct;
        ResetEffects();
        if (!correct)
        {
            State = QuizState.Failed;
            card.gameObject.SetActive(false);
            failed.gameObject.SetActive(true);
            MenuInput.SelectFirst(retry);
        }
        else if (++CurrentQuestion < Questions.Length) PresentQuestion();
        else
        {
            var callback = passed;
            Close();
            callback?.Invoke();
        }
    }

    void ResetEffects()
    {
        feedback.gameObject.SetActive(false);
        feedback.localScale = Vector3.one;
        card.anchoredPosition = Vector2.zero;
        flash.color = Color.clear;
        foreach (var shard in shards)
        {
            shard.gameObject.SetActive(false);
            shard.canvasRenderer.SetAlpha(1);
        }
        if (sound) sound.Stop();
    }

    void ReturnHome()
    {
        if (PauseMenu.IsPaused) return;
        Close();
        DeliveryMusic.SetEndingCue(DeliveryMusic.EndingCue.None);
        SceneManager.LoadScene("MainMenu");
    }

    public void Close()
    {
        State = QuizState.Closed;
        passed = null;
        if (root) { ResetEffects(); root.gameObject.SetActive(false); }
    }

    static AudioClip Tone(bool success)
    {
        // Precomputed once; ordinary AudioSource playback also works in WebGL.
        const int rate = 22050;
        const float seconds = .42f;
        var samples = new float[(int)(rate * seconds)];
        for (int i = 0; i < samples.Length; i++)
        {
            float t = i / (float)rate;
            int note = Mathf.Min(2, (int)(t / .14f));
            float frequency = success ? note == 0 ? 659.25f : note == 1 ? 830.61f : 987.77f : 170 - t * 110;
            float envelope = success ? Mathf.Sin(Mathf.PI * ((t % .14f) / .14f)) : Mathf.Sin(Mathf.PI * t / seconds);
            samples[i] = .5f * envelope * (Mathf.Sin(t * frequency * 2 * Mathf.PI) + .15f * Mathf.Sin(t * frequency * 4 * Mathf.PI));
        }
        var clip = AudioClip.Create(success ? "QuizCorrect" : "QuizWrong", samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    void OnDestroy()
    {
        if (sound) sound.Stop();
        if (root) Destroy(root.gameObject);
        if (correctSound) Destroy(correctSound);
        if (wrongSound) Destroy(wrongSound);
    }
}
