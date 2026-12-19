using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Stopping in front of the a咖 door and walking between the bike and the cafe.</summary>
public sealed partial class DeliveryStory
{
    // The stop covers the road in front of the storefront (the eastbound half of 神農一街), in the cafe's frame:
    // along the facade from the door, and out from the facade line (local z 0, the shop faces local -z).
    const float StopHalfLength = 4.5f, StopNear = .35f, StopFar = 7.2f, StopSpeedKmh = 4f, StopOut = 2.6f;
    static string WalkInHint => MobileControlHints.Pick("WASD 步行 · 滑鼠轉頭 · 走進 a咖，在櫃檯按 E / A 取餐", "搖桿步行、滑動轉頭，走進 a咖，在櫃檯點選互動取餐");
    static string ClerkHint => MobileControlHints.Pick("按 E / A 向店員取餐", "點選互動向店員取餐");
    readonly RaycastHit[] walkHits = new RaycastHit[16];
    readonly List<GameObject> riderParts = new();
    Camera walkCamera, bikeCamera;
    MotorcycleController parkingBike;
    internal Transform WalkingView => walkCamera ? walkCamera.transform : null;
    int csieParkFrame;
    internal bool AtCsieDoor => walkCamera &&
        Vector3.Distance(walkCamera.transform.position - Vector3.up * 1.59f, Ground(DeliveryRoute.CsieDoor)) <= DeliveryRoute.HandoffRadius;
    float walkHeading, walkPitch;

    /// <summary>Called when the ride to a咖 starts: the guide and the distance point at the storefront.</summary>
    void BeginCafeStop()
    {
        DeliveryRoute.SetPickupStop(cafeFrame ? cafeFrame.TransformPoint(new Vector3(DoorX,0,-StopOut)) :
            CafeEntrance+Vector3.forward*StopOut);
        HidePickupHint();
    }

    /// <summary>Distance in front of the storefront line (positive on the street side).</summary>
    float OutFromCafe(Vector3 point) => cafeFrame ? -cafeFrame.InverseTransformPoint(point).z : point.z-CafeEntrance.z;

    bool AtCafeStop()
    {
        if (!cafeFrame) return false;
        Vector3 local = cafeFrame.InverseTransformPoint(transform.position);
        float outward = -local.z;
        if (Mathf.Abs(local.x-DoorX) > StopHalfLength || outward < StopNear || outward > StopFar) return false;
        if (!parkingBike) parkingBike = GetComponent<MotorcycleController>();
        return parkingBike && Mathf.Abs(parkingBike.SpeedKmh) < StopSpeedKmh;
    }

    void UpdateCafeStop()
    {
        // Only once the bike has stopped in front of a咖 does the dismount prompt appear.
        if (!AtCafeStop())
        {
            HidePickupHint();
            return;
        }
        ShowPickupHint(MobileControlHints.Pick("按 E 下車", "點選互動下車"));
        if (Interact) Dismount();
    }

    void Dismount()
    {
        Vector3 stop = transform.position;
        PutBike(stop,Quaternion.Euler(0,transform.eulerAngles.y,0));
        DeliveryRoute.SetDeliveryDeparture(stop);
        // Step off on the side facing the cafe, or the road side when the bike stands against the storefront.
        Vector3 side = Vector3.ProjectOnPlane(transform.right,Vector3.up).normalized;
        if (Vector3.Dot(side,CafeEntrance-stop) < 0) side = -side;
        Vector3 feet = stop+side*1.1f;
        if (OutFromCafe(feet) < .55f) feet = stop-side*1.1f;
        if (!OpenWalkCamera("步行取餐鏡頭", WalkSurface(feet), CafeEntrance)) return;
        pickupActionFrame = Time.frameCount;
        run.SetStoryPhase(DeliveryPhase.PickupWalk);
        ShowPickupHint(WalkInHint);
    }

    internal void BeginCsieWalk()
    {
        Vector3 feet = DeliveryRoute.CsieWalkStart;
        Vector3 towardCrossing = DeliveryRoute.PointsFor(DeliveryPhase.FinalWalk)[1];
        if (!OpenWalkCamera("步行交餐鏡頭", Ground(feet), towardCrossing)) return;
        view.Subtitle("", 0);
        HidePickupHint();
        GameProgress.StopLevel();
        csieParkFrame = Time.frameCount;
        run.SetStoryPhase(DeliveryPhase.FinalWalk);
    }

    internal void EndCsieWalk()
    {
        HidePickupHint();
        StopParking();
    }

    bool OpenWalkCamera(string cameraName, Vector3 feet, Vector3 facing)
    {
        bikeCamera = GetComponentInChildren<Camera>();
        if (!bikeCamera) return false;
        walkCamera = new GameObject(cameraName).AddComponent<Camera>();
        walkCamera.CopyFrom(bikeCamera);
        walkCamera.tag = "Untagged";
        bikeCamera.enabled = false;
        walkCamera.transform.position = feet+Vector3.up*1.59f;
        Vector3 look = facing-feet;
        walkHeading = Mathf.Atan2(look.x,look.z)*Mathf.Rad2Deg;
        walkPitch = 7;
        walkCamera.transform.rotation = Quaternion.Euler(walkPitch,walkHeading,0);
        SetRiderVisible(false);
        return true;
    }

    void SetRiderVisible(bool visible)
    {
        if (visible)
        {
            foreach (var part in riderParts) if (part) part.SetActive(true);
            riderParts.Clear();
            return;
        }
        foreach (var child in GetComponentsInChildren<Transform>())
        {
            if (child.name is not ("RiderArms" or "HandL" or "HandR" or "Glove" or "Courier" or "CourierJacket" or "CourierLegs" or "RiderLegs"
                or "FullFaceHelmet" or "CourierPants" or "CourierShoes" or "CourierBody")) continue;
            if (!child.gameObject.activeSelf) continue;
            riderParts.Add(child.gameObject);
            child.gameObject.SetActive(false);
        }
    }

    void Walk()
    {
        if (!walkCamera) return;
        Vector3 feet = MoveOnFoot(false);
        bool nearCounter = !hasFood && (feet-CafeCounter).sqrMagnitude < 2.6f && InCafe(feet);
        if (!hasFood)
        {
            string hint = nearCounter && cafeClerk ? ClerkHint : WalkInHint;
            if (hint == ClerkHint && (!walkHint || walkHint.text != ClerkHint)) view.Subtitle("",0);
            ShowPickupHint(hint);
        }
        if (Time.frameCount == pickupActionFrame || !Interact) return;
        if (hasFood && (feet-transform.position).sqrMagnitude < 4.5f)
        {
            StopPickup();
            run.FinishPickup();
        }
        else if (nearCounter) CounterDialogue();
        else view.Subtitle(hasFood ? MobileControlHints.Pick("走回 a咖 門口的機車旁，按 E / A 上車。", "走回 a咖 門口的機車旁，點選互動上車。") : MobileControlHints.Pick("走進 a咖，靠近櫃檯再按 E / A。", "走進 a咖，靠近櫃檯再點選互動。"),2.4f);
    }

    internal void UpdateCsieParkHint()
    {
        if (run.CanParkAtCsie) ShowPickupHint(MobileControlHints.Pick("按 E 下車", "點選互動下車"));
        else HidePickupHint();
    }

    void WalkToCsieDoor()
    {
        if (!walkCamera) return;
        MoveOnFoot(true);
        if (AtCsieDoor) HidePickupHint();
        else ShowPickupHint("沿路線走到資工館正門交餐");
        if (Time.frameCount != csieParkFrame && Interact) run.HandOffAtCsie();
    }

    Vector3 MoveOnFoot(bool toCsie)
    {
        var k = Keyboard.current;
        float forward = (k?.wKey.isPressed == true || k?.upArrowKey.isPressed == true ? 1 : 0) - (k?.sKey.isPressed == true || k?.downArrowKey.isPressed == true ? 1 : 0);
        float right = (k?.dKey.isPressed == true || k?.rightArrowKey.isPressed == true ? 1 : 0) - (k?.aKey.isPressed == true || k?.leftArrowKey.isPressed == true ? 1 : 0);
        float dt = Mathf.Min(.05f,Time.unscaledDeltaTime);
        if (Mouse.current != null && Cursor.lockState == CursorLockMode.Locked)
        {
            Vector2 look = Mouse.current.delta.ReadValue()*.13f*GameSettings.MouseSensitivity;
            walkHeading += look.x;
            walkPitch = Mathf.Clamp(walkPitch-look.y,-65,70);
        }
        var pad = Gamepad.current;
        if (pad != null)
        {
            var stick = pad.leftStick.ReadValue();
            if (stick.sqrMagnitude > .02f) { forward = stick.y; right = stick.x; }
            walkHeading += pad.rightStick.x.ReadValue()*125f*dt;
            walkPitch = Mathf.Clamp(walkPitch-pad.rightStick.y.ReadValue()*100f*dt,-65,70);
        }
        if (MobileInput.Mode == MobileControlMode.Walk)
        {
            var move = MobileInput.Move; // dead zone already applied by MobilePointer
            if (move != Vector2.zero) { forward = move.y; right = move.x; }
            Vector2 look = MobilePointer.LookDegrees; // swipe distance: not scaled by time
            walkHeading += look.x;
            walkPitch = Mathf.Clamp(walkPitch-look.y,-65,70);
        }
        var cam = walkCamera.transform;
        Vector3 motion = Quaternion.Euler(0,walkHeading,0)*Vector3.ClampMagnitude(new Vector3(right,0,forward),1)*(4.4f*dt);
        Vector3 feet = cam.position-Vector3.up*1.59f;
        if (motion.sqrMagnitude > .00001f)
        {
            // Separate axes allow sliding along parked scooters, furnishings and door frames.
            feet = TryWalk(feet,new Vector3(motion.x,0,0),toCsie);
            feet = TryWalk(feet,new Vector3(0,0,motion.z),toCsie);
            cam.position = feet+Vector3.up*1.59f;
        }
        cam.rotation = Quaternion.Euler(walkPitch,walkHeading,0);
        return feet;
    }

    Vector3 TryWalk(Vector3 feet,Vector3 step,bool toCsie)
    {
        if (step.sqrMagnitude < .000001f) return feet;
        Vector3 target = feet + step;
        if (!toCsie && (target.x < 8.9f || target.x > 49 || Mathf.Abs(target.z) > 46 || !CafeAllowsStep(feet,target))) return feet;
        // The sphere reaches the old cafe facade box before the player's feet cross the threshold.
        bool cafe = !toCsie && (InCafe(feet) || InCafe(target) || NearCafeDoor(target));
        int hits = Physics.SphereCastNonAlloc(feet+Vector3.up*.8f,.215f,step.normalized,walkHits,step.magnitude,
            ~0,QueryTriggerInteraction.Ignore);
        for (int i=0;i<hits;i++)
        {
            var c = walkHits[i].collider;
            if (c.transform.IsChildOf(transform) && walkHits[i].distance < .22f) continue;
            if (cafe && IsCafeShell(c)) continue;
            return feet;
        }
        if (!toCsie) return WalkSurface(target);
        // Allow ordinary kerbs and steps without snapping up onto planters or the entrance roof.
        if (!Physics.Raycast(target+Vector3.up*.35f,Vector3.down,out var floor,.85f,~0,QueryTriggerInteraction.Ignore))
            return feet;
        return floor.point;
    }

    void StopParking()
    {
        if (walkCamera) { walkCamera.enabled = false; Destroy(walkCamera.gameObject); }
        walkCamera = null;
        if (bikeCamera) bikeCamera.enabled = true;
        bikeCamera = null;
        SetRiderVisible(true);
    }
}
