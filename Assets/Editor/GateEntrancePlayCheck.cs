using System;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Explicit request-driven integration check. Never saves the scene or changes persistent game preferences.</summary>
[InitializeOnLoad]
public static class GateEntrancePlayCheck
{
    const string Work = GateEntranceBuilder.Work;
    static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static GateEntranceSequence sequence;
    static DeliveryRun run;
    static int step;
    static double started, holdUntil;
    static bool capturedMiss, capturedBalance;
    static int meals;
    static string report = "";
    static double nextStatus;

    static GateEntrancePlayCheck()
    {
        if (SessionState.GetBool("GateQA.Entering", false) && EditorApplication.isPlayingOrWillChangePlaymode)
        {
            step = 1;
            started = SessionState.GetFloat("GateQA.Start", 0);
            report = SessionState.GetString("GateQA.Report", "");
            SessionState.SetBool("GateQA.Entering", false);
        }
        else SessionState.SetBool("GateQA.Entering", false);
        EditorApplication.update += Poll;
    }

    static void Require(bool condition, string detail)
    {
        if (!condition) throw new Exception(detail);
        report += "PASS " + detail + "\n";
    }

    static float Steer(GateMealBalance game)
    {
        float p = 0, v = 0;
        int n = 0;
        for (int i = 0; i < 3; i++) if (!game.Fallen[i]) { p += game.Position[i]; v += game.Velocity[i]; n++; }
        return n == 0 ? 0 : Mathf.Clamp(-2.1f * p / n - 1.7f * v / n - .18f, -1, 1);
    }

    static void ModelChecks()
    {
        var idle = new GateMealBalance();
        for (int i = 0; i < 601; i++) idle.Step(1f / 60, 0);
        Require(idle.Finished && idle.Lost > 0, "Ignoring tray control causes food to fall");
        var controlled = new GateMealBalance();
        for (int i = 0; i < 601; i++) controlled.Step(1f / 60, Steer(controlled));
        Require(controlled.Finished && controlled.Lost == 0, "Responsive A/D control can save all three items");
        controlled.Reset();
        Require(controlled.Lost == 0 && controlled.Elapsed == 0, "Retry resets deterministic tray state");
    }

    static void Shot(string name)
    {
        Directory.CreateDirectory(Work + "/Previews");
        ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work + "/Previews/" + name + ".png"));
        holdUntil = EditorApplication.timeSinceStartup + .7;
    }

    static void Drive(bool balanceControl, bool brake)
    {
        for (int i = 0; i < 3; i++)
            sequence.PreviewTick(1f / 60, balanceControl ? Steer(sequence.Game) : 0, brake);
    }

    static void Poll()
    {
        if (!File.Exists(Work + "/QA.request") || File.Exists(Work + "/QAResult.txt")) return;
        if (EditorApplication.timeSinceStartup >= nextStatus)
        {
            nextStatus = EditorApplication.timeSinceStartup + 1;
            File.WriteAllText(Work + "/QAStatus.txt", $"Step={step}; Playing={EditorApplication.isPlaying}; Transition={EditorApplication.isPlayingOrWillChangePlaymode}; Compiling={EditorApplication.isCompiling}; Updating={EditorApplication.isUpdating}; Run={(DeliveryRun.Instance ? DeliveryRun.Instance.Phase.ToString() : "none")}; Scene={UnityEngine.SceneManagement.SceneManager.GetActiveScene().path}; Elapsed={EditorApplication.timeSinceStartup-started:0}");
        }
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        try
        {
            if (step == 0)
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != "Assets/Scenes/FirstPerson_CCU_Gate.unity")
                    throw new Exception("Open the existing FirstPerson_CCU_Gate scene before QA.");
                started = EditorApplication.timeSinceStartup;
                ModelChecks();
                step = 1;
                SessionState.SetBool("GateQA.Entering", true);
                SessionState.SetFloat("GateQA.Start", (float)started);
                SessionState.SetString("GateQA.Report", report);
                var gameView = EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView"));
                gameView.Show();
                gameView.Focus();
                EditorApplication.isPlaying = true;
                return;
            }
            if (EditorApplication.timeSinceStartup - started > 300) throw new Exception("Gate integration check timed out at step " + step);
            if (!EditorApplication.isPlaying || EditorApplication.timeSinceStartup < holdUntil) return;
            if (step == 1)
            {
                SessionState.SetBool("GateQA.Entering", false);
                run = DeliveryRun.Instance;
                if (!run) return;
                Require(!GameMode.IsFree, "Delivery mode owns the entrance; free ride is excluded");
                GateEntranceBuilder.Preview();
                sequence = run.GetComponent<GateEntranceSequence>();
                Require(sequence && sequence.Active && run.Phase == DeliveryPhase.GateIntro, "Real stage-clear -> advance path starts entrance");
                sequence.PreviewDriven = true;
                meals = PlayerStats.Deliveries;
                Require(GameProgress.Level == 2 && !GameProgress.InLevel && run.Remaining == DeliveryRules.ForStage(2).Seconds && Time.timeScale == 0,
                    "Stage 2 and treasure timers stay stopped during entrance");
                Require(UnityEngine.Object.FindObjectsByType<GateEntranceCast>(FindObjectsSortMode.None).Length == 1,
                    "One independent runtime cast is created");
                step = 2;
                return;
            }
            if (step == 2)
            {
                Drive(false, false);
                if (!capturedMiss && sequence.Current == GateEntranceSequence.Moment.NearMiss && sequence.MomentElapsed > .5f)
                { capturedMiss = true; Shot("01-gate-near-miss"); }
                if (sequence.Current != GateEntranceSequence.Moment.Result) return;
                Require(sequence.BrakeFailed && !sequence.CanContinue, "Missing brake window blocks continuation");
                sequence.Continue();
                Require(run.Phase == DeliveryPhase.GateIntro && PlayerStats.Deliveries == meals, "Brake failure never charges or advances");
                sequence.Retry();
                Require(sequence.Current == GateEntranceSequence.Moment.Brake, "Retry skips opening cinematic");
                step = 3;
            }
            if (step == 3)
            {
                Drive(false, true);
                if (sequence.Current != GateEntranceSequence.Moment.Balance) return;
                var pause = UnityEngine.Object.FindAnyObjectByType<PauseMenu>();
                pause.Pause();
                Require(PauseMenu.IsPaused, "Esc menu can pause the new interlude");
                float before = sequence.Game.Elapsed;
                sequence.PreviewTick(.08f, 1, true);
                Require(sequence.Game.Elapsed == before && run.Remaining == DeliveryRules.ForStage(2).Seconds && !GameProgress.InLevel,
                    "Pause freezes minigame and delivery timer");
                pause.Resume();
                Require(!PauseMenu.IsPaused && Time.timeScale == 0 && Cursor.lockState != CursorLockMode.Locked,
                    "Resume retains frozen world and unlocked interlude cursor");
                step = 4;
            }
            if (step == 4)
            {
                Drive(false, true);
                if (sequence.Current != GateEntranceSequence.Moment.Result) return;
                Require(sequence.Game.Lost > 0 && PlayerStats.Deliveries == meals, "Fallen items are pending until confirmation");
                Shot("02-spilled-result");
                step = 40;
                return;
            }
            if (step == 40)
            {
                int lost = sequence.Game.Lost;
                var confirm = (Button)typeof(GateEntranceSequence).GetField("continueButton", Private).GetValue(sequence);
                Require(confirm.IsInteractable(), "Valid spill result has a clickable continue button");
                confirm.onClick.Invoke();
                Require(run.Phase == DeliveryPhase.Playing && PlayerStats.Deliveries == meals - lost && GameProgress.InLevel &&
                    run.Remaining == run.Duration && run.CountdownText.Length == 0,
                    "Result button commits meal loss once and immediately starts stage 2");
                sequence.Continue();
                Require(PlayerStats.Deliveries == meals - lost, "Duplicate confirmation cannot charge twice");
                Require(run.GetComponentInChildren<Camera>().enabled, "Original rider camera is restored");
                var map = UnityEngine.Object.FindAnyObjectByType<Minimap>();
                Require(!map || map.GetComponentInParent<Canvas>().enabled, "Minimap restored after the interlude");
                step = 5;
                return;
            }
            if (step == 5)
            {
                if (run.Phase != DeliveryPhase.Playing) return;
                Require(GameProgress.InLevel && run.Remaining > run.Duration-2, "Stage 2 and reward timers run after confirmation");
                GateEntranceBuilder.Preview();
                sequence = run.GetComponent<GateEntranceSequence>();
                sequence.PreviewDriven = true;
                step = 6;
                return;
            }
            if (step == 6)
            {
                if (PauseMenu.IsPaused) UnityEngine.Object.FindAnyObjectByType<PauseMenu>().Resume();
                Drive(true, true);
                if (!capturedBalance && sequence.Current == GateEntranceSequence.Moment.Balance && sequence.Game.Elapsed > 3)
                { capturedBalance = true; Shot("03-balance-game"); }
                if (sequence.Current != GateEntranceSequence.Moment.Result) return;
                Require(!sequence.BrakeFailed && sequence.Game.Lost == 0 && sequence.CanContinue, "Full playable sequence can finish with all meals");
                var font = (TMP_FontAsset)typeof(GateEntranceSequence).GetField("gateFont", Private).GetValue(sequence);
                foreach (var label in sequence.GetComponentsInChildren<TMP_Text>(true))
                    foreach (char c in label.text) if (c > 127 && !char.IsWhiteSpace(c) && !font.HasCharacter(c, true, true))
                        throw new Exception("Missing entrance glyph: " + c);
                Require(true, "All entrance UI glyphs available");
                Shot("04-perfect-result");
                step = 7;
                return;
            }
            if (step == 7)
            {
                sequence.Continue();
                Require(PlayerStats.Deliveries == 10 && run.Phase == DeliveryPhase.Playing && run.CountdownText.Length == 0,
                    "Perfect result preserves meals and immediately resumes riding");
                File.WriteAllText(Work + "/QAResult.txt", report + "PASS: gate entrance integration complete. No scene saved.\n");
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
