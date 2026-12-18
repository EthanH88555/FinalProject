using UnityEngine;

/// <summary>
/// Plays a clip once the moment the throttle is opened (when the rider's right hand starts to twist).
/// Release the throttle and press it again to play it again; the synthesized engine sound keeps running underneath.
/// Uses a normal AudioSource, so it follows the master volume and stops while the game is paused.
/// Like the engine it goes quiet under the challenge's cards and dialogues (DeliveryRun.ShowingCard).
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class ThrottleSound : MonoBehaviour
{
    [SerializeField] MotorcycleController bike;
    [SerializeField] AudioClip clip;
    [SerializeField, Range(0f, 1f)] float volume = 1f;
    [Tooltip("Throttle above this counts as pressed.")]
    [SerializeField] float pressThreshold = 0.1f;
    [Tooltip("Throttle must drop below this before the clip can play again (keeps a gamepad trigger from retriggering).")]
    [SerializeField] float releaseThreshold = 0.05f;

    const float FadeSeconds = .03f;   // as the engine's card fade: no click

    AudioSource src;
    bool held;

    void Awake()
    {
        src = GetComponent<AudioSource>();
        src.playOnAwake = false;
        src.loop = false;
        src.spatialBlend = 0f;
        src.clip = clip;
    }

    void Update()
    {
        if (bike == null || clip == null || PauseMenu.IsPaused) return;

        // A twist still sounding (1.8 s) when the rider reaches a story stop fades out with the engine; a new one
        // waits until the ride resumes.
        bool quiet = DeliveryRun.ShowingCard;
        if (quiet && src.volume > 0f)
        {
            src.volume = Mathf.MoveTowards(src.volume, 0f, Time.unscaledDeltaTime / FadeSeconds);
            if (src.volume <= 0f) src.Stop();
        }

        float throttle = bike.Throttle01;
        if (!held && !quiet && throttle > pressThreshold)
        {
            held = true;
            src.volume = volume;
            src.Play(); // restarts it if the last press is still playing
        }
        else if (held && throttle < releaseThreshold)
        {
            held = false;
        }
    }
}
