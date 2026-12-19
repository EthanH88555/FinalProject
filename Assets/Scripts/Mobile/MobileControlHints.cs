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
            column.sizeDelta = new Vector2(750, -32);
            column.anchoredPosition = new Vector2(-42, 0);
        }
        foreach (var button in canvas.GetComponentsInChildren<Button>(true))
        {
            if (!button.TryGetComponent<LayoutElement>(out var layout) || layout.minHeight < 60) continue;
            layout.preferredHeight = layout.minHeight = 124;
            var caption = button.GetComponentInChildren<TMP_Text>(true);
            if (caption) caption.fontSize = 35;
        }
        void Set(TMP_Text label, string content)
        {
            label.font = font;
            label.text = content;
            label.fontSize = 30;
        }
        foreach (Transform row in controls.transform)
        {
            if (row.name == "Head")
            {
                Set(row.Find("Keys").GetComponent<TMP_Text>(), "觸控操作");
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
            key.GetComponent<LayoutElement>().preferredWidth = 385;
            var chip = (RectTransform)key.GetChild(0);
            chip.sizeDelta = new Vector2(380,chip.sizeDelta.y);
            Set(key.GetComponentInChildren<TMP_Text>(true), hint);
        }
        var full = settings.transform.Find("全螢幕");
        if (full) full.gameObject.SetActive(false);
        foreach (var text in settings.GetComponentsInChildren<TMP_Text>(true))
        {
            if (text.text == "滑鼠靈敏度") Set(text,"轉頭靈敏度");
            if (text.name == "Note") Set(text,"設定會自動儲存。");
        }
    }
}
