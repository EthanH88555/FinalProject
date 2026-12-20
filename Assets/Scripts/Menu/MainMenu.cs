using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Title screen: main page, mode select, controls, settings. 開始遊戲 opens the mode page; 闖關模式 or 自由模式 (GameMode)
/// loads the game scene asynchronously with a progress bar. There is no level select: a challenge plays all three
/// levels in a row. The pages are siblings; only one is active at a time.
/// </summary>
public class MainMenu : MonoBehaviour
{
    [SerializeField] string gameScene = "FirstPerson_CCU_Gate";

    [Header("Pages")]
    [SerializeField] GameObject mainPage;
    [SerializeField] GameObject modePage;
    [SerializeField] GameObject controlsPage;
    [SerializeField] GameObject settingsPage;
    [SerializeField] GameObject loadingPage;

    [Header("First button of each page (keyboard / gamepad)")]
    [SerializeField] Selectable mainFirst;
    [SerializeField] Selectable modeFirst;
    [SerializeField] Selectable controlsFirst;
    [SerializeField] Selectable settingsFirst;

    [Header("Loading")]
    [SerializeField] Image loadingFill;
    [SerializeField] TMP_Text loadingPercent;
    [Tooltip("The loading page's headline texts; the builder writes the challenge's, 自由模式 swaps in the two strings below")]
    [SerializeField] TMP_Text loadingEyebrow;
    [SerializeField] TMP_Text loadingTitle;
    [SerializeField] string freeEyebrow = "自由騎乘";
    [SerializeField] string freeTitle = "自由模式";

    GameObject currentPage;
    Selectable currentFirst;
    bool loading;
    TreasureCatalogue catalogue;
    RectTransform photo;
    Vector2 photoFrame;

    // Share of the photo's height kept below the CCU letters' bottom edge (the photo's letters end ~10% above its
    // bottom). The builder's pivot.y 0.6 crops mostly from the top on 16:9; very wide screens such as a phone browser
    // in landscape (~2.8:1) would cut the letters off, so the crop shifts upwards there.
    const float PhotoBottomCropLimit = 0.06f, PhotoDefaultPivotY = 0.6f;

    void Start()
    {
        // coming back from the pause menu: make sure nothing is left frozen or muted
        Time.timeScale = 1f;
        AudioListener.pause = false;
        CursorLock.Set(false);
        MenuInput.EnsureEventSystem();
        catalogue = TreasureCatalogue.Create(this, mainPage, ShowTreasures, ShowMain);
        photo = transform.Find("Background/Photo") as RectTransform;
        FitPhoto();
        MobileControlHints.Adapt(GetComponentInParent<Canvas>(), controlsPage, settingsPage, catalogue.MenuFont);
        ShowMain();
    }

    void Update()
    {
        FitPhoto();
        if (loading) return;
        if (currentPage != mainPage && MenuInput.BackPressed()) ShowMain();
        MenuInput.KeepSelection(currentFirst);
    }

    /// <summary>Keeps the CCU letters in view: the AspectRatioFitter envelopes the screen, this moves the crop.</summary>
    void FitPhoto()
    {
        if (!photo || photo.parent is not RectTransform frame) return;
        Vector2 size = frame.rect.size;
        if (size == photoFrame || size.x <= 0f || size.y <= 0f) return;
        photoFrame = size;
        if (!photo.TryGetComponent(out Image image) || !image.sprite) return;
        var sprite = image.sprite;
        float photoHeight = size.x * sprite.rect.height / sprite.rect.width; // height when the photo fills the width
        float hidden = 1f - size.y / photoHeight; // share of the photo's height cropped away (top + bottom)
        float pivotY = hidden > 0f ? Mathf.Min(PhotoDefaultPivotY, PhotoBottomCropLimit / hidden) : PhotoDefaultPivotY;
        photo.pivot = new Vector2(photo.pivot.x, pivotY);
    }

    public void ShowMain() => Show(mainPage, mainFirst);
    public void ShowModes() => Show(modePage, modeFirst);
    public void ShowControls() => Show(controlsPage, controlsFirst);
    public void ShowSettings() => Show(settingsPage, settingsFirst);
    public void ShowTreasures()
    {
        catalogue.Open();
        Show(catalogue.gameObject, catalogue.BackButton);
    }

    void Show(GameObject page, Selectable first)
    {
        foreach (var p in new[] { mainPage, modePage, controlsPage, settingsPage, loadingPage })
            if (p != null) p.SetActive(p == page);
        if (catalogue) catalogue.gameObject.SetActive(catalogue.gameObject == page);
        currentPage = page;
        currentFirst = first;
        MenuInput.SelectFirst(first);
    }

    public void StartChallenge() => StartGame(GameMode.Kind.Challenge);
    public void StartFree() => StartGame(GameMode.Kind.Free);

    void StartGame(GameMode.Kind mode)
    {
        if (loading) return;
        GameMode.Set(mode);
        GameProgress.NewGame(); // level 1, no treasures
        if (mode == GameMode.Kind.Free)
        {
            if (loadingEyebrow != null) loadingEyebrow.text = freeEyebrow;
            if (loadingTitle != null) loadingTitle.text = freeTitle;
        }
        StartCoroutine(LoadGame());
    }

    IEnumerator LoadGame()
    {
        loading = true;
        Show(loadingPage, null);
        SetProgress(0f);
        yield return null; // draw the loading page before the load starts

        var op = SceneManager.LoadSceneAsync(gameScene);
        if (op == null)
        {
            Debug.LogError($"找不到場景 {gameScene}：請確認它在 File → Build Profiles 的場景清單裡。");
            loading = false;
            ShowMain();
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
