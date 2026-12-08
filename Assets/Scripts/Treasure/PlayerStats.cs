using System;
using UnityEngine;

/// <summary>
/// The player's numbers after every owned treasure is counted. Treasures only change numbers here; game code reads them:
/// MotorcycleController (speed, acceleration, steering, hitbox) and TrafficSystem (people slowing down in front of the
/// bike) already do. The damage / horn / delivery systems aren't made yet: when they are, read MaxDeliveries,
/// DodgeChance, ObstacleBounceChance, PedestrianBounceChance, HornRangeMultiplier, StartShields and Has(ability) here.
///
/// Percentages from several treasures add up (+10 % and +5 % = +15 %); the hitbox shrinks multiply.
/// </summary>
public static class PlayerStats
{
    public const int BaseMaxDeliveries = 10;   // the run starts with 10 meals

    public static int MaxDeliveries { get; private set; } = BaseMaxDeliveries;
    /// <summary>Top speed scale (基礎移動速度 × 極速).</summary>
    public static float TopSpeedMultiplier { get; private set; } = 1f;
    /// <summary>Acceleration scale (基礎移動速度 × 起步加速度).</summary>
    public static float AccelerationMultiplier { get; private set; } = 1f;
    public static float SteeringMultiplier { get; private set; } = 1f;
    public static float HitboxScale { get; private set; } = 1f;
    public static float DodgeChance { get; private set; }
    public static float ObstacleBounceChance { get; private set; }
    public static float PedestrianBounceChance { get; private set; }
    public static float HornRangeMultiplier { get; private set; } = 1f;
    /// <summary>Walking speed of people in front of the bike (1 = normal, .5 = half).</summary>
    public static float PedestrianSpeedFactor { get; private set; } = 1f;
    public static int StartShields { get; private set; }
    public static TreasureAbility Abilities { get; private set; }

    public static bool Has(TreasureAbility a) => (Abilities & a) == a;

    public static event Action Changed;

    public static void Recalculate()
    {
        int deliveries = BaseMaxDeliveries, shields = 0;
        float speed = 0f, top = 0f, accel = 0f, steer = 0f, dodge = 0f, bounce = 0f, pedBounce = 0f, horn = 0f;
        float hitbox = 1f, pedSpeed = 1f;
        var abilities = TreasureAbility.None;

        foreach (var t in TreasureInventory.Owned)
        {
            var e = t.effect;
            deliveries += e.maxDeliveries;
            shields += e.shields;
            speed += e.speed;
            top += e.topSpeed;
            accel += e.acceleration;
            steer += e.steering;
            dodge += e.dodge;
            bounce += e.obstacleBounce;
            pedBounce += e.pedestrianBounce;
            horn += e.hornRange;
            hitbox *= 1f + e.hitbox / 100f;
            pedSpeed *= 1f - e.pedestrianSlow / 100f;
            abilities |= e.abilities;
        }

        MaxDeliveries = deliveries;
        StartShields = shields;
        TopSpeedMultiplier = Mathf.Max(.1f, (1f + speed / 100f) * (1f + top / 100f));
        AccelerationMultiplier = Mathf.Max(.1f, (1f + speed / 100f) * (1f + accel / 100f));
        SteeringMultiplier = Mathf.Max(.1f, 1f + steer / 100f);
        HitboxScale = Mathf.Clamp(hitbox, .6f, 2f);
        DodgeChance = Mathf.Clamp(dodge / 100f, 0, .5f);
        ObstacleBounceChance = Mathf.Clamp01(bounce / 100f);
        PedestrianBounceChance = Mathf.Clamp(pedBounce / 100f, 0, .5f);
        HornRangeMultiplier = Mathf.Max(0f, 1f + horn / 100f);
        PedestrianSpeedFactor = Mathf.Clamp01(pedSpeed);
        Abilities = abilities;
        Changed?.Invoke();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Changed = null;
}
