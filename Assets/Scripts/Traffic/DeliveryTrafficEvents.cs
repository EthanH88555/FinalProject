using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Delivery-only traffic encounters. One schedule is rolled when a delivery enters Playing; encounters are anchored to
/// the current world route and cleaned up as soon as that run or stage ends.
/// </summary>
public sealed class DeliveryTrafficEvents : MonoBehaviour
{
    float nextEncounter;
    MotorcycleController bike;
    TrafficLightController parkNorth;

    enum EventKind
    {
        OncomingEBike,
        SuddenRightVehicle,
        UnsignalledTurn,
        RedLightRunner,
        PedestrianFromParkedVehicle,
        PedestrianFromMedian,
        PedestrianGroup,
        HighSpeedEBike,
        SlowBicyclePack,
    }

    sealed class ScheduledEvent
    {
        public EventKind kind;
        public float routeDistance;

    }

    readonly List<ScheduledEvent> schedule = new();
    readonly List<Transform> encounterRoots = new();
    readonly List<DeliveryEventActor> actors = new();

    TrafficVehicle[] vehiclePrefabs;
    Pedestrian pedestrianPrefab;
    Action<TrafficColorSlot[]> recolour;
    Transform player;
    int scheduledLevel;

    bool wasRunning;
    System.Random random;

    internal void Initialize(TrafficVehicle[] vehicles, Pedestrian pedestrian, Action<TrafficColorSlot[]> recolourVehicles)
    {
        vehiclePrefabs = vehicles ?? Array.Empty<TrafficVehicle>();
        pedestrianPrefab = pedestrian;
        recolour = recolourVehicles;
    }

    void Update()
    {
        DeliveryRun run = DeliveryRun.Instance;
        if (run == null || !run.Running)
        {
            if (wasRunning || schedule.Count > 0 || encounterRoots.Count > 0) ClearRun();
            wasRunning = false;
            return;
        }

        int level = Mathf.Clamp(GameProgress.Level, 1, GameProgress.LevelCount);
        if (!wasRunning || scheduledLevel != level)
        {
            BeginRun(level);
            wasRunning = true;
        }

        if (PauseMenu.IsPaused || !FindPlayer()) return;

        float progress = DeliveryRoute.Project(player.position, out float crossTrack);
        float speed = Mathf.Max(0, bike.SpeedKmh/3.6f);
        if (crossTrack < 15 && speed > 1 && Time.time >= nextEncounter)
        {
            for (int i = 0; i < schedule.Count; i++)
            {
                var item = schedule[i];
                if (item == null) continue;
                float distance = item.routeDistance-progress;
                // A late approach or another encounter must never force a point-blank spawn.
                if (distance < Mathf.Max(12, speed*1.5f)) { schedule[i] = null; continue; }
                float approach = item.kind switch {
                    EventKind.SlowBicyclePack => 4f,
                    EventKind.PedestrianGroup => 3.3f,
                    EventKind.RedLightRunner => 1.85f,
                    EventKind.SuddenRightVehicle => 2.45f,
                    _ => 2.2f
                };
                if (distance > Mathf.Max(19, speed*approach)) continue;
                var point = RouteAt(DeliveryRoute.Points,item.routeDistance,out _);
                if (Vector3.Dot(player.forward,point-player.position) <= 0) continue;
                SpawnEncounter(item);
                schedule[i] = null;
                nextEncounter = Time.time + 3f;
                break;
            }
        }

        ApplyTreasureYield();
        CleanupFinishedEncounters();
    }

    void BeginRun(int level)
    {
        ClearRun();
        scheduledLevel = level;
        wasRunning = true;
        random = new System.Random(UnityEngine.Random.Range(1, int.MaxValue));
        BuildSchedule(level);
        nextEncounter = 0;
    }

    void ClearRun()
    {
        schedule.Clear();
        actors.Clear();
        for (int i = encounterRoots.Count - 1; i >= 0; i--)
        {
            if (encounterRoots[i]) Destroy(encounterRoots[i].gameObject);
        }
        encounterRoots.Clear();
        scheduledLevel = 0;

    }

    void BuildSchedule(int level)
    {
        void Roll(EventKind kind, float metres, float chance)
        {
            if (random.NextDouble() < chance)
                schedule.Add(new ScheduledEvent {kind = kind, routeDistance = metres});
        }
        if (level == 1)
        {
            // The first two legs run along Shennong. Use real junction centres for crossing traffic.
            float At(float z) => DeliveryRoute.Project(new Vector3(7,0,z), out _);
            Roll(EventKind.PedestrianFromParkedVehicle, At(-189.5f), .60f);
            Roll(EventKind.OncomingEBike, At(-135), .60f);
            Roll(EventKind.RedLightRunner, At(-71), .50f);
            Roll(EventKind.SuddenRightVehicle, At(0), .50f);
            Roll(EventKind.UnsignalledTurn, At(81.5f), .50f);
            Roll(EventKind.PedestrianFromMedian, At(128), .50f);
            parkNorth = TrafficSystem.Instance.SignalNear(new Vector3(0,0,-71));
        }
        else if (level == 2)
        {
            Roll(EventKind.PedestrianGroup, 56, .80f);
            Roll(EventKind.HighSpeedEBike, 111, .70f);
            Roll(EventKind.PedestrianGroup, 168, .80f);
            Roll(EventKind.HighSpeedEBike, 222, .70f);
        }
        else
        {
            Roll(EventKind.SlowBicyclePack, 37, .90f);
            Roll(EventKind.SlowBicyclePack, 106, .90f);
        }
    }

    void SpawnEncounter(ScheduledEvent item)
    {
        if (random == null || !DeliveryRun.Instance || !DeliveryRun.Instance.Running) return;
        Vector3 anchor = RouteAt(DeliveryRoute.Points, item.routeDistance, out Vector3 forward);
        if (forward.sqrMagnitude < .001f) return;
        Vector3 right = RightOf(forward);
        var root = new GameObject("DeliveryEvent_" + item.kind);
        root.transform.SetParent(transform, false);
        encounterRoots.Add(root.transform);

        switch (item.kind)
        {
            case EventKind.OncomingEBike:
                SpawnOncomingEBike(root.transform, anchor, forward, right, 35f);
                break;
            case EventKind.SuddenRightVehicle:
                SpawnSuddenRight(root.transform, anchor, forward, right);
                break;
            case EventKind.UnsignalledTurn:
                SpawnUnsignalledTurn(root.transform, anchor, forward, right);
                break;
            case EventKind.RedLightRunner:
                SpawnRedLightRunner(root.transform, anchor, forward, right);
                break;
            case EventKind.PedestrianFromParkedVehicle:
                SpawnPedestrianFromVehicle(root.transform, anchor, forward, right);
                break;
            case EventKind.PedestrianFromMedian:
                SpawnMedianPedestrian(root.transform, anchor, forward, right, 12f);
                break;
            case EventKind.PedestrianGroup:
                SpawnPedestrianGroup(root.transform, anchor, forward, right);
                break;
            case EventKind.HighSpeedEBike:
                SpawnOncomingEBike(root.transform, anchor, forward, right, 50f);
                break;
            case EventKind.SlowBicyclePack:
                SpawnSlowBicyclePack(root.transform, anchor, forward, right);
                break;
        }
    }

    void SpawnOncomingEBike(Transform parent, Vector3 anchor, Vector3 forward, Vector3 right, float kmh)
    {
        TrafficVehicle prefab = FindVehicle(v => v.bicycle && v.electric);
        if (!prefab) return;
        Vector3 start = anchor + forward * 30f + right * 7.5f;
        Vector3 merge = anchor + forward * 12f + right * 1.8f;
        Vector3 end = anchor - forward * 45f + right * 1.8f;
        SpawnVehicle(parent, prefab, VehicleKind(prefab), new[] { start, merge, end }, kmh / 3.6f);
    }

    void SpawnSuddenRight(Transform parent, Vector3 anchor, Vector3 forward, Vector3 right)
    {
        TrafficVehicle[] choices = FindVehicles(v => v.scooter || v.bicycle);
        if (choices.Length == 0) return;
        TrafficVehicle prefab = choices[random.Next(choices.Length)];
        Vector3 start = anchor - forward * 12f - right * 4f;
        Vector3 approach = anchor - forward * 4f - right * 4f;
        Vector3 turn = anchor + right * 1.5f;
        Vector3 end = anchor + forward * 5f + right * 7f;
        SpawnVehicle(parent, prefab, VehicleKind(prefab), new[] { start, approach, turn, end }, 25f / 3.6f);
    }

    void SpawnUnsignalledTurn(Transform parent, Vector3 anchor, Vector3 forward, Vector3 right)
    {
        TrafficVehicle[] choices = FindVehicles(v => v.scooter || (!v.bicycle && !v.scooter));
        if (choices.Length == 0) return;
        TrafficVehicle prefab = choices[random.Next(choices.Length)];
        Vector3 start = anchor + right * 16f - forward * 2f;
        Vector3 corner = anchor + right * 2f - forward * 1f;
        Vector3 merge = anchor - right * 1.8f + forward * 3f;
        Vector3 end = merge + forward * 16f;
        SpawnVehicle(parent, prefab, VehicleKind(prefab), new[] { start, corner, merge, end }, 30f / 3.6f);
    }

    void SpawnRedLightRunner(Transform parent, Vector3 anchor, Vector3 forward, Vector3 right)
    {
        TrafficVehicle[] choices = FindVehicles(v => !v.bicycle && !v.scooter);
        if (choices.Length == 0) return;
        TrafficVehicle prefab = choices[random.Next(choices.Length)];
        bool mainRed = parkNorth && parkNorth.MainRoad == TrafficLightController.Light.Red;
        Vector3 start = mainRed ? anchor + forward * 22f - right * 11f : anchor + right * 21f + forward * 2f;
        Vector3 end = mainRed ? anchor - forward * 24f - right * 11f : anchor - right * 28f + forward * 2f;
        SpawnVehicle(parent, prefab, VehicleKind(prefab), new[] { start, end }, 40f / 3.6f);
    }

    void SpawnPedestrianFromVehicle(Transform parent, Vector3 anchor, Vector3 forward, Vector3 right)
    {
        bool truck = random.NextDouble() < .45;
        TrafficVehicle parked = FindVehicle(v => truck ? v.name.IndexOf("Truck", StringComparison.OrdinalIgnoreCase) >= 0
            : !v.bicycle && !v.scooter && v.name.IndexOf("Truck", StringComparison.OrdinalIgnoreCase) < 0);
        Vector3 vehiclePos = anchor - forward * 4f + right * 4.5f;
        if (parked) SpawnVehicle(parent, parked, truck ? HitKind.Truck : VehicleKind(parked), new[] { vehiclePos }, 0f, 7f);

        float speed = 12f / 3.6f;
        Vector3 start = anchor + right * 6.5f;
        Vector3 finish = anchor - right * 5f;
        SpawnPedestrian(parent, new[] { start, finish }, speed);
    }

    void SpawnMedianPedestrian(Transform parent, Vector3 anchor, Vector3 forward, Vector3 right, float kmh)
    {
        Vector3 start = anchor - right * 6.5f;
        Vector3 end = anchor + forward * 1.5f + right * 7f;
        SpawnPedestrian(parent, new[] { start, end }, kmh / 3.6f);
    }

    void SpawnPedestrianGroup(Transform parent, Vector3 anchor, Vector3 forward, Vector3 right)
    {
        int count = random.Next(2, 6);
        float side = random.NextDouble() < .5 ? -1f : 1f;
        float speed = Range(5f, 15f) / 3.6f;
        for (int i = 0; i < count; i++)
        {
            float longitudinalOffset = (i - (count - 1) * .5f) * 2.2f;
            Vector3 offset = forward * longitudinalOffset;
            Vector3 start = anchor + offset - right * (side * 8f);
            Vector3 finish = anchor + offset + right * (side * 8f);
            SpawnPedestrian(parent, new[] { start, finish }, speed);
        }
    }

    void SpawnSlowBicyclePack(Transform parent, Vector3 anchor, Vector3 forward, Vector3 right)
    {
        TrafficVehicle[] choices = FindVehicles(v => v.bicycle && !v.electric);
        if (choices.Length == 0) return;
        int count = random.Next(3, 7);
        float speed = Range(8f, 15f) / 3.6f;
        for (int i = 0; i < count; i++)
        {
            TrafficVehicle prefab = choices[random.Next(choices.Length)];
            float lateral = (i % 3 - 1) * .9f;
            float trailing = (i / 3) * -2.2f;
            Vector3 start = anchor + forward * (trailing - 3f) + right * (4f + lateral);
            Vector3 merge = anchor + forward * trailing + right * lateral;
            Vector3 end = anchor + forward * (25f + trailing) + right * lateral;
            SpawnVehicle(parent, prefab, VehicleKind(prefab), new[] { start, merge, end }, speed);
        }
    }

    void SpawnVehicle(Transform parent, TrafficVehicle prefab, HitKind kind, Vector3[] path, float speed, float linger = 0f)
    {
        if (!prefab) return;
        var vehicle = Instantiate(prefab, parent);
        vehicle.name = prefab.name + "_DeliveryEvent";
        if (recolour != null) recolour(vehicle.colorSlots);
        var actor = vehicle.gameObject.AddComponent<DeliveryEventActor>();
        actor.Initialize(kind, path, speed, linger);
        actors.Add(actor);
    }

    void SpawnPedestrian(Transform parent, Vector3[] path, float speed)
    {
        if (!pedestrianPrefab) return;
        var pedestrian = Instantiate(pedestrianPrefab, parent);
        pedestrian.name = "Pedestrian_DeliveryEvent";
        if (recolour != null) recolour(pedestrian.colorSlots);
        var actor = pedestrian.gameObject.AddComponent<DeliveryEventActor>();
        actor.Initialize(HitKind.Pedestrian, path, speed, 0f);
        actors.Add(actor);
    }

    void ApplyTreasureYield()
    {
        if (!player) return;
        bool horn = DeliveryHorn.Active && PlayerStats.HornPushDistance > 0f;
        bool moses = PlayerStats.Has(TreasureAbility.MosesAura);
        if (!horn && !moses) return;

        Vector3 playerPos = player.position;
        Vector3 playerForward = player.forward;
        playerForward.y = 0f;
        if (playerForward.sqrMagnitude > .001f) playerForward.Normalize();
        for (int i = actors.Count - 1; i >= 0; i--)
        {
            var actor = actors[i];
            if (!actor) { actors.RemoveAt(i); continue; }
            Vector3 offset = actor.transform.position - playerPos;
            offset.y = 0f;
            float distance = offset.magnitude;
            if (distance < .1f) continue;
            if (horn && actor.Kind != HitKind.Pedestrian && distance <= PlayerStats.HornPushDistance && Vector3.Dot(playerForward, offset / distance) > .05f)
                actor.YieldFrom(playerPos, 7f);
            else if (moses && distance <= 16f)
                actor.YieldFrom(playerPos, 5f);
        }
    }

    void CleanupFinishedEncounters()
    {
        for (int i = encounterRoots.Count - 1; i >= 0; i--)
        {
            if (!encounterRoots[i]) { encounterRoots.RemoveAt(i); continue; }
            if (encounterRoots[i].childCount == 0)
            {
                Destroy(encounterRoots[i].gameObject);
                encounterRoots.RemoveAt(i);
            }
        }
    }

    bool FindPlayer()
    {
        if (player) return true;
        bike = FindAnyObjectByType<MotorcycleController>();
        if (bike) player = bike.transform;
        return player;
    }

    TrafficVehicle FindVehicle(Predicate<TrafficVehicle> predicate)
    {
        if (vehiclePrefabs == null) return null;
        foreach (var vehicle in vehiclePrefabs) if (vehicle && predicate(vehicle)) return vehicle;
        return null;
    }

    TrafficVehicle[] FindVehicles(Predicate<TrafficVehicle> predicate)
    {
        if (vehiclePrefabs == null) return Array.Empty<TrafficVehicle>();
        var found = new List<TrafficVehicle>();
        foreach (var vehicle in vehiclePrefabs) if (vehicle && predicate(vehicle)) found.Add(vehicle);
        return found.ToArray();
    }

    static HitKind VehicleKind(TrafficVehicle vehicle)
    {
        if (vehicle.electric) return HitKind.EBike;
        if (vehicle.bicycle) return HitKind.Bicycle;
        if (vehicle.scooter) return HitKind.Scooter;
        if (vehicle.name.IndexOf("Truck", StringComparison.OrdinalIgnoreCase) >= 0) return HitKind.Truck;
        return HitKind.Car;
    }

    float Range(float min, float max) => min + (float)random.NextDouble() * (max - min);

    static Vector3 RouteAt(Vector3[] points, float distance, out Vector3 forward)
    {
        float remain = Mathf.Max(0f, distance);
        for (int i = 1; i < points.Length; i++)
        {
            Vector3 delta = points[i] - points[i - 1];
            float length = delta.magnitude;
            if (length < .001f) continue;
            if (remain <= length)
            {
                forward = delta / length;
                return Vector3.Lerp(points[i - 1], points[i], remain / length);
            }
            remain -= length;
        }
        forward = (points[points.Length - 1] - points[points.Length - 2]).normalized;
        return points[points.Length - 1];
    }

    static Vector3 RightOf(Vector3 forward)
    {
        forward.y = 0f;
        forward.Normalize();
        return new Vector3(forward.z, 0f, -forward.x);
    }
}

public partial class TrafficSystem
{
    internal TrafficLightController SignalNear(Vector3 location)
    {
        for (int i=0;i<network.nodes.Length;i++)
            if (lights[i] && (network.nodes[i].pos-location).sqrMagnitude < 25) return lights[i];
        return null;
    }

    partial void StartDeliveryTrafficEvents()
    {
        if (GameMode.IsFree) return; // the scripted encounters belong to the delivery levels
        var events = gameObject.AddComponent<DeliveryTrafficEvents>();
        events.Initialize(vehiclePrefabs, pedestrianPrefab, Recolour);
    }
}
