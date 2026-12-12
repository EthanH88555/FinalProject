using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Park in an actual empty bay, walk to the counter, then return to the same scooter.</summary>
[DefaultExecutionOrder(-20)]
public class DeliveryTraversal : MonoBehaviour
{
    public DeliveryLevel level;
    public bool OnFoot { get; private set; }
    public bool HasFood { get; private set; }
    public Transform Walker { get; private set; }
    public Vector3 WalkingVelocity { get; private set; }
    public Vector3 Position => OnFoot&&Walker?Walker.position:level.Bike.transform.position;
    public Transform ActiveTransform => OnFoot&&Walker?Walker:level.Bike.transform;
    public DeliveryParking Parking { get; private set; }
    public Vector3 CounterPoint => level.Target.counterPoint;
    public bool NearCounter => OnFoot&&!HasFood&&FlatDistance(Position,CounterPoint)<2.35f;
    public bool NearBike => OnFoot&&FlatDistance(Position,level.Bike.transform.position)<2.8f;
    public string Hint { get; private set; }
    CharacterController feet;Camera eye;Transform eyeParent;Vector3 eyePosition;Quaternion eyeRotation;
    GameObject[] hands;Minimap map;float yaw,pitch,fall,stunUntil,nextHint;DeliveryParking.Space nearest;bool hasSpace;
    public static float FlatDistance(Vector3 a,Vector3 b)=>Vector2.Distance(new Vector2(a.x,a.z),new Vector2(b.x,b.z));
    void Start()
    {
        Parking=gameObject.AddComponent<DeliveryParking>();Parking.Initialise(level);
        foreach(var c in level.Bike.GetComponentsInChildren<Camera>())if(c.isActiveAndEnabled){eye=c;break;}
        eyeParent=eye.transform.parent;eyePosition=eye.transform.localPosition;eyeRotation=eye.transform.localRotation;
        hands=new GameObject[3];int i=0;foreach(var n in new[]{"RiderArms","HandL","HandR"})foreach(var t in level.Bike.GetComponentsInChildren<Transform>())if(t.name==n){hands[i++]=t.gameObject;break;}
        var go=new GameObject("Delivery_OnFoot_Player",typeof(CharacterController));go.transform.SetParent(transform,false);Walker=go.transform;
        feet=go.GetComponent<CharacterController>();feet.height=1.72f;feet.radius=.28f;feet.center=new Vector3(0,.88f,0);feet.stepOffset=.3f;feet.slopeLimit=45;feet.skinWidth=.025f;
        go.AddComponent<DeliveryWalkerContacts>().owner=this;go.SetActive(false);map=FindAnyObjectByType<Minimap>();
        CreateShopkeeper();
    }
    void CreateShopkeeper()
    {
        if(!level.config.shopkeeperPrefab)return;
        var npc=Instantiate(level.config.shopkeeperPrefab,CounterPoint,Quaternion.LookRotation(level.Target.counterForward),transform);
        npc.name="Pickup_Shopkeeper_"+level.Target.displayName;
        var label=new GameObject("TalkPrompt");label.transform.SetParent(npc.transform,false);label.transform.localPosition=new Vector3(0,2.02f,0);
        var text=label.AddComponent<TMPro.TextMeshPro>();text.font=level.config.font;text.text="E 領餐";text.fontSize=2.6f;text.alignment=TMPro.TextAlignmentOptions.Center;text.color=new Color(.35f,1,.8f);text.rectTransform.sizeDelta=new Vector2(3,.6f);
        label.AddComponent<DeliveryFacingLabel>();
    }
    void Update()
    {
        if(PauseMenu.IsPaused||DeliveryInventoryUI.BlocksInput||PickupInteraction.BlocksInput||DeliveryLevel.IsResult||level.Run.State!=DeliveryRunState.Riding)return;
        if(OnFoot)Walk();
        if(Time.time>=nextHint){nextHint=Time.time+.15f;RefreshHint();}
        if(Keyboard.current?.eKey.wasPressedThisFrame==true||Gamepad.current?.buttonWest.wasPressedThisFrame==true){
            if(!OnFoot)TryPark();else if(NearCounter)TryTalk();else if(NearBike)TryMount();else level.Announce(HasFood?"回到機車旁按 E 上車":"走到店員面前按 E 領餐");
        }
    }
    void RefreshHint()
    {
        if(OnFoot){Hint=NearCounter?"[E] 與店員交談・領餐":NearBike?"[E] 上車":HasFood?"餐點已領取，回到機車旁上車":"步行到目標店家，靠近店員按 E";return;}
        hasSpace=Parking.Nearest(level.Bike.transform.position,3.2f,out nearest);
        Hint=hasSpace?(Mathf.Abs(level.Bike.SpeedKmh)>3?"找到空格：先煞停，再按 E 停車":"[E] 停車並下車") : "尋找主幹道旁空停車格（綠框），煞停後按 E";
    }
    public bool TryPark()
    {
        if(OnFoot||level.Run.State!=DeliveryRunState.Riding||PickupInteraction.IsOpen)return false;
        if(Mathf.Abs(level.Bike.SpeedKmh)>3){level.Announce("先煞停到 3 km/h 以下");return false;}
        if(!Parking.Nearest(level.Bike.transform.position,3.2f,out var s)){level.Announce("這裡沒有可停的空格，請找主幹道旁的空位");return false;}
        var step=new Vector3(Mathf.Sign(s.position.x)*(Mathf.Abs(s.position.x)+1.75f),s.position.y+.2f,s.position.z);
        if(!SafeStep(ref step)){level.Announce("下車位置被擋住，請換另一個空格");return false;}
        level.Bike.SetParked(true);var rb=level.Bike.GetComponent<Rigidbody>();var rotation=Quaternion.Euler(0,s.yaw,0);
        rb.position=s.position;rb.rotation=rotation;level.Bike.transform.SetPositionAndRotation(s.position,rotation);Physics.SyncTransforms();
        Walker.position=step;yaw=s.yaw;pitch=8;fall=0;Walker.rotation=Quaternion.Euler(0,yaw,0);Walker.gameObject.SetActive(true);OnFoot=true;
        eye.transform.SetParent(Walker,false);eye.transform.localPosition=new Vector3(0,1.62f,0);eye.transform.localRotation=Quaternion.Euler(pitch,0,0);
        foreach(var hand in hands)if(hand)hand.SetActive(false);
        if(map)map.Follow(Walker);Parking.SetGuides(false);level.Announce("已停好車・WASD 步行，滑鼠轉頭");RefreshHint();return true;
    }
    bool SafeStep(ref Vector3 position)
    {
        if(!Physics.Raycast(position+Vector3.up*3,Vector3.down,out var ground,5,~0,QueryTriggerInteraction.Ignore)||ground.normal.y<.7f)return false;
        position.y=ground.point.y+.035f;
        return !Physics.CheckCapsule(position+Vector3.up*.4f,position+Vector3.up*1.4f,.27f,~0,QueryTriggerInteraction.Ignore);
    }
    void Walk()
    {
        var kb=Keyboard.current;Vector2 move=Vector2.zero,look=Vector2.zero;
        if(Cursor.lockState!=CursorLockMode.Locked){if(Mouse.current?.leftButton.wasPressedThisFrame==true)CursorLock.Set(true);return;}
        if(kb!=null){move.x=(kb.dKey.isPressed?1:0)-(kb.aKey.isPressed?1:0);move.y=(kb.wKey.isPressed?1:0)-(kb.sKey.isPressed?1:0);}
        if(Mouse.current!=null)look=Mouse.current.delta.ReadValue()*.1f*GameSettings.MouseSensitivity;
        if(Gamepad.current!=null){move+=Gamepad.current.leftStick.ReadValue();look+=Gamepad.current.rightStick.ReadValue()*140*Time.deltaTime;}
        yaw+=look.x;pitch=Mathf.Clamp(pitch-look.y,-75,75);Walker.rotation=Quaternion.Euler(0,yaw,0);eye.transform.localRotation=Quaternion.Euler(pitch,0,0);
        float speed=kb?.leftShiftKey.isPressed==true?5:3.4f;if(Time.time<stunUntil)speed=0;
        var velocity=Walker.TransformDirection(new Vector3(move.x,0,move.y).normalized)*speed;
        fall=feet.isGrounded?-2:fall-18*Time.deltaTime;feet.Move((velocity+Vector3.up*fall)*Time.deltaTime);WalkingVelocity=feet.velocity;
    }
    public bool TryTalk()
    {
        if(!NearCounter||PauseMenu.IsPaused||PickupInteraction.IsOpen)return false;
        level.Interaction.Begin();return true;
    }
    public void ReceiveFood(){HasFood=true;level.Announce("領餐成功！回到自己的機車旁按 E 上車",4);RefreshHint();}
    public bool TryMount()
    {
        if(!NearBike||PickupInteraction.IsOpen||PauseMenu.IsPaused)return false;
        eye.transform.SetParent(eyeParent,false);eye.transform.localPosition=eyePosition;eye.transform.localRotation=eyeRotation;
        OnFoot=false;Walker.gameObject.SetActive(false);foreach(var hand in hands)if(hand)hand.SetActive(true);
        level.Bike.SetParked(false);if(map)map.Follow(level.Bike.transform);Parking.SetGuides(true);CursorLock.Set(true);
        if(HasFood)level.CompletePickupRun();else level.Announce("已上車，仍需到店家領餐");RefreshHint();return true;
    }
    public void Stagger(float seconds){stunUntil=Time.time+seconds;}
}

public class DeliveryWalkerContacts : MonoBehaviour
{
    public DeliveryTraversal owner;
    void OnControllerColliderHit(ControllerColliderHit hit)
    {
        if(!owner||!owner.OnFoot||PauseMenu.IsPaused||PickupInteraction.IsOpen)return;
        var v=hit.collider.GetComponentInParent<TrafficVehicle>();if(!v||!TrafficSystem.Instance||TrafficSystem.Instance.VehicleSpeed(v)<1.4f)return;
        owner.level.Impact(v.scooter||v.electric?DeliveryImpact.Scooter:v.bicycle?DeliveryImpact.PedestrianOrBicycle:DeliveryImpact.Car,v);
    }
}
public class DeliveryFacingLabel : MonoBehaviour
{
    void LateUpdate(){if(Camera.main)transform.rotation=Camera.main.transform.rotation;}
}
