using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static DeliveryStoryView;

public sealed partial class DeliveryStory
{
    const string FrogSpeaker = "中正奶蛙/a咖新老闆";
    enum EndingBeat { None, LookDown, FakeFight, Quiz, Feed, Taste, Laugh, Aftermath }
    EndingBeat endingBeat;
    DeliveryFrog frog;
    RectTransform fakeFightTitle;
    AudioSource endingAudio;
    DeliveryFinalQuiz finalQuiz;
    float stomachAt;
    float endingClock;
    Vector3 frogGround, frogOutward;

    internal void BeginFrogEnding()
    {
        DeliveryMusic.SetEndingCue(DeliveryMusic.EndingCue.Reveal);
        view.Subtitle("",0);
        // Hide all traffic, pedestrians, and delivery encounters so no NPC blocks the frog cutscene.
        if (!hiddenTraffic) hiddenTraffic = TrafficSystem.Instance;
        if (hiddenTraffic) hiddenTraffic.HideForCutscene();
        frogOutward = DeliveryRoute.CsieOutward;
        frogGround = Ground(DeliveryRoute.CsieEntrance + frogOutward*1.10f);
        frog = new DeliveryFrog(frogGround,Quaternion.LookRotation(frogOutward));
        endingAudio = frog.Root.AddComponent<AudioSource>();
        endingAudio.playOnAwake = false;
        OpenStoryCamera();
        dialogueCamera.fieldOfView = 43f;
        SetEndingBeat(EndingBeat.LookDown);
        FrameFrog(0);
    }

    void SetEndingBeat(EndingBeat beat)
    {
        endingBeat = beat;
        endingClock = 0f;
    }

    void FrameFrog(float reveal)
    {
        Vector3 side = Vector3.Cross(Vector3.up,frogOutward);
        Vector3 eye = frogGround + frogOutward * Mathf.Lerp(5.2f,3.8f,reveal) +
            Vector3.up * Mathf.Lerp(2.1f,1.52f,reveal) + side * .72f;
        Vector3 lookAt = frogGround + Vector3.up * Mathf.Lerp(5.6f,.23f,reveal);
        dialogueCamera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(lookAt-eye));
    }

    void FrameLaugh(float seconds)
    {
        Vector3 side = Vector3.Cross(Vector3.up,frogOutward);
        float fall = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.45f,1.38f,seconds)) *
            (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(2.30f,frog.LaughDuration,seconds)));
        // Move around to the side so the frog's feet do not cover its face when it lands on its back.
        Vector3 eye = frogGround + frogOutward * Mathf.Lerp(3.8f,.48f,fall) +
            Vector3.up * Mathf.Lerp(1.52f,2.58f,fall) + side * Mathf.Lerp(.72f,3.25f,fall);
        Vector3 lookAt = frogGround + Vector3.up*Mathf.Lerp(.23f,.36f,fall) - frogOutward*(.51f*fall);
        dialogueCamera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(lookAt-eye));
    }

    void UpdateFrogEnding()
    {
        if (endingBeat == EndingBeat.None) return;
        endingClock += Mathf.Min(Time.unscaledDeltaTime,.07f);
        switch (endingBeat)
        {
            case EndingBeat.LookDown:
                FrameFrog(Mathf.SmoothStep(0,1,Mathf.Clamp01((endingClock-.4f)/1.1f)));
                if (endingClock >= 1.5f) RevealFrog();
                break;
            case EndingBeat.FakeFight:
                if (endingClock >= 1.65f) IntroduceQuiz();
                break;
            case EndingBeat.Feed:
                if (stomachAt > 0 && endingClock >= stomachAt)
                {
                    stomachAt = 0;
                    PlayEndingSound("FrogEnding/Stomach",.65f);
                }
                if (Keyboard.current?.eKey.wasPressedThisFrame == true) FeedFrog();
                break;
            case EndingBeat.Taste:
                frog.Taste(endingClock);
                if (endingClock >= frog.EatDuration)
                {
                    SetEndingBeat(EndingBeat.Laugh);
                    PlayEndingSound("FrogEnding/Laugh",.8f);
                }
                break;
            case EndingBeat.Laugh:
                frog.Laugh(endingClock);
                FrameLaugh(endingClock);
                if (endingClock >= frog.LaughDuration) ShowPriceUpdate();
                break;
        }
    }

    void RevealFrog()
    {
        SetEndingBeat(EndingBeat.Aftermath);
        view.Say("FrogReveal", new Line[]
        {
            new("主角","你就是那個叫我維持最佳配送速度的？"),
            new("奶蛙","呱。", () => PlayEndingSound("FrogEnding/Croak",.65f)),
            new("手機自動傳訊","您好，餐點放門口就好"),
            new("主角","……你就站在這裡欸")
        }, ShowFakeFight);
    }

    void ShowFakeFight()
    {
        DeliveryMusic.SetEndingCue(DeliveryMusic.EndingCue.Silence);
        SetEndingBeat(EndingBeat.FakeFight);
        var band = view.Block(view.Root, "最終對決", new(.5f, .15f), Vector2.zero, new(1160, 108), UiKit.Asphalt);
        UiKit.Slice(band, 14f);
        fakeFightTitle = band.rectTransform;
        var hazard = UiKit.Picture(fakeFightTitle, "下緣", UiKit.Hazard, UiKit.Red, Vector2.zero, Vector2.zero);
        hazard.type = Image.Type.Tiled;
        hazard.rectTransform.anchorMin = new Vector2(0f, 0f);
        hazard.rectTransform.anchorMax = new Vector2(1f, 0f);
        hazard.rectTransform.pivot = new Vector2(.5f, 0f);
        hazard.rectTransform.sizeDelta = new Vector2(-24f, 14f);
        var intro = view.Label(fakeFightTitle, "對手名稱", Center, new(0, 7), new(1100, 78), 44, UiKit.Yellow);
        intro.alignment = TMPro.TextAlignmentOptions.Center;
        intro.text = DeliveryFinalQuiz.Title;
        PlayEndingSound("BossAudio/Delivery1",.34f);
    }

    void IntroduceQuiz()
    {
        // Delivery1 is a full music clip. Its title sting must end before Frog resumes.
        endingAudio.Stop();
        endingAudio.clip = null;
        Destroy(fakeFightTitle.gameObject);
        fakeFightTitle = null;
        DeliveryMusic.SetEndingCue(DeliveryMusic.EndingCue.Aftermath);
        SetEndingBeat(EndingBeat.Quiz);
        view.Say("FrogQuizIntro", new Line[]
        {
            new("手機自動傳訊","交餐前，請先通過三題資格考"),
            new("主角","我是來送餐的，不是來補考的"),
            new("奶蛙","呱。", () => PlayEndingSound("FrogEnding/Croak",.65f))
        }, BeginFinalQuiz, StartActionLabel);
    }

    void BeginFinalQuiz()
    {
        view.Clear();
        if (!finalQuiz) finalQuiz = gameObject.AddComponent<DeliveryFinalQuiz>();
        finalQuiz.Begin(view, OfferMeal);
    }

    void OfferMeal()
    {
        frog.ShowMeal();
        SetEndingBeat(EndingBeat.Feed);
        view.Say("FrogFeed",new Line[]
        {
            new("手機自動傳訊","恭喜收餐資格審核通過"),
            new("奶蛙","呱。", () =>
            {
                PlayEndingSound("FrogEnding/Croak",.65f);
                stomachAt = endingClock + .45f;
            })
        },FeedFrog,"把豬排給他");
    }

    void FeedFrog()
    {
        if (endingBeat != EndingBeat.Feed) return;
        stomachAt = 0;
        endingAudio.Stop();
        view.Clear();
        SetEndingBeat(EndingBeat.Taste);
    }

    void ShowPriceUpdate()
    {
        DeliveryMusic.SetEndingCue(DeliveryMusic.EndingCue.Aftermath);
        SetEndingBeat(EndingBeat.Aftermath);
        view.Say("FrogPrice",new Line[]
        {
            new(FrogSpeaker,"哈哈哈哈哈哈！"),
            new("主角","所以你自己漲價、自己下單，還催我？"),
            new("a咖菜單更新","<color=#FFC059>120 元黃金炸豬排回歸、價格調降！</color>"),
            new("主角","你先按確認收餐。")
        },ShowNextOrder,"完成配送");
    }

    void ShowNextOrder()
    {
        CloseActor();
        ClearFrogEnding();
        DeliveryMusic.SetEndingCue(DeliveryMusic.EndingCue.Clear);
        view.Say("FrogNextOrder",new Line[]
        {
            new("外送完成","餐點成功送達資工館!")
        },() => view.ChapterCard("Credits",new Line("","the end"),run.FinishDelivery));
    }

    void PlayEndingSound(string resource,float volume)
    {
        endingAudio.Stop();
        endingAudio.clip = Resources.Load<AudioClip>(resource);
        endingAudio.volume = volume;
        if (endingAudio.clip) endingAudio.Play();
    }

    void ClearFrogEnding()
    {
        if (finalQuiz) finalQuiz.Close();
        stomachAt = 0;
        SetEndingBeat(EndingBeat.None);
        if (fakeFightTitle) Destroy(fakeFightTitle.gameObject);
        fakeFightTitle = null;
        if (endingAudio) endingAudio.Stop();
        frog?.Dispose();
        endingAudio = null;
        frog = null;
    }
}
