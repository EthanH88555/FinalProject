using System;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

static partial class DeliveryStoryPlayCheck
{
    static object route;
    static int mealsAtBoss;
    static float confirmedTreasureTime;
    static TreasureData retryTreasure;
    static Gamepad testPad;
    static Vector3 startOfThrottle;

    static void EndBossInput()
    {
        if (testPad != null && testPad.added) InputSystem.RemoveDevice(testPad);
        testPad = null;
    }

    static float Mark(string name) => (float)route.GetType().GetProperty(name).GetValue(route);

    static Vector3 Point(float distance,out Vector3 heading)
    {
        object[] args = {distance,null};
        Vector3 point = (Vector3)route.GetType().GetMethod("At").Invoke(route,args);
        heading = (Vector3)args[1];
        return point;
    }

    static void AtBossPoint(float distance)
    {
        Vector3 point = Point(distance,out Vector3 direction);
        Call(story,"PutBike",point+Vector3.up*.045f,Quaternion.LookRotation(direction));
        Physics.SyncTransforms();
    }

    static void FollowRouteTo(float end)
    {
        float start = Read<float>(story,"progress");
        for (float s = start; s < end-2; s += 2.2f)
        {
            AtBossPoint(s);
            Call(story,"TickBoss",.17f);
            if (run.Phase != DeliveryPhase.Boss) return;
        }
        AtBossPoint(end);
        Call(story,"TickBoss",.08f);
    }

    static partial void ContinueBossCheck()
    {
        if (step == 8)
        {
            Check(run.Phase == DeliveryPhase.Boss && run.Remaining>107 && run.Remaining<=110,"Boss starts from reveal with its own timer");
            var music = Read<AudioSource>(story,"bossMusic");
            Check(music && music.clip && music.clip.name == "Delivery1" && music.isPlaying,"Original phase-one music is assigned and playing");
            route = Read<object>(story,"circuit");
            float length = Mark("Total");
            int blocked = 0;
            for (float s = 3;s<length;s+=1.75f)
            {
                Vector3 p = Point(s,out _)+Vector3.up*.68f;
                foreach (var collider in Physics.OverlapSphere(p,.29f,~0,QueryTriggerInteraction.Ignore))
                {
                    if (collider.transform.IsChildOf(run.transform)) continue;
                    blocked++;
                    report += $"BLOCK {s:0.0} {p} {collider.name}\n";
                }
            }
            Check(blocked == 0,"Boss route center is clear of static geometry across its full length");
            CheckGlyph(Read<TMP_Text>(story,"bossTask").font,'迴');
            mealsAtBoss = PlayerStats.Deliveries;
            retryTreasure = ScriptableObject.CreateInstance<TreasureData>();
            retryTreasure.id = "StoryQA";
            retryTreasure.effect.shields = 1;
            retryTreasure.effect.duration = 87;
            TreasureInventory.Add(retryTreasure,TreasureSource.Debug);
            confirmedTreasureTime = TreasureInventory.Find(retryTreasure).TimeLeft;
            var snapshot = typeof(TreasureInventory).GetMethod("CaptureForRetry",BindingFlags.Static|BindingFlags.NonPublic);
            story.GetType().GetField("savedTreasures",Hidden).SetValue(story,snapshot.Invoke(null,null));
            TreasureInventory.Find(retryTreasure).GetType().GetProperty("Shields").SetValue(TreasureInventory.Find(retryTreasure),0);
            PlayerStats.AddDeliveries(-3);
            Call(story,"TickBoss",115f);
            Check(run.Phase == DeliveryPhase.Story && !GameProgress.InLevel,"Boss timeout opens a frozen retry screen");
            view.GetType().GetField("lastInputFrame",Hidden).SetValue(view,-1);
            Call(view,"Pick",0);
            var restored = TreasureInventory.Find(retryTreasure);
            Check(run.Phase == DeliveryPhase.Boss && PlayerStats.Deliveries == mealsAtBoss &&
                restored?.Shields == 1 && Mathf.Abs(restored.TimeLeft-confirmedTreasureTime)<.01f,
                "Boss retry restores meals, timed treasure and consumed shield");
            Time.timeScale = 0;
            run.GetType().GetField("invulnerableUntil",Hidden).SetValue(run,Time.time+300);
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work+"boss-start.png"));
            step = 9;
            Wait(.45);
        }
        else if (step == 9)
        {
            if (mode == "full")
            {
                testPad = InputSystem.AddDevice<Gamepad>();
                startOfThrottle = run.transform.position;
                InputSystem.QueueStateEvent(testPad,new GamepadState {rightTrigger = .9f});
                Time.timeScale = 1;
                step = 20;
                Wait(1.6);
                return;
            }
            DriveBossCourse();
        }
        else if (step == 20)
        {
            Check(Vector3.Distance(run.transform.position,startOfThrottle)>.65f,"Physical motorcycle responds to gamepad throttle in the final race");
            InputSystem.QueueStateEvent(testPad,new GamepadState());
            Time.timeScale = 0;
            DriveBossCourse();
        }
        else if (step == 21)
        {
            Check(view.Talking && !GameProgress.Finished && run.Phase==DeliveryPhase.Story,
                "Pressing actual gamepad A while stopped at the delivery point opens the result");
            ReadDialogue();
            Check(run.Phase==DeliveryPhase.Won && GameProgress.Finished,"Final result, price update, next order and credits end the game");
            Check(!Read<UnityEngine.UI.Image>(view,"subtitleBacking").gameObject.activeSelf,"Old riding subtitles are gone on the completion card");
            step = 22;
            Wait(.65);
        }
        else if (step == 22)
        {
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work+"delivery-complete.png"));
            step = 23;
            Wait(.55);
        }
        else if (step == 23) End("PASS full run from order to ending");
    }

    static void DriveBossCourse()
    {
            FollowRouteTo(Mark("First"));
            Check(Read<int>(story,"chapter")==2 && Read<AudioSource>(story,"bossMusic").clip.name=="Delivery2","First checkpoint drops confidence to 70 and changes the music");
            FollowRouteTo(Mark("Second"));
            Check(Read<int>(story,"chapter")==3 && Read<AudioSource>(story,"bossMusic").clip.name=="Delivery3","Second checkpoint advances to final pursuit");
            FollowRouteTo(Mark("Crossing"));
            Check(run.Phase == DeliveryPhase.GateIntro && !GameProgress.InLevel,"Final crossing invokes the reused brake and balance interlude");
            var gate = run.GetComponent<GateEntranceSequence>();
            gate.PreviewDriven = true;
            for (int i=0;i<400 && gate.Current!=GateEntranceSequence.Moment.Result;i++)
            {
                float input = Mathf.Clamp(-1.1f*gate.Game.Position[1]-.65f*gate.Game.Velocity[1]-.2f,-1,1);
                gate.PreviewTick(.05f,input,true);
            }
            Check(gate.CanContinue,"Final brake and tray can be completed");
            gate.Continue();
            Check(run.Phase==DeliveryPhase.Boss && Read<bool>(story,"brakingFinished"),"Final brake returns control and permits delivery");
            Time.timeScale = 0;
            FollowRouteTo(Mark("Finish"));
            if (mode == "boss")
            {
                Call(story,"CompleteBossRace");
                Check(view.Talking && !GameProgress.Finished,"Final delivery displays result before the overall win card");
                End("PASS stages 1–3 and final race");
                return;
            }
            Time.timeScale = 1;
            InputSystem.QueueStateEvent(testPad,new GamepadState().WithButton(GamepadButton.South));
            step = 21;
            Wait(.65);
    }
}
