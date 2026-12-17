using System;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>Explicit Library request: lane geometry/cooldowns, real fines, warning UI and gate-phase exclusion.</summary>
[InitializeOnLoad]
public static class DeliveryLanePlayCheck
{
    const string Work = "Library/DeliveryLaneWork";
    static readonly BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    static int step;
    static double began, wait;
    static string report = "";
    static DeliveryRun run;
    static int bridgeMeals, engineeringMeals;
    static readonly Vector3 Avenue = new(.3420201f,0,.9396926f), Across = new(.9396926f,0,-.3420201f);
    static Vector3 Campus(float a, float b) => new Vector3(14.5f,1.04f,189.9f) + Avenue*a + Across*b;

    static DeliveryLanePlayCheck()
    {
        if (SessionState.GetBool("LaneQA.Entering", false) && EditorApplication.isPlayingOrWillChangePlaymode)
        {
            step = 1;
            began = SessionState.GetFloat("LaneQA.Time", 0);
            report = SessionState.GetString("LaneQA.Report", "");
        }
        SessionState.SetBool("LaneQA.Entering", false);
        EditorApplication.update += Poll;
    }

    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
        report += "PASS " + message + "\n";
    }

    static void Models()
    {
        Vector3 left = new(3, 0, -40), right = new(7, 0, -40);
        Check(DeliveryLaneEnforcement.IsWrongLane(left, Vector3.forward), "Left inner lane is restricted");
        Check(DeliveryLaneEnforcement.IsWrongLane(new(-7, 0, -40), Vector3.forward), "Opposite carriageway is restricted");
        Check(!DeliveryLaneEnforcement.IsWrongLane(right, Vector3.forward), "Right outer lane is allowed");
        Check(!DeliveryLaneEnforcement.IsWrongLane(new(5.1f, 0, -40), Vector3.forward), "Lane-line jitter has 20 cm tolerance");
        Check(!DeliveryLaneEnforcement.IsWrongLane(new(12, 0, -40), Vector3.forward), "Parking bays and sidewalks are excluded");
        Check(!DeliveryLaneEnforcement.IsWrongLane(new(3, 0, 138), Vector3.forward), "Daxue junction and campus roads are excluded");
        Check(!DeliveryLaneEnforcement.IsWrongLane(new(3, 0, -270), Vector3.forward), "Beyond southern road bound is excluded");
        foreach (float z in new[] {-240.5f, -189.5f, -71f, 0f, 81.5f})
        {
            Check(!DeliveryLaneEnforcement.IsWrongLane(new(3, 0, z), Vector3.right), "Transverse junction turn exempt at " + z);
            Check(DeliveryLaneEnforcement.IsWrongLane(new(3, 0, z), Vector3.forward), "Driving straight in inner lane still restricted at " + z);
        }
        Check(DeliveryLaneEnforcement.IsWrongLane(new(3, 0, -120), Vector3.right), "Pedestrian-only crossing is not a turn exemption");
        var state = new DeliveryLaneEnforcement();
        Check(!state.Step(20f, left, Vector3.forward, 1, true, false), "First entry shows a warning even after a long frame");
        Check(state.WrongSeconds == 0 && state.SecondsUntilFine == .5f, "Half-second entry window precedes the first fine");
        Check(!state.Step(.49f, left, Vector3.forward, 1, true, false), "No fine before half a second");
        Check(state.Step(.02f, left, Vector3.forward, 1, true, false), "First fine only follows the warning window");
        Check(!state.Step(2.99f, left, Vector3.forward, 1, true, false), "Three-second repeat cooldown prevents rapid damage");
        Check(state.Step(.02f, left, Vector3.forward, 1, true, false), "Staying left triggers a repeat fine");
        state.Step(.1f, right, Vector3.forward, 1, true, false);
        Check(!state.Violating && !state.Step(.7f, left, Vector3.forward, 1, true, false), "Leaving and re-entering does not reset cooldown");
        float cooldown = state.CooldownLeft, wrong = state.WrongSeconds;
        Check(!state.Step(10, left, Vector3.forward, 1, true, true) && state.CooldownLeft == cooldown && state.WrongSeconds == wrong,
            "Pause freezes grace and cooldown");
        state.Reset();
        Check(!state.Step(.1f, Campus(150,-4), Avenue, 2, true, false) && state.Violating, "Bridge left side warns in stage 2 before damage");
        Check(state.Step(.5f, Campus(150,-4), Avenue, 2, true, false), "Bridge violation fines at half a second in stage 2");
        state.Reset();
        Check(!state.Step(.1f, Campus(400,-4), Avenue, 3, true, false) && state.Violating, "Later campus avenue also warns in stage 3");
        Check(!DeliveryLaneEnforcement.IsWrongLane(Campus(150,4), Avenue), "Bridge right half allowed");
        Check(!DeliveryLaneEnforcement.IsWrongLane(Campus(150,-4), -Avenue), "Southbound bridge traffic keeps its own right");
        Check(DeliveryLaneEnforcement.IsWrongLane(Campus(346,60), Across), "After east turn, wrong half warns using rotated road frame");
        Check(!DeliveryLaneEnforcement.IsWrongLane(Campus(336,60), Across), "After east turn, correct south half allowed");
        Check(!DeliveryLaneEnforcement.IsWrongLane(Campus(341,4), Across), "Turning through campus crossroads is exempt");
        Check(DeliveryLaneEnforcement.IsEngineeringWrongLane(new(117.05f,0,340), Vector3.forward), "Engineering left half is restricted");
        Check(!DeliveryLaneEnforcement.IsEngineeringWrongLane(new(125.05f,0,340), Vector3.forward), "Engineering right half is allowed");
        Check(DeliveryLaneEnforcement.IsEngineeringWrongLane(new(65,0,183.5f), Vector3.right), "Engineering side road uses its eastbound frame");
        Check(!DeliveryLaneEnforcement.IsEngineeringWrongLane(new(65,0,175.5f), Vector3.right), "Engineering side road right half is allowed");
        Vector3 bend = new(70,0,29.155f), bendRight = new(.5f,0,-.8660254f), bendForward = new(.8660254f,0,.5f);
        Check(DeliveryLaneEnforcement.IsEngineeringWrongLane(bend-bendRight*4,bendForward), "Wrong side on engineering diagonal bend warns");
        Check(!DeliveryLaneEnforcement.IsEngineeringWrongLane(bend+bendRight*4,bendForward), "Correct side on engineering diagonal bend allowed");
        Check(!state.Step(10, left, Vector3.forward, 1, false, false), "Order, countdown and intermission are exempt");
        var network = ScriptableObject.CreateInstance<TrafficNetwork>();
        network.segments = new[] { new TrafficNetwork.Segment { p = new[] {new Vector3(700,0,0),new Vector3(720,0,0)} } };
        state.Configure(network,null);
        Check(!state.Step(.1f,new Vector3(710,0,0),Vector3.left,3,true,false) && state.Violating,
            "Other district road uses network direction and warns before damage");
        Check(state.Step(.5f,new Vector3(710,0,0),Vector3.left,3,true,false),"Network-directed road fines at half a second");
        state.Reset();
        Check(!state.Step(.1f,new Vector3(710,0,0),Vector3.right,3,true,false) && !state.Violating,"Network-directed correct lane is allowed");
        network.segments[0].connection = true;
        state.Configure(network,null);
        Check(!state.Step(.1f,new Vector3(710,0,0),Vector3.left,3,true,false) && !state.Violating,"Network junction connection does not fine turns");
        UnityEngine.Object.DestroyImmediate(network);
    }

    static void Lane(float seconds) => typeof(DeliveryRun).GetMethod("UpdateLaneRule", Hidden).Invoke(run, new object[] { seconds });
    static DeliveryLaneEnforcement State => (DeliveryLaneEnforcement)typeof(DeliveryRun).GetField("lane", Hidden).GetValue(run);
    static void Playing()
    {
        GameProgress.StartLevel();
        typeof(DeliveryRun).GetMethod("SetPhase", Hidden).Invoke(run, new object[] {DeliveryPhase.Playing});
        // QA advances several phases in one editor callback; force the real HUD transition on the next rendered frame.
        var hud = UnityEngine.Object.FindAnyObjectByType<DeliveryHUD>();
        if (hud) typeof(DeliveryHUD).GetField("phase", Hidden).SetValue(hud, null);
    }
    static void Place(float x)
        => Place(new Vector3(x,.04f,-40),Vector3.forward);
    static void Place(Vector3 position, Vector3 forward)
    {
        var body = run.GetComponent<Rigidbody>();
        body.position = position;
        body.rotation = Quaternion.LookRotation(forward);
        run.transform.SetPositionAndRotation(body.position, body.rotation);
        run.GetComponent<MotorcycleController>().StopForDeliveryInterlude();
        typeof(DeliveryRun).GetField("invulnerableUntil", Hidden).SetValue(run, Time.time + 100);
    }

    static void Poll()
    {
        if (!File.Exists(Work + "/QA.request") || File.Exists(Work + "/QAResult.txt") || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        try
        {
            if (step == 0)
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != "Assets/Scenes/FirstPerson_CCU_Gate.unity")
                {
                    if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty) throw new Exception("Current scene has unsaved changes; refusing to replace it.");
                    UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/FirstPerson_CCU_Gate.unity");
                }
                began = EditorApplication.timeSinceStartup;
                Models();
                step = 1;
                SessionState.SetBool("LaneQA.Entering", true);
                SessionState.SetFloat("LaneQA.Time", (float)began);
                SessionState.SetString("LaneQA.Report", report);
                EditorApplication.isPlaying = true;
                return;
            }
            if (EditorApplication.timeSinceStartup - began > 100) throw new Exception("Lane QA timeout at " + step);
            if (!EditorApplication.isPlaying || EditorApplication.timeSinceStartup < wait) return;
            if (step == 1)
            {
                SessionState.SetBool("LaneQA.Entering", false);
                run = DeliveryRun.Instance;
                var hud = UnityEngine.Object.FindAnyObjectByType<DeliveryHUD>();
                if (!run || !hud) return;
                run.Restart();
                Playing();
                Place(3);
                int events = 0;
                run.Damaged += _ => events++;
                var shield = ScriptableObject.CreateInstance<TreasureData>();
                shield.id = "LaneQAShield";
                shield.effect.shields = 1;
                TreasureInventory.Add(shield, TreasureSource.Debug);
                typeof(DeliveryRun).GetField("invulnerableUntil", Hidden).SetValue(run, Time.time + 100);
                Lane(.01f);
                Check(PlayerStats.Deliveries == 10 && events == 0 && run.LaneViolation, "Real warning appears before any meal is lost");
                Lane(.5f);
                Check(PlayerStats.Deliveries == 9 && events == 1 && PlayerStats.Shields == 1,
                    "Real fine deducts one meal despite collision grace, without consuming a shield");
                Lane(.1f);
                Check(PlayerStats.Deliveries == 9, "Consecutive frame does not double charge");
                var pause = UnityEngine.Object.FindAnyObjectByType<PauseMenu>();
                pause.Pause();
                float cooldown = State.CooldownLeft;
                Lane(20);
                Check(PlayerStats.Deliveries == 9 && State.CooldownLeft == cooldown, "Real pause blocks fines and freezes cooldown");
                pause.Resume();
                TreasureInventory.Clear();
                UnityEngine.Object.DestroyImmediate(shield);
                Place(7);
                Lane(.1f);
                Check(!run.LaneViolation && PlayerStats.Deliveries == 9, "Returning right stops enforcement");
                Place(3);
                State.Reset();
                Lane(.01f);
                Lane(.5f);
                step = 2;
                wait = EditorApplication.timeSinceStartup + .4;
                return;
            }
            if (step == 2)
            {
                var hud = UnityEngine.Object.FindAnyObjectByType<DeliveryHUD>();
                var title = (TMP_Text)typeof(DeliveryHUD).GetField("laneTitle", Hidden).GetValue(hud);
                Check(title.gameObject.activeInHierarchy && title.text.Contains("違反交通規則"), "Red traffic-rule warning renders in the live HUD");
                foreach (char c in "違反交通規則請回行進方向右側車道秒後扣份外送已到正確停止除")
                    if (!title.font.HasCharacter(c, true, true)) throw new Exception("Missing warning glyph: " + c);
                Check(true, "Warning font covers all Chinese glyphs");
                ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work + "/LaneRuleWarning.png"));
                step = 3;
                wait = EditorApplication.timeSinceStartup + .7;
                return;
            }
            if (step == 3)
            {
                PlayerStats.AddDeliveries(1 - PlayerStats.Deliveries);
                State.Reset();
                Lane(.01f);
                Lane(.5f);
                Check(PlayerStats.Deliveries == 0 && run.Phase == DeliveryPhase.Failed && !GameProgress.InLevel,
                    "Running out of meals from fines fails the run");
                run.Restart();
                Check(!run.LaneViolation && State.CooldownLeft == 0 && PlayerStats.Deliveries == 10, "Restart clears rule timers and restores meals");
                Playing();
                run.TestArrival();
                run.Advance();
                int meals = PlayerStats.Deliveries;
                Lane(10);
                Check(run.Phase == DeliveryPhase.GateIntro && PlayerStats.Deliveries == meals && !run.LaneViolation,
                    "New gate cinematic and minigame cannot incur lane fines");
                var gate = run.GetComponent<GateEntranceSequence>();
                typeof(GateEntranceSequence).GetMethod("Release",Hidden).Invoke(gate,null);
                run.FinishGateIntro();
                Playing();
                Time.timeScale = 0; // hold the warning on-screen for its screenshot; manual calls below drive the rule
                Place(Campus(150,-4),Avenue);
                bridgeMeals = PlayerStats.Deliveries;
                Lane(.01f);
                Lane(.1f);
                Check(run.LaneViolation && PlayerStats.Deliveries == bridgeMeals && run.LaneCorrectionRemaining >= .39f,
                    "Actual raised bridge warns in stage 2 with visible correction time and no damage");
                step = 4;
                wait = EditorApplication.timeSinceStartup + .4;
                return;
            }
            if (step == 4)
            {
                var hud = UnityEngine.Object.FindAnyObjectByType<DeliveryHUD>();
                var title = (TMP_Text)typeof(DeliveryHUD).GetField("laneTitle",Hidden).GetValue(hud);
                var help = (TMP_Text)typeof(DeliveryHUD).GetField("laneHelp",Hidden).GetValue(hud);
                Check(title.gameObject.activeInHierarchy && help.text.Contains("0.4 秒後扣") && !title.text.Contains("-1"),
                    "Bridge HUD shows countdown warning, not an immediate damage message");
                ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work + "/BridgeWarningBeforeDamage.png"));
                step = 5;
                wait = EditorApplication.timeSinceStartup + .7;
                return;
            }
            if (step == 5)
            {
                Lane(.4f);
                Check(PlayerStats.Deliveries == bridgeMeals-1,"Bridge first fine at half a second");
                Lane(2.99f);
                Check(PlayerStats.Deliveries == bridgeMeals-1,"Bridge repeat fine waits three seconds");
                Lane(.01f);
                Check(PlayerStats.Deliveries == bridgeMeals-2,"Bridge repeat fine at three seconds");
                Place(Campus(150,4),Avenue);
                Lane(.01f);
                Check(!run.LaneViolation,"Bridge warning clears on returning to correct half");
                run.TestArrival();
                run.Advance();
                run.GetComponent<DeliveryStory>()?.ResetStory();
                Playing();
                Time.timeScale = 0;
                var engineering = GameObject.Find("engBuilding").transform;
                Place(engineering.TransformPoint(new Vector3(117.05f,.04f,340)),engineering.TransformDirection(Vector3.forward));
                engineeringMeals = PlayerStats.Deliveries;
                Lane(.01f);
                Lane(.1f);
                Check(run.Stage == 3 && run.LaneViolation && PlayerStats.Deliveries == engineeringMeals,
                    "Stage 3 actual engineering transform gives warning before loss");
                step = 6;
                wait = EditorApplication.timeSinceStartup + .4;
                return;
            }
            if (step == 6)
            {
                ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work + "/EngineeringWarningBeforeDamage.png"));
                step = 7;
                wait = EditorApplication.timeSinceStartup + .7;
                return;
            }
            if (step == 7)
            {
                Lane(.4f);
                Check(PlayerStats.Deliveries == engineeringMeals-1,"Stage 3 first fine at half a second");
                var engineering = GameObject.Find("engBuilding").transform;
                Place(engineering.TransformPoint(new Vector3(125.05f,.04f,340)),engineering.TransformDirection(Vector3.forward));
                Lane(.01f);
                Check(!run.LaneViolation,"Engineering correct lane immediately stops further fines");
                Time.timeScale = 1;
                File.WriteAllText(Work + "/QAResult.txt", report + "PASS: lane integration complete. No scene saved.\n");
                EditorApplication.isPlaying = false;
            }
        }
        catch (Exception e)
        {
            File.WriteAllText(Work + "/QAResult.txt", report + "FAIL: " + e);
            Debug.LogException(e);
            EditorApplication.isPlaying = false;
        }
    }
}
