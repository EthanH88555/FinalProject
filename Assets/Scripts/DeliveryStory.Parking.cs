using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Player parking on the original scooter row and walking between the bike and cafe.</summary>
public sealed partial class DeliveryStory
{
    readonly List<Vector3> pickupBays = new();
    readonly List<LineRenderer> bayLines = new();
    readonly Collider[] bayOverlaps = new Collider[24];
    readonly RaycastHit[] walkHits = new RaycastHit[16];
    readonly List<GameObject> riderParts = new();
    GameObject pickupMarkers;
    Material markerMaterial;
    Camera walkCamera, bikeCamera;
    float walkHeading, walkPitch, nextBayCheck;

    void BeginParking()
    {
        pickupMarkers = new GameObject("神農路取餐停車指示");
        pickupBays.Clear();
        bayLines.Clear();
        foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
        {
            if (r.name != "ParkingPad") continue;
            Bounds b = r.bounds;
            if (b.center.x < 9.5f || b.center.x > 12.8f || b.size.z < 1.5f ||
                Mathf.Abs(b.center.z - CafeEntrance.z) > 38) continue;
            int count = Mathf.Max(1,Mathf.RoundToInt(b.size.z));
            float size = b.size.z / count;
            for (int i=0;i<count;i++)
                pickupBays.Add(new Vector3(b.center.x,b.max.y+.026f,b.min.z+size*(i+.5f)));
        }

        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (!shader) shader = Shader.Find("Sprites/Default");
        if (shader) markerMaterial = new Material(shader);
        var color = new Color(.23f,.94f,.34f);
        var props = new MaterialPropertyBlock();
        props.SetColor("_BaseColor",color);
        props.SetColor("_Color",color);
        foreach (var p in pickupBays)
        {
            var marker = new GameObject("主幹道空車格").AddComponent<LineRenderer>();
            marker.transform.SetParent(pickupMarkers.transform);
            marker.sharedMaterial = markerMaterial;
            marker.startColor = marker.endColor = color;
            marker.SetPropertyBlock(props);
            marker.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            marker.widthMultiplier = .045f;
            marker.loop = true;
            marker.positionCount = 4;
            marker.SetPositions(new[] {p+new Vector3(-.96f,0,-.40f),p+new Vector3(-.96f,0,.40f),
                p+new Vector3(.96f,0,.40f),p+new Vector3(.96f,0,-.40f)});
            bayLines.Add(marker);
        }
        RefreshParking();
    }

    void RefreshParking()
    {
        Vector3 destination = new(10.7f,0,-18);
        float best = float.PositiveInfinity;
        for (int i = 0; i < pickupBays.Count; i++)
        {
            Vector3 p = pickupBays[i];
            bool free = BayOpen(p);
            bayLines[i].enabled = free;
            float score = Vector3.SqrMagnitude(CafeEntrance-p);
            if (!free || score >= best) continue;
            destination = p;
            best = score;
        }
        DeliveryRoute.SetPickupParking(destination,!float.IsPositiveInfinity(best));
        nextBayCheck = Time.time + 1.25f;
    }

    bool BayOpen(Vector3 p)
    {
        int count = Physics.OverlapBoxNonAlloc(p+Vector3.up*.62f,new Vector3(.96f,.40f,.39f),
            bayOverlaps,Quaternion.identity,~0,QueryTriggerInteraction.Collide);
        if (count == bayOverlaps.Length) return false;
        for (int i=0;i<count;i++)
        {
            var c = bayOverlaps[i];
            if (!c || c.transform.IsChildOf(transform)) continue;
            if (c.GetComponentInParent<TrafficVehicle>() || (!c.isTrigger && c.bounds.max.y > p.y + .20f)) return false;
        }
        return true;
    }

    void UpdateParking()
    {
        if (Time.time >= nextBayCheck && Mathf.Abs(transform.position.z-CafeEntrance.z)<90) RefreshParking();
        if (!Interact || Mathf.Abs(GetComponent<MotorcycleController>().SpeedKmh)>4) return;
        float closest = 2.35f * 2.35f;
        Vector3? space = null;
        foreach (var bay in pickupBays)
        {
            float sq = (bay-transform.position).sqrMagnitude;
            if (sq >= closest || !BayOpen(bay)) continue;
            closest = sq;
            space = bay;
        }
        if (space.HasValue) Park(space.Value);
        else view.Subtitle("請停到神農路旁有綠框的空格。",2.6f);
    }

    void Park(Vector3 bay)
    {
        bikeCamera = GetComponentInChildren<Camera>();
        if (!bikeCamera) return;
        PutBike(bay+Vector3.up*.01f,Quaternion.LookRotation(Vector3.right));
        DeliveryRoute.SetDeliveryDeparture(bay);
        walkCamera = new GameObject("步行取餐鏡頭").AddComponent<Camera>();
        walkCamera.CopyFrom(bikeCamera);
        walkCamera.tag = "Untagged";
        bikeCamera.enabled = false;
        walkCamera.transform.position = WalkSurface(bay+Vector3.right*1.3f)+Vector3.up*1.59f;
        walkHeading = 90;
        walkPitch = 7;
        walkCamera.transform.rotation = Quaternion.Euler(walkPitch,walkHeading,0);
        SetRiderVisible(false);
        if (pickupMarkers) pickupMarkers.SetActive(false);
        pickupActionFrame = Time.frameCount;
        run.SetStoryPhase(DeliveryPhase.PickupWalk);
        ShowPickupHint("WASD 步行 · 滑鼠轉頭 · 走進 a咖，在櫃檯按 E / A 取餐");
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

        if (Time.frameCount == pickupActionFrame || !Interact) return;
        if (hasFood && (feet-transform.position).sqrMagnitude < 4.5f)
        {
            StopPickup();
            run.FinishPickup();
        }
        else if (!hasFood && (feet-CafeCounter).sqrMagnitude < 2.6f && InCafe(feet)) CounterDialogue();
        else view.Subtitle(hasFood ? "走回神農路的車格，在機車旁按 E / A 上車。" : "走進 a咖，靠近櫃檯再按 E / A。",2.4f);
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
        if (pickupMarkers) Destroy(pickupMarkers);
        if (markerMaterial) Destroy(markerMaterial);
        if (walkCamera) { walkCamera.enabled = false; Destroy(walkCamera.gameObject); }
        walkCamera = null;
        if (bikeCamera) bikeCamera.enabled = true;
        bikeCamera = null;
        SetRiderVisible(true);
    }
}
