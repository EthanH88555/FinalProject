using System.Collections;
using UnityEngine;

public partial class TrafficVehicle
{
    public bool Fallen { get; private set; }
    public bool ImpactBraking { get; private set; }
    GameObject wreck;
    bool reacting;
    internal bool Sliding => wreck;
    Pedestrian detached;
    bool riderHidden;
    (MeshFilter filter, Mesh original, Mesh empty)[] riderMeshes;

    // Both LODs contain the rider as the outfit submesh. Bicycle legs are
    // separate animated pieces. Parked bikes already have both hidden.
    internal void ShowRider(bool visible)
    {
        if (riderHidden == !visible) return;
        if (riderMeshes == null)
        {
            var meshes = new System.Collections.Generic.List<(MeshFilter, Mesh, Mesh)>(2);
            foreach (var slot in colorSlots)
            {
                if (slot.palette != TrafficPalette.Outfit || !slot.renderer ||
                    !slot.renderer.transform.IsChildOf(body)) continue;
                var filter = slot.renderer.GetComponent<MeshFilter>();
                var source = filter.sharedMesh;
                meshes.Add((filter, source, TrafficSystem.Instance.EmptyFrame(source, slot.index)));
            }
            riderMeshes = meshes.ToArray();
        }
        foreach (var mesh in riderMeshes) mesh.filter.sharedMesh = visible ? mesh.original : mesh.empty;
        foreach (var leg in thighs) if (leg) leg.gameObject.SetActive(visible);
        riderHidden = !visible;
    }

    void RestoreRider()
    {
        if (!detached) return;
        detached.gameObject.SetActive(false);
        Destroy(detached.gameObject);
        detached = null;
        ShowRider(true);
    }

    void Awake()
    {
        var footprint = GetComponent<BoxCollider>();
        // Keep the free-ride car barrier. Two-wheelers can tip instead of stopping the player flat.
        footprint.isTrigger = !GameMode.IsFree || bicycle || scooter;
    }

    public bool ReactToBike(MotorcycleController bike, HitKind kind)
    {
        if (!bike || reacting || !isActiveAndEnabled) return false;
        // Kinematic traffic moves by path distance. Its Rigidbody velocity would read zero.
        var riderVelocity = bike.transform.forward * (bike.SpeedKmh / 3.6f);
        var velocity = transform.forward * previousSpeed;
        var relative = transform.InverseTransformDirection(riderVelocity - velocity);
        var contact = transform.InverseTransformPoint(bike.transform.position);
        float speed = relative.magnitude;
        if (speed < .8f) return false;

        // A glancing contact transfers less momentum than a normal impact. A hit near
        // either end also produces a yaw moment around the vehicle's centre.
        bool flank = Mathf.Abs(contact.x) - width*.5f > Mathf.Abs(contact.z) - length*.5f;
        float normalSpeed = Mathf.Abs(flank ? relative.x : relative.z);
        float strength = Mathf.Min(22f, Mathf.Lerp(normalSpeed, speed, .24f));
        Vector3 impulse = relative.normalized * strength;
        float yaw = Mathf.Clamp((contact.z * impulse.x - contact.x * impulse.z) / length, -10, 10);
        reacting = true;
        if ((bicycle || scooter) && strength >= 1.7f)
        {
            float side = Mathf.Abs(contact.x) > .06f ? -Mathf.Sign(contact.x) : Mathf.Sign(impulse.x);
            StartCoroutine(Topple(bike, velocity, impulse, side, yaw));
        }
        else
        {
            float mass = kind == HitKind.Bus ? 8500 : kind == HitKind.Truck ? 3000 :
                bicycle ? 100 : scooter ? 200 : 1350;
            StartCoroutine(Recoil(impulse, yaw, 200f / (200f + mass)));
        }
        return true;
    }

    // Damped suspension response to a horizontal impulse. Keep the traffic lane
    // as the resting position and brake through the normal car-following solver.
    IEnumerator Recoil(Vector3 impulse, float yaw, float transfer)
    {
        float brakeTime = Mathf.Clamp(.08f * impulse.magnitude, .15f, .82f);
        for (float time = 0; time < 1.35f; time += Time.deltaTime)
        {
            ImpactBraking = time < brakeTime;
            if (ImpactBraking) SetLights(true, 0, false);
            float slide = time * Mathf.Exp(-4f*time) * transfer;
            float spring = Mathf.Sin(12f*time) * Mathf.Exp(-3.8f*time) * transfer;
            visual.localPosition = impulse * slide;
            visual.localRotation = Quaternion.AngleAxis(yaw * slide * 46f, Vector3.up);
            body.localRotation = Quaternion.Euler(pitch - impulse.z * spring * 1.5f, 0,
                (bicycle || scooter ? 0 : roll) - impulse.x * spring * 2f);
            yield return null;
        }
        visual.localPosition = Vector3.zero;
        visual.localRotation = Quaternion.identity;
        body.localRotation = Quaternion.Euler(pitch, 0, bicycle || scooter ? 0 : roll);
        SetLights(false, 0, false);
        ImpactBraking = reacting = false;
    }

    // The route remains reserved until the separated rider has returned.
    IEnumerator Topple(MotorcycleController bike, Vector3 velocity, Vector3 impulse, float side, float yaw)
    {
        Fallen = true;
        // Keep the original trigger active during recovery. Fallen suppresses hits
        // until the player has exited, so standing the bike up cannot charge twice.
        SetLights(true, 0, false);
        wreck = new GameObject("Two-wheel impact");
        wreck.transform.SetPositionAndRotation(visual.position, visual.rotation);
        var frame = wreck.AddComponent<BoxCollider>();
        frame.size = new Vector3(width*.72f, .68f, length*.94f);
        frame.center = Vector3.up * .37f;
        var player = bike.GetComponent<CapsuleCollider>();
        Physics.IgnoreCollision(frame, player);
        if (!riderHidden && TrafficSystem.Instance)
        {
            detached = TrafficSystem.Instance.CreateRider(this);
            if (detached)
            {
                ShowRider(false);
                detached.Eject(this, player, frame, velocity, impulse, side);
            }
        }
        var rb = wreck.AddComponent<Rigidbody>();
        rb.mass = scooter ? 120 : electric ? 38 : 18;
        rb.centerOfMass = Vector3.up * (scooter ? .46f : .52f);
        // The long wheelbase resists pitching end over end more than side roll.
        rb.inertiaTensorRotation = Quaternion.identity;
        rb.inertiaTensor = rb.mass * new Vector3(.77f, .33f, .28f);
        rb.linearDamping = 1.6f;
        rb.angularDamping = 3.35f;
        rb.maxAngularVelocity = 5f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        float transfer = 200f / (200 + rb.mass + (detached ? 70f : 0));
        float tip = Mathf.Clamp(3f + impulse.magnitude * transfer * .23f, 3.5f, 4.8f);
        Vector3 kick = impulse * transfer;
        kick.x += side * Mathf.Min(2.2f, tip*.34f);
        kick.y = Mathf.Clamp((impulse.magnitude - 6f)*.13f, 0, 1.6f);
        rb.linearVelocity = Vector3.ClampMagnitude(velocity + transform.TransformDirection(kick), 10);
        rb.angularVelocity = transform.TransformDirection(new Vector3(kick.z*.025f, yaw*.24f, -side*tip));
        for (float t = 0; t < 3.2f; t += Time.deltaTime)
        {
            yield return null;
            visual.SetPositionAndRotation(rb.position, rb.rotation);
            SpinWheels(previousSpeed * Mathf.Exp(-3f*t) * Time.deltaTime, true);
            if (t > 1.55f && rb.linearVelocity.sqrMagnitude < .04f && rb.angularVelocity.sqrMagnitude < .04f) break;
        }

        // Lift the bike on its wheels before rolling it back into the lane.
        var resting = visual.localPosition;
        var tilt = visual.localRotation;
        wreck.SetActive(false);
        Destroy(wreck);
        wreck = null;
        while (detached && detached.Reacting) yield return null;
        var standing = detached ? detached.transform.position : Vector3.zero;
        float mountTime = detached ? 1.65f : .95f;
        float duration = mountTime + resting.magnitude / 2.6f;
        for (float t = 0; t < duration; t += Time.deltaTime)
        {
            float upright = Mathf.SmoothStep(0, 1, t / .95f);
            float merge = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(mountTime, duration, t));
            var offset = resting * (1 - merge);
            offset.y = resting.y * (1 - upright);
            visual.localPosition = offset;
            visual.localRotation = Quaternion.Slerp(tilt, Quaternion.identity, upright);
            if (detached)
            {
                float seated = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.85f, mountTime, t));
                detached.transform.position = Vector3.Lerp(standing, visual.position, seated);
                detached.SeatPose(this, seated);
                if (t >= mountTime) RestoreRider();
            }
            if (t >= mountTime) SpinWheels(Vector3.Dot(resting,Vector3.back) * Time.deltaTime / (duration-mountTime), true);
            yield return null;
        }
        RestoreRider();
        visual.localPosition = Vector3.zero;
        ResetMotion(0);
        SetLights(false, 0, false);
        Fallen = reacting = false;
    }

    void OnDisable()
    {
        if (!reacting) return;
        StopAllCoroutines();
        if (wreck) Destroy(wreck);
        RestoreRider();
        visual.localPosition = Vector3.zero;
        visual.localRotation = body.localRotation = Quaternion.identity;
        reacting = Fallen = ImpactBraking = false;
    }
}
