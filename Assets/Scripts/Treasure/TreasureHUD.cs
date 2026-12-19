using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Treasure UI: the treasures working right now in the top-left corner (with the seconds left or what is still
/// waiting to be used, and the delivery count) and a banner at the top when one is found. Part of Assets/Resources/TreasureSystem.prefab (made by Tools → 寶物 → 建立寶物資料與道具).
/// </summary>
public class TreasureHUD : MonoBehaviour
{
    [Header("List (top left)")]
    [SerializeField] GameObject listPanel;
    [SerializeField] RectTransform listRows;
    [SerializeField] GameObject rowTemplate;       // children: Chip (Image) / Letter (TMP), Name (TMP), Status (TMP)
    [SerializeField] TMP_Text summary;

    [Header("Banner")]
    [SerializeField] CanvasGroup banner;
    [SerializeField] Image bannerChip;
    [SerializeField] TMP_Text bannerLetter, bannerHeader, bannerName, bannerDescription;
    [SerializeField] float bannerTime = 5f;

    readonly List<GameObject> rows = new();
    readonly List<TMP_Text> statusTexts = new();
    readonly List<int> statusShown = new();      // what each status text shows now (to set it only when it changes)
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
            var st = r.transform.Find("Status");
            statusTexts.Add(st ? st.GetComponent<TMP_Text>() : null);
            statusShown.Add(int.MinValue);
        }
        for (int i = 0; i < rows.Count; i++)
        {
            bool on = i < owned.Count;
            rows[i].SetActive(on);
            statusShown[i] = int.MinValue;
            if (on) Fill(rows[i].transform, owned[i].Data);
        }
        UpdateStatus();
        if (listPanel) listPanel.SetActive(owned.Count > 0);
        RefreshSummary();
    }

    static string TierLabel(TreasureTier tier) => tier switch
    {
        TreasureTier.S => "S",
        TreasureTier.A => "A",
        TreasureTier.B => "B",
        TreasureTier.C => "C",
        _ => ""
    };

    static void Fill(Transform row, TreasureData t)
    {
        var chip = row.Find("Chip");
        if (chip && chip.TryGetComponent<Image>(out var img)) img.color = t.TierColor;
        var letter = row.Find("Chip/Letter");
        if (letter && letter.TryGetComponent<TMP_Text>(out var l)) l.SetText(TierLabel(t.tier));
        var name = row.Find("Name");
        if (name && name.TryGetComponent<TMP_Text>(out var n)) n.SetText(t.displayName);
    }

    void RefreshSummary()
    {
        if (summary) summary.SetText("外送 {0} 份", PlayerStats.Deliveries);
    }

    // seconds left, or what is still waiting to be used; text is only set when it changes (no garbage per frame)
    void UpdateStatus()
    {
        var owned = TreasureInventory.Owned;
        for (int i = 0; i < owned.Count && i < statusTexts.Count; i++)
        {
            var text = statusTexts[i];
            if (!text) continue;
            var o = owned[i];
            int code;   // what to show: >= 0 seconds, -1000-n bounce %, -1 shield, -2 waiting, -3000-n invincible seconds
            if (o.InvincibleLeft > 0f) code = -3000 - Mathf.CeilToInt(o.InvincibleLeft);
            else if (o.Timed) code = Mathf.CeilToInt(o.TimeLeft);
            else if (o.Shields > 0) code = -1;
            else if (o.BounceReady) code = -1000 - Mathf.RoundToInt(o.BounceChance * 100f);
            else code = -2;
            if (code == statusShown[i]) continue;
            statusShown[i] = code;
            if (code >= 0) text.SetText("{0} 秒", code);
            else if (code <= -3000) text.SetText("無敵 {0} 秒", -3000 - code);
            else if (code <= -1000) text.SetText("彈開 {0}%", -1000 - code);
            else if (code == -1) text.SetText("護盾");
            else text.SetText("待命");
        }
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
        if (bannerLetter) bannerLetter.SetText(TierLabel(t.tier));
        if (bannerHeader) bannerHeader.SetText(source == TreasureSource.LevelReward ? "過關獎勵！抽到寶物" : "撿到寶物！");
        if (bannerName) bannerName.SetText(t.displayName);
        if (bannerDescription) bannerDescription.SetText(t.description);
        banner.gameObject.SetActive(true);
        bannerClock = 0f;
    }

    void Update()
    {
        if (TreasureInventory.Owned.Count > 0) UpdateStatus();
        if (bannerClock < 0f || !banner) return;
        bannerClock += Time.deltaTime;
        float fadeIn = Mathf.Clamp01(bannerClock / .25f);
        float fadeOut = Mathf.Clamp01((bannerTime - bannerClock) / .5f);
        banner.alpha = Mathf.Min(fadeIn, fadeOut);
        if (bannerClock >= bannerTime) NextBanner();
    }
}
