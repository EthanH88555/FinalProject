using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// NPC traffic and pedestrians around the player (made by Tools → 交通 → 建立車流與行人; one in the scene, root object "Traffic").
///
/// Vehicles follow the lanes of TrafficNetwork: they keep their distance (Intelligent Driver Model), stop at red lights
/// (B / C / S, the junctions' TrafficLightController), give way at junctions without lights (side street → main road,
/// left turns → oncoming traffic), stop for people on crosswalks and for the player.
/// Pedestrians walk the sidewalks of 神農路 and its side streets, cross at the crosswalks (on the green man at junctions
/// with lights, when the road is clear elsewhere) and sometimes stop to look at a shop.
///
/// Only the area round the player is filled: whatever ends up too far away (and out of sight) is moved to a new spot
/// nearer the player. Web friendly: ordinary walking and driving are kinematic. Only struck pedestrians simulate joints.
/// </summary>
[DefaultExecutionOrder(-50)]
public partial class TrafficSystem : MonoBehaviour
{
    [SerializeField] TrafficNetwork network;

    [Header("Vehicles")]
    [SerializeField] TrafficVehicle[] vehiclePrefabs = new TrafficVehicle[0];
    [SerializeField] float[] vehicleWeights = new float[0];
    [SerializeField, Range(0, 150)] int vehicleCount = 60;
    [SerializeField] float vehicleRadius = 190f;

    // 正中午：學生騎腳踏車進出校園，大部分是去大吃（神農路 楊家豆漿 → 萊爾富）吃飯。這些車另外算，不在 vehicleCount 裡
    [Header("Campus bicycles (正中午進出校園、去大吃吃飯)")]
    [SerializeField, Range(0, 600)] int campusBikeCount = 130;   // 小組 2026/12/11：大吃路上約 100 台（總數 130；250 台時大吃約 200 台，太多）
    [SerializeField, Range(0f, 1f)] float campusBikeOutShare = .65f;   // 往大吃吃飯的比例（其餘是吃完回校園的）
    [Tooltip("小組 2026/12/11：學生騎上人行道停在店門口買午餐，再騎回學校。開場與補車時的停車目標比例，已騎到店的學生仍能停車")]
    [SerializeField, Range(0f, 1f)] float lunchParkedShare = .75f;
    [SerializeField] Vector2 lunchSeconds = new Vector2(120f, 300f);   // 停在店門口多久（秒）

    [Header("Pedestrians")]
    [SerializeField] Pedestrian pedestrianPrefab;
    [SerializeField, Range(0, 150)] int pedestrianCount = 70;
    [SerializeField] float pedestrianRadius = 130f;

    // Free riding spreads the base 260 slots over through traffic, student
    // bicycles and pedestrians. Leave the scene's lunch rush settings intact.
    bool freeRide;
    // Phones: the CPU is the limit (every vehicle and pedestrian is simulated each frame), so there are fewer of them.
    // Desktop keeps the group's counts (2026/12/11 lunch rush: about 100 bicycles on the way to 大吃).
    const float MobileDensity = .5f;
    static int Scaled(int count) => MobilePlatform.Active && count > 0 ? Mathf.Max(1, Mathf.RoundToInt(count * MobileDensity)) : count;

    int StudentCount => Scaled(freeRide ? 80 : campusBikeCount);
    float OutboundShare => freeRide ? .5f : campusBikeOutShare;
    float ParkedShare => freeRide ? .4f : lunchParkedShare;

    [Header("Colours")]
    [SerializeField] Material[] carPaints = new Material[0];
    [SerializeField] Material[] scooterPaints = new Material[0];
    [SerializeField] Material[] outfits = new Material[0];

    [SerializeField] int seed;

    // ───────────────────────── state ─────────────────────────

    sealed class Car
    {
        public TrafficVehicle view;
        public Transform tr;
        public bool active;
        public int seg = -1, next = -1, after = -1, hint;
        public float s, speed, factor, lateral, baseLateral, halfLen, halfW;
        public float bikeShift;   // a bicycle: how much of lateral / baseLateral is the lane's bikeShift (see BikeShift)
        public float accMax, decComf, headway, minGap;
        public Vector3 pos, fwd;
        public Vector3 yieldOffset;
        public float enterTime, waitSince = -1f, stillTime, blockedTime;
        public bool mayGo = true, braking;
        public bool lead;    // nobody ahead of it in its lane (this frame): the one at the front of a queue
        public string why;   // what it's waiting for (for debugging)
        public int whySeg;
        // going round something stalled in its lane (see TryPass): out to passTarget (lateral) until its tail is past passUntil
        public bool passing;
        public int passSeg;
        public float passTarget, passUntil, nextPassTry, latVel, passStart;
        public Car passAround;
        // a campus bicycle (campusBikeCount): outbound = riding to 大吃 to eat (eatLeft m more along it, then it has
        // arrived: parked at a shop, gone once out of sight); else back to the campus
        public bool campus, outbound, arrived;
        public bool campusExtra;    // through traffic starting inside campus, never a lunch trip
        public bool dachiExtra;     // extra riding bicycles along 大吃 (神農路), never parked on the sidewalk
        public float retrySpawn;
        public float eatLeft;
        // lunch in 大吃 (network.parkSpots): the spot it has picked (while still riding up to it, then parked there), what
        // it is doing off the road, and the way it is riding (through path[0..pathN-1], pathU of the way along: see
        // TrafficNetwork.PathPoint)
        public int spot = -1;
        public Lunch lunch;
        public float lunchTimer, pathU, pathV0;
        public Vector3[] path;
        public int pathN;
        public Vector3 pathBefore, pathAfter, laneAt, laneRight;   // laneAt / laneRight: where (and which way) it rides back into the lane
        public bool merging;     // riding back out: the way into the lane has been seen to be clear
        public int walker = -1;  // the person walking between the bicycle and the shop (lunchWalkers)
        public Vector3 walkA, walkB;
        public float walkU;
    }

    // a student's lunch stop: riding onto the sidewalk to the spot; parked (in the shop); walking back out; pushing the
    // bicycle back off the spot; riding back into the lane
    enum Lunch { None, RideIn, Parked, Return, BackUp, RideOut }

    enum PedState { Walk, Wait, Browse }

    sealed class Ped
    {
        public Pedestrian view;
        public Transform tr;
        public bool active;
        public int edge, dir, hint, fromNode, lastEdge = -1;
        public float t, speed, baseSpeed, offset, timer, waited, browseCooldown;
        public float blockedTime; public int blockSide;   // held up by a stopped vehicle: which side of the path it is on
        public float dodgeTime; public int dodgeSide;     // held up by someone standing (a person, the player): which side
        public PedState state;
        public Vector3 pos, fwd;
        public Vector3 yieldOffset;
        public float shown;
    }

    Car[] cars = new Car[0];
    Ped[] peds = new Ped[0];
    TrafficLightController[] lights;
    bool[] crosswalkWaiting;   // someone has been waiting a while to cross (crosswalks without a signal)
    int[] laneIds, pedEdgeIds;
    bool[] scooterOk;          // per segment: a scooter may use it (not the campus, nor a lane whose only ways on lead there)
    float[] laneCum, pedEdgeCum;
    // campus bicycles: where they start (in = going back to the campus, out = from it to 大吃), and per lane how many
    // lanes it is to the campus (圓環_進校園) / to 大吃 (int.MaxValue = can't get there), and whether it is in 大吃
    int[] campusInIds = new int[0], campusOutIds = new int[0], campusExtraIds = new int[0], dachiExtraIds = new int[0], campusDist, dachiDist;
    float[] campusInCum, campusOutCum, campusExtraCum, dachiExtraCum;
    bool[] inDachi;
    // lunch parking: per lane, the spots ridden in from it (by inS); per lane, its outer lane (itself if it is one); who
    // has each spot; the people walking to and from the shops
    int[][] laneSpots;
    int[] outerOf;
    Car[] spotCar = new Car[0];
    Pedestrian[] lunchWalkers = new Pedestrian[0];
    bool[] walkerBusy = new bool[0];
    int lunchCount;   // students off the road for lunch (riding in, parked, riding out)
    const int LunchWalkerCount = 10;
    const float WalkerRange = 70f, WalkSpeed = 1.25f;
    int campusInSeg = -1, campusOutSeg = -1, engSouthSeg = -1;
    const int ExtraCars = 12, ExtraCycles = 18;
    const int ExtraDachiCycles = 45, FreeDachiCycles = 25;   // 2026/12/19: denser riding bicycles along 大吃 (神農路)
    // Engineering bends have a divider and kerb on either side of the 2.5 m cycle lane.
    const float EngBikeMin = -.1f, EngBikeMax = .95f;
    bool EngineeringLane(int seg, float s) =>
        (seg == campusInSeg && network.engineeringStart > 0f && s >= network.engineeringStart) || seg == engSouthSeg;
    const string CampusInLane = "圓環_進校園", CampusOutLane = "圓環_出校園";
    const float DachiNorth = 74f, DachiSouth = -250f, DachiHalfWidth = 12f;   // 大吃 = 神農路 楊家豆漿 → 萊爾富
    System.Random rng;
    Camera cam;
    readonly Plane[] frustum = new Plane[6];
    Rigidbody playerRb;
    Transform playerTr;
    Vector3 playerPos, playerVel, playerFwd;
    float playerStill;         // seconds the player has been standing still
    float blinkClock;
    partial void StartDeliveryTrafficEvents();
    // campus bicycles waiting for room to start that try this frame: with hundreds waiting while the roads are full, each
    // trying every frame (16 places, each checked against every vehicle) would cost more than all the driving
    int campusSpawnTries;
    const int CampusSpawnTriesPerFrame = 12;
    // per lane, every PassStep m along it: the lane beside it on the left (lateral offset, < 0, either way; 0 = none: a
    // median, an island, the kerb) and on the right going the same way (> 0). See BuildPassTable.
    float[][] passLeft, passRight;
    const float PassStep = 5f;
    // per-frame scratch, made once in Start (no allocation in Update): FindLeads' active vehicles by segment (first in
    // each, then the next in the same one, -1 = none); the people walking on a crosswalk (fixed while the vehicles move);
    // the vehicles on the road (fixed while the people move); the material list Recolour / StartWalker edit
    int[] segFirstCar = new int[0], nextCarInSeg = new int[0], segLoad = new int[0];
    Ped[] crossingPeds = new Ped[0];
    int crossingCount;
    Car[] roadCars = new Car[0];
    int roadCount;
    readonly List<Material> materialScratch = new List<Material>();

    public static TrafficSystem Instance { get; private set; }
    public TrafficNetwork Network => network;

    void Awake()
    {
        Instance = this;
        rng = seed != 0 ? new System.Random(seed) : new System.Random();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        ReleaseRiderMeshes();
    }

    void Start()
    {
        if (!network || network.segments.Length == 0) { enabled = false; return; }
        freeRide = GameMode.IsFree;
        FindPlayer();
        BindLights();
        BuildSpawnTables();
        BuildScooterTable();
        BuildPassTable();
        BuildCampusTables();
        BuildParkTables();
        crosswalkWaiting = new bool[network.crosswalks.Length];

        int general = vehiclePrefabs.Length > 0 ? Scaled(freeRide ? 90 : vehicleCount) : 0;
        bool anyBike = false;
        foreach (var v in vehiclePrefabs) if (v && v.bicycle) anyBike = true;
        int campusBikes = anyBike && campusInIds.Length + campusOutIds.Length > 0 ? StudentCount : 0;
        bool campusRoutes = campusInSeg >= 0 && campusOutSeg >= 0;
        var extraCars = AllotKinds(campusRoutes ? Scaled(ExtraCars) : 0, false, carsOnly: true);
        var extraCycles = AllotKinds(campusRoutes && anyBike ? Scaled(ExtraCycles) : 0, true);
        var dachiCycles = AllotKinds(dachiExtraIds.Length > 0 && anyBike ? Scaled(freeRide ? FreeDachiCycles : ExtraDachiCycles) : 0, true);
        int regular = general + campusBikes;
        int campusExtras = extraCars.Length + extraCycles.Length;
        cars = new Car[regular + campusExtras + dachiCycles.Length];
        var kinds = AllotKinds(general, false);
        var bikeKinds = AllotKinds(campusBikes, true);
        for (int i = 0; i < cars.Length; i++)
        {
            bool campus = i >= general && i < regular;
            int extra = i - regular;
            bool isDachiExtra = extra >= campusExtras;
            bool isCampusExtra = extra >= 0 && !isDachiExtra;
            int kind = extra < 0 ? (campus ? bikeKinds[i - general] : kinds[i])
                : isDachiExtra ? dachiCycles[extra - campusExtras]
                : extra < extraCars.Length ? extraCars[extra] : extraCycles[extra - extraCars.Length];
            var view = Instantiate(vehiclePrefabs[kind], transform);
            view.name = view.name.Replace("(Clone)", "") + (isDachiExtra ? "_大吃_" : isCampusExtra ? "_校內_" : campus ? "_校園_" : "_") + i;
            var c = new Car { view = view, tr = view.transform, halfLen = view.length / 2f, halfW = view.width / 2f, campus = campus, campusExtra = isCampusExtra, dachiExtra = isDachiExtra };
            if (view.bicycle && view.electric) { c.accMax = 1.5f; c.decComf = 3f; c.headway = 1.35f; c.minGap = 1.8f; }
            else if (view.bicycle) { c.accMax = 1f; c.decComf = 2.5f; c.headway = 1.35f; c.minGap = 1.8f; }
            else if (view.scooter) { c.accMax = 2.6f; c.decComf = 3.5f; c.headway = 1.2f; c.minGap = 2f; }
            else { c.accMax = 1.8f; c.decComf = 3f; c.headway = 1.55f; c.minGap = 3f; }
            if (campus && spotCar.Length > 0) c.path = new Vector3[TrafficNetwork.ParkMaxPts];
            view.gameObject.SetActive(false);
            cars[i] = c;
        }
        if (spotCar.Length > 0 && pedestrianPrefab)
        {
            int walkers = Scaled(LunchWalkerCount);
            lunchWalkers = new Pedestrian[walkers];
            walkerBusy = new bool[walkers];
            for (int i = 0; i < walkers; i++)
            {
                var w = Instantiate(pedestrianPrefab, transform);
                w.name = "Pedestrian_午餐_" + i;
                if (w.hairLong) w.hairLong.SetActive(false);
                w.gameObject.SetActive(false);
                lunchWalkers[i] = w;
            }
        }
        peds = new Ped[pedestrianPrefab ? Scaled(freeRide ? 90 : pedestrianCount) : 0];
        for (int i = 0; i < peds.Length; i++)
        {
            var view = Instantiate(pedestrianPrefab, transform);
            view.name = "Pedestrian_" + i;
            view.gameObject.SetActive(false);
            peds[i] = new Ped { view = view, tr = view.transform };
        }
        segFirstCar = new int[network.segments.Length];
        segLoad = new int[network.segments.Length];
        nextCarInSeg = new int[cars.Length];
        crossingPeds = new Ped[peds.Length];
        roadCars = new Car[cars.Length];
        UpdatePlayer();
        UpdateFrustum();
        foreach (var c in cars) SpawnCar(c, true);
        foreach (var p in peds) SpawnPed(p, true);
        StartDeliveryTrafficEvents();
    }

    void FindPlayer()
    {
        var moto = FindAnyObjectByType<MotorcycleController>();
        if (moto) { playerRb = moto.GetComponent<Rigidbody>(); playerTr = moto.transform; }
        else
        {
            var walker = FindAnyObjectByType<FirstPersonController>();
            if (walker) playerTr = walker.transform;
        }
    }

    void BindLights()
    {
        lights = new TrafficLightController[network.nodes.Length];
        var all = FindObjectsByType<TrafficLightController>(FindObjectsInactive.Exclude);
        for (int n = 0; n < network.nodes.Length; n++)
        {
            if (!network.nodes[n].signal) continue;
            float best = 40f * 40f;
            foreach (var tl in all)
            {
                Vector3 d = tl.transform.position - network.nodes[n].pos; d.y = 0f;
                if (d.sqrMagnitude < best) { best = d.sqrMagnitude; lights[n] = tl; }
            }
        }
    }

    void BuildSpawnTables()
    {
        var segs = network.segments;
        int lanes = 0;
        foreach (var s in segs) if (!s.connection && s.length > 10f) lanes++;
        laneIds = new int[lanes]; laneCum = new float[lanes];
        float acc = 0f; int k = 0;
        for (int i = 0; i < segs.Length; i++)
        {
            if (segs[i].connection || segs[i].length <= 10f) continue;
            var lane = segs[i];
            acc += freeRide ? lane.length * FreeLaneWeight(lane.rank)
                : lane.length * RankWeight(lane.rank) * Mathf.Pow(lane.busy, .3f);
            laneIds[k] = i; laneCum[k++] = acc;
        }
        var edges = network.pedEdges;
        int pe = 0;
        bool Spawnable(TrafficNetwork.PedEdge edge) =>
            edge.crosswalk < 0 && edge.length > 2f && (freeRide || !edge.freeOnly);
        foreach (var e in edges) if (Spawnable(e)) pe++;
        pedEdgeIds = new int[pe]; pedEdgeCum = new float[pe];
        acc = 0f; k = 0;
        for (int i = 0; i < edges.Length; i++)
        {
            if (!Spawnable(edges[i])) continue;
            acc += edges[i].length * WalkWeight(edges[i].busy); pedEdgeIds[k] = i; pedEdgeCum[k++] = acc;
        }
    }

    // Which segments a scooter may use: not the campus lanes (機車不能進校園), and not a lane from which every way on
    // leads only there (大學路 westbound's outer lane is right-turn-only at 神農路, into the roundabout and the campus),
    // nor the ways into such lanes: worked back until nothing changes.
    void BuildScooterTable()
    {
        var segs = network.segments;
        scooterOk = new bool[segs.Length];
        for (int i = 0; i < segs.Length; i++) scooterOk[i] = !segs[i].noScooter;
        for (bool changed = true; changed;)
        {
            changed = false;
            for (int i = 0; i < segs.Length; i++)
            {
                if (!scooterOk[i]) continue;
                var sg = segs[i];
                if (sg.next == null || sg.next.Length == 0) continue;   // leaves the map (or a dead end): fine
                bool any = false;
                foreach (int n in sg.next) if (n >= 0 && n < segs.Length && scooterOk[n]) { any = true; break; }
                if (!any) { scooterOk[i] = false; changed = true; }
            }
        }
    }

    // Campus bicycles (正中午進出校園): how many lanes each lane is from the campus and from 大吃, which lanes are in 大吃,
    // and where they start: going back in = 圓環_進校園, the lanes one step before it, and 大吃's lanes that lead there
    // northwards (done eating); going out = 圓環_出校園, the lane on from it towards 大吃, and 大吃's southbound lanes.
    void BuildCampusTables()
    {
        var segs = network.segments;
        int n = segs.Length;
        inDachi = new bool[n];
        int campusIn = -1, campusOut = -1, engSouth = -1;
        var extraIds = new List<int>(); var extraW = new List<float>();
        var dachiIds = new List<int>(); var dachiW = new List<float>();
        for (int i = 0; i < n; i++)
        {
            var sg = segs[i];
            if (sg.name == CampusInLane) campusIn = i;
            if (sg.name == CampusOutLane) campusOut = i;
            if (sg.name == "工學院_東路南下") engSouth = i;
            if (!sg.connection && sg.length > 10f && (sg.name == CampusInLane || sg.name == CampusOutLane ||
                sg.name.StartsWith("工學院_") || sg.name.StartsWith("校內_")))
            { extraIds.Add(i); extraW.Add(sg.length); }
            if (sg.connection || sg.rank != 4 || sg.p == null || sg.p.Length == 0) continue;   // 神農路's lanes
            int h = 0;
            Vector3 mid = TrafficNetwork.Sample(sg.p, sg.d, sg.length * .5f, ref h, out _);
            inDachi[i] = mid.z <= DachiNorth && mid.z >= DachiSouth && Mathf.Abs(mid.x) < DachiHalfWidth;
            if (sg.length > 10f && mid.z >= DachiSouth && mid.z <= 145f && Mathf.Abs(mid.x) < DachiHalfWidth)
            { dachiIds.Add(i); dachiW.Add(sg.length); }
        }
        campusInSeg = campusIn;
        campusOutSeg = campusOut;
        engSouthSeg = engSouth;
        campusExtraIds = extraIds.ToArray(); campusExtraCum = Cumulate(extraW);
        dachiExtraIds = dachiIds.ToArray(); dachiExtraCum = Cumulate(dachiW);
        campusDist = LanesTo(i => i == campusIn);
        dachiDist = LanesTo(i => inDachi[i]);

        var inIds = new List<int>(); var inW = new List<float>();
        var outIds = new List<int>(); var outW = new List<float>();
        for (int i = 0; i < n; i++)
        {
            var sg = segs[i];
            if (sg.connection || sg.length <= 10f) continue;
            // bicycles: the outer lane; but at noon the students take both of 大吃's lanes (小組 2026/12/11：大吃的左車道也可以騎),
            // and the lane straight on from the campus exit (that is 神農路's inner lane)
            bool follows = campusOut >= 0 && FollowsLane(campusOut, i);
            if (sg.laneIndex != sg.laneCount - 1 && !inDachi[i] && !follows) continue;
            bool south = sg.p[sg.p.Length - 1].z < sg.p[0].z;
            if (i == campusIn || campusDist[i] == 1 || (inDachi[i] && !south && campusDist[i] < int.MaxValue))
            { inIds.Add(i); inW.Add(sg.length); }
            if (i == campusOut || (inDachi[i] && south)
                || (dachiDist[i] == 1 && follows))
            { outIds.Add(i); outW.Add(sg.length); }
        }
        campusInIds = inIds.ToArray(); campusInCum = Cumulate(inW);
        campusOutIds = outIds.ToArray(); campusOutCum = Cumulate(outW);
        if (StudentCount > 0 && (campusIn < 0 || campusOut < 0))
            Debug.LogWarning($"TrafficSystem: 路網裡找不到 {CampusInLane}／{CampusOutLane}，校園腳踏車只會用找得到的那一邊");
    }

    // per lane: how many lanes on it takes to reach one where goal holds (0 = it is one; int.MaxValue = never)
    int[] LanesTo(System.Func<int, bool> goal)
    {
        var segs = network.segments;
        var dist = new int[segs.Length];
        for (int i = 0; i < segs.Length; i++) dist[i] = !segs[i].connection && goal(i) ? 0 : int.MaxValue;
        for (bool changed = true; changed;)
        {
            changed = false;
            for (int i = 0; i < segs.Length; i++)
            {
                var sg = segs[i];
                if (sg.connection || dist[i] == 0 || sg.next == null) continue;
                foreach (int cn in sg.next)
                {
                    int to = Target(cn);
                    if (to >= 0 && dist[to] < int.MaxValue && dist[to] + 1 < dist[i]) { dist[i] = dist[to] + 1; changed = true; }
                }
            }
        }
        return dist;
    }

    // the lane a connection leads to (-1 = none)
    int Target(int conn)
    {
        if (conn < 0) return -1;
        var c = network.segments[conn];
        return c.next != null && c.next.Length > 0 ? c.next[0] : -1;
    }

    bool FollowsLane(int from, int lane)
    {
        var sg = network.segments[from];
        if (sg.next != null) foreach (int cn in sg.next) if (Target(cn) == lane) return true;
        return false;
    }

    static float[] Cumulate(List<float> w)
    {
        var cum = new float[w.Count];
        float acc = 0f;
        for (int i = 0; i < w.Count; i++) { acc += w[i]; cum[i] = acc; }
        return cum;
    }

    // more traffic on the bigger roads (神農路 most: it's where the game happens)
    // A small preference for main roads and shops, even after the initial spawn.
    static float FreeLaneWeight(int rank) => rank >= 4 ? 1.2f : 1f;
    float WalkWeight(float busy) => freeRide ? 1f + .12f * (busy - 1f) : 1f + .35f * (busy - 1f);

    static float RankWeight(int rank) => rank switch { >= 5 => 2.0f, 4 => 2.1f, 3 => 1.5f, 2 => 1.1f, _ => .8f };

    float Rand() => (float)rng.NextDouble();
    float Rand(float a, float b) => a + (b - a) * (float)rng.NextDouble();

    // which kind each of the n vehicles is: as close to vehicleWeights as n allows (not drawn at random, so the mix
    // the group chose holds every time: 60 vehicles at bicycles .2, e-bikes .2, scooters .35, cars .25 →
    // 12 + 12 + 21 + 15), in a shuffled order
    int[] AllotKinds(int n, bool bicyclesOnly, bool carsOnly = false)
    {
        int k = vehiclePrefabs.Length;
        var kinds = new int[n];
        if (k == 0 || n == 0) return System.Array.Empty<int>();
        float weight(int i)
        {
            var prefab = vehiclePrefabs[i];
            if (!prefab || (bicyclesOnly && !prefab.bicycle) || (carsOnly && (prefab.scooter || prefab.bicycle))) return 0;
            return Weight(i);
        }
        float sum = 0f;
        for (int i = 0; i < k; i++) sum += weight(i);
        if (sum <= 0 && carsOnly) return System.Array.Empty<int>();
        var count = new int[k];
        var rest = new float[k];
        int given = 0;
        for (int i = 0; i < k; i++)
        {
            float exact = sum > 0f ? n * weight(i) / sum : n / (float)k;
            count[i] = Mathf.FloorToInt(exact); rest[i] = exact - count[i]; given += count[i];
        }
        for (; given < n; given++)   // the rest to the largest remainders
        {
            int best = 0;
            for (int i = 1; i < k; i++) if (rest[i] > rest[best]) best = i;
            count[best]++; rest[best] = -1f;
        }
        int m = 0;
        for (int i = 0; i < k; i++) for (int j = 0; j < count[i]; j++) kinds[m++] = i;
        for (int i = n - 1; i > 0; i--) { int j = rng.Next(i + 1); (kinds[i], kinds[j]) = (kinds[j], kinds[i]); }
        return kinds;
    }

    float Weight(int i) => i < vehicleWeights.Length ? Mathf.Max(0f, vehicleWeights[i]) : 1f;

    static int PickCum(float[] cum, float r)
    {
        int lo = 0, hi = cum.Length - 1;
        while (lo < hi) { int mid = (lo + hi) / 2; if (cum[mid] < r) lo = mid + 1; else hi = mid; }
        return lo;
    }

    Material[] Palette(TrafficPalette p) => p switch
    {
        TrafficPalette.CarPaint => carPaints,
        TrafficPalette.ScooterPaint => scooterPaints,
        _ => outfits,
    };

    readonly int[] picks = new int[3];

    // one colour per list for the whole vehicle / person (through a reused list: the sharedMaterials getter makes a new
    // array every call, and this runs on every respawn)
    void Recolour(TrafficColorSlot[] slots)
    {
        for (int i = 0; i < picks.Length; i++) picks[i] = -1;
        var mats = materialScratch;
        foreach (var slot in slots)
        {
            var pal = Palette(slot.palette);
            if (!slot.renderer || pal.Length == 0) continue;
            slot.renderer.GetSharedMaterials(mats);
            if (slot.index < 0 || slot.index >= mats.Count) continue;
            int k = (int)slot.palette;
            if (picks[k] < 0) picks[k] = rng.Next(pal.Length);
            mats[slot.index] = pal[picks[k] % pal.Length];
            slot.renderer.SetSharedMaterials(mats);
        }
    }

    // ───────────────────────── per frame ─────────────────────────

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        UpdatePlayer();
        UpdateFrustum();
        blinkClock += dt;
        campusSpawnTries = 0;
        UpdateCrosswalks();
        FindLeads();
        for (int i = 0; i < cars.Length; i++)
        {
            var c = cars[i];
            if (c.view.Fallen) { c.speed = 0; continue; }
            if (c.lunch != Lunch.None) { UpdateLunch(c, dt); continue; }
            if (!c.active) { SpawnCar(c, false); continue; }
            UpdateCar(c, i, dt);
        }
        // the vehicles on the road now, in order: nothing below changes them (only PedFree / MayCross look at them)
        roadCount = 0;
        for (int i = 0; i < cars.Length; i++) if (cars[i].active) roadCars[roadCount++] = cars[i];
        for (int i = 0; i < peds.Length; i++)
        {
            var p = peds[i];
            if (!p.active) { SpawnPed(p, false); continue; }
            if (!p.view.Reacting) UpdatePed(p, i, dt);
        }
    }

    void UpdatePlayer()
    {
        if (!cam || !cam.isActiveAndEnabled) cam = Camera.main;
        if (playerTr && playerTr.gameObject.activeInHierarchy)
        {
            playerPos = playerRb ? playerRb.position : playerTr.position;
            playerVel = playerRb ? playerRb.linearVelocity : Vector3.zero;
            playerFwd = playerTr.forward;
        }
        else if (cam)
        {
            playerPos = cam.transform.position; playerVel = Vector3.zero; playerFwd = cam.transform.forward;
        }
        playerStill = playerVel.sqrMagnitude < .25f ? playerStill + Time.deltaTime : 0f;
    }

    void UpdateFrustum()
    {
        if (cam) GeometryUtility.CalculateFrustumPlanes(cam, frustum);
    }

    bool Visible(Vector3 p, float size)
    {
        if (!cam) return false;
        return GeometryUtility.TestPlanesAABB(frustum, new Bounds(p + Vector3.up * size * .5f, Vector3.one * size * 1.5f));
    }

    // a vehicle's Visible(at, 3f), tested the first time it is asked for (state: -1 = not yet, 0 = no, 1 = yes). The
    // camera and frustum stay the same all through Update, so it is the same answer as testing it up front.
    bool Seen(ref int state, Vector3 at)
    {
        if (state < 0) state = Visible(at, 3f) ? 1 : 0;
        return state != 0;
    }

    static float FlatDist(Vector3 a, Vector3 b) { float x = a.x - b.x, z = a.z - b.z; return Mathf.Sqrt(x * x + z * z); }

    // ───────────────────────── vehicles ─────────────────────────

    // which vehicles are at the front of their lane (someone beside it, passing or being passed, doesn't count as in front)
    // Only vehicles in the same segment count, so they are first listed by segment (nothing moves in here): the same pairs
    // as checking every vehicle against every other, without going through them all for each one.
    void FindLeads()
    {
        int segCount = segFirstCar.Length;
        System.Array.Clear(segLoad, 0, segLoad.Length);
        for (int i = 0; i < cars.Length; i++)
        {
            var c = cars[i];
            if (c.active && (uint)c.seg < (uint)segCount) { segFirstCar[c.seg] = -1; segLoad[c.seg]++; }
        }
        for (int i = cars.Length - 1; i >= 0; i--)   // backwards, so each segment's list is in index order
        {
            var c = cars[i];
            if (!c.active || (uint)c.seg >= (uint)segCount) continue;
            nextCarInSeg[i] = segFirstCar[c.seg];
            segFirstCar[c.seg] = i;
        }
        for (int i = 0; i < cars.Length; i++)
        {
            var c = cars[i];
            if (!c.active || (uint)c.seg >= (uint)segCount) continue;
            c.lead = true;
            for (int j = segFirstCar[c.seg]; j >= 0; j = nextCarInSeg[j])
            {
                if (j == i) continue;
                var o = cars[j];
                if (o.s <= c.s) continue;
                if (Mathf.Abs(c.lateral - o.lateral) > c.halfW + o.halfW + .42f) continue;
                c.lead = false; break;
            }
        }
    }

    int Choose(int seg, Car car)
    {
        if (seg < 0) return -1;
        var s = network.segments[seg];
        if (s.next == null || s.next.Length == 0) return -1;
        if (s.connection) return s.next[0];
        if (car.campus) { int cn = CampusChoice(seg, car); if (cn >= 0) return cn; }
        bool scooter = car.view.scooter;
        float sum = 0f;
        foreach (int n in s.next) sum += ChoiceWeight(n, scooter);
        if (sum <= 0f) scooter = false;   // nowhere a scooter may go (no such lane): rather than stop for good, go anyway
        if (!scooter) { sum = 0f; foreach (int n in s.next) sum += ChoiceWeight(n, false); }
        float r = Rand() * sum;
        foreach (int n in s.next) { float w = ChoiceWeight(n, scooter); if (w <= 0f) continue; r -= w; if (r <= 0f) return n; }
        for (int i = s.next.Length - 1; i >= 0; i--) if (ChoiceWeight(s.next[i], scooter) > 0f) return s.next[i];
        return s.next[s.next.Length - 1];
    }

    // a campus bicycle's way on from lane seg, or -1 for the usual choice. Going back: the way nearer the campus. Going to
    // eat: nearer 大吃, and once there, along it (staying on 神農路) until it gets to its shop; mostly, not always.
    int CampusChoice(int seg, Car car)
    {
        var s = network.segments[seg];
        if (car.outbound && car.arrived) return -1;
        int[] dist = car.outbound ? dachiDist : campusDist;
        bool there = car.outbound && inDachi[seg];
        if (!there && dist[seg] == int.MaxValue) return -1;
        if (Rand() < (car.outbound ? .12f : .05f)) return -1;   // some go elsewhere
        int best = -1, count = 0;
        foreach (int cn in s.next)
        {
            int to = Target(cn);
            if (to < 0) continue;
            if (!(there ? inDachi[to] : dist[to] < dist[seg])) continue;
            count++;
            if (Rand() * count < 1f) best = cn;   // one of the good ones, evenly
        }
        if (there && best < 0) car.arrived = true;   // end of the shopping strip in this direction
        return best;
    }

    float ChoiceWeight(int conn, bool scooter)
    {
        var c = network.segments[conn];
        int to = c.next != null && c.next.Length > 0 ? c.next[0] : -1;
        if (to < 0) return TurnWeight(c.turn);
        var t = network.segments[to];
        if (scooter && !scooterOk[to]) return 0f;   // 機車不能進校園 (nor into a lane that only goes there)
        float w = freeRide ? TurnWeight(c.turn) * FreeLaneWeight(t.rank)
            : TurnWeight(c.turn) * RankWeight(t.rank) * Mathf.Pow(t.busy, .3f);
        // Load-balance junctions: steer traffic away from already-crowded target lanes without reducing total NPC count.
        if ((uint)to < (uint)segLoad.Length)
        {
            int cap = Mathf.Max(3, Mathf.FloorToInt(t.length / 14f));
            if (segLoad[to] >= cap) w *= .18f;
            else if (segLoad[to] * 2 >= cap) w *= .55f;
        }
        return w;
    }

    static float TurnWeight(TrafficNetwork.Turn t) => t switch
    {
        TrafficNetwork.Turn.Straight => 3f,
        TrafficNetwork.Turn.UTurn => 1f,
        _ => 1.4f,
    };

    // Shop frontages along Shennong Rd (ShennongShopsBuilder). The two sidewalks
    // have different land uses, especially beside the arcade, park and fields.
    static bool LunchFront(Vector3 pos, float margin = 0f)
    {
        float x = Mathf.Abs(pos.x), z = pos.z;
        if (x < 12.5f || x > 16.5f) return false;
        if ((z >= -58f - margin && z <= -9f + margin) || (z >= 9f - margin && z <= 56.7f + margin)) return true;
        if (pos.x < 0f) return z >= -177f - margin && z <= -124f + margin; // 西側拱廊
        return z >= -131.5f - margin && z <= -123f + margin   // 艾絲
            || z >= -214.5f - margin && z <= -207.9f + margin // 食凡
            || z >= -230f - margin && z <= -221f + margin;    // 萊爾富
    }

    bool SpawnCar(Car c, bool initial)
    {
        if (laneIds.Length == 0) return false;
        // Extra slots can stay dormant far from both long campus lanes. Stagger
        // retries rather than searching the entire network for them every frame.
        if (c.campusExtra || c.dachiExtra)
        {
            if (Time.time < c.retrySpawn) return false;
            c.retrySpawn = Time.time + Rand(.25f, .55f);
        }
        if (c.campus && !initial && ++campusSpawnTries > CampusSpawnTriesPerFrame) return false;   // its turn comes in a later frame
        var segs = network.segments;
        // a campus bicycle: whichever way keeps the ones about at campusBikeOutShare going to eat (those going back stay
        // around longer: queued at the junction, then the long avenue, so drawing at that share would leave too few)
        bool wantOut = false;
        // some students turn up already parked at a shop (none at all at first otherwise, and none where the player
        // goes back to after the ones there have gone)
        if (c.campus && spotCar.Length > 0 && lunchCount < StudentCount * ParkedShare
            && Rand() < (initial ? .84f : .7f) && SpawnParked(c, initial)) return true;
        if (c.campus)
        {
            int around = 0, goingOut = 0;
            foreach (var o in cars) if (o.active && o.campus) { around++; if (o.outbound) goingOut++; }
            wantOut = goingOut < OutboundShare * (around + 1);
        }
        // campus & 大吃 bicycles try harder: their start lanes run the length of 大吃 and the campus avenue, mostly far from the player
        for (int attempt = 0; attempt < (initial ? (c.dachiExtra ? 90 : 40) : c.dachiExtra ? 40 : c.campusExtra ? 24 : c.campus ? 16 : 6); attempt++)
        {
            int seg;
            bool outbound = false;
            if (c.dachiExtra)
                seg = dachiExtraIds[PickCum(dachiExtraCum, Rand() * dachiExtraCum[dachiExtraCum.Length - 1])];
            else if (c.campusExtra)
                seg = campusExtraIds.Length > 0
                    ? campusExtraIds[PickCum(campusExtraCum, Rand() * campusExtraCum[campusExtraCum.Length - 1])]
                    : (Rand() < .6f ? campusInSeg : campusOutSeg);
            else if (c.campus)
            {
                // now and then the other way, in case there's nowhere near the player to start this way
                outbound = campusInIds.Length == 0 || (campusOutIds.Length > 0 && (attempt % 3 == 2 ? Rand() < OutboundShare : wantOut));
                // Some students already approached the east-side shops from the south.
                // Only use northbound lanes within 大吃, never turn across oncoming traffic.
                bool eastShop = outbound && campusInIds.Length > 0 && Rand() < .4f;
                var ids = outbound && !eastShop ? campusOutIds : campusInIds;
                var cum = outbound && !eastShop ? campusOutCum : campusInCum;
                seg = ids[PickCum(cum, Rand() * cum[cum.Length - 1])];
                if (eastShop && !inDachi[seg]) continue;
            }
            else seg = laneIds[PickCum(laneCum, Rand() * laneCum[laneCum.Length - 1])];
            var sg = segs[seg];
            // bicycles start in the outer lane (students & 大吃 bicycles: in the lanes picked for them, 大吃's inner lane too)
            if (c.view.bicycle && !c.campus && !c.dachiExtra && !sg.connection && sg.laneIndex != sg.laneCount - 1) continue;
            if (c.view.scooter && !scooterOk[seg]) continue;                                       // 機車不能進校園
            // Keep the roundabout and its approaches clear of new spawns.
            float start = c.campusExtra && seg == campusInSeg ? 105f : c.halfLen + 2f;
            float end = sg.length - (c.campusExtra && seg == campusOutSeg ? 105f : c.halfLen + 4f);
            float s = Rand(start, end);
            int hint = 0;
            Vector3 pos = TrafficNetwork.Sample(sg.p, sg.d, s, ref hint, out Vector3 dir);
            float dist = FlatDist(pos, playerPos);
            // students also turn up close behind the player (out of view), so the rush is round the player, not only far off
            if (dist > vehicleRadius || dist < (initial ? 25f : c.campus || c.dachiExtra ? 30f : 70f)) continue;
            // in view only far off (a bicycle 90 m away is tiny, so students may appear there; at 萊爾富 there is no 大吃 behind the player)
            if (!initial && dist < (c.campus || c.dachiExtra ? 90f : 160f) && Visible(pos, 3f)) continue;
            bool outer = sg.laneIndex == sg.laneCount - 1;
            // Keep bicycles up to two abreast on the right half so motor traffic still has room to pass.
            bool narrow = c.view.bicycle && EngineeringLane(seg, s);
            bool cycleTrack = c.view.bicycle && sg.bikeShift != null && sg.bikeShift.Length > 0;
            float lat = narrow ? Rand(EngBikeMin, EngBikeMax) : c.campus || c.dachiExtra || cycleTrack ? (outer ? Rand(.15f, 1.25f) : Rand(-.75f, .85f)) : 0f;
            // where it would really be: over to its side (and into the cycle lane, where there is one)
            float latAll = c.campus || c.dachiExtra || cycleTrack ? lat + (sg.bikeShift == null ? 0f : TrafficNetwork.SampleValue(sg.bikeShift, sg.d, s, hint)) : 0f;
            Vector3 at = pos + new Vector3(dir.z, 0f, -dir.x).normalized * latAll;
            bool clear = true;
            int segSameKind = 0;
            bool denseBike = c.view.bicycle && (c.dachiExtra || inDachi[seg]);
            int segCap = c.view.bicycle
                ? Mathf.Max(denseBike ? 8 : 3, Mathf.FloorToInt(sg.length / (denseBike ? 4f : 10f)))
                : Mathf.Max(2, Mathf.FloorToInt(sg.length / 18f));
            foreach (var o in cars)
            {
                if (!o.active || o == c || o.lunch != Lunch.None) continue;
                if (o.seg == seg && o.view.bicycle == c.view.bicycle && ++segSameKind >= segCap) { clear = false; break; }
                // The motor lane and cycle track share a segment ID. Test their
                // actual separation instead of reserving ten metres across a divider.
                if (sg.bikeShift != null && sg.bikeShift.Length > 0 && o.seg == seg &&
                    c.view.bicycle != o.view.bicycle && Mathf.Abs(o.lateral - latAll) > c.halfW + o.halfW + .7f &&
                    (o.pos - at).sqrMagnitude > 16f) continue;
                bool bunch = (c.campus || c.dachiExtra || cycleTrack) && o.view.bicycle;
                float gap = denseBike && o.view.bicycle ? 3.2f : bunch ? 5f : denseBike ? 6f : 10f;
                if (o.seg == seg && Mathf.Abs(o.s - s) < gap + o.halfLen + c.halfLen
                    && (!bunch || Mathf.Abs(o.lateral - latAll) < c.halfW + o.halfW + .5f)) { clear = false; break; }
                float near = denseBike && o.view.bicycle ? 2.1f : bunch ? 2.8f : (denseBike && o.seg != seg) ? 3.2f : gap;
                if ((o.pos - at).sqrMagnitude < near * near) { clear = false; break; }
            }
            if (clear && EventActorNear(at, c.halfLen + 4f)) clear = false;   // nor onto a delivery encounter (EventActors)
            if (!clear) continue;

            c.seg = seg; c.s = s; c.hint = hint;
            c.outbound = outbound; c.arrived = false; c.spot = -1;
            c.eatLeft = Rand(12f, 105f);   // after this distance, look for a shop ahead
            c.next = Choose(seg, c); c.after = Choose(c.next, c);
            c.factor = c.view.bicycle ? (c.view.electric ? Rand(.85f, 1.1f) : 1f) : c.view.scooter ? Rand(.95f, 1.15f) : Rand(.85f, 1.05f);
            // bicycles ride along the right edge; scooters keep to the right of the outer lane, or anywhere in an inner one
            c.lateral = c.campus || c.dachiExtra || cycleTrack ? lat : c.view.bicycle ? (outer ? Rand(.95f, 1.3f) : Rand(.6f, 1f))   // students: as picked above
                : c.view.scooter ? (outer ? Rand(.5f, 1.1f) : Rand(-.6f, .6f)) : Rand(-.15f, .15f);
            c.baseLateral = c.lateral;
            c.bikeShift = 0f;
            BikeShift(c, sg);
            c.speed = Desired(c, seg) * Rand(.5f, .9f);
            c.enterTime = Time.time; c.waitSince = -1f; c.stillTime = 0f; c.blockedTime = 0f; c.mayGo = true;
            c.passing = false; c.passAround = null; c.latVel = 0f; c.nextPassTry = 0f;
            c.active = true;
            Recolour(c.view.colorSlots);
            c.view.gameObject.SetActive(true);
            Place(c, true);
            c.view.ResetMotion(c.speed);
            return true;
        }
        return false;
    }

    // a bicycle where its lane says bicycles ride further over (the campus avenue's cycle lanes, 進出校園的腳踏車只騎自行車道):
    // moved over by the change since last frame, its usual place too. In the same lane as the cars, so it still queues at
    // the junctions with them; along the avenue it is far enough to the side that neither holds the other up.
    void BikeShift(Car c, TrafficNetwork.Segment sg)
    {
        if (!c.view.bicycle) return;
        float sh = sg.bikeShift == null ? 0f : TrafficNetwork.SampleValue(sg.bikeShift, sg.d, c.s, c.hint);
        float d = sh - c.bikeShift;
        if (d == 0f) return;
        c.lateral += d; c.baseLateral += d; c.bikeShift = sh;
        if (c.passing) c.passTarget += d;
    }

    void Despawn(Car c)
    {
        EndLunch(c);
        c.active = false; c.seg = -1;
        c.view.gameObject.SetActive(false);
    }

    public void BounceFromPlayer(Transform actor)
    {
        Vector3 right = new Vector3(playerFwd.z, 0, -playerFwd.x);
        float side = Vector3.Dot(actor.position - playerPos, right) >= 0f ? 1f : -1f;
        Vector3 offset = right * (side * 3.4f);
        foreach (var car in cars)
            if (car.tr == actor) { car.yieldOffset = offset; return; }
        foreach (var ped in peds)
            if (ped.tr == actor) { ped.yieldOffset = offset; return; }
    }

    // Offset the visible, contact-tested actor without changing its lane or path cursor.
    Vector3 MakeWay(Vector3 position, Vector3 previous, bool pedestrian, bool snap)
    {
        if (snap) return Vector3.zero;
        bool aura = PlayerStats.Has(TreasureAbility.MosesAura);
        Vector3 target = Vector3.zero;
        Vector3 delta = position - playerPos;
        if (aura || (!pedestrian && DeliveryHorn.Active))
        {
            float radius = aura ? 18f : PlayerStats.HornPushDistance;
            if (delta.sqrMagnitude < radius*radius && (aura || Vector3.Dot(delta,playerFwd)>0))
            {
                Vector3 right = new Vector3(playerFwd.z,0,-playerFwd.x);
                float lateral = Vector3.Dot(delta,right);
                target = right * (Mathf.Sign(lateral) * Mathf.Max(0, 2.8f - Mathf.Abs(lateral)));
            }
        }
        // 冰美式: a vehicle the horn moved stays aside until the bike is past it (4 m behind) or far away, instead of
        // swinging back into the bike's way 1.5 s after the honk
        else if (!pedestrian && previous != Vector3.zero && PlayerStats.Has(TreasureAbility.HornPush))
        {
            float hold = PlayerStats.HornPushDistance + 5f;
            if (delta.sqrMagnitude < hold*hold && Vector3.Dot(delta,playerFwd) > -4f) target = previous;
        }
        return Vector3.MoveTowards(previous,target,Time.deltaTime * (target == Vector3.zero ? 2 : 8));
    }

    void Place(Car c, bool snap)
    {
        var sg = network.segments[c.seg];
        Vector3 p = TrafficNetwork.Sample(sg.p, sg.d, c.s, ref c.hint, out Vector3 dir);
        // look a little ahead (possibly into the next segment) so turns start smoothly
        Vector3 ahead = PointAhead(c, c.halfLen + 1f);
        Vector3 head = ahead - p; head.y = 0f;
        if (head.sqrMagnitude < .01f) head = dir;
        head.Normalize();
        Vector3 right = new Vector3(head.z, 0f, -head.x);
        c.pos = p + right * c.lateral;
        c.fwd = head;
        // moving over in the lane (passing): turned a little that way, as if steering
        if (c.latVel != 0f) head = (head * Mathf.Max(c.speed, 2.5f) + right * c.latVel).normalized;
        var rot = Quaternion.LookRotation(head);
        c.yieldOffset = MakeWay(c.pos, c.yieldOffset, false, snap);
        c.tr.SetPositionAndRotation(c.pos + c.yieldOffset, snap ? rot : Quaternion.Slerp(c.tr.rotation, rot, Mathf.Min(1f, Time.deltaTime * 12f)));
    }

    Vector3 PointAhead(Car c, float dist)
    {
        var segs = network.segments;
        int seg = c.seg; float s = c.s + dist;
        int k = 0;
        while (seg >= 0 && s > segs[seg].length && k < 2)
        {
            s -= segs[seg].length;
            seg = k == 0 ? c.next : c.after;
            k++;
        }
        if (seg < 0) { seg = c.seg; s = segs[seg].length; }
        int h = 0;
        return TrafficNetwork.Sample(segs[seg].p, segs[seg].d, s, ref h, out _);
    }

    float LightOf(int node, int group, out TrafficLightController.Light state)
    {
        state = TrafficLightController.Light.Green;
        var tl = node >= 0 && node < lights.Length ? lights[node] : null;
        if (!tl) return 999f;
        state = group == 0 ? tl.MainRoad : tl.CrossStreet;
        return tl.TimeLeftInPhase;
    }

    // Intelligent Driver Model: acceleration with a desired speed v0, a gap to whatever is ahead and its speed
    static float Idm(Car c, float v0, float gap, float vLead)
    {
        float v = c.speed;
        float free = v0 > .1f ? 1f - Mathf.Pow(v / v0, 4f) : -1f;
        if (gap > 500f) return c.accMax * free;
        if (gap < .1f) return -9f;
        float sStar = c.minGap + Mathf.Max(0f, v * c.headway + v * (v - vLead) / (2f * Mathf.Sqrt(c.accMax * c.decComf)));
        float a = c.accMax * (free - (sStar / gap) * (sStar / gap));
        return Mathf.Max(a, -9f);
    }

    void UpdateCar(Car c, int index, float dt)
    {
        var segs = network.segments;
        var sg = segs[c.seg];
        float remain = sg.length - c.s;
        BikeShift(c, sg);

        // too far away, or stuck for long out of sight: start again somewhere nearer
        float distPlayer = FlatDist(c.pos, playerPos);
        // in view (where it is at the start of this update): tested only if something below needs it — most don't
        Vector3 seenAt = c.pos;
        int seenState = -1;
        if ((distPlayer > vehicleRadius + 30f && !Seen(ref seenState, seenAt)) || distPlayer > vehicleRadius + 120f || (c.stillTime > 45f && !Seen(ref seenState, seenAt)))
        {
            Despawn(c); SpawnCar(c, false); return;
        }
        // a student at the shop they rode to (大吃): parked and gone in to eat, once out of sight
        if (c.campus && c.arrived && !Seen(ref seenState, seenAt))
        {
            if (c.outbound && ParkNow(c)) return;
            Despawn(c); SpawnCar(c, false); return;
        }
        // a student riding back along 大吃, out of sight and off a way from the player: started again elsewhere (mostly
        // parked at a shop: 小組 2026/12/12, most of the students on 大吃 are parked at the shops, few riding — the long
        // ride back otherwise kept about as many on the road as at the shops)
        if (c.campus && !c.outbound && inDachi[c.seg] && distPlayer > 60f && !Seen(ref seenState, seenAt)) { Despawn(c); SpawnCar(c, false); return; }
        // Keep nearby students behind the camera instead of recycling them immediately.
        if (c.campus && !c.outbound && c.seg == campusInSeg && c.s > 60f && distPlayer > 95f && !Seen(ref seenState, seenAt)) { Despawn(c); SpawnCar(c, false); return; }

        // desired speed: this segment's, and slow enough to take the next one
        float v0 = Desired(c, c.seg);
        if (c.next >= 0)
        {
            float vn = Desired(c, c.next);
            float room = Mathf.Max(0f, remain - c.halfLen);
            v0 = Mathf.Min(v0, Mathf.Sqrt(vn * vn + 2f * c.decComf * .8f * room));
        }
        if (c.passing) v0 = Mathf.Min(v0, c.passAround != null && c.passAround.speed > .5f ? v0 : 7f);   // careful around stalled cars, decisive when overtaking slow ones
        float acc = Idm(c, v0, 1000f, 0f);

        // whatever is ahead
        float nextLen = c.next >= 0 ? segs[c.next].length : 0f;
        float wantLateral = c.baseLateral;
        Car blocker = null; float blockerGap = float.MaxValue;   // the nearest vehicle ahead in our lane, in our way
        foreach (var o in cars)
        {
            if (!o.active || o == c) continue;
            float gap = -1f;
            if (o.seg == c.seg)
            {
                if (o.s > c.s) gap = o.s - c.s;
                else
                {
                    // just passed a bicycle: stay over until clear of it
                    if (Overtakes(c, o) && c.s - o.s < c.halfLen + o.halfLen + 1.5f) wantLateral = Mathf.Min(wantLateral, c.lateral);
                    continue;
                }
            }
            else if (o.seg == c.next) gap = remain + o.s;
            else if (o.seg == c.after && c.next >= 0) gap = remain + nextLen + o.s;
            else if (o.next == c.seg || (o.after == c.seg && o.next >= 0 && segs[o.next].connection)) continue;   // behind us
            if (gap >= 0f)
            {
                // a bicycle behind a two-wheeler standing at the line to go another way (a left turn waiting all green
                // for the roundabout's stream of students): squeezes past it on its right, inside the lane, as people on
                // bicycles do, instead of waiting behind it through the green (and stays over while beside it)
                if (c.view.bicycle && (o.view.scooter || o.view.bicycle) && o.seg == c.seg && !sg.connection && o.next != c.next
                    && o.speed < .5f && sg.length - o.s - o.halfLen < 3f && gap < 25f && o.lateral < c.lateral + .5f)
                    wantLateral = Mathf.Max(wantLateral, Mathf.Min(o.lateral + c.halfW + o.halfW + .25f, BikeSqueezeLimit));
                // Gentle lateral separation between nearby two-wheelers in the same lane to prevent clumping/clipping.
                if (!sg.connection && o.seg == c.seg && (c.view.bicycle || c.view.scooter) && (o.view.bicycle || o.view.scooter))
                {
                    float sep = c.halfW + o.halfW + .55f;
                    float dLat = c.lateral - o.lateral;
                    if (gap < c.halfLen + o.halfLen + 1.4f && Mathf.Abs(dLat) < sep)
                    {
                        float pushDir = dLat != 0f ? Mathf.Sign(dLat) : (index < IndexOf(o) ? -1f : 1f);
                        float pushed = Mathf.Clamp(o.lateral + pushDir * sep, c.bikeShift - 1.1f, c.bikeShift + 1.35f);
                        wantLateral = pushDir > 0f ? Mathf.Max(wantLateral, pushed) : Mathf.Min(wantLateral, pushed);
                    }
                }
                // side by side in the lane (passing, or being passed): not in each other's way
                if (!segs[o.seg].connection && Mathf.Abs(c.lateral - o.lateral) > c.halfW + o.halfW + .42f) continue;
                if (o.seg == c.seg && gap < blockerGap) { blocker = o; blockerGap = gap; }
                // a bicycle ahead in the lane: move over and pass it inside the lane (cars, scooters, and e-bikes past
                // pedal bicycles; not in junctions). Stay relative to bikeShift when on a dedicated cycle track.
                if (Overtakes(c, o) && o.seg == c.seg && !sg.connection && gap < 30f)
                {
                    float leftFloor = c.view.bicycle && c.bikeShift > 1.5f ? c.bikeShift - .85f : -PassLimit;
                    wantLateral = Mathf.Min(wantLateral, Mathf.Max(o.lateral - c.halfW - o.halfW - PassMargin, leftFloor));
                }
                float room = gap - c.halfLen - o.halfLen;
                // pulling out round it: edge up close behind it while steering out (not sliding sideways on the spot)
                if (c.passing && o.seg == c.seg && o.speed < .3f && o.s - o.halfLen < c.passUntil) room += c.minGap - .7f;
                if (gap < 80f) acc = Mathf.Min(acc, Idm(c, v0, room, o.speed));
                continue;
            }
            // anything else in our path (crossing traffic)
            if (sg.connection && segs[o.seg].connection && segs[o.seg].node == sg.node &&
                (c.enterTime < o.enterTime || (c.enterTime == o.enterTime && cars.Length > 0 && index < IndexOf(o))))
                continue;   // both in the junction: whoever came in first goes on
            acc = Mathf.Min(acc, Probe(c, v0, o.pos, o.fwd, o.speed, o.halfLen, o.halfW));
        }
        bool creep = sg.connection && (c.stillTime > 6f || Time.time - c.enterTime > 12f);   // stuck in the junction a while: edge on out
        // people out on a crosswalk, unless they're already waiting for a vehicle stopped in their way (then it goes first);
        // listed once this frame by UpdateCrosswalks, in order (nobody walks while the vehicles move)
        if (!creep)
            for (int k = 0; k < crossingCount; k++)
            {
                var p = crossingPeds[k];
                acc = Mathf.Min(acc, Probe(c, v0, p.pos, p.fwd, 0f, .3f, .3f));
            }
        if (playerTr)
        {
            float pa = Probe(c, v0, playerPos, playerFwd, Vector3.Dot(playerVel, playerFwd), 1f, .4f, .1f);
            acc = Mathf.Min(acc, pa);
            // the player stopped in or near our path: pass beside it inside the lane (a scooter or bicycle can go further
            // over than a car), the way a bicycle is passed, staying over until clear past it. (Easing over only while
            // the player was in the way, then drifting back, left a vehicle hovering at the edge of clear: stuck for good
            // behind a player parked at the kerb, as at the start by the Hi-Life.) In junctions too: a player standing in
            // one held up everything turning past it for good.
            if (playerVel.sqrMagnitude < .25f)
            {
                float rx = playerPos.x - c.pos.x, rz = playerPos.z - c.pos.z;
                float ahead = rx * c.fwd.x + rz * c.fwd.z;
                float side = rx * c.fwd.z - rz * c.fwd.x;   // + = on our right
                // the player's half width across our path (wider when it stands at an angle: as Probe sees it) and some room
                float cosA = Mathf.Abs(playerFwd.x * c.fwd.x + playerFwd.z * c.fwd.z), sinA = Mathf.Abs(playerFwd.x * c.fwd.z - playerFwd.z * c.fwd.x);
                float need = c.halfW + sinA * 1f + cosA * .4f + .25f;
                if (ahead > -(c.halfLen + 1.5f) && ahead < 20f && Mathf.Abs(side) < need + .3f)
                {
                    bool onTrack = c.view.bicycle && c.bikeShift > 1.5f;
                    float lim = c.view.scooter || c.view.bicycle ? 1.2f : .6f;
                    float minLat = onTrack ? c.bikeShift - .85f : -lim;
                    float maxLat = onTrack ? c.bikeShift + 1.35f : lim;
                    float playerLat = c.lateral + side;
                    if (side > 0f) wantLateral = Mathf.Min(wantLateral, Mathf.Max(playerLat - need, minLat));
                    else wantLateral = Mathf.Max(wantLateral, Mathf.Min(playerLat + need, maxLat));
                }
            }
        }
        acc = Mathf.Min(acc, EventActorStop(c, v0));   // the delivery encounters' actors (TrafficSystem.EventActors)
        // something stalled in the lane (a vehicle that isn't queueing, the player standing there): after a few seconds
        // behind it, go round it (TryPass), and back in once past
        if (c.passing)
        {
            bool outOfLane = Mathf.Abs(c.lateral - c.baseLateral) > .8f;
            if (c.seg != c.passSeg || c.s - c.halfLen > c.passUntil) c.passing = false;                 // past it
            else if (!outOfLane && !PassClear(c, c.passTarget, c.passUntil, c.passAround)) c.passing = false;   // something's coming: wait
            else if (c.stillTime > 8f && Time.time - c.passStart > 8f) { c.passing = false; c.nextPassTry = Time.time + 4f; }   // stuck out there: get back in, try later
        }
        else if (!sg.connection && c.speed < .5f && c.stillTime > 2.5f && Time.time >= c.nextPassTry)
        {
            c.nextPassTry = Time.time + .5f;
            TryPass(c, blocker, blockerGap);
        }
        else if (!sg.connection && !c.view.bicycle && blocker != null && blocker.speed >= .5f &&
            blocker.speed < v0 * .62f && c.speed < v0 * .75f && blockerGap < 18f)
        {
            c.blockedTime += dt;
            if (c.blockedTime > 1.8f && Time.time >= c.nextPassTry)
            {
                c.nextPassTry = Time.time + 1.2f;
                TryOvertakeSlow(c, blocker);
            }
        }
        else c.blockedTime = 0f;
        if (c.passing) wantLateral = c.passTarget;
        // a divider or dedicated cycle track on its left: bicycles pass and go round things strictly inside their own track
        float bikeLeft = BikeLeftLimit(c, sg);
        if (c.view.bicycle && c.bikeShift > 1.5f) bikeLeft = Mathf.Max(bikeLeft, c.bikeShift - .85f);
        wantLateral = Mathf.Max(wantLateral, bikeLeft);
        if (c.view.bicycle && EngineeringLane(c.seg, c.s))
            wantLateral = Mathf.Clamp(wantLateral, c.bikeShift + EngBikeMin, c.bikeShift + EngBikeMax);
        // drift to where it likes to ride (or over, to pass a bicycle or the player) — quicker out than back; out into
        // (and back from) the lane beside as fast as it rolls on, as if steering
        float oldLateral = c.lateral;
        if (c.lateral != wantLateral)
        {
            float rate = wantLateral < c.lateral ? 1f : .5f;
            if (c.passing || Mathf.Abs(c.lateral - c.baseLateral) > 1.3f) rate = Mathf.Min(1.6f, .45f + .55f * c.speed);
            c.lateral = Mathf.MoveTowards(c.lateral, wantLateral, dt * rate);
        }
        c.latVel = (c.lateral - oldLateral) / dt;

        // stop line, junction rules
        if (!sg.connection)
        {
            bool go = MayEnter(c, sg, remain, c.next < 0 && Seen(ref seenState, seenAt), distPlayer);   // MayEnter only looks at it then
            c.mayGo = go;
            if (!go) acc = Mathf.Min(acc, Idm(c, v0, remain - c.halfLen - .3f, 0f));
            if (!go && c.speed < .5f && remain - c.halfLen < 4f) { if (c.waitSince < 0f) c.waitSince = Time.time; }
            else if (go && c.speed > 1.5f) c.waitSince = -1f;   // only once it's really going (not a moment's gap)
        }
        else c.mayGo = true;

        // people on crosswalks
        if (!creep)
        {
            acc = Mathf.Min(acc, CrosswalkStop(c, v0, c.seg, c.s, 0f));
            if (c.next >= 0) acc = Mathf.Min(acc, CrosswalkStop(c, v0, c.next, 0f, remain));
            if (c.after >= 0 && c.next >= 0) acc = Mathf.Min(acc, CrosswalkStop(c, v0, c.after, 0f, remain + nextLen));
        }

        // move
        if (c.view.ImpactBraking) acc = Mathf.Min(acc, -5f);
        float oldSpeed = c.speed;
        c.speed = Mathf.Max(0f, c.speed + acc * dt);
        float ds = (oldSpeed + c.speed) * .5f * dt;
        c.s += ds;
        if (c.campus && c.outbound && !c.arrived && inDachi[c.seg] && (c.eatLeft -= ds) <= 0f) c.arrived = true;
        c.braking = acc < -.8f || c.speed < .3f;
        c.stillTime = c.speed < .2f ? c.stillTime + dt : 0f;

        // first in line at the end of a lane that leaves the map, held there because the player is watching
        // (MayEnter stops it short of the end, so the check below never sees it): leave after a while all the same,
        // or it waits for good and the queue behind it backs up over the crosswalks and junctions
        if (c.next < 0 && sg.sink && c.stillTime > 8f && sg.length - c.s - c.halfLen < 5f) { Despawn(c); return; }

        while (c.s >= segs[c.seg].length)
        {
            var cur = segs[c.seg];
            if (c.next < 0)
            {
                // leave the map out of sight; or, if the player is watching, after waiting a while (a queue would
                // otherwise back up behind it, out over the crosswalk and the junction)
                if (cur.sink && (cur.noScooter || !Seen(ref seenState, seenAt) || distPlayer > 60f || c.stillTime > 8f)) { Despawn(c); return; }
                c.s = cur.length; c.speed = 0f;
                break;
            }
            c.s -= cur.length;
            c.seg = c.next; c.next = c.after; c.after = Choose(c.next, c);
            c.hint = 0;
            c.enterTime = Time.time; c.waitSince = -1f;
        }

        // a student at its shop: picks a free spot a little way ahead, then turns off the road to it
        if (c.campus && c.outbound && c.arrived && laneSpots != null)
        {
            if (c.spot < 0) PickSpot(c);
            else if (TurnIn(c)) return;
        }

        Place(c, false);
        c.view.Drive(ds, dt);
        int blink = 0;
        var turnSeg = sg.connection ? sg : (c.next >= 0 && remain < 40f ? segs[c.next] : null);
        if (turnSeg != null && turnSeg.connection)
            blink = turnSeg.turn == TrafficNetwork.Turn.Right ? 1 : turnSeg.turn == TrafficNetwork.Turn.Left || turnSeg.turn == TrafficNetwork.Turn.UTurn ? -1 : 0;
        c.view.SetLights(c.braking, blink, Mathf.Repeat(blinkClock + index * .13f, .8f) < .4f);
    }

    // ───────────────────────── lunch in 大吃 ─────────────────────────
    // 小組 2026/12/11：學生騎腳踏車到大吃，騎上人行道停在店門口買午餐，再騎回學校。A student going to eat (outbound) that
    // gets to its shop picks a free spot a little way ahead (network.parkSpots, in front of the shops) and rides off the
    // road up to it; the rider gets off and walks into the shop. After a while they come back out, push the bicycle back
    // off the spot, ride to the kerb, wait there for a gap and go back into the outer lane, now heading back to the
    // campus. Off the road a bicycle isn't one of the vehicles (not active): others don't queue behind it, and it moves by
    // itself here.

    void BuildParkTables()
    {
        var spots = network.parkSpots;
        if (spots == null || spots.Length == 0) return;
        var segs = network.segments;
        spotCar = new Car[spots.Length];
        var byName = new Dictionary<string, int>();
        for (int i = 0; i < segs.Length; i++) if (!segs[i].connection) byName[segs[i].name] = i;
        outerOf = new int[segs.Length];
        for (int i = 0; i < segs.Length; i++)
        {
            var sg = segs[i];
            outerOf[i] = -1;
            if (sg.connection) continue;
            if (sg.laneIndex == sg.laneCount - 1) { outerOf[i] = i; continue; }
            int cut = sg.name.LastIndexOf('_');
            if (cut > 0 && byName.TryGetValue(sg.name.Substring(0, cut + 1) + (sg.laneCount - 1), out int o)) outerOf[i] = o;
        }
        var lists = new List<int>[segs.Length];
        for (int k = 0; k < spots.Length; k++)
        {
            int l = spots[k].lane;
            if (l < 0 || l >= segs.Length) continue;
            (lists[l] ??= new List<int>()).Add(k);
        }
        laneSpots = new int[segs.Length][];
        for (int i = 0; i < segs.Length; i++)
        {
            if (lists[i] == null) continue;
            lists[i].Sort((a, b) => spots[a].inS.CompareTo(spots[b].inS));
            laneSpots[i] = lists[i].ToArray();
        }
    }

    // a free spot a little way ahead on its side (some ride on past the first free one)
    void PickSpot(Car c)
    {
        int lane = outerOf[c.seg];
        var list = lane >= 0 ? laneSpots[lane] : null;
        if (list == null) return;
        var spots = network.parkSpots;
        int pick = -1;
        foreach (int k in list)
        {
            float ahead = spots[k].inS - c.s;
            if (ahead < 2f) continue;
            if (ahead > 30f) break;
            if (!LunchFront(spots[k].pos)) continue;
            if (spotCar[k] != null) continue;
            if (pick < 0) pick = k;
            if (Rand() < .35f) { pick = k; break; }
        }
        if (pick < 0) return;
        c.spot = pick; spotCar[pick] = c;
    }

    // riding up to its spot: off the road once there (the way across the outer lane clear, if it is in the inner one)
    bool TurnIn(Car c)
    {
        var sp = network.parkSpots[c.spot];
        if (outerOf[c.seg] != sp.lane || c.s > sp.inS + 1f) { FreeSpot(c); return false; }   // gone past: another one further on
        if (c.s < sp.inS - .5f) return false;
        if (c.seg != sp.lane)
            foreach (var o in cars)
                if (o.active && o.seg == sp.lane && !o.view.bicycle && o.s > c.s - 15f && o.s < c.s + 4f) return false;
        c.active = false; c.seg = -1;
        c.passing = false; c.passAround = null; c.latVel = 0f;
        SetLunch(c, Lunch.RideIn);
        // from where it is (in place of the way's first point, on the lane), heading on along the lane
        int n = Mathf.Min(sp.inPts.Length, c.path.Length);
        c.path[0] = c.pos;
        for (int i = 1; i < n; i++) c.path[i] = sp.inPts[i];
        StartPath(c, n, c.pos - c.fwd * 4f, sp.pos + sp.face * 3f, Mathf.Clamp(c.speed, 1.2f, 3f));
        c.view.SetLights(false, 0, false);
        return true;
    }

    // a student whose shop is out of the player's sight: parked straight away at a free spot ahead (or just behind)
    bool ParkNow(Car c)
    {
        int lane = outerOf[c.seg];
        var list = lane >= 0 ? laneSpots[lane] : null;
        if (list == null) return false;
        var spots = network.parkSpots;
        foreach (int k in list)
        {
            if (spots[k].inS < c.s - 6f || spotCar[k] != null || !LunchFront(spots[k].pos) || Visible(spots[k].pos, 2f)) continue;
            FreeSpot(c);
            c.active = false; c.seg = -1;
            Park(c, k, Rand(lunchSeconds.x, lunchSeconds.y));
            return true;
        }
        return false;
    }

    // a campus bicycle turning up parked at a shop, its rider inside (not in front of the player, after the start)
    bool SpawnParked(Car c, bool initial)
    {
        var spots = network.parkSpots;
        // Prefer the less occupied side. Keep a legal fallback near the shops
        // for blocks with only a few usable gaps between parked scooters.
        int balance = 0;
        foreach (var bike in cars)
            if (bike.lunch != Lunch.None) balance += bike.pos.x > 0f ? 1 : -1;
        int pick = -1;
        float best = -1f;
        for (int a = 0; a < 18; a++)
        {
            int k = rng.Next(spots.Length);
            if (spotCar[k] != null) continue;
            Vector3 pos = spots[k].pos;
            float d = FlatDist(pos, playerPos);
            if (d > vehicleRadius || (!initial && (d < 30f || (d < 90f && Visible(pos, 2f))))) continue;
            float score = Rand() + (LunchFront(pos) ? 2.5f : LunchFront(pos, 12f) ? 1.5f : 0f);
            if (balance * pos.x < 0f) score += 2f;
            // Prefer spacing parked bikes apart instead of packing adjacent 0.85 m slots solid when room exists.
            float nearest = 99f;
            foreach (var bike in cars)
            {
                if (bike.lunch == Lunch.None) continue;
                float gap = FlatDist(bike.pos, pos);
                if (gap < nearest) nearest = gap;
            }
            if (nearest >= 2.6f) score += 4f;
            else if (nearest >= 1.6f) score += 2.2f;
            if (score <= best) continue;
            pick = k;
            best = score;
        }
        if (pick < 0) return false;
        c.active = false; c.seg = -1; c.spot = -1;
        c.outbound = false; c.arrived = false;
        c.factor = c.view.electric ? Rand(.85f, 1.1f) : 1f;
        Recolour(c.view.colorSlots);
        c.view.gameObject.SetActive(true);
        Park(c, pick, initial ? Rand(3f, lunchSeconds.y) : Rand(lunchSeconds.x, lunchSeconds.y));
        return true;
    }

    // left at spot k, its rider gone in
    void Park(Car c, int k, float seconds)
    {
        var sp = network.parkSpots[k];
        c.spot = k; spotCar[k] = c;
        SetLunch(c, Lunch.Parked);
        c.lunchTimer = seconds; c.speed = 0f;
        c.pos = sp.pos; c.fwd = sp.face;
        c.tr.SetPositionAndRotation(sp.pos, Quaternion.LookRotation(sp.face));
        c.view.SetLights(false, 0, false);
        c.view.ResetMotion(0f);
        c.view.ShowRider(false);
    }

    void SetLunch(Car c, Lunch to)
    {
        if (c.lunch == Lunch.None && to != Lunch.None) lunchCount++;
        else if (c.lunch != Lunch.None && to == Lunch.None) lunchCount--;
        c.lunch = to;
    }

    void FreeSpot(Car c)
    {
        if (c.spot >= 0 && c.spot < spotCar.Length && spotCar[c.spot] == c) spotCar[c.spot] = null;
        c.spot = -1;
    }

    // gone (despawned): nothing left of its lunch
    void EndLunch(Car c)
    {
        FreeSpot(c);
        SetLunch(c, Lunch.None);
        EndWalker(c);
        c.view.ShowRider(true);
    }

    void UpdateLunch(Car c, float dt)
    {
        var sp = network.parkSpots[c.spot];
        float dist = FlatDist(c.pos, playerPos);
        // in view (where it is now, before riding on): tested only when needed — a parked bicycle near the player never is
        Vector3 seenAt = c.pos;
        int seenState = -1;
        // far off: gone (the bicycle starts again nearer the player)
        if (c.walker < 0 && ((dist > vehicleRadius + 30f && !Seen(ref seenState, seenAt)) || dist > vehicleRadius + 120f)) { Despawn(c); return; }
        switch (c.lunch)
        {
            case Lunch.RideIn:
                if (!RidePath(c, dt, .8f)) break;
                Park(c, c.spot, Rand(lunchSeconds.x, lunchSeconds.y));
                if (dist < WalkerRange) StartWalker(c, true);
                break;
            case Lunch.Parked:
                if (c.walker >= 0) { if (Walk(c, dt)) EndWalker(c); break; }   // going in
                if ((c.lunchTimer -= dt) > 0f) break;
                if (dist > 90f && !Seen(ref seenState, seenAt)) { Despawn(c); return; }   // eats on, out of the way: free for another
                SetLunch(c, Lunch.Return);
                if (dist < WalkerRange) StartWalker(c, false);
                break;
            case Lunch.Return:
                if (c.walker >= 0 && !Walk(c, dt)) break;
                EndWalker(c);
                c.view.ShowRider(true);
                SetLunch(c, Lunch.BackUp);
                c.pathU = 0f;
                break;
            case Lunch.BackUp:
            {
                // pushed back off the spot (still facing the shop), then turned for the road
                c.pathU += .7f * dt;
                float k = Mathf.Min(1f, c.pathU / TrafficNetwork.ParkBackUp);
                Vector3 p = sp.pos - sp.face * (TrafficNetwork.ParkBackUp * k);
                p.y = GroundY(p, sp.pos.y);
                c.view.SpinWheels(-FlatDist(p,c.pos),true);
                c.pos = p;
                c.tr.SetPositionAndRotation(p, Quaternion.LookRotation(sp.face));
                if (k < 1f) break;
                var ln = network.segments[sp.lane];
                int h = 0;
                c.laneAt = TrafficNetwork.Sample(ln.p, ln.d, sp.outS, ref h, out Vector3 ld);
                ld.y = 0f; ld.Normalize();
                c.laneRight = new Vector3(ld.z, 0f, -ld.x);
                SetLunch(c, Lunch.RideOut);
                c.merging = false; c.lunchTimer = 0f;
                int n = Mathf.Min(sp.outPts.Length, c.path.Length);
                for (int i = 0; i < n; i++) c.path[i] = sp.outPts[i];
                c.path[0] = p;
                StartPath(c, n, p + sp.face * 2f, c.path[n - 1] + ld * 4f, .8f);
                break;
            }
            case Lunch.RideOut:
                if (RidePath(c, dt, 3f)) { EnterLane(c, sp); break; }
                // waiting at the kerb a long while out of sight: gone (starts again somewhere)
                c.lunchTimer = c.speed > 0f ? 0f : c.lunchTimer + dt;
                if (c.lunchTimer > 30f && !Seen(ref seenState, seenAt)) Despawn(c);
                break;
        }
    }

    void StartPath(Car c, int n, Vector3 before, Vector3 after, float v0)
    {
        c.pathN = n; c.pathBefore = before; c.pathAfter = after;
        c.pathU = 0f; c.pathV0 = v0;
    }

    // along the way towards vEnd m/s; stops for anyone on foot just ahead, and riding out, at the kerb until the lane is
    // clear. True at the end.
    bool RidePath(Car c, float dt, float vEnd)
    {
        int n = c.pathN;
        float v = Mathf.Lerp(c.pathV0, vEnd, c.pathU / (n - 1));
        if (SomeoneAhead(c.pos, c.fwd)) v = 0f;
        if (c.lunch == Lunch.RideOut && !c.merging && Vector3.Dot(c.pos - c.laneAt, c.laneRight) < 3.7f)
        {
            // the kerb is about 3.25 m right of the outer lane's middle (神農路): not down off it into a coming bicycle or car
            if (LaneClear(c, network.parkSpots[c.spot])) c.merging = true;
            else v = 0f;
        }
        c.speed = v;
        int i = Mathf.Clamp((int)c.pathU, 0, n - 2);
        c.pathU = Mathf.Min(n - 1, c.pathU + v * dt / Mathf.Max(.3f, FlatDist(c.path[i], c.path[i + 1])));
        Vector3 p = TrafficNetwork.PathPoint(c.path, n, c.pathBefore, c.pathAfter, c.pathU);
        Vector3 step = p - c.pos; step.y = 0f;
        if (step.sqrMagnitude > 1e-6f) c.fwd = step.normalized;
        p.y = GroundY(p, p.y);
        c.pos = p;
        c.tr.SetPositionAndRotation(p, Quaternion.Slerp(c.tr.rotation, Quaternion.LookRotation(c.fwd), Mathf.Min(1f, dt * 10f)));
        c.view.Drive(step.magnitude, dt);
        return c.pathU >= n - 1;
    }

    // the ground under p (the road, a kerb, the sidewalk): a ray from a little above it (from inside anything standing
    // there, which it then doesn't see)
    static float GroundY(Vector3 p, float fallback)
    {
        return Physics.Raycast(new Vector3(p.x, p.y + .6f, p.z), Vector3.down, out RaycastHit hit, 1.4f, ~0, QueryTriggerInteraction.Ignore)
            ? hit.point.y : fallback;
    }

    // someone walking (or the player) just ahead of a bicycle off the road
    bool SomeoneAhead(Vector3 pos, Vector3 fwd)
    {
        foreach (var p in peds)
        {
            if (!p.active) continue;
            Vector3 d = p.pos - pos; d.y = 0f;
            if (d.sqrMagnitude < 1.4f * 1.4f && Vector3.Dot(d, fwd) > 0f) return true;
        }
        Vector3 dp = playerPos - pos; dp.y = 0f;
        return dp.sqrMagnitude < 2f * 2f && Vector3.Dot(dp, fwd) > 0f;
    }

    // room in the outer lane where it goes back into it: nobody there, and nothing coming up on it (moving; a queue
    // standing still it squeezes into, as people do, or it would wait at the kerb for as long as the rush jams the lane)
    bool LaneClear(Car c, TrafficNetwork.ParkSpot sp)
    {
        var segs = network.segments;
        foreach (var o in cars)
        {
            if (!o.active) continue;
            float s;
            if (o.seg == sp.lane) s = o.s;
            else if (o.next == sp.lane) s = o.s - segs[o.seg].length;   // still coming through the junction before it
            else continue;
            // a bicycle further over in the lane (the rush rides three abreast) is beside where it goes in, not in the way
            if (o.view.bicycle && Mathf.Abs(o.lateral - TrafficNetwork.ParkLaneLat) > c.halfW + o.halfW + .2f) continue;
            float gap = sp.outS - s;   // > 0: behind where it goes in
            if (Mathf.Abs(gap) < o.halfLen + c.halfLen + (o.view.bicycle ? .3f : .8f)) return false;
            // coming up on it: a queue crawling along lets it in
            if (o.speed > 2.5f && gap > 0f && gap < (o.view.bicycle ? 10f : 25f)) return false;
        }
        return true;
    }

    // back on the road, going back to the campus
    void EnterLane(Car c, TrafficNetwork.ParkSpot sp)
    {
        var sg = network.segments[sp.lane];
        FreeSpot(c);
        SetLunch(c, Lunch.None);
        c.seg = sp.lane; c.s = sp.outS; c.hint = 0;
        c.outbound = false; c.arrived = false;
        c.next = Choose(c.seg, c); c.after = Choose(c.next, c);
        c.lateral = c.baseLateral = TrafficNetwork.ParkLaneLat;
        c.bikeShift = 0f;
        BikeShift(c, sg);
        c.speed = Mathf.Max(c.speed, 1.5f);
        c.enterTime = Time.time; c.waitSince = -1f; c.stillTime = 0f; c.blockedTime = 0f; c.mayGo = true;
        c.passing = false; c.passAround = null; c.latVel = 0f; c.nextPassTry = 0f;
        c.active = true;
        Place(c, false);
    }

    // the rider walking between the bicycle (its left side) and the shop door, in the same clothes
    void StartWalker(Car c, bool goingIn)
    {
        int w = -1;
        for (int i = 0; i < walkerBusy.Length; i++) if (!walkerBusy[i]) { w = i; break; }
        if (w < 0) return;
        var sp = network.parkSpots[c.spot];
        Vector3 left = new Vector3(-sp.face.z, 0f, sp.face.x);
        Vector3 side = sp.pos + left * .55f - sp.face * .2f, door = sp.pos + sp.face * 1.25f + left * .2f;
        door.y = GroundY(door, sp.pos.y);
        c.walkA = goingIn ? side : door; c.walkB = goingIn ? door : side;
        c.walkU = 0f;
        c.walker = w; walkerBusy[w] = true;
        var view = lunchWalkers[w];
        DressRider(view, c.view);
        Vector3 dir = c.walkB - c.walkA; dir.y = 0f;
        view.transform.SetPositionAndRotation(c.walkA, Quaternion.LookRotation(dir.sqrMagnitude > 1e-4f ? dir : sp.face));
        view.gameObject.SetActive(true);
    }

    // true once there
    bool Walk(Car c, float dt)
    {
        var view = lunchWalkers[c.walker];
        if (view.Reacting) return false;
        float len = Vector3.Distance(c.walkA, c.walkB);
        c.walkU += WalkSpeed * dt;
        float t = len > 1e-3f ? Mathf.Min(1f, c.walkU / len) : 1f;
        view.transform.position = Vector3.Lerp(c.walkA, c.walkB, t);
        view.Animate(WalkSpeed, dt);
        return t >= 1f;
    }

    void EndWalker(Car c)
    {
        if (c.walker < 0) return;
        if (c.walker < lunchWalkers.Length)
        {
            lunchWalkers[c.walker].gameObject.SetActive(false);
            walkerBusy[c.walker] = false;
        }
        c.walker = -1;
    }

    // the furthest left a bicycle's middle may ride here, beside a divider (the lane's bikeLeft: the campus arms' 分隔島),
    // or NoBikeLeft
    static float BikeLeftLimit(Car c, TrafficNetwork.Segment sg)
    {
        if (!c.view.bicycle || sg.bikeLeft == null || sg.bikeLeft.Length != sg.d.Length) return TrafficNetwork.NoBikeLeft;
        float left = TrafficNetwork.SampleValue(sg.bikeLeft, sg.d, c.s, c.hint);
        return left <= TrafficNetwork.NoBikeLeft + 1f ? TrafficNetwork.NoBikeLeft : left + c.halfW + .1f;
    }

    // c passes o inside the lane: a bicycle, by anything faster than it (a car, a scooter, or an e-bike past a pedal bicycle)
    static bool Overtakes(Car c, Car o) => o.view.bicycle && (!c.view.bicycle || (c.view.electric && !o.view.electric));

    const float PassMargin = .35f, PassLimit = 1.05f;   // side clearance when passing a bicycle; how far left of the lane centre to go
    const float BikeSqueezeLimit = 1.45f;   // how far right of the lane's middle a bicycle squeezes past one waiting to turn

    // c has stood a few seconds behind something. If that's stalled — a vehicle stopped a while that isn't queueing
    // (nobody stopped just in front of it, not at the stop line, nor at a crosswalk), or the player standing in the lane —
    // pull out and go round it: inside the lane if there's room beside it (a scooter or bicycle past a car), else in the
    // lane beside on the left (the oncoming one too, when nothing is coming for a good way), else on the right.
    void TryPass(Car c, Car blocker, float blockerGap)
    {
        var sg = network.segments[c.seg];
        // what to go round: its tail and nose (along our lane), how far it reaches across (lo … hi, from our lane's centre)
        bool haveV = blocker != null && blocker.speed < .3f && blocker.stillTime > 4f && blockerGap - c.halfLen - blocker.halfLen < 8f;
        float vRear = 0f, vFront = 0f, vLo = 0f, vHi = 0f;
        if (haveV) { vRear = blocker.s - blocker.halfLen; vFront = blocker.s + blocker.halfLen; vLo = blocker.lateral - blocker.halfW; vHi = blocker.lateral + blocker.halfW; }
        bool haveP = false;
        float pRear = 0f, pFront = 0f, pLo = 0f, pHi = 0f;
        if (playerTr && playerStill > 2f)
        {
            float rx = playerPos.x - c.pos.x, rz = playerPos.z - c.pos.z;
            float ahead = rx * c.fwd.x + rz * c.fwd.z, side = rx * c.fwd.z - rz * c.fwd.x;
            float cosA = Mathf.Abs(playerFwd.x * c.fwd.x + playerFwd.z * c.fwd.z), sinA = Mathf.Abs(playerFwd.x * c.fwd.z - playerFwd.z * c.fwd.x);
            float hw = sinA * 1f + cosA * .4f, hl = cosA * 1f + sinA * .4f, lat = c.lateral + side;
            if (ahead > 0f && Mathf.Abs(side) < c.halfW + hw + 1.5f)
            { haveP = true; pRear = c.s + ahead - hl; pFront = c.s + ahead + hl; pLo = lat - hw; pHi = lat + hw; }
        }
        bool pNear = haveP && pRear - (c.s + c.halfLen) < 8f && pLo < c.lateral + c.halfW + .3f && pHi > c.lateral - c.halfW - .3f;
        float front, lo, hi;
        bool withV = haveV, withP = false;
        if (haveV && pNear && pRear < vFront + 8f && vRear < pFront + 8f)   // both, close together: round the two
        { front = Mathf.Max(vFront, pFront); lo = Mathf.Min(vLo, pLo); hi = Mathf.Max(vHi, pHi); withP = true; }
        else if (haveV && (!pNear || vRear < pRear)) { front = vFront; lo = vLo; hi = vHi; }
        else if (pNear) { front = pFront; lo = pLo; hi = pHi; withV = false; withP = true; }
        else return;
        float passUntil = front + c.halfLen + 2.5f;
        // room to get back in past it: not near the end of the lane (the junction), no crosswalk on the way, nothing
        // standing just in front of it (then it's a queue, or the player again)
        float need = passUntil + c.halfLen + 4f;
        if (need > sg.length - 4f) return;
        if (sg.crosswalks != null)
            for (int k = 0; k < sg.crosswalks.Length; k++)
                if (sg.crosswalkS[k] > c.s - c.halfLen && sg.crosswalkS[k] < need + 4f) return;
        foreach (var o in cars)
        {
            if (!o.active || o == c || (withV && o == blocker) || o.seg != c.seg) continue;
            if (o.s - o.halfLen < front - .5f || o.s - o.halfLen > need) continue;
            if (Mathf.Abs(o.lateral - c.baseLateral) > c.halfW + o.halfW + .2f) continue;   // to one side (a bicycle at the edge)
            return;
        }
        if (haveP && !withP && pRear > front - .5f && pRear < need) return;
        var around = withV ? blocker : null;
        // inside the lane beside it (narrow vehicles); a little over the line on the left, onto the shoulder on the right
        float tl = lo - c.halfW - .35f, tr = hi + c.halfW + .35f;
        // a cycle lane beside a divider or dedicated track: stay strictly inside it, never cutting into the car lane
        float bikeLeft = BikeLeftLimit(c, sg);
        bool onCycleTrack = c.view.bicycle && c.bikeShift > 1.5f;
        bool divider = bikeLeft > TrafficNetwork.NoBikeLeft || onCycleTrack;
        float trackLeft = bikeLeft > TrafficNetwork.NoBikeLeft ? bikeLeft - c.halfW : c.bikeShift - .95f;
        float leftLim = divider ? trackLeft : -2.05f, rightLim = divider ? c.bikeShift + 1.6f : 2.2f;
        if (c.view.bicycle && EngineeringLane(c.seg, c.s))
        {
            leftLim = c.bikeShift + EngBikeMin - c.halfW;
            rightLim = c.bikeShift + EngBikeMax + c.halfW;
        }
        if (tl - c.halfW > leftLim && Go(c, tl, passUntil, around)) return;
        if (tr + c.halfW < rightLim && Go(c, tr, passUntil, around)) return;
        if (divider) return;
        // the lane beside
        if (SideLane(c, true, passUntil, out float t) && t + c.halfW < lo - .3f && Go(c, t, passUntil, around)) return;
        if (SideLane(c, false, passUntil, out t) && t - c.halfW > hi + .3f && Go(c, t, passUntil, around)) return;
    }

    // Motor vehicles held up behind a moving slow vehicle (e.g. bicycles) pull into a clear left lane to overtake,
    // breaking up long rolling queues without reducing total traffic count.
    void TryOvertakeSlow(Car c, Car blocker)
    {
        var sg = network.segments[c.seg];
        float vPass = Mathf.Max(c.speed + 2.5f, Desired(c, c.seg));
        float relV = Mathf.Max(1.5f, vPass - blocker.speed);
        float overtakeTime = Mathf.Clamp((blocker.s - c.s + blocker.halfLen + c.halfLen + 4f) / relV, 1.2f, 4f);
        float passUntil = blocker.s + blocker.speed * overtakeTime + blocker.halfLen + c.halfLen + 3f;
        if (passUntil + c.halfLen + 6f > sg.length) return;
        if (sg.crosswalks != null)
            for (int k = 0; k < sg.crosswalks.Length; k++)
                if (sg.crosswalkS[k] > c.s - c.halfLen && sg.crosswalkS[k] < passUntil + 6f) return;
        if (!SideLane(c, true, passUntil, out float target)) return;
        float bLeft = blocker.lateral - blocker.halfW;
        if (target + c.halfW >= bLeft - .35f) return;
        if (Go(c, target, passUntil, blocker)) c.blockedTime = 0f;
    }

    bool Go(Car c, float target, float passUntil, Car around)
    {
        if (!PassClear(c, target, passUntil, around)) return false;
        c.passing = true; c.passTarget = target; c.passUntil = passUntil; c.passSeg = c.seg; c.passAround = around; c.passStart = Time.time;
        return true;
    }

    // the lane beside ours (left or right) all the way from our tail to past passUntil: its offset from our lane's centre
    bool SideLane(Car c, bool left, float passUntil, out float target)
    {
        target = 0f;
        var table = left ? passLeft[c.seg] : passRight[c.seg];
        if (table == null || table.Length == 0) return false;
        int k0 = Mathf.Clamp(Mathf.FloorToInt((c.s - c.halfLen) / PassStep), 0, table.Length - 1);
        int k1 = Mathf.Clamp(Mathf.CeilToInt((passUntil + c.halfLen) / PassStep), 0, table.Length - 1);
        float first = table[k0];
        if (first == 0f) return false;
        for (int k = k0; k <= k1; k++)
            if (table[k] == 0f || Mathf.Abs(table[k] - first) > .7f) return false;
        target = first;
        return true;
    }

    // nothing out there in the way: at `target` (lateral, from our lane's centre) from just behind us to a little past
    // passUntil; anything coming the other way must be well off still (it would meet us out there)
    bool PassClear(Car c, float target, float passUntil, Car around)
    {
        Vector3 right = new Vector3(c.fwd.z, 0f, -c.fwd.x);
        float bx = c.pos.x - right.x * c.lateral, bz = c.pos.z - right.z * c.lateral;   // our lane's centre, beside us
        float passLen = passUntil - c.s;
        foreach (var o in cars)
        {
            if (!o.active || o == c || o == around) continue;
            if (o.seg == c.seg && o.s < c.s && !o.passing) continue;   // behind us in our lane: it waits its turn
            float rx = o.pos.x - bx, rz = o.pos.z - bz;
            float along = rx * c.fwd.x + rz * c.fwd.z, lat = rx * right.x + rz * right.z;
            if (Mathf.Abs(lat - target) > c.halfW + o.halfW + .5f) continue;
            bool coming = o.fwd.x * c.fwd.x + o.fwd.z * c.fwd.z < 0f;
            float ahead = passLen + c.halfLen + o.halfLen + 4f + (coming ? 25f + o.speed * 5f : 0f);
            float behind = c.halfLen + o.halfLen + 3f + (coming ? 0f : o.speed * 2.5f);
            if (along > -behind && along < ahead) return false;
        }
        if (playerTr && playerStill <= 2f)
        {
            float rx = playerPos.x - bx, rz = playerPos.z - bz;
            float along = rx * c.fwd.x + rz * c.fwd.z, lat = rx * right.x + rz * right.z;
            float sp = playerVel.magnitude;
            bool coming = playerVel.x * c.fwd.x + playerVel.z * c.fwd.z < 0f;
            if (Mathf.Abs(lat - target) < c.halfW + 1f &&
                along > -(c.halfLen + 4f + (coming ? 0f : sp * 2.5f)) && along < passLen + c.halfLen + 5f + (coming ? 25f + sp * 5f : 0f))
                return false;
        }
        return true;
    }

    // For TryPass: beside each lane, every PassStep m, the nearest lane on the left (2.4–5 m over, the same way or the
    // other: an undivided road) and on the right (the same way only). A median or an island in between leaves more room
    // than that, so it doesn't count; junctions (connections) neither.
    void BuildPassTable()
    {
        var segs = network.segments;
        int n = segs.Length;
        passLeft = new float[n][]; passRight = new float[n][];
        var lo = new Vector2[n]; var hi = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            lo[i] = new Vector2(float.MaxValue, float.MaxValue); hi[i] = new Vector2(float.MinValue, float.MinValue);
            foreach (var q in segs[i].p) { lo[i] = Vector2.Min(lo[i], new Vector2(q.x, q.z)); hi[i] = Vector2.Max(hi[i], new Vector2(q.x, q.z)); }
        }
        for (int i = 0; i < n; i++)
        {
            var sg = segs[i];
            int count = sg.connection || sg.p.Length < 2 ? 0 : Mathf.FloorToInt(sg.length / PassStep) + 1;
            passLeft[i] = new float[count]; passRight[i] = new float[count];
            int hint = 0;
            for (int k = 0; k < count; k++)
            {
                Vector3 p = TrafficNetwork.Sample(sg.p, sg.d, Mathf.Min(k * PassStep, sg.length), ref hint, out Vector3 dir);
                dir.y = 0f; dir.Normalize();
                var right = new Vector3(dir.z, 0f, -dir.x);
                float bestL = 0f, bestR = 0f;
                for (int j = 0; j < n; j++)
                {
                    if (j == i || segs[j].connection) continue;
                    if (p.x < lo[j].x - 6f || p.x > hi[j].x + 6f || p.z < lo[j].y - 6f || p.z > hi[j].y + 6f) continue;
                    var q = segs[j].p;
                    for (int m = 0; m + 1 < q.Length; m++)
                    {
                        Vector3 dj = q[m + 1] - q[m]; dj.y = 0f;
                        float len = dj.magnitude;
                        if (len < .01f) continue;
                        dj /= len;
                        float par = dj.x * dir.x + dj.z * dir.z;
                        if (Mathf.Abs(par) < .9f) continue;
                        Vector3 o = ClosestOnSegment(p, q[m], q[m + 1]) - p;
                        if (Mathf.Abs(o.x * dir.x + o.z * dir.z) > 1.5f) continue;
                        float lat = o.x * right.x + o.z * right.z;
                        if (Mathf.Abs(lat) < 2.4f || Mathf.Abs(lat) > 5f) continue;
                        if (lat < 0f) { if (bestL == 0f || lat > bestL) bestL = lat; }
                        else if (par > 0f && (bestR == 0f || lat < bestR)) bestR = lat;
                    }
                }
                passLeft[i][k] = bestL; passRight[i][k] = bestR;
            }
        }
    }

    // the speed this vehicle would like on a segment: the road's, or a bicycle's own limit
    float Desired(Car c, int seg)
    {
        float v = network.segments[seg].speed;
        if (c.view.maxSpeed > 0f) v = Mathf.Min(v, c.view.maxSpeed);
        return v * c.factor;
    }

    int IndexOf(Car o) { for (int i = 0; i < cars.Length; i++) if (cars[i] == o) return i; return -1; }

    // something at position p, heading f, in the way? (a box half length hl along f, half width hw)
    float Probe(Car c, float v0, Vector3 p, Vector3 f, float speed, float hl, float hw, float margin = .3f)
    {
        float rx = p.x - c.pos.x, rz = p.z - c.pos.z;
        float ahead = rx * c.fwd.x + rz * c.fwd.z;
        float look = 8f + c.speed * 3f;
        if (ahead <= 0f || ahead > look + c.halfLen + hl) return 1000f;
        float side = Mathf.Abs(rx * c.fwd.z - rz * c.fwd.x);
        float cosA = Mathf.Abs(f.x * c.fwd.x + f.z * c.fwd.z), sinA = Mathf.Abs(f.x * c.fwd.z - f.z * c.fwd.x);
        float otherLat = sinA * hl + cosA * hw, otherLong = cosA * hl + sinA * hw;
        if (side > c.halfW + otherLat + margin) return 1000f;
        float gap = ahead - c.halfLen - otherLong;
        float vLead = Mathf.Max(0f, speed * (f.x * c.fwd.x + f.z * c.fwd.z));
        return Idm(c, v0, gap, vLead);
    }

    float CrosswalkStop(Car c, float v0, int seg, float fromS, float offset)
    {
        var sg = network.segments[seg];
        if (sg.crosswalks == null) return 1000f;
        float acc = 1000f;
        for (int k = 0; k < sg.crosswalks.Length; k++)
        {
            int cw = sg.crosswalks[k];
            // people waiting to cross (a while): stop and let them, but after standing a while, go (then they wait).
            // People already walking on it are only stopped for when they're in our path (the probe above), so a stream
            // of people on a wide crosswalk doesn't hold every lane.
            if (!(crosswalkWaiting[cw] && c.stillTime < 6f)) continue;
            float d = offset + sg.crosswalkS[k] - fromS - c.halfLen - .8f;
            if (d < -.5f || d > 40f) continue;
            if (c.speed * c.speed / (2f * 6f) > d + .5f) continue;   // too late to stop: drive on
            acc = Mathf.Min(acc, Idm(c, v0, Mathf.Max(d, .11f), 0f));
        }
        return acc;
    }

    bool MayEnter(Car c, TrafficNetwork.Segment lane, float remain, bool seen, float distPlayer)
    {
        // The campus lane now runs to the map boundary. Keep moving through
        // the exit even when the player is following, without forming a queue.
        if (c.next < 0) return lane.sink && (lane.noScooter || !seen || distPlayer > 60f);
        float toLine = remain - c.halfLen;
        if (toLine > 60f) return true;
        float stopNeed = c.speed * c.speed / (2f * 4.5f);
        bool canStop = toLine > stopNeed - .5f || c.speed < 1f;

        if (lane.signalGroup >= 0)
        {
            LightOf(lane.node, lane.signalGroup, out var light);
            // held at the line all green long (a turn the oncoming stream never left a gap for, as out of the roundabout
            // at Daxue): the one at the front goes as the light changes, once the others have stopped, as drivers do.
            // (Else it waited for good while the queue behind it grew.)
            bool clearing = c.lead && c.speed < 1f && toLine < 3f && c.waitSince >= 0f && Time.time - c.waitSince > 10f &&
                            lights[lane.node] && lights[lane.node].Clearing(lane.signalGroup);
            if (!clearing)
            {
                if (light == TrafficLightController.Light.Red && canStop) { c.why = "red"; return false; }
                if (light == TrafficLightController.Light.Yellow && toLine > c.speed * c.speed / (2f * 3.2f)) { c.why = "yellow"; return false; }
            }
        }
        if (!canStop) return true;                                  // committed
        if (toLine > Mathf.Max(12f, c.speed * 3f)) return true;     // not there yet: decide nearer the line

        var conn = network.segments[c.next];
        float waited = c.waitSince >= 0f ? Time.time - c.waitSince : 0f;
        if (Blocked(c, conn, remain, waited)) { c.why = blockName; c.whySeg = blockSeg; return false; }
        // 右轉讓直行: a car turning right lets the bicycles and scooters by that go on beside it at the lane's right edge
        // (or coming up on that side), and a two-wheeler going on doesn't ride into a car already turning across it.
        // (Same lane, so the junction's conflicts didn't cover it: cars turned right straight through the students.)
        if (YieldsTurningRight(c, lane, conn, waited)) { c.why = "right-yield"; c.whySeg = c.next; return false; }
        if (TurnerInTheWay(c, lane, conn)) { c.why = "turning"; c.whySeg = c.next; return false; }

        // don't drive into the junction if there's no room on the far side
        int to = conn.next != null && conn.next.Length > 0 ? conn.next[0] : -1;
        if (to >= 0)
            foreach (var o in cars)
            {
                if (!o.active || o == c) continue;
                if (o.seg == to && o.s < o.halfLen + c.halfLen * 2f + 1.5f && o.speed < 1.5f
                    && !(c.view.bicycle && o.view.bicycle && Mathf.Abs(o.lateral - c.lateral) > c.halfW + o.halfW + .42f))   // bicycles: room beside it
                { c.why = "box"; return false; }
            }
        return true;
    }

    string blockName; int blockSeg;   // debugging: why the last Blocked() said yes

    // a car about to turn right off this lane, with a two-wheeler going on (not right) beside it on its right, ahead of
    // it on that side, or about to come up level with it, or one just riding into the junction from this lane
    bool YieldsTurningRight(Car c, TrafficNetwork.Segment lane, TrafficNetwork.Segment conn, float waited)
    {
        if (conn.turn != TrafficNetwork.Turn.Right || c.view.scooter || c.view.bicycle) return false;
        var segs = network.segments;
        foreach (var o in cars)
        {
            if (!o.active || o == c || !(o.view.scooter || o.view.bicycle)) continue;
            if (o.seg == c.seg)
            {
                if (o.next < 0 || segs[o.next].turn == TrafficNetwork.Turn.Right) continue;   // turning right too
                if (o.lateral - c.lateral < c.halfW * .5f) continue;   // in our line, not on our right: no one passes anyone
                float behind = c.s - c.halfLen - o.s;   // its nose behind our tail (- = level with us, or ahead)
                if (behind > Mathf.Max(3f, o.speed * 2.5f)) continue;   // still well back
                // a long stream of them on our right: after a long wait, the one behind waits for us to go round
                if (waited > 15f && behind > 0f) continue;
                return true;
            }
            if (o.s < o.halfLen + 6f && Contains(lane.next, o.seg) && segs[o.seg].turn != TrafficNetwork.Turn.Right)
                return true;   // just gone into the junction from our lane, across where we'd turn
        }
        return false;
    }

    // a two-wheeler going on (not right) off this lane, with a car from it already turning right just in front of it
    bool TurnerInTheWay(Car c, TrafficNetwork.Segment lane, TrafficNetwork.Segment conn)
    {
        if (!(c.view.scooter || c.view.bicycle) || conn.turn == TrafficNetwork.Turn.Right) return false;
        var segs = network.segments;
        foreach (var o in cars)
        {
            // the cheap tests on its place first (the vehicle kind is on another object)
            if (!o.active || o.seg < 0) continue;
            var os = segs[o.seg];
            if (!os.connection || os.turn != TrafficNetwork.Turn.Right || !(o.s < o.halfLen * 2f + 4f)) continue;
            if (o.view.scooter || o.view.bicycle) continue;
            if (Contains(lane.next, o.seg)) return true;
        }
        return false;
    }

    // value is in list (System.Array.IndexOf without the generic equality comparer)
    static bool Contains(int[] list, int value)
    {
        if (list == null) return false;
        for (int i = 0; i < list.Length; i++) if (list[i] == value) return true;
        return false;
    }

    bool Blocked(Car c, TrafficNetwork.Segment conn, float remain, float waited)
    {
        if (conn.conflicts == null) return false;
        var segs = network.segments;
        for (int k = 0; k < conn.conflicts.Length; k++)
        {
            int cs = conn.conflicts[k];
            var other = segs[cs];
            bool merge = conn.next.Length > 0 && other.next != null && other.next.Length > 0 && other.next[0] == conn.next[0];
            // bicycles running into the same lane go in side by side, not one at a time: they don't take turns with other
            // bicycles (only with cars and scooters). (The noon rush from both of 神農路's lanes into the one lane into the
            // roundabout: the inner lane's students waited the whole green while the outer lane's stream went on.)
            bool bikeMerge = merge && c.view.bicycle;
            float myClear = Mathf.Sqrt(2f * Mathf.Max(1f, remain + conn.conflictS[k] + c.halfLen) / c.accMax) + 1.2f;
            foreach (var o in cars)
            {
                if (!o.active || o == c) continue;
                if (o.seg != cs && o.next != cs) continue;   // neither on that way nor about to take it (as below, sooner)
                if (bikeMerge && o.view.bicycle)
                {
                    // Still yield if another bicycle is right at the merge point in overlapping lateral space.
                    if (o.seg != cs || Mathf.Abs(o.lateral - c.lateral) > c.halfW + o.halfW + .45f) continue;
                    float oTailCheck = conn.conflictOtherS[k] - o.s + o.halfLen, myNoseCheck = remain - c.halfLen + conn.conflictS[k];
                    if (oTailCheck < myNoseCheck - 3.5f) continue;
                    blockName = "merge"; blockSeg = cs; return true;
                }
                if (o.seg == cs)
                {
                    if (merge)
                    {
                        // both run into the same lane (the merge is at the far end): fall in behind it once its tail will
                        // be past the merge well before our nose gets there, like a zip. (Waiting until it's all the way
                        // through starved the other lane for good when one lane fed a steady stream: 神農路 into the
                        // roundabout.) Once we're in, we follow it (whoever came in first goes on).
                        float oTail = conn.conflictOtherS[k] - o.s + o.halfLen, myNose = remain - c.halfLen + conn.conflictS[k];
                        if (oTail < myNose - 3f) continue;
                        blockName = "merge"; blockSeg = cs; return true;
                    }
                    if (o.s < conn.conflictOtherS[k] + o.halfLen + 1.5f) { blockName = "inside"; blockSeg = cs; return true; }   // in the junction, not past us yet
                    continue;
                }
                if (o.next != cs || segs[o.seg].connection) continue;
                // standing behind someone else in its lane: it can't go before the one in front does, so it isn't the
                // one to wait for (waiting for it while the one in front waits for us locked whole junctions up)
                if (!o.lead && o.speed < 1.5f) continue;
                float oRemain = segs[o.seg].length - o.s - o.halfLen;
                // courtesy: someone on the smaller road has been waiting at the line a long while (longer than us): let them out
                if (other.level < conn.level && o.speed < 1.5f && segs[o.seg].signalGroup < 0 && oRemain < 3f && o.waitSince >= 0f && Time.time - o.waitSince > 10f && (c.waitSince < 0f || o.waitSince < c.waitSince) &&
                    c.speed * c.speed / (2f * 3f) < remain - c.halfLen)
                { blockName = "courtesy"; blockSeg = cs; return true; }
                if (!o.mayGo) continue;
                if (other.level > conn.level)
                {
                    // both standing at the line: whoever has waited longer goes first (else the side road starves the main one)
                    if (oRemain < 4f && o.speed < 1.5f && o.waitSince >= 0f && (c.waitSince < 0f || o.waitSince < c.waitSince))
                    { blockName = "first"; blockSeg = cs; return true; }
                    if (waited > 12f) continue;   // been waiting a long time: nose out
                    if (o.speed < .5f && o.stillTime > 2f) continue;   // it's standing (letting people cross): not coming
                    float eta = (oRemain + conn.conflictOtherS[k]) / Mathf.Max(o.speed, 1f);
                    if (oRemain < 4f || eta < myClear) { blockName = "priority"; blockSeg = cs; return true; }
                }
                else if (other.level == conn.level)
                {
                    // same rank: first come, first served
                    if (o.waitSince >= 0f && (c.waitSince < 0f || o.waitSince < c.waitSince)) { blockName = "first"; blockSeg = cs; return true; }
                    if (o.waitSince < 0f && c.waitSince < 0f && oRemain < remain - c.halfLen - 1f && oRemain < 8f) { blockName = "nearer"; blockSeg = cs; return true; }
                }
            }
        }
        return false;
    }

    // ───────────────────────── pedestrians ─────────────────────────

    // also lists, in order, the people walking on a crosswalk that the vehicles stop for this frame (UpdateCar): not
    // already held up by a stopped vehicle. Nobody on foot moves until the vehicles have, so the list holds till then.
    void UpdateCrosswalks()
    {
        for (int i = 0; i < crosswalkWaiting.Length; i++) crosswalkWaiting[i] = false;
        crossingCount = 0;
        var edges = network.pedEdges;
        foreach (var p in peds)
        {
            if (!p.active || p.view.Reacting) continue;
            int cw = edges[p.edge].crosswalk;
            if (cw < 0) continue;
            if (p.state == PedState.Wait && p.waited > 7f && network.crosswalks[cw].signalNode < 0) crosswalkWaiting[cw] = true;
            if (p.state == PedState.Walk && p.blockedTime < .3f) crossingPeds[crossingCount++] = p;
        }
    }

    // in the way ahead of the bike (treasure: people there walk slower)
    bool InFrontOfPlayer(Vector3 pos)
    {
        float dx = pos.x - playerPos.x, dz = pos.z - playerPos.z;
        float fx = playerFwd.x, fz = playerFwd.z, f = Mathf.Sqrt(fx * fx + fz * fz);
        if (f < 1e-4f) return false;
        fx /= f; fz /= f;
        float ahead = dx * fx + dz * fz, side = dx * fz - dz * fx;
        return ahead > 0f && ahead < 30f && Mathf.Abs(side) < 12f;
    }

    // Use distance along the sidewalk, since people approaching from opposite
    // directions will move to the same side when they stop to order.
    bool PedSpace(int edge, float t, Ped self, float spacing = 2f)
    {
        foreach (var other in peds)
            if (other != self && other.active && other.edge == edge && Mathf.Abs(other.t - t) < spacing)
                return false;
        return true;
    }

    bool SpawnPed(Ped p, bool initial)
    {
        if (pedEdgeIds.Length == 0) return false;
        var edges = network.pedEdges;
        int balance = 0;
        bool buying = Mathf.Abs(playerPos.x) < 75f && playerPos.z > DachiSouth - 30f
            && playerPos.z < DachiNorth + 55f && Rand() < (freeRide ? .2f : .5f);
        if (buying)
            foreach (var other in peds)
                if (other.active && LunchFront(other.pos)) balance += other.pos.x > 0f ? 1 : -1;
        // A short preferential search, then normal walking routes if a side is
        // out of range or visible. Never materialise people on a crossing.
        int preferred = buying ? (initial ? 24 : 10) : 0;
        for (int attempt = 0; attempt < preferred + (initial ? 40 : 6); attempt++)
        {
            int e = pedEdgeIds[PickCum(pedEdgeCum, Rand() * pedEdgeCum[pedEdgeCum.Length - 1])];
            var ed = edges[e];
            float t = Rand(.5f, ed.length - .5f);
            int hint = 0;
            Vector3 pos = TrafficNetwork.Sample(ed.p, ed.d, t, ref hint, out Vector3 tangent);
            bool shop = ed.shopSide != Vector3.zero && LunchFront(pos) && t > 2f && t < ed.length - 2f;
            if (attempt < preferred && (!shop || (attempt < preferred / 2 && balance * pos.x > 0f))) continue;
            float dist = FlatDist(pos, playerPos);
            if (dist > pedestrianRadius || dist < (initial ? 12f : 45f)) continue;
            if (!initial && dist < 110f && Visible(pos, 2f)) continue;
            // Cap density per sidewalk edge so all pedestrians spread evenly across nearby streets.
            int onEdge = 0, edgeCap = Mathf.Max(2, Mathf.FloorToInt(ed.length / 8f));
            foreach (var other in peds) if (other.active && other.edge == e) onEdge++;
            if (onEdge >= edgeCap) continue;
            if (!PedSpace(e, t, p, freeRide ? 4f : 2f)) continue;
            p.edge = e; p.t = t; p.hint = hint;
            p.dir = Rand() < .5f ? 1 : -1;
            p.fromNode = p.dir > 0 ? ed.a : ed.b;
            p.lastEdge = -1;
            p.baseSpeed = Rand(1.05f, 1.5f);
            p.speed = p.baseSpeed;
            p.offset = Rand(-.6f, .85f) * ed.halfWidth;
            p.state = PedState.Walk; p.timer = 0f; p.waited = 0f; p.browseCooldown = Rand(5f, 30f);
            p.blockedTime = p.dodgeTime = 0f;
            if (buying && shop && Rand() < .45f)
            {
                p.state = PedState.Browse;
                p.timer = Rand(3f, 15f);
                p.speed = 0f;
                p.offset = ShopOffset(ed, tangent * p.dir);
            }
            p.active = true;
            if (p.view.hairLong) p.view.hairLong.SetActive(Rand() < .45f);
            p.tr.localScale = Vector3.one * Rand(.93f, 1.07f);
            Recolour(p.view.colorSlots);
            p.view.gameObject.SetActive(true);
            PlacePed(p, true, 0f);
            return true;
        }
        return false;
    }

    // Stand on the shop side of the walking strip, inside the parked bikes.
    static float ShopOffset(TrafficNetwork.PedEdge edge, Vector3 forward)
        => Mathf.Sign(forward.z * edge.shopSide.x - forward.x * edge.shopSide.z) * edge.halfWidth * .72f;

    void PlacePed(Ped p, bool snap, float dt)
    {
        var ed = network.pedEdges[p.edge];
        Vector3 c = TrafficNetwork.Sample(ed.p, ed.d, p.t, ref p.hint, out Vector3 dir);
        Vector3 f = dir * p.dir; f.y = 0f;
        if (f.sqrMagnitude < 1e-4f) f = p.fwd;
        f.Normalize();
        Vector3 right = new Vector3(f.z, 0f, -f.x);
        p.pos = c + right * p.offset;
        Vector3 look = f;
        if (p.state == PedState.Browse && ed.shopSide != Vector3.zero) look = ed.shopSide;
        p.fwd = f;
        var rot = Quaternion.LookRotation(look);
        p.yieldOffset = MakeWay(p.pos, p.yieldOffset, true, snap);
        p.tr.SetPositionAndRotation(p.pos + p.yieldOffset, snap ? rot : Quaternion.Slerp(p.tr.rotation, rot, Mathf.Min(1f, dt * 6f)));
    }

    void UpdatePed(Ped p, int index, float dt)
    {
        float dist = FlatDist(p.pos, playerPos);
        // in view: tested only when far enough off for it to matter
        if ((dist > pedestrianRadius + 20f && !Visible(p.pos, 2f)) || dist > pedestrianRadius + 80f) { p.active = false; p.view.gameObject.SetActive(false); SpawnPed(p, false); return; }

        var edges = network.pedEdges;
        var ed = edges[p.edge];
        float moving = 0f;
        switch (p.state)
        {
            case PedState.Browse:
                p.timer -= dt;
                if (LunchFront(p.pos))
                    p.offset = Mathf.MoveTowards(p.offset, ShopOffset(ed, p.fwd), dt * .8f);
                if (p.timer <= 0f) p.state = PedState.Walk;
                break;
            case PedState.Wait:
                p.waited += dt;
                p.timer -= dt;
                if (p.timer <= 0f && MayCross(p, ed)) { p.state = PedState.Walk; p.speed = p.baseSpeed * 1.3f; }
                break;
            default:
                float want = ed.crosswalk >= 0 ? p.baseSpeed * 1.3f : p.baseSpeed;
                if (PlayerStats.PedestrianSpeedFactor < 1f && InFrontOfPlayer(p.pos)) want *= PlayerStats.PedestrianSpeedFactor;   // treasure
                float free = PedFree(p, index);
                float v = Mathf.Min(want, free);
                if (p.blockedTime > 1f)
                {
                    float target = -p.blockSide * ed.halfWidth * 1.3f;
                    p.offset = Mathf.MoveTowards(p.offset, target, dt * .9f);
                    if (Mathf.Abs(p.offset - target) < .05f) p.blockSide = -p.blockSide;   // still in the way: try the other side
                }
                else if (p.dodgeTime > .25f)
                {
                    // Someone standing or approaching in the way: side-step smoothly inside the sidewalk bounds.
                    float target = Mathf.Clamp(-p.dodgeSide * ed.halfWidth * 1.1f, -ed.halfWidth * 1.15f, ed.halfWidth * 1.15f);
                    p.offset = Mathf.MoveTowards(p.offset, target, dt * 1.25f);
                    if (Mathf.Abs(p.offset - target) < .05f) p.dodgeSide = -p.dodgeSide;
                }
                p.speed = Mathf.MoveTowards(p.speed, v, dt * 3f);
                p.t += p.speed * dt * p.dir;
                moving = p.speed;
                if (ed.shopSide != Vector3.zero && ed.crosswalk < 0)
                {
                    p.browseCooldown -= p.speed * dt;
                    if (p.browseCooldown <= 0f)
                    {
                        bool lunch = LunchFront(p.pos) && p.t > 2f && p.t < ed.length - 2f;
                        bool onStrip = p.pos.z >= DachiSouth && p.pos.z <= DachiNorth && Mathf.Abs(p.pos.x) < 17f;
                        bool stop = lunch || (!onStrip && Rand() < .5f);
                        if (stop && !PedSpace(p.edge, p.t, p, 1.8f))
                        {
                            // Continue to the next free stretch instead of stacking up.
                            p.browseCooldown = Rand(1.5f, 3f);
                        }
                        else if (stop)
                        {
                            p.state = PedState.Browse;
                            p.timer = lunch ? Rand(8f, 18f) : Rand(2f, 6f);
                            p.browseCooldown = lunch ? Rand(15f, 28f) : Rand(25f, 90f);
                            p.speed = 0f;
                        }
                        else p.browseCooldown = onStrip ? Rand(4f, 10f) : Rand(25f, 90f);
                    }
                }
                if (p.t <= 0f || p.t >= ed.length) ArriveAtNode(p);
                break;
        }
        PlacePed(p, false, dt);
        p.view.Animate(moving, dt);
    }

    void ArriveAtNode(Ped p)
    {
        var edges = network.pedEdges;
        var ed = edges[p.edge];
        int node = p.dir > 0 ? ed.b : ed.a;
        var nd = network.pedNodes[node];
        // a dead end (into the campus, along a side street): out of sight, they've gone in somewhere; else they turn round
        if (nd.edges.Length == 1 && FlatDist(p.pos, playerPos) > 25f && !Visible(p.pos, 2f))
        {
            p.active = false; p.view.gameObject.SetActive(false); SpawnPed(p, false);
            return;
        }
        // pick the way on: not straight back unless it's a dead end; crossing the road now and then
        float sum = 0f;
        foreach (int e in nd.edges) sum += PedWeight(p, e);
        int pick = p.edge;
        if (sum > 0f)
        {
            float r = Rand() * sum;
            foreach (int e in nd.edges) { r -= PedWeight(p, e); if (r <= 0f) { pick = e; break; } }
        }
        p.lastEdge = p.edge;
        p.edge = pick;
        var ne = edges[pick];
        p.dir = ne.a == node ? 1 : -1;
        p.t = p.dir > 0 ? 0f : ne.length;
        p.hint = p.dir > 0 ? 0 : ne.p.Length - 2;
        p.fromNode = node;
        if (ne.crosswalk >= 0)
        {
            p.state = PedState.Wait; p.waited = 0f; p.timer = Rand(.2f, 1.5f); p.speed = 0f;
            p.offset = PickCrosswalkWaitOffset(p, pick, ne.halfWidth);
        }
        else if (ed.crosswalk >= 0 || Mathf.Abs(p.offset) > ne.halfWidth) p.offset = Rand(-.6f, .85f) * ne.halfWidth;
    }

    // Spread pedestrians waiting at the same crosswalk edge across its width instead of stacking on one spot.
    float PickCrosswalkWaitOffset(Ped self, int edge, float halfWidth)
    {
        float best = Rand(-.8f, .8f) * halfWidth;
        float bestClear = -1f;
        for (int k = 0; k < 5; k++)
        {
            float cand = Mathf.Lerp(-.85f, .85f, k / 4f) * halfWidth + Rand(-.1f, .1f) * halfWidth;
            float minGap = 99f;
            foreach (var o in peds)
            {
                if (o == self || !o.active || o.edge != edge || o.dir != self.dir || o.state != PedState.Wait) continue;
                minGap = Mathf.Min(minGap, Mathf.Abs(o.offset - cand));
            }
            if (minGap > bestClear) { bestClear = minGap; best = cand; }
        }
        return Mathf.Clamp(best, -halfWidth, halfWidth);
    }

    float PedWeight(Ped p, int e)
    {
        var ne = network.pedEdges[e];
        if (ne.freeOnly && !freeRide) return 0f;
        if (e == p.edge) return network.pedNodes[p.dir > 0 ? network.pedEdges[p.edge].b : network.pedEdges[p.edge].a].edges.Length == 1 ? 1f : .02f;
        if (ne.crosswalk >= 0) return (p.lastEdge >= 0 && network.pedEdges[p.lastEdge].crosswalk >= 0 ? .05f : .45f) * Mathf.Sqrt(WalkWeight(ne.busy));
        return WalkWeight(ne.busy);
    }

    // how fast can this person walk without bumping into someone or something
    float PedFree(Ped p, int index)
    {
        float v = 10f;
        bool blocked = false, dodge = false;
        foreach (var o in peds)
        {
            if (!o.active || o == p) continue;
            float rx = o.pos.x - p.pos.x, rz = o.pos.z - p.pos.z;
            float ahead = rx * p.fwd.x + rz * p.fwd.z;
            if (ahead <= 0f || ahead > 1.8f) continue;
            float side = rx * p.fwd.z - rz * p.fwd.x;   // + = on our right
            if (Mathf.Abs(side) > .7f) continue;
            float ov = o.state == PedState.Walk ? o.speed : 0f;
            // Approaching from the opposite direction: keep moving and gently step right to pass cleanly.
            if (p.fwd.x * o.fwd.x + p.fwd.z * o.fwd.z < .2f && ov > .3f)
            {
                if (Mathf.Abs(side) < .65f) { dodge = true; p.dodgeSide = -1; }
                continue;
            }
            if (ahead > 1.4f || Mathf.Abs(side) > .6f) continue;
            v = Mathf.Min(v, ahead < .85f ? Mathf.Min(ov, .2f) : ov + .1f);
            // Someone standing or slower ahead: step round them cleanly.
            if (o.state != PedState.Walk || o.speed < p.baseSpeed * .85f) { dodge = true; p.dodgeSide = side >= 0f ? 1 : -1; }
        }
        for (int k = 0; k < roadCount; k++)   // the vehicles on the road (Update), in order
        {
            var c = roadCars[k];
            float rx = p.pos.x - c.pos.x, rz = p.pos.z - c.pos.z;
            // out of reach: where this person will be (1.2 m on) can't be in the box below (its corner is under
            // halfLen + halfW + .5 + .5 from the middle; fwd vectors are flat unit ones), with a metre to spare
            float reach = c.halfLen + c.halfW + 3.2f;
            if (rx * rx + rz * rz > reach * reach) continue;
            float along = rx * c.fwd.x + rz * c.fwd.z, side = rx * c.fwd.z - rz * c.fwd.x;
            // where this person will be in a moment, in the car's frame
            float nx = rx + p.fwd.x * 1.2f, nz = rz + p.fwd.z * 1.2f;
            float nAlong = nx * c.fwd.x + nz * c.fwd.z, nSide = nx * c.fwd.z - nz * c.fwd.x;
            bool inNow = Mathf.Abs(along) < c.halfLen + .4f && Mathf.Abs(side) < c.halfW + .4f;
            bool inNext = Mathf.Abs(nAlong) < c.halfLen + .5f && Mathf.Abs(nSide) < c.halfW + .5f;
            if (inNext && !inNow)
            {
                v = 0f;
                // a vehicle stopped across the crosswalk: step round it (the side of our path it isn't on)
                if (c.speed < .5f)
                {
                    float rx2 = c.pos.x - p.pos.x, rz2 = c.pos.z - p.pos.z;
                    p.blockSide = rx2 * p.fwd.z - rz2 * p.fwd.x > 0f ? 1 : -1;
                    blocked = true;
                }
            }
        }
        if (playerTr)
        {
            float rx = playerPos.x - p.pos.x, rz = playerPos.z - p.pos.z;
            float ahead = rx * p.fwd.x + rz * p.fwd.z, side = rx * p.fwd.z - rz * p.fwd.x;
            if (ahead > 0f && ahead < 2.2f && Mathf.Abs(side) < 1f)
            {
                v = 0f;
                // the player standing in the way: walk round (not while it's moving: it may be about to go)
                if (playerStill > .5f) { dodge = true; p.dodgeSide = side > 0f ? 1 : -1; }
            }
        }
        p.blockedTime = blocked ? p.blockedTime + Time.deltaTime : 0f;
        p.dodgeTime = dodge ? p.dodgeTime + Time.deltaTime : 0f;
        return v;
    }

    bool MayCross(Ped p, TrafficNetwork.PedEdge ed)
    {
        var cw = network.crosswalks[ed.crosswalk];
        if (cw.signalNode >= 0)
        {
            var tl = cw.signalNode < lights.Length ? lights[cw.signalNode] : null;
            if (tl)
            {
                // only step off while there's time to get across before the cars get green (神農路 is 27 m kerb to kerb)
                if (cw.roadGroup == 0)
                    return tl.MainRoad == TrafficLightController.Light.Red && tl.CrossStreet == TrafficLightController.Light.Green && tl.TimeLeftInPhase > 9f;
                return tl.CrossStreet == TrafficLightController.Light.Red && tl.MainRoad == TrafficLightController.Light.Green && tl.TimeLeftInPhase > 12f;
            }
        }
        // no signal: wait until nothing is coming (after a while, cars that can still stop will stop)
        Vector3 a = ed.p[0], b = ed.p[ed.p.Length - 1];
        for (int k = 0; k < roadCount; k++)   // the vehicles on the road (Update), in order
        {
            var c = roadCars[k];
            float d = DistToSegment(c.pos, a, b);
            if (d < c.halfLen + 1.5f) return false;   // on it
            // a vehicle has been held up here a while: let it go first (unless we've been waiting even longer)
            if (c.speed < .8f && c.stillTime > 6f && d < c.halfLen + 10f && p.waited < 30f) return false;
            if (d > 60f || c.speed < .8f) continue;
            Vector3 to = ClosestOnSegment(c.pos, a, b) - c.pos;
            if (to.x * c.fwd.x + to.z * c.fwd.z <= 0f) continue;   // going away
            float need = p.waited > 7f ? c.speed * c.speed / (2f * 4f) + c.halfLen + 3f : 6f + c.speed * 3.5f;
            if (d < need) return false;
        }
        if (playerTr && playerVel.sqrMagnitude > 1f)
        {
            float d = DistToSegment(playerPos, a, b);
            Vector3 to = ClosestOnSegment(playerPos, a, b) - playerPos;
            if (d < 25f && to.x * playerVel.x + to.z * playerVel.z > 0f) return false;
        }
        return true;
    }

    static Vector3 ClosestOnSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a; ab.y = 0f;
        float t = Mathf.Clamp01(((p.x - a.x) * ab.x + (p.z - a.z) * ab.z) / Mathf.Max(1e-4f, ab.sqrMagnitude));
        return a + ab * t;
    }

    static float DistToSegment(Vector3 p, Vector3 a, Vector3 b) => FlatDist(p, ClosestOnSegment(p, a, b));

    // ───────────────────────── editor view ─────────────────────────

    void OnDrawGizmosSelected()
    {
        if (!network) return;
        foreach (var s in network.segments)
        {
            Gizmos.color = s.connection ? new Color(1f, .8f, .2f) : s.signalGroup >= 0 ? new Color(1f, .3f, .3f) : new Color(.2f, .8f, 1f);
            for (int i = 0; i + 1 < s.p.Length; i++) Gizmos.DrawLine(s.p[i] + Vector3.up * .3f, s.p[i + 1] + Vector3.up * .3f);
            if (!s.connection && s.p.Length > 1)
            {
                Vector3 e = s.p[s.p.Length - 1] + Vector3.up * .3f, d = (s.p[s.p.Length - 1] - s.p[s.p.Length - 2]).normalized;
                Gizmos.DrawLine(e, e - d * 1.2f + new Vector3(d.z, 0f, -d.x) * .6f);
            }
        }
        Gizmos.color = new Color(.4f, 1f, .4f);
        foreach (var e in network.pedEdges)
        {
            if (e.crosswalk >= 0) Gizmos.color = Color.white; else Gizmos.color = new Color(.4f, 1f, .4f);
            for (int i = 0; i + 1 < e.p.Length; i++) Gizmos.DrawLine(e.p[i] + Vector3.up * .2f, e.p[i + 1] + Vector3.up * .2f);
        }
    }
}
