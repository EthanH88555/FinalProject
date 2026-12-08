using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>One-map first-level pickup run. Installed from Resources, without rebuilding the map.</summary>
[DefaultExecutionOrder(-100)]
public class DeliveryLevel : MonoBehaviour
{
    public static DeliveryLevel Instance { get; private set; }
    public static bool IsResult { get; private set; }
    public static bool ControlsBlocked => Instance && (Instance.Run == null || Instance.Run.State != DeliveryRunState.Riding || Instance.Traversal&&Instance.Traversal.OnFoot || PickupInteraction.BlocksInput);
    public DeliveryLevelConfig config;
    public DeliveryRun Run { get; private set; }
    public DeliveryLevelConfig.Shop Target { get; private set; }
    public MotorcycleController Bike { get; private set; }
    public float PickupProgress { get; private set; }
    public string Notice { get; private set; }
    public TreasureData Reward { get; private set; }
    public DeliveryTraversal Traversal { get; private set; }
    public PickupInteraction Interaction { get; private set; }
    public DeliveryLaneEnforcement Lane { get; private set; }
    public Vector3 PlayerPosition => Traversal?Traversal.Position:Bike?Bike.transform.position:Vector3.zero;
    public Vector3 NavigationPoint => Traversal&&Traversal.HasFood?Bike.transform.position:Target!=null?Target.counterPoint:Vector3.zero;
    public float Distance => Target != null && Bike ? DeliveryTraversal.FlatDistance(PlayerPosition,NavigationPoint) : 0;
    float readyTime = 3, noticeUntil;
    bool finalised;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { Instance=null;IsResult=false; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        SceneManager.sceneLoaded-=Loaded;SceneManager.sceneLoaded+=Loaded;Spawn();
    }
    static void Loaded(Scene s,LoadSceneMode mode){if(mode==LoadSceneMode.Single)Spawn();}
    static void Spawn()
    {
        if(GameProgress.Level!=1||GameProgress.Finished||Instance||!FindAnyObjectByType<MotorcycleController>())return;
        var prefab=Resources.Load<DeliveryLevel>("LevelOneSystem");
        if(prefab)Instantiate(prefab).name="LevelOneSystem";
    }
    void Awake()
    {
        Instance=this;IsResult=false;Time.timeScale=1;AudioListener.pause=false;
        Bike=FindAnyObjectByType<MotorcycleController>();
        Run=new DeliveryRun();
        if(!config||config.shops.Length==0||!Bike){Debug.LogError("第一關缺少店家或玩家設定。");enabled=false;return;}
        Target=config.shops[Random.Range(0,config.shops.Length)];
        var collision=Bike.gameObject.AddComponent<DeliveryCollision>();collision.level=this;
        Bike.gameObject.AddComponent<DeliveryHorn>();
        Bike.ConfigureDeliveryDriving();
        Traversal=gameObject.AddComponent<DeliveryTraversal>();Traversal.level=this;
        Interaction=gameObject.AddComponent<PickupInteraction>();Interaction.level=this;
        Lane=gameObject.AddComponent<DeliveryLaneEnforcement>();Lane.level=this;
        gameObject.AddComponent<DeliveryLevelUI>().level=this;
        gameObject.AddComponent<DeliveryInventoryUI>().level=this;
        Bike.gameObject.AddComponent<DeliveryImpactEffects>().level=this;
        CreateMarker();
        Announce("第一關：大吃取餐戰",3);
    }
    void Update()
    {
        if(!Bike||!config||PauseMenu.IsPaused||finalised)return;
        if(readyTime>0){readyTime-=Time.deltaTime;Bike.StopForDelivery();if(readyTime<=0)Run.Start(PlayerStats.MaxDeliveries,config.timeLimit,PlayerStats.StartShields);return;}
        if(Run.State!=DeliveryRunState.Riding)return;
        Run.Tick(Time.deltaTime);
        if(Run.State==DeliveryRunState.Lost){Finish(false);return;}
        PickupProgress=Traversal&&Traversal.HasFood?1:0;
        if(Time.time>noticeUntil)Notice="";
    }
    public int ReadyCount => Mathf.CeilToInt(Mathf.Max(0,readyTime));
    public void Announce(string text,float seconds=1.5f){Notice=text;noticeUntil=Time.time+seconds;}
    public void CompletePickupRun(){if(Traversal&&Traversal.HasFood&&!Traversal.OnFoot&&Run.Win())Finish(true);}
    public void PenalizeLane()
    {
        if(Run.Fine(1)){Announce("違反交通規則！外賣 -1，請回到右側外側車道",3);if(Run.State==DeliveryRunState.Lost)Finish(false);}
    }
    public void Impact(DeliveryImpact kind,TrafficVehicle vehicle)
    {
        if(Run==null||Run.State!=DeliveryRunState.Riding||PauseMenu.IsPaused||PickupInteraction.IsOpen)return;
        if(Time.time<Run.InvulnerableUntil)return;
        bool bounce=Random.value<(kind==DeliveryImpact.PedestrianOrBicycle?PlayerStats.PedestrianBounceChance:PlayerStats.ObstacleBounceChance);
        bool dodge=bounce||Random.value<PlayerStats.DodgeChance;
        bool damage=Run.Hit(kind,Time.time,dodge,PlayerStats.Has(TreasureAbility.CarCrashGuard),PlayerStats.Has(TreasureAbility.LockHealth));
        if(!damage){if(bounce&&vehicle&&TrafficSystem.Instance)TrafficSystem.Instance.Retreat(vehicle);return;}
        if(Traversal&&Traversal.OnFoot)Traversal.Stagger(DeliveryRun.Stagger(kind));
        else Bike.ApplyDeliveryImpact(DeliveryRun.SpeedRetained(kind),DeliveryRun.Stagger(kind),kind==DeliveryImpact.Car);
        Bike.GetComponent<DeliveryImpactEffects>()?.Play(kind);
        Announce("碰撞！餐點 -"+DeliveryRun.Damage(kind));
        if(Run.State==DeliveryRunState.Lost)Finish(false);
    }
    void Finish(bool won)
    {
        if(finalised)return;finalised=true;IsResult=true;Bike.StopForDelivery();
        if(won)Reward=GameProgress.CompleteLevel();else TreasureInventory.Clear();
        CursorLock.Set(false);Time.timeScale=0;AudioListener.pause=true;
        MenuInput.EnsureEventSystem();
    }
    public void Retry()
    {
        Time.timeScale=1;AudioListener.pause=false;IsResult=false;GameProgress.NewGame();
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }
    public void ReturnToTitle()
    {
        Time.timeScale=1;AudioListener.pause=false;IsResult=false;SceneManager.LoadScene("MainMenu");
    }
    void OnDestroy(){if(Instance==this){Instance=null;IsResult=false;}}
    void CreateMarker()
    {
        var marker=GameObject.CreatePrimitive(PrimitiveType.Cylinder);marker.name="Pickup_Destination_Beacon";
        marker.transform.SetParent(transform);marker.transform.position=Target.storefrontPoint+Vector3.up*7;
        marker.transform.localScale=new Vector3(.45f,7,.45f);
        Destroy(marker.GetComponent<Collider>());marker.GetComponent<Renderer>().sharedMaterial=config.markerMaterial;
        var zone=new GameObject("Pickup_Trigger",typeof(SphereCollider),typeof(DeliveryPickupZone));
        zone.transform.SetParent(transform);zone.transform.position=Target.pickupPoint;
        var trigger=zone.GetComponent<SphereCollider>();trigger.isTrigger=true;trigger.radius=Target.radius;
        zone.GetComponent<DeliveryPickupZone>().level=this;
    }
}
