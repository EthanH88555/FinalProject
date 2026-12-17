using UnityEngine;

/// <summary>Deterministic, unscaled tray physics. Presentation and pause handling live in GateEntranceSequence.</summary>
public sealed class GateMealBalance
{
    public const float Duration = 10f;
    public const int ItemCount = 3;
    public readonly float[] Position = new float[ItemCount];
    public readonly float[] Velocity = new float[ItemCount];
    public readonly bool[] Fallen = new bool[ItemCount];
    public float Elapsed { get; private set; }
    public float Tilt { get; private set; }
    public int Lost { get; private set; }
    public bool Finished => Elapsed >= Duration;
    public float Remaining => Mathf.Max(0, Duration - Elapsed);

    public GateMealBalance() => Reset();

    public void Reset()
    {
        Elapsed = Tilt = 0;
        Lost = 0;
        for (int i = 0; i < ItemCount; i++)
        {
            Position[i] = (i - 1) * .27f;
            Velocity[i] = 0;
            Fallen[i] = false;
        }
    }

    public void Step(float seconds, float input)
    {
        float left = Mathf.Clamp(seconds, 0, .15f);
        input = Mathf.Clamp(input, -1, 1);
        while (left > .00001f && !Finished)
        {
            float dt = Mathf.Min(left, Mathf.Min(1f / 120f, Duration - Elapsed));
            left -= dt;
            Elapsed += dt;
            Tilt = Mathf.MoveTowards(Tilt, input, dt * 3.4f);
            float shake = .6f + .65f * Mathf.Sin(Elapsed * 2.2f) + .3f * Mathf.Sin(Elapsed * 4.1f);
            for (int i = 0; i < ItemCount; i++)
            {
                if (Fallen[i]) continue;
                float acceleration = Tilt * 3.3f + shake + .06f * (i - 1) * Mathf.Sin(Elapsed * 3);
                Velocity[i] += (acceleration - Velocity[i] * 1.5f) * dt;
                Position[i] += Velocity[i] * dt;
                if (Mathf.Abs(Position[i]) <= .88f) continue;
                Fallen[i] = true;
                Lost++;
            }
        }
    }
}
