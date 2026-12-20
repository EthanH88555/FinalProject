using UnityEngine;
using UnityEngine.SceneManagement;

public enum MobileControlMode { None, Ride, Walk, Pickup, Brake, Balance }
public enum MobileAction { Stick, Throttle, Brake, Look, Horn, Interact, ResetView, Pause, Back }

public static class MobilePlatform
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")] static extern int FPIsPhone();
#endif
    public static bool Active { get; private set; }
    public static bool Portrait => Active && Screen.height > Screen.width;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Init()
    {
#if UNITY_EDITOR
        Active = UnityEditor.SessionState.GetBool("Delivery.SimulateTouch", false);
#elif UNITY_WEBGL
        Active = FPIsPhone() != 0;
#else
        Active = Application.isMobilePlatform;
#endif
        MobileInput.Initialize();
        if (Active)
        {
            GameSettings.ApplyMobileQuality();
            Object.DontDestroyOnLoad(new GameObject("MobileInput", typeof(MobileInput)));
        }
    }
}

public static class MobileSafeArea
{
    public static Rect Pixels => Screen.safeArea;
    public static void Apply(RectTransform target)
    {
        var r = Pixels;
        Vector2 size = new(Screen.width, Screen.height);
        if (size.x <= 0 || size.y <= 0) return;
        target.anchorMin = r.min / size;
        target.anchorMax = r.max / size;
        target.offsetMin = target.offsetMax = Vector2.zero;
    }
}

[DefaultExecutionOrder(-1000)]
public sealed class MobileInput : MonoBehaviour
{
    public static MobileControlMode Mode { get; private set; }
    public static bool CanInteract { get; private set; }
    /// <summary>Text on the mobile interact button: 下車 when parking, 上車 when walking back to the bike with the food.</summary>
    public static string InteractLabel { get; private set; } = DefaultInteractLabel;
    public const string DefaultInteractLabel = "互動";
    public static bool CanPause => menu && PauseMenu.CanPause && !MobilePlatform.Portrait;
    static PauseMenu menu;
    public static void Register(PauseMenu owner) => menu = owner;
    static Vector2 stick, motion;
    static int held, pending, pressed;
    static bool Has(int mask, MobileAction action) => (mask & (1 << (int)action)) != 0;
    public static Vector2 Move => stick;
    public static float Steer => stick.x;
    public static float Brake => Has(held, MobileAction.Brake) ? 1 : 0;
    public static float Throttle => Brake == 0 && Has(held, MobileAction.Throttle) ? 1 : 0;
    public static Vector2 LookDelta { get; private set; }
    public static bool HornPressed => Has(pressed, MobileAction.Horn);
    public static bool InteractPressed => CanInteract && Has(pressed, MobileAction.Interact);
    public static bool ResetViewPressed => Has(pressed, MobileAction.ResetView);
    public static bool PausePressed => Has(pressed, MobileAction.Pause);
    public static bool BackPressed => Has(pressed, MobileAction.Back);
    public static event System.Action Cancelled;
    public static void SetStick(Vector2 value) => stick = Vector2.ClampMagnitude(value,1);
    public static void AddLook(Vector2 delta) => motion += delta;
    public static void SetHeld(MobileAction action, bool down)
    {
        int bit = 1 << (int)action;
        if (down) { held |= bit; pending |= bit; }
        else held &= ~bit;
    }

    internal static void Initialize()
    {
        menu = null;
        Cancelled = null;
        Clear();
    }

    public static void ResetInput()
    {
        held = pending = pressed = 0;
        stick = motion = LookDelta = Vector2.zero;
        Cancelled?.Invoke();
    }

    int phase = -1, moment = -1;
    bool suspended;
    void OnEnable() => SceneManager.sceneLoaded += Loaded;
    void OnDisable()
    {
        SceneManager.sceneLoaded -= Loaded;
        Clear();
    }
    void Loaded(Scene scene, LoadSceneMode type)
    {
        Clear();
        if (scene.name == "MainMenu") menu = null;
        phase = moment = -1;
    }
    static void Clear()
    {
        ResetInput();
        Mode = MobileControlMode.None;
        CanInteract = false;
        InteractLabel = DefaultInteractLabel;
    }
    void Suspend()
    {
        suspended = true;
        Clear();
        if (menu) menu.Pause();
    }
    void OnApplicationFocus(bool focus) { if (!focus) Suspend(); }
    void OnApplicationPause(bool paused) { if (paused) Suspend(); }
    // Called by the WebGL page even when the browser throttles animation frames.
    [UnityEngine.Scripting.Preserve]
    public void BrowserInterrupted(string reason) => Suspend();
    [UnityEngine.Scripting.Preserve]
    public void BrowserCancel(string reason) => ResetInput();

    void Update()
    {
        if (MobilePlatform.Portrait || !Application.isFocused || suspended)
        {
            if (menu) menu.Pause();
            suspended = false;
            Clear();
            return;
        }
        var run = DeliveryRun.Instance;
        int nextPhase = run ? (int)run.Phase : -1;
        var gate = run && run.Phase == DeliveryPhase.GateIntro ? run.GetComponent<GateEntranceSequence>() : null;
        int nextMoment = gate ? (int)gate.Current : -1;
        var mode = Resolve(run, gate);
        if (phase != nextPhase || moment != nextMoment || mode != Mode)
            ResetInput();
        phase = nextPhase;
        moment = nextMoment;
        Mode = mode;
        DeliveryStory story = null;
        CanInteract = run && (mode == MobileControlMode.Walk ||
            (mode == MobileControlMode.Ride && (run.CanParkAtCsie || (run.RidingToStory && run.TryGetComponent(out story) && story.MobileCafeStop))));
        InteractLabel = !CanInteract ? DefaultInteractLabel
            : mode == MobileControlMode.Ride ? "下車"
            : run.Phase == DeliveryPhase.PickupWalk && (story || run.TryGetComponent(out story)) && story.HasFood ? "上車"
            : DefaultInteractLabel;
        pressed = pending;
        pending = 0;
        LookDelta = motion;
        motion = Vector2.zero;
    }

    static MobileControlMode Resolve(DeliveryRun run, GateEntranceSequence gate)
    {
        if (!menu || PauseMenu.IsPaused) return MobileControlMode.None;
        if (!run) return GameMode.IsFree ? MobileControlMode.Ride : MobileControlMode.None;
        if (run.Running || run.RidingToStory) return MobileControlMode.Ride;
        if (run.WalkingToHandoff || run.Phase == DeliveryPhase.PickupWalk) return MobileControlMode.Walk;
        if (run.Phase == DeliveryPhase.PickupGame && run.GetComponent<DeliveryStory>().MobilePicking)
            return MobileControlMode.Pickup;
        if (gate && gate.Active)
        {
            if (gate.Current == GateEntranceSequence.Moment.Brake) return MobileControlMode.Brake;
            if (gate.Current == GateEntranceSequence.Moment.Balance) return MobileControlMode.Balance;
        }
        return MobileControlMode.None;
    }
}

public sealed partial class DeliveryStory
{
    internal bool MobileCafeStop => AtCafeStop();
    internal bool MobilePicking => tokenX < FinishX;
}
