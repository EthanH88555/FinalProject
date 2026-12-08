using System;
using UnityEngine;

/// <summary>
/// Which of the three levels the run is on. The level flow isn't made yet: when a level is cleared, call
/// CompleteLevel() — it draws one treasure from that level's pool as the reward and moves on to the next level.
/// 開始遊戲 on the title screen calls NewGame().
/// </summary>
public static class GameProgress
{
    public const int LevelCount = 3;

    public static int Level { get; private set; } = 1;
    public static bool Finished { get; private set; }

    public static event Action LevelChanged;

    public static void NewGame()
    {
        Level = 1;
        Finished = false;
        TreasureInventory.Clear();
        LevelChanged?.Invoke();
    }

    /// <summary>Clears the current level: returns the treasure drawn as the reward (null if the pool is used up).</summary>
    public static TreasureData CompleteLevel()
    {
        if (Finished) return null;
        var db = TreasureDatabase.Load();
        var reward = db && UnityEngine.Random.value < .5f && TreasureInventory.Owned.Count < TreasureInventory.EquipmentLimit ? db.Draw(Level) : null;
        if (reward) TreasureInventory.Add(reward, TreasureSource.LevelReward);
        if (Level < LevelCount) Level++;
        else Finished = true;
        LevelChanged?.Invoke();
        return reward;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Level = 1;
        Finished = false;
        LevelChanged = null;
    }
}
