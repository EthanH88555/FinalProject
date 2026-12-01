using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Title screen: main page, level select, controls, settings, then loads the game scene
/// asynchronously with a progress bar. The pages are siblings; only one is active at a time.
/// </summary>
public class MainMenu : MonoBehaviour
{
    [SerializeField] string gameScene = "FirstPerson_CCU_Gate";

    [Header("Pages")]
    [SerializeField] GameObject mainPage;
    [SerializeField] GameObject levelPage;
    [SerializeField] GameObject controlsPage;
    [SerializeField] GameObject settingsPage;
    [SerializeField] GameObject loadingPage;

    [Header("First button of each page (keyboard / gamepad)")]
    [SerializeField] Selectable mainFirst;
    [SerializeField] Selectable levelFirst;
    [SerializeField] Selectable controlsFirst;
    [SerializeField] Selectable settingsFirst;

    [Header("Loading")]
    [SerializeField] Image loadingFill;
    [SerializeField] TMP_Text loadingPercent;
    [SerializeField] TMP_Text loadingLevel;

    GameObject currentPage;
    Selectable currentFirst;
    bool loading;

    void Start()
    {
        // coming back from the pause menu: make sure nothing is left frozen or muted
        Time.timeScale = 1f;
        AudioListener.pause = false;
        CursorLock.Set(false);
        MenuInput.EnsureEventSystem();
        ShowMain();
    }

    void Update()
    {
        if (loading) return;
        if (currentPage != mainPage && MenuInput.BackPressed()) ShowMain();
        MenuInput.KeepSelection(currentFirst);
    }

    public void ShowMain() => Show(mainPage, mainFirst);
    public void ShowLevels() => Show(levelPage, levelFirst);
    public void ShowControls() => Show(controlsPage, controlsFirst);
    public void ShowSettings() => Show(settingsPage, settingsFirst);

    void Show(GameObject page, Selectable first)
    {
        foreach (var p in new[] { mainPage, levelPage, controlsPage, settingsPage, loadingPage })
            if (p != null) p.SetActive(p == page);
        currentPage = page;
        currentFirst = first;
        MenuInput.SelectFirst(first);
    }

    public void StartLevel(int level)
    {
        if (loading) return;
        GameSettings.SelectedLevel = level;
        StartCoroutine(LoadGame(level));
    }

    IEnumerator LoadGame(int level)
    {
        loading = true;
        Show(loadingPage, null);
        if (loadingLevel != null) loadingLevel.SetText("第 {0} 關", level);
        SetProgress(0f);
        yield return null; // draw the loading page before the load starts

        var op = SceneManager.LoadSceneAsync(gameScene);
        if (op == null)
        {
            Debug.LogError($"找不到場景 {gameScene}：請確認它在 File → Build Profiles 的場景清單裡。");
            loading = false;
            ShowLevels();
            yield break;
        }
        while (!op.isDone)
        {
            SetProgress(op.progress / 0.9f); // Unity reports 0–0.9 while loading, 0.9–1 while activating
            yield return null;
        }
    }

    void SetProgress(float p)
    {
        p = Mathf.Clamp01(p);
        if (loadingFill != null) loadingFill.fillAmount = p;
        if (loadingPercent != null) loadingPercent.SetText("{0}%", Mathf.Round(p * 100f));
    }
}
