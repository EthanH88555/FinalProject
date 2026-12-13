using System;
using System.Collections.Generic;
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
    public DeliveryPhase Phase { get; private set; } = DeliveryPhase.Order;
    public float Remaining { get; private set; }
    public string CountdownText { get; private set; } = string.Empty;
    public int Stage { get; private set; } = 1;
    public TreasureData Reward { get; private set; }
    public event Action<int> Damaged;

    MotorcycleController motorcycle;
    CapsuleCollider motorcycleCollider;
    // ordinary traffic actors (ScanTrafficActors), their transforms, and the last frame each one touched the bike
    TrafficVehicle[] trafficVehicles = Array.Empty<TrafficVehicle>();
    Transform[] vehicleTransforms = Array.Empty<Transform>();
    int[] vehicleContactFrame = Array.Empty<int>();
    Pedestrian[] pedestrians = Array.Empty<Pedestrian>();
    Transform[] pedestrianTransforms = Array.Empty<Transform>();
    int[] pedestrianContactFrame = Array.Empty<int>();
    const int NoContactFrame = int.MinValue;
    float countdownElapsed;
    float invulnerableUntil;
    bool initialized;
    bool trafficActorsScanned;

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
        if (motorcycle != null) motorcycleCollider = motorcycle.GetComponent<CapsuleCollider>();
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

        DetectTrafficContacts();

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
                break;   // nothing to advance (the HUD takes Failed / Won back to the title screen)
        }
    }

    /// <summary>Starts a new run at stage 1, skipping order and tutorial directly to the countdown.</summary>
    public void Restart()
    {
        GameProgress.NewGame();
        Array.Fill(vehicleContactFrame, NoContactFrame);
        Array.Fill(pedestrianContactFrame, NoContactFrame);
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
        if (Time.time < invulnerableUntil) return;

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
        if (result != HitResult.Damaged) return;

        int actualLoss = Mathf.Max(0, before - PlayerStats.Deliveries);
        if (actualLoss > 0) Damaged?.Invoke(actualLoss);

        motorcycle.ApplyDeliverySlow(impact.SlowFraction);
        motorcycle.PlayDeliveryHitFeedback();
    }

    /// <summary>
    /// Normal traffic prefabs do not all have contact colliders, so use their authored local footprint. Event actors
    /// are skipped here because DeliveryEventActor reports their collision through its own callback.
    /// </summary>
    void DetectTrafficContacts()
    {
        if (motorcycle == null) motorcycle = FindAnyObjectByType<MotorcycleController>();
        if (motorcycle == null) return;

        if (!trafficActorsScanned) ScanTrafficActors();

        Transform bike = motorcycle.transform;
        Vector3 bikePosition = bike.position;
        float bikeRadius = .38f;
        if (motorcycleCollider != null)
        {
            Vector3 bikeScale = bike.lossyScale;   // read once (was twice)
            bikeRadius = motorcycleCollider.radius * Mathf.Max(bikeScale.x, bikeScale.z);
        }
        int frame = Time.frameCount;

        // Pure per-actor tests, cheapest first: most of the pool is far away, so the distance test (one engine call
        // through the cached transform) rejects it before isActiveAndEnabled and the rotation are read. Same order of
        // contacts as before: vehicles, then people, each in scan order.
        for (int i = 0; i < trafficVehicles.Length; i++)
        {
            var vehicle = trafficVehicles[i];
            if (!vehicle) continue;
            Transform vehicleTransform = vehicleTransforms[i];
            Vector3 offset = bikePosition - vehicleTransform.position;
            if (Mathf.Abs(offset.y) > 1.5f) continue;

            if (offset.sqrMagnitude > 144f || !vehicle.isActiveAndEnabled) continue;
            Vector3 local = Quaternion.Inverse(vehicleTransform.rotation) * new Vector3(offset.x, 0f, offset.z);
            float xGap = Mathf.Max(0f, Mathf.Abs(local.x) - Mathf.Max(.2f, vehicle.width * .5f));
            float zGap = Mathf.Max(0f, Mathf.Abs(local.z) - Mathf.Max(.3f, vehicle.length * .5f));
            if (xGap * xGap + zGap * zGap > bikeRadius * bikeRadius) continue;

            // CollisionKind reads the object's name (a new string): only for a new contact, not every overlapping frame
            if (NewTrafficContact(vehicleContactFrame, i, frame)) ResolveHit(vehicle.CollisionKind, vehicleTransform);
        }

        const float pedestrianRadius = .28f;
        float contactRadius = bikeRadius + pedestrianRadius;
        float contactRadiusSqr = contactRadius * contactRadius;
        for (int i = 0; i < pedestrians.Length; i++)
        {
            var pedestrian = pedestrians[i];
            if (!pedestrian) continue;
            Transform pedestrianTransform = pedestrianTransforms[i];
            Vector3 offset = bikePosition - pedestrianTransform.position;
            if (Mathf.Abs(offset.y) > 1.5f) continue;
            if (offset.x * offset.x + offset.z * offset.z > contactRadiusSqr || !pedestrian.isActiveAndEnabled) continue;
            if (NewTrafficContact(pedestrianContactFrame, i, frame)) ResolveHit(HitKind.Pedestrian, pedestrianTransform);
        }
    }

    void ScanTrafficActors()
    {
        // TrafficSystem's pools are ready by the first gameplay frame. Filter event actors once so ordinary traffic
        // cannot double-report their contacts through DeliveryEventActor.
        var foundVehicles = FindObjectsByType<TrafficVehicle>(FindObjectsInactive.Include);
        var foundPedestrians = FindObjectsByType<Pedestrian>(FindObjectsInactive.Include);
        var vehicleList = new List<TrafficVehicle>(foundVehicles.Length);
        var pedestrianList = new List<Pedestrian>(foundPedestrians.Length);
        foreach (var vehicle in foundVehicles)
            if (vehicle && vehicle.GetComponentInParent<DeliveryEventActor>() == null) vehicleList.Add(vehicle);
        foreach (var pedestrian in foundPedestrians)
            if (pedestrian && pedestrian.GetComponentInParent<DeliveryEventActor>() == null) pedestrianList.Add(pedestrian);
        // Kinematic NPCs otherwise stop the player completely, even when a shield blocked the hit.
        foreach (var vehicle in vehicleList)
            if (vehicle.TryGetComponent<Collider>(out var shape)) shape.isTrigger = true;
        foreach (var ped in pedestrianList)
            if (ped.TryGetComponent<Collider>(out var shape)) shape.isTrigger = true;
        trafficVehicles = vehicleList.ToArray();
        pedestrians = pedestrianList.ToArray();
        vehicleTransforms = new Transform[trafficVehicles.Length];
        for (int i = 0; i < trafficVehicles.Length; i++) vehicleTransforms[i] = trafficVehicles[i].transform;
        pedestrianTransforms = new Transform[pedestrians.Length];
        for (int i = 0; i < pedestrians.Length; i++) pedestrianTransforms[i] = pedestrians[i].transform;
        vehicleContactFrame = new int[trafficVehicles.Length];
        pedestrianContactFrame = new int[pedestrians.Length];
        Array.Fill(vehicleContactFrame, NoContactFrame);
        Array.Fill(pedestrianContactFrame, NoContactFrame);
        trafficActorsScanned = true;
    }

    /// <summary>Records this frame's overlap of actor <paramref name="index"/>; true unless it already overlapped last frame.</summary>
    static bool NewTrafficContact(int[] contactFrames, int index, int frame)
    {
        bool wasOverlappingLastFrame = contactFrames[index] == frame - 1;
        contactFrames[index] = frame;
        return !wasOverlappingLastFrame;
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
        return (player - goal).sqrMagnitude <= radius * radius;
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
