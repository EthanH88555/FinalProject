using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

/// <summary>
/// One touch control (stick, look pad or button). Each control follows the first finger that presses it,
/// by pointerId, so several fingers work at once; others pressing the same control are ignored.
/// Releasing, MobileInput.Cancelled (mode/phase changes, browser touchcancel) and OnDisable all let go.
/// </summary>
public sealed class MobilePointer : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler,
    IInitializePotentialDragHandler
{
    /// <summary>Degrees turned by a swipe across the full screen height at sensitivity 1.</summary>
    const float LookDegreesPerScreen = 140f;
    const float StickDeadZone = .14f;
    const int None = int.MinValue;

    RectTransform target, knob;
    MobileAction action;
    int pointer = None;
    Vector2 last;

    /// <summary>Touch look of this frame in degrees, with the player's sensitivity. Not scaled by time.</summary>
    public static Vector2 LookDegrees =>
        MobileInput.LookDelta * (LookDegreesPerScreen / Mathf.Max(1, Screen.height)) * GameSettings.MouseSensitivity;

    public static void Bind(RectTransform target, MobileAction action, RectTransform knob = null)
    {
        if (!target) return;
        if (!target.TryGetComponent(out MobilePointer p)) p = target.gameObject.AddComponent<MobilePointer>();
        p.Release();
        p.target = target;
        p.action = action;
        p.knob = action == MobileAction.Stick ? knob : null;
        p.CenterKnob();
    }

    void Awake() { if (!target) target = (RectTransform)transform; }
    void OnEnable() => MobileInput.Cancelled += Release;
    void OnDisable()
    {
        MobileInput.Cancelled -= Release;
        Release();
    }
    void OnApplicationFocus(bool focus) { if (!focus) Release(); }

    internal static bool Ignored(PointerEventData e)
    {
        if (e.button != PointerEventData.InputButton.Left) return true;
#if !UNITY_EDITOR
        // Phone browsers may emulate a mouse click after a touch: it would press the control a second time.
        if (e is ExtendedPointerEventData x && x.pointerType == UIPointerType.MouseOrPen && Touchscreen.current != null)
            return true;
#endif
        return false;
    }

    public void OnInitializePotentialDrag(PointerEventData e)
    {
        if (!Ignored(e)) e.useDragThreshold = false; // the stick and the view follow the finger at once
    }

    public void OnPointerDown(PointerEventData e)
    {
        if (pointer != None || Ignored(e)) return;
        pointer = e.pointerId;
        last = e.position;
        switch (action)
        {
            case MobileAction.Stick: UpdateStick(e); break;
            case MobileAction.Look: break;
            default: MobileInput.SetHeld(action, true); break;
        }
    }

    public void OnDrag(PointerEventData e)
    {
        if (e.pointerId != pointer) return;
        if (action == MobileAction.Stick) UpdateStick(e);
        else if (action == MobileAction.Look)
        {
            MobileInput.AddLook(e.position - last);
            last = e.position;
        }
    }

    public void OnPointerUp(PointerEventData e)
    {
        if (e.pointerId == pointer) Release();
    }

    void UpdateStick(PointerEventData e)
    {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(target, e.position, e.pressEventCamera, out var local))
            return;
        Rect r = target.rect;
        float radius = Mathf.Max(1, Mathf.Min(r.width, r.height) * .5f);
        Vector2 offset = Vector2.ClampMagnitude(local - r.center, radius);
        // Keep the cap inside the visible ring, even when the finger travels beyond it.
        if (knob) knob.anchoredPosition = offset * .64f;
        Vector2 v = offset / radius;
        float m = v.magnitude;
        // Rescaled so the value starts from 0 at the edge of the dead zone instead of jumping.
        MobileInput.SetStick(m <= StickDeadZone ? Vector2.zero : v / m * ((m - StickDeadZone) / (1 - StickDeadZone)));
    }

    void CenterKnob() { if (knob) knob.anchoredPosition = Vector2.zero; }

    void Release()
    {
        if (pointer == None) return;
        pointer = None;
        if (action == MobileAction.Stick) { MobileInput.SetStick(Vector2.zero); CenterKnob(); }
        else if (action != MobileAction.Look) MobileInput.SetHeld(action, false);
    }
}
