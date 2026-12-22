using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Focus look for every button (set up by UiKit.Dress): background and text colours fade, an outline appears and the
/// label slides right a little. A disabled button fades out. Uses unscaled time so it works while paused.
/// </summary>
[RequireComponent(typeof(Selectable))]
public class MenuButtonFx : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, ISelectHandler, IDeselectHandler
{
    [SerializeField] Graphic background;
    [SerializeField] TMP_Text[] labels;
    [SerializeField] RectTransform accent;      // optional bar on the left edge, scaled in x
    [SerializeField] Graphic outline;           // focus ring, faded in
    [SerializeField] RectTransform slide;       // moved right on hover (usually the label)
    [SerializeField] Color normalBackground = new(1f, 1f, 1f, 0.78f);
    [SerializeField] Color hoverBackground = new(0.12f, 0.23f, 0.17f, 1f);
    [SerializeField] Color pressedBackground = new(0.08f, 0.16f, 0.12f, 1f);
    [SerializeField] Color normalText = new(0.12f, 0.23f, 0.17f, 1f);
    [SerializeField] Color hoverText = Color.white;
    [SerializeField] float slideDistance = 10f;
    [SerializeField] float fadeSpeed = 14f;
    const float DisabledAlpha = .38f;

    Selectable selectable;
    bool hovered, selected, pressed;
    float t;            // 0 = normal, 1 = hover
    Vector2 slideHome;

    void Awake()
    {
        selectable = GetComponent<Selectable>();
        if (slide != null) slideHome = slide.anchoredPosition;
        Apply(0f);
    }

    void OnDisable()
    {
        hovered = selected = pressed = false;
        t = 0f;
        Apply(0f);
    }

    void Update()
    {
        bool on = (hovered || selected) && selectable.IsInteractable();
        t = Mathf.MoveTowards(t, on ? 1f : 0f, fadeSpeed * Time.unscaledDeltaTime);
        Apply(t);
    }

    void Apply(float k)
    {
        float e = k * k * (3f - 2f * k);
        float alpha = selectable != null && !selectable.IsInteractable() ? DisabledAlpha : 1f;
        if (background != null)
            background.color = Faded(pressed ? pressedBackground : Color.Lerp(normalBackground, hoverBackground, e), alpha);
        if (labels != null)
            foreach (var label in labels)
                if (label != null) label.color = Faded(Color.Lerp(normalText, hoverText, e), alpha);
        if (outline != null) outline.canvasRenderer.SetAlpha(e);
        if (accent != null) accent.localScale = new Vector3(e, 1f, 1f);
        if (slide != null) slide.anchoredPosition = slideHome + new Vector2(slideDistance * e, 0f);
    }

    static Color Faded(Color c, float alpha) { c.a *= alpha; return c; }

    /// <summary>Used by UiKit.Dress, at runtime and in editor builders.</summary>
    public void Style(Graphic background, TMP_Text[] labels, Graphic outline, RectTransform slide,
        Color normalBackground, Color hoverBackground, Color normalText, Color hoverText)
    {
        this.outline = outline;
        this.hoverBackground = hoverBackground;
        this.hoverText = hoverText;
        pressedBackground = Color.Lerp(hoverBackground, Color.black, .18f);
        pressedBackground.a = hoverBackground.a;
        Configure(background, labels, null, slide, normalBackground, normalText);
    }

    /// <summary>For a button built at runtime (the delivery screens); the menus' buttons are set up by MainMenuBuilder.
    /// Hover / pressed colours keep their defaults: the menus' deep green with white text.</summary>
    public void Configure(Graphic background, TMP_Text[] labels, RectTransform accent, RectTransform slide,
        Color normalBackground, Color normalText)
    {
        this.background = background;
        this.labels = labels;
        this.accent = accent;
        this.slide = slide;
        this.normalBackground = normalBackground;
        this.normalText = normalText;
        if (slide != null) slideHome = slide.anchoredPosition;
        Apply(t);
    }

    public void OnPointerEnter(PointerEventData _) => hovered = true;
    public void OnPointerExit(PointerEventData _) { hovered = false; pressed = false; }
    public void OnPointerDown(PointerEventData _) => pressed = true;
    public void OnPointerUp(PointerEventData _) => pressed = false;
    public void OnSelect(BaseEventData _) => selected = true;
    public void OnDeselect(BaseEventData _) => selected = false;
}
