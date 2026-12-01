using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Settings page used by both the title screen and the pause menu.</summary>
public class SettingsPanel : MonoBehaviour
{
    [SerializeField] Slider volumeSlider;          // 0–100
    [SerializeField] TMP_Text volumeValue;
    [SerializeField] Slider sensitivitySlider;     // GameSettings.MinSensitivity–MaxSensitivity
    [SerializeField] TMP_Text sensitivityValue;
    [SerializeField] Button fullscreenButton;
    [SerializeField] TMP_Text fullscreenValue;

    bool shownFullscreen;

    void Awake()
    {
        if (volumeSlider != null)
        {
            volumeSlider.minValue = 0f;
            volumeSlider.maxValue = 100f;
            volumeSlider.wholeNumbers = true;
            volumeSlider.onValueChanged.AddListener(v => { GameSettings.SetMasterVolume(v / 100f); ShowValues(); });
        }
        if (sensitivitySlider != null)
        {
            sensitivitySlider.minValue = GameSettings.MinSensitivity;
            sensitivitySlider.maxValue = GameSettings.MaxSensitivity;
            sensitivitySlider.wholeNumbers = false;
            sensitivitySlider.onValueChanged.AddListener(v => { GameSettings.SetMouseSensitivity(v); ShowValues(); });
        }
        if (fullscreenButton != null) fullscreenButton.onClick.AddListener(() => Screen.fullScreen = !Screen.fullScreen);
    }

    void OnEnable()
    {
        if (volumeSlider != null) volumeSlider.SetValueWithoutNotify(Mathf.Round(GameSettings.MasterVolume * 100f));
        if (sensitivitySlider != null) sensitivitySlider.SetValueWithoutNotify(GameSettings.MouseSensitivity);
        ShowValues();
        ShowFullscreen();
    }

    void OnDisable() => GameSettings.Save();

    // Screen.fullScreen changes a frame or two after it is set (and the browser can refuse it), so poll it.
    void Update()
    {
        if (Screen.fullScreen != shownFullscreen) ShowFullscreen();
    }

    void ShowValues()
    {
        if (volumeValue != null) volumeValue.SetText("{0}%", Mathf.Round(GameSettings.MasterVolume * 100f));
        if (sensitivityValue != null) sensitivityValue.SetText("{0:1}x", GameSettings.MouseSensitivity);
    }

    void ShowFullscreen()
    {
        shownFullscreen = Screen.fullScreen;
        if (fullscreenValue != null) fullscreenValue.text = shownFullscreen ? "開啟" : "關閉";
    }
}
