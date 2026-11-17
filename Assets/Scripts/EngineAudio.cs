using UnityEngine;

/// <summary>
/// Procedural single-cylinder scooter engine (no audio files needed) plus the turn-signal relay click.
/// Each power stroke makes a short decaying "putt"; RPM follows throttle and speed like a CVT scooter.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class EngineAudio : MonoBehaviour
{
    [SerializeField] MotorcycleController bike;
    [SerializeField] TurnSignals signals;

    [Header("Engine")]
    [SerializeField] float idleRpm = 1600f;
    [SerializeField] float maxRpm = 7800f;
    [SerializeField] float rpmRiseRate = 9000f;   // rpm per second
    [SerializeField] float rpmFallRate = 5000f;
    [SerializeField, Range(0f, 1f)] float volume = 0.5f;
    [SerializeField] float exhaustResonanceHz = 110f;

    [Header("Turn signal click")]
    [SerializeField, Range(0f, 1f)] float clickVolume = 0.35f;

    // written on the main thread, read on the audio thread
    float rpm, load, speed01;
    volatile int clickRequest;   // 0 = none, 1 = tick (on), 2 = tock (off)

    // audio-thread state
    int sampleRate;
    double cyclePhase, whinePhase;
    float pulseGain = 1f, cycleStretch = 1f, lowpass, clickT = 1f, clickFreq;
    uint rng = 22222u;

    public float Rpm => rpm;

    void Awake()
    {
        sampleRate = AudioSettings.outputSampleRate;
        rpm = idleRpm;

        var src = GetComponent<AudioSource>();
        // a silent looping clip keeps the source running; the sound itself is written in OnAudioFilterRead
        src.clip = AudioClip.Create("EngineCarrier", sampleRate, 1, sampleRate, false);
        src.loop = true;
        src.spatialBlend = 0f;
        src.playOnAwake = true;
        src.volume = 1f;
        if (!src.isPlaying) src.Play();
    }

    void OnEnable() { if (signals != null) signals.Ticked += OnTick; }
    void OnDisable() { if (signals != null) signals.Ticked -= OnTick; }

    void OnTick(bool on) => clickRequest = on ? 1 : 2;

    void Update()
    {
        float throttle = bike != null ? bike.Throttle01 : 0f;
        float spd = bike != null ? Mathf.Clamp01(Mathf.Abs(bike.SpeedKmh) / Mathf.Max(1f, bike.MaxSpeedKmh)) : 0f;

        float target = idleRpm + (maxRpm - idleRpm) * Mathf.Clamp01(throttle * 0.55f + spd * 0.55f);
        rpm = Mathf.MoveTowards(rpm, target, (target > rpm ? rpmRiseRate : rpmFallRate) * Time.deltaTime);
        load = Mathf.MoveTowards(load, throttle, 4f * Time.deltaTime);
        speed01 = spd;
    }

    float Noise()
    {
        rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
        return (rng & 0xFFFFFF) / 8388607.5f - 1f;
    }

    void OnAudioFilterRead(float[] data, int channels)
    {
        float r = rpm, ld = load, sp = speed01;
        float fireHz = r / 120f;                          // 4-stroke single: one firing every two revs
        float period = 1f / fireHz;
        float tau = Mathf.Min(0.012f, 0.3f * period);     // how fast each putt dies away
        float resHz = exhaustResonanceHz + r * 0.022f;
        float gain = volume * (0.45f + 0.55f * ld);
        float lpCoef = 1f - Mathf.Exp(-2f * Mathf.PI * (1400f + r * 0.15f) / sampleRate);
        double dt = 1.0 / sampleRate;

        int req = clickRequest;
        if (req != 0) { clickRequest = 0; clickT = 0f; clickFreq = req == 1 ? 2400f : 1700f; }

        for (int i = 0; i < data.Length; i += channels)
        {
            cyclePhase += dt * fireHz / cycleStretch;
            if (cyclePhase >= 1.0)
            {
                cyclePhase -= 1.0;
                pulseGain = 0.85f + 0.3f * (Noise() * 0.5f + 0.5f);   // uneven combustion
                cycleStretch = 1f + 0.03f * Noise();
            }
            float t = (float)cyclePhase * period;                    // seconds since this firing
            float env = Mathf.Exp(-t / tau);
            float putt = Mathf.Sin(2f * Mathf.PI * resHz * t) * env * pulseGain;
            float rasp = Noise() * env * 0.35f;
            float body = Mathf.Sin(2f * Mathf.PI * (float)cyclePhase) * 0.2f;

            whinePhase += dt * (sp * 650f);                             // CVT belt whine rises with speed
            float whine = Mathf.Sin(2f * Mathf.PI * (float)whinePhase) * 0.04f * sp;

            float s = putt + rasp + body + Noise() * 0.02f;
            lowpass += (s - lowpass) * lpCoef;
            float engine = (float)System.Math.Tanh(1.6f * lowpass) * gain + whine * gain;

            float click = 0f;
            if (clickT < 0.03f)
            {
                click = (Noise() * 0.5f + Mathf.Sin(2f * Mathf.PI * clickFreq * clickT)) * Mathf.Exp(-clickT / 0.0025f) * clickVolume;
                clickT += (float)dt;
            }

            float o = engine + click;
            for (int c = 0; c < channels; c++) data[i + c] = o;
        }
    }
}
