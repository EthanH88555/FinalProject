using UnityEngine;

static partial class DeliveryStoryPlayCheck
{
    static partial void ContinueCheck()
    {
        if (step == 3)
        {
            CheckMusic("Gate");
            CheckRiderSilence("gate minigame");
            GatePlay();
            step = 4;
        }
        else if (step == 4 && run.Phase == DeliveryPhase.Playing)
        {
            CheckMusic("Bridge");
            Check(run.Stage == 2 && run.Remaining > DeliveryRules.ForStage(2).Seconds-2,"Bridge delivery starts with time to reach the corner");
            PlayerStats.AddDeliveries(Mathf.Max(0,8-PlayerStats.Deliveries));
            var north = new Vector3(.3420201f,0,.9396926f);
            var centre = new Vector3(106.96f,.038f,432.98f);
            Check(Vector3.Distance(DeliveryRoute.Goal,new Vector3(centre.x,0,centre.z)) < .1f,
                "Stage 2 guidance ends at its original 活動中心 stop on the avenue");
            Call(story,"PutBike",centre-north*9f,Quaternion.LookRotation(north));
            Call(run,"Update");
            Check(run.Stage == 2 && run.Phase == DeliveryPhase.Playing && GameProgress.InLevel && !view.Talking,
                "Riding up to the 活動中心 keeps the stage 2 timer running until the finish circle");
            step = 34;
            Wait(.4);
        }
        else if (step == 34)
        {
            CheckVisibleGoal(DeliveryRoute.Goal,"The level 2 finish is visible at the 活動中心");
            var hud = Object.FindAnyObjectByType<DeliveryHUD>();
            var label = Read<TMPro.TMP_Text>(hud,"destination");
            Check(label.isActiveAndEnabled && label.text == "活動中心","The stage 2 HUD directs the rider to the 活動中心");
            ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath(Work+"corner-finish.png"));
            step = 35;
            Wait(.32);
        }
        else if (step == 35)
        {
            var north = new Vector3(.3420201f,0,.9396926f);
            var centre = new Vector3(106.96f,.038f,432.98f);
            Call(story,"PutBike",centre,Quaternion.LookRotation(north));
            Call(run,"Update");
            Check(run.Stage == 2 && run.Phase == DeliveryPhase.Cleared && !GameProgress.InLevel && run.Reward != null,
                "Reaching the 活動中心 shows the stage 2 cleared card and drawn reward first");
            run.Advance();
            Check(run.Stage == 3 && run.Phase == DeliveryPhase.Story && !GameProgress.InLevel && run.Remaining == 55,
                "Advancing the stage 2 reward card starts the conversation with a frozen 55 seconds");
            var student = Read<Pedestrian>(story,"actor");
            var shot = Read<Camera>(story,"dialogueCamera");
            var turn = new Vector3(155.7f,0,494.2f);
            Vector3 Flat(Vector3 p) => new(p.x,0,p.z);
            Check(student && Vector3.Distance(Flat(student.transform.position),turn) < 12 &&
                  shot && Vector3.Distance(Flat(shot.transform.position),turn) < 4 &&
                  Vector3.Distance(run.transform.position,new Vector3(106.96f,0,432.98f)) < 2,
                "Student scene is shot at the original right-turn corner while the rider waits at the 活動中心 stop");
            step = 5;
            Wait(.4);
        }
        else if (step == 5)
        {
            for (int i = 0;i < 120 && !view.Talking;i++) Call(story,"UpdateGraduate");
            if (!view.Talking) return;
            CheckMusic("Graduate");
            CheckRiderSilence("graduate dialogue");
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
            CheckMusic("Road3");
            var restoredEngine = run.GetComponent<EngineAudio>();
            Check(restoredEngine.enabled && System.Array.TrueForAll(Read<AudioSource[]>(restoredEngine,"layers"),source => source.isPlaying),
                "The engine resumes only after the graduate dialogue ends");
            Check(run.Remaining > 53 && run.Duration == 55,"Stage 3 keeps its 55-second timer");
            var eng = GameObject.Find("engBuilding").transform;
            Vector3 local = eng.InverseTransformPoint(DeliveryRoute.Goal);
            var facade = eng.Find("CCU_Engneering_Building1");
            Check(Mathf.Abs(local.x-74f)<.1f && Mathf.Abs(local.z-300.75f)<.1f && DeliveryRoute.HandoffZone,
                "Third-stage guidance ends in the yellow loading box by the CSIE side door");
            Check(facade && Mathf.Abs(facade.InverseTransformPoint(DeliveryRoute.CsieEntrance).z-28.5f)<.15f,
                "The frog ending is still staged at the CSIE main portico");
            Check(Vector3.Distance(DeliveryRoute.Points[0],new Vector3(106.96f,0,432.98f))<.1f &&
                  Vector3.Distance(run.transform.position,new Vector3(106.96f,0,432.98f))<2,
                "Player resumes from the 活動中心 after the graduate without another teleport");
            Vector3 approach = DeliveryRoute.Goal + eng.right*14f;
            if (Physics.Raycast(approach+Vector3.up*4,Vector3.down,out var road,7,~0,QueryTriggerInteraction.Ignore))
                approach.y = road.point.y;
            Call(story,"PutBike",approach+Vector3.up*.05f,Quaternion.LookRotation(-eng.right));
            QueueInteractionInput();
            step = 27;
            Wait(.35);
        }
        else if (step == 27)
        {
            RemoveTestInput();
            Check(run.Phase == DeliveryPhase.Playing && !view.Talking,
                "Pressing handoff outside the marked area leaves the delivery running");
            CheckVisibleGoal(DeliveryRoute.Goal,"The visible finish beacon points to the side-door loading box");
            CheckBeacon(DeliveryRoute.Goal,"A tall light column marks the side-door loading box");
            var hud = UnityEngine.Object.FindAnyObjectByType<DeliveryHUD>();
            var distance = Read<TMPro.TMP_Text>(hud,"finishDistance");
            Check(distance.isActiveAndEnabled && distance.text.Contains("14"),
                "The stage 3 HUD shows the distance to the finish on approach");
            foreach (char ch in "資工館側門活動中心距終點") CheckGlyph(distance.font,ch);
            ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath(Work+"csie-approach.png"));
            step = 53;
            Wait(.2);
        }
        else if (step == 53)
        {
            ReachDeliveryGoal();
            step = 28;
            Wait(.32);
        }
        else if (step == 28)
        {
            Check(run.Phase == DeliveryPhase.Playing && run.CanHandOff && !view.Talking && GameProgress.InLevel,
                "Stopping in the handoff zone does not trigger dialogue or stop the timer");
            var hud = UnityEngine.Object.FindAnyObjectByType<DeliveryHUD>();
            var distance = Read<TMPro.TMP_Text>(hud,"finishDistance");
            var promptPanel = Read<RectTransform>(hud,"handoffPrompt");
            var prompt = Read<TMPro.TMP_Text>(hud,"handoffLabel");
            Check(distance.text.StartsWith("距終點"),"Top-left HUD keeps showing distance inside the handoff zone");
            Check(promptPanel.gameObject.activeInHierarchy && prompt.text == MobileControlHints.Pick("按 E 交餐","點選互動交餐"),
                "Entering the golden box shows the dedicated handoff prompt");
            foreach (char ch in MobileControlHints.Pick("煞停後按 E 交餐","煞停後點選互動交餐")) if (!char.IsWhiteSpace(ch)) CheckGlyph(prompt.font,ch);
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

    static partial void ContinueEndingCheck();

    static void CheckBeacon(Vector3 at, string description)
    {
        var beacon = GameObject.Find("DeliveryGoalBeacon");
        var basePoint = beacon ? beacon.transform.position-Vector3.up*16 : Vector3.positiveInfinity;
        basePoint.y = at.y;
        Check(beacon && Vector3.Distance(basePoint,at)<.12f &&
              beacon.GetComponentsInChildren<Renderer>().Length == 3 &&
              beacon.GetComponentsInChildren<Collider>().Length == 0,description);
    }
}
