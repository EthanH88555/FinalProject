using UnityEngine;

static partial class DeliveryStoryPlayCheck
{
    static readonly Vector3 GraduateCorner = new(155.7f,0,494.2f);
    static readonly Vector3 FromCorner = new(.9396926f,0,-.3420201f);
    static Vector3 bikeAtCorner;

    static partial void ContinueCheck()
    {
        if (step == 3)
        {
            GatePlay();
            step = 4;
        }
        else if (step == 4 && run.Phase == DeliveryPhase.Playing)
        {
            Check(run.Stage == 2 && run.Remaining > DeliveryRules.ForStage(2).Seconds-2,"Bridge delivery starts with time to reach the corner");
            PlayerStats.AddDeliveries(Mathf.Max(0,8-PlayerStats.Deliveries));
            Check(Vector3.Distance(DeliveryRoute.Goal,GraduateCorner) < .1f && Mathf.Abs(DeliveryRoute.Radius-4.2f)<.01f,
                "Stage 2 guidance ends on the eastbound exit of the original right turn");
            MoveBikeToGraduateArea(new Vector3(106.96f,0,432.98f));
            Call(run,"Update");
            Check(run.Stage == 2 && run.Phase == DeliveryPhase.Playing && GameProgress.InLevel && !view.Talking,
                "Passing the former activity-center stop keeps stage 2 running");
            MoveBikeToGraduateArea(GraduateCorner-FromCorner*9f);
            Call(run,"Update");
            Check(run.Stage == 2 && run.Phase == DeliveryPhase.Playing && !view.Talking,
                "The graduate does not appear before the rider reaches the corner marker");
            step = 34;
            Wait(.4);
        }
        else if (step == 34)
        {
            CheckVisibleGoal(GraduateCorner,"The level 2 finish is visible on the right-turn exit");
            var hud = Object.FindAnyObjectByType<DeliveryHUD>();
            var label = Read<TMPro.TMP_Text>(hud,"destination");
            Check(label.isActiveAndEnabled && label.text == "右轉路口","The stage 2 HUD directs the rider to the right-turn corner");
            foreach (char ch in "過活動中心後在前方路口右轉") CheckGlyph(label.font,ch);
            ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath(Work+"corner-finish.png"));
            step = 35;
            Wait(.32);
        }
        else if (step == 35)
        {
            MoveBikeToGraduateArea(GraduateCorner);
            bikeAtCorner = run.transform.position;
            Call(run,"Update");
            Check(run.Stage == 3 && run.Phase == DeliveryPhase.Story && !GameProgress.InLevel && run.Remaining == 55,
                "Riding into the right-turn marker starts the conversation with a frozen 55 seconds");
            var student = Read<Pedestrian>(story,"actor");
            var shot = Read<Camera>(story,"dialogueCamera");
            Vector3 Flat(Vector3 p) => new(p.x,0,p.z);
            Check(student && Vector3.Distance(Flat(student.transform.position),GraduateCorner) < 12 &&
                  shot && Vector3.Distance(Flat(shot.transform.position),GraduateCorner) < 4 &&
                  Vector3.Distance(run.transform.position,bikeAtCorner) < .2f,
                "The cutscene and the parked motorcycle are at the same corner");
            step = 5;
            Wait(.4);
        }
        else if (step == 5)
        {
            for (int i = 0;i < 120 && !view.Talking;i++) Call(story,"UpdateGraduate");
            if (!view.Talking) return;
            ReadDialogue(1);
            ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath(Work+"graduate.png"));
            step = 6;
            Wait(.4);
        }
        else if (step == 6)
        {
            ReadDialogue();
            Check(Read<System.Action<int>>(view,"choose") != null,"Graduate scene reads the revised dialogue and offers the two supplied choices");
            view.GetType().GetField("lastInputFrame",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(view,-1);
            Call(view,"Pick",1);
            ReadDialogue();
            Check(run.Phase == DeliveryPhase.Countdown && !GameProgress.InLevel,"Dialogue completes before the third timer and treasure effects run");
            step = 7;
            Wait(.35);
        }
        else if (step == 7 && run.Phase == DeliveryPhase.Playing)
        {
            var eng = GameObject.Find("engBuilding").transform;
            Vector3 local = eng.InverseTransformPoint(DeliveryRoute.Goal);
            var facade = eng.Find("CCU_Engneering_Building1");
            Check(facade && Mathf.Abs(local.x-123.32f)<.15f &&
                  Mathf.Abs(facade.InverseTransformPoint(DeliveryRoute.CsieEntrance).z-28.5f)<.15f &&
                  DeliveryRoute.HandoffZone && local.z>330 && local.z<370,
                "Third-stage guidance ends on the road lined up with the CSIE main portico");
            Check(Vector3.Distance(DeliveryRoute.Points[0],GraduateCorner)<.1f &&
                  Vector3.Distance(run.transform.position,bikeAtCorner)<.35f,
                "Stage 3 guides the rider onward from the corner without moving the bike");
            Vector3 approach = DeliveryRoute.Goal - eng.forward*14f;
            if (Physics.Raycast(approach+Vector3.up*4,Vector3.down,out var road,7,~0,QueryTriggerInteraction.Ignore))
                approach.y = road.point.y;
            Call(story,"PutBike",approach+Vector3.up*.05f,Quaternion.LookRotation(eng.forward));
            QueueInteractionInput();
            step = 27;
            Wait(.35);
        }
        else if (step == 27)
        {
            RemoveTestInput();
            Check(run.Phase == DeliveryPhase.Playing && !view.Talking,
                "Pressing handoff outside the marked area leaves the delivery running");
            CheckVisibleGoal(DeliveryRoute.Goal,"The visible finish beacon points to the CSIE main entrance");
            var hud = UnityEngine.Object.FindAnyObjectByType<DeliveryHUD>();
            var distance = Read<TMPro.TMP_Text>(hud,"finishDistance");
            Check(distance.isActiveAndEnabled && distance.text.Contains("14"),
                "The stage 3 HUD shows the distance to the finish on approach");
            foreach (char ch in "資工館正門活動中心距終點") CheckGlyph(distance.font,ch);
            ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath(Work+"csie-approach.png"));
            ReachDeliveryGoal();
            step = 28;
            Wait(.32);
        }
        else if (step == 28)
        {
            Check(run.Phase == DeliveryPhase.Playing && run.CanHandOff && !view.Talking && GameProgress.InLevel,
                "Stopping in the handoff zone does not trigger dialogue or stop the timer");
            var hud = UnityEngine.Object.FindAnyObjectByType<DeliveryHUD>();
            var prompt = Read<TMPro.TMP_Text>(hud,"finishDistance");
            Check(prompt.text == "按 E / A 交餐","The approach prompt changes to the handoff controls");
            foreach (char ch in "煞停後交餐") CheckGlyph(prompt.font,ch);
            ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath(Work+"csie-handoff.png"));
            step = 39;
            Wait(.3);
        }
        else if (step == 39)
        {
            QueueInteractionInput();
            step = 8;
            Wait(.35);
        }
        else if (step >= 8) ContinueEndingCheck();
    }

    static void MoveBikeToGraduateArea(Vector3 position)
    {
        if (Physics.Raycast(position+Vector3.up*3,Vector3.down,out var ground,6,~0,QueryTriggerInteraction.Ignore))
            position.y = ground.point.y;
        Call(story,"PutBike",position+Vector3.up*.05f,Quaternion.LookRotation(FromCorner));
    }

    static partial void ContinueEndingCheck();
}
