using System;
using UnityEngine;

/// <summary>Treasure tiers, best first. (The design spec called the last one D; the team renamed it C.)</summary>
public enum TreasureTier { S, A, B, C }

/// <summary>Effects that need a game system of their own (not just a number), checked with PlayerStats.Has.</summary>
[Flags]
public enum TreasureAbility
{
    None = 0,
    CrashGuard = 1 << 0,       // the first hit (any kind; cars only before 2026/12/13) does nothing, then invincible for invincibleTime
    HornPush = 1 << 1,         // while timed: the horn pushes vehicles within hornPushDistance aside
    EBikeImmune = 1 << 2,      // while timed: e-bikes pass straight through, no damage
    HitBoost = 1 << 3,         // while timed: getting hit (still costs deliveries) gives a boostTime rage
    MosesAura = 1 << 4,        // while timed: cars and people nearby move aside
    LockHealth = 1 << 5,       // while timed: deliveries never go down
}

/// <summary>
/// What one treasure does (see AGENTS.md「關卡與寶物」). Three kinds of parts, any mix:
/// - instant: deliveries are added the moment it is found (may go over the limit);
/// - timed: the numbers and the "while timed" abilities work for duration seconds, then the treasure is used up;
/// - waiting: shields, the crash guard and the bounce chances stay until they are used.
/// Percentages are whole numbers (+20 = +20 %).
/// </summary>
[Serializable]
public class TreasureEffect
{
    [Header("馬上觸發")]
    [Tooltip("撿到時馬上補的外送份數（可以超過上限）")] public int deliveries;

    [Header("限時")]
    [Tooltip("限時效果的秒數（0 = 沒有限時效果）")] public float duration;
    [Tooltip("基礎移動速度 +%：加速與極速一起變")] public float speed;
    [Tooltip("極速 +%")] public float topSpeed;
    [Tooltip("起步加速度 +%（負的 = 變慢）")] public float acceleration;
    [Tooltip("轉向靈活度 +%")] public float steering;
    [Tooltip("碰撞判定體積 +%（負的 = 縮小）")] public float hitbox;
    [Tooltip("閃避率（免傷機率）+%")] public float dodge;
    [Tooltip("機車前方的行人走路速度 -%")] public float pedestrianSlow;
    [Tooltip("HornPush：喇叭逼退車輛的距離（公尺）")] public float hornPushDistance;
    [Tooltip("HitBoost：被撞後暴走的秒數")] public float boostTime;
    [Tooltip("HitBoost：暴走時加速度 +%")] public float boostAcceleration;

    [Header("等到用掉為止")]
    [Tooltip("護盾：每個可擋一次任何碰撞")] public int shields;
    [Tooltip("CrashGuard：擋下第一次撞擊後無敵的秒數")] public float invincibleTime;
    [Tooltip("被撞時把障礙物彈開、不扣份數的機率 %（第一次）；彈開一次就用完")] public float obstacleBounce;
    [Tooltip("每次沒彈開，下次的機率再 +%")] public float obstacleBounceStep;
    [Tooltip("第一次被撞（任何碰撞，2026/12/13 前只限行人）時彈開、不扣份數的機率 %；不管成功與否都用完")] public float pedestrianBounce;

    public TreasureAbility abilities;

    /// <summary>Has a part that stays after it is found (timed or waiting to be used).</summary>
    public bool Lasts => duration > 0f || shields > 0 || obstacleBounce > 0f || pedestrianBounce > 0f
                         || (abilities & TreasureAbility.CrashGuard) != 0;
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
    [Tooltip("屬於第幾關的寶物池（只會掉在這一關的路上）")] public int level = 1;
    [TextArea(2, 4)] public string description;
    [Tooltip("整局只能拿到一次（用掉後不會再出現）")] public bool oncePerRun;
    [Tooltip("> 0：不參加一般掉落與過關抽獎，進這一關時擲一次這個機率 %，中了就在路上掉一個")]
    [Range(0f, 100f)] public float levelStartDropChance;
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
