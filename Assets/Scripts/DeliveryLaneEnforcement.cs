using UnityEngine;

/// <summary>All three stages: road-aware warnings before penalties. No scene triggers or per-frame allocations.</summary>
public sealed partial class DeliveryLaneEnforcement
{
    // ShennongRoadBuilder: side-street asphalt centre/half-width. A sideways turn across one is exempt.
    // The -120 pedestrian-only crossing is deliberately absent.
    static readonly Vector2[] Junctions =
    {
        new(-240.5f, 8.25f), new(-189.5f, 10.25f), new(-71f, 10.25f),
        new(0f, 7.35f), new(81.5f, 7f)
    };

    public bool Violating { get; private set; }
    public float WrongSeconds { get; private set; }
    public float CooldownLeft { get; private set; }
    public float SecondsUntilFine => Mathf.Max(0, Mathf.Max(DeliveryRules.LaneCorrectionSeconds - WrongSeconds, CooldownLeft));

    public void Reset()
    {
        Violating = false;
        WrongSeconds = CooldownLeft = 0;
        networkCheckLeft = 0;
    }

    static bool TryShennong(Vector3 position, Vector3 forward, out bool wrong)
    {
        wrong = false;
        // The road ends at the Daxue junction's crosswalk. Roundabout and campus roads have different axes.
        if (position.z < -269f || position.z > 137.5f || Mathf.Abs(position.x) > 9.75f) return false;
        // Northbound outer lane starts at x=5.25. Allow 20 cm around its dashed boundary to avoid jitter fines.
        if (position.x >= 5.05f) return true;
        if (Mathf.Abs(forward.x) > .7f)
            for (int i = 0; i < Junctions.Length; i++)
                if (Mathf.Abs(position.z - Junctions[i].x) <= Junctions[i].y + 1f) return true;
        wrong = true;
        return true;
    }

    /// <returns>One fine became due. Even a long frame can never charge multiple fines at once.</returns>
    public bool Step(float dt, Vector3 position, Vector3 forward, int stage, bool playing, bool paused)
    {
        if (!playing || stage < 1 || stage > GameProgress.LevelCount) { Reset(); return false; }
        if (paused || dt <= 0) return false;
        CooldownLeft = Mathf.Max(0, CooldownLeft - dt);
        bool wasViolating = Violating;
        Violating = QueryRoad(position, forward, dt);
        if (!Violating) { WrongSeconds = 0; return false; }
        // Always show at least one warning frame first, even after a long frame or a teleport.
        if (!wasViolating) { WrongSeconds = 0; return false; }
        WrongSeconds += dt;
        if (WrongSeconds + .00001f < DeliveryRules.LaneCorrectionSeconds || CooldownLeft > .00001f) return false;
        CooldownLeft = DeliveryRules.LaneFineInterval;
        return true;
    }
}
