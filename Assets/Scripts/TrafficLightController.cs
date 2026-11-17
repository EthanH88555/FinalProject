using System;
using UnityEngine;

/// <summary>
/// Runs the intersection's signals: main road and cross street take turns,
/// each going green -> yellow -> all-red before the other side gets green.
/// </summary>
public class TrafficLightController : MonoBehaviour
{
    public enum Light { Red, Yellow, Green }

    [Serializable]
    public class SignalGroup
    {
        public Renderer[] red;
        public Renderer[] yellow;
        public Renderer[] green;
    }

    [Header("Signal heads")]
    [SerializeField] SignalGroup mainRoad = new SignalGroup();
    [SerializeField] SignalGroup crossStreet = new SignalGroup();

    [Header("Lens materials")]
    [SerializeField] Material redOn, redOff, yellowOn, yellowOff, greenOn, greenOff;

    [Header("Timing (seconds)")]
    [SerializeField] float mainGreen = 30f;
    [SerializeField] float crossGreen = 15f;
    [SerializeField] float yellowTime = 3f;
    [SerializeField] float allRedTime = 2f;
    [Tooltip("Seconds into the cycle when play starts (0 = main road just turned green).")]
    [SerializeField] float startOffset = 0f;

    public Light MainRoad { get; private set; }
    public Light CrossStreet { get; private set; }
    /// <summary>Seconds until the current phase changes.</summary>
    public float TimeLeftInPhase { get; private set; }

    public event Action Changed;

    float t;
    int phase = -1;

    // (main, cross) per phase
    static readonly Light[,] Phases =
    {
        { Light.Green,  Light.Red    },
        { Light.Yellow, Light.Red    },
        { Light.Red,    Light.Red    },
        { Light.Red,    Light.Green  },
        { Light.Red,    Light.Yellow },
        { Light.Red,    Light.Red    },
    };

    float Duration(int p) => p switch
    {
        0 => mainGreen,
        3 => crossGreen,
        1 or 4 => yellowTime,
        _ => allRedTime,
    };

    float CycleLength()
    {
        float sum = 0f;
        for (int p = 0; p < 6; p++) sum += Duration(p);
        return sum;
    }

    void Start()
    {
        t = Mathf.Repeat(startOffset, CycleLength());
        Tick();
    }

    void Update()
    {
        t = Mathf.Repeat(t + Time.deltaTime, CycleLength());
        Tick();
    }

    void Tick()
    {
        float acc = 0f;
        int p = 0;
        for (; p < 6; p++)
        {
            float d = Duration(p);
            if (t < acc + d) { TimeLeftInPhase = acc + d - t; break; }
            acc += d;
        }
        if (p >= 6) p = 5;
        if (p == phase) return;

        phase = p;
        MainRoad = Phases[p, 0];
        CrossStreet = Phases[p, 1];
        Show(mainRoad, MainRoad);
        Show(crossStreet, CrossStreet);
        Changed?.Invoke();
    }

    void Show(SignalGroup g, Light light)
    {
        Set(g.red, light == Light.Red ? redOn : redOff);
        Set(g.yellow, light == Light.Yellow ? yellowOn : yellowOff);
        Set(g.green, light == Light.Green ? greenOn : greenOff);
    }

    static void Set(Renderer[] renderers, Material m)
    {
        if (renderers == null || m == null) return;
        foreach (var r in renderers) if (r != null) r.sharedMaterial = m;
    }
}
