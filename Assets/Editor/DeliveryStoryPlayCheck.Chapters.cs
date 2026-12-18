using UnityEngine;

static partial class DeliveryStoryPlayCheck
{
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
            Check(run.Stage == 3 && run.Phase == DeliveryPhase.Story && !GameProgress.InLevel && run.Remaining == 55,
                "Reaching the 活動中心 starts the conversation with a frozen 55 seconds");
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
            Check(Mathf.Abs(local.x-74f)<.1f && Mathf.Abs(local.z-300.75f)<.1f && DeliveryRoute.LoadingBay,
                "Goal is the yellow loading box by the CSIE side door");
            Check(Vector3.Distance(run.transform.position,new Vector3(106.96f,0,432.98f))<2,
                "Player resumes after the graduate without another teleport");
            var customer = Read<GateEntranceCast>(story,"waitingCustomer");
            Vector3 waiting = customer ? eng.InverseTransformPoint(customer.right.transform.position) : Vector3.zero;
            Check(waiting.x>71 && waiting.x<77 && waiting.z>304 && waiting.z<309,
                "The boss is waiting on the walk at the side door before the player arrives");
            Vector3 approach = DeliveryRoute.Goal + eng.right*14f;
            if (Physics.Raycast(approach+Vector3.up*4,Vector3.down,out var road,7,~0,QueryTriggerInteraction.Ignore))
                approach.y = road.point.y;
            Call(story,"PutBike",approach+Vector3.up*.05f,Quaternion.LookRotation(-eng.right));
            step = 27;
            Wait(.35);
        }
        else if (step == 27)
        {
            var nav = UnityEngine.Object.FindAnyObjectByType<DeliveryNavigation>();
            var finish = Read<GameObject>(nav,"zone");
            Check(finish && finish.activeSelf && finish.transform.localScale.y>2 &&
                Vector2.Distance(new(finish.transform.position.x,finish.transform.position.z),
                    new(DeliveryRoute.Goal.x,DeliveryRoute.Goal.z))<.1f,
                "The visible finish beacon and minimap both point to the side-door loading box");
            var hud = UnityEngine.Object.FindAnyObjectByType<DeliveryHUD>();
            var distance = Read<TMPro.TMP_Text>(hud,"finishDistance");
            Check(distance.isActiveAndEnabled && distance.text.Contains("14"),
                "The stage 3 HUD shows the distance to the finish on approach");
            foreach (char ch in "資工館側門活動中心距終點") CheckGlyph(distance.font,ch);
            ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath(Work+"csie-approach.png"));
            step = 28;
            Wait(.32);
        }
        else if (step == 28)
        {
            ReachDeliveryGoal();
            Check(run.Phase == DeliveryPhase.Story && view.Talking && !GameProgress.Finished && Time.timeScale == 0,
                "CSIE arrival opens identity reveal rather than the completion card");
            if (mode == "chapters") { End("PASS stages 1–3 to reveal"); return; }
            ReadDialogue(11);
            ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath(Work+"csie-door.png"));
            step = 26;
            Wait(.38);
        }
        else if (step == 26)
        {
            ReadDialogue();
            step = 8;
            Wait(.35);
        }
        else if (step >= 8) ContinueBossCheck();
    }
    static partial void ContinueBossCheck();
}
