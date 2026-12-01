using UnityEngine;

/// <summary>
/// Player settings shared by the title screen and the pause menu, saved with PlayerPrefs
/// (IndexedDB on the web build). Also carries the level picked on the title screen.
/// </summary>
public static class GameSettings
{
    const string VolumeKey = "settings.masterVolume";
    const string SensitivityKey = "settings.mouseSensitivity";

    public const float MinSensitivity = 0.2f, MaxSensitivity = 3f;

    /// <summary>Level chosen on the title screen (1–3). Defaults to 1 when the game scene is played directly.</summary>
    public static int SelectedLevel = 1;

    /// <summary>0–1, applied to AudioListener.volume.</summary>
    public static float MasterVolume { get; private set; } = 0.8f;

    /// <summary>Multiplier on the controllers' own mouse sensitivity (1 = unchanged).</summary>
    public static float MouseSensitivity { get; private set; } = 1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Load()
    {
        MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 0.8f));
        MouseSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(SensitivityKey, 1f), MinSensitivity, MaxSensitivity);
        AudioListener.volume = MasterVolume;
    }

    public static void SetMasterVolume(float value)
    {
        MasterVolume = Mathf.Clamp01(value);
        AudioListener.volume = MasterVolume;
        PlayerPrefs.SetFloat(VolumeKey, MasterVolume);
    }

    public static void SetMouseSensitivity(float value)
    {
        MouseSensitivity = Mathf.Clamp(value, MinSensitivity, MaxSensitivity);
        PlayerPrefs.SetFloat(SensitivityKey, MouseSensitivity);
    }

    public static void Save() => PlayerPrefs.Save();
}
