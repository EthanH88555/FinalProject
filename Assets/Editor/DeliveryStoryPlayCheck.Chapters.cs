using UnityEngine;

static partial class DeliveryStoryPlayCheck
{
    static readonly Vector3 GraduateCorner = new(155.7f,0,494.2f);
    static readonly Vector3 ActivityStop = new(106.96f,0,432.98f);
    static readonly Vector3 FromCorner = new(.9396926f,0,-.3420201f);
    static Vector3 bikeAtCorner;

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
            Check(Vector3.Distance(DeliveryRoute.Goal,ActivityStop) < .1f && Mathf.Abs(DeliveryRoute.Radius-3.75f)<.01f,
                "Stage 2 guidance ends on the avenue by the activity center");
            MoveBikeToGraduateArea(ActivityStop-new Vector3(.3420201f,0,.9396926f)*20f);
            Call(run,"Update");
            Check(run.Stage == 2 && run.Phase == DeliveryPhase.Playing && !view.Talking,
                "The graduate does not appear before the rider reaches the activity center marker");
            step = 34;
            Wait(.4);
        }
        else if (step == 34)
        {
            CheckVisibleGoal(ActivityStop,"The level 2 finish is visible on the avenue by the activity center");
            var hud = Object.FindAnyObjectByType<DeliveryHUD>();
            var label = Read<TMPro.TMP_Text>(hud,"destination");
            Check(label.isActiveAndEnabled && label.text == "活動中心","The stage 2 HUD directs the rider to the activity center");
            foreach (char ch in "過活動中心後在前方路口右轉") CheckGlyph(label.font,ch);
            ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath(Work+"corner-finish.png"));
            step = 35;
            Wait(.32);
        }
        else if (step == 35)
        {
            MoveBikeToGraduateArea(ActivityStop);
            bikeAtCorner = run.transform.position;
            Call(run,"Update");
            Check(run.Stage == 2 && run.Phase == DeliveryPhase.Cleared && !GameProgress.InLevel && run.Reward != null,
                "Riding into the activity center marker shows the stage 2 cleared card with the drawn treasure");
            var hud = Object.FindAnyObjectByType<DeliveryHUD>();
            Call(hud,"LateUpdate");
            Check(Read<TMPro.TMP_Text>(hud,"title").text == "抵達活動中心" &&
                  Read<TMPro.TMP_Text>(hud,"body").text.Contains(run.Reward.displayName) &&
                  Read<TMPro.TMP_Text>(hud,"action").text == "繼續前進",
                "The stage 2 cleared card displays the drawn treasure reward before the graduate dialogue");
            run.Advance();
            Check(run.Stage == 3 && run.Phase == DeliveryPhase.Story && !GameProgress.InLevel && run.Remaining == 55,
                "Advancing the stage 2 cleared card starts the conversation with a frozen 55 seconds");
            var student = Read<Pedestrian>(story,"actor");
            var shot = Read<Camera>(story,"dialogueCamera");
            Vector3 Flat(Vector3 p) => new(p.x,0,p.z);
            Check(student && Vector3.Distance(Flat(student.transform.position),GraduateCorner) < 12 &&
                  shot && Vector3.Distance(Flat(shot.transform.position),GraduateCorner) < 4 &&
                  Vector3.Distance(run.transform.position,bikeAtCorner) < .2f,
                "The cutscene is at the right turn while the motorcycle stays at the activity center");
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
            Check(run.Remaining > 53 && run.Duration == 55,"Stage 3 has a 55-second riding limit");
            var eng = GameObject.Find("engBuilding").transform;
            Vector3 local = eng.InverseTransformPoint(DeliveryRoute.Goal);
            var facade = eng.Find("CCU_Engneering_Building1");
            Check(local.x>71f && local.x<77f && local.z>299f && local.z<302.5f,
                "The riding target is inside the yellow loading box by the side door");
            Vector3 door = facade ? facade.InverseTransformPoint(DeliveryRoute.CsieDoor) : Vector3.zero;
            Check(facade && Mathf.Abs(door.x-88.1f)<.15f && Mathf.Abs(door.z-28.5f)<.15f,"The handoff target is at the main doors");
            Check(Vector3.Distance(DeliveryRoute.Points[0],ActivityStop)<.1f &&
                  Vector3.Distance(run.transform.position,bikeAtCorner)<.35f,
                "Stage 3 guides the rider onward from the activity center without moving the bike");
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
            CheckVisibleGoal(DeliveryRoute.Goal,"A riding marker points to the loading box");
            CheckBeacon(DeliveryRoute.Goal,"A tall light column marks the loading box");
            var hud = UnityEngine.Object.FindAnyObjectByType<DeliveryHUD>();
            var distance = Read<TMPro.TMP_Text>(hud,"finishDistance");
            Check(distance.isActiveAndEnabled && distance.text.Contains("14"),
                "The stage 3 HUD shows the distance to the finish on approach");
            var label = Read<TMPro.TMP_Text>(hud,"destination");
            Check(label.isActiveAndEnabled && label.text == "資工館小門","The stage 3 riding HUD directs the rider to the side door");
            foreach (char ch in "資工館小門正門停車格步行靠邊煞停") CheckGlyph(distance.font,ch);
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
            Call(story,"UpdateCsieParkHint");
            Check(run.Phase == DeliveryPhase.Playing && run.CanParkAtCsie && !run.CanHandOff && !view.Talking && GameProgress.InLevel,
                "Stopping in the loading box permits dismounting only");
            var hud = UnityEngine.Object.FindAnyObjectByType<DeliveryHUD>();
            var prompt = Read<TMPro.TMP_Text>(hud,"finishDistance");
            Check(!prompt.text.Contains("下車"),"Top-left HUD does not repeat the dismount prompt at the side door");
            var hint = Read<TMPro.TMP_Text>(story,"walkHint");
            Check(hint && hint.gameObject.activeInHierarchy && hint.text == MobileControlHints.Pick("按 E 下車","點選互動下車"),
                "Stopping in the loading box shows the bottom dismount prompt matching a咖");
            ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath(Work+"csie-parking.png"));
            step = 39;
            Wait(.3);
        }
        else if (step == 39)
        {
            QueueInteractionInput();
            step = 50;
            Wait(.35);
        }
        else if (step == 50)
        {
            RemoveTestInput();
            Check(run.WalkingToHandoff && !run.CanHandOff && !GameProgress.InLevel && !view.Talking && run.WalkingView && Time.timeScale == 1f,
                "E/A at the bay gives an untimed walking view with traffic still moving");
            var hud = UnityEngine.Object.FindAnyObjectByType<DeliveryHUD>();
            Check(Read<TMPro.TMP_Text>(hud,"destination").text == "資工館正門" && !Read<RectTransform>(hud,"timePanel").gameObject.activeInHierarchy,
                "Walking to the front door switches the destination label and hides the timer");
            CheckVisibleGoal(DeliveryRoute.CsieDoor,"The final marker appears on the front entrance");
            CheckBeacon(DeliveryRoute.CsieDoor,"Dismounting moves the light column to the entrance");
            var hint = Read<TMPro.TMP_Text>(story,"walkHint");
            foreach (char ch in "沿路線走到資工館正門交餐") CheckGlyph(hint.font,ch);
            QueueInteractionInput();
            step = 51;
            Wait(.32);
        }
        else if (step == 51)
        {
            RemoveTestInput();
            Check(run.WalkingToHandoff && !view.Talking,"Pressing E/A after dismounting can only hand off at the door");
            Transform walking = run.WalkingView;
            Vector3 feet = walking.position - Vector3.up*1.59f;
            foreach (Vector3 waypoint in DeliveryRoute.PointsFor(DeliveryPhase.FinalWalk))
            {
                // .15 m strides: enough steps for the whole leg (a fixed 240 = 36 m fell short of the 37 m leg to the door)
                Vector3 leg = waypoint - feet; leg.y = 0;
                int maxSteps = Mathf.CeilToInt(leg.magnitude / .15f) + 40;
                for (int i = 0; i < maxSteps; i++)
                {
                    Vector3 delta = waypoint - feet;
                    delta.y = 0;
                    if (delta.sqrMagnitude < .015f) break;
                    Vector3 stride = Vector3.ClampMagnitude(delta,.15f);
                    feet = (Vector3)Call(story,"TryWalk",feet,new Vector3(stride.x,0,0),true);
                    feet = (Vector3)Call(story,"TryWalk",feet,new Vector3(0,0,stride.z),true);
                }
                if (Vector2.Distance(new Vector2(waypoint.x,waypoint.z),new Vector2(feet.x,feet.z)) > .4f)
                {
                    Vector3 toward = waypoint - feet; toward.y = 0;
                    var blockers = Physics.SphereCastAll(feet+Vector3.up*.8f,.215f,toward.normalized,.3f,~0,QueryTriggerInteraction.Ignore);
                    string names = string.Join(", ",System.Array.ConvertAll(blockers,h => h.collider.name+"@"+h.collider.transform.position));
                    throw new System.Exception($"Walking guidance is blocked toward {waypoint}; stopped at {feet}; hits: {names}");
                }
            }
            walking.SetPositionAndRotation(feet+Vector3.up*1.59f,Quaternion.LookRotation(-DeliveryRoute.CsieOutward));
            Call(story,"WalkToCsieDoor");
            var hint = Read<TMPro.TMP_Text>(story,"walkHint");
            Check(!hint || !hint.gameObject.activeInHierarchy,"Bottom handoff hint is hidden at the front door");
            Check(run.CanHandOff && !view.Talking,"The route is walkable from the loading box along the sidewalks to the main doors");
            step = 52;
            Wait(.3);
        }
        else if (step == 52)
        {
            ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath(Work+"csie-handoff.png"));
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
