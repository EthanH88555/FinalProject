using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>Keyboard / gamepad helpers shared by the title screen and the pause menu.</summary>
public static class MenuInput
{
    /// <summary>Esc or gamepad B: go back one menu page.</summary>
    public static bool BackPressed()
    {
        var kb = Keyboard.current;
        var gp = Gamepad.current;
        return MobileInput.BackPressed || (kb != null && kb.escapeKey.wasPressedThisFrame) || (gp != null && gp.buttonEast.wasPressedThisFrame);
    }

    /// <summary>Esc or gamepad Start: open / close the pause menu.</summary>
    public static bool PausePressed()
    {
        var kb = Keyboard.current;
        var gp = Gamepad.current;
        return (kb != null && kb.escapeKey.wasPressedThisFrame) || (gp != null && gp.startButton.wasPressedThisFrame);
    }

    /// <summary>
    /// Mouse users get no pre-selected button (it would look like a second hover),
    /// but as soon as arrows / d-pad / stick are used, the page's first button is selected.
    /// </summary>
    public static void KeepSelection(Selectable fallback)
    {
        var es = EventSystem.current;
        if (es == null || fallback == null) return;
        var sel = es.currentSelectedGameObject;
        if (sel != null && sel.activeInHierarchy) return;
        if (NavigationPressed()) es.SetSelectedGameObject(fallback.gameObject);
    }

    /// <summary>Selects the first button right away when a gamepad is connected.</summary>
    public static void SelectFirst(Selectable first)
    {
        var es = EventSystem.current;
        if (es == null) return;
        es.SetSelectedGameObject(first != null && Gamepad.current != null ? first.gameObject : null);
    }

    static bool NavigationPressed()
    {
        var kb = Keyboard.current;
        if (kb != null && (kb.upArrowKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame ||
                           kb.leftArrowKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame ||
                           kb.tabKey.wasPressedThisFrame))
            return true;
        var gp = Gamepad.current;
        return gp != null && (gp.dpad.ReadValue().sqrMagnitude > 0.25f || gp.leftStick.ReadValue().sqrMagnitude > 0.25f);
    }

    /// <summary>The UI needs an EventSystem with the new Input System module; creates one if the scene has none.</summary>
    public static void EnsureEventSystem()
    {
        if (Object.FindAnyObjectByType<EventSystem>() != null) return;
        new GameObject("EventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
    }
}
