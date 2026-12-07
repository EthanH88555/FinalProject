using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Treasure UI: the list of owned treasures in the top-right corner (with the delivery limit they give) and a banner
/// at the top when one is found. Part of Assets/Resources/TreasureSystem.prefab (made by Tools → 寶物 → 建立寶物資料與道具).
/// </summary>
public class TreasureHUD : MonoBehaviour
{
    [Header("List (top right)")]
    [SerializeField] GameObject listPanel;
    [SerializeField] RectTransform listRows;
    [SerializeField] GameObject rowTemplate;       // children: Chip (Image) / Letter (TMP), Name (TMP)
    [SerializeField] TMP_Text summary;

    [Header("Banner")]
    [SerializeField] CanvasGroup banner;
    [SerializeField] Image bannerChip;
    [SerializeField] TMP_Text bannerLetter, bannerHeader, bannerName, bannerDescription;
    [SerializeField] float bannerTime = 5f;

    readonly List<GameObject> rows = new();
    readonly Queue<(TreasureData t, TreasureSource source)> queue = new();
    float bannerClock = -1f;

    void OnEnable()
    {
        TreasureInventory.Added += OnAdded;
        TreasureInventory.Changed += Refresh;
        PlayerStats.Changed += RefreshSummary;
        Refresh();
    }

    void OnDisable()
    {
        TreasureInventory.Added -= OnAdded;
        TreasureInventory.Changed -= Refresh;
        PlayerStats.Changed -= RefreshSummary;
    }

    void Start()
    {
        if (rowTemplate) rowTemplate.SetActive(false);
        if (banner) { banner.alpha = 0f; banner.gameObject.SetActive(false); }
        Refresh();
    }

    // ───────── list ─────────

    void Refresh()
    {
        if (!listRows || !rowTemplate) return;
        var owned = TreasureInventory.Owned;
        while (rows.Count < owned.Count)
        {
            var r = Instantiate(rowTemplate, listRows);
            r.name = "Row";
            rows.Add(r);
        }
        for (int i = 0; i < rows.Count; i++)
        {
            bool on = i < owned.Count;
            rows[i].SetActive(on);
            if (on) Fill(rows[i].transform, owned[i]);
        }
        if (listPanel) listPanel.SetActive(owned.Count > 0);
        RefreshSummary();
    }

    static void Fill(Transform row, TreasureData t)
    {
        var chip = row.Find("Chip");
        if (chip && chip.TryGetComponent<Image>(out var img)) img.color = t.TierColor;
        var letter = row.Find("Chip/Letter");
        if (letter && letter.TryGetComponent<TMP_Text>(out var l)) l.SetText(t.tier.ToString());
        var name = row.Find("Name");
        if (name && name.TryGetComponent<TMP_Text>(out var n)) n.SetText(t.displayName);
    }

    void RefreshSummary()
    {
        if (summary) summary.SetText("外送上限 {0} 份", PlayerStats.MaxDeliveries);
    }

    // ───────── banner ─────────

    void OnAdded(TreasureData t, TreasureSource source)
    {
        queue.Enqueue((t, source));
        if (bannerClock < 0f) NextBanner();
    }

    void NextBanner()
    {
        if (!banner || queue.Count == 0) { bannerClock = -1f; if (banner) banner.gameObject.SetActive(false); return; }
        var (t, source) = queue.Dequeue();
        if (bannerChip) bannerChip.color = t.TierColor;
        if (bannerLetter) bannerLetter.SetText(t.tier.ToString());
        if (bannerHeader) bannerHeader.SetText(source == TreasureSource.LevelReward ? "過關獎勵！抽到寶物" : "撿到寶物！");
        if (bannerName) bannerName.SetText(t.displayName);
        if (bannerDescription) bannerDescription.SetText(t.description);
        banner.gameObject.SetActive(true);
        bannerClock = 0f;
    }

    void Update()
    {
        if (bannerClock < 0f || !banner) return;
        bannerClock += Time.deltaTime;
        float fadeIn = Mathf.Clamp01(bannerClock / .25f);
        float fadeOut = Mathf.Clamp01((bannerTime - bannerClock) / .5f);
        banner.alpha = Mathf.Min(fadeIn, fadeOut);
        if (bannerClock >= bannerTime) NextBanner();
    }
}
