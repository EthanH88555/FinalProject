using UnityEngine;

/// <summary>
/// Round minimap in the top-right corner. The map is one top-down picture of the whole area, rendered ahead of time
/// (Tools → 小地圖 → 重新產生小地圖), so it costs almost nothing per frame. The map turns so the riding direction is
/// always up; the arrow in the middle is the player, the N on the ring points north.
/// </summary>
public class Minimap : MonoBehaviour
{
    [SerializeField] Transform target;           // the player's bike
    [SerializeField] RectTransform window;       // the round mask
    [SerializeField] RectTransform rotator;      // turns with the player's heading
    [SerializeField] RectTransform map;          // the baked picture
    [SerializeField] RectTransform north;        // "N" marker that runs around the ring

    [Header("World area covered by the picture (metres, +z = north)")]
    [SerializeField] Rect worldRect = new(-335f, -290f, 949.21875f, 1200f);   // MinimapBuilder writes the real one

    [Header("View")]
    [SerializeField] float viewDiameter = 180f;  // metres across the circle
    [SerializeField] float northInset = 2f;      // UI units from the ring towards the centre

    public RectTransform Window => window;
    DeliveryNavigation navigation;

    /// <summary>Where a world point shows in the circle (UI units from its centre, before the circle cuts it off).</summary>
    public Vector2 WorldToWindow(Vector3 world)
    {
        Transform focus = MapFocus;
        if (!focus || !window) return Vector2.zero;
        float uiPerMetre = window.rect.width / viewDiameter;
        Vector3 d = world - focus.position;
        return Quaternion.Euler(0f, 0f, focus.eulerAngles.y) * new Vector3(d.x * uiPerMetre, d.z * uiPerMetre, 0f);
    }

    void Awake()
    {
        // a screen overlay canvas does not need to ride along with the bike
        if (transform.parent != null) transform.SetParent(null, false);
        if (MobilePlatform.Active)
        {
            GetComponent<UnityEngine.UI.CanvasScaler>().screenMatchMode = UnityEngine.UI.CanvasScaler.ScreenMatchMode.Expand;
            foreach (RectTransform part in transform)
                part.anchoredPosition += Vector2.left * 196;
        }
        if (window) navigation = DeliveryNavigation.Create(this);
    }

    Transform MapFocus
    {
        get
        {
            var run = DeliveryRun.Instance;
            var walking = run ? run.WalkingView : null;
            return walking ? walking : target;
        }
    }

    void LateUpdate()
    {
        Transform focus = MapFocus;
        if (!focus || !window || !rotator || !map) return;

        float diameter = window.rect.width;
        float uiPerMetre = diameter / viewDiameter;
        map.sizeDelta = worldRect.size * uiPerMetre;

        // put the player's spot on the picture at the centre of the circle
        Vector3 p = focus.position;
        map.pivot = new Vector2((p.x - worldRect.xMin) / worldRect.width, (p.z - worldRect.yMin) / worldRect.height);
        map.anchoredPosition = Vector2.zero;

        float yaw = focus.eulerAngles.y;
        rotator.localRotation = Quaternion.Euler(0f, 0f, yaw);
        if (navigation) navigation.Refresh(p, focus.forward);

        if (north != null)
        {
            float r = diameter * 0.5f - northInset;
            float rad = yaw * Mathf.Deg2Rad;
            north.anchoredPosition = new Vector2(-Mathf.Sin(rad), Mathf.Cos(rad)) * r;
        }
    }
}
