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

    // internal so DeliveryRules can list the encounter schedule
    internal enum EventKind
    {
        OncomingEBike,
        SuddenRightVehicle,
        UnsignalledTurn,
        RedLightRunner,
        PedestrianFromParkedVehicle,
        PedestrianFromMedian,
        PedestrianGroup,
        HighSpeedEBike,
        OncomingScooter,
        SlowBicyclePack,
    }

    sealed class ScheduledEvent
    {
        public EventKind kind;
        public float routeDistance;
        public float baseDistance;
        public float chance;
        public bool dynamicSlot;
        public bool armed;
        public float readyAt;

        public void Consume()
        {
            armed = false;
            readyAt = Time.time + DeliveryRules.EncounterRearmSeconds;
        }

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
        if (run == null || run.Phase != DeliveryPhase.Playing)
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
        if (crossTrack < DeliveryRules.EncounterMaxCrossTrack && speed > 1 && Time.time >= nextEncounter)
        {
            for (int i = 0; i < schedule.Count; i++)
            {
                var item = schedule[i];
                float distance = item.routeDistance-progress;
                // A return trip can trigger the same location again. Never stack
                // encounters by circling inside the warning distance.
                if (!item.armed)
                {
                    if (distance < DeliveryRules.EncounterRearmMetres || Time.time < item.readyAt) continue;
                    RearmDynamic(item);
                    item.armed = true;
                }
                // A late approach or another encounter must never force a point-blank spawn.
                if (distance < Mathf.Max(DeliveryRules.EncounterMinLeadMetres, speed*DeliveryRules.EncounterMinLeadSeconds))
                { item.Consume(); continue; }
                float approach = DeliveryRules.EncounterApproachSeconds(item.kind);
                if (distance > Mathf.Max(DeliveryRules.EncounterMinApproachMetres, speed*approach)) continue;
                var point = RouteAt(DeliveryRoute.Points,item.routeDistance,out _);
                if (Vector3.Dot(player.forward,point-player.position) <= 0) continue;
                item.Consume();
                if (random.NextDouble() >= item.chance) continue;
                SpawnEncounter(item);
                nextEncounter = Time.time + DeliveryRules.EncounterCooldownSeconds;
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
        // Slots, chances and positions are in DeliveryRules. Shennong slots are junction centres given as a z on the
        // route's lane (x 7), projected onto the route here.
        if (level == 1)
        {
            // Non-fixed, repeatable Shennong Rd encounters rolled fresh each run.
            float z = DeliveryRules.Stage1DynamicStartZ + Range(0f, 12f);
            while (z <= DeliveryRules.Stage1DynamicEndZ)
            {
                bool inCrossroad = z >= 73f && z <= 91f;
                var pool = inCrossroad ? DeliveryRules.Stage1CrossroadKinds : DeliveryRules.Stage1DynamicKinds;
                var kind = pool[random.Next(pool.Length)];
                // Repeats are welcome; just avoid three identical encounters in a row.
                int n = schedule.Count;
                if (n >= 2 && schedule[n - 1].kind == kind && schedule[n - 2].kind == kind)
                    kind = pool[(Array.IndexOf(pool, kind) + 1 + random.Next(pool.Length - 1)) % pool.Length];
                float placeZ = inCrossroad && kind == EventKind.UnsignalledTurn ? DeliveryRules.GateCrossroadZ : z;
                float metres = DeliveryRoute.Project(new Vector3(7f, 0f, placeZ), out _);
                schedule.Add(new ScheduledEvent
                {
                    kind = kind,
                    routeDistance = metres,
                    baseDistance = metres,
                    chance = DeliveryRules.Stage1DynamicChance,
                    dynamicSlot = true,
                    armed = true
                });
                z += Range(DeliveryRules.Stage1StepMin, DeliveryRules.Stage1StepMax);
            }
        }
        else if (level == 2)
        {
            // Campus avenue (圓環 → 活動中心): repeatable oncoming scooters, pedestrian groups and high-speed e-bikes.
            float d = DeliveryRules.Stage2StartMetres + Range(0f, 10f);
            int scooterCount = 0;
            int firstDynamic = schedule.Count;
            while (d <= DeliveryRules.Stage2EndMetres)
            {
                var pool = DeliveryRules.Stage2DynamicKinds;
                var kind = pool[random.Next(pool.Length)];
                if (kind == EventKind.OncomingScooter) scooterCount++;
                schedule.Add(new ScheduledEvent
                {
                    kind = kind,
                    routeDistance = d,
                    baseDistance = d,
                    chance = DeliveryRules.Stage2DynamicChance,
                    dynamicSlot = true,
                    armed = true
                });
                d += Range(DeliveryRules.Stage2StepMin, DeliveryRules.Stage2StepMax);
            }
            // Guarantee at least two oncoming motorcycle slots in stage 2 so the repeat is felt in normal runs.
            int added = schedule.Count - firstDynamic;
            for (int tries = 0; scooterCount < 2 && added > 0 && tries < 12; tries++)
            {
                var slot = schedule[firstDynamic + random.Next(added)];
                if (slot.kind == EventKind.OncomingScooter) continue;
                slot.kind = EventKind.OncomingScooter;
                scooterCount++;
            }
        }

        var slots = DeliveryRules.EncountersFor(level);
        for (int i = 0; i < slots.Count; i++)
        {
            var slot = slots[i];
            float metres = slot.OnShennong
                ? DeliveryRoute.Project(new Vector3(7,0,slot.Position), out _)
                : slot.Position;
            // Both turning encounters fit the two four-way junctions. Draw
            // independently with replacement so a straight run can see either twice.
            var kind = slot.Kind;
            if (kind == EventKind.SuddenRightVehicle || kind == EventKind.UnsignalledTurn)
                kind = random.Next(2) == 0 ? EventKind.SuddenRightVehicle : EventKind.UnsignalledTurn;
            schedule.Add(new ScheduledEvent {kind = kind, routeDistance = metres, baseDistance = metres, chance = slot.Chance, armed = true});
        }
        if (level == 1)
            parkNorth = TrafficSystem.Instance.SignalNear(new Vector3(0,0,DeliveryRules.RedLightJunctionZ));
    }

    void RearmDynamic(ScheduledEvent item)
    {
        if (!item.dynamicSlot) return;
        if (scheduledLevel == 1)
        {
            float z = Mathf.Clamp(RouteAt(DeliveryRoute.Points, item.baseDistance, out _).z + Range(-8f, 8f),
                DeliveryRules.Stage1DynamicStartZ, DeliveryRules.Stage1DynamicEndZ);
            bool inCrossroad = z >= 73f && z <= 91f;
            var pool = inCrossroad ? DeliveryRules.Stage1CrossroadKinds : DeliveryRules.Stage1DynamicKinds;
            item.kind = pool[random.Next(pool.Length)];
            float placeZ = inCrossroad && item.kind == EventKind.UnsignalledTurn ? DeliveryRules.GateCrossroadZ : z;
            item.routeDistance = DeliveryRoute.Project(new Vector3(7f, 0f, placeZ), out _);
        }
        else if (scheduledLevel == 2)
        {
            var pool = DeliveryRules.Stage2DynamicKinds;
            item.kind = pool[random.Next(pool.Length)];
            item.routeDistance = Mathf.Clamp(item.baseDistance + Range(-8f, 8f),
                DeliveryRules.Stage2StartMetres, DeliveryRules.Stage2EndMetres);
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
                SpawnOncomingEBike(root.transform, anchor, forward, right, 35f, onShennong: scheduledLevel == 1);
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
                SpawnOncomingEBike(root.transform, anchor, forward, right, 50f, onShennong: false);
                break;
            case EventKind.OncomingScooter:
                SpawnOncomingScooter(root.transform, anchor, forward, right);
                break;
            case EventKind.SlowBicyclePack:
                // Every stage-3 pack sits beside a planted divider or kerb (avenue north of 活動中心, east arm, engineering road).
                SpawnSlowBicyclePack(root.transform, anchor, forward, right, dividedRoad: true);
                break;
        }
    }

    void SpawnOncomingEBike(Transform parent, Vector3 anchor, Vector3 forward, Vector3 right, float kmh, bool onShennong)
    {
        TrafficVehicle prefab = FindVehicle(v => v.bicycle && v.electric);
        if (!prefab) return;
        // On Shennong Rd keep the e-bike on the asphalt/shoulder instead of spawning deep in the sidewalk/storefronts.
        float startRight = onShennong ? 2.2f : 7.5f;
        float laneRight = onShennong ? .6f : 1.8f;
        Vector3 start = anchor + forward * 30f + right * startRight;
        Vector3 merge = anchor + forward * 12f + right * laneRight;
        Vector3 end = anchor - forward * 45f + right * laneRight;
        SpawnVehicle(parent, prefab, new[] { start, merge, end }, kmh / 3.6f);
    }

    void SpawnOncomingScooter(Transform parent, Vector3 anchor, Vector3 forward, Vector3 right)
    {
        TrafficVehicle[] choices = FindVehicles(v => v.scooter);
        if (choices.Length == 0) return;
        TrafficVehicle prefab = choices[random.Next(choices.Length)];
        float halfLen = prefab.length * .5f, halfW = prefab.width * .5f;
        float speed = Range(42f, 52f) / 3.6f;
        // Stay inside the 7.5 m northbound campus carriageway (route centre b 3.75, ±1.8 m clears both centreline and kerb/railing).
        for (int attempt = 0; attempt < 4; attempt++)
        {
            float lane = Range(-1.8f, 1.8f);
            Vector3 start = anchor + forward * 38f + right * lane;
            if ((TrafficSystem.Instance && TrafficSystem.Instance.TrafficVehicleOverlaps(start, -forward, halfLen, halfW, .6f))
                || DeliveryEventActor.VehicleOverlaps(start, -forward, halfLen, halfW, .6f)) continue;
            float midLane = Mathf.Clamp(lane + Range(-.45f, .45f), -1.9f, 1.9f);
            Vector3 mid = anchor + forward * 12f + right * midLane;
            Vector3 end = anchor - forward * 45f + right * midLane;
            SpawnVehicle(parent, prefab, new[] { start, mid, end }, speed);
            return;
        }
    }

    void SpawnSuddenRight(Transform parent, Vector3 anchor, Vector3 forward, Vector3 right)
    {
        TrafficVehicle[] choices = FindVehicles(v => v.scooter || v.bicycle);
        if (choices.Length == 0) return;
        TrafficVehicle prefab = choices[random.Next(choices.Length)];
        Vector3 start = anchor - forward * 12f - right * 4f;
        Vector3 approach = anchor - forward * 4f - right * 4f;
        Vector3 turn = anchor + right * 1.5f;
        // At junctions turn into the cross street; mid-block pull over along the roadside shoulder instead of clipping into shops.
        bool atJunction = Mathf.Abs(anchor.z) < 8f || Mathf.Abs(anchor.z - DeliveryRules.GateCrossroadZ) < 10f;
        Vector3 end = atJunction ? anchor + forward * 5f + right * 7f : anchor + forward * 14f + right * 2.2f;
        SpawnVehicle(parent, prefab, new[] { start, approach, turn, end },
            prefab.bicycle && !prefab.electric ? TrafficVehicle.PedalSpeed : 25f / 3.6f);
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
        SpawnVehicle(parent, prefab, new[] { start, corner, merge, end }, 30f / 3.6f);
    }

    void SpawnRedLightRunner(Transform parent, Vector3 anchor, Vector3 forward, Vector3 right)
    {
        TrafficVehicle[] choices = FindVehicles(v => !v.bicycle && !v.scooter);
        if (choices.Length == 0) return;
        TrafficVehicle prefab = choices[random.Next(choices.Length)];
        bool mainRed = parkNorth && parkNorth.MainRoad == TrafficLightController.Light.Red;
        Vector3 start = mainRed ? anchor + forward * 22f - right * 11f : anchor + right * 21f + forward * 2f;
        Vector3 end = mainRed ? anchor - forward * 24f - right * 11f : anchor - right * 28f + forward * 2f;
        SpawnVehicle(parent, prefab, new[] { start, end }, 40f / 3.6f);
    }

    void SpawnPedestrianFromVehicle(Transform parent, Vector3 anchor, Vector3 forward, Vector3 right)
    {
        HitKind parkedKind = random.NextDouble() < .45 ? HitKind.Truck : HitKind.Car;
        TrafficVehicle parked = FindVehicle(v => v.CollisionKind == parkedKind);
        // Keep the vehicle on the near half of the zebra and the runner on the far half.
        Vector3 vehiclePos = anchor - forward * 1.1f + right * 3.1f;
        if (parked) SpawnVehicle(parent, parked, new[] { vehiclePos }, 0f, 7f);

        if (!parked || random.NextDouble() >= DeliveryRules.RunnerChance) return;
        float speed = 12f / 3.6f;
        Vector3 start = anchor + forward * 1.6f + right * 6.5f;
        Vector3 finish = anchor + forward * 1.6f - right * 6.6f;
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

    void SpawnSlowBicyclePack(Transform parent, Vector3 anchor, Vector3 forward, Vector3 right, bool dividedRoad)
    {
        TrafficVehicle[] choices = FindVehicles(v => v.bicycle && !v.electric);
        if (choices.Length == 0) return;
        int count = random.Next(3, 7);
        for (int i = 0; i < count; i++)
        {
            TrafficVehicle prefab = choices[random.Next(choices.Length)];
            float lateral = (i % 3 - 1) * .9f;
            float trailing = (i / 3) * -2.2f;
            // On the engineering straight, entering from the shoulder would cut through a planted island.
            float entry = dividedRoad ? .45f : 4f;
            float halfLen = prefab.length * .5f, halfW = prefab.width * .5f;
            // never inside traffic already there (工學院東路's lane is busy) or another encounter vehicle: a bicycle whose
            // place is taken starts a little further on, in front of it (the vehicle behind then brakes for the pack),
            // and stays out of the pack only when nothing there is free
            for (int ahead = 0; ahead < PackPlaceTries; ahead++)
            {
                float along = trailing + ahead * PackPlaceStep;
                Vector3 start = anchor + forward * (along - 3f) + right * (entry + lateral);
                Vector3 merge = anchor + forward * along + right * lateral;
                Vector3 heading = merge - start;
                heading.y = 0f;
                heading.Normalize();
                if ((TrafficSystem.Instance && TrafficSystem.Instance.TrafficVehicleOverlaps(start, heading, halfLen, halfW, .5f))
                    || DeliveryEventActor.VehicleOverlaps(start, heading, halfLen, halfW, PackClearance)) continue;
                Vector3 end = anchor + forward * (25f + along) + right * lateral;
                SpawnVehicle(parent, prefab, new[] { start, merge, end }, TrafficVehicle.PedalSpeed);
                break;
            }
        }
    }

    const int PackPlaceTries = 4;
    const float PackPlaceStep = 2.5f;   // m further on per try: the three after the first clear a car
    // room kept from another encounter vehicle: under the pack's own spacing (.9 m across, rows 2.2 m apart, for
    // 0.6 × 1.75 m bicycles), so one pack's bicycles don't push each other further on
    const float PackClearance = .2f;

    void SpawnVehicle(Transform parent, TrafficVehicle prefab, Vector3[] path, float speed, float linger = 0f)
    {
        if (!prefab) return;
        var vehicle = Instantiate(prefab, parent);
        vehicle.name = prefab.name + "_DeliveryEvent";
        if (recolour != null) recolour(vehicle.colorSlots);
        var actor = vehicle.gameObject.AddComponent<DeliveryEventActor>();
        actor.Initialize(prefab.CollisionKind, path, speed, linger);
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
