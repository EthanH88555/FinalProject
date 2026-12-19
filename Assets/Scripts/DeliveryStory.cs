using UnityEngine;
using UnityEngine.InputSystem;
using static DeliveryStoryView;

public sealed partial class DeliveryStory : MonoBehaviour
{
    DeliveryRun run;
    DeliveryStoryView view;
    public static bool Interact => Keyboard.current?.eKey.wasPressedThisFrame == true ||
        Gamepad.current?.buttonSouth.wasPressedThisFrame == true || MobileInput.InteractPressed;
    internal static readonly Vector2 Center = new(.5f,.5f);

    public void Initialize(DeliveryRun owner)
    {
        run = owner;
        view = gameObject.AddComponent<DeliveryStoryView>();
    }

    public void BeginOrder()
    {
        view.Say("Order", new Line[]
        {
            new("主角","好累...就接最後一份訂單了"),
            new("主角","資工館……好")
        }, BeginPickup, StartActionLabel);
    }

    public void GateConfirmed()
    {
        view.Subtitle("", 0);
    }

    public void ResetStory()
    {
        DeliveryMusic.SetEndingCue(DeliveryMusic.EndingCue.None);
        StopPickup();
        CloseActor();
        ClearFrogEnding();
        beatStage = beatIndex = 0;
        view.Clear();
        view.Subtitle("", 0);
    }

    public void RidingBeat()
    {
        if (run.Stage == beatStage) return;
        float progress = DeliveryRoute.Project(transform.position, out float crossTrack);
        if (crossTrack > 22) return;
        float trigger = run.Stage == 1 ? 158 : run.Stage == 2 ? 125 : 455;
        if (progress < trigger) return;
        beatStage = run.Stage;
        beatIndex = 0;
        beatClock = 0;
    }

    int beatStage, beatIndex;
    float beatClock;
    static readonly string[][] ridingLines =
    {
        new[] {"顧客：系統顯示你已取餐，請維持最佳配送速度"},
        new[] {"過活動中心後，在前方路口右轉"},
        new[] {"顧客：最後一段，請按照系統建議路線行駛","主角：我已經看得到你那棟樓了"}
    };

    void Update()
    {
        if (!run || PauseMenu.IsPaused || !Application.isFocused) return;
        UpdatePickup();
        if (run.Running && run.Stage == GameProgress.LevelCount) UpdateCsieParkHint();
        if (run.WalkingToHandoff) WalkToCsieDoor();
        UpdateGraduate();
        UpdateFrogEnding();
        if (run.Phase != DeliveryPhase.Playing || beatStage != run.Stage || beatStage == 0) return;
        var script = ridingLines[beatStage - 1];
        if (beatIndex >= script.Length) return;
        beatClock -= Time.deltaTime;
        if (beatClock > 0) return;
        view.Subtitle(script[beatIndex++], 3.2f);
        beatClock = 3.3f;
    }

    void OnDisable()
    {
        StopPickup();
        CloseCafe();
        CloseActor();
        ClearFrogEnding();
    }

    internal static Vector3 Ground(Vector3 p)
    {
        if (Physics.Raycast(p + Vector3.up * 2, Vector3.down, out var hit, 5, ~0, QueryTriggerInteraction.Ignore))
            p.y = hit.point.y;
        return p;
    }

    internal void PutBike(Vector3 position, Quaternion rotation)
    {
        var bike = GetComponent<MotorcycleController>();
        var body = GetComponent<Rigidbody>();
        bike.StopForDeliveryInterlude();
        body.position = position;
        body.rotation = rotation;
        transform.SetPositionAndRotation(position, rotation);
    }
}
