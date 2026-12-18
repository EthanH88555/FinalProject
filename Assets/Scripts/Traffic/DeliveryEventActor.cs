using System.Collections.Generic;
using UnityEngine;

/// <summary>Movement and collision source for one delivery-only traffic encounter actor.</summary>
public sealed class DeliveryEventActor : MonoBehaviour
{
    public HitKind Kind { get; private set; }
    public bool CanHitPlayer => hitEnabled && !yielded;

    // the actors out now: traffic brakes for them, and their vehicles keep behind traffic and each other going their
    // way (TrafficSystem.EventActors)
    internal static readonly List<DeliveryEventActor> Active = new();
    internal Vector3 Position => transform.position;
    internal Vector3 Heading
    {
        get
        {
            Vector3 f = transform.forward;
            f.y = 0f;
            return f.sqrMagnitude > .001f ? f.normalized : Vector3.forward;
        }
    }
    internal float Speed => stationary || (vehicle && vehicle.Fallen) || (pedestrian && pedestrian.Reacting) ? 0f : pace;
    internal float HalfLength { get; private set; } = .3f;
    internal float HalfWidth { get; private set; } = .3f;

    const float TrafficGap = 1.5f;   // behind a traffic vehicle
    const float PackGap = .3f;       // behind another encounter vehicle (a pack's rows ride 2.2 m apart)
    const float FollowBrake = 8f, FollowAccel = 3f;

    TrafficVehicle vehicle;
    Pedestrian pedestrian;
    Vector3[] path;
    int nextPoint;
    float speed;
    float pace;   // m/s now: speed, or less behind a slower vehicle ahead
    float lingerAfterPath;
    float lingerElapsed;
    bool hitEnabled;
    bool hitSent;
    bool yielded;
    bool stationary;

    static readonly RaycastHit[] groundHits = new RaycastHit[8];

    public void Initialize(HitKind kind, Vector3[] waypoints, float metresPerSecond, float lingerSeconds)
    {
        Kind = kind;
        path = waypoints;
        speed = Mathf.Max(0f, metresPerSecond);
        lingerAfterPath = Mathf.Max(0f, lingerSeconds);
        vehicle = GetComponent<TrafficVehicle>();
        pedestrian = GetComponent<Pedestrian>();
        if (TryGetComponent<Collider>(out var shape)) shape.isTrigger = true;
        hitEnabled = true;
        stationary = speed <= .01f;
        pace = speed;
        if (vehicle)
        {
            HalfLength = vehicle.length * .5f;
            HalfWidth = vehicle.width * .5f;
        }
        if (!Active.Contains(this)) Active.Add(this);
        if (path == null || path.Length == 0) path = new[] { transform.position };
        transform.position = path[0];
        // the encounter paths are laid out at y = 0 from the route; the 圓環 → 活動中心 bridge deck is 1 m up
        SnapToGround(1.5f, 1.5f);
        nextPoint = 1;
        if (path.Length > 1) Face(path[1] - path[0]);
        if (vehicle)
        {
            // starting just behind a slower vehicle (a pack bicycle placed behind a car): already slow enough to keep
            // behind it, not at full speed into it
            pace = Mathf.Min(speed, FollowSpeed());
            vehicle.ResetMotion(pace);
            vehicle.SetLights(false, 0, false);
        }
    }

    void Update()
    {
        DeliveryRun run = DeliveryRun.Instance;
        if (run == null || !run.Running)
        {
            Destroy(gameObject);
            return;
        }

        float dt = Time.deltaTime;
        if (dt <= 0f || (pedestrian && pedestrian.Reacting) || (vehicle && vehicle.Fallen)) return;
        if (stationary)
        {
            lingerElapsed += dt;
            if (lingerElapsed >= lingerAfterPath) Destroy(gameObject);
            return;
        }

        Vector3 start = transform.position;
        if (vehicle)
        {
            float want = Mathf.Min(speed, FollowSpeed());
            pace = Mathf.MoveTowards(pace, want, (want < pace ? FollowBrake : FollowAccel) * dt);
        }
        else pace = speed;
        float move = pace * dt * (vehicle && vehicle.ImpactBraking ? .6f : 1f);
        if (pedestrian && Vector3.Dot(run.transform.forward, start-run.transform.position)>0 &&
            (start-run.transform.position).sqrMagnitude < 900) move *= PlayerStats.PedestrianSpeedFactor;
        while (move > .0001f && nextPoint < path.Length)
        {
            Vector3 delta = path[nextPoint] - transform.position;
            delta.y = 0f;   // the height comes from the ground below (SnapToGround)
            float distance = delta.magnitude;
            if (distance < .001f) { nextPoint++; continue; }
            float step = Mathf.Min(move, distance);
            transform.position += delta / distance * step;
            move -= step;
            if (step >= distance - .001f) nextPoint++;
        }

        Vector3 travelled = transform.position - start;
        if (travelled.sqrMagnitude > .000001f)
        {
            SnapToGround(.4f, 1.2f);
            Face(travelled);
            float distance = travelled.magnitude;
            if (vehicle) vehicle.Drive(distance, dt);
            if (pedestrian) pedestrian.Animate(distance / dt, dt);
        }
        else if (pedestrian) pedestrian.Animate(0f, dt);

        if (nextPoint >= path.Length)
        {
            if (lingerAfterPath <= 0f) Destroy(gameObject);
            else
            {
                lingerElapsed += dt;
                if (lingerElapsed >= lingerAfterPath) Destroy(gameObject);
            }
        }
    }

    void OnDestroy() => Active.Remove(this);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetActive() => Active.Clear();

    // the fastest this vehicle may go and not ride into the vehicles ahead: traffic going its way (the slow bicycle
    // packs ride in the lane on 工學院東路) or crossing without giving way to it (TrafficSystem.FollowSpeedBehindTraffic),
    // and the encounter vehicles going its way (a pack's rows when the front one slows)
    float FollowSpeed()
    {
        Vector3 p = transform.position, f = Heading;
        float look = 3f + speed * 2f;
        var traffic = TrafficSystem.Instance;
        float best = traffic ? traffic.FollowSpeedBehindTraffic(p, f, HalfLength, HalfWidth, look, TrafficGap) : float.MaxValue;
        for (int i = 0; i < Active.Count; i++)
        {
            var o = Active[i];
            if (!o || o == this || !o.vehicle) continue;
            best = Mathf.Min(best, FollowLimit(p, f, HalfLength, HalfWidth, o.Position, o.Heading, o.HalfLength, o.HalfWidth,
                o.Speed, look, PackGap));
        }
        return best;
    }

    /// <summary>The fastest a vehicle at <paramref name="p"/> heading <paramref name="f"/> may go and close to no less
    /// than <paramref name="followGap"/> behind another one ahead in its way going the same way (float.MaxValue: that one
    /// isn't ahead in its way, or goes another way).</summary>
    internal static float FollowLimit(Vector3 p, Vector3 f, float hl, float hw, Vector3 op, Vector3 of, float ohl, float ohw,
        float oSpeed, float look, float followGap)
    {
        float cos = f.x * of.x + f.z * of.z;
        if (cos < .5f) return float.MaxValue;
        float rx = op.x - p.x, rz = op.z - p.z;
        float ahead = rx * f.x + rz * f.z;
        if (ahead <= 0f) return float.MaxValue;
        float sin = Mathf.Abs(f.x * of.z - f.z * of.x);
        if (Mathf.Abs(rx * f.z - rz * f.x) > hw + sin * ohl + cos * ohw + .2f) return float.MaxValue;
        float gap = ahead - hl - (cos * ohl + sin * ohw);
        if (gap > look) return float.MaxValue;
        return Mathf.Max(0f, oSpeed * cos + (gap - followGap) * 1.2f);
    }

    /// <summary>Whether an encounter vehicle out now stands within <paramref name="margin"/> of this footprint.</summary>
    internal static bool VehicleOverlaps(Vector3 p, Vector3 f, float halfLen, float halfW, float margin)
    {
        for (int i = 0; i < Active.Count; i++)
        {
            var o = Active[i];
            if (o && o.vehicle && TrafficSystem.BoxesOverlap(p, f, halfLen + margin, halfW + margin, o.Position, o.Heading,
                    o.HalfLength, o.HalfWidth)) return true;
        }
        return false;
    }

    public void HitPlayer()
    {
        if (!CanHitPlayer || hitSent) return;
        var run = DeliveryRun.Instance;
        if (run == null || !run.Running) return;
        hitSent = true;
        run.ResolveHit(Kind, transform);
    }

    public void YieldFrom(Vector3 playerPosition, float lateralDistance)
    {
        if (yielded) return;
        Vector3 away = transform.position - playerPosition;
        away.y = 0f;
        if (away.sqrMagnitude < .001f) away = -transform.forward;
        away.Normalize();
        Vector3 right = new Vector3(transform.forward.z, 0f, -transform.forward.x);
        if (right.sqrMagnitude < .001f) right = Vector3.right;
        float side = Mathf.Sign(Vector3.Dot(away, right));
        if (Mathf.Abs(Vector3.Dot(away, right)) < .15f) side = Random.value < .5f ? -1f : 1f;

        Vector3 current = transform.position;
        Vector3 stepAside = current + right.normalized * side * Mathf.Max(3f, lateralDistance) + away * 1.5f;
        Vector3 clear = stepAside + transform.forward * 8f;
        path = new[] { current, stepAside, clear };
        nextPoint = 1;
        speed = Mathf.Max(speed, 6f);
        stationary = false;
        lingerAfterPath = 1f;
        lingerElapsed = 0f;
        yielded = true;
        hitEnabled = false;
    }

    /// <summary>Stands on the road, kerb or bridge deck below, up to <paramref name="up"/> m higher and
    /// <paramref name="down"/> m lower than now. Kerb-high steps only after the first snap, so taller street colliders
    /// (shrubs, poles) are walked through as before, not climbed. Other road users and the player don't count.</summary>
    void SnapToGround(float up, float down)
    {
        Vector3 p = transform.position;
        int count = Physics.RaycastNonAlloc(new Vector3(p.x, p.y + up, p.z), Vector3.down, groundHits, up + down,
            ~0, QueryTriggerInteraction.Ignore);
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            var hit = groundHits[i];
            var other = hit.collider;
            if (hit.distance >= nearest || other.attachedRigidbody || other.transform.IsChildOf(transform)
                || other.GetComponentInParent<TrafficVehicle>() || other.GetComponentInParent<Pedestrian>()
                || other.GetComponentInParent<MotorcycleController>()) continue;
            nearest = hit.distance;
            p.y = hit.point.y;
        }
        if (nearest < float.PositiveInfinity) transform.position = p;
    }

    void Face(Vector3 direction)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude > .001f) transform.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
    }

    void OnCollisionEnter(Collision collision)
    {
        if (collision != null && IsPlayer(collision.collider)) HitPlayer();
    }

    void OnTriggerEnter(Collider other)
    {
        if (other && IsPlayer(other)) HitPlayer();
    }

    static bool IsPlayer(Collider collider)
    {
        return collider.GetComponentInParent<MotorcycleController>() != null
            || collider.GetComponentInParent<FirstPersonController>() != null;
    }
}
