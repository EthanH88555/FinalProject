using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Arcade scooter for the delivery rider, seen from the rider's eyes.
/// W / Up / right trigger = throttle, S / Down / left trigger = brake (hold when stopped to roll back), Space = horn,
/// A D / Left Right / left stick = steer, mouse / right stick = look around, C = look straight ahead.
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

    Rigidbody rb;
    CapsuleCollider hitbox;
    float hitboxRadius, hitboxHeight;
    Vector3 hitboxCenter;
    Vector3 eyeOffset;
    float speed, steer, lean, wheelSpin, lookYaw, lookPitch;
    float throttleInput, brakeInput, steerInput;
    float staggerUntil, hitBoostUntil;

    public float SpeedKmh => speed * 3.6f;
    public float MaxSpeedKmh => maxSpeedKmh * PlayerStats.TopSpeedMultiplier;
    public float Throttle01 => throttleInput;
    public float SteerInput => steerInput;
    public bool IsParked { get; private set; }
    public void SetParked(bool parked)
    {
        StopForDelivery();IsParked=parked;
        if(parked){rb.interpolation=RigidbodyInterpolation.None;rb.collisionDetectionMode=CollisionDetectionMode.Discrete;rb.isKinematic=true;}
        else{rb.isKinematic=false;rb.collisionDetectionMode=CollisionDetectionMode.Continuous;rb.interpolation=RigidbodyInterpolation.Interpolate;}
    }
    public void ConfigureDeliveryDriving() => reverseSpeedKmh = 4f;

    public void ApplyDeliveryImpact(float retained, float stagger, bool knockback)
    {
        bool boost = PlayerStats.Has(TreasureAbility.HitBoost);
        staggerUntil = Time.time + (boost ? 0 : stagger);
        if (boost) hitBoostUntil = Time.time + 2;
        else speed *= retained;
        if (knockback && !boost) speed = -1.2f;
        var v = transform.forward * speed; v.y = rb.linearVelocity.y; rb.linearVelocity = v;
    }
    public void StopForDelivery()
    {
        speed = throttleInput = brakeInput = steerInput = 0;
        if(rb&&!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
    }

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.Continuous;

        // no friction: the script drives the speed, physics only handles bumps and walls
        var slick = new PhysicsMaterial("MotorcycleSlick")
        {
            dynamicFriction = 0f, staticFriction = 0f,
            frictionCombine = PhysicsMaterialCombine.Minimum,
        };
        foreach (var c in GetComponents<Collider>()) c.material = slick;

        hitbox = GetComponent<CapsuleCollider>();
        if (hitbox != null)
        {
            hitboxRadius = hitbox.radius;
            hitboxHeight = hitbox.height;
            hitboxCenter = hitbox.center;
        }

        if (cameraPivot != null) eyeOffset = cameraPivot.localPosition;
        lookPitch = defaultPitch;
    }

    void OnEnable()
    {
        LockCursor(true);
        PlayerStats.Changed += ApplyHitbox;
        ApplyHitbox();
    }

    void OnDisable()
    {
        LockCursor(false);
        PlayerStats.Changed -= ApplyHitbox;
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
        if (IsParked || PauseMenu.IsPaused || DeliveryLevel.ControlsBlocked || DeliveryInventoryUI.BlocksInput) return;
        HandleCursor();
        ReadDriveInput();
        HandleLook();
        UpdateVisuals();
    }

    void FixedUpdate()
    {
        if (IsParked || PauseMenu.IsPaused || DeliveryLevel.ControlsBlocked || DeliveryInventoryUI.BlocksInput) return;
        float dt = Time.fixedDeltaTime;
        float maxFwd = MaxSpeedKmh / 3.6f, maxRev = reverseSpeedKmh / 3.6f;
        float accel = acceleration * PlayerStats.AccelerationMultiplier;
        if (Time.time < hitBoostUntil) { accel *= 1.35f; maxFwd *= 1.15f; }
        float agility = PlayerStats.SteeringMultiplier;

        // if we hit something, take on the speed the body actually has
        float actual = Vector3.Dot(rb.linearVelocity, transform.forward);
        if (Mathf.Abs(actual) + 0.5f < Mathf.Abs(speed)) speed = actual;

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
        float gripLimit = v > 0.1f ? Mathf.Atan(wheelBase * maxLateralAccel * agility / (v * v)) * Mathf.Rad2Deg : maxSteerAngle;
        float steerLimit = Mathf.Min(maxSteerAngle, gripLimit);
        steer = Mathf.MoveTowards(steer, steerInput * steerLimit, steerSpeed * agility * dt);

        float yawRate = speed / wheelBase * Mathf.Tan(steer * Mathf.Deg2Rad); // rad/s
        rb.MoveRotation(rb.rotation * Quaternion.Euler(0f, yawRate * Mathf.Rad2Deg * dt, 0f));

        Vector3 vel = transform.forward * speed;
        vel.y = rb.linearVelocity.y;
        rb.linearVelocity = vel;
        rb.angularVelocity = Vector3.zero;

        float lateral = speed * yawRate;
        float targetLean = Mathf.Clamp(-Mathf.Atan2(lateral, 9.81f) * Mathf.Rad2Deg, -maxLeanAngle, maxLeanAngle);
        lean = Mathf.Lerp(lean, targetLean, 1f - Mathf.Exp(-6f * dt));
        wheelSpin = Mathf.Repeat(wheelSpin + speed / wheelRadius * Mathf.Rad2Deg * dt, 360f);
    }

    void ReadDriveInput()
    {
        throttleInput = brakeInput = steerInput = 0f;
        var kb = Keyboard.current;
        if (Time.time < staggerUntil) return;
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
        steerInput = Mathf.Clamp(steerInput, -1f, 1f);
    }

    void HandleLook()
    {
        Vector2 look = Vector2.zero;
        if (Mouse.current != null && Cursor.lockState == CursorLockMode.Locked)
            look += Mouse.current.delta.ReadValue() * mouseSensitivity * GameSettings.MouseSensitivity;
        if (Gamepad.current != null)
            look += Gamepad.current.rightStick.ReadValue() * gamepadLookSpeed * Time.deltaTime;

        lookYaw = Mathf.Clamp(lookYaw + look.x, -maxLookYaw, maxLookYaw);
        lookPitch = Mathf.Clamp(lookPitch - look.y, -maxLookPitch, maxLookPitch);

        if (Keyboard.current != null && Keyboard.current.cKey.wasPressedThisFrame)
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
            cameraPivot.localPosition = roll * eyeOffset;
            cameraPivot.localRotation = roll * Quaternion.Euler(lookPitch, lookYaw, 0f);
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
