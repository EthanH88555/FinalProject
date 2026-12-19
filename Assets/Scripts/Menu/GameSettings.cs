using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Player settings shared by the title screen and the pause menu, saved with PlayerPrefs
/// (IndexedDB on the web build).
/// </summary>
public static class GameSettings
{
    const string VolumeKey = "settings.masterVolume";
    const string SensitivityKey = "settings.mouseSensitivity";

    public const float MinSensitivity = 0.2f, MaxSensitivity = 3f;

    /// <summary>0–1 as shown on the slider; AudioListener.volume gets it squared (see ListenerVolume).</summary>
    public static float MasterVolume { get; private set; } = 0.8f;

    /// <summary>Multiplier on the controllers' own mouse sensitivity (1 = unchanged).</summary>
    public static float MouseSensitivity { get; private set; } = 1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Load()
    {
        MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 0.8f));
        MouseSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(SensitivityKey, 1f), MinSensitivity, MaxSensitivity);
        AudioListener.volume = ListenerVolume(MasterVolume);
    }

    public static void SetMasterVolume(float value)
    {
        MasterVolume = Mathf.Clamp01(value);
        AudioListener.volume = ListenerVolume(MasterVolume);
        PlayerPrefs.SetFloat(VolumeKey, MasterVolume);
    }

    // Loudness is heard roughly logarithmically, so a linear slider barely changes anything until near 0
    // (80% → 57% is only -3 dB). Squaring makes 50% sound about half as loud.
    static float ListenerVolume(float slider) => slider * slider;

    public static void SetMouseSensitivity(float value)
    {
        MouseSensitivity = Mathf.Clamp(value, MinSensitivity, MaxSensitivity);
        PlayerPrefs.SetFloat(SensitivityKey, MouseSensitivity);
    }

    // Work on a runtime copy of the currently active URP asset (UniversalRP_Web on WebGL).
    // Never change the URP asset used by desktop and the editor.
    internal static void ApplyMobileQuality()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        var active = QualitySettings.renderPipeline ?? GraphicsSettings.defaultRenderPipeline;
        if (active is not UniversalRenderPipelineAsset source) return;
        var mobile = Object.Instantiate(source);
        // Cap the longest rendered edge to roughly 1280 px on high-DPI phones.
        mobile.renderScale = Mathf.Clamp(1280f / Mathf.Max(Screen.width, Screen.height), 0.5f, 1f);
        mobile.supportsHDR = false;
        mobile.mainLightShadowmapResolution = 1024;
        mobile.msaaSampleCount = 1;
        mobile.shadowDistance = Mathf.Min(source.shadowDistance, 45f);
        mobile.shadowCascadeCount = 1;
        QualitySettings.renderPipeline = mobile;
        Application.targetFrameRate = -1;
        if (!hooked)
        {
            hooked = true;
            SceneManager.sceneLoaded += OnMobileSceneLoaded;
        }
        ApplyMobileSceneLimits();
#endif
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    private static bool hooked;

    static void OnMobileSceneLoaded(Scene scene, LoadSceneMode mode) => ApplyMobileSceneLimits();

    static void ApplyMobileSceneLimits()
    {
        // Shorten view distance on phone browsers and thicken matching fog to hide the far clip cut-off.
        // Include cameras that are disabled right now (Camera.allCameras skips them).
        foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
            if (cam != null)
                cam.farClipPlane = Mathf.Min(cam.farClipPlane, 450f);
        if (RenderSettings.fog && RenderSettings.fogMode == FogMode.ExponentialSquared)
            RenderSettings.fogDensity = Mathf.Max(RenderSettings.fogDensity, 0.0035f);
    }
#endif

    public static void Save() => PlayerPrefs.Save();
}
