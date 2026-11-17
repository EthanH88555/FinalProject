using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Scooter turn signals. Q / left shoulder = left, E / right shoulder = right; press the same key again to cancel.
/// Optionally cancels itself once the turn is finished.
/// </summary>
public class TurnSignals : MonoBehaviour
{
    public enum Side { Off, Left, Right }

    [Header("Lamps on the bike")]
    [SerializeField] Renderer[] leftLamps;
    [SerializeField] Renderer[] rightLamps;
    [SerializeField] Material lampOn;
    [SerializeField] Material lampOff;

    [Header("Dashboard indicators")]
    [SerializeField] Renderer[] leftIndicators;
    [SerializeField] Renderer[] rightIndicators;
    [SerializeField] Material indicatorOn;
    [SerializeField] Material indicatorOff;

    [Header("Behaviour")]
    [SerializeField] float flashesPerMinute = 90f;
    [SerializeField] bool autoCancel = true;
    [SerializeField] float autoCancelTurnAngle = 60f;
    [SerializeField] MotorcycleController bike;

    public Side Active { get; private set; } = Side.Off;
    public bool LampLit { get; private set; }

    /// <summary>Raised every time the lamps switch; true = just turned on (relay "tick"), false = off ("tock").</summary>
    public event Action<bool> Ticked;

    float timer;
    float turnedSinceOn;
    float lastYaw;

    void Start() => Apply(false);

    void Update()
    {
        ReadInput();

        if (Active == Side.Off) return;

        // auto-cancel: turned far enough the signalled way and the bars are straight again
        float yaw = transform.eulerAngles.y;
        turnedSinceOn += Mathf.DeltaAngle(lastYaw, yaw);
        lastYaw = yaw;
        if (autoCancel)
        {
            float wanted = Active == Side.Right ? turnedSinceOn : -turnedSinceOn;
            bool barsStraight = bike == null || Mathf.Abs(bike.SteerInput) < 0.1f;
            if (wanted >= autoCancelTurnAngle && barsStraight) { SetSide(Side.Off); return; }
        }

        float period = 60f / Mathf.Max(1f, flashesPerMinute);
        timer += Time.deltaTime;
        bool lit = Mathf.Repeat(timer, period) < period * 0.5f;
        if (lit != LampLit) Apply(lit);
    }

    void ReadInput()
    {
        bool left = false, right = false;
        var kb = Keyboard.current;
        if (kb != null) { left |= kb.qKey.wasPressedThisFrame; right |= kb.eKey.wasPressedThisFrame; }
        var gp = Gamepad.current;
        if (gp != null) { left |= gp.leftShoulder.wasPressedThisFrame; right |= gp.rightShoulder.wasPressedThisFrame; }

        if (left) SetSide(Active == Side.Left ? Side.Off : Side.Left);
        else if (right) SetSide(Active == Side.Right ? Side.Off : Side.Right);
    }

    public void SetSide(Side side)
    {
        if (side == Active) return;
        Active = side;
        timer = 0f;
        turnedSinceOn = 0f;
        lastYaw = transform.eulerAngles.y;
        Apply(side != Side.Off);
    }

    void Apply(bool lit)
    {
        bool changed = lit != LampLit;
        LampLit = lit;
        bool l = lit && Active == Side.Left, r = lit && Active == Side.Right;
        Set(leftLamps, l ? lampOn : lampOff);
        Set(rightLamps, r ? lampOn : lampOff);
        Set(leftIndicators, l ? indicatorOn : indicatorOff);
        Set(rightIndicators, r ? indicatorOn : indicatorOff);
        if (changed) Ticked?.Invoke(lit);
    }

    static void Set(Renderer[] renderers, Material m)
    {
        if (renderers == null || m == null) return;
        foreach (var r in renderers) if (r != null) r.sharedMaterial = m;
    }
}
