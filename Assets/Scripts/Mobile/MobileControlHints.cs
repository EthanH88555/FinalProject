using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Keep generated menu assets intact. Both menu owners supply the same runtime font as the catalogue.
public static class MobileControlHints
{
    public static string Pick(string desktop, string touch) => MobilePlatform.Active ? touch : desktop;

    public static void Adapt(Canvas canvas, GameObject controls, GameObject settings, TMP_FontAsset font)
    {
        if (!MobilePlatform.Active) return;
        var scaler = canvas.GetComponent<CanvasScaler>();
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        scaler.referenceResolution = new Vector2(1400, 960);

        var column = canvas.transform.Find("Menu") as RectTransform;
        if (column)
        {
            column.sizeDelta = new Vector2(720, 0);
            column.anchoredPosition = new Vector2(-40, 0);
        }

        foreach (var button in canvas.GetComponentsInChildren<Button>(true))
        {
            if (!button.TryGetComponent<LayoutElement>(out var layout) || layout.minHeight < 60) continue;
            layout.preferredHeight = layout.minHeight = 124;
            if (layout.preferredWidth > 0 && layout.preferredWidth < 260)
                layout.preferredWidth = layout.minWidth = 260;
            var caption = button.GetComponentInChildren<TMP_Text>(true);
            if (caption) caption.fontSize = 35;
        }

        // Fit the title slip (lockup + 4 touch buttons + torn edge) inside 960 height.
        var mainPage = column ? column.Find("MainPage") : null;
        if (mainPage)
        {
            if (mainPage.TryGetComponent<VerticalLayoutGroup>(out var v))
            {
                v.padding = new RectOffset(36, 36, 40, 24);
                v.spacing = 12;
            }
            ShrinkLine(mainPage.Find("Title"), 76, 80);
            ShrinkLine(mainPage.Find("TitleBig"), 148, 146);
            ShrinkLine(mainPage.Find("Subtitle"), 18, 24);
        }

        // Fit the pause slip (title + 5 touch buttons + torn edge) inside 960 height.
        var body = canvas.transform.Find("Overlay/Card/Body");
        if (body && body.TryGetComponent<VerticalLayoutGroup>(out var bodyLayout))
            bodyLayout.padding = new RectOffset(40, 40, 28, 28);
        var pausePage = body ? body.Find("PausePage") : null;
        if (pausePage)
        {
            if (pausePage.TryGetComponent<VerticalLayoutGroup>(out var v)) v.spacing = 12;
            ShrinkLine(pausePage.Find("Title"), 48, 56);
            Hide(pausePage.Find("Space"));
        }

        void Set(TMP_Text label, string content, float size = 28)
        {
            label.font = font;
            label.text = content;
            label.fontSize = size;
        }

        foreach (Transform row in controls.transform)
        {
            if (row.name == "Head")
            {
                Set(row.Find("Keys").GetComponent<TMP_Text>(), "觸控操作", 24);
                row.Find("Pad").gameObject.SetActive(false);
                continue;
            }
            var action = row.Find("Action");
            if (!action || row.childCount < 3) continue;
            string hint = action.GetComponent<TMP_Text>().text switch
            {
                "油門" => "按住右側油門",
                "煞車／倒退" => "按住煞車，停車後倒退",
                "轉向" => "左右推動搖桿",
                "轉頭看" => "滑動畫面空白處",
                "視角回正" => "點選回正",
                "喇叭" => "點選喇叭",
                "暫停選單" => "點選右上角暫停",
                _ => null
            };
            if (hint == null) continue;
            row.GetChild(2).gameObject.SetActive(false);
            var key = row.GetChild(1);
            var keyLayout = key.GetComponent<LayoutElement>();
            keyLayout.minWidth = keyLayout.preferredWidth = 408;
            var chip = (RectTransform)key.GetChild(0);
            chip.sizeDelta = new Vector2(400, chip.sizeDelta.y);
            Set(key.GetComponentInChildren<TMP_Text>(true), hint, 26);
        }

        var full = settings.transform.Find("全螢幕");
        if (full) full.gameObject.SetActive(false);
        foreach (var text in settings.GetComponentsInChildren<TMP_Text>(true))
        {
            if (text.text == "滑鼠靈敏度") Set(text, "轉頭靈敏度", 28);
            if (text.name == "Note") Set(text, "設定會自動儲存。", 22);
        }
    }

    static void ShrinkLine(Transform t, float fontSize, float height)
    {
        if (!t) return;
        if (t.TryGetComponent<TMP_Text>(out var text)) text.fontSize = fontSize;
        if (t.TryGetComponent<LayoutElement>(out var le)) le.minHeight = le.preferredHeight = height;
    }

    static void Hide(Transform t)
    {
        if (t) t.gameObject.SetActive(false);
    }
}
