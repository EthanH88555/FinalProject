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
            Check(run.Stage == 2 && run.Remaining > 33,"Bridge delivery starts with time to reach the corner");
            PlayerStats.AddDeliveries(Mathf.Max(0,8-PlayerStats.Deliveries));
            var east = new Vector3(.9396926f,0,-.3420201f);
            var north = new Vector3(.3420201f,0,.9396926f);
            var bridgeEnd = new Vector3(106.96f,.038f,432.98f);
            Call(story,"PutBike",bridgeEnd,Quaternion.LookRotation(north));
            Call(run,"Update");
            Check(run.Stage == 2 && run.Phase == DeliveryPhase.Playing && GameProgress.InLevel && !view.Talking,
                "Crossing the old bridge checkpoint leaves the bike and stage 2 timer running without a result modal");
            var corner = new Vector3(155.7f,.038f,494.2f);
            Check(Vector3.Distance(DeliveryRoute.Goal,corner) < .1f,"Stage 2 guidance ends at the east turn");
            Call(story,"PutBike",corner-east*9f,Quaternion.LookRotation(east));
            step = 34;
            Wait(.4);
        }
        else if (step == 34)
        {
            CheckVisibleGoal(DeliveryRoute.Goal,"The level 2 finish is visible at the east turn");
            ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath(Work+"corner-finish.png"));
            step = 35;
            Wait(.32);
        }
        else if (step == 35)
        {
            var east = new Vector3(.9396926f,0,-.3420201f);
            var north = new Vector3(.3420201f,0,.9396926f);
            var corner = new Vector3(155.7f,.038f,494.2f);
            Call(story,"PutBike",corner,Quaternion.LookRotation(north));
            Call(run,"Update");
            Check(run.Stage == 2 && run.Phase == DeliveryPhase.Playing,"Passing the corner without turning does not open dialogue");
            Call(story,"PutBike",corner,Quaternion.LookRotation(east));
            Call(run,"Update");
            Check(run.Stage == 3 && run.Phase == DeliveryPhase.Story && !GameProgress.InLevel && run.Remaining == 55,
                "Riding into the right-turn corner starts the conversation with a frozen 55 seconds");
            Check(Read<Pedestrian>(story,"actor") && Vector3.Distance(run.transform.position,new Vector3(155.7f,0,494.2f)) < 2,
                "Student actor spawns by the new corner stop");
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
            Check(Mathf.Abs(local.z-340.5f)<.1f && Mathf.Abs(local.x-123.32f)<.1f &&
                !DeliveryLaneEnforcement.IsEngineeringWrongLane(local,Vector3.forward),
                "Goal is in the legal northbound lane directly across from the CSIE main entrance");
            Check(Vector3.Distance(run.transform.position,new Vector3(155.7f,0,494.2f))<2,
                "Player resumes after the graduate without another teleport");
            var customer = Read<GateEntranceCast>(story,"waitingCustomer");
            Vector3 waiting = customer ? eng.InverseTransformPoint(customer.right.transform.position) : Vector3.zero;
            Check(waiting.x>102 && waiting.x<107 && Mathf.Abs(waiting.z-local.z)<.1f,
                "The boss is waiting at the main portico before the player arrives");
            Vector3 approach = DeliveryRoute.Goal - eng.forward*14f;
            if (Physics.Raycast(approach+Vector3.up*4,Vector3.down,out var road,7,~0,QueryTriggerInteraction.Ignore))
                approach.y = road.point.y;
            Call(story,"PutBike",approach+Vector3.up*.05f,Quaternion.LookRotation(eng.forward));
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
                "The visible finish beacon and minimap both point to the main entrance arrival zone");
            var hud = UnityEngine.Object.FindAnyObjectByType<DeliveryHUD>();
            var distance = Read<TMPro.TMP_Text>(hud,"finishDistance");
            Check(distance.isActiveAndEnabled && distance.text.Contains("14"),
                "The stage 3 HUD shows the distance to the finish on approach");
            foreach (char ch in "資工館正門右轉路口距終點") CheckGlyph(distance.font,ch);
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
