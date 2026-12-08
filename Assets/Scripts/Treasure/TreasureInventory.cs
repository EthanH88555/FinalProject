using System;
using System.Collections.Generic;
using UnityEngine;

public enum TreasureSource { Pickup, LevelReward, Debug }

/// <summary>
/// The treasures the player has. Kept in a static list, so it carries over from one level to the next while the game
/// scene stays loaded; GameProgress.NewGame() empties it. (If levels ever reload the scene, this still survives.)
/// Each treasure can be owned once.
/// </summary>
public static class TreasureInventory
{
    public const int EquipmentLimit = 5;
    static readonly List<TreasureData> owned = new();

    public static IReadOnlyList<TreasureData> Owned => owned;

    /// <summary>A treasure was just added (and how it was found).</summary>
    public static event Action<TreasureData, TreasureSource> Added;
    /// <summary>The list changed (added or cleared).</summary>
    public static event Action Changed;

    public static bool Owns(TreasureData t) => t && owned.Contains(t);

    public static bool Add(TreasureData t, TreasureSource source)
    {
        if (!t || owned.Contains(t) || owned.Count >= EquipmentLimit) return false;
        owned.Add(t);
        PlayerStats.Recalculate();
        Added?.Invoke(t, source);
        Changed?.Invoke();
        return true;
    }

    public static void Clear()
    {
        owned.Clear();
        PlayerStats.Recalculate();
        Changed?.Invoke();
    }

    // play mode may start without a domain reload: don't keep last session's treasures
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        owned.Clear();
        Added = null;
        Changed = null;
        PlayerStats.Recalculate();
    }
}
