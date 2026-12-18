using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Stopping in front of the a咖 door and walking between the bike and the cafe.</summary>
public sealed partial class DeliveryStory
{
    // The stop covers the road in front of the storefront (the eastbound half of 神農一街), in the cafe's frame:
    // along the facade from the door, and out from the facade line (local z 0, the shop faces local -z).
    const float StopHalfLength = 4.5f, StopNear = .35f, StopFar = 7.2f, StopSpeedKmh = 4f, StopOut = 2.6f;
    const string WalkInHint = "WASD 步行 · 滑鼠轉頭 · 走進 a咖，在櫃檯按 E / A 取餐";
    const string ClerkHint = "按 E / A 向店員取餐";
    readonly RaycastHit[] walkHits = new RaycastHit[16];
    readonly List<GameObject> riderParts = new();
    Camera walkCamera, bikeCamera;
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
        return Mathf.Abs(local.x-DoorX) <= StopHalfLength && outward >= StopNear && outward <= StopFar &&
            Mathf.Abs(GetComponent<MotorcycleController>().SpeedKmh) < StopSpeedKmh;
    }

    void UpdateCafeStop()
    {
        // Only once the bike has stopped in front of a咖 does the dismount prompt appear.
        if (!AtCafeStop())
        {
            HidePickupHint();
            return;
        }
        ShowPickupHint("按 E / A 下車");
        if (Interact) Dismount();
    }

    void Dismount()
    {
        bikeCamera = GetComponentInChildren<Camera>();
        if (!bikeCamera) return;
        Vector3 stop = transform.position;
        PutBike(stop,Quaternion.Euler(0,transform.eulerAngles.y,0));
        DeliveryRoute.SetDeliveryDeparture(stop);
        // Step off on the side facing the cafe, or the road side when the bike stands against the storefront.
        Vector3 side = Vector3.ProjectOnPlane(transform.right,Vector3.up).normalized;
        if (Vector3.Dot(side,CafeEntrance-stop) < 0) side = -side;
        Vector3 feet = stop+side*1.1f;
        if (OutFromCafe(feet) < .55f) feet = stop-side*1.1f;
        walkCamera = new GameObject("步行取餐鏡頭").AddComponent<Camera>();
        walkCamera.CopyFrom(bikeCamera);
        walkCamera.tag = "Untagged";
        bikeCamera.enabled = false;
        walkCamera.transform.position = WalkSurface(feet)+Vector3.up*1.59f;
        Vector3 toDoor = CafeEntrance-feet;
        walkHeading = Mathf.Atan2(toDoor.x,toDoor.z)*Mathf.Rad2Deg;
        walkPitch = 7;
        walkCamera.transform.rotation = Quaternion.Euler(walkPitch,walkHeading,0);
        SetRiderVisible(false);
        pickupActionFrame = Time.frameCount;
        run.SetStoryPhase(DeliveryPhase.PickupWalk);
        ShowPickupHint(WalkInHint);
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
        var cam = walkCamera.transform;
        Vector3 motion = Quaternion.Euler(0,walkHeading,0)*Vector3.ClampMagnitude(new Vector3(right,0,forward),1)*(4.4f*dt);
        Vector3 feet = cam.position-Vector3.up*1.59f;
        if (motion.sqrMagnitude > .00001f)
        {
            // Separate axes allow sliding along parked scooters, furnishings and door frames.
            feet = TryWalk(feet,new Vector3(motion.x,0,0));
            feet = TryWalk(feet,new Vector3(0,0,motion.z));
            cam.position = feet+Vector3.up*1.59f;
        }
        cam.rotation = Quaternion.Euler(walkPitch,walkHeading,0);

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
        else view.Subtitle(hasFood ? "走回 a咖 門口的機車旁，按 E / A 上車。" : "走進 a咖，靠近櫃檯再按 E / A。",2.4f);
    }

    Vector3 TryWalk(Vector3 feet,Vector3 step)
    {
        if (step.sqrMagnitude < .000001f) return feet;
        Vector3 target = feet + step;
        if (target.x < 8.9f || target.x > 49 || Mathf.Abs(target.z) > 46 || !CafeAllowsStep(feet,target)) return feet;
        // The sphere reaches the old facade box before the player's feet cross the threshold.
        bool cafe = InCafe(feet) || InCafe(target) || NearCafeDoor(target);
        int hits = Physics.SphereCastNonAlloc(feet+Vector3.up*.8f,.215f,step.normalized,walkHits,step.magnitude,
            ~0,QueryTriggerInteraction.Ignore);
        for (int i=0;i<hits;i++)
        {
            var c = walkHits[i].collider;
            if (c.transform.IsChildOf(transform) && walkHits[i].distance < .22f) continue;
            if (cafe && IsCafeShell(c)) continue;
            return feet;
        }
        return WalkSurface(target);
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
