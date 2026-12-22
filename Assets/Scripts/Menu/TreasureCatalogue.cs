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
    static readonly Color DashColor = UiKit.Fade(UiKit.Ink, 0.24f);
    readonly GameObject[] rows = new GameObject[PerPage];
    readonly TMP_Text[] names = new TMP_Text[PerPage], descriptions = new TMP_Text[PerPage], levels = new TMP_Text[PerPage];
    TreasureData[] entries;
    TMP_FontAsset font;
    internal TMP_FontAsset MenuFont => font;
    TMP_SpriteAsset emoji;
    TMP_Text count, pageNumber;
    Button previous, next;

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
        catalogue.Build(close);
        catalogue.AddMenuEntry(menuPage, open);
        root.gameObject.SetActive(false);
        return catalogue;
    }

    void Build(UnityAction close)
    {
        var database = TreasureDatabase.Load();
        entries = database ? database.treasures.Where(t => t).Distinct().OrderBy(t => t.level).ToArray() : Array.Empty<TreasureData>();
        font = TMP_FontAsset.CreateFontAsset(Resources.Load<Font>("DeliveryTC"), 54, 6,
            UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 2048, 2048);
        emoji = Resources.Load<TMP_SpriteAsset>("DeliveryEmoji");

        bool mobile = MobilePlatform.Active;
        float cardWidth = 1200f;
        float padX = 48f;
        float innerWidth = cardWidth - 2f * padX; // 1104
        float topPad = mobile ? 24f : 36f;
        float headerHeight = mobile ? 54f : 60f;
        float dashTopY = -(topPad + headerHeight + 10f);
        float rowsStartY = dashTopY - (mobile ? 16f : 20f);
        float rowHeight = 136f;
        float rowGap = mobile ? 10f : 12f;
        float dashBottomY = rowsStartY - PerPage * rowHeight - (PerPage - 1) * rowGap - (mobile ? 14f : 16f);
        float footerY = dashBottomY - (mobile ? 18f : 22f);
        float buttonHeight = mobile ? 124f : 64f;
        float bottomPad = mobile ? 28f : 36f;
        float cardHeight = -footerY + buttonHeight + bottomPad;

        var dim = gameObject.AddComponent<Image>();
        dim.color = UiKit.Scrim;

        // Shift up by half the torn-edge height so the slip reads visually centred.
        var card = Rect(transform, "Card", new Vector2(0f, UiKit.ZigzagHeight * 0.5f), new Vector2(cardWidth, cardHeight));
        Panel(card, UiKit.Paper, 6f, raycast: false);
        UiKit.TornEdge(card, UiKit.Paper);

        var title = Label(card, "Title", "道具一覽", new Vector2(padX, -topPad), new Vector2(560f, headerHeight), mobile ? 48 : 56, UiKit.Ink);
        title.alignment = TextAlignmentOptions.Left;
        count = Label(card, "Count", $"全部 {TotalCount} 種道具", new Vector2(cardWidth - padX - 500f, -topPad), new Vector2(500f, headerHeight), 24, UiKit.InkSoft);
        count.alignment = TextAlignmentOptions.Right;

        PlaceDash(card, "DashTop", padX, dashTopY, innerWidth);

        for (int i = 0; i < PerPage; i++)
        {
            var row = Rect(card, "TreasureRow", new Vector2(padX, rowsStartY - i * (rowHeight + rowGap)), new Vector2(innerWidth, rowHeight), true);
            Panel(row, UiKit.PaperShade, 10f, raycast: false);
            rows[i] = row.gameObject;

            var iconBox = Rect(row, "IconBox", new Vector2(20f, -(rowHeight - 76f) * 0.5f), new Vector2(76f, 76f), true);
            Panel(iconBox, UiKit.Asphalt, 8f, raycast: false);
            UiKit.Picture(iconBox, "Icon", UiKit.IconGift, UiKit.Yellow, Vector2.zero, new Vector2(44f, 44f));

            names[i] = Label(row, "Name", "", new Vector2(116f, -14f), new Vector2(780f, 38f), 30, UiKit.Ink);
            names[i].alignment = TextAlignmentOptions.Left;
            levels[i] = Label(row, "Level", "", new Vector2(innerWidth - 24f - 164f, -14f), new Vector2(164f, 38f), 24, UiKit.OrangeInk);
            levels[i].alignment = TextAlignmentOptions.Right;
            descriptions[i] = Label(row, "Effect", "", new Vector2(116f, -54f), new Vector2(innerWidth - 116f - 24f, 74f), 25, UiKit.InkSoft);
        }

        PlaceDash(card, "DashBottom", padX, dashBottomY, innerWidth);

        float backWidth = mobile ? 240f : 220f;
        float pagerWidth = mobile ? 200f : 180f;
        float pageTextWidth = 180f;
        float nextX = cardWidth - padX - pagerWidth;
        float pageX = nextX - pageTextWidth;
        float prevX = pageX - pagerWidth;

        BackButton = MakeButton(card, "返回", new Vector2(padX, footerY), new Vector2(backWidth, buttonHeight), close);
        previous = MakeButton(card, "上一頁", new Vector2(prevX, footerY), new Vector2(pagerWidth, buttonHeight), () => SetPage(Page - 1));
        pageNumber = Label(card, "Page", "", new Vector2(pageX, footerY), new Vector2(pageTextWidth, buttonHeight), 28, UiKit.Ink);
        pageNumber.alignment = TextAlignmentOptions.Center;
        next = MakeButton(card, "下一頁", new Vector2(nextX, footerY), new Vector2(pagerWidth, buttonHeight), () => SetPage(Page + 1));
        SetPage(0);
    }

    void AddMenuEntry(GameObject page, UnityAction open)
    {
        // Clone the existing neutral controls button, retaining its sizing, layout and MenuButtonFx wiring.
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

    static Image Panel(RectTransform rt, Color color, float radius, bool raycast = true)
    {
        var image = rt.gameObject.AddComponent<Image>();
        UiKit.Slice(image, radius);
        image.color = color;
        image.raycastTarget = raycast;
        return image;
    }

    static void PlaceDash(Transform parent, string name, float x, float y, float width)
    {
        var dash = UiKit.DashLine(parent, DashColor, name);
        var rt = dash.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(width, 4f);
    }

    Button MakeButton(Transform parent, string text, Vector2 position, Vector2 size, UnityAction action)
    {
        var rt = Rect(parent, text, position, size, true);
        var image = rt.gameObject.AddComponent<Image>();
        var button = rt.gameObject.AddComponent<Button>();
        button.onClick.AddListener(action);
        var label = Label(rt, "Label", text, Vector2.zero, size, MobilePlatform.Active ? 34 : 28, UiKit.Ink);
        label.alignment = TextAlignmentOptions.Center;
        UiKit.Dress(button, image, UiKit.ButtonLook.Secondary, new[] { label }, label.rectTransform);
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
