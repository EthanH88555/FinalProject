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
    Boss
}

/// <summary>Owns the three-stage delivery run and its gameplay phase.</summary>
public sealed class DeliveryRun : MonoBehaviour
{
    const string TutorialPreference = "DeliveryRun.TutorialSeen";

    public static DeliveryRun Instance { get; private set; }

    public float HitGraceRemaining => Mathf.Max(0f, invulnerableUntil - Time.time);
    public bool Running => Phase is DeliveryPhase.Playing or DeliveryPhase.Boss;
    public bool RidingToStory => Phase == DeliveryPhase.PickupRide;
    public bool WantsCursorLock => Running || RidingToStory || Phase == DeliveryPhase.PickupWalk;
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
    public event Action<int> Damaged;
    public bool LaneViolation => lane.Violating;
    public float LaneCorrectionRemaining => lane.SecondsUntilFine;
    public float TrafficFineNotice { get; private set; }
    readonly DeliveryLaneEnforcement lane = new();

    MotorcycleController motorcycle;
    float countdownElapsed;
    float invulnerableUntil;
    bool initialized;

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
        lane.Configure(TrafficSystem.Instance ? TrafficSystem.Instance.Network : null, engineering ? engineering.transform : null);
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

        if (!Running || PauseMenu.IsPaused) return;

        UpdateLaneRule(Time.deltaTime);
        if (!Running) return;
        if (Phase == DeliveryPhase.Boss)
        {
            story.TickBoss(Time.deltaTime);
            return;
        }
        if (story) story.RidingBeat();

        if (AtGoal())
        {
            CompleteStage();
            return;
        }

        Remaining = Mathf.Max(0f, Remaining - Time.deltaTime);
        if (Remaining <= 0f) Fail();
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
                BeginGateIntro();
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

    void UpdateLaneRule(float dt)
    {
        if (PauseMenu.IsPaused) return;
        TrafficFineNotice = Mathf.Max(0, TrafficFineNotice - dt);
        if (!motorcycle || !lane.Step(dt, motorcycle.transform.position, motorcycle.transform.forward,
            Stage, Running, false)) return;
        // A route violation is not a collision: shields, dodge and the impact grace window do not cancel it.
        int before = PlayerStats.Deliveries;
        PlayerStats.AddDeliveries(-DeliveryRules.LaneFineMeals);
        TrafficFineNotice = 1.5f;
        if (Phase == DeliveryPhase.Boss) story.RecordBossFine();
        int loss = before - PlayerStats.Deliveries;
        if (loss > 0) Damaged?.Invoke(loss);
        if (PlayerStats.Deliveries <= 0) Fail();
    }

    public void ResolveHit(HitKind kind, Transform actor)
    {
        if (!Running || PauseMenu.IsPaused || kind == HitKind.Obstacle) return;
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
        if (result == HitResult.Bounced && actor)
        {
            if (actor.TryGetComponent<DeliveryEventActor>(out var special))
                special.YieldFrom(transform.position, 3);
            else if (TrafficSystem.Instance)
                TrafficSystem.Instance.BounceFromPlayer(actor);
        }
        if (result != HitResult.Dodged && result != HitResult.Bounced && result != HitResult.PassedThrough) React();
        if (result != HitResult.Damaged) return;

        int actualLoss = Mathf.Max(0, before - PlayerStats.Deliveries);
        if (actualLoss > 0) Damaged?.Invoke(actualLoss);

        motorcycle.ApplyDeliverySlow(impact.SlowFraction);
        motorcycle.PlayDeliveryHitFeedback();
        if (PlayerStats.Deliveries <= 0 && Phase == DeliveryPhase.Boss)
            story.LoseBoss("餐點全部損失。");
    }

    bool AtGoal()
    {
        if (motorcycle == null) motorcycle = FindAnyObjectByType<MotorcycleController>();
        if (motorcycle == null) return false;

        Vector3 player = motorcycle.transform.position;
        Vector3 goal = DeliveryRoute.Goal;
        player.y = 0f;
        goal.y = 0f;
        float radius = Mathf.Max(0f, DeliveryRoute.Radius);
        return (player - goal).sqrMagnitude <= radius * radius &&
            (Stage != 2 || Vector3.Dot(motorcycle.transform.forward,DeliveryRoute.Eastbound) >= .45f);
    }

#if UNITY_EDITOR
    public void TestArrival()
    {
        if (!Running || PauseMenu.IsPaused) return;
        var body = motorcycle.GetComponent<Rigidbody>();
        body.position = DeliveryRoute.Goal + Vector3.up * .04f;
        body.linearVelocity = Vector3.zero;
        CompleteStage();
    }
#endif

    void CompleteStage()
    {
        // The first delivery has no meal threshold. Later stages require enough meals before the reward is drawn.
        if (!DeliveryRules.HasEnoughMeals(Stage, PlayerStats.Deliveries))
        {
            Fail();
            return;
        }

        int justCompleted = Stage;
        if (justCompleted >= GameProgress.LevelCount)
        {
            GameProgress.StopLevel();
            SetStoryPhase(DeliveryPhase.Story);
            Story.RevealBoss(() => Story.PlayBossMusic(), Story.EnterBoss);
            return;
        }

        Reward = GameProgress.CompleteLevel();
        if (justCompleted == 2)
        {
            Stage = GameProgress.Level;
            Remaining = DurationFor(Stage);
            SetStoryPhase(DeliveryPhase.Story);
            Story.BeginGraduate();
            return;
        }
        SetPhase(DeliveryPhase.Cleared);
    }

    void Fail()
    {
        if (!Running) return;
        if (Phase == DeliveryPhase.Boss)
        {
            story.LoseBoss("餐點全部損失。");
            return;
        }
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

    internal void StartBossDriving(float seconds)
    {
        invulnerableUntil = Time.time + .6f;
        Remaining = seconds;
        GameProgress.ResumeFinalDelivery();
        SetPhase(DeliveryPhase.Boss);
    }

    internal void SetBossTime(float seconds) => Remaining = Mathf.Max(0,seconds);

    internal void EndBoss()
    {
        GameProgress.CompleteLevel();
        SetPhase(DeliveryPhase.Won);
    }

    internal void AbortBoss()
    {
        var pause = FindAnyObjectByType<PauseMenu>();
        if (pause) pause.BackToTitle();
        else SceneManager.LoadScene("MainMenu");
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
        countdownElapsed += Time.unscaledDeltaTime;
        if (countdownElapsed < 1f) CountdownText = "3";
        else if (countdownElapsed < 2f) CountdownText = "2";
        else if (countdownElapsed < 3f) CountdownText = "1";
        else if (countdownElapsed < 3.5f) CountdownText = "GO!";
        else StartStage();
    }

    void StartStage()
    {
        GameProgress.StartLevel();
        Remaining = DurationFor(Stage);
        SetPhase(DeliveryPhase.Playing);
    }

    void SetPhase(DeliveryPhase phase)
    {
        Phase = phase;
        if (!Running) { lane.Reset(); TrafficFineNotice = 0; }
        if (phase != DeliveryPhase.Countdown) CountdownText = string.Empty;
        CursorLock.Set(WantsCursorLock);
        RefreshGameplayTimeScale();
    }

    /// <summary>Time limit of the current stage (also after it is cleared, for the result card).</summary>
    public float Duration => DurationFor(Stage);

    // the limits themselves are in DeliveryRules
    static float DurationFor(int stage) => DeliveryRules.ForStage(stage).Seconds;

    public static void RefreshGameplayTimeScale()
    {
        Time.timeScale = ShouldFreezeGameplay || PauseMenu.IsPaused ? 0f : 1f;
    }
}
