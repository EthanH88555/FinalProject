using System;
using UnityEngine;

/// <summary>
/// Which of the three levels the run is on, and whether a level is being played. Each clear has a 50% reward chance
///   while equipment slots remain. Clearing level 3 finishes the run.
/// - when the next level actually starts (after its intro / loading screen), call StartLevel(). Treasure timers
///   stand still in between, so a reward and the time left over start counting there.
/// 開始遊戲 on the title screen calls NewGame().
/// </summary>
public static class GameProgress
{
    public const int LevelCount = 3;

    public static int Level { get; private set; } = 1;
    public static bool Finished { get; private set; }
    /// <summary>A level is being played (treasure timers run, treasures drop).</summary>
    public static bool InLevel { get; private set; } = true;

    /// <summary>The level number changed (new game, level cleared).</summary>
    public static event Action LevelChanged;
    /// <summary>A level started being played (new game, StartLevel).</summary>
    public static event Action LevelStarted;

    public static void NewGame()
    {
        Level = 1;
        Finished = false;
        InLevel = true;
        TreasureInventory.Clear();
        PlayerStats.ResetDeliveries();
        LevelChanged?.Invoke();
        LevelStarted?.Invoke();
    }

    /// <summary>Clears the current level: returns the treasure drawn as the reward (null if no reward was added).</summary>
    public static TreasureData CompleteLevel()
    {
        if (Finished) return null;
        var db = TreasureDatabase.Load();
        var reward = db && UnityEngine.Random.value < .5f && TreasureInventory.Owned.Count < TreasureInventory.EquipmentLimit ? db.Draw(Level) : null;
        if (reward && !TreasureInventory.Add(reward, TreasureSource.LevelReward)) reward = null;
        if (Level < LevelCount) Level++;
        else Finished = true;
        InLevel = false;
        LevelChanged?.Invoke();
        return reward;
    }

    /// <summary>The next level starts being played: treasure timers run again.</summary>
    public static void StartLevel()
    {
        if (Finished || InLevel) return;
        InLevel = true;
        LevelStarted?.Invoke();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Level = 1;
        Finished = false;
        InLevel = true;
        LevelChanged = null;
        LevelStarted = null;
    }
}
