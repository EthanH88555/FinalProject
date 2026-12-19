using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>Read-only catalogue shared by the generated title and pause menus.
/// Built at runtime so neither menu scene nor the pause prefab needs to be rewritten.</summary>
public sealed class TreasureCatalogue : MonoBehaviour
{
    const int PerPage = 4;
    static readonly Color Green = new Color32(30, 59, 42, 255);
    static readonly Color Paper = new Color32(248, 247, 240, 255);
    static readonly Color Muted = new Color32(94, 107, 99, 255);
    readonly GameObject[] rows = new GameObject[PerPage];
    readonly TMP_Text[] names = new TMP_Text[PerPage], descriptions = new TMP_Text[PerPage], levels = new TMP_Text[PerPage];
    TreasureData[] entries;
    TMP_FontAsset font;
    internal TMP_FontAsset MenuFont => font;
    TMP_SpriteAsset emoji;
    TMP_Text count, pageNumber;
    Button previous, next;
    Sprite rounded;

    public int TotalCount => entries.Length;
    public int PageCount => Mathf.Max(1, (TotalCount + PerPage - 1) / PerPage);
    public int Page { get; private set; }
    public Button BackButton { get; private set; }

    public static TreasureCatalogue Create(MonoBehaviour owner, GameObject menuPage, UnityAction open, UnityAction close)
    {
        var canvas = owner.GetComponentInParent<Canvas>();
        var root = Rect(canvas.transform, "TreasureCatalogue", Vector2.zero, Vector2.zero);
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        var catalogue = root.gameObject.AddComponent<TreasureCatalogue>();
        catalogue.Build(menuPage, close);
        catalogue.AddMenuEntry(menuPage, open);
        root.gameObject.SetActive(false);
        return catalogue;
    }

    void Build(GameObject menuPage, UnityAction close)
    {
        var database = TreasureDatabase.Load();
        entries = database ? database.treasures.Where(t => t).Distinct().OrderBy(t => t.level).ToArray() : Array.Empty<TreasureData>();
        font = TMP_FontAsset.CreateFontAsset(Resources.Load<Font>("DeliveryTC"), 54, 6,
            UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 2048, 2048);
        emoji = Resources.Load<TMP_SpriteAsset>("DeliveryEmoji");
        var template = menuPage.GetComponentInChildren<Button>(true);
        rounded = template ? template.GetComponent<Image>().sprite : null;

        var dim = gameObject.AddComponent<Image>();
        dim.color = new Color(0.03f, 0.07f, 0.05f, 0.88f);
        var card = Rect(transform, "Card", Vector2.zero, new Vector2(1200, MobilePlatform.Active ? 944 : 880));
        Panel(card, Paper);
        Label(card, "Title", "道具一覽", new Vector2(44, -24), new Vector2(800, 80), 48, Green);
        count = Label(card, "Count", $"全部 {TotalCount} 種道具", new Vector2(44, -103), new Vector2(1000, 45), 26, Muted);

        for (int i = 0; i < PerPage; i++)
        {
            var row = Rect(card, "TreasureRow", new Vector2(44, -155 - i * 154), new Vector2(1112, 148), true);
            Panel(row, Color.white);
            rows[i] = row.gameObject;
            levels[i] = Label(row, "Level", "", new Vector2(24, -16), new Vector2(130, 45), 26, Muted);
            names[i] = Label(row, "Name", "", new Vector2(162, -8), new Vector2(920, 52), 33, Green);
            descriptions[i] = Label(row, "Effect", "", new Vector2(162, -60), new Vector2(920, 84), 27, Green);
        }
        BackButton = MakeButton(card, "返回", new Vector2(44, -788), new Vector2(216, 60), close);
        previous = MakeButton(card, "上一頁", new Vector2(584, -788), new Vector2(176, 60), () => SetPage(Page - 1));
        pageNumber = Label(card, "Page", "", new Vector2(780, MobilePlatform.Active ? -826 : -794), new Vector2(160, 48), 28, Green);
        pageNumber.alignment = TextAlignmentOptions.Center;
        next = MakeButton(card, "下一頁", new Vector2(960, -788), new Vector2(196, 60), () => SetPage(Page + 1));
        SetPage(0);
    }

    void AddMenuEntry(GameObject page, UnityAction open)
    {
        // Clone the existing neutral controls button, retaining its sizing, layout and hover animation.
        var buttons = page.GetComponentsInChildren<Button>(true);
        var template = Array.Find(buttons, b => b.GetComponentInChildren<TMP_Text>(true)?.text == "操作說明");
        if (!template) template = buttons.FirstOrDefault();
        if (!template) return;
        var button = Instantiate(template, template.transform.parent);
        button.name = "TreasureCatalogueButton";
        button.transform.SetSiblingIndex(template.transform.GetSiblingIndex() + 1);
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(open);
        var label = button.GetComponentInChildren<TMP_Text>(true);
        label.font = font;
        label.text = "道具一覽";
    }

    public void Open()
    {
        SetPage(0);
        transform.SetAsLastSibling();
    }

    public void SetPage(int page)
    {
        Page = Mathf.Clamp(page, 0, PageCount - 1);
        for (int i = 0; i < PerPage; i++)
        {
            int index = Page * PerPage + i;
            rows[i].SetActive(index < TotalCount);
            if (index >= TotalCount) continue;
            var treasure = entries[index];
            rows[i].name = "Treasure-" + treasure.id;
            names[i].text = treasure.displayName;
            descriptions[i].text = treasure.description;
            levels[i].text = $"第 {treasure.level} 關";
        }
        pageNumber.text = $"{Page + 1} / {PageCount}";
        previous.interactable = Page > 0;
        next.interactable = Page < PageCount - 1;
        // Keep gamepad focus off the button that was just disabled at an end page.
        var system = UnityEngine.EventSystems.EventSystem.current;
        if (system && system.currentSelectedGameObject &&
            system.currentSelectedGameObject.TryGetComponent<Selectable>(out var selected) && !selected.IsInteractable())
            system.SetSelectedGameObject(BackButton.gameObject);
    }

    TMP_Text Label(Transform parent, string name, string text, Vector2 position, Vector2 size, float points, Color color)
    {
        var rt = Rect(parent, name, position, size, true);
        var label = rt.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = font;
        label.spriteAsset = emoji;
        label.fontSize = points;
        label.color = color;
        label.text = text;
        label.raycastTarget = false;
        label.alignment = TextAlignmentOptions.TopLeft;
        label.textWrappingMode = TextWrappingModes.Normal;
        label.overflowMode = TextOverflowModes.Overflow;
        return label;
    }

    Image Panel(RectTransform rt, Color color)
    {
        var image = rt.gameObject.AddComponent<Image>();
        image.color = color;
        image.sprite = rounded;
        if (rounded) image.type = Image.Type.Sliced;
        return image;
    }

    Button MakeButton(Transform parent, string text, Vector2 position, Vector2 size, UnityAction action)
    {
        if (MobilePlatform.Active) size.y = 124;
        var rt = Rect(parent, text, position, size, true);
        var image = Panel(rt, new Color32(221, 232, 224, 255));
        var button = rt.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        var colors = button.colors;
        colors.highlightedColor = new Color32(185, 205, 191, 255);
        colors.selectedColor = colors.highlightedColor;
        colors.disabledColor = new Color(1, 1, 1, .28f);
        button.colors = colors;
        button.onClick.AddListener(action);
        var label = Label(rt, "Label", text, Vector2.zero, size, 29, Green);
        label.alignment = TextAlignmentOptions.Center;
        return button;
    }

    static RectTransform Rect(Transform parent, string name, Vector2 position, Vector2 size, bool topLeft = false)
    {
        var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.gameObject.layer = parent.gameObject.layer;
        rt.anchorMin = rt.anchorMax = rt.pivot = topLeft ? new Vector2(0, 1) : new Vector2(.5f, .5f);
        rt.anchoredPosition = position;
        rt.sizeDelta = size;
        return rt;
    }

    void OnDestroy()
    {
        if (!font) return;
        foreach (var atlas in font.atlasTextures) if (atlas) Destroy(atlas);
        if (font.material) Destroy(font.material);
        Destroy(font);
    }
}
