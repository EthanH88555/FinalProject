using static DeliveryStoryView;

public sealed partial class DeliveryStory
{
    partial void PresentEnding()
    {
        OpenActor(true);
        view.Say("MenuRestored",new Line[]
        {
            new(BossSpeaker,"明明路線、速度、距離……都算過了"),
            new("主角","你沒有算到，路上還有別人"),
            new(BossSpeaker,"……好，我讓黃金豬排回歸跟把價格調降"),
            new("a咖菜單更新","<color=#FFC059>120元黃金炸豬排，回歸</color>\n價格調降"),
            new("主角","所以我這單，可以按完成了嗎？"),
            new(BossSpeaker,"可以。")
        }, () => { CloseActor(); ShowNextOrder(); }, "完成訂單");
    }

    void ShowNextOrder()
    {
        view.Say("OneMoreOrder",new Line[]
        {
            new("外送完成","餐點成功送達資工館。"),
            new("新訂單","訂單備註：不要香菜，謝謝。"),
            new("主角","……再送一單就休息。")
        }, () => view.ChapterCard("Credits",new Line("中正交通地獄","製作　期末專案小組"),run.EndBoss));
    }
}
