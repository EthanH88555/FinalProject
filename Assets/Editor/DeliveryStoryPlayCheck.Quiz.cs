using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

static partial class DeliveryStoryPlayCheck
{
    static DeliveryFinalQuiz finalQuizCheck;
    static int wrongQuestion;
    static bool lastAnswerCorrect;
    static readonly int[] QuizSolutions = { 1, 2, 0 };
    static readonly string[] QuizPrompts = { "以下程式片段會發生什麼事？", "以下程式最後會印出什麼？", "請問王銘宏教授帥嗎？" };

    static void CheckQuizMusic()
    {
        CheckMusic("Frog");
        var sting = Resources.Load<AudioClip>("BossAudio/Delivery1");
        var music = Resources.LoadAll<AudioClip>("Music");
        int playing = 0;
        bool stingPlaying = false;
        foreach (var source in Object.FindObjectsByType<AudioSource>())
        {
            if (source.isPlaying && source.clip == sting) stingPlaying = true;
            if (source.isPlaying && System.Array.IndexOf(music,source.clip) >= 0) playing++;
        }
        Check(!stingPlaying,"The showdown sting is stopped before quiz music resumes");
        Check(playing == 1,"Exactly one background music source plays during the quiz and retries");
    }

    static void CheckQuizFrozen()
    {
        Check(run.Phase == DeliveryPhase.Story && Time.timeScale == 0 && !GameProgress.Finished &&
            run.Remaining == handedOffTime && PlayerStats.Deliveries == handedOffMeals,
            "Exam and retry preserve the delivery timer, meals and incomplete result");
    }

    static void CheckQuizLayout()
    {
        foreach (var text in Read<RectTransform>(finalQuizCheck,"root").GetComponentsInChildren<TMP_Text>())
        {
            text.ForceMeshUpdate();
            foreach (char ch in text.text) if (!char.IsWhiteSpace(ch)) CheckGlyph(text.font,ch);
            Check(text.preferredHeight <= text.rectTransform.rect.height + 1,
                $"Exam text fits: {text.name} ({text.preferredHeight:F1}/{text.rectTransform.rect.height:F1})");
        }
    }

    static void ContinueQuizCheck()
    {
        if (step == 70)
        {
            Check(finalQuizCheck && finalQuizCheck.State == DeliveryFinalQuiz.QuizState.Question, "Exam is waiting for an answer");
            CheckQuizMusic();
            int q = finalQuizCheck.CurrentQuestion;
            Check(Read<TMP_Text>(finalQuizCheck,"prompt").text == QuizPrompts[q], "The selected question matches the approved script");
            var buttons = Read<Button[]>(finalQuizCheck,"answers");
            int count = q == 2 ? 2 : 3;
            for (int i = 0; i < buttons.Length; i++)
                Check(buttons[i].gameObject.activeSelf == (i < count), "The question exposes exactly its answer options");
            var code = Read<TMP_Text>(finalQuizCheck,"code");
            if (q == 0) Check(!code.richText && code.text == "int i = 0;\n\nwhile (i<3){\n    printf(\"%d\",i);\n}",
                "The infinite-loop code displays the literal less-than sign and exact approved formatting");
            if (q == 1) Check(code.text == "int price = 180;\nint *p = &price;\n\n*p = 120;\n\nprintf(\"%d\", price);",
                "The pointer code preserves the approved assignments");
            if (q == 2) Check(buttons[0].GetComponentInChildren<TMP_Text>().text.EndsWith("帥") &&
                buttons[1].GetComponentInChildren<TMP_Text>().text.EndsWith("不帥"), "The final question has the specified two options");
            CheckQuizLayout();
            CheckQuizFrozen();
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work+$"exam-question-{q+1}.png"));
            step = 71;
            Wait(.2);
        }
        else if (step == 71)
        {
            int q = finalQuizCheck.CurrentQuestion;
            lastAnswerCorrect = q != wrongQuestion;
            int answer = lastAnswerCorrect ? QuizSolutions[q] : q == 2 ? 1 : 0;
            var buttons = Read<Button[]>(finalQuizCheck,"answers");
            if (MobileTest)
            {
                var events = EventSystem.current;
                var pointer = new PointerEventData(events) { pointerId = 78, position = buttons[answer].transform.position };
                var hits = new System.Collections.Generic.List<RaycastResult>();
                events.RaycastAll(pointer,hits);
                Check(hits.Count > 0 && hits[0].gameObject.GetComponentInParent<Button>() == buttons[answer],
                    "The quiz answer is reachable by touch without a riding-control overlay");
                ExecuteEvents.Execute(buttons[answer].gameObject,pointer,ExecuteEvents.pointerClickHandler);
            }
            else if (wrongQuestion == 99 && q == 2)
            {
                testPad = InputSystem.AddDevice<Gamepad>();
                EventSystem.current.SetSelectedGameObject(buttons[answer].gameObject);
                InputSystem.QueueStateEvent(testPad,new GamepadState().WithButton(GamepadButton.South));
            }
            else buttons[answer].onClick.Invoke();
            step = 72;
            Wait(.18);
        }
        else if (step == 72)
        {
            Check(finalQuizCheck.State == (lastAnswerCorrect ? DeliveryFinalQuiz.QuizState.Correct : DeliveryFinalQuiz.QuizState.Wrong),
                lastAnswerCorrect ? "Correct answer triggers positive feedback" : "Wrong answer triggers negative feedback");
            RemoveTestInput();
            var sound = Read<AudioSource>(finalQuizCheck,"sound");
            Check(sound.isPlaying && sound.clip.name == (lastAnswerCorrect ? "QuizCorrect" : "QuizWrong"),
                "The answer feedback plays its matching sound");
            var feedback = Read<RectTransform>(finalQuizCheck,"feedback");
            var flash = Read<Image>(finalQuizCheck,"flash");
            Check(feedback.gameObject.activeInHierarchy && flash.color.a > 0 &&
                Read<TMP_Text>(finalQuizCheck,"feedbackText").text == (lastAnswerCorrect ? "答對！" : "答錯！"),
                "The answer feedback has a visible stamp and flash");
            Check(!Read<TMP_Text>(finalQuizCheck,"controls").gameObject.activeSelf,
                "The feedback stamp does not overlap the input hint");
            var shards = Read<Image[]>(finalQuizCheck,"shards");
            Check(System.Array.TrueForAll(shards,s=>s.gameObject.activeInHierarchy), "The answer feedback emits its particle burst");
            if (!lastAnswerCorrect) Check(Read<RectTransform>(finalQuizCheck,"card").anchoredPosition != Vector2.zero,
                "A wrong answer shakes the exam panel");
            float clock = Read<float>(finalQuizCheck,"feedbackClock");
            var pause = Object.FindAnyObjectByType<PauseMenu>();
            pause.Pause();
            Call(finalQuizCheck,"Update");
            Check(PauseMenu.IsPaused && Read<float>(finalQuizCheck,"feedbackClock") == clock,
                "Pausing also freezes answer feedback");
            pause.Resume();
            CheckQuizFrozen();
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work+(lastAnswerCorrect ? "exam-correct.png" : "exam-wrong.png")));
            step = 73;
            Wait(.95);
        }
        else if (step == 73)
        {
            CheckQuizFrozen();
            if (!lastAnswerCorrect)
            {
                Check(finalQuizCheck.State == DeliveryFinalQuiz.QuizState.Failed &&
                    Read<RectTransform>(finalQuizCheck,"failed").gameObject.activeInHierarchy && !view.Talking,
                    "Each question can lead to the local YOU ARE FIRED screen without ending delivery");
                CheckQuizLayout();
                ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work+"exam-fired.png"));
                step = 74;
                Wait(.2);
            }
            else if (finalQuizCheck.State == DeliveryFinalQuiz.QuizState.Closed)
            {
                Check(wrongQuestion == 99 && Read<string>(view,"seenKey") == "DeliveryStory.FrogFeed", "Only three correct answers unlock the meal handoff");
                var lines = Read<DeliveryStoryView.Line[]>(view,"lines");
                Check(lines.Length == 2 && lines[0].Text == "恭喜收餐資格審核通過" && lines[1].Text == "呱。",
                    "Passing preserves the user's two edited success lines");
                for (int i=0;i<2 && Read<int>(view,"index")<1;i++) ReadDialogue(1);
                step = 75;
                Wait(.6);
            }
            else { step = 70; Wait(.15); }
        }
        else if (step == 74)
        {
            if (mode == "quiz-home")
            {
                Read<Button>(finalQuizCheck,"home").onClick.Invoke();
                step = 79;
                Wait(1);
                return;
            }
            Read<Button>(finalQuizCheck,"retry").onClick.Invoke();
            Check(finalQuizCheck.State == DeliveryFinalQuiz.QuizState.Question && finalQuizCheck.CurrentQuestion == 0,
                "Retry starts at question one in the same ending");
            CheckQuizFrozen();
            wrongQuestion++;
            if (wrongQuestion == 3) wrongQuestion = 99;
            step = 70;
            Wait(.2);
        }
        else if (step == 75)
        {
            Check(Read<AudioSource>(story,"endingAudio").clip.name == "Stomach", "Passing the exam leads to the frog's croak and stomach sound");
            ReadDialogue();
            step = 17;
            Wait(1.09);
        }
        else if (step == 79)
        {
            if (!Object.FindAnyObjectByType<MainMenu>()) return;
            Check(!DeliveryRun.Instance && Time.timeScale == 1 && !AudioListener.pause && !PauseMenu.IsPaused,
                "Return home unloads the exam and restores menu time and audio");
            CheckMusic("Menu");
            End("PASS exam failure-to-home flow");
        }
    }
}
