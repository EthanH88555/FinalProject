using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Every treasure and the draw odds. Lives at Assets/Resources/TreasureDatabase.asset, made by Tools → 寶物 →
/// 建立寶物資料與道具 (the numbers come from Assets/Editor/TreasureBuilder.cs).
/// </summary>
public class TreasureDatabase : ScriptableObject
{
    public TreasureData[] treasures = new TreasureData[0];

    [Header("抽到各等級的機率（權重，同等級的寶物平分）")]
    public float weightS = 5f;
    public float weightA = 15f;
    public float weightB = 35f;
    public float weightD = 45f;

    static TreasureDatabase cached;

    public static TreasureDatabase Load()
    {
        if (!cached) cached = Resources.Load<TreasureDatabase>("TreasureDatabase");
        return cached;
    }

    public float Weight(TreasureTier t) => t switch
    {
        TreasureTier.S => weightS,
        TreasureTier.A => weightA,
        TreasureTier.B => weightB,
        _ => weightD,
    };

    static readonly List<TreasureData> candidates = new();
    static readonly int[] tierCount = new int[4];

    /// <summary>
    /// A random treasure from a level's pool that the player doesn't have yet (and isn't in skip), or null when
    /// none is left. A tier's chance is shared by the treasures still left in it; empty tiers drop out.
    /// </summary>
    public TreasureData Draw(int level, ICollection<TreasureData> skip = null)
    {
        candidates.Clear();
        System.Array.Clear(tierCount, 0, tierCount.Length);
        foreach (var t in treasures)
        {
            if (!t || t.level != level || TreasureInventory.Owns(t) || (skip != null && skip.Contains(t))) continue;
            candidates.Add(t);
            tierCount[(int)t.tier]++;
        }
        if (candidates.Count == 0) return null;

        float total = 0f;
        foreach (var t in candidates) total += Weight(t.tier) / tierCount[(int)t.tier];
        float r = Random.value * total;
        foreach (var t in candidates)
        {
            r -= Weight(t.tier) / tierCount[(int)t.tier];
            if (r <= 0f) return t;
        }
        return candidates[candidates.Count - 1];
    }
}
