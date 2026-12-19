using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Esc / gamepad Start pauses the game (time, audio and input stop) and shows
/// Resume / Controls / Settings / Back to title.
///
/// It does not need to be placed in the game scene: when any scene without a MainMenu loads,
/// the prefab Assets/Resources/PauseMenu.prefab is spawned automatically.
///
/// On the web build the browser itself uses Esc to release the mouse, so the game may never see
/// the key press; losing the mouse lock (or the window focus) while riding also opens the menu.
/// </summary>
public class PauseMenu : MonoBehaviour
{
    public static bool IsPaused { get; private set; }

    [SerializeField] string titleScene = "MainMenu";
    [SerializeField] GameObject overlay;          // everything visible; hidden while riding

    [Header("Pages")]
    [SerializeField] GameObject pausePage;
    [SerializeField] GameObject controlsPage;
    [SerializeField] GameObject settingsPage;

    [Header("First button of each page (keyboard / gamepad)")]
    [SerializeField] Selectable pauseFirst;
    [SerializeField] Selectable controlsFirst;
    [SerializeField] Selectable settingsFirst;

    GameObject currentPage;
    Selectable currentFirst;
    bool wasLocked;
    int pausedFrame = -1;
    TreasureCatalogue catalogue;

    // ───────── automatic spawning ─────────

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void InstallSpawner()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        SpawnIfNeeded(); // the first scene finished loading before this ran
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single) SpawnIfNeeded();
    }

    static void SpawnIfNeeded()
    {
        if (FindAnyObjectByType<MainMenu>() != null || FindAnyObjectByType<PauseMenu>() != null) return;
        var prefab = Resources.Load<PauseMenu>("PauseMenu");
        if (prefab != null) Instantiate(prefab).name = "PauseMenu";
    }

    // ───────── behaviour ─────────

    void Awake()
    {
        MenuInput.EnsureEventSystem();
        catalogue = TreasureCatalogue.Create(this, pausePage, ShowTreasures, ShowPause);
        MobileControlHints.Adapt(GetComponentInParent<Canvas>(), controlsPage, settingsPage, catalogue.MenuFont);
        if (MobilePlatform.Active) MobileInput.Register(this);
        MobileControls.Install(this, catalogue.MenuFont);
        SetPaused(false);
        if (overlay != null) overlay.SetActive(false);
    }

    void OnDestroy()
    {
        if (IsPaused) SetPaused(false);
    }

    void Update()
    {
        if (IsPaused)
        {
            if (Time.frameCount == pausedFrame) return; // the key that opened the menu must not close it
            if (MenuInput.BackPressed())
            {
                if (currentPage != pausePage) ShowPause();
                else Resume();
            }
            else if (UnityEngine.InputSystem.Gamepad.current?.startButton.wasPressedThisFrame == true) Resume();
            else MenuInput.KeepSelection(currentFirst);
        }
        else
        {
            bool expectsLock = !DeliveryRun.Instance || DeliveryRun.Instance.WantsCursorLock;
            bool lostLock = !MobilePlatform.Active && expectsLock && wasLocked && Cursor.lockState != CursorLockMode.Locked;
            if (MobileInput.PausePressed || MenuInput.PausePressed() || lostLock) Pause();
        }
        wasLocked = Cursor.lockState == CursorLockMode.Locked;
    }

    void OnApplicationFocus(bool focused)
    {
        if (!focused && !IsPaused && wasLocked) Pause();
    }

    public static bool CanPause => !IsPaused && (!DeliveryRun.Instance ||
        DeliveryRun.Instance.Phase is DeliveryPhase.Playing or DeliveryPhase.Countdown or
            DeliveryPhase.FinalWalk or DeliveryPhase.GateIntro || DeliveryRun.Instance.UsesStoryScreen);

    public void Pause()
    {
        if (!CanPause) return;
        pausedFrame = Time.frameCount;
        SetPaused(true);
        CursorLock.Set(false); // also puts the cursor back where it was before riding
        if (overlay != null) overlay.SetActive(true);
        ShowPause();
    }

    public void Resume()
    {
        if (!IsPaused) return;
        SetPaused(false);
        if (overlay != null) overlay.SetActive(false);
        if (catalogue) catalogue.gameObject.SetActive(false);
        var es = UnityEngine.EventSystems.EventSystem.current;
        if (es != null) es.SetSelectedGameObject(null);
        CursorLock.Set(!DeliveryRun.Instance || DeliveryRun.Instance.WantsCursorLock);
        wasLocked = false; // don't treat a refused lock as "lost" next frame
    }

    public void BackToTitle()
    {
        SetPaused(false);
        GameSettings.Save();
        SceneManager.LoadScene(titleScene);
    }

    public void ShowPause() => Show(pausePage, pauseFirst);
    public void ShowControls() => Show(controlsPage, controlsFirst);
    public void ShowSettings() => Show(settingsPage, settingsFirst);
    public void ShowTreasures()
    {
        catalogue.Open();
        Show(catalogue.gameObject, catalogue.BackButton);
    }

    void Show(GameObject page, Selectable first)
    {
        if (pausePage != null) pausePage.SetActive(pausePage == page);
        if (controlsPage != null) controlsPage.SetActive(controlsPage == page);
        if (settingsPage != null) settingsPage.SetActive(settingsPage == page);
        if (catalogue) catalogue.gameObject.SetActive(catalogue.gameObject == page);
        currentPage = page;
        currentFirst = first;
        MenuInput.SelectFirst(first);
    }

    static void SetPaused(bool paused)
    {
        if (MobilePlatform.Active) MobileInput.ResetInput();
        IsPaused = paused;
        AudioListener.pause = paused;
        DeliveryRun.RefreshGameplayTimeScale();
    }
}
