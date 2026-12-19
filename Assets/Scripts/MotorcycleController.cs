using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Arcade scooter for the delivery rider, seen from the rider's eyes.
/// W / Up / right trigger = throttle, S / Down / left trigger = brake (hold when stopped to roll back),
/// A D / Left Right / left stick = steer, mouse / right stick = look around, C = look straight ahead.
/// Space (or H / gamepad west) is the horn, in DeliveryHorn; it was a second brake key before 2026/12/13.
/// Esc opens the pause menu (or just releases the cursor without one), left click locks it again.
/// Treasures change top speed, acceleration, steering and the hitbox through PlayerStats.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class MotorcycleController : MonoBehaviour
{
    [Header("Parts")]
    [SerializeField] Transform leanRoot;       // everything that tilts in corners
    [SerializeField] Transform steeringPivot;  // handlebar + front wheel
    [SerializeField] Transform frontWheel;
    [SerializeField] Transform rearWheel;
    [SerializeField] Transform cameraPivot;    // rider's eyes

    [Header("Engine")]
    [SerializeField] float maxSpeedKmh = 60f;
    [SerializeField] float reverseSpeedKmh = 20f;
    [SerializeField] float acceleration = 4.5f;      // m/s² from standstill
    [SerializeField] float brakeDeceleration = 9f;   // m/s²
    [SerializeField] float coastDeceleration = 1.2f; // m/s² with no input

    [Header("Steering")]
    [SerializeField] float wheelBase = 1.28f;
    [SerializeField] float maxSteerAngle = 35f;      // handlebar angle at walking pace
    [SerializeField] float maxLateralAccel = 6f;     // limits how tight you can turn at speed
    [SerializeField] float steerSpeed = 120f;        // degrees per second the bars can turn
    [SerializeField] float maxLeanAngle = 30f;
    [SerializeField] float wheelRadius = 0.24f;

    [Header("Rider view")]
    [SerializeField] float mouseSensitivity = 0.1f;
    [SerializeField] float gamepadLookSpeed = 150f;
    [SerializeField] float maxLookYaw = 110f;
    [SerializeField] float maxLookPitch = 60f;
    [SerializeField] float defaultPitch = 6f;
    [SerializeField, Range(0f, 1f)] float cameraLeanFollow = 0.6f;

    [Header("Bumps")]
    [Tooltip("Edges lower than this above the bottom of the bike (road mesh rims, thin asphalt boxes, seams) are driven over instead of stopping the bike. Kerbs (0.15 m) still block.")]
    [SerializeField] float stepHeight = 0.05f;

    [Header("Crash")]
    [Tooltip("Speed lost in one hit (km/h) that counts as a crash: a bang, the view jolts, and Crashed is raised")]
    [SerializeField] float crashSpeedLossKmh = 6f;
    [Tooltip("Hit harder than this (km/h lost), the scooter is knocked back a little")]
    [SerializeField] float knockBackKmh = 15f;

    /// <summary>Raised on a crash, with the speed lost (km/h). What a crash costs (meal portions…) is not decided yet:
    /// gameplay can listen here.</summary>
    public static event System.Action<float> Crashed;

    Rigidbody rb;
    CapsuleCollider hitbox;
    AudioSource crashSource;
    AudioClip crashClip;
    float jolt, lastCrash = -10f;
    bool hardHit;   // touched a wall, kerb, car or person during the last physics step

    // read by the contact callback, which may run off the main thread: plain values only
    static EntityId bodyId;
    static float bottomY, stepTop;
    float hitboxRadius, hitboxHeight;
    Vector3 hitboxCenter;
    Vector3 spawnPosition;
    Quaternion spawnRotation;
    Vector3 eyeOffset;
    float speed, steer, lean, wheelSpin, lookYaw, lookPitch;
    float throttleInput, brakeInput, steerInput;

    public float SpeedKmh => speed * 3.6f;
    public float MaxSpeedKmh => maxSpeedKmh * PlayerStats.TopSpeedMultiplier;
    public float Throttle01 => throttleInput;
    public float SteerInput => steerInput;
    public float Brake01 => speed >= 0f ? brakeInput : throttleInput;

    /// <summary>Instantly reduces the current speed after a damaging traffic collision.</summary>
    public void ApplyDeliverySlow(float reduction)
    {
        speed *= 1f - Mathf.Clamp01(reduction);
    }

    /// <summary>Plays a light camera kick when a treasure blocks or bounces an impact.</summary>
    public void PlayDeliveryProtectFeedback()
    {
        jolt = Mathf.Max(jolt, .28f);
    }

    /// <summary>Plays the short delivery-impact shake and collision sound.</summary>
    public void PlayDeliveryHitFeedback()
    {
        jolt = Mathf.Max(jolt, .66f); // existing camera shake fades in about 0.3 seconds
        if (crashSource != null && crashClip != null)
        {
            crashSource.pitch = Random.Range(.96f, 1.04f);
            crashSource.PlayOneShot(crashClip, .72f);
        }
    }

    /// <summary>Restores the bike to its authored scene spawn for a whole-run restart.</summary>
    public void ResetForDeliveryRun()
    {
        if (rb == null) return;
        rb.position = spawnPosition;
        rb.rotation = spawnRotation;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        speed = steer = lean = wheelSpin = lookYaw = 0f;
        lookPitch = defaultPitch;
        throttleInput = brakeInput = steerInput = 0f;
        hardHit = false;
        jolt = 0f;
        lastCrash = Time.time;
        if (cameraPivot != null)
        {
            cameraPivot.localPosition = eyeOffset;
            cameraPivot.localRotation = Quaternion.Euler(defaultPitch, 0f, 0f);
        }
        UpdateBumpLevel();
    }

    /// <summary>Stop the delivery bike after a scripted interlude without changing its spawn or camera rig.</summary>
    public void StopForDeliveryInterlude()
    {
        speed = steer = lean = lookYaw = jolt = 0f;
        lookPitch = defaultPitch;
        throttleInput = brakeInput = steerInput = 0f;
        hardHit = false;
        if (rb != null && !rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
        if (cameraPivot != null)
        {
            cameraPivot.localPosition = eyeOffset;
            cameraPivot.localRotation = Quaternion.Euler(defaultPitch, 0f, 0f);
        }
    }

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        spawnPosition = rb.position;
        spawnRotation = rb.rotation;
        rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.Continuous;

        // no friction: the script drives the speed, physics only handles bumps and walls
        var slick = new PhysicsMaterial("MotorcycleSlick")
        {
            dynamicFriction = 0f, staticFriction = 0f,
            frictionCombine = PhysicsMaterialCombine.Minimum,
        };
        foreach (var c in GetComponents<Collider>())
        {
            c.material = slick;
            c.hasModifiableContacts = true; // see ModifyContacts
        }

        hitbox = GetComponent<CapsuleCollider>();
        if (hitbox != null)
        {
            hitboxRadius = hitbox.radius;
            hitboxHeight = hitbox.height;
            hitboxCenter = hitbox.center;
        }

        if (cameraPivot != null) eyeOffset = cameraPivot.localPosition;
        lookPitch = defaultPitch;

        // the crash bang: a clip made beforehand (WebGL), on its own source so the engine sounds keep theirs
        crashClip = Resources.Load<AudioClip>("MotorcycleCrash");
        if (crashClip != null)
        {
            var go = new GameObject("CrashSound");
            go.transform.SetParent(transform, false);
            crashSource = go.AddComponent<AudioSource>();
            crashSource.playOnAwake = false;
            crashSource.spatialBlend = 0f;
        }
    }

    void OnEnable()
    {
        LockCursor(true);
        PlayerStats.Changed += ApplyHitbox;
        ApplyHitbox();
        bodyId = rb.GetEntityId();
        UpdateBumpLevel();
        Physics.ContactModifyEvent += ModifyContacts;
        Physics.ContactModifyEventCCD += ModifyContacts;
    }

    void OnDisable()
    {
        LockCursor(false);
        PlayerStats.Changed -= ApplyHitbox;
        Physics.ContactModifyEvent -= ModifyContacts;
        Physics.ContactModifyEventCCD -= ModifyContacts;
    }

    // The road is many separate pieces: each road mesh has a 2 cm rim around it, thin asphalt boxes have edges,
    // and where they meet (every junction, every seam) the bike's body caught on those edges and stopped dead.
    // Contacts this low under the bike now only push it up, so it rolls over them like a tyre would.
    void UpdateBumpLevel()
    {
        bottomY = rb.position.y; // the hitbox's bottom is at the bike's origin (ApplyHitbox keeps it there)
        stepTop = stepHeight;
    }

    static void ModifyContacts(PhysicsScene scene, NativeArray<ModifiableContactPair> pairs)
    {
        for (int p = 0; p < pairs.Length; p++)
        {
            var pair = pairs[p];
            // the solver pushes the first body along the normal; we want the push on the bike
            float side;
            if (pair.bodyEntityId == bodyId) side = 1f;
            else if (pair.otherBodyEntityId == bodyId) side = -1f;
            else continue;
            for (int i = 0; i < pair.contactCount; i++)
            {
                Vector3 n = pair.GetNormal(i) * side;        // push on the bike
                if (n.y > 0.999f || n.y < -0.2f) continue;     // flat ground already / something above
                float h = pair.GetPoint(i).y - bottomY;
                if (h > stepTop) continue;                     // a real kerb / wall / vehicle
                float sep = pair.GetSeparation(i);
                // A slope (speed hump, ramp) we are actually touching keeps its own normal, so we climb it smoothly.
                // But even a flush seam gives a slanted "about to touch" contact (sep > 0) on its edge,
                // and at 50 km/h that slant threw the bike 8 cm into the air: those push straight up.
                if (n.y > 0.7f && sep <= 0f) continue;
                // Steep low edges (2 cm road rims, thin asphalt boxes) push straight up too,
                // and only by the height of the edge, not by how far the body poked in sideways.
                pair.SetNormal(i, Vector3.up * side);          // writes straight into the physics data
                pair.SetSeparation(i, Mathf.Max(sep, -Mathf.Clamp(h, 0f, stepTop)));
            }
        }
    }

    // only a real obstacle (higher than a bump: kerb, wall, car, person, speed hump) may take speed away
    // Only the bike receives ordinary vehicle hits. Scripted actors own their one-shot callback.
    void OnTriggerEnter(Collider other)
    {
        if (PauseMenu.IsPaused || DeliveryRun.ShouldFreezeGameplay ||
            !other.TryGetComponent<TrafficVehicle>(out var vehicle) || vehicle.Fallen ||
            other.TryGetComponent<DeliveryEventActor>(out _)) return;
        var kind = vehicle.CollisionKind;
        if (GameMode.IsFree)
        {
            if (!vehicle.ReactToBike(this, kind)) return;
            ApplyDeliverySlow(DeliveryRules.Impact(kind).SlowFraction);
            PlayDeliveryHitFeedback();
        }
        else if (DeliveryRun.Instance) DeliveryRun.Instance.ResolveHit(kind, other.transform);
    }

    void OnCollisionEnter(Collision c)
    {
        // Solid cars in free ride already slow the bike via the contact solver.
        if (GameMode.IsFree && c.collider.TryGetComponent<TrafficVehicle>(out var car))
            car.ReactToBike(this, car.CollisionKind);
        CheckHit(c);
    }
    void OnCollisionStay(Collision c) => CheckHit(c);

    void CheckHit(Collision c)
    {
        if (hardHit) return;
        for (int i = 0; i < c.contactCount; i++)
        {
            var ct = c.GetContact(i);
            // bottomY = where the bike was before this physics step (a kerb can already have lifted it);
            // the round front end meets a kerb at a slant, so "not flat ground" is enough
            if (ct.normal.y < 0.9f && ct.point.y - bottomY > stepHeight) { hardHit = true; return; }
        }
    }

    // treasures can shrink (or grow) the body; its bottom stays on the ground
    void ApplyHitbox()
    {
        if (hitbox == null) return;
        float k = PlayerStats.HitboxScale;
        hitbox.radius = hitboxRadius * k;
        hitbox.height = hitboxHeight * k;
        hitbox.center = new Vector3(hitboxCenter.x, hitboxCenter.y - hitboxRadius + hitbox.radius, hitboxCenter.z);
    }

    void Update()
    {
        if (PauseMenu.IsPaused || DeliveryRun.ShouldFreezeGameplay)
        {
            throttleInput = brakeInput = steerInput = 0f;
            return; // menus and countdowns own input; pause menu owns the cursor
        }
        HandleCursor();
        ReadDriveInput();
        HandleLook();
        UpdateVisuals();
    }

    void FixedUpdate()
    {
        if (PauseMenu.IsPaused || DeliveryRun.ShouldFreezeGameplay)
        {
            throttleInput = brakeInput = steerInput = 0f;
            hardHit = false;
            return;
        }

        float dt = Time.fixedDeltaTime;
        float maxFwd = MaxSpeedKmh / 3.6f, maxRev = reverseSpeedKmh / 3.6f;
        float accel = acceleration * PlayerStats.AccelerationMultiplier;
        float agility = PlayerStats.SteeringMultiplier;

        // if we hit something, take on the speed the body actually has
        // (not for bumps and road seams: those used to stop the bike out of nowhere)
        float actual = Vector3.Dot(rb.linearVelocity, transform.forward);
        if (hardHit && Mathf.Abs(actual) + 0.5f < Mathf.Abs(speed))
        {
            float lostKmh = (Mathf.Abs(speed) - Mathf.Abs(actual)) * 3.6f;
            float was = speed;
            speed = actual;
            if (lostKmh >= crashSpeedLossKmh && Time.time - lastCrash > .4f)
            {
                lastCrash = Time.time;
                Crash(lostKmh);
                // a hard one throws it back off what it hit
                if (lostKmh > knockBackKmh) speed = -Mathf.Sign(was) * Mathf.Min(lostKmh / 3.6f * .2f, 2.5f);
            }
        }
        hardHit = false;

        if (throttleInput > 0.01f)
        {
            if (speed < 0f) speed = Mathf.MoveTowards(speed, 0f, brakeDeceleration * dt);
            else speed = Mathf.MoveTowards(speed, maxFwd, accel * throttleInput * (1f - 0.7f * speed / maxFwd) * dt);
        }
        else if (brakeInput > 0.01f)
        {
            if (speed > 0.05f) speed = Mathf.MoveTowards(speed, 0f, brakeDeceleration * brakeInput * dt);
            else speed = Mathf.MoveTowards(speed, -maxRev, acceleration * brakeInput * (1f + 0.7f * speed / maxRev) * dt);
        }
        else speed = Mathf.MoveTowards(speed, 0f, coastDeceleration * dt);

        // the faster you go, the less the handlebar can turn (keeps sideways g below maxLateralAccel)
        float v = Mathf.Abs(speed);
        const float steeringResponse = 1.4f;
        float slowTurnAngle = Mathf.Min(45f, maxSteerAngle * 1.2f);
        float gripLimit = v > 0.1f ? Mathf.Atan(wheelBase * maxLateralAccel * 1.12f * agility / (v * v)) * Mathf.Rad2Deg : slowTurnAngle;
        float steerLimit = Mathf.Min(slowTurnAngle, gripLimit);
        steer = Mathf.MoveTowards(steer, steerInput * steerLimit, steerSpeed * steeringResponse * agility * dt);

        float yawRate = speed / wheelBase * Mathf.Tan(steer * Mathf.Deg2Rad); // rad/s
        rb.MoveRotation(rb.rotation * Quaternion.Euler(0f, yawRate * Mathf.Rad2Deg * dt, 0f));

        Vector3 vel = transform.forward * speed;
        vel.y = rb.linearVelocity.y;
        rb.linearVelocity = vel;
        rb.angularVelocity = Vector3.zero;
        UpdateBumpLevel();

        float lateral = speed * yawRate;
        float targetLean = Mathf.Clamp(-Mathf.Atan2(lateral, 9.81f) * Mathf.Rad2Deg, -maxLeanAngle, maxLeanAngle);
        lean = Mathf.Lerp(lean, targetLean, 1f - Mathf.Exp(-6f * dt));
        wheelSpin = Mathf.Repeat(wheelSpin + speed / wheelRadius * Mathf.Rad2Deg * dt, 360f);
    }

    void Crash(float lostKmh)
    {
        float k = Mathf.Clamp01(lostKmh / 40f);
        jolt = Mathf.Max(jolt, .35f + .65f * k);
        if (crashSource != null)
        {
            crashSource.pitch = Random.Range(.9f, 1.1f) * (1.1f - .2f * k);
            crashSource.PlayOneShot(crashClip, .35f + .65f * k);
        }
        Crashed?.Invoke(lostKmh);
    }

    void ReadDriveInput()
    {
        throttleInput = brakeInput = steerInput = 0f;
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) throttleInput = 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) brakeInput = 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) steerInput += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) steerInput -= 1f;
        }
        var gp = Gamepad.current;
        if (gp != null)
        {
            throttleInput = Mathf.Max(throttleInput, gp.rightTrigger.ReadValue());
            brakeInput = Mathf.Max(brakeInput, gp.leftTrigger.ReadValue());
            steerInput += gp.leftStick.x.ReadValue();
        }
        if (MobileInput.Mode == MobileControlMode.Ride)
        {
            // MobileInput already gives brake priority over throttle while both are held
            throttleInput = Mathf.Max(throttleInput, MobileInput.Throttle);
            brakeInput = Mathf.Max(brakeInput, MobileInput.Brake);
            steerInput += MobileInput.Steer;
        }
        steerInput = Mathf.Clamp(steerInput, -1f, 1f);
    }

    void HandleLook()
    {
        Vector2 look = Vector2.zero;
        if (Mouse.current != null && Cursor.lockState == CursorLockMode.Locked)
            look += Mouse.current.delta.ReadValue() * mouseSensitivity * GameSettings.MouseSensitivity;
        if (Gamepad.current != null)
            look += Gamepad.current.rightStick.ReadValue() * gamepadLookSpeed * Time.deltaTime;
        bool touch = MobileInput.Mode == MobileControlMode.Ride;
        if (touch) look += MobilePointer.LookDegrees; // a swipe distance, not a rate: no deltaTime

        lookYaw = Mathf.Clamp(lookYaw + look.x, -maxLookYaw, maxLookYaw);
        lookPitch = Mathf.Clamp(lookPitch - look.y, -maxLookPitch, maxLookPitch);

        if ((Keyboard.current != null && Keyboard.current.cKey.wasPressedThisFrame) ||
            (touch && MobileInput.ResetViewPressed))
        {
            lookYaw = 0f;
            lookPitch = defaultPitch;
        }
    }

    void UpdateVisuals()
    {
        if (leanRoot != null) leanRoot.localRotation = Quaternion.Euler(0f, 0f, lean);
        if (steeringPivot != null) steeringPivot.localRotation = Quaternion.Euler(0f, steer, 0f);
        if (frontWheel != null) frontWheel.localRotation = Quaternion.Euler(wheelSpin, 0f, 0f);
        if (rearWheel != null) rearWheel.localRotation = Quaternion.Euler(wheelSpin, 0f, 0f);
        if (cameraPivot != null)
        {
            var roll = Quaternion.Euler(0f, 0f, lean * cameraLeanFollow);
            // a crash jolts the view: the head nods forward and shakes, dying away in about half a second
            jolt = Mathf.MoveTowards(jolt, 0f, Time.deltaTime * 2.2f);
            float j = jolt * jolt, t = Time.time;
            var shake = Quaternion.Euler(j * (6f + 3f * Mathf.Sin(t * 53f)), j * 2.5f * Mathf.Sin(t * 41f + 1f), j * 4f * Mathf.Sin(t * 37f + 2f));
            cameraPivot.localPosition = roll * (eyeOffset + new Vector3(0f, -.04f, .05f) * j);
            cameraPivot.localRotation = roll * shake * Quaternion.Euler(lookPitch, lookYaw, 0f);
        }
    }

    void HandleCursor()
    {
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame) LockCursor(false);
        else if (mouse != null && mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked) LockCursor(true);
    }

    static void LockCursor(bool locked) => CursorLock.Set(locked);
}
