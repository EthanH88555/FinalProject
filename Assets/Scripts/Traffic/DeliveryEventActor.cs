using UnityEngine;

/// <summary>Movement and collision source for one delivery-only traffic encounter actor.</summary>
public sealed class DeliveryEventActor : MonoBehaviour
{
    public HitKind Kind { get; private set; }
    public bool CanHitPlayer => hitEnabled && !yielded;

    TrafficVehicle vehicle;
    Pedestrian pedestrian;
    Vector3[] path;
    int nextPoint;
    float speed;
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
        if (path == null || path.Length == 0) path = new[] { transform.position };
        transform.position = path[0];
        // the encounter paths are laid out at y = 0 from the route; the 圓環 → 活動中心 bridge deck is 1 m up
        SnapToGround(1.5f, 1.5f);
        nextPoint = 1;
        if (path.Length > 1) Face(path[1] - path[0]);
        if (vehicle)
        {
            vehicle.ResetMotion(speed);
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
        float move = speed * dt * (vehicle && vehicle.ImpactBraking ? .6f : 1f);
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
