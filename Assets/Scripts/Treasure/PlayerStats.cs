using System;
using UnityEngine;

/// <summary>What the bike hit (for PlayerStats.TakeHit). Scooter is an NPC motorcycle.</summary>
public enum HitKind { Car, Scooter, Bicycle, EBike, Pedestrian, Obstacle, Truck, Bus }

/// <summary>What happened to a hit.</summary>
public enum HitResult
{
    Damaged,        // deliveries were taken
    Invincible,     // crash guard's invincibility
    Locked,         // LockHealth: deliveries can't go down
    PassedThrough,  // EBikeImmune and it was an e-bike
    Dodged,         // dodge chance
    Bounced,        // obstacle / pedestrian bounce chance
    Shielded,       // a shield took it
    Guarded,        // the crash guard went off (now invincible)
}

/// <summary>
/// The player's numbers from the treasures that are working right now (TreasureInventory), and the delivery count.
/// Game code reads them: MotorcycleController (speed, acceleration, steering, hitbox) and TrafficSystem (people
/// slowing down in front of the bike) already do.
///
/// DeliveryRun calls TakeHit(kind, amount) for NPC impacts that cost meals: it applies every treasure (invincibility,
/// lock, e-bike pass-through, dodge, bounces, shields, the crash guard, the a咖 rage) before taking deliveries.
/// The horn and "everyone moves aside" systems read Has(HornPush) / Has(MosesAura).
///
/// Percentages from several treasures add up (+10 % and +5 % = +15 %); hitbox shrinks multiply.
/// </summary>
public static class PlayerStats
{
    /// <summary>The run starts with this many meals. No treasure raises the limit; found deliveries may go over it.</summary>
    public const int BaseMaxDeliveries = 10;

    public static int MaxDeliveries => BaseMaxDeliveries;
    public static int Deliveries { get; private set; } = BaseMaxDeliveries;

    /// <summary>Top speed scale (基礎移動速度 × 極速).</summary>
    public static float TopSpeedMultiplier { get; private set; } = 1f;
    /// <summary>Acceleration scale (基礎移動速度 × 起步加速度 × rage).</summary>
    public static float AccelerationMultiplier { get; private set; } = 1f;
    public static float SteeringMultiplier { get; private set; } = 1f;
    public static float HitboxScale { get; private set; } = 1f;
    public static float DodgeChance { get; private set; }
    /// <summary>Walking speed of people in front of the bike (1 = normal, .5 = half).</summary>
    public static float PedestrianSpeedFactor { get; private set; } = 1f;
    /// <summary>How far the horn pushes vehicles aside while HornPush works (m).</summary>
    public static float HornPushDistance { get; private set; }
    public static int Shields { get; private set; }
    public static bool Invincible { get; private set; }
    /// <summary>Abilities working right now (timed ones while their time runs, CrashGuard while it waits).</summary>
    public static TreasureAbility Abilities { get; private set; }

    public static bool Has(TreasureAbility a) => (Abilities & a) == a;

    public static event Action Changed;

    // ───────── deliveries ─────────

    public static void ResetDeliveries()
    {
        Deliveries = BaseMaxDeliveries;
        Changed?.Invoke();
    }

    /// <summary>Adds found deliveries (may go over the limit).</summary>
    public static void AddDeliveries(int n)
    {
        Deliveries = Mathf.Max(0, Deliveries + n);
        Changed?.Invoke();
    }

    // ───────── hits ─────────

    /// <summary>
    /// The bike was hit and would lose `amount` deliveries: lets the treasures stop it first. Order: the free ones
    /// (invincible, lock, e-bike pass-through, dodge), then the ones a hit uses up (pedestrian bounce, obstacle bounce,
    /// shield, crash guard). A hit that gets through starts the a咖 rage.
    /// </summary>
    public static HitResult TakeHit(HitKind kind, int amount)
    {
        var owned = TreasureInventory.Owned;
        if (Invincible) return HitResult.Invincible;
        if (Has(TreasureAbility.LockHealth)) return HitResult.Locked;
        if (kind == HitKind.EBike && Has(TreasureAbility.EBikeImmune)) return HitResult.PassedThrough;
        if (DodgeChance > 0f && UnityEngine.Random.value < DodgeChance) return HitResult.Dodged;

        // 平交道柵欄: the first hit of any kind rolls once (pedestrians only before 2026/12/13)
        foreach (var o in owned)
        {
            if (!o.PedestrianBounceReady) continue;
            o.PedestrianBounceReady = false;
            bool ok = UnityEngine.Random.value < o.Data.effect.pedestrianBounce / 100f;
            TreasureInventory.Used();
            if (ok) return HitResult.Bounced;
            break;
        }

        foreach (var o in owned)
        {
            if (!o.BounceReady) continue;
            if (UnityEngine.Random.value < o.BounceChance)
            {
                o.BounceReady = false;
                TreasureInventory.Used();
                return HitResult.Bounced;
            }
            o.Misses++;
            TreasureInventory.Used();   // nothing used up, but the HUD shows the count
            break;
        }

        foreach (var o in owned)
        {
            if (o.Shields <= 0) continue;
            o.Shields--;
            TreasureInventory.Used();
            return HitResult.Shielded;
        }

        // 平安符: the first hit of any kind (cars only before 2026/12/13)
        foreach (var o in owned)
        {
            if (!o.GuardReady) continue;
            o.GuardReady = false;
            o.InvincibleLeft = o.Data.effect.invincibleTime;
            TreasureInventory.Used();
            return HitResult.Guarded;
        }

        Deliveries = Mathf.Max(0, Deliveries - Mathf.Max(0, amount));
        foreach (var o in owned)   // a咖: rage, not stacked or made longer while it runs
            if (o.Timed && (o.Data.effect.abilities & TreasureAbility.HitBoost) != 0 && o.BoostLeft <= 0f)
                o.BoostLeft = o.Data.effect.boostTime;
        Recalculate();
        return HitResult.Damaged;
    }

    // ───────── numbers ─────────

    public static void Recalculate()
    {
        float speed = 0f, top = 0f, accel = 0f, steer = 0f, dodge = 0f, hitbox = 1f, pedSpeed = 1f, horn = 0f;
        int shields = 0;
        bool invincible = false;
        var abilities = TreasureAbility.None;

        foreach (var o in TreasureInventory.Owned)
        {
            var e = o.Data.effect;
            shields += o.Shields;
            if (o.GuardReady) abilities |= TreasureAbility.CrashGuard;
            if (o.InvincibleLeft > 0f) invincible = true;
            if (!o.Timed) continue;
            speed += e.speed;
            top += e.topSpeed;
            accel += e.acceleration;
            steer += e.steering;
            dodge += e.dodge;
            hitbox *= 1f + e.hitbox / 100f;
            pedSpeed *= 1f - e.pedestrianSlow / 100f;
            horn = Mathf.Max(horn, e.hornPushDistance);
            abilities |= e.abilities & ~TreasureAbility.CrashGuard;
            if (o.BoostLeft > 0f) accel += e.boostAcceleration;
        }

        TopSpeedMultiplier = Mathf.Max(.1f, (1f + speed / 100f) * (1f + top / 100f));
        AccelerationMultiplier = Mathf.Max(.1f, (1f + speed / 100f) * (1f + accel / 100f));
        SteeringMultiplier = Mathf.Max(.1f, 1f + steer / 100f);
        HitboxScale = Mathf.Clamp(hitbox, .3f, 2f);
        DodgeChance = Mathf.Clamp01(dodge / 100f);
        PedestrianSpeedFactor = Mathf.Clamp01(pedSpeed);
        HornPushDistance = horn;
        Shields = shields;
        Invincible = invincible;
        Abilities = abilities;
        Changed?.Invoke();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Changed = null;
        Deliveries = BaseMaxDeliveries;
    }
}
