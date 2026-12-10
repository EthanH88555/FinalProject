using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Drops treasures from the current level's pool on the road now and then (on the NPC traffic lanes, a fair way from the
/// player), shows them on the minimap and gives them to the player who rides through one. A level's treasures only drop
/// while that level is played. Treasures with a level-start drop chance (成績單) don't drop that way: when their level
/// starts, one roll decides whether one drops (once); it is moved near the player instead of taken away when left behind.
/// Also counts the treasure timers down (TreasureInventory.Tick).
///
/// Like the pause menu it doesn't need to be placed in the scene: in any scene with a MotorcycleController the prefab
/// Assets/Resources/TreasureSystem.prefab (this + TreasureHUD, made by Tools → 寶物 → 建立寶物資料與道具) is spawned.
/// No physics queries, no allocation per frame.
/// </summary>
public class TreasureDrops : MonoBehaviour
{
    [SerializeField] TreasurePickup pickupPrefab;
    [SerializeField] Sprite markerSprite;           // round dot for the minimap

    [Header("掉落")]
    [SerializeField] bool dropsEnabled = false;     // temporarily hide road treasures (the level-start drop still happens)
    [SerializeField] int maxOnMap = 3;
    [SerializeField] float firstDropDelay = 8f;
    [SerializeField] Vector2 dropInterval = new(20f, 40f);   // seconds between drops
    [SerializeField] float minDistance = 60f, maxDistance = 170f;   // from the player
    [SerializeField] float removeDistance = 280f;    // left this far behind: taken away (another drops later)
    [SerializeField] float minSpacing = 50f;         // between treasures on the map
    [SerializeField] float pickupRadius = 2.2f;

    public static TreasureDrops Instance { get; private set; }

    Transform player;
    Rigidbody playerRb;
    TrafficNetwork network;
    int[] lanes = new int[0];
    readonly List<int> nearLanes = new();
    readonly List<float> nearEnd = new();   // running total of their lengths, for picking a spot evenly
    TreasurePickup[] pickups = new TreasurePickup[0];
    RectTransform[] markers = new RectTransform[0];
    Image[] markerDots = new Image[0];
    Minimap minimap;
    float timer;
    readonly List<TreasureData> onMap = new();
    readonly List<TreasureData> levelStartPool = new();
    TreasureData pendingDrop;    // won the level-start roll, waiting to be placed
    float pendingTimer;

    // ───────── automatic spawning ─────────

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
        if (FindAnyObjectByType<MotorcycleController>() == null || FindAnyObjectByType<TreasureDrops>() != null) return;
        var prefab = Resources.Load<TreasureDrops>("TreasureSystem");
        if (prefab != null) Instantiate(prefab).name = "TreasureSystem";
    }

    // ───────── setup ─────────

    void Awake() => Instance = this;

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void OnEnable()
    {
        TreasureInventory.Changed += RemoveOwned;
        GameProgress.LevelChanged += OnLevelChanged;
        GameProgress.LevelStarted += RollLevelStart;
    }

    void OnDisable()
    {
        TreasureInventory.Changed -= RemoveOwned;
        GameProgress.LevelChanged -= OnLevelChanged;
        GameProgress.LevelStarted -= RollLevelStart;
    }

    void Start()
    {
        var bike = FindAnyObjectByType<MotorcycleController>();
        if (bike) { player = bike.transform; playerRb = bike.GetComponent<Rigidbody>(); }
        var traffic = FindAnyObjectByType<TrafficSystem>();
        if (traffic) network = traffic.Network;
        minimap = FindAnyObjectByType<Minimap>();

        CollectLanes();
        pickups = new TreasurePickup[Mathf.Max(0, maxOnMap)];
        markers = new RectTransform[pickups.Length];
        markerDots = new Image[pickups.Length];
        for (int i = 0; i < pickups.Length; i++)
        {
            if (pickupPrefab)
            {
                pickups[i] = Instantiate(pickupPrefab, transform);
                pickups[i].name = "TreasurePickup_" + i;
                pickups[i].Hide();
            }
            markers[i] = MakeMarker(i);
        }
        timer = firstDropDelay;
        if (GameProgress.InLevel) RollLevelStart();
        if (!player) Debug.LogWarning("寶物：場景裡找不到 MotorcycleController，不會掉寶物。");
        if (lanes.Length == 0) Debug.LogWarning("寶物：找不到車流路網（Traffic 物件），不會掉寶物。");
    }

    // every lane between junctions that stays on the map (not the junction paths, not the lanes running off the edge)
    void CollectLanes()
    {
        if (!network) return;
        var list = new List<int>();
        for (int i = 0; i < network.segments.Length; i++)
        {
            var s = network.segments[i];
            if (s.connection || s.sink || s.length < 20f || s.p == null || s.p.Length < 2) continue;
            list.Add(i);
        }
        lanes = list.ToArray();
    }

    RectTransform MakeMarker(int i)
    {
        if (!minimap || !minimap.Window || !markerSprite) return null;
        var rt = new GameObject("TreasureMarker_" + i, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.gameObject.layer = 5;
        rt.SetParent(minimap.Window, false);
        var arrow = minimap.Window.Find("Player");
        if (arrow) rt.SetSiblingIndex(arrow.GetSiblingIndex());   // under the player's arrow
        rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f);
        rt.sizeDelta = new Vector2(30f, 30f);
        var outline = rt.gameObject.AddComponent<Image>();
        outline.sprite = markerSprite;
        outline.color = Color.white;
        outline.raycastTarget = false;
        var dot = new GameObject("Dot", typeof(RectTransform)).GetComponent<RectTransform>();
        dot.gameObject.layer = 5;
        dot.SetParent(rt, false);
        dot.anchorMin = dot.anchorMax = new Vector2(.5f, .5f);
        dot.sizeDelta = new Vector2(22f, 22f);
        var img = dot.gameObject.AddComponent<Image>();
        img.sprite = markerSprite;
        img.raycastTarget = false;
        markerDots[i] = img;
        rt.gameObject.SetActive(false);
        return rt;
    }

    // ───────── every frame ─────────

    void Update()
    {
        TreasureInventory.Tick(Time.deltaTime);
        if (!player) return;
        Vector3 pp = playerRb ? playerRb.position : player.position;

        for (int i = 0; i < pickups.Length; i++)
        {
            var pk = pickups[i];
            if (!pk || !pk.gameObject.activeSelf) continue;
            Vector3 d = pk.transform.position - pp;
            float flat = d.x * d.x + d.z * d.z;
            if (flat < pickupRadius * pickupRadius && Mathf.Abs(d.y) < 3f)
            {
                var t = pk.Treasure;
                Remove(i);
                TreasureInventory.Add(t, TreasureSource.Pickup);
            }
            else if (flat > removeDistance * removeDistance)
            {
                if (pk.Treasure.levelStartDropChance > 0f) Place(i, pk.Treasure, pp, minDistance, maxDistance);   // don't lose it
                else Remove(i);
            }
        }

        if (!GameProgress.InLevel || lanes.Length == 0) return;

        if (pendingDrop)
        {
            pendingTimer -= Time.deltaTime;
            if (pendingTimer <= 0f)
            {
                if (TryDrop(pp, minDistance, maxDistance, pendingDrop, true)) pendingDrop = null;
                else pendingTimer = 1f;   // no room yet: try again
            }
        }

        if (!dropsEnabled) return;
        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = Random.Range(dropInterval.x, dropInterval.y);
        TryDrop(pp, minDistance, maxDistance);
    }

    void LateUpdate()
    {
        if (!minimap || !minimap.Window) return;
        float r = minimap.Window.rect.width * .5f - 16f;   // ones further away wait on the rim
        for (int i = 0; i < markers.Length; i++)
        {
            var m = markers[i];
            if (!m) continue;
            var pk = pickups[i];
            bool on = pk && pk.gameObject.activeSelf;
            if (m.gameObject.activeSelf != on)
            {
                m.gameObject.SetActive(on);
                if (on && markerDots[i]) markerDots[i].color = pk.Treasure.TierColor;
            }
            if (!on) continue;
            Vector2 ui = minimap.WorldToWindow(pk.transform.position);
            if (ui.sqrMagnitude > r * r) ui = ui.normalized * r;
            m.anchoredPosition = ui;
        }
    }

    // ───────── dropping ─────────

    /// <summary>
    /// Puts a treasure on a lane between near and far metres away: the given one, or one drawn from the current
    /// level's pool. Does nothing while drops are switched off, unless forced.
    /// </summary>
    public bool TryDrop(Vector3 around, float near, float far, TreasureData item = null, bool force = false)
    {
        if (!dropsEnabled && !force) return false;

        int slot = -1;
        for (int i = 0; i < pickups.Length; i++) if (pickups[i] && !pickups[i].gameObject.activeSelf) { slot = i; break; }
        if (slot < 0 || lanes.Length == 0) return false;

        var t = item;
        if (!t)
        {
            var db = TreasureDatabase.Load();
            t = db ? db.Draw(GameProgress.Level, onMap) : null;
        }
        if (!t) return false;   // this level's pool is used up
        return Place(slot, t, around, near, far);
    }

    bool Place(int slot, TreasureData t, Vector3 around, float near, float far)
    {
        // the lanes that come within reach
        nearLanes.Clear();
        nearEnd.Clear();
        float total = 0f;
        foreach (int i in lanes)
        {
            var sg = network.segments[i];
            if (!Reaches(sg.p, around, near, far)) continue;
            total += sg.length - 10f;
            nearLanes.Add(i);
            nearEnd.Add(total);
        }
        if (nearLanes.Count == 0) return false;

        for (int attempt = 0; attempt < 40; attempt++)
        {
            float r = Random.value * total;
            int k = nearEnd.BinarySearch(r);
            if (k < 0) k = ~k;
            k = Mathf.Clamp(k, 0, nearLanes.Count - 1);
            var seg = network.segments[nearLanes[k]];
            float s = Random.Range(5f, seg.length - 5f);
            int hint = 0;
            Vector3 pos = TrafficNetwork.Sample(seg.p, seg.d, s, ref hint, out _);

            Vector3 d = pos - around; d.y = 0f;
            float dist = d.magnitude;
            if (dist < near || dist > far || TooClose(pos)) continue;

            pickups[slot].Show(t, pos + Vector3.up * .02f);
            if (!onMap.Contains(t)) onMap.Add(t);
            return true;
        }
        return false;
    }

    // some part of the polyline lies between near and far from c (flat distance)
    static bool Reaches(Vector3[] p, Vector3 c, float near, float far)
    {
        float nearest = float.MaxValue, furthest = 0f;
        for (int i = 0; i < p.Length; i++)
        {
            float dx = p[i].x - c.x, dz = p[i].z - c.z, d = dx * dx + dz * dz;
            if (d > furthest) furthest = d;
            if (i == 0) { if (d < nearest) nearest = d; continue; }
            // closest point of the piece before this point
            Vector2 a = new(p[i - 1].x - c.x, p[i - 1].z - c.z), b = new(dx, dz), ab = b - a;
            float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(-Vector2.Dot(a, ab) / ab.sqrMagnitude) : 0f;
            float m = (a + ab * t).sqrMagnitude;
            if (m < nearest) nearest = m;
        }
        return nearest < far * far && furthest > near * near;
    }

    bool TooClose(Vector3 pos)
    {
        foreach (var pk in pickups)
        {
            if (!pk || !pk.gameObject.activeSelf) continue;
            Vector3 d = pk.transform.position - pos; d.y = 0f;
            if (d.sqrMagnitude < minSpacing * minSpacing) return true;
        }
        return false;
    }

    void Remove(int i)
    {
        var pk = pickups[i];
        if (pk.Treasure) onMap.Remove(pk.Treasure);
        pk.Hide();
    }

    // got it another way (a level reward) and can't take another: take the copy off the road
    void RemoveOwned()
    {
        for (int i = 0; i < pickups.Length; i++)
            if (pickups[i] && pickups[i].gameObject.activeSelf && !TreasureInventory.CanReceive(pickups[i].Treasure)) Remove(i);
    }

    // a new level drops from its own pool: the last level's treasures leave the road
    void OnLevelChanged()
    {
        for (int i = 0; i < pickups.Length; i++)
            if (pickups[i] && pickups[i].gameObject.activeSelf) Remove(i);
        pendingDrop = null;
        timer = firstDropDelay;
    }

    // the level starts: one roll for each treasure that drops only this way (成績單: 60 %)
    void RollLevelStart()
    {
        pendingDrop = null;
        var db = TreasureDatabase.Load();
        if (!db) return;
        db.LevelStartDrops(GameProgress.Level, levelStartPool);
        foreach (var t in levelStartPool)
        {
            if (Random.value * 100f >= t.levelStartDropChance || !TreasureInventory.CanReceive(t)) continue;
            pendingDrop = t;
            pendingTimer = firstDropDelay;
            break;
        }
    }
}
