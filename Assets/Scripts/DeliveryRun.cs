using System;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Gameplay phase of a delivery run, in the order a stage normally goes through.</summary>
public enum DeliveryPhase
{
    Order,      // the order card (first stage)
    Tutorial,   // first run only
    Countdown,  // 3-2-1-GO!
    Playing,
    Cleared,    // stage 1 delivered
    Failed,     // out of time, or fewer than 6 meals at stage 2 / 3
    Won,        // stage 3 delivered
    GateIntro,
    Story,
    PickupRide,
    PickupWalk,
    PickupGame,
    FinalWalk
}

/// <summary>Why a stage ended on the fired card.</summary>
public enum DeliveryFailure { None, TimeUp, MealsShort }

/// <summary>Owns the three-stage delivery run and its gameplay phase.</summary>
public sealed class DeliveryRun : MonoBehaviour
{
    const string TutorialPreference = "DeliveryRun.TutorialSeen";

    public static DeliveryRun Instance { get; private set; }

    public float HitGraceRemaining => Mathf.Max(0f, invulnerableUntil - Time.time);
    public bool Running => Phase == DeliveryPhase.Playing;
    public bool WalkingToHandoff => Phase == DeliveryPhase.FinalWalk;
    public bool AtFinalParking => Running && Stage == GameProgress.LevelCount && motorcycle &&
        DeliveryRoute.Contains(motorcycle.transform.position);
    public bool CanParkAtCsie => AtFinalParking && Mathf.Abs(motorcycle.SpeedKmh) <= 5f;
    public bool CanHandOff => WalkingToHandoff && story && story.AtCsieDoor;
    public Transform WalkingView => WalkingToHandoff && story ? story.WalkingView : null;
    public bool KeepWorldRunning =>
        WalkingToHandoff || Phase is DeliveryPhase.PickupWalk or DeliveryPhase.PickupGame ||
        (Phase == DeliveryPhase.Story && story && story.WalkingView);
    public bool RidingToStory => Phase == DeliveryPhase.PickupRide;
    public bool WantsCursorLock => Running || RidingToStory || WalkingToHandoff || Phase == DeliveryPhase.PickupWalk;
    public bool UsesStoryScreen => Phase is DeliveryPhase.Story or DeliveryPhase.PickupRide or DeliveryPhase.PickupWalk or DeliveryPhase.PickupGame;
    DeliveryStory story;
    DeliveryStory Story
    {
        get
        {
            if (!story)
            {
                story = gameObject.AddComponent<DeliveryStory>();
                story.Initialize(this);
            }
            return story;
        }
    }
    public DeliveryPhase Phase { get; private set; } = DeliveryPhase.Order;
    public float Remaining { get; private set; }
    public string CountdownText { get; private set; } = string.Empty;
    public int Stage { get; private set; } = 1;
    public TreasureData Reward { get; private set; }
    public DeliveryFailure Failure { get; private set; }
    public event Action<int> Damaged;
    public event Action<HitResult> Protected;

    MotorcycleController motorcycle;
    float countdownElapsed;
    float invulnerableUntil;
    bool initialized;
    readonly System.Collections.Generic.List<Behaviour> suspendedBikeSounds = new();

    /// <summary>True while the delivery phase is not actively driving, or the pause menu is open.</summary>
    public static bool ShouldFreezeGameplay =>
        Instance != null && ((!Instance.Running && !Instance.RidingToStory) || PauseMenu.IsPaused);

    /// <summary>A card is on screen (order, tutorial, cleared, failed, won): the engine goes quiet. Not the 3-2-1
    /// countdown, where it keeps running for the start.</summary>
    public static bool ShowingCard =>
        Instance != null && !Instance.Running && !Instance.RidingToStory && Instance.Phase != DeliveryPhase.Countdown;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Instance = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void InstallSpawner()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        SpawnIfNeeded();
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single) SpawnIfNeeded();
    }

    static void SpawnIfNeeded()
    {
        // 自由模式 has no delivery run (FreeRide sets the bike up instead)
        if (GameMode.IsFree || FindAnyObjectByType<MainMenu>() != null || FindAnyObjectByType<DeliveryRun>() != null) return;
        var bike = FindAnyObjectByType<MotorcycleController>();
        if (bike != null) bike.gameObject.AddComponent<DeliveryRun>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        motorcycle = GetComponent<MotorcycleController>();
        if (motorcycle == null) motorcycle = FindAnyObjectByType<MotorcycleController>();
        var engineering = GameObject.Find("engBuilding");
        DeliveryRoute.SetEngineeringGoal(engineering ? engineering.transform : null);
        Stage = Mathf.Clamp(GameProgress.Level, 1, GameProgress.LevelCount);
        Remaining = DurationFor(Stage);
        Reward = null;
        initialized = true;
        GameProgress.StopLevel();
        SetPhase(DeliveryPhase.Order);
    }

    void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
            RefreshGameplayTimeScale();
        }
    }

    void Update()
    {
        if (!initialized || PauseMenu.IsPaused) return;

        if (Phase == DeliveryPhase.Countdown)
        {
            UpdateCountdown();
            return;
        }

        if (!Running && !WalkingToHandoff) return;

        if (Running)
        {
            if (story) story.RidingBeat();
            if (Stage < GameProgress.LevelCount && AtGoal())
            {
                CompleteStage();
                return;
            }
            if (CanParkAtCsie && Application.isFocused && DeliveryStory.Interact)
            {
                Story.BeginCsieWalk();
                return;
            }
            Remaining = Mathf.Max(0f, Remaining - Time.deltaTime);
            if (Remaining <= 0f) Fail(DeliveryFailure.TimeUp);
        }
    }

    /// <summary>Advances order, first-run tutorial, or a cleared stage.</summary>
    public void Advance()
    {
        switch (Phase)
        {
            case DeliveryPhase.Order:
                if (PlayerPrefs.GetInt(TutorialPreference, 0) == 0) SetPhase(DeliveryPhase.Tutorial);
                else BeginOrderStory();
                break;
            case DeliveryPhase.Tutorial:
                PlayerPrefs.SetInt(TutorialPreference, 1);
                PlayerPrefs.Save();
                BeginOrderStory();
                break;
            case DeliveryPhase.Cleared:
                if (GameProgress.Finished || GameProgress.Level > GameProgress.LevelCount) return;
                Stage = Mathf.Clamp(GameProgress.Level, 1, GameProgress.LevelCount);
                Remaining = DurationFor(Stage);
                Reward = null;
                if (Stage == 2) BeginGateIntro();
                else
                {
                    SetStoryPhase(DeliveryPhase.Story);
                    Story.BeginGraduate();
                }
                break;
            case DeliveryPhase.Countdown:
            case DeliveryPhase.Playing:
            case DeliveryPhase.Failed:
            case DeliveryPhase.Won:
                break;   // final cards offer the lobby or free riding in DeliveryHUD
        }
    }

    /// <summary>Starts a new run at stage 1, skipping order and tutorial directly to the countdown.</summary>
    public void Restart()
    {
        if (story) story.ResetStory();
        GameProgress.NewGame();
        Stage = 1;
        Remaining = DurationFor(Stage);
        Reward = null;
        invulnerableUntil = 0f;
        if (motorcycle == null) motorcycle = FindAnyObjectByType<MotorcycleController>();
        if (motorcycle != null) motorcycle.ResetForDeliveryRun();
        BeginCountdown();
    }

    /// <summary>Applies one NPC collision, including treasure protection and the shared invulnerability window.</summary>
    public void Hit(HitKind kind) => ResolveHit(kind, null);

    public void ResolveHit(HitKind kind, Transform actor)
    {
        // The ride to a咖 already carries the order: its contacts cost meals like a stage.
        if ((!Running && !RidingToStory) || PauseMenu.IsPaused || kind == HitKind.Obstacle) return;
        void React()
        {
            if (!actor) return;
            if (actor.TryGetComponent<Pedestrian>(out var person)) person.ReactToBike(motorcycle);
            else if (actor.TryGetComponent<TrafficVehicle>(out var vehicle)) vehicle.ReactToBike(motorcycle, kind);
        }
        if (HitGraceRemaining > 0f)
        {
            // The order stays protected, but a second NPC still reacts to the impact.
            React();
            return;
        }

        DeliveryRules.ImpactRule impact = DeliveryRules.Impact(kind);
        if (impact.MealsLost <= 0) return;

        int before = PlayerStats.Deliveries;
        HitResult result = PlayerStats.TakeHit(kind, impact.MealsLost);
        // Even a shield or a treasure effect that blocks this contact protects against a second overlapping collider.
        invulnerableUntil = Time.time + DeliveryRules.HitGraceSeconds;
        bool pushAside = result is HitResult.Bounced or HitResult.Shielded or HitResult.Guarded or HitResult.Invincible;
        if (pushAside && actor)
        {
            if (actor.TryGetComponent<DeliveryEventActor>(out var special))
                special.YieldFrom(transform.position, 3);
            else if (TrafficSystem.Instance)
                TrafficSystem.Instance.BounceFromPlayer(actor);
        }
        if (result != HitResult.Dodged && result != HitResult.Bounced && result != HitResult.PassedThrough) React();
        if (result != HitResult.Damaged)
        {
            if (result is HitResult.Bounced or HitResult.Shielded or HitResult.Guarded)
                motorcycle.PlayDeliveryProtectFeedback();
            Protected?.Invoke(result);
            return;
        }

        int actualLoss = Mathf.Max(0, before - PlayerStats.Deliveries);
        if (actualLoss > 0) Damaged?.Invoke(actualLoss);

        motorcycle.ApplyDeliverySlow(impact.SlowFraction);
        motorcycle.PlayDeliveryHitFeedback();
    }

    bool AtGoal()
    {
        if (motorcycle == null) motorcycle = FindAnyObjectByType<MotorcycleController>();
        if (motorcycle == null) return false;

        return DeliveryRoute.Contains(motorcycle.transform.position);
    }

#if UNITY_EDITOR
    public void TestArrival()
    {
        if (!Running || PauseMenu.IsPaused) return;
        var body = motorcycle.GetComponent<Rigidbody>();
        body.position = DeliveryRoute.Goal + Vector3.up * .04f;
        body.linearVelocity = Vector3.zero;
        if (Stage < GameProgress.LevelCount) CompleteStage();
    }
#endif

    void CompleteStage()
    {
        // The first delivery has no meal threshold. Later stages require enough meals before the reward is drawn.
        if (!DeliveryRules.HasEnoughMeals(Stage, PlayerStats.Deliveries))
        {
            Fail(DeliveryFailure.MealsShort);
            return;
        }

        int justCompleted = Stage;
        if (justCompleted >= GameProgress.LevelCount)
        {
            Story.EndCsieWalk();
            GameProgress.StopLevel();
            SetStoryPhase(DeliveryPhase.Story);
            Story.BeginFrogEnding();
            return;
        }

        Reward = GameProgress.CompleteLevel();
        SetPhase(DeliveryPhase.Cleared);
    }

    internal void HandOffAtCsie()
    {
        if (CanHandOff) CompleteStage();
    }

    void Fail(DeliveryFailure reason)
    {
        if (!Running && !WalkingToHandoff) return;
        if (story) story.EndCsieWalk();
        Failure = reason;
        GameProgress.StopLevel();
        SetPhase(DeliveryPhase.Failed);
    }

    void BeginCountdown()
    {
        countdownElapsed = 0f;
        CountdownText = "3";
        SetPhase(DeliveryPhase.Countdown);
    }

    void BeginOrderStory()
    {
        SetPhase(DeliveryPhase.Story);
        Story.BeginOrder();
    }

    internal void SetStoryPhase(DeliveryPhase phase)
    {
        if (motorcycle && phase != DeliveryPhase.PickupRide) motorcycle.StopForDeliveryInterlude();
        SetPhase(phase);
    }

    internal void FinishPickup()
    {
        if (Phase == DeliveryPhase.PickupWalk) StartStage();
    }

    internal void FinishGraduateDialogue() => BeginCountdown();

    internal void FinishDelivery()
    {
        if (Phase != DeliveryPhase.Story || Stage != GameProgress.LevelCount) return;
        GameProgress.CompleteLevel();
        SetPhase(DeliveryPhase.Won);
    }

    void BeginGateIntro()
    {
        if (story) story.GateConfirmed();
        SetPhase(DeliveryPhase.GateIntro);
        var entrance = GetComponent<GateEntranceSequence>();
        if (!entrance) entrance = gameObject.AddComponent<GateEntranceSequence>();
        entrance.Begin(this);
    }

    /// <summary>Confirming the entrance result immediately starts stage 2 and its reward timers.</summary>
    public void FinishGateIntro()
    {
        if (Phase != DeliveryPhase.GateIntro) return;
        StartStage();
    }

    void UpdateCountdown()
    {
        countdownElapsed += Mathf.Min(Time.unscaledDeltaTime, .1f);
        if (countdownElapsed < 1f) CountdownText = "3";
        else if (countdownElapsed < 2f) CountdownText = "2";
        else if (countdownElapsed < 3f) CountdownText = "1";
        else if (countdownElapsed < 3.5f) CountdownText = "GO!";
        else StartStage();
    }

    void StartStage()
    {
        Failure = DeliveryFailure.None;
        GameProgress.StartLevel();
        Remaining = DurationFor(Stage);
        SetPhase(DeliveryPhase.Playing);
    }

    void SetPhase(DeliveryPhase phase)
    {
        Phase = phase;
        SetBikeAudio(phase is DeliveryPhase.Playing or DeliveryPhase.PickupRide or DeliveryPhase.Countdown);
        if (phase != DeliveryPhase.Countdown) CountdownText = string.Empty;
        CursorLock.Set(WantsCursorLock);
        RefreshGameplayTimeScale();
    }

    void SetBikeAudio(bool riding)
    {
        if (riding)
        {
            foreach (var sound in suspendedBikeSounds) if (sound) sound.enabled = true;
            suspendedBikeSounds.Clear();
            return;
        }
        foreach (var engine in FindObjectsByType<EngineAudio>(FindObjectsInactive.Exclude)) Suspend(engine);
        foreach (var throttle in FindObjectsByType<ThrottleSound>(FindObjectsInactive.Exclude)) Suspend(throttle);
        // Also stop horn, crash tails and any extra sources carried by the motorcycle.
        foreach (var source in GetComponentsInChildren<AudioSource>(true)) source.Stop();

        void Suspend(Behaviour sound)
        {
            if (!sound.enabled) return;
            suspendedBikeSounds.Add(sound);
            sound.enabled = false;
        }
    }

    /// <summary>Time limit of the current stage (also after it is cleared, for the result card).</summary>
    public float Duration => DurationFor(Stage);

    // the limits themselves are in DeliveryRules
    static float DurationFor(int stage) => DeliveryRules.ForStage(stage).Seconds;

    public static void RefreshGameplayTimeScale()
    {
        // Keep world traffic moving during the a咖 pickup sequence and the CSIE walk while the parked bike stays frozen.
        bool keepWorldRunning = Instance != null && Instance.KeepWorldRunning;
        Time.timeScale = (!keepWorldRunning && ShouldFreezeGameplay) || PauseMenu.IsPaused ? 0f : 1f;
    }
}
