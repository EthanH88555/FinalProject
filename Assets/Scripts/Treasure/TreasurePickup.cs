using UnityEngine;

/// <summary>
/// A treasure lying on the road: a spinning gift box in its tier's colour with a light beam, so it can be seen from far.
/// TreasureDrops places it and picks it up (no physics); the prefab is made by Tools → 寶物 → 建立寶物資料與道具.
/// </summary>
public class TreasurePickup : MonoBehaviour
{
    [SerializeField] Transform spinner;            // box + label, turns and bobs
    [SerializeField] Renderer body;                // box in the tier colour
    [SerializeField] Renderer beam;                // light column
    [SerializeField] Renderer ring;                // glow on the ground
    [SerializeField] TMPro.TMP_Text[] labels = new TMPro.TMP_Text[0];   // tier letter on the box sides
    [Tooltip("S, A, B, D")]
    [SerializeField] Material[] bodyByTier = new Material[4];
    [SerializeField] Material[] beamByTier = new Material[4];
    [SerializeField] Material[] ringByTier = new Material[4];
    [SerializeField] float spinSpeed = 90f, bobHeight = .15f, bobSpeed = 2f;

    public TreasureData Treasure { get; private set; }

    float phase;

    public void Show(TreasureData t, Vector3 groundPos)
    {
        Treasure = t;
        transform.position = groundPos;
        int i = Mathf.Clamp((int)t.tier, 0, 3);
        if (body && bodyByTier[i]) body.sharedMaterial = bodyByTier[i];
        if (beam && beamByTier[i]) beam.sharedMaterial = beamByTier[i];
        if (ring && ringByTier[i]) ring.sharedMaterial = ringByTier[i];
        foreach (var l in labels) if (l) l.SetText(t.tier.ToString());
        phase = Random.value * 6f;
        gameObject.SetActive(true);
    }

    public void Hide()
    {
        Treasure = null;
        gameObject.SetActive(false);
    }

    void Update()
    {
        if (!spinner) return;
        phase += Time.deltaTime;
        spinner.localRotation = Quaternion.Euler(0f, phase * spinSpeed, 0f);
        var p = spinner.localPosition;
        p.y = 1f + Mathf.Sin(phase * bobSpeed) * bobHeight;
        spinner.localPosition = p;
    }
}
