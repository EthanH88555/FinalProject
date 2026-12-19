using UnityEngine;

/// <summary>
/// Procedural single-cylinder scooter engine (no audio files needed).
/// Each power stroke makes a short decaying "putt"; RPM follows throttle and speed like a CVT scooter.
/// The putts are rendered once, at start, into short seamless loops at a few engine speeds; normal AudioSources then
/// crossfade those loops and bend their pitch to the current RPM, with a belt whine that rises with road speed.
/// The browser build has no OnAudioFilterRead, which the engine used to be synthesized in (2026/12/18).
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class EngineAudio : MonoBehaviour
{
    [SerializeField] MotorcycleController bike;

    [Header("Engine")]
    [SerializeField] float idleRpm = 1600f;
    [SerializeField] float maxRpm = 7800f;
    [SerializeField] float rpmRiseRate = 9000f;   // rpm per second
    [SerializeField] float rpmFallRate = 5000f;
    [SerializeField, Range(0f, 1f)] float volume = 0.5f;
    [SerializeField] float exhaustResonanceHz = 110f;

    const int Rate = 22050;           // the sound sits well below 5 kHz
    const int Layers = 4;             // loops from idle to max rpm, a constant ratio apart
    const float LoopSeconds = 1f;
    const float WhineHz = 650f;       // belt whine at full speed
    const float FadeSeconds = .03f;   // pause / card fade, as the old filter's ramp

    float rpm, load, speed01, outGain;
    readonly float[] layerRpm = new float[Layers];
    readonly AudioSource[] layers = new AudioSource[Layers];
    AudioSource whine;
    uint rng;

    public float Rpm => rpm;

    void OnEnable()
    {
        if (layers[0] && whine)
        {
            foreach (var layer in layers) if (!layer.isPlaying) layer.Play();
            if (!whine.isPlaying) whine.Play();
            return;
        }
        rpm = idleRpm;
        var existing = GetComponents<AudioSource>();
        var main = existing[0];
        float ratio = Mathf.Pow(maxRpm / idleRpm, 1f / (Layers - 1));
        for (int i = 0; i < Layers; i++)
        {
            layerRpm[i] = idleRpm * Mathf.Pow(ratio, i);
            layers[i] = Source(i < existing.Length ? existing[i] : gameObject.AddComponent<AudioSource>(), main, RenderLoop(layerRpm[i], i));
        }
        whine = Source(existing.Length > Layers ? existing[Layers] : gameObject.AddComponent<AudioSource>(), main, RenderWhine());
        // Remove leftover voices from an earlier Play Mode script reload.
        foreach (var source in existing)
        {
            if (source == whine || System.Array.IndexOf(layers, source) >= 0) continue;
            if (source.clip && source.clip.name.StartsWith("Engine")) source.Stop();
        }
    }

    static AudioSource Source(AudioSource src, AudioSource template, AudioClip clip)
    {
        src.outputAudioMixerGroup = template.outputAudioMixerGroup;
        src.priority = template.priority;
        src.clip = clip;
        src.loop = true;
        src.spatialBlend = 0f;
        src.playOnAwake = true;
        src.volume = 0f;
        src.Play();
        return src;
    }

    void OnDisable()
    {
        foreach (var layer in layers) if (layer) layer.Stop();
        if (whine) whine.Stop();
    }

    void LateUpdate()
    {
        // Update still runs at timeScale 0, so the pause menu and the challenge's cards are seen here.
        // AudioListener.pause and AudioListener.volume (the settings slider) reach these sources by themselves.
        bool paused = PauseMenu.IsPaused || DeliveryRun.ShowingCard;
        outGain = Mathf.MoveTowards(outGain, paused ? 0f : 1f, Time.unscaledDeltaTime / FadeSeconds);

        float throttle = bike != null ? bike.Throttle01 : 0f;
        float spd = bike != null ? Mathf.Clamp01(Mathf.Abs(bike.SpeedKmh) / Mathf.Max(1f, bike.MaxSpeedKmh)) : 0f;

        float target = idleRpm + (maxRpm - idleRpm) * Mathf.Clamp01(throttle * 0.55f + spd * 0.55f);
        rpm = Mathf.MoveTowards(rpm, target, (target > rpm ? rpmRiseRate : rpmFallRate) * Time.deltaTime);
        load = Mathf.MoveTowards(load, throttle, 4f * Time.deltaTime);
        speed01 = spd;

        float gain = volume * (0.45f + 0.55f * load) * outGain;
        // The two loops either side of the rpm share the sound, each pitched to the rpm (logarithmic crossfade).
        float position = Mathf.Clamp(Mathf.Log(rpm / idleRpm) / Mathf.Log(layerRpm[1] / idleRpm), 0f, Layers - 1);
        int below = Mathf.Min((int)position, Layers - 2);
        float blend = position - below;
        for (int i = 0; i < Layers; i++)
        {
            layers[i].mute = paused;
            float weight = i == below ? 1f - blend : i == below + 1 ? blend : 0f;
            layers[i].volume = weight * gain;
            if (weight > 0f) layers[i].pitch = rpm / layerRpm[i];
        }
        whine.mute = paused;
        whine.volume = speed01 * gain;
        whine.pitch = Mathf.Max(.05f, speed01);
    }

    float Noise()
    {
        rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
        return (rng & 0xFFFFFF) / 8388607.5f - 1f;
    }

    // One second of the old filter's engine at a fixed rpm, cut to a whole number of firings so it loops seamlessly.
    // Each firing still gets its own strength and length (uneven combustion); the loop is rendered twice from the
    // same seed and the second pass kept, so the low-pass starts already settled and the seam matches.
    AudioClip RenderLoop(float r, int index)
    {
        float fireHz = r / 120f;                                  // 4-stroke single: one firing every two revs
        int firings = Mathf.Max(1, Mathf.RoundToInt(fireHz * LoopSeconds));
        int samples = Mathf.RoundToInt(firings / fireHz * Rate);
        var gains = new float[firings];
        var starts = new int[firings + 1];
        rng = 22222u + (uint)index * 7919u;
        float total = 0f;
        var stretch = new float[firings];
        for (int k = 0; k < firings; k++)
        {
            gains[k] = 0.85f + 0.3f * (Noise() * 0.5f + 0.5f);
            stretch[k] = 1f + 0.03f * Noise();
            total += stretch[k];
        }
        float run = 0f;
        for (int k = 0; k < firings; k++) { starts[k] = Mathf.RoundToInt(run / total * samples); run += stretch[k]; }
        starts[firings] = samples;

        float resHz = exhaustResonanceHz + r * 0.022f;
        float lpCoef = 1f - Mathf.Exp(-2f * Mathf.PI * (1400f + r * 0.15f) / Rate);
        var data = new float[samples];
        float lowpass = 0f;
        uint seed = rng;
        for (int pass = 0; pass < 2; pass++)
        {
            rng = seed;
            for (int k = 0; k < firings; k++)
            {
                int length = starts[k + 1] - starts[k];
                float period = (float)length / Rate;
                float tau = Mathf.Min(0.012f, 0.3f * period);     // how fast each putt dies away
                for (int n = 0; n < length; n++)
                {
                    float t = (float)n / Rate;                    // seconds since this firing
                    float env = Mathf.Exp(-t / tau);
                    float putt = Mathf.Sin(2f * Mathf.PI * resHz * t) * env * gains[k];
                    float rasp = Noise() * env * 0.35f;
                    float body = Mathf.Sin(2f * Mathf.PI * n / length) * 0.2f;
                    float s = putt + rasp + body + Noise() * 0.02f;
                    lowpass += (s - lowpass) * lpCoef;
                    data[starts[k] + n] = (float)System.Math.Tanh(1.6f * lowpass);
                }
            }
        }
        var clip = AudioClip.Create("Engine" + Mathf.RoundToInt(r), samples, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // The CVT belt whine at full speed; its pitch then follows speed (the old filter's 0.04 level, before the gain).
    static AudioClip RenderWhine()
    {
        int samples = Mathf.RoundToInt(Rate * LoopSeconds);
        double cycles = System.Math.Round(WhineHz * LoopSeconds);
        var data = new float[samples];
        for (int n = 0; n < samples; n++) data[n] = 0.04f * (float)System.Math.Sin(2 * System.Math.PI * cycles * n / samples);
        var clip = AudioClip.Create("EngineWhine", samples, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
