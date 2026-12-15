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
    Cleared,    // stage 1 or 2 delivered
    Failed,     // out of time, or fewer than 6 meals at stage 2 / 3
    Won         // stage 3 delivered
}

/// <summary>Owns the three-stage delivery run and its gameplay phase.</summary>
public sealed class DeliveryRun : MonoBehaviour
{
    const string TutorialPreference = "DeliveryRun.TutorialSeen";

    public static DeliveryRun Instance { get; private set; }

    public bool Running => Phase == DeliveryPhase.Playing;
    public float HitGraceRemaining => Mathf.Max(0f, invulnerableUntil - Time.time);
    public DeliveryPhase Phase { get; private set; } = DeliveryPhase.Order;
    public float Remaining { get; private set; }
    public string CountdownText { get; private set; } = string.Empty;
    public int Stage { get; private set; } = 1;
    public TreasureData Reward { get; private set; }
    public event Action<int> Damaged;

    MotorcycleController motorcycle;
    float countdownElapsed;
    float invulnerableUntil;
    bool initialized;

    /// <summary>True while the delivery phase is not actively driving, or the pause menu is open.</summary>
    public static bool ShouldFreezeGameplay =>
        Instance != null && (Instance.Phase != DeliveryPhase.Playing || PauseMenu.IsPaused);

    /// <summary>A card is on screen (order, tutorial, cleared, failed, won): the engine goes quiet. Not the 3-2-1
    /// countdown, where it keeps running for the start.</summary>
    public static bool ShowingCard =>
        Instance != null && Instance.Phase != DeliveryPhase.Playing && Instance.Phase != DeliveryPhase.Countdown;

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

        if (Phase != DeliveryPhase.Playing || PauseMenu.IsPaused) return;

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
                else BeginCountdown();
                break;
            case DeliveryPhase.Tutorial:
                PlayerPrefs.SetInt(TutorialPreference, 1);
                PlayerPrefs.Save();
                BeginCountdown();
                break;
            case DeliveryPhase.Cleared:
                if (GameProgress.Finished || GameProgress.Level > GameProgress.LevelCount) return;
                Stage = Mathf.Clamp(GameProgress.Level, 1, GameProgress.LevelCount);
                Remaining = DurationFor(Stage);
                Reward = null;
                BeginCountdown();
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
        if (Phase != DeliveryPhase.Playing || PauseMenu.IsPaused || kind == HitKind.Obstacle) return;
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
        Reward = GameProgress.CompleteLevel();
        Stage = justCompleted;
        if (justCompleted >= GameProgress.LevelCount)
        {
            SetPhase(DeliveryPhase.Won);
            return;
        }

        SetPhase(DeliveryPhase.Cleared);
    }

    void Fail()
    {
        if (Phase != DeliveryPhase.Playing) return;
        GameProgress.StopLevel();
        SetPhase(DeliveryPhase.Failed);
    }

    void BeginCountdown()
    {
        countdownElapsed = 0f;
        CountdownText = "3";
        SetPhase(DeliveryPhase.Countdown);
    }

    void UpdateCountdown()
    {
        countdownElapsed += Time.unscaledDeltaTime;
        if (countdownElapsed < 1f) CountdownText = "3";
        else if (countdownElapsed < 2f) CountdownText = "2";
        else if (countdownElapsed < 3f) CountdownText = "1";
        else if (countdownElapsed < 3.5f) CountdownText = "GO!";
        else
        {
            CountdownText = string.Empty;
            GameProgress.StartLevel();
            Remaining = DurationFor(Stage);
            SetPhase(DeliveryPhase.Playing);
        }
    }

    void SetPhase(DeliveryPhase phase)
    {
        Phase = phase;
        if (phase != DeliveryPhase.Countdown) CountdownText = string.Empty;
        CursorLock.Set(phase == DeliveryPhase.Playing);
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
