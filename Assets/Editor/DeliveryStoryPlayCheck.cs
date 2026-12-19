using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>Local play check. Runs only when Library/DeliveryStoryQA/request.txt is created in the editor.</summary>
[InitializeOnLoad]
static partial class DeliveryStoryPlayCheck
{
    const string Work = "Library/DeliveryStoryQA/";
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    const string ScenePath = "Assets/Scenes/FirstPerson_CCU_Gate.unity";
    static int step;
    static int lastReportedStep = -1;
    static double deadline, next;
    static string report = "";
    static DeliveryRun run;
    static DeliveryStory story;
    static DeliveryStoryView view;
    static string mode;
    static bool previousSimulation;
    static bool MobileTest => mode == "full-touch";
    static int tutorial;
    static readonly string[] StoryKeys =
    {
        "Order","Counter","PickedUp","Graduate","GraduateReply0","GraduateReply1",
        "FrogReveal","FrogQuizIntro","FrogFeed","FrogPrice","FrogNextOrder","Credits"
    };
    static int[] seen;
    static DeliveryStoryPlayCheck() => EditorApplication.update += Poll;

    static void Poll()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || !File.Exists(Work+"request.txt") ||
            File.Exists(Work+"result.txt")) return;
        try
        {
            if (step != lastReportedStep)
            {
                File.WriteAllText(Work+"progress.txt", $"step={step}; playing={EditorApplication.isPlaying}; elapsed={EditorApplication.timeSinceStartup:F1}\n"+report);
                lastReportedStep = step;
            }
            if (step == 0)
            {
                if (EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (SceneManager.GetActiveScene().isDirty) throw new Exception("Active scene has unsaved changes.");
                mode = File.ReadAllText(Work+"request.txt").Trim();
                previousSimulation = SessionState.GetBool("Delivery.SimulateTouch", false);
                SessionState.SetBool("Delivery.SimulateTouch", MobileTest);
                string target = mode == "music-menu" || mode == "catalogue" ? "Assets/Scenes/MainMenu.unity" : ScenePath;
                if (SceneManager.GetActiveScene().path != target) EditorSceneManager.OpenScene(target);
                if (mode == "facade-inspect" || mode == "facade-repair")
                {
                    SessionState.SetBool("Delivery.SimulateTouch", previousSimulation);
                    string repaired = mode == "facade-repair" ? CsieFacadeBuilder.BuildGeometryOnly()+MinimapBuilder.BakeMapOnly() : "";
                    InspectFacade();
                    File.WriteAllText(Work+"result.txt","PASS "+repaired+" facade inspection written to Library/DeliveryStoryQA");
                    return;
                }
                tutorial = PlayerPrefs.GetInt("DeliveryRun.TutorialSeen",-1);
                seen = Array.ConvertAll(StoryKeys,key => PlayerPrefs.GetInt("DeliveryStory."+key,-1));
                deadline = EditorApplication.timeSinceStartup+120;
                step = 1;
                EditorApplication.isPlaying = true;
            }
            else if (EditorApplication.timeSinceStartup > deadline) throw new Exception("Timed out at " + step);
            else if (EditorApplication.isPlaying && EditorApplication.timeSinceStartup > next) Play();
        }
        catch (Exception error) { End("FAIL: "+error); }
    }

    static T Read<T>(object source,string field) => (T)source.GetType().GetField(field,Hidden).GetValue(source);
    static object Call(object source,string method,params object[] args) =>
        source.GetType().GetMethod(method,Hidden).Invoke(source,args);
    static void Check(bool result,string description)
    {
        if (!result) throw new Exception(description);
        report += "PASS " + description + "\n";
    }
    static void End(string final)
    {
        if (tutorial < 0) PlayerPrefs.DeleteKey("DeliveryRun.TutorialSeen");
        else PlayerPrefs.SetInt("DeliveryRun.TutorialSeen",tutorial);
        if (seen != null)
            for (int i=0;i<seen.Length;i++)
                if (seen[i] < 0) PlayerPrefs.DeleteKey("DeliveryStory."+StoryKeys[i]);
                else PlayerPrefs.SetInt("DeliveryStory."+StoryKeys[i],seen[i]);
        SessionState.SetBool("Delivery.SimulateTouch", previousSimulation);
        RemoveTestInput();
        File.WriteAllText(Work+"result.txt",report+final);
        step = 0;
        lastReportedStep = -1;
        next = 0;
        report = "";
        EditorApplication.isPlaying = false;
    }
    // Dialogues followed right away by play end on 開始 (DeliveryStoryView.StartActionLabel) and offer 跳過 while story
    // remains. The frog ending names its own last buttons.
    static readonly HashSet<string> StartsPlay = new() { "Order","Counter","PickedUp","GraduateReply0","GraduateReply1","FrogQuizIntro" };
    static readonly Dictionary<string,string> EndingButtons = new() { {"FrogFeed","把豬排給他"}, {"FrogPrice","完成配送"} };

    static void ReadDialogue(int clicks = 64)
    {
        for (int pass = 0; pass < clicks && Read<DeliveryStoryView.Line[]>(view,"lines") != null; pass++)
        {
            var lines = Read<DeliveryStoryView.Line[]>(view,"lines");
            int index = Read<int>(view,"index");
            var line = lines[index];
            var message = Read<TMP_Text>(view,"message");
            foreach (char ch in System.Text.RegularExpressions.Regex.Replace(line.Text,"<[^>]+>",""))
                if (!char.IsWhiteSpace(ch)) CheckGlyph(message.font,ch);
            string key = Read<string>(view,"seenKey").Substring("DeliveryStory.".Length);
            var button = Read<Button>(view,"next").GetComponentInChildren<TMP_Text>();
            string want = index < lines.Length-1 ? "下一句" : StartsPlay.Contains(key) ? DeliveryStoryView.StartActionLabel :
                          EndingButtons.TryGetValue(key,out var ending) ? ending : "下一句";
            if (button.text != want) throw new Exception($"{key} line {index+1} button reads {button.text}, expected {want}");
            foreach (char ch in line.Speaker + button.text)
                if (!char.IsWhiteSpace(ch)) CheckGlyph(button.font,ch);
            var skip = Read<Button>(view,"skip");
            if (skip.gameObject.activeSelf)
            {
                var skipText = skip.GetComponentInChildren<TMP_Text>();
                string skipWant = "跳過";
                if (skipText.text != skipWant) throw new Exception($"{key} line {index+1} side button reads {skipText.text}, expected {skipWant}");
                foreach (char ch in skipText.text) CheckGlyph(skipText.font,ch);
            }
            if (index == lines.Length-1 && Read<bool>(view,"fullyShown")) Check(true,$"{key} last button reads {want}");
            view.GetType().GetField("lastInputFrame",Hidden).SetValue(view,-1);
            Call(view,"Next");
        }
    }
    static void CheckGlyph(TMP_FontAsset font,char ch)
    {
        if (!font.HasCharacter(ch,true,true)) throw new Exception("Missing subtitle glyph "+ch);
    }

    static void CheckMusic(string expected)
    {
        var music = DeliveryMusic.Instance;
        Check(music != null,"A shared music player is installed");
        Call(music,"Update");
        var players = Read<AudioSource[]>(music,"sources");
        var active = players[Read<int>(music,"active")];
        Check(music.CurrentTrack == expected && active.clip && active.clip.name == expected && active.isPlaying,
            "Music follows the current scene: " + expected);
    }
    static void Wait(double seconds) => next = EditorApplication.timeSinceStartup+seconds;

    static void ReachDeliveryGoal()
    {
        var p = DeliveryRoute.Goal;
        if (Physics.Raycast(p+Vector3.up*4,Vector3.down,out var ground,7,~0,QueryTriggerInteraction.Ignore))
            p.y = ground.point.y;
        Call(story,"PutBike",p+Vector3.up*.05f,run.transform.rotation);
        Call(run,"Update");
    }

    static void CheckVisibleGoal(Vector3 goal, string description)
    {
        var nav = UnityEngine.Object.FindAnyObjectByType<DeliveryNavigation>();
        var zone = Read<GameObject>(nav,"zone");
        var offset = zone ? zone.transform.position-goal : Vector3.positiveInfinity;
        offset.y = 0;
        Check(zone && zone.activeInHierarchy && zone.GetComponent<MeshRenderer>().enabled && offset.sqrMagnitude < .01f,description);
    }

    static void Play()
    {
        if (mode == "music-menu") { CheckMenuMusic(); return; }
        if (mode == "catalogue") { CheckCatalogue(); return; }
        if (step == 1)
        {
            run = DeliveryRun.Instance;
            // Wait for the game view and audio player to finish initializing before driving input.
            if (!run || !UnityEngine.Object.FindAnyObjectByType<DeliveryHUD>() ||
                !Application.isFocused || Time.frameCount < 5 || !DeliveryMusic.Instance ||
                DeliveryMusic.Instance.CurrentTrack == null) return;
            Check(run.Phase == DeliveryPhase.Order,"Normal level opens the a咖 order");
            CheckMusic("Cafe");
            Vector3 firstSpawn = run.transform.position;
            run.Advance();
            if (run.Phase == DeliveryPhase.Tutorial) run.Advance();
            story = run.GetComponent<DeliveryStory>();
            view = run.GetComponent<DeliveryStoryView>();
            Check(view.Talking && Time.timeScale == 0,"Order dialogue freezes gameplay");
            ReadDialogue();
            Check(run.Phase == DeliveryPhase.PickupRide && Time.timeScale == 1 && !GameProgress.InLevel,"Pickup ride has no delivery countdown");
            Check(run.transform.position == firstSpawn && firstSpawn.z < -200,"Order ends on the bike at Hi-Life without teleporting");
            ReachDeliveryGoal();
            Check(run.Phase == DeliveryPhase.PickupRide && run.Stage == 1,
                "Riding past the roundabout without an order keeps the objective at the cafe");
            step = 29;
            Wait(.4);
        }
        else if (step == 29)
        {
            var hud = UnityEngine.Object.FindAnyObjectByType<DeliveryHUD>();
            var objective = Read<TMP_Text>(hud,"destination");
            var distance = Read<TMP_Text>(hud,"finishDistance");
            Check(objective.isActiveAndEnabled && objective.text == "a咖牛排" && distance.text.StartsWith("先取餐"),
                "The visible HUD keeps directing the rider to pickup even at the gate");
            var timer = Read<RectTransform>(hud,"timePanel");
            var boxes = Read<List<RectTransform>>(hud,"boxes");
            Check(!timer.gameObject.activeInHierarchy && boxes.Count == 10 && boxes[0].gameObject.activeInHierarchy &&
                run.Remaining == run.Duration,"The first ride hides the timer tile and keeps meal health visible before pickup");
            foreach (char ch in "先取餐按下車") CheckGlyph(distance.font,ch);
            var nav = UnityEngine.Object.FindAnyObjectByType<DeliveryNavigation>();
            Vector3 pickup = Read<Vector3>(nav,"goal");
            var cafeFrame = Read<Transform>(story,"cafeFrame");
            Vector3 front = cafeFrame.InverseTransformPoint(pickup);
            Check(Mathf.Abs(front.x-16.12f) < .1f && front.z < -1 && front.z > -4 && pickup.z > -7.35f && pickup.z < 0,
                "The minimap route and pickup distance end on the street right in front of the a咖 door");
            var zone = Read<GameObject>(nav,"zone");
            Check(!zone || !zone.activeInHierarchy,"The ride to a咖 shows no green parking marker");
            var beacon = Read<GameObject>(nav,"beacon");
            Check(beacon && beacon.activeInHierarchy &&
                  Vector2.Distance(new(beacon.transform.position.x,beacon.transform.position.z),new(pickup.x,pickup.z)) < .2f,
                "The ride to a咖 shows the cyan light column in front of the door");
            var hint = Read<TMP_Text>(story,"walkHint");
            Check(!hint || !hint.gameObject.activeInHierarchy,"No instruction text sits at the bottom of the screen while riding to a咖");
            int meals = PlayerStats.Deliveries;
            run.ResolveHit(HitKind.Car,null);
            Check(PlayerStats.Deliveries == meals-2,"A car contact before reaching a咖 already costs meals");
            Check(Mathf.Abs(DeliveryRules.HitGraceSeconds-.8f) < .001f && run.HitGraceRemaining > .79f && run.HitGraceRemaining <= .801f,
                "A hit grants exactly 0.8 seconds of shared collision protection");
            run.GetType().GetField("invulnerableUntil",Hidden).SetValue(run,Time.time+.01f);
            run.ResolveHit(HitKind.Car,null);
            Check(PlayerStats.Deliveries == meals-2,"A collision just before the grace expires cannot remove another meal");
            run.GetType().GetField("invulnerableUntil",Hidden).SetValue(run,Time.time-.01f);
            run.ResolveHit(HitKind.Car,null);
            Check(PlayerStats.Deliveries == meals-4,"A collision after the grace expires can damage again");
            PlayerStats.AddDeliveries(meals-PlayerStats.Deliveries);
            Call(story,"PutBike",new Vector3(pickup.x-14,.05f,-2),Quaternion.LookRotation(Vector3.right));
            step = 30;
            Wait(.45);
        }
        else if (step == 30)
        {
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work+"pickup-approach.png"));
            step = 31;
            Wait(.32);
        }
        else if (step == 31)
        {
            Call(story,"UpdateCafeStop");
            var hint = Read<TMP_Text>(story,"walkHint");
            Check(!hint || !hint.gameObject.activeInHierarchy,"Riding toward a咖 does not show the dismount prompt early");
            Vector3 stop = DeliveryRoute.PickupStop;
            if (Physics.Raycast(stop+Vector3.up*4,Vector3.down,out var road,7,~0,QueryTriggerInteraction.Ignore)) stop.y = road.point.y;
            Call(story,"PutBike",stop+Vector3.up*.05f,Quaternion.LookRotation(Vector3.right));
            Call(story,"UpdateCafeStop");
            hint = Read<TMP_Text>(story,"walkHint");
            Check(hint && hint.gameObject.activeInHierarchy && hint.text == MobileControlHints.Pick("按 E 下車","點選互動下車") && run.Phase == DeliveryPhase.PickupRide,
                "Stopping in front of a咖 shows the dismount prompt");
            Call(story,"Dismount");
            Check(run.Phase == DeliveryPhase.PickupWalk && Time.timeScale == 1 && Read<Camera>(story,"walkCamera").enabled,
                "Dismounting at the door switches to walking view without freezing traffic");
            Check(!run.GetComponentInChildren<RiderArms>(true).gameObject.activeInHierarchy &&
                run.GetComponentInChildren<Transform>() != null && Read<List<GameObject>>(story,"riderParts").Count >= 3,
                "Arms, gloves and rider body hide on dismount");
            var cafe = Read<Transform>(story,"cafeInterior");
            Check(cafe && cafe.childCount > 30 && Read<Mesh>(story,"cafeCut"),"Cafe has its furniture and an open storefront mesh");
            Vector3 feet = cafe.TransformPoint(new Vector3(16.12f,.15f,-.53f));
            var forwardIntoCafe = cafe.TransformDirection(Vector3.forward);
            for (int i=0;i<17;i++) feet = (Vector3)Call(story,"TryWalk",feet,forwardIntoCafe*.095f,false);
            Check((bool)Call(story,"InCafe",feet),"Walking crosses the open cafe door without the old storefront collider blocking it. Local walk position: " + cafe.InverseTransformPoint(feet));
            var cam = Read<Camera>(story,"walkCamera");
            cam.transform.SetPositionAndRotation(cafe.TransformPoint(new Vector3(16,1.68f,.70f)),
                Quaternion.LookRotation(forwardIntoCafe));
            story.GetType().GetField("walkHeading",Hidden).SetValue(story,cam.transform.eulerAngles.y);
            story.GetType().GetField("walkPitch",Hidden).SetValue(story,1f);
            step = 24;
            Wait(.30);
        }
        else if (step == 24)
        {
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work+"cafe-walk-in.png"));
            step = 25;
            Wait(.45);
        }
        else if (step == 25)
        {
            QueueInteractionInput();
            step = 40;
            Wait(.25);
        }
        else if (step == 40)
        {
            RemoveTestInput();
            Check(run.Phase == DeliveryPhase.PickupWalk && !view.Talking,"Pressing the interaction button by the door cannot pick up the order");
            var cafe = Read<Transform>(story,"cafeInterior");
            var clerk = Read<Pedestrian>(story,"cafeClerk");
            var cam = Read<Camera>(story,"walkCamera");
            Check(clerk && clerk.transform.IsChildOf(cafe) && clerk.transform.localPosition.z > 7.56f &&
                clerk.GetComponentInChildren<Renderer>() &&
                System.Array.TrueForAll(clerk.GetComponentsInChildren<Collider>(true),c => !c.enabled),
                "The clerk stands behind the counter without blocking the walking path");
            Vector3 feet = cam.transform.position-Vector3.up*1.59f;
            Vector3 forward = cafe.TransformDirection(Vector3.forward);
            for (int i = 0; i < 55; i++) feet = (Vector3)Call(story,"TryWalk",feet,forward*.10f,false);
            cam.transform.position = feet+Vector3.up*1.59f;
            step = 41;
            Wait(.27);
        }
        else if (step == 41)
        {
            var cam = Read<Camera>(story,"walkCamera");
            var clerk = Read<Pedestrian>(story,"cafeClerk");
            var point = clerk.head.position+Vector3.up*.10f;
            cam.transform.LookAt(point);
            story.GetType().GetField("walkHeading",Hidden).SetValue(story,cam.transform.eulerAngles.y);
            story.GetType().GetField("walkPitch",Hidden).SetValue(story,Mathf.DeltaAngle(0,cam.transform.eulerAngles.x));
            Vector3 image = cam.WorldToViewportPoint(point);
            Check(image.z > 0 && image.x > .2f && image.x < .8f && image.y > .4f && image.y < .86f &&
                !Physics.Linecast(cam.transform.position,point,~0,QueryTriggerInteraction.Ignore),
                "The customer's first-person view has a clear sightline to the clerk");
            var hint = Read<TMP_Text>(story,"walkHint");
            Check(hint.isActiveAndEnabled && hint.text == MobileControlHints.Pick("按 E / A 向店員取餐","點選互動向店員取餐"),"The counter identifies the clerk and shows the original interaction controls");
            Check(!Read<Image>(view,"subtitleBacking").gameObject.activeSelf,"The clerk prompt replaces the earlier out-of-range message");
            foreach (char ch in "向店員取餐") CheckGlyph(hint.font,ch);
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work+"cafe-clerk.png"));
            step = 42;
            Wait(.25);
        }
        else if (step == 42)
        {
            QueueInteractionInput();
            step = 43;
            Wait(.29);
        }
        else if (step == 43)
        {
            RemoveTestInput();
            Check(run.Phase == DeliveryPhase.Story && Time.timeScale == 1 && view.Talking && Read<string>(view,"seenKey") == "DeliveryStory.Counter",
                "The interaction button by the clerk opens the existing pickup conversation without freezing traffic");
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work+"cafe-clerk-dialogue.png"));
            step = 44;
            Wait(.25);
        }
        else if (step == 44)
        {
            ReadDialogue();
            Check(run.Phase == DeliveryPhase.PickupGame && Time.timeScale == 1,"Counter dialogue opens the rightward pickup challenge without freezing traffic");
            CheckMusic("Pickup");
            for (int i = 0; i < 90 && Read<int>(story,"failedAttempts") == 0; i++) Call(story,"StepPickup",.02f,0f);
            Check(Read<int>(story,"failedAttempts") > 0,"Touching a gate restarts pickup");
            SolvePickup();
            Check(Read<Button>(story,"pickupConfirm").interactable,"Reachable pickup course enables meal confirmation at its far edge");
            Read<Button>(story,"pickupConfirm").onClick.Invoke();
            ReadDialogue();
            Check(run.Phase == DeliveryPhase.PickupWalk && Read<bool>(story,"hasFood"),"Confirmed order returns to walking with the meal");
            Read<Camera>(story,"walkCamera").transform.position = run.transform.position + Vector3.up*1.59f;
            step = 60;
            Wait(.2); // allow controls to change from dialogue to walking
        }
        else if (step == 60)
        {
            QueueInteractionInput();
            step = 36;
            Wait(.35);
        }
        else if (step == 36)
        {
            RemoveTestInput();
            Check(run.Phase == DeliveryPhase.Playing && GameProgress.InLevel && Time.timeScale == 1 &&
                run.CountdownText.Length == 0 && run.Remaining > run.Duration-2,
                "Interacting near the bike after pickup starts delivery immediately");
            Check(run.GetComponentInChildren<RiderArms>(true).gameObject.activeInHierarchy,
                "The rider rig returns when the player gets back on the bike");
            step = 2;
            Wait(.35);
        }
        else if (step == 2 && run.Phase == DeliveryPhase.Playing)
        {
            Check(GameProgress.InLevel && run.Stage == 1,"Remount starts the first delivery");
            CheckMusic("Road1");
            CheckThrottleCooldown();
            var hud = UnityEngine.Object.FindAnyObjectByType<DeliveryHUD>();
            var clock = Read<TMP_Text>(hud,"clock");
            Check(clock.isActiveAndEnabled && clock.text.StartsWith("00:") && run.Remaining < run.Duration,
                "The delivery timer appears and runs after pickup and remount");
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work+"pickup-timer-active.png"));
            var heading = (DeliveryRoute.Goal-DeliveryRoute.Points[^2]).normalized;
            Call(story,"PutBike",DeliveryRoute.Goal-heading*6+Vector3.up*.09f,Quaternion.LookRotation(heading));
            step = 32;
            Wait(.4);
        }
        else if (step == 32)
        {
            CheckVisibleGoal(DeliveryRoute.Goal,"The level 1 finish is visible on the roundabout");
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work+"roundabout-finish.png"));
            step = 33;
            Wait(.32);
        }
        else if (step == 33)
        {
            ReachDeliveryGoal();
            Check(run.Phase == DeliveryPhase.Cleared,"First delivery arrival gives its normal result");
            run.Advance();
            var gate = run.GetComponent<GateEntranceSequence>();
            Check(gate && gate.Active && run.Phase == DeliveryPhase.GateIntro && Time.timeScale == 0,
                "Existing gate cinematic and actors start when stage one is cleared");
            if (mode == "pickup") { End("PASS stage 1 and gate handoff"); return; }
            step = 3;
            Wait(.25);
        }
        else if (step >= 3) ContinueCheck();
    }

    static partial void ContinueCheck();

    static void CheckRiderSilence(string context)
    {
        var engine = run.GetComponent<EngineAudio>();
        Check(engine != null,"The rider has engine audio during " + context);
        Check(!engine.enabled && System.Array.TrueForAll(run.GetComponentsInChildren<AudioSource>(true),source => !source.isPlaying),
            "Every motorcycle source is stopped and engine playback is disabled during " + context);
        foreach (var other in Object.FindObjectsByType<EngineAudio>(FindObjectsInactive.Exclude))
            Check(!other.enabled && System.Array.TrueForAll(Read<AudioSource[]>(other,"layers"),source => !source || !source.isPlaying),
                "No extra engine instance can keep playing during " + context);
        Call(engine,"LateUpdate");
        var layers = Read<AudioSource[]>(engine,"layers");
        Check(System.Array.TrueForAll(layers,s => s.mute) && Read<AudioSource>(engine,"whine").mute,
            "Every engine voice is muted during " + context);
        var throttle = run.GetComponentInChildren<ThrottleSound>();
        Call(throttle,"Update");
        Check(Read<AudioSource>(throttle,"src").mute && !AudioListener.pause,
            "Throttle sound is muted while story music can continue during " + context);
    }

    static void CheckThrottleCooldown()
    {
        var sound = run.GetComponentInChildren<ThrottleSound>();
        var bike = Read<MotorcycleController>(sound,"bike");
        var input = bike.GetType().GetField("throttleInput",Hidden);
        var nextPlay = sound.GetType().GetField("nextPlayAt",Hidden);
        input.SetValue(bike,0f);
        Call(sound,"Update");
        nextPlay.SetValue(sound,0d);
        input.SetValue(bike,1f);
        Call(sound,"Update");
        double next = (double)nextPlay.GetValue(sound);
        Check(Read<AudioSource>(sound,"src").isPlaying && next > Time.unscaledTimeAsDouble+29.9,
            "Hus plays on a fresh press and sets a thirty-second cooldown");
        input.SetValue(bike,0f);
        Call(sound,"Update");
        input.SetValue(bike,1f);
        Call(sound,"Update");
        Check((double)nextPlay.GetValue(sound) == next,"Repeated throttle presses cannot bypass the Hus cooldown");
        nextPlay.SetValue(sound,Time.unscaledTimeAsDouble-1);
        Call(sound,"Update");
        Check((double)nextPlay.GetValue(sound)<Time.unscaledTimeAsDouble,
            "Holding the throttle does not automatically replay Hus when the cooldown expires");
        input.SetValue(bike,0f);
        Call(sound,"Update");
        input.SetValue(bike,1f);
        Call(sound,"Update");
        Check((double)nextPlay.GetValue(sound)>Time.unscaledTimeAsDouble+29.9,
            "A new throttle press after the cooldown can play Hus again");
        input.SetValue(bike,0f);
        Call(sound,"Update");
    }

    static void CheckMenuMusic()
    {
        if (step == 1)
        {
            if (!DeliveryMusic.Instance || !Object.FindAnyObjectByType<MainMenu>()) return;
            CheckMusic("Menu");
            var audio = Read<AudioSource[]>(DeliveryMusic.Instance,"sources");
            int count = Object.FindObjectsByType<DeliveryMusic>(FindObjectsInactive.Include).Length;
            Check(count == 1,"The menu has exactly one music player");
            AudioListener.pause = true;
            Call(DeliveryMusic.Instance,"Update");
            Check(System.Array.TrueForAll(audio,source => !source.ignoreListenerPause),
                "Music respects the shared audio pause state");
            AudioListener.pause = false;
            Object.FindAnyObjectByType<MainMenu>().StartChallenge();
            step = 2;
            Wait(1);
        }
        else if (step == 2)
        {
            if (!DeliveryRun.Instance) return;
            run = DeliveryRun.Instance;
            CheckMusic("Cafe");
            Check(Object.FindObjectsByType<DeliveryMusic>(FindObjectsInactive.Include).Length == 1,
                "The music player survives the menu-to-game transition without duplication");
            Call(run,"SetStoryPhase",DeliveryPhase.Failed);
            CheckMusic("Failed");
            Call(run,"SetStoryPhase",DeliveryPhase.Order);
            End("PASS menu, scene transition, pause compatibility and failure music");
        }
    }

    static void GatePlay()
    {
        var gate = run.GetComponent<GateEntranceSequence>();
        gate.PreviewDriven = true;
        for (int i = 0; i < 400 && gate.Current != GateEntranceSequence.Moment.Result; i++)
        {
            float balance = 0;
            if (gate.Current == GateEntranceSequence.Moment.Balance)
            {
                var tray = gate.Game;
                balance = Mathf.Clamp(-1.1f*tray.Position[1]-.65f*tray.Velocity[1]-.20f,-1f,1f);
            }
            gate.PreviewTick(.05f,balance,true);
        }
        Check(gate.Current == GateEntranceSequence.Moment.Result && gate.CanContinue,"Original gate brake and balance work in the story");
        gate.Continue();
        Check(run.Phase == DeliveryPhase.Playing && run.Stage == 2 && GameProgress.InLevel &&
            Time.timeScale == 1 && run.CountdownText.Length == 0 && run.Remaining == run.Duration,
            "Confirming the rescue result starts the second timer immediately");
        Wait(.35);
    }

    static void SolvePickup()
    {
        const float dt = .025f;
        const float dy = 236 * dt;
        story.GetType().GetMethod("ResetPickupAttempt",Hidden).Invoke(story,null);
        var layers = new List<Dictionary<int,int>> {new() {{0,0}}};
        var gates = new[] {200,420,640,860};
        var gaps = new[] {63,-61,54,-50};
        for (int frame = 1; frame <= 288; frame++)
        {
            var reachable = new Dictionary<int,int>();
            float x = Mathf.Min(1050,28+142*dt*frame);
            foreach (int from in layers[frame-1].Keys)
            for (int input = -1; input <= 1; input++)
            {
                int to = from + input;
                float y = to*dy;
                if (Mathf.Abs(y) > 112 || reachable.ContainsKey(to)) continue;
                bool hit = false;
                for (int i=0;i<gates.Length;i++) hit |= Mathf.Abs(x-gates[i]) < 24.3f && Mathf.Abs(y-gaps[i]) > 33.7f;
                for (int i=0;i<3;i++)
                {
                    float ballY = Mathf.Sin(frame*dt*(1.8f+i*.19f)+i*1.6f)*94;
                    hit |= (new Vector2((305+220*i)-x,ballY-y)).sqrMagnitude < 30*30;
                }
                if (!hit) reachable[to] = from;
            }
            layers.Add(reachable);
        }
        var inputs = new int[layers.Count-1];
        int pos = 0;
        foreach (int candidate in layers[^1].Keys) { pos = candidate; break; }
        for (int i=inputs.Length;i>0;i--)
        {
            int from = layers[i][pos];
            inputs[i-1] = pos-from;
            pos = from;
        }
        foreach (int input in inputs) Call(story,"StepPickup",dt,(float)input);
    }
}
