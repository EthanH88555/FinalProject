using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>One music player across the menu, delivery stages and story scenes.</summary>
public sealed class DeliveryMusic : MonoBehaviour
{
    public enum EndingCue { None, Reveal, Silence, Aftermath, Clear }
    public static DeliveryMusic Instance { get; private set; }
    public string CurrentTrack { get; private set; }
    public bool ClearSoundAvailable => clips.TryGetValue("BattleCatsClear", out var clip) && clip;

    readonly Dictionary<string, AudioClip> clips = new();
    readonly AudioSource[] sources = new AudioSource[2];
    static EndingCue ending;
    int active;
    bool menu;
    bool warnedClear;
    float fade = 1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Instance = null;
        ending = EndingCue.None;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (!Instance) new GameObject("DeliveryMusic").AddComponent<DeliveryMusic>();
    }

    void OnEnable()
    {
        if (Instance && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        if (sources[0]) return;
        var existing = GetComponents<AudioSource>();
        for (int i = 0; i < sources.Length; i++)
        {
            sources[i] = i < existing.Length ? existing[i] : gameObject.AddComponent<AudioSource>();
            sources[i].playOnAwake = false;
            sources[i].spatialBlend = 0;
            sources[i].volume = 0;
            sources[i].priority = 160;
        }
        foreach (string track in new[] { "Menu", "Cafe", "Pickup", "Road1", "Gate", "Bridge", "Graduate", "Road3", "Frog", "Failed", "BattleCatsClear" })
            clips[track] = Resources.Load<AudioClip>("Music/" + track);
        SceneManager.sceneLoaded -= SceneLoaded;
        SceneManager.sceneLoaded += SceneLoaded;
        SceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }

    void SceneLoaded(Scene scene, LoadSceneMode mode)
    {
        menu = FindAnyObjectByType<MainMenu>() != null;
        ending = EndingCue.None;
    }

    public static void SetEndingCue(EndingCue cue) => ending = cue;

    string SelectTrack(DeliveryRun run)
    {
        if (menu) return "Menu";
        if (!run) return "Bridge"; // free riding
        if (run.Phase == DeliveryPhase.Won || ending == EndingCue.Clear) return "BattleCatsClear";
        if (run.Phase == DeliveryPhase.Failed) return "Failed";
        if (ending == EndingCue.Silence) return null;
        if (ending is EndingCue.Reveal or EndingCue.Aftermath) return "Frog";
        if (run.Phase == DeliveryPhase.GateIntro) return "Gate";
        if (run.Phase == DeliveryPhase.PickupGame) return "Pickup";
        if (run.RidingToStory || run.Phase == DeliveryPhase.PickupWalk || run.Phase is DeliveryPhase.Order or DeliveryPhase.Tutorial)
            return "Cafe";
        if (run.Phase == DeliveryPhase.Story) return run.Stage == 3 ? "Graduate" : "Cafe";
        return run.Stage switch { 1 => "Road1", 2 => "Bridge", _ => "Road3" };
    }

    void Update()
    {
        if (PauseMenu.IsPaused) return; // AudioListener.pause also pauses the actual samples.
        var run = DeliveryRun.Instance;
        string track = SelectTrack(run);
        if (track != CurrentTrack) ChangeTrack(track);
        fade = Mathf.Min(1, fade + Time.unscaledDeltaTime / .65f);
        float gain = run && run.Phase == DeliveryPhase.Story ? .18f : .32f;
        if (track == "BattleCatsClear") gain = .65f;
        sources[active].volume = gain * fade;
        sources[1 - active].volume = gain * (1 - fade);
        if (fade >= 1 && sources[1 - active].isPlaying) sources[1 - active].Stop();
    }

    void ChangeTrack(string track)
    {
        CurrentTrack = track;
        active = 1 - active;
        var next = sources[active];
        next.Stop();
        next.clip = track != null && clips.TryGetValue(track, out var clip) ? clip : null;
        next.loop = track != "BattleCatsClear";
        next.volume = 0;
        fade = 0;
        // The stomach sound and laugh need a clean comedic cut.
        if (track == null || track == "BattleCatsClear") sources[1 - active].Stop();
        if (next.clip) next.Play();
        else if (track == "BattleCatsClear" && !warnedClear)
        {
            warnedClear = true;
            Debug.LogWarning("指定通關音效遺失，請檢查 Assets/Resources/Music/BattleCatsClear.ogg。");
        }
    }

    void OnDestroy()
    {
        SceneManager.sceneLoaded -= SceneLoaded;
        if (Instance == this) Instance = null;
    }
}
