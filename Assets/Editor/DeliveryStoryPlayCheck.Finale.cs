using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

static partial class DeliveryStoryPlayCheck
{
    static Gamepad testPad;
    static Keyboard testKeyboard;
    static float handedOffTime;
    static int handedOffMeals;
    static Transform frogMotion, cutletBone;
    static Quaternion standing;
    static Vector3 servedCutlet;

    static void RemoveTestInput()
    {
        if (testPad != null && testPad.added) InputSystem.RemoveDevice(testPad);
        if (testKeyboard != null && testKeyboard.added) InputSystem.RemoveDevice(testKeyboard);
        testPad = null;
        testKeyboard = null;
    }

    static void QueueInteractionInput()
    {
        if (MobileTest)
        {
            var button = GameObject.Find("InteractButton");
            if (step == 7)
            {
                Check(!button, "No touch handoff button outside the delivery zone");
                return;
            }
            Check(button && MobileInput.CanInteract, "Touch interaction is visible in " + run.Phase);
            var events = UnityEngine.EventSystems.EventSystem.current;
            var pointer = new UnityEngine.EventSystems.PointerEventData(events)
            {
                pointerId = 77, position = button.transform.position
            };
            var hits = new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
            events.RaycastAll(pointer, hits);
            Check(hits.Count > 0 && hits[0].gameObject == button, "Interaction wins the UI raycast");
            var control = button.GetComponent<MobilePointer>();
            control.OnPointerDown(pointer);
            control.OnPointerUp(pointer);
            return;
        }
        if (mode == "full-keyboard")
        {
            testKeyboard = InputSystem.AddDevice<Keyboard>();
            InputSystem.QueueStateEvent(testKeyboard,new KeyboardState(Key.E));
        }
        else
        {
            testPad = InputSystem.AddDevice<Gamepad>();
            InputSystem.QueueStateEvent(testPad,new GamepadState().WithButton(GamepadButton.South));
        }
    }

    static partial void ContinueEndingCheck()
    {
        if (step >= 70 && step <= 79) { ContinueQuizCheck(); return; }
        if (step == 8)
        {
            RemoveTestInput();
            Check(run.Phase == DeliveryPhase.Story && Time.timeScale == 0 && !GameProgress.InLevel && !GameProgress.Finished,
                "Pressing the handoff control at the main doors starts the ending and freezes delivery");
            Check(!TrafficSystem.Instance || !TrafficSystem.Instance.gameObject.activeSelf,
                "Traffic and NPCs are hidden during the frog ending");
            var frogRoot = GameObject.Find("奶蛙｜資工某");
            var clips = Resources.LoadAll<AnimationClip>("FrogEnding/FrogPerformer");
            var eat = System.Array.Find(clips,clip => clip.name == "EatPork");
            var laugh = System.Array.Find(clips,clip => clip.name == "LaughAndFall");
            Check(frogRoot && eat && laugh && eat.length > 2 && laugh.length > 3 &&
                  frogRoot.GetComponentInChildren<SkinnedMeshRenderer>(),
                "The Blender frog is on set with separate eating and falling clips");
            var rig = frogRoot.GetComponentsInChildren<Transform>(true);
            cutletBone = System.Array.Find(rig,bone => bone.name == "Cutlet");
            frogMotion = System.Array.Find(rig,bone => bone.name == "Motion");
            Check(cutletBone && frogMotion,"The imported clips have their prop and body bones");
            servedCutlet = cutletBone.position;
            standing = frogMotion.rotation;
            handedOffTime = run.Remaining;
            handedOffMeals = PlayerStats.Deliveries;
            step = 9;
            Wait(1.85);
        }
        else if (step == 9)
        {
            if (!view.Talking) return;
            CheckMusic("Frog");
            var camera = Read<Camera>(story,"dialogueCamera");
            Vector3 frog = GameObject.Find("奶蛙｜資工某").transform.position + Vector3.up*.85f;
            Vector3 image = camera.WorldToViewportPoint(frog);
            Check(image.z>0 && image.x>.2f && image.x<.8f && image.y>.39f && image.y<.8f &&
                  !Physics.Linecast(camera.transform.position,frog,~0,QueryTriggerInteraction.Ignore),
                "The reveal camera frames the frog above the dialogue box with a clear sightline");
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work+"frog-entrance.png"));
            if (mode == "chapters") { End("PASS stages 1–3 to frog reveal"); return; }
            step = 10;
            Wait(.25);
        }
        else if (step == 10)
        {
            ReadDialogue();
            var title = Read<RectTransform>(story,"fakeFightTitle");
            Call(DeliveryMusic.Instance,"Update");
            var musicSources = Read<AudioSource[]>(DeliveryMusic.Instance,"sources");
            Check(DeliveryMusic.Instance.CurrentTrack == null &&
                  System.Array.TrueForAll(musicSources,s => !s.isPlaying),"Background music stops cleanly for the fake boss and frog sounds");
            Check(title && title.GetComponentInChildren<TMP_Text>().text == DeliveryFinalQuiz.Title &&
                  Read<AudioSource>(story,"endingAudio").clip.name == "Delivery1",
                "The exam showdown title plays the existing music sting");
            var stingClip = Read<AudioSource>(story,"endingAudio").clip;
            report += $"INFO Showdown music clip length: {stingClip.length:F2}s; title duration: 1.65s\n";
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work+"frog-fake-fight.png"));
            step = 11;
            Wait(1.95);
        }
        else if (step == 11)
        {
            if (!view.Talking) return;
            CheckQuizMusic();
            Check(run.Phase == DeliveryPhase.Story && !Read<RectTransform>(story,"fakeFightTitle") &&
                  Read<string>(view,"seenKey") == "DeliveryStory.FrogQuizIntro",
                "The showdown introduces the three-question exam before feeding");
            var intro = Read<DeliveryStoryView.Line[]>(view,"lines");
            Check(intro.Length == 3 && intro[0].Text == "交餐前，請先通過三題資格考" &&
                intro[1].Text == "我是來送餐的，不是來補考的" && intro[2].Text == "呱。",
                "The exam introduction preserves the user's edited lines");
            ReadDialogue();
            finalQuizCheck = run.GetComponent<DeliveryFinalQuiz>();
            wrongQuestion = 0;
            step = 70;
            Wait(.2);
        }
        else if (step == 17)
        {
            if (Read<float>(story, "endingClock") < 1.09f) return;
            Check(cutletBone.position.y > servedCutlet.y + .38f &&
                  GameObject.Find("PorkCutlet") && Time.timeScale == 0,
                "The authored eating animation lifts the actual cutlet to the frog's mouth");
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work+"frog-bite.png"));
            step = 12;
        }
        else if (step == 12)
        {
            if (Read<object>(story, "endingBeat").ToString() == "Taste") return;
            Check(Read<AudioSource>(story,"endingAudio").clip.name == "Laugh","Feeding starts the original frog laugh");
            step = 13;
        }
        else if (step == 13)
        {
            if (Read<float>(story, "endingClock") < 1.4f) return;
            Check(Quaternion.Angle(frogMotion.rotation,standing)>65 && GameObject.Find("PorkCutlet") == null,
                "The authored laugh tips the frog onto its back after the cutlet is eaten");
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work+"frog-laugh.png"));
            step = 14;
            Wait(2.48);
        }
        else if (step == 14)
        {
            if (!view.Talking) return;
            CheckMusic("Frog");
            Check(run.Remaining == handedOffTime && PlayerStats.Deliveries == handedOffMeals,
                "The finale leaves the timer and meal count exactly as they were at handoff");
            Check(Quaternion.Angle(frogMotion.rotation,standing)<4,"The frog returns to standing for the closing dialogue");
            for (int i = 0; i < 4 && Read<int>(view,"index") < 2; i++) ReadDialogue(1);
            Check(Read<int>(view,"index") == 2 && Read<TMP_Text>(view,"message").text ==
                "<color=#FFC059>120 元黃金炸豬排回歸、價格調降！</color>",
                "The entire price update is gold and ends with an exclamation mark");
            if (!Read<bool>(view,"fullyShown")) ReadDialogue(1);
            step = 54;
            Wait(.35);
        }
        else if (step == 54)
        {
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work+"frog-price-gold.png"));
            step = 55;
            Wait(.3);
        }
        else if (step == 55)
        {
            ReadDialogue();
            Check(run.Phase == DeliveryPhase.Won && GameProgress.Finished,"Feeding, price update and the end finish on the normal delivery result");
            Call(DeliveryMusic.Instance,"Update");
            Check(DeliveryMusic.Instance.CurrentTrack == "BattleCatsClear","The clear screen exclusively requests the designated Battle Cats sound");
            CheckMusic("BattleCatsClear");
            var clearPlayers = Read<AudioSource[]>(DeliveryMusic.Instance,"sources");
            var clear = clearPlayers[Read<int>(DeliveryMusic.Instance,"active")];
            Check(!clear.loop && clear.clip.length > 5 && clear.clip.length < 8,
                "The original six-second clear sound plays once without looping");
            Check(!Read<Image>(view,"subtitleBacking").gameObject.activeSelf && !GameObject.Find("奶蛙｜資工某"),
                "The cutscene clears its props and riding subtitles before the result");
            step = 15;
            Wait(.45);
        }
        else if (step == 15)
        {
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work+"delivery-complete.png"));
            step = 16;
            Wait(.45);
        }
        else if (step == 16) End("PASS full run from order to frog ending");
    }
}
