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

    // Short "tick" played while the volume slider moves. The game is paused (and the engine muted) while
    // this panel is open in the pause menu, so without it the new volume could not be heard until resuming.
    AudioSource preview;
    static AudioClip previewClip;
    float lastPreview = -1f;

    void Awake()
    {
        if (volumeSlider != null)
        {
            volumeSlider.minValue = 0f;
            volumeSlider.maxValue = 100f;
            volumeSlider.wholeNumbers = true;
            volumeSlider.onValueChanged.AddListener(v => { GameSettings.SetMasterVolume(v / 100f); ShowValues(); PlayPreview(); });
            preview = gameObject.AddComponent<AudioSource>();
            preview.playOnAwake = false;
            preview.spatialBlend = 0f;
            preview.ignoreListenerPause = true; // still follows AudioListener.volume, which is what it demonstrates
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

    void PlayPreview()
    {
        if (preview == null || Time.unscaledTime - lastPreview < 0.12f) return;
        lastPreview = Time.unscaledTime;
        if (previewClip == null) previewClip = MakePreviewClip();
        preview.PlayOneShot(previewClip, 0.6f);
    }

    // 90 ms decaying two-tone blip, generated once (no audio file needed; fine on the web build)
    static AudioClip MakePreviewClip()
    {
        int rate = AudioSettings.outputSampleRate;
        int n = Mathf.RoundToInt(rate * 0.09f);
        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / rate;
            float env = Mathf.Exp(-t / 0.025f) * Mathf.Clamp01(t / 0.002f);
            data[i] = env * (0.7f * Mathf.Sin(2f * Mathf.PI * 880f * t) + 0.3f * Mathf.Sin(2f * Mathf.PI * 1320f * t));
        }
        var clip = AudioClip.Create("VolumePreview", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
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
