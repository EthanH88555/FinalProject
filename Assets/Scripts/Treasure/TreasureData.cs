using System;
using UnityEngine;

public enum TreasureTier { S, A, B, D }

/// <summary>Effects that need a game system of their own (not just a number), checked with PlayerStats.Has.</summary>
[Flags]
public enum TreasureAbility
{
    None = 0,
    CarCrashGuard = 1 << 0,    // blocks one fatal car crash, then 3 s invincible (once per run)
    HornPush = 1 << 1,         // the horn pushes vehicles ahead out of the way
    WrongWayImmune = 1 << 2,   // wrong-way e-bikes pass straight through
    HitBoost = 1 << 3,         // getting hit gives a 2 s speed burst instead of a stagger
    MosesAura = 1 << 4,        // everything on campus steps aside as you come
    LockHealth = 1 << 5,       // deliveries never go down
}

/// <summary>
/// What one treasure does. Percentages are whole numbers (+20 = +20 %). Effects of several treasures add up
/// (see PlayerStats). Only the numbers are used directly; abilities wait for their systems.
/// </summary>
[Serializable]
public class TreasureEffect
{
    [Tooltip("外送上限（= 血量上限）+n 份")] public int maxDeliveries;
    [Tooltip("基礎移動速度 +%：加速與極速一起變")] public float speed;
    [Tooltip("極速 +%")] public float topSpeed;
    [Tooltip("起步加速度 +%（負的 = 變慢）")] public float acceleration;
    [Tooltip("轉向靈活度 +%")] public float steering;
    [Tooltip("碰撞判定體積 +%（負的 = 縮小）")] public float hitbox;
    [Tooltip("閃避率（免傷機率）+%")] public float dodge;
    [Tooltip("被撞時把障礙物彈開、不扣份數的機率 +%")] public float obstacleBounce;
    [Tooltip("撞到行人時把行人彈開、不扣血的機率 +%")] public float pedestrianBounce;
    [Tooltip("喇叭的範圍與距離 +%")] public float hornRange;
    [Tooltip("機車前方的行人走路速度 -%")] public float pedestrianSlow;
    [Tooltip("開局自帶的護盾：每個可擋一次任意碰撞")] public int shields;
    public TreasureAbility abilities;
}

/// <summary>
/// One treasure (made by Tools → 寶物 → 建立寶物資料與道具 from the table in Assets/Editor/TreasureBuilder.cs:
/// change the table, not the asset).
/// </summary>
public class TreasureData : ScriptableObject
{
    public string id;
    public string displayName;
    public TreasureTier tier;
    [Tooltip("屬於第幾關的寶物池")] public int level = 1;
    [TextArea(2, 4)] public string description;
    public TreasureEffect effect = new();

    public Color TierColor => ColorOf(tier);

    public static Color ColorOf(TreasureTier t) => t switch
    {
        TreasureTier.S => new Color(.86f, .17f, .16f),
        TreasureTier.A => new Color(.95f, .55f, .12f),
        TreasureTier.B => new Color(.18f, .45f, .95f),
        _ => new Color(.45f, .5f, .58f),
    };
}
