using System.Collections.Generic;
using UnityEngine;
using VertexHelper = UnityEngine.UI.VertexHelper;

/// <summary>Draw GPS in the existing circular stencil, between the rotating map and the player.</summary>
public sealed class DeliveryNavigation : UnityEngine.UI.MaskableGraphic
{
    Minimap minimap;
    Vector3 goal, player, projection;
    readonly List<Vector3> path = new(320);
    readonly List<Vector2> visible = new(64);
    int nextPoint;
    float retryAt;
    bool showing;
    DeliveryPhase? displayedPhase;

    TrafficNetwork.Segment[] lanes;
    float[] cost;
    int[] successor;
    int goalLane, goalPoint;
    int tail;   // the route points from here on lie past where the NPC network gets closest to the stop
    GameObject zone;
    Mesh zoneMesh;
    Material zoneMaterial;
    GameObject beacon;
    Material beamOuter, beamCore;
    Mesh beaconArrow;

    public static DeliveryNavigation Create(Minimap map)
    {
        var obj = new GameObject("DeliveryGPS", typeof(RectTransform), typeof(CanvasRenderer));
        obj.layer = map.Window.gameObject.layer;
        var rect = (RectTransform)obj.transform;
        rect.SetParent(map.Window, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.sizeDelta = Vector2.zero;
        rect.SetSiblingIndex(1);
        var gps = obj.AddComponent<DeliveryNavigation>();
        gps.minimap = map;
        gps.raycastTarget = false;
        return gps;
    }

    public void Refresh(Vector3 position, Vector3 forward)
    {
        var run = DeliveryRun.Instance;
        if (run == null || (run.Phase != DeliveryPhase.Playing && run.Phase != DeliveryPhase.Countdown && !run.RidingToStory && !run.WalkingToHandoff))
        {
            if (showing)
            {
                showing = false;
                if (zone) zone.SetActive(false);
                if (beacon) beacon.SetActive(false);
                SetVerticesDirty();
            }
            return;
        }
        player = position;
        // The ride to a咖 has no ground parking marker: the red line, distance and cyan beacon lead to the storefront.
        bool showZone = run.Phase != DeliveryPhase.PickupRide;
        var points = DeliveryRoute.PointsFor(run.Phase);
        var currentGoal = points[^1];
        if (!showing || displayedPhase != run.Phase || goal != currentGoal)
        {
            showing = true;
            displayedPhase = run.Phase;
            goal = currentGoal;
            path.Clear();
            path.AddRange(points);
            if (!run.WalkingToHandoff) PrepareNetwork();
            else lanes = null;
            if (showZone) ShowZone();
            else
            {
                if (zone) zone.SetActive(false);
                UpdateBeacon();
            }
            retryAt = 0;
        }
        else if (showZone && (!zone || !zone.activeSelf)) ShowZone();
        else if (!showZone && zone) zone.SetActive(false);
        float offset = Locate();
        if (offset > 11f && Time.time >= retryAt && lanes != null)
        {
            retryAt = Time.time + .75f;
            Reroute(forward);
            Locate();
        }
        if (zone)
        {
            // Keep the last stop's marker below the rider's eye line while they park.
            bool parking = DeliveryRoute.HandoffZone && !run.WalkingToHandoff;
            float height = parking ? .44f : 2.6f + .2f * Mathf.Sin(Time.unscaledTime * 3f);
            float radius = run.WalkingToHandoff ? DeliveryRoute.HandoffRadius : DeliveryRoute.Radius;
            zone.transform.localScale = new Vector3(parking ? DeliveryRoute.HalfLength : radius,height,radius);
        }
        if (beacon && beacon.activeSelf)
        {
            // Fade the column away inside the destination so it cannot cover the player's view.
            Vector3 beamOffset = player-goal;
            beamOffset.y = 0;
            float opacity = Mathf.Clamp01((beamOffset.magnitude-2.5f)/3f);
            var outer = beamOuter.color;
            var core = beamCore.color;
            outer.a = .32f*opacity;
            core.a = .95f*opacity;
            beamOuter.color = outer;
            beamCore.color = core;
        }
        SetVerticesDirty();
    }

    // Discard the travelled portion by projecting onto the path, including long straight stretches.
    float Locate()
    {
        float best = float.PositiveInfinity;
        nextPoint = 0;
        for (int i = 1; i < path.Count; i++)
        {
            Vector3 delta = path[i] - path[i - 1];
            Vector3 toPlayer = player - path[i - 1];
            delta.y = toPlayer.y = 0;
            float t = Mathf.Clamp01(Vector3.Dot(toPlayer, delta) / Mathf.Max(.001f, delta.sqrMagnitude));
            float distance = (toPlayer - t * delta).sqrMagnitude;
            if (distance >= best) continue;
            best = distance;
            projection = path[i - 1] + t * delta;
            nextPoint = i;
        }
        return Mathf.Sqrt(best);
    }

    // Compute the shortest remaining distance for every directed lane once per stage.
    // A junction turn is itself a segment, so the resulting route follows the painted curves.
    void PrepareNetwork()
    {
        var traffic = TrafficSystem.Instance;
        if (!traffic || !traffic.Network) return;
        lanes = traffic.Network.segments;
        if (cost == null || cost.Length != lanes.Length)
        {
            cost = new float[lanes.Length];
            successor = new int[lanes.Length];
        }
        // Where the route leaves the network: the stop itself, or for 資工館 (past the end of the crossroad's east
        // arm, on Ting's engineering roads) the last route point the NPC lanes still reach. A reroute follows the
        // lanes to there and then the route's own points.
        int exit = path.Count - 1;
        while (exit > 0 && NearestLane(path[exit]) > OnNetwork * OnNetwork) exit--;
        tail = Mathf.Min(exit + 1, path.Count - 1);
        // The finish circle spans one road only: prefer the lane approaching the stop,
        // even if the outbound lane is a few metres closer.
        var target = path[exit];
        var approach = (path[exit] - path[Mathf.Max(exit - 1, 0)]).normalized;
        float closest = float.PositiveInfinity;
        goalLane = -1;
        for (int i = 0; i < lanes.Length; i++)
        {
            cost[i] = float.PositiveInfinity;
            successor[i] = -1;
            var lane = lanes[i];
            for (int j = 0; j < lane.p.Length; j++)
            {
                float d = (lane.p[j] - target).sqrMagnitude;
                if (d >= closest) continue;
                Vector3 tangent = lane.p[Mathf.Min(j + 1, lane.p.Length - 1)] - lane.p[Mathf.Max(j - 1, 0)];
                if (Vector3.Dot(approach, tangent) < 0) d += 144f;
                if (d >= closest) continue;
                closest = d;
                goalLane = i;
                goalPoint = j;
            }
        }
        if (goalLane < 0) return;
        cost[goalLane] = lanes[goalLane].d[goalPoint];
        for (int pass = 0; pass < lanes.Length; pass++)
        {
            bool changed = false;
            for (int i = 0; i < lanes.Length; i++)
            {
                if (i == goalLane || lanes[i].next == null) continue;
                foreach (int next in lanes[i].next)
                {
                    float travel = lanes[i].length + cost[next];
                    if (travel >= cost[i]) continue;
                    cost[i] = travel;
                    successor[i] = next;
                    changed = true;
                }
            }
            if (!changed) break;
        }
    }

    // a route point this close to an NPC lane (flat metres) is still on the network
    const float OnNetwork = 8f;

    float NearestLane(Vector3 at)
    {
        float best = float.PositiveInfinity;
        foreach (var lane in lanes)
            foreach (var p in lane.p)
            {
                float dx = p.x - at.x, dz = p.z - at.z;
                best = Mathf.Min(best, dx * dx + dz * dz);
            }
        return best;
    }

    // distance from the player to the route past the network's end (infinite when the stop is on the network)
    float OffNetworkLeg()
    {
        var route = DeliveryRoute.PointsFor(displayedPhase ?? DeliveryPhase.Playing);
        if (tail >= route.Length - 1) return float.PositiveInfinity;
        float best = float.PositiveInfinity;
        for (int i = tail; i < route.Length; i++)
        {
            Vector3 a = route[i - 1], delta = route[i] - a, toPlayer = player - a;
            delta.y = toPlayer.y = 0;
            float t = Mathf.Clamp01(Vector3.Dot(toPlayer, delta) / Mathf.Max(.001f, delta.sqrMagnitude));
            best = Mathf.Min(best, (toPlayer - t * delta).sqrMagnitude);
        }
        return best;
    }

    void Reroute(Vector3 forward)
    {
        // Among the engineering buildings there are no lanes to follow: the line keeps showing the route there
        // (the rider sees where it runs) instead of sending them back to the end of the east arm.
        if (OffNetworkLeg() < NearestLane(player)) return;
        int start = -1, point = 0;
        float best = float.PositiveInfinity;
        for (int i = 0; i < lanes.Length; i++)
        {
            if (float.IsInfinity(cost[i])) continue;
            var p = lanes[i].p;
            for (int j = 0; j < p.Length; j++)
            {
                float d = (p[j] - player).sqrMagnitude;
                if (d >= best) continue;
                var direction = p[Mathf.Min(j + 1, p.Length - 1)] - p[Mathf.Max(0, j - 1)];
                d += 9f * (1f - Vector3.Dot(direction.normalized, forward));
                if (d >= best) continue;
                best = d;
                start = i;
                point = j;
            }
        }
        if (start < 0) return;
        path.Clear();
        // The NPCs only turn at the campus crossroads. A rider can go straight onto
        // the extension or west arm. Guide them back through the crossing first.
        Vector3 north = Quaternion.Euler(0, 20f, 0) * Vector3.forward;
        Vector3 cross = new Vector3(0, .02f, 150) + north * 383.5f;
        Vector3 local = Quaternion.Euler(0, -20f, 0) * (player - cross);
        if ((local.z > 14 && Mathf.Abs(local.x) < 18) || (local.x < -15 && Mathf.Abs(local.z) < 18))
        {
            path.Add(cross);
            start = goalLane;
            point = 0;
            float distance = float.PositiveInfinity;
            for (int j = 0; j < lanes[start].p.Length; j++)
            {
                float d = (lanes[start].p[j] - cross).sqrMagnitude;
                if (d < distance) { point = j; distance = d; }
            }
        }
        for (int lane = start; lane >= 0; lane = successor[lane])
        {
            var p = lanes[lane].p;
            int end = lane == goalLane ? goalPoint : p.Length - 1;
            int step = point <= end ? 1 : -1;
            for (int j = point; ; j += step)
            {
                path.Add(p[j]);
                if (j == end) break;
            }
            point = 0;
        }
        var route = DeliveryRoute.PointsFor(displayedPhase ?? DeliveryPhase.Playing);
        for (int i = Mathf.Clamp(tail, 0, route.Length - 1); i < route.Length; i++) path.Add(route[i]);
    }

    protected override void OnPopulateMesh(UnityEngine.UI.VertexHelper vh)
    {
        vh.Clear();
        if (!showing || !minimap) return;
        visible.Clear();
        visible.Add(Vector2.zero);
        if (nextPoint > 0) visible.Add(minimap.WorldToWindow(projection));
        float radius = rectTransform.rect.width * .5f;
        for (int i = nextPoint; i < path.Count; i++)
        {
            Vector2 point = minimap.WorldToWindow(path[i]);
            visible.Add(point);
            if (point.sqrMagnitude > (radius + 5) * (radius + 5)) break;
        }
        for (int i = 1; i < visible.Count; i++)
            Stroke(vh, visible[i - 1], visible[i], 4.4f, new Color32(255, 248, 229, 235));
        for (int i = 1; i < visible.Count; i++)
            Stroke(vh, visible[i - 1], visible[i], 2.8f, new Color32(231, 34, 54, 255));
        Vector2 tip = Vector2.ClampMagnitude(minimap.WorldToWindow(goal), radius - 62);
        var ink = new Color32(25, 27, 45, 255);
        Stroke(vh, tip, tip + Vector2.up * 25, 3f, Color.white);
        Stroke(vh, tip, tip + Vector2.up * 25, 1.5f, ink);
        RectFill(vh, tip + new Vector2(-1, 10), 22, 17, ink);
        for (int y = 0; y < 3; y++)
            for (int x = 0; x < 4; x++)
                if ((x + y) % 2 == 0)
                    RectFill(vh, tip + new Vector2(x * 5, 11 + y * 5), 5, 5, Color.white);
    }

    static void RectFill(VertexHelper vh, Vector2 p, float width, float height, Color32 tint) =>
        Quad(vh, p, p + Vector2.up * height, p + new Vector2(width, height), p + Vector2.right * width, tint);

    static void Stroke(VertexHelper vh, Vector2 a, Vector2 b, float width, Color32 tint)
    {
        Vector2 along = (b - a).normalized * width;
        Vector2 side = Vector2.Perpendicular(along);
        Quad(vh, a - along - side, a - along + side, b + along + side, b + along - side, tint);
    }

    static void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 tint)
    {
        int start = vh.currentVertCount;
        vh.AddVert(a, tint, Vector2.zero);
        vh.AddVert(b, tint, Vector2.zero);
        vh.AddVert(c, tint, Vector2.zero);
        vh.AddVert(d, tint, Vector2.zero);
        vh.AddTriangle(start, start + 1, start + 2);
        vh.AddTriangle(start, start + 2, start + 3);
    }

    // One transparent mesh. The ground halo and bright rim fade into a gently pulsing curtain.
    void ShowZone()
    {
        if (!zone)
        {
            zone = new GameObject("DeliveryFinish", typeof(MeshFilter), typeof(MeshRenderer));
            zoneMaterial = new Material(Shader.Find("Sprites/Default"));
            var renderer = zone.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = zoneMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            zoneMesh = new Mesh { name = "Finish halo" };
            zone.GetComponent<MeshFilter>().sharedMesh = zoneMesh;
        }
        // Round delivery markers and a rectangular curbside parking marker.
        bool box = DeliveryRoute.HandoffZone && displayedPhase != DeliveryPhase.FinalWalk;
        int slices = box ? 4 : 80;
        if (zoneMesh.vertexCount != slices * 5)
        {
            var vertices = new Vector3[slices * 5];
            var colors = new Color32[vertices.Length];
            var triangles = new int[slices * 4 * 6];
            for (int i = 0; i < slices; i++)
            {
                int n = i * 5;
                Vector3 radial = box
                    ? new Vector3(i < 2 ? 1 : -1, 0, i == 0 || i == 3 ? 1 : -1)
                    : Quaternion.Euler(0f, i * 360f / slices, 0f) * Vector3.forward;
                vertices[n] = radial * .65f;
                vertices[n + 1] = radial * .96f;
                vertices[n + 2] = radial;
                vertices[n + 3] = radial + Vector3.up * .34f;
                vertices[n + 4] = radial + Vector3.up * 2f;
                colors[n] = colors[n + 4] = new Color32(255, 182, 35, 0);
                colors[n + 1] = new Color32(255, 197, 59, 170);
                colors[n + 2] = new Color32(255, 247, 157, 255);
                colors[n + 3] = new Color32(255, 185, 40, 115);
                for (int j = 0; j < 4; j++)
                {
                    int a = n + j, b = (a + 5) % vertices.Length, t = (i * 4 + j) * 6;
                    triangles[t] = a; triangles[t + 1] = j < 2 ? a + 1 : b; triangles[t + 2] = j < 2 ? b : a + 1;
                    triangles[t + 3] = a + 1; triangles[t + 4] = j < 2 ? b + 1 : b; triangles[t + 5] = j < 2 ? b : b + 1;
                }
            }
            zoneMesh.Clear();
            zoneMesh.vertices = vertices;
            zoneMesh.colors32 = colors;
            zoneMesh.triangles = triangles;
        }
        zoneMaterial.color = Color.white;
        zone.transform.SetPositionAndRotation(DeliveryStory.Ground(goal) + Vector3.up * .06f,
            box ? DeliveryRoute.FinishRotation : Quaternion.identity);
        zone.SetActive(true);
        UpdateBeacon();
    }

    void UpdateBeacon()
    {
        bool pickup = displayedPhase == DeliveryPhase.PickupRide;
        if (!pickup && !DeliveryRoute.HandoffZone)
        {
            if (beacon) beacon.SetActive(false);
            return;
        }
        if (!beacon)
        {
            beacon = new GameObject("DeliveryGoalBeacon");
            beamOuter = new Material(Shader.Find("Sprites/Default"));
            beamCore = new Material(Shader.Find("Sprites/Default"));
            AddBeam("Outer", 2.8f, beamOuter);
            AddBeam("Core", .7f, beamCore);
            var pointer = new GameObject("DestinationArrow", typeof(MeshFilter), typeof(MeshRenderer));
            pointer.transform.SetParent(beacon.transform,false);
            pointer.transform.localPosition = Vector3.down*12;
            var mesh = new Mesh { name = "Destination arrow" };
            mesh.vertices = new[] { new Vector3(-1.4f,0,-1.4f), new Vector3(1.4f,0,-1.4f),
                new Vector3(1.4f,0,1.4f), new Vector3(-1.4f,0,1.4f), Vector3.down*1.8f };
            mesh.triangles = new[] { 0,1,4, 1,2,4, 2,3,4, 3,0,4, 0,3,2, 0,2,1 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            pointer.GetComponent<MeshFilter>().sharedMesh = mesh;
            beaconArrow = mesh;
            pointer.GetComponent<MeshRenderer>().sharedMaterial = beamCore;
        }
        bool walking = displayedPhase == DeliveryPhase.FinalWalk;
        Color tint = walking ? new Color(1f,.77f,.23f) : new Color(.18f,.9f,1f);
        beamOuter.color = new Color(tint.r,tint.g,tint.b,.32f);
        beamCore.color = new Color(tint.r,tint.g,tint.b,.95f);
        beacon.transform.position = DeliveryStory.Ground(goal) + Vector3.up*16f;
        beacon.SetActive(true);
    }

    void AddBeam(string name, float width, Material material)
    {
        var part = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        part.name = name;
        part.transform.SetParent(beacon.transform,false);
        part.transform.localScale = new Vector3(width,16f,width);
        var collider = part.GetComponent<Collider>();
        collider.enabled = false;
        Destroy(collider);
        var renderer = part.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    protected override void OnDestroy()
    {
        if (zone) Destroy(zone);
        if (zoneMaterial) Destroy(zoneMaterial);
        if (zoneMesh) Destroy(zoneMesh);
        if (beacon) Destroy(beacon);
        if (beamOuter) Destroy(beamOuter);
        if (beamCore) Destroy(beamCore);
        if (beaconArrow) Destroy(beaconArrow);
        base.OnDestroy();
    }
}
