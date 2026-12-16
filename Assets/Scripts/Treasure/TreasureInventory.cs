using System;
using System.Collections.Generic;
using UnityEngine;

public enum TreasureSource { Pickup, LevelReward, Debug }

/// <summary>
/// A treasure the player has right now, with what is left of it. It leaves the list when nothing is left: the timed
/// part has run out, and the shield / crash guard / bounce chance has been used.
/// </summary>
public sealed class OwnedTreasure
{
    public TreasureData Data { get; }
    /// <summary>Seconds left of the timed part (0 = none, or over).</summary>
    public float TimeLeft { get; internal set; }
    /// <summary>Car-crash guard: still waiting for a car.</summary>
    public bool GuardReady { get; internal set; }
    /// <summary>Car-crash guard went off: seconds of invincibility left.</summary>
    public float InvincibleLeft { get; internal set; }
    public int Shields { get; internal set; }
    /// <summary>Obstacle bounce not used yet; Misses = hits it failed on so far (each one raises the chance).</summary>
    public bool BounceReady { get; internal set; }
    public int Misses { get; internal set; }
    /// <summary>The one pedestrian-bounce roll hasn't been made yet.</summary>
    public bool PedestrianBounceReady { get; internal set; }
    /// <summary>HitBoost rage left (seconds).</summary>
    public float BoostLeft { get; internal set; }

    public bool Timed => TimeLeft > 0f;
    public float BounceChance => Mathf.Clamp01((Data.effect.obstacleBounce + Data.effect.obstacleBounceStep * Misses) / 100f);
    internal bool Alive => TimeLeft > 0f || InvincibleLeft > 0f || GuardReady || Shields > 0 || BounceReady || PedestrianBounceReady;

    internal OwnedTreasure(TreasureData t)
    {
        Data = t;
        var e = t.effect;
        TimeLeft = e.duration;
        GuardReady = (e.abilities & TreasureAbility.CrashGuard) != 0;
        Shields = e.shields;
        BounceReady = e.obstacleBounce > 0f;
        PedestrianBounceReady = e.pedestrianBounce > 0f;
    }

    internal OwnedTreasure Copy() => (OwnedTreasure)MemberwiseClone();
}

/// <summary>
/// The treasures the player has. Static, so it carries over from one level to the next while the game scene stays
/// loaded (and would survive a scene reload); GameProgress.NewGame() empties it.
///
/// Rules (see AGENTS.md「關卡與寶物」):
/// - deliveries are added the moment a treasure is found, and that part is then used up;
/// - timers run only while a level is being played (GameProgress.InLevel), so a level reward starts counting when the
///   next level starts, and time left when a level is cleared carries over;
/// - finding a timed treasure that is still running adds its time to what is left;
/// - a used-up treasure leaves the list and can be found again, except a oncePerRun one;
/// - a treasure with something waiting to be used (shield, guard, bounce) can't be found again until it is used.
/// TreasureDrops ticks the timers.
/// </summary>
public static class TreasureInventory
{
    static readonly List<OwnedTreasure> owned = new();
    static readonly HashSet<TreasureData> gotThisRun = new();   // oncePerRun treasures already found

    public static IReadOnlyList<OwnedTreasure> Owned => owned;

    internal static OwnedTreasure[] CaptureForRetry()
    {
        var result = new OwnedTreasure[owned.Count];
        for (int i = 0; i < owned.Count; i++) result[i] = owned[i].Copy();
        return result;
    }

    internal static void RestoreForRetry(OwnedTreasure[] saved)
    {
        owned.Clear();
        foreach (var treasure in saved) owned.Add(treasure.Copy());
        PlayerStats.Recalculate();
        Changed?.Invoke();
    }

    /// <summary>A treasure was just found (and how).</summary>
    public static event Action<TreasureData, TreasureSource> Added;
    /// <summary>The list changed (added, used up, cleared).</summary>
    public static event Action Changed;

    public static bool Owns(TreasureData t) => Find(t) != null;

    public static OwnedTreasure Find(TreasureData t)
    {
        if (!t) return null;
        foreach (var o in owned) if (o.Data == t) return o;
        return null;
    }

    /// <summary>Can be found now (dropped on the road or drawn as a reward).</summary>
    public static bool CanReceive(TreasureData t)
    {
        if (!t) return false;
        if (t.oncePerRun && gotThisRun.Contains(t)) return false;
        var o = Find(t);
        if (o == null) return true;
        // still running: only a purely timed one may be found again (it adds its time)
        var e = t.effect;
        return e.duration > 0f && !o.GuardReady && o.InvincibleLeft <= 0f && o.Shields == 0 && !o.BounceReady && !o.PedestrianBounceReady;
    }

    public static bool Add(TreasureData t, TreasureSource source)
    {
        if (!CanReceive(t)) return false;
        var e = t.effect;
        if (e.deliveries != 0) PlayerStats.AddDeliveries(e.deliveries);
        if (e.Lasts)
        {
            var o = Find(t);
            if (o != null) o.TimeLeft += e.duration;
            else owned.Add(new OwnedTreasure(t));
        }
        if (t.oncePerRun) gotThisRun.Add(t);
        PlayerStats.Recalculate();
        Added?.Invoke(t, source);
        Changed?.Invoke();
        return true;
    }

    /// <summary>Counts the timers down (only while a level is being played) and takes away what is used up.</summary>
    public static void Tick(float dt)
    {
        if (dt <= 0f || owned.Count == 0 || !GameProgress.InLevel) return;
        bool statsChanged = false, listChanged = false;
        for (int i = owned.Count - 1; i >= 0; i--)
        {
            var o = owned[i];
            if (o.TimeLeft > 0f) { o.TimeLeft = Mathf.Max(0f, o.TimeLeft - dt); statsChanged |= o.TimeLeft <= 0f; }
            if (o.InvincibleLeft > 0f) { o.InvincibleLeft = Mathf.Max(0f, o.InvincibleLeft - dt); statsChanged |= o.InvincibleLeft <= 0f; }
            if (o.BoostLeft > 0f) { o.BoostLeft = Mathf.Max(0f, o.BoostLeft - dt); statsChanged |= o.BoostLeft <= 0f; }
            if (!o.Alive) { owned.RemoveAt(i); listChanged = true; }
        }
        if (statsChanged || listChanged) PlayerStats.Recalculate();
        if (listChanged) Changed?.Invoke();
    }

    /// <summary>Called by PlayerStats when a hit used something up.</summary>
    internal static void Used()
    {
        for (int i = owned.Count - 1; i >= 0; i--) if (!owned[i].Alive) owned.RemoveAt(i);
        PlayerStats.Recalculate();
        Changed?.Invoke();
    }

    public static void Clear()
    {
        owned.Clear();
        gotThisRun.Clear();
        PlayerStats.Recalculate();
        Changed?.Invoke();
    }

    // play mode may start without a domain reload: don't keep last session's treasures
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        owned.Clear();
        gotThisRun.Clear();
        Added = null;
        Changed = null;
        PlayerStats.Recalculate();
    }
}
