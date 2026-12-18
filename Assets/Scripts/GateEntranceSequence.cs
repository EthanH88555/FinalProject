using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Stage 1 -> 2 only. Animates cloned actors with unscaled time while DeliveryRun freezes the world.</summary>
public sealed partial class GateEntranceSequence : MonoBehaviour
{
    public enum Moment { Approach, NearMiss, Freeze, Brake, Ready, Balance, Result }
    public Moment Current { get; private set; }
    public bool Active { get; private set; }
    public GateMealBalance Game { get; private set; }
    public float BrakeAmount { get; private set; }
    public float MomentElapsed => elapsed;
    public bool BrakeFailed { get; private set; }
    public bool CanContinue => !BrakeFailed && (finalResult != null || Game.Lost == 0 || originalMeals - Game.Lost >= DeliveryRules.MinMealsOnArrival);

    DeliveryRun run;
    MotorcycleController bike;
    Rigidbody bikeBody;
    RigidbodyInterpolation savedInterpolation;
    Vector3 savedPosition;
    Quaternion savedRotation;
    bool bikePlaced, cameraWasEnabled, resultApplied;
    Camera riderCamera, shotCamera;
    Canvas mapCanvas;
    bool mapWasEnabled;
    GateEntranceCast cast;
    TrafficSystem hiddenTraffic;   // off the map while the cast plays, so nobody walks through a frozen car
    const float ClearOnResume = 30f;   // m around the bike kept free of traffic when the ride resumes
    Vector3 origin, forward, right;
    float elapsed;
    int originalMeals, lastLost;
    System.Action<int> finalResult;
    const float BrakeWindow = 3.5f;
#if UNITY_EDITOR
    public bool PreviewDriven { get; set; }
    public void PreviewTick(float dt, float input, bool braking) => Tick(dt, input, braking);
#endif

    public void Begin(DeliveryRun owner) => Begin(owner,new Vector3(26.64f,0,206.82f) +
        new Vector3(.3420201f,0,.9396926f)*10f,new Vector3(.3420201f,0,.9396926f),null);

    public void BeginFinal(DeliveryRun owner,Vector3 crossing,Vector3 heading,System.Action<int> finished) =>
        Begin(owner,crossing,heading,finished);

    void Begin(DeliveryRun owner,Vector3 opening,Vector3 heading,System.Action<int> finished)
    {
        if (Active) return;
        run = owner;
        bike = owner.GetComponent<MotorcycleController>();
        riderCamera = bike.GetComponentInChildren<Camera>();
        var prefab = Resources.Load<GateEntranceCast>("GateEntranceCast");
        if (!riderCamera || !prefab)
        {
            Debug.LogError("校門過場缺少 GateEntranceCast 或玩家相機，請執行 Tools → 校門過場 → 建立過場資源。");
            if (finished != null) finished(0);
            else owner.FinishGateIntro();
            return;
        }
        Active = true;
        finalResult = finished;
        resultApplied = bikePlaced = BrakeFailed = false;
        originalMeals = PlayerStats.Deliveries;
        Game = new GateMealBalance();
        // The avenue's right-hand inbound lane, just past the roundabout and before the bridge.
        forward = heading;
        right = new Vector3(forward.z, 0, -forward.x);
        origin = opening;
        if (Physics.Raycast(origin + Vector3.up * 5, Vector3.down, out var ground, 10,
            ~0, QueryTriggerInteraction.Ignore)) origin.y = ground.point.y;
        cast = Instantiate(prefab);
        cast.name = "GateEntrance_Actors_Runtime";
        hiddenTraffic = TrafficSystem.Instance;
        if (hiddenTraffic) hiddenTraffic.HideForCutscene();
        if (finalResult != null) cast.right.gameObject.SetActive(false);
        cameraWasEnabled = riderCamera.enabled;
        var minimap = FindAnyObjectByType<Minimap>();
        if (minimap)
        {
            mapCanvas = minimap.GetComponentInParent<Canvas>();
            if (mapCanvas) { mapWasEnabled = mapCanvas.enabled; mapCanvas.enabled = false; }
        }
        shotCamera = new GameObject("GateEntrance_Camera_Runtime").AddComponent<Camera>();
        shotCamera.CopyFrom(riderCamera);
        shotCamera.tag = "Untagged";
        shotCamera.depth = riderCamera.depth + 1;
        riderCamera.enabled = false;
        bikeBody = bike.GetComponent<Rigidbody>();
        savedPosition = bikeBody.position;
        savedRotation = bikeBody.rotation;
        savedInterpolation = bikeBody.interpolation;
        bike.StopForDeliveryInterlude();
        bikeBody.interpolation = RigidbodyInterpolation.None;
        BuildView();
        CursorLock.Set(false);
        Enter(finalResult != null ? Moment.NearMiss : Moment.Approach);
    }

    void Enter(Moment next)
    {
        Current = next;
        elapsed = 0;
        if (next == Moment.Brake)
        {
            BrakeAmount = 0;
            PutBike(-12f);
        }
        if (next == Moment.Balance)
        {
            Game.Reset();
            lastLost = 0;
        }
        RefreshView();
    }

    void Update()
    {
#if UNITY_EDITOR
        if (PreviewDriven) return;
#endif
        if (!Active || PauseMenu.IsPaused || !Application.isFocused) return;
        if (!run || run.Phase != DeliveryPhase.GateIntro) { Release(); return; }
        float dt = Mathf.Min(Time.unscaledDeltaTime, .08f);
        bool held = Keyboard.current?.sKey.isPressed == true || Keyboard.current?.downArrowKey.isPressed == true ||
            (Gamepad.current != null && Gamepad.current.leftTrigger.ReadValue() > .3f);
        Tick(dt, ReadBalanceInput(), held);
    }

    void Tick(float dt, float balanceInput, bool brakeHeld)
    {
        if (!Active || PauseMenu.IsPaused) return;
        dt = Mathf.Clamp(dt, 0, .08f);
        elapsed += dt;
        if (finalResult == null && Current is Moment.Brake or Moment.Ready or Moment.Balance)
        {
            cast.car.transform.position += forward * (dt * 6.5f);
            cast.car.Drive(dt * 6.5f, dt);
        }
        switch (Current)
        {
            case Moment.Approach:
                PlaceActors(Mathf.Lerp(-11, -3, Mathf.Clamp01(elapsed / 2.7f)), 0, dt);
                Shot(8.4f, 3.7f, -5.5f, 1, 0);
                if (elapsed >= 2.7f) Enter(Moment.NearMiss);
                break;
            case Moment.NearMiss:
                float dodge = Mathf.SmoothStep(0, 1, elapsed / 1.05f);
                if (finalResult != null)
                {
                    cast.car.transform.SetPositionAndRotation(World(-1.9f,0,-1.3f + 1.2f*dodge),Quaternion.LookRotation(forward));
                    cast.car.SetLights(true,0,false);
                    cast.left.transform.SetPositionAndRotation(World(Mathf.Lerp(7,-4,dodge),0,1.2f),Quaternion.LookRotation(-right));
                    cast.left.Animate(2f,dt);
                    Shot(2.5f,2.4f,-7.9f,1,1);
                }
                else
                {
                    PlaceActors(Mathf.Lerp(-3, 5, dodge), dodge, dt);
                    Shot(7.8f, 3, 1, 1, 1);
                }
                if (elapsed >= 1.05f) Enter(Moment.Freeze);
                break;
            case Moment.Freeze:
                if (elapsed >= 1.25f) Enter(Moment.Brake);
                break;
            case Moment.Brake:
                BrakeAmount = Mathf.Clamp01(BrakeAmount + (brakeHeld ? dt / .85f : -dt * .12f));
                PutBike(-12 + Mathf.Min(elapsed, 2.5f) * 1.4f);
                RiderShot(0);
                if (BrakeAmount >= 1) Enter(Moment.Ready);
                else if (elapsed >= BrakeWindow) { BrakeFailed = true; Enter(Moment.Result); }
                break;
            case Moment.Ready:
                RiderShot(0);
                if (elapsed >= 2f) Enter(Moment.Balance);
                break;
            case Moment.Balance:
                Game.Step(dt, balanceInput);
                RiderShot(Game.Tilt);
                if (Game.Lost != lastLost)
                {
                    lastLost = Game.Lost;
                    bike.PlayDeliveryHitFeedback();
                }
                if (Game.Finished) Enter(Moment.Result);
                break;
            case Moment.Result:
                if (Keyboard.current?.rKey.wasPressedThisFrame == true || Gamepad.current?.buttonWest.wasPressedThisFrame == true) Retry();
                else if (Keyboard.current?.enterKey.wasPressedThisFrame == true || Gamepad.current?.buttonSouth.wasPressedThisFrame == true) Continue();
                break;
        }
        AnimateView();
    }

    static float ReadBalanceInput()
    {
        var k = Keyboard.current;
        float input = 0;
        if (k != null)
        {
            if (k.aKey.isPressed || k.leftArrowKey.isPressed) input--;
            if (k.dKey.isPressed || k.rightArrowKey.isPressed) input++;
        }
        if (Gamepad.current != null)
        {
            float stick = Gamepad.current.leftStick.x.ReadValue();
            if (Mathf.Abs(stick) > .15f) input = stick;
            else if (Mathf.Abs(Gamepad.current.dpad.x.ReadValue()) > .1f) input = Gamepad.current.dpad.x.ReadValue();
        }
        return Mathf.Clamp(input, -1, 1);
    }

    Vector3 World(float x, float y, float z) => origin + right * x + Vector3.up * y + forward * z;

    void PlaceActors(float carZ, float dodge, float dt)
    {
        cast.car.transform.SetPositionAndRotation(World(0, 0, carZ), Quaternion.LookRotation(forward));
        cast.car.Drive(dt * 4, dt);
        cast.car.SetLights(false, 0, false);
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1 : 1;
            Pedestrian person = i == 0 ? cast.left : cast.right;
            person.transform.SetPositionAndRotation(World(side * (.65f + dodge * 2.6f),
                Mathf.Sin(dodge * Mathf.PI) * .22f, 1 + side * .4f),
                Quaternion.LookRotation(Vector3.Lerp(right * -side, right * side, dodge).sqrMagnitude > .01f
                    ? Vector3.Lerp(right * -side, right * side, dodge) : forward));
            person.Animate(dodge > 0 ? 3 : .4f, dt);
            if (dodge > 0) person.model.localRotation = Quaternion.Euler(-12 * Mathf.Sin(dodge * Mathf.PI), 0, side * -18 * Mathf.Sin(dodge * Mathf.PI));
        }
    }

    void Shot(float x, float y, float z, float aimY, float aimZ)
    {
        shotCamera.transform.SetPositionAndRotation(World(x, y, z),
            Quaternion.LookRotation(World(0, aimY, aimZ) - World(x, y, z)));
        shotCamera.fieldOfView = 59;
    }

    void RiderShot(float tilt)
    {
        shotCamera.transform.SetPositionAndRotation(riderCamera.transform.position,
            Quaternion.LookRotation(forward + Vector3.down * .035f) * Quaternion.Euler(0, 0, -tilt * 2.6f));
        shotCamera.fieldOfView = riderCamera.fieldOfView;
    }

    void PutBike(float z)
    {
        bikePlaced = true;
        Vector3 p = World(0, .04f, z);
        bikeBody.position = p;
        bikeBody.rotation = Quaternion.LookRotation(forward);
        bike.transform.SetPositionAndRotation(p, bikeBody.rotation);
    }

    public void Retry()
    {
        if (!Active || Current != Moment.Result || PauseMenu.IsPaused) return;
        BrakeFailed = false;
        Game.Reset();
        if (finalResult == null) PlaceActors(5, 1, 1f / 60);
        Enter(Moment.Brake); // never make a failed attempt replay the establishing shot
    }

    public void Continue()
    {
        if (!Active || Current != Moment.Result || PauseMenu.IsPaused || !CanContinue || resultApplied) return;
        resultApplied = true;
        int lost = Game.Lost;
        var final = finalResult;
        var owner = run;
        Release();
        if (final != null) final(lost);
        else
        {
            if (lost > 0) PlayerStats.AddDeliveries(-lost);
            owner.FinishGateIntro();
        }
    }

    void OnDisable() => Release();

    void Release()
    {
        if (!Active) return;
        Active = false;
        finalResult = null;
        // Aborting before the scripted stop restores the original location; a completed stop stays on the inbound lane.
        if (bikeBody)
        {
            if (!bikePlaced) { bikeBody.position = savedPosition; bikeBody.rotation = savedRotation; }
            bikeBody.interpolation = savedInterpolation;
        }
        if (bike) bike.StopForDeliveryInterlude();
        if (riderCamera) riderCamera.enabled = cameraWasEnabled;
        if (mapCanvas) mapCanvas.enabled = mapWasEnabled;
        if (shotCamera) { shotCamera.enabled = false; Destroy(shotCamera.gameObject); }
        if (cast) Destroy(cast.gameObject);
        if (hiddenTraffic) hiddenTraffic.ShowAfterCutscene(bike ? bike.transform.position : origin, ClearOnResume);
        hiddenTraffic = null;
        DestroyView();
        CursorLock.Set(false);
    }
}
