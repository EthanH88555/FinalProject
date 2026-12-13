using UnityEngine;

/// <summary>
/// The way the game is played, picked on the title screen (開始遊戲 → 選擇模式):
/// 闖關模式 = the three delivery levels in a row (DeliveryRun); 自由模式 = riding around the map freely (FreeRide).
/// Entering the game scene straight from the Editor plays the challenge, as before the modes existed.
/// </summary>
public static class GameMode
{
    public enum Kind { Challenge, Free }

    public static Kind Current { get; private set; } = Kind.Challenge;
    public static bool IsFree => Current == Kind.Free;

    public static void Set(Kind kind) => Current = kind;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Current = Kind.Challenge;
}
