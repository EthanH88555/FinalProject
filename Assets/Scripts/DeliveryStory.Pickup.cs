using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static DeliveryStoryView;

public sealed partial class DeliveryStory
{
    static readonly float[] Gates = { 200, 420, 640, 860 };
    static readonly float[] Gaps = { 63, -61, 54, -50 };
    const float CourseHalfHeight = 124, GapHalfHeight = 45, CursorRadius = 11;
    const float FinishX = 1050;
    bool hasFood;
    internal bool HasFood => hasFood;
    RectTransform pickupPanel, course, token;
    TMP_Text pickupStatus, walkHint;
    Image walkHintBacking;
    Button pickupConfirm;
    TMP_Text[] ballLabels;
    string lastWalkHint;
    float tokenX, tokenY, attemptTime;
    int failedAttempts;
    int pickupActionFrame;

    void BeginPickup()
    {
        hasFood = false;
        failedAttempts = 0;
        beatStage = beatIndex = 0;
        OpenCafe();
        BeginCafeStop();
        run.SetStoryPhase(DeliveryPhase.PickupRide);
    }

    void UpdatePickup()
    {
        UpdateCafeClerk();
        if (run.Phase == DeliveryPhase.PickupRide) UpdateCafeStop();
        else if (run.Phase == DeliveryPhase.PickupWalk) Walk();
        else if (run.Phase == DeliveryPhase.PickupGame && tokenX < FinishX)
        {
            float dt = Mathf.Min(.05f,Time.unscaledDeltaTime);
            var k = Keyboard.current;
            float input = 0;
            if (k?.wKey.isPressed == true || k?.upArrowKey.isPressed == true) input++;
            if (k?.sKey.isPressed == true || k?.downArrowKey.isPressed == true) input--;
            if (Gamepad.current != null && Mathf.Abs(Gamepad.current.leftStick.y.ReadValue()) > .15f)
                input = Gamepad.current.leftStick.y.ReadValue();
            if (MobileInput.Mode == MobileControlMode.Pickup && MobileInput.Move.y != 0)
                input = MobileInput.Move.y;
            StepPickup(dt,input);
        }
    }

    void ShowPickupHint(string message)
    {
        bool mobile = MobilePlatform.Active;
        float maxWidth = mobile ? 740f : 980f;
        float height = mobile ? 68f : 58f;
        if (!walkHint)
        {
            float y = mobile ? 224f : 74f;
            walkHintBacking = view.Block(view.Root, "取餐指示底板", new(.5f, 0), new(0, y), new(320f, height), UiKit.AsphaltPanel);
            UiKit.Slice(walkHintBacking, 14f);
            walkHint = view.Label(view.Root, "取餐指示", new(.5f, 0), new(0, y), new(280f, height - 8f), mobile ? 24 : 25, UiKit.OnDark);
            walkHint.alignment = TextAlignmentOptions.Center;
            // Keep the hint behind dialogue and chapter cards.
            var sub = view.Root.Find("騎乘字幕底板");
            if (sub)
            {
                int after = sub.GetSiblingIndex() + 1;
                walkHintBacking.transform.SetSiblingIndex(after);
                walkHint.transform.SetSiblingIndex(after + 1);
            }
        }
        if (lastWalkHint != message)
        {
            lastWalkHint = message;
            walkHint.text = message;
            float width = Mathf.Clamp(walkHint.GetPreferredValues(message).x + 56f, 200f, maxWidth);
            walkHintBacking.rectTransform.sizeDelta = new Vector2(width, height);
            walkHint.rectTransform.sizeDelta = new Vector2(width - 40f, height - 8f);
        }
        if (!walkHintBacking.gameObject.activeSelf) walkHintBacking.gameObject.SetActive(true);
        if (!walkHint.gameObject.activeSelf) walkHint.gameObject.SetActive(true);
    }

    void HidePickupHint()
    {
        if (walkHintBacking && walkHintBacking.gameObject.activeSelf) walkHintBacking.gameObject.SetActive(false);
        if (walkHint && walkHint.gameObject.activeSelf) walkHint.gameObject.SetActive(false);
    }


    void CounterDialogue()
    {
        clerkGreeting = .62f;
        HidePickupHint();
        run.SetStoryPhase(DeliveryPhase.Story);
        view.Say("Counter",new Line[]
        {
            new("店員","外送的嗎？香煎豬排那份？"),
            new("主角","對，送資工館"),
            new("店員","喔，那位客人很在意時間，你最好快一點"),
            new("主角","有多在意？"),
            new("店員","你等一下就知道了"),
            new("店員","餐好了，確認一下就能拿喔"),
            new("主角","你們的確認一下是不是有點複雜？")
        }, OpenPickupCourse, StartActionLabel);
    }

    void OpenPickupCourse()
    {
        run.SetStoryPhase(DeliveryPhase.PickupGame);
        bool mobile = MobilePlatform.Active;
        var panelBg = view.Block(view.Root, "取餐挑戰", Center, mobile ? new Vector2(100, 0) : Vector2.zero,
            new(1220, mobile ? 584 : 560), UiKit.AsphaltPanel);
        UiKit.Slice(panelBg, 14f);
        pickupPanel = panelBg.rectTransform;
        if (mobile) pickupPanel.localScale = Vector3.one * .78f;

        var title = view.Label(pickupPanel, "標題", Center, new(0, mobile ? 236 : 224), new(1080, 56), 42, UiKit.Yellow);
        title.text = "確認取餐";
        pickupStatus = view.Label(pickupPanel, "操作", Center, new(0, mobile ? 174 : 162), new(1080, 48), 26, UiKit.OnDark);

        var courseBg = view.Block(pickupPanel, "餐點通道", Center, new(0, mobile ? 4 : -12), new(1080, 252), UiKit.AsphaltRaised);
        UiKit.Slice(courseBg, 8f);
        course = courseBg.rectTransform;
        var lane = UiKit.Picture(course, "LaneDash", UiKit.Dash, UiKit.Fade(UiKit.OnDark, .22f), Vector2.zero, new Vector2(1040, 4));
        lane.type = Image.Type.Tiled;
        view.Block(course, "FinishLine", Center, new(FinishX - 540, 0), new(4, 236), UiKit.Fade(UiKit.Yellow, .55f));

        for (int i = 0; i < Gates.Length; i++)
        {
            float top = CourseHalfHeight - (Gaps[i] + GapHalfHeight);
            float bottom = Gaps[i] - GapHalfHeight + CourseHalfHeight;
            AddHazardGate(course, "上障礙", new(Gates[i] - 540, CourseHalfHeight - top / 2), new(26, top));
            AddHazardGate(course, "下障礙", new(Gates[i] - 540, -CourseHalfHeight + bottom / 2), new(26, bottom));
        }
        ballLabels = new TMP_Text[3];
        for (int i = 0; i < ballLabels.Length; i++)
        {
            var ball = view.Label(course, "移動球", Center, Vector2.zero, new(40, 40), 36, UiKit.RedOnDark);
            ball.text = "●";
            ball.alignment = TextAlignmentOptions.Center;
            ballLabels[i] = ball;
        }
        var tokenImage = view.Block(course, "餐點", Center, Vector2.zero, new(26, 26), UiKit.Orange);
        tokenImage.sprite = UiKit.IconMeal;
        token = tokenImage.rectTransform;
        pickupConfirm = view.MakeButton(pickupPanel, "領取餐點", new(405, -208), new(270, 62), ConfirmPickup,
            secondary: false, onDark: true);
        ResetPickupAttempt();
    }

    void AddHazardGate(Transform parent, string name, Vector2 pos, Vector2 size)
    {
        var gate = view.Block(parent, name, Center, pos, size, UiKit.Ink);
        var stripe = UiKit.Picture(gate.transform, "Hazard", UiKit.Hazard, UiKit.Yellow, Vector2.zero, Vector2.zero);
        stripe.type = Image.Type.Tiled;
        stripe.rectTransform.anchorMin = Vector2.zero;
        stripe.rectTransform.anchorMax = Vector2.one;
    }

    void ResetPickupAttempt()
    {
        tokenX = 28;
        tokenY = attemptTime = 0;
        pickupStatus.text = failedAttempts == 0 ? MobileControlHints.Pick("W / S 或搖桿調整高度，避開障礙和球，前往右側。", "上下推動搖桿調整高度，避開障礙和球，前往右側。") : MobileControlHints.Pick("碰到了！重新開始。  W / S 或搖桿調整高度", "碰到了！重新開始。  上下推動搖桿調整高度");
        pickupConfirm.interactable = false;
    }

    void StepPickup(float dt, float input)
    {
        attemptTime += dt;
        tokenX = Mathf.Min(FinishX, tokenX + 142 * dt);
        tokenY = Mathf.Clamp(tokenY + input*236*dt,-CourseHalfHeight+CursorRadius,CourseHalfHeight-CursorRadius);
        token.anchoredPosition = new Vector2(tokenX-540,tokenY);
        bool hit = false;
        for (int i = 0; i < Gates.Length; i++)
            hit |= Mathf.Abs(tokenX-Gates[i]) < 13+CursorRadius && Mathf.Abs(tokenY-Gaps[i]) > GapHalfHeight-CursorRadius;
        for (int i = 0; i < 3; i++)
        {
            float x = 305 + 220 * i;
            float y = Mathf.Sin(attemptTime * (1.8f+i*.19f)+i*1.6f)*94;
            ballLabels[i].rectTransform.anchoredPosition = new Vector2(x-540,y);
            hit |= (new Vector2(x-tokenX,y-tokenY)).sqrMagnitude < 29*29;
        }
        if (hit) { failedAttempts++; ResetPickupAttempt(); return; }
        if (tokenX >= FinishX)
        {
            pickupStatus.text = "已抵達最右側，按下領取餐點。";
            pickupConfirm.interactable = true;
            MenuInput.SelectFirst(pickupConfirm);
        }
    }

    void ConfirmPickup()
    {
        if (tokenX < FinishX || run.Phase != DeliveryPhase.PickupGame) return;
        Destroy(pickupPanel.gameObject);
        pickupPanel = null;
        hasFood = true;
        clerkGreeting = .62f;
        run.SetStoryPhase(DeliveryPhase.Story);
        view.Say("PickedUp",new Line[] {new("店員","拿好，小心不要翻喔"),new("主角","0.0")}, () =>
        {
            pickupActionFrame = Time.frameCount;
            ShowPickupHint(MobileControlHints.Pick("餐點已取，回到機車旁按 E / A 上車", "餐點已取，回到機車旁點選上車"));
            run.SetStoryPhase(DeliveryPhase.PickupWalk);
        }, StartActionLabel);
    }

    void StopPickup()
    {
        StopParking();
        if (pickupPanel) { pickupPanel.gameObject.SetActive(false); Destroy(pickupPanel.gameObject); }
        if (walkHintBacking) { walkHintBacking.gameObject.SetActive(false); Destroy(walkHintBacking.gameObject); }
        if (walkHint) { walkHint.gameObject.SetActive(false); Destroy(walkHint.gameObject); }
        walkHintBacking = null;
        walkHint = null;
        lastWalkHint = null;
    }
}
