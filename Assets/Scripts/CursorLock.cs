using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Locks / unlocks the mouse for riding. While locked, the cursor is hidden and parked in the middle of the
/// window, so without help it reappears there when unlocked (pause menu, back to title). This remembers where
/// the cursor was just before it was locked and puts it back there on unlock.
/// Use CursorLock.Set instead of writing Cursor.lockState directly.
/// </summary>
public static class CursorLock
{
    static void ApplyLock(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    // Browsers restore the pointer automatically when pointer lock ends.
    public static void Set(bool locked) => ApplyLock(locked && !MobilePlatform.Active);

    // A browser refuses pointer lock for about a second after it ends (e.g. Esc, then a quick click); the rejected
    // requestPointerLock() promise was unhandled and Unity's loader showed its fatal error dialog. The guard swallows
    // the refusal: the cursor stays free and the next click asks again (Plugins/WebGL/PointerLockGuard.jslib).
    [System.Runtime.InteropServices.DllImport("__Internal")] static extern void InstallPointerLockGuard();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Guard() => InstallPointerLockGuard();
#else
    static Vector2 savedPosition;
    static bool hasSaved;
    static int restoreUntilFrame = -1;
    static int lastWarpFrame = -1;

    public static void Set(bool locked)
    {
        if (MobilePlatform.Active && locked) return;
        bool wasLocked = Cursor.lockState == CursorLockMode.Locked;
        if (locked && !wasLocked && Mouse.current != null)
        {
            savedPosition = Mouse.current.position.ReadValue();
            hasSaved = true;
            restoreUntilFrame = -1;
        }

        ApplyLock(locked && !MobilePlatform.Active);

        if (!locked && wasLocked && hasSaved)
        {
            // the unlock may only take effect later in the frame, so put the cursor back for a couple of frames
            restoreUntilFrame = Time.frameCount + 2;
            Restore();
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Init()
    {
        hasSaved = false;
        restoreUntilFrame = lastWarpFrame = -1;
        InputSystem.onAfterUpdate -= AfterInputUpdate;
        InputSystem.onAfterUpdate += AfterInputUpdate;
    }

    static void AfterInputUpdate()
    {
        if (Application.isPlaying && Time.frameCount <= restoreUntilFrame) Restore();
    }

    static void Restore()
    {
        var mouse = Mouse.current;
        if (mouse == null || Cursor.lockState == CursorLockMode.Locked || lastWarpFrame == Time.frameCount) return;
        lastWarpFrame = Time.frameCount;
        mouse.WarpCursorPosition(savedPosition);
    }
#endif
}
