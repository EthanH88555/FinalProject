using System;
using UnityEngine;

/// <summary>
/// Which of the three levels the run is on, and whether a level is being played. DeliveryRun owns phase changes:
/// - when a level is cleared, call CompleteLevel(): levels 1–2 draw one treasure from that level's pool as the reward
///   (clearing level 3 draws nothing, the game is over) and move on to the next level;
/// - when the next level actually starts (after its intro / loading screen), call StartLevel(). Treasure timers
///   stand still in between, so a reward and the time left over start counting there.
/// 開始遊戲 on the title screen calls NewGame().
/// </summary>
public static class GameProgress
{
    public const int LevelCount = 3;

    static TreasureData pendingReward;
    public static int Level { get; private set; } = 1;
    public static bool Finished { get; private set; }
    /// <summary>A level is being played (treasure timers run, treasures drop).</summary>
    public static bool InLevel { get; private set; } = true;

    /// <summary>The level number changed (new game, level cleared).</summary>
    public static event Action LevelChanged;
    /// <summary>A level started being played after the countdown.</summary>
    public static event Action LevelStarted;

    public static void NewGame()
    {
        pendingReward = null;
        Level = 1;
        Finished = false;
        InLevel = false;
        TreasureInventory.Clear();
        PlayerStats.ResetDeliveries();
        LevelChanged?.Invoke();
    }

    /// <summary>Clears the current level: returns the treasure drawn as the reward (null after level 3 or if none is left).</summary>
    public static TreasureData CompleteLevel()
    {
        if (Finished) return null;
        TreasureData reward = null;
        if (Level < LevelCount)
        {
            var db = TreasureDatabase.Load();
            reward = db ? db.Draw(Level) : null;
            pendingReward = reward;
            Level++;
        }
        else Finished = true;
        InLevel = false;
        LevelChanged?.Invoke();
        return reward;
    }

    /// <summary>The next level starts being played: treasure timers run again.</summary>
    public static void StartLevel()
    {
        if (Finished || InLevel) return;
        if (pendingReward) TreasureInventory.Add(pendingReward, TreasureSource.LevelReward);
        pendingReward = null;
        InLevel = true;
        LevelStarted?.Invoke();
    }

    /// <summary>Stops treasure timers and drops when a delivery run fails.</summary>
    public static void StopLevel() => InLevel = false;

    // The finale resumes effect timers without drawing another stage-start drop or reward.
    internal static void ResumeFinalDelivery() => InLevel = true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        pendingReward = null;
        Level = 1;
        Finished = false;
        InLevel = true;
        LevelChanged = null;
        LevelStarted = null;
    }
}
