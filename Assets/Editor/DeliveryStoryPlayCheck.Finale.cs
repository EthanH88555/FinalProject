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
        if (step == 8)
        {
            RemoveTestInput();
            Check(run.Phase == DeliveryPhase.Story && Time.timeScale == 0 && !GameProgress.InLevel && !GameProgress.Finished,
                "Parking and pressing the handoff control starts the ending and freezes delivery");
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
            Check(title && title.GetComponentInChildren<TMP_Text>().text == "最終對手　資工某" &&
                  Read<AudioSource>(story,"endingAudio").clip.name == "Delivery1",
                "The fake boss title plays the existing music sting");
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work+"frog-fake-fight.png"));
            step = 11;
            Wait(1.95);
        }
        else if (step == 11)
        {
            if (!view.Talking) return;
            Check(run.Phase == DeliveryPhase.Story && !Read<RectTransform>(story,"fakeFightTitle") &&
                  Read<AudioSource>(story,"endingAudio").clip.name == "Stomach",
                "The title cuts to the stomach sound and feeding prompt without starting a fight");
            ReadDialogue();
            step = 17;
            Wait(1.09);
        }
        else if (step == 17)
        {
            Check(cutletBone.position.y > servedCutlet.y + .38f &&
                  GameObject.Find("PorkCutlet") && Time.timeScale == 0,
                "The authored eating animation lifts the actual cutlet to the frog's mouth");
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work+"frog-bite.png"));
            step = 12;
            Wait(1.26);
        }
        else if (step == 12)
        {
            Check(Read<AudioSource>(story,"endingAudio").clip.name == "Laugh","Feeding starts the original frog laugh");
            step = 13;
            Wait(1.17);
        }
        else if (step == 13)
        {
            Check(Quaternion.Angle(frogMotion.rotation,standing)>65 && GameObject.Find("PorkCutlet") == null,
                "The authored laugh tips the frog onto its back after the cutlet is eaten");
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work+"frog-laugh.png"));
            step = 14;
            Wait(2.48);
        }
        else if (step == 14)
        {
            if (!view.Talking) return;
            Check(run.Remaining == handedOffTime && PlayerStats.Deliveries == handedOffMeals,
                "The finale leaves the timer and meal count exactly as they were at handoff");
            Check(Quaternion.Angle(frogMotion.rotation,standing)<4,"The frog returns to standing for the closing dialogue");
            ReadDialogue();
            Check(run.Phase == DeliveryPhase.Won && GameProgress.Finished,"Feeding, price update, last order and credits end on the normal delivery result");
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
