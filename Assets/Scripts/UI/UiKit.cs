using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The one look shared by every screen (docs/ai-reference/ui-design.md). Two materials:
///   asphalt = anything read while riding (HUD, prompts, subtitles): dark panel, white text, signal yellow figures;
///   paper   = anything read while stopped (menus, cards, dialogue, exam): a delivery slip with a torn edge.
/// Orange (the rider's jacket) marks the main action. Pictures are white and tinted by Image.color; they are baked into
/// Assets/Resources/UIKit by Tools → 介面 → 重新產生介面圖形 (UiKitBuilder), so scenes, prefabs and runtime UI share them.
/// </summary>
public static class UiKit
{
    // ───────── colours ─────────
    public static readonly Color Asphalt = Hex(0x17191C);
    public static readonly Color AsphaltPanel = Hex(0x17191C, .88f);   // HUD panels over the 3D view
    public static readonly Color AsphaltRaised = Hex(0x2B2F34);        // tracks, chips and buttons on asphalt
    public static readonly Color Paper = Hex(0xF5F6F2);
    public static readonly Color PaperShade = Hex(0xE3E6DF);           // rows, chips, secondary buttons on paper
    public static readonly Color Ink = Hex(0x17191C);                  // text on paper and on orange / yellow
    public static readonly Color InkSoft = Hex(0x565C61);              // secondary text on paper
    public static readonly Color OnDark = Hex(0xFFFFFF);
    public static readonly Color OnDarkSoft = Hex(0xB9BFC4);           // secondary text on asphalt
    public static readonly Color Orange = Hex(0xFF6B1A);               // main action; text on it is Ink, never white
    public static readonly Color OrangeHot = Hex(0xFF8A3D);
    public static readonly Color OrangeInk = Hex(0xB8430A);            // orange dark enough for text on paper
    public static readonly Color Yellow = Hex(0xFFC91F);               // figures, focus and highlights on asphalt
    public static readonly Color Red = Hex(0xD62839);                  // danger, wrong, fired
    public static readonly Color RedOnDark = Hex(0xFF5A5F);            // the same for text on asphalt
    public static readonly Color Green = Hex(0x1C8F55);                // correct, success
    public static readonly Color Scrim = Hex(0x0B0C0E, .72f);          // behind a card

    public const string OrangeInkTag = "#B8430A";                      // <color=...> on paper

    public static Color Hex(int rgb, float a = 1f) =>
        new(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);
    public static Color Fade(Color c, float a) => new(c.r, c.g, c.b, a);

    // ───────── pictures ─────────
    public static Sprite Panel => Get("Panel");          // rounded rectangle, nine-slice; set the radius with Slice()
    public static Sprite Outline => Get("Outline");      // the same shape, border only
    public static Sprite Disc => Get("Disc");
    public static Sprite Ring => Get("Ring");            // thin ring (dials)
    public static Sprite RingThick => Get("RingThick");  // countdown rings
    public static Sprite Zigzag => Get("Zigzag");        // torn edge, tiles in x, teeth point down
    public static Sprite Dash => Get("Dash");            // lane dashes 4 : 6, tiles in x
    public static Sprite Hazard => Get("Hazard");        // diagonal warning stripes, tiles in x and y
    public static Sprite IconMeal => Get("IconMeal");
    public static Sprite IconGift => Get("IconGift");
    public static Sprite IconPin => Get("IconPin");
    public static Sprite IconClock => Get("IconClock");
    public static Sprite IconShield => Get("IconShield");
    public static Sprite IconCheck => Get("IconCheck");
    public static Sprite IconCross => Get("IconCross");

    public const float SpriteRadius = 24f;   // corner radius drawn in Panel / Outline
    public const float ZigzagHeight = 14f;
    static readonly Dictionary<string, Sprite> cache = new();

    static Sprite Get(string name)
    {
        if (cache.TryGetValue(name, out var sprite) && sprite) return sprite;
        sprite = Resources.Load<Sprite>("UIKit/" + name);
        if (!sprite) Debug.LogError("找不到介面圖形 " + name + "：請執行 Tools → 介面 → 重新產生介面圖形。");
        cache[name] = sprite;
        return sprite;
    }

    // ───────── building blocks ─────────

    /// <summary>Rounded nine-slice with the given corner radius in canvas units.</summary>
    public static Image Slice(Image image, float radius = 14f, bool outline = false)
    {
        image.sprite = outline ? Outline : Panel;
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = SpriteRadius / Mathf.Max(1f, radius);
        return image;
    }

    /// <summary>A plain picture under parent, centred, no raycast, ignored by layout groups.</summary>
    public static Image Picture(Transform parent, string name, Sprite sprite, Color color, Vector2 position, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(LayoutElement)) { layer = 5 };
        go.transform.SetParent(parent, false);
        go.GetComponent<LayoutElement>().ignoreLayout = true;
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f);
        rt.anchoredPosition = position;
        rt.sizeDelta = size;
        var image = go.GetComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    /// <summary>Torn bottom edge for a paper card. Give the card itself a small corner radius (Slice(image, 6)).</summary>
    public static Image TornEdge(RectTransform card, Color color, float inset = 6f)
    {
        var edge = Picture(card, "TornEdge", Zigzag, color, Vector2.zero, Vector2.zero);
        edge.type = Image.Type.Tiled;
        var rt = edge.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(.5f, 1f);
        rt.sizeDelta = new Vector2(-2f * inset, ZigzagHeight);
        rt.anchoredPosition = new Vector2(0f, 1f);   // overlap the card by 1 so no seam shows
        return edge;
    }

    /// <summary>Dashed tear line, 4 high. It is a layout child: full width in a vertical layout, or place it by hand.</summary>
    public static Image DashLine(Transform parent, Color color, string name = "Dash")
    {
        var line = Picture(parent, name, Dash, color, Vector2.zero, new Vector2(100f, 4f));
        line.type = Image.Type.Tiled;
        var layout = line.GetComponent<LayoutElement>();
        layout.ignoreLayout = false;
        layout.minHeight = layout.preferredHeight = 4f;
        layout.flexibleWidth = 1f;
        return line;
    }

    // ───────── buttons ─────────
    public enum ButtonLook { Primary, Secondary }

    /// <summary>
    /// The only button style. Primary: orange with ink text. Secondary: shaded paper, or raised asphalt when onDark.
    /// Focus (mouse over, keyboard or gamepad selection) draws an outline and moves the label. Works at runtime and
    /// from editor builders (every value is serialized in MenuButtonFx).
    /// </summary>
    public static MenuButtonFx Dress(Button button, Image background, ButtonLook look, TMP_Text[] labels,
        RectTransform slide = null, bool onDark = false, float radius = 12f)
    {
        Slice(background, radius);
        background.raycastTarget = true;
        button.transition = Selectable.Transition.None;
        button.targetGraphic = background;
        var ring = Picture(background.transform, "Focus", null, onDark ? Yellow : Ink, Vector2.zero, Vector2.zero);
        Slice(ring, radius + 5f, outline: true);
        ring.rectTransform.anchorMin = Vector2.zero;
        ring.rectTransform.anchorMax = Vector2.one;
        ring.rectTransform.sizeDelta = new Vector2(12f, 12f);
        bool primary = look == ButtonLook.Primary;
        var fx = background.gameObject.AddComponent<MenuButtonFx>();
        fx.Style(background, labels, ring, slide,
            primary ? Orange : onDark ? AsphaltRaised : PaperShade,
            primary ? OrangeHot : onDark ? Yellow : Asphalt,
            primary ? Ink : onDark ? OnDark : Ink,
            primary ? Ink : onDark ? Ink : OnDark);
        return fx;
    }
}
