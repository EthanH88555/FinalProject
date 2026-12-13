using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Owns the three-stage delivery run and its gameplay phase.</summary>
public sealed class DeliveryRun : MonoBehaviour
{
    const string TutorialPreference = "DeliveryRun.TutorialSeen";
    const float HitInvulnerabilitySeconds = 2f;

    public static DeliveryRun Instance { get; private set; }

    public bool Running => Phase == "Playing";
    public string Phase { get; private set; } = "Order";
    public float Remaining { get; private set; }
    public string CountdownText { get; private set; } = string.Empty;
    public int Stage { get; private set; } = 1;
    public TreasureData Reward { get; private set; }
    public event Action<int> Damaged;

    MotorcycleController motorcycle;
    CapsuleCollider motorcycleCollider;
    TrafficVehicle[] trafficVehicles = Array.Empty<TrafficVehicle>();
    Pedestrian[] pedestrians = Array.Empty<Pedestrian>();
    readonly Dictionary<EntityId, int> lastContactFrame = new();
    float countdownElapsed;
    float invulnerableUntil;
    bool initialized;
    bool trafficActorsScanned;

    /// <summary>True while the delivery phase is not actively driving, or the pause menu is open.</summary>
    public static bool ShouldFreezeGameplay =>
        Instance != null && (Instance.Phase != "Playing" || PauseMenu.IsPaused);

    /// <summary>A card is on screen (order, tutorial, cleared, failed, won): the engine goes quiet. Not the 3-2-1
    /// countdown, where it keeps running for the start.</summary>
    public static bool ShowingCard =>
        Instance != null && Instance.Phase != "Playing" && Instance.Phase != "Countdown";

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
        SetPhase("Order");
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

        if (Phase == "Countdown")
        {
            UpdateCountdown();
            return;
        }

        if (Phase != "Playing" || PauseMenu.IsPaused) return;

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
            case "Order":
                if (PlayerPrefs.GetInt(TutorialPreference, 0) == 0) SetPhase("Tutorial");
                else BeginCountdown();
                break;
            case "Tutorial":
                PlayerPrefs.SetInt(TutorialPreference, 1);
                PlayerPrefs.Save();
                BeginCountdown();
                break;
            case "Cleared":
                if (GameProgress.Finished || GameProgress.Level > GameProgress.LevelCount) return;
                Stage = Mathf.Clamp(GameProgress.Level, 1, GameProgress.LevelCount);
                Remaining = DurationFor(Stage);
                Reward = null;
                BeginCountdown();
                break;
        }
    }

    /// <summary>Starts a new run at stage 1, skipping order and tutorial directly to the countdown.</summary>
    public void Restart()
    {
        GameProgress.NewGame();
        lastContactFrame.Clear();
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
        if (Phase != "Playing" || PauseMenu.IsPaused || kind == HitKind.Obstacle) return;
        if (Time.time < invulnerableUntil) return;

        int mealsLost = MealsLostFor(kind);
        if (mealsLost <= 0) return;

        int before = PlayerStats.Deliveries;
        HitResult result = PlayerStats.TakeHit(kind, mealsLost);
        // Even a shield or a treasure effect that blocks this contact protects against a second overlapping collider.
        invulnerableUntil = Time.time + HitInvulnerabilitySeconds;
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

        motorcycle.ApplyDeliverySlow(SlowFractionFor(kind));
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

        Vector3 bikePosition = motorcycle.transform.position;
        float bikeRadius = motorcycleCollider != null
            ? motorcycleCollider.radius * Mathf.Max(motorcycle.transform.lossyScale.x, motorcycle.transform.lossyScale.z)
            : .38f;
        int frame = Time.frameCount;

        foreach (var vehicle in trafficVehicles)
        {
            if (!vehicle || !vehicle.isActiveAndEnabled) continue;
            Vector3 offset = bikePosition - vehicle.transform.position;
            if (Mathf.Abs(offset.y) > 1.5f) continue;

            if (offset.sqrMagnitude > 144f) continue;
            Vector3 local = Quaternion.Inverse(vehicle.transform.rotation) * new Vector3(offset.x, 0f, offset.z);
            float xGap = Mathf.Max(0f, Mathf.Abs(local.x) - Mathf.Max(.2f, vehicle.width * .5f));
            float zGap = Mathf.Max(0f, Mathf.Abs(local.z) - Mathf.Max(.3f, vehicle.length * .5f));
            if (xGap * xGap + zGap * zGap > bikeRadius * bikeRadius) continue;

            HitKind kind = KindOf(vehicle);
            RegisterTrafficContact(vehicle, kind, frame);
        }

        foreach (var pedestrian in pedestrians)
        {
            if (!pedestrian || !pedestrian.isActiveAndEnabled) continue;
            Vector3 offset = bikePosition - pedestrian.transform.position;
            if (Mathf.Abs(offset.y) > 1.5f) continue;
            const float pedestrianRadius = .28f;
            float contactRadius = bikeRadius + pedestrianRadius;
            if (offset.x * offset.x + offset.z * offset.z > contactRadius * contactRadius) continue;
            RegisterTrafficContact(pedestrian, HitKind.Pedestrian, frame);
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
        trafficActorsScanned = true;
    }

    void RegisterTrafficContact(Component actor, HitKind kind, int frame)
    {
        var entityId = actor.GetEntityId();
        bool wasOverlappingLastFrame = lastContactFrame.TryGetValue(entityId, out int previousFrame)
            && previousFrame == frame - 1;
        lastContactFrame[entityId] = frame;
        if (!wasOverlappingLastFrame) ResolveHit(kind, actor.transform);
    }

    static HitKind KindOf(TrafficVehicle vehicle)
    {
        string objectName = vehicle.gameObject.name;
        if (objectName.IndexOf("bus", StringComparison.OrdinalIgnoreCase) >= 0) return HitKind.Bus;
        if (objectName.IndexOf("truck", StringComparison.OrdinalIgnoreCase) >= 0) return HitKind.Truck;
        if (vehicle.bicycle) return vehicle.electric ? HitKind.EBike : HitKind.Bicycle;
        if (vehicle.scooter) return HitKind.Scooter;
        return HitKind.Car;
    }

    static int MealsLostFor(HitKind kind)
    {
        switch (kind)
        {
            case HitKind.Pedestrian:
            case HitKind.Bicycle:
            case HitKind.EBike:
                return 1;
            case HitKind.Scooter:
            case HitKind.Car:
                return 2;
            case HitKind.Truck:
            case HitKind.Bus:
                return 3;
            default:
                return 0;
        }
    }

    static float SlowFractionFor(HitKind kind)
    {
        switch (kind)
        {
            case HitKind.Pedestrian:
            case HitKind.Bicycle:
                return .20f;
            case HitKind.EBike:
                return .30f;
            case HitKind.Scooter:
                return .40f;
            case HitKind.Car:
                return .50f;
            case HitKind.Truck:
            case HitKind.Bus:
                return .70f;
            default:
                return 0f;
        }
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
        // The first delivery has no meal threshold. Later stages require six meals before the reward is drawn.
        if (Stage > 1 && PlayerStats.Deliveries < 6)
        {
            Fail();
            return;
        }

        int justCompleted = Stage;
        Reward = GameProgress.CompleteLevel();
        Stage = justCompleted;
        if (justCompleted >= GameProgress.LevelCount)
        {
            SetPhase("Won");
            return;
        }

        SetPhase("Cleared");
    }

    void Fail()
    {
        if (Phase != "Playing") return;
        GameProgress.StopLevel();
        SetPhase("Failed");
    }

    void BeginCountdown()
    {
        countdownElapsed = 0f;
        CountdownText = "3";
        SetPhase("Countdown");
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
            SetPhase("Playing");
        }
    }

    void SetPhase(string phase)
    {
        Phase = phase;
        if (phase != "Countdown") CountdownText = string.Empty;
        CursorLock.Set(phase == "Playing");
        RefreshGameplayTimeScale();
    }

    /// <summary>Time limit of the current stage (also after it is cleared, for the result card).</summary>
    public float Duration => DurationFor(Stage);

    // 2026/12/13 group decision: 40 / 25 / 45 s (level 2 first 20 s; level 3 first 30 s, raised since its 629 m take
    // about 40 s flat out)
    static float DurationFor(int stage) => stage == 1 ? 40f : stage == 2 ? 25f : 45f;

    public static void RefreshGameplayTimeScale()
    {
        Time.timeScale = ShouldFreezeGameplay || PauseMenu.IsPaused ? 0f : 1f;
    }
}
