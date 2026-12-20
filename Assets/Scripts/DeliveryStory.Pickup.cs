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
    Button pickupConfirm;
    TMP_Text[] ballLabels;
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
        if (!walkHint)
        {
            walkHint = view.Label(view.Root,"取餐指示",new(.5f,0),new(0,MobilePlatform.Active ? 215 : 135),new(MobilePlatform.Active ? 900 : 1200,75),28,Paper);
            walkHint.alignment = TextAlignmentOptions.Center;
            walkHint.outlineWidth = .25f;
        }
        if (walkHint.text != message) walkHint.text = message;
        if (!walkHint.gameObject.activeSelf) walkHint.gameObject.SetActive(true);
    }

    void HidePickupHint()
    {
        if (walkHint && walkHint.gameObject.activeSelf) walkHint.gameObject.SetActive(false);
    }


    void CounterDialogue()
    {
        clerkGreeting = .62f;
        walkHint.gameObject.SetActive(false);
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
        pickupPanel = view.Block(view.Root,"取餐挑戰",Center,MobilePlatform.Active ? new Vector2(100,0) : Vector2.zero,new(1220,550),Ink).rectTransform;
        if (MobilePlatform.Active) pickupPanel.localScale = Vector3.one * .78f;
        var title = view.Label(pickupPanel,"標題",Center,new(0,220),new(1080,58),44,Gold);
        title.text = "確認取餐";
        pickupStatus = view.Label(pickupPanel,"操作",Center,new(0,151),new(1080,60),30,Paper);
        course = view.Block(pickupPanel,"餐點通道",Center,new(0,-12),new(1080,252),new Color(.16f,.25f,.22f)).rectTransform;
        for (int i = 0; i < Gates.Length; i++)
        {
            float top = CourseHalfHeight - (Gaps[i] + GapHalfHeight);
            float bottom = Gaps[i] - GapHalfHeight + CourseHalfHeight;
            view.Block(course,"上障礙",Center,new(Gates[i]-540,CourseHalfHeight-top/2),new(26,top),Accent);
            view.Block(course,"下障礙",Center,new(Gates[i]-540,-CourseHalfHeight+bottom/2),new(26,bottom),Accent);
        }
        ballLabels = new TMP_Text[3];
        for (int i = 0; i < ballLabels.Length; i++)
        {
            var ball = view.Label(course,"移動球",Center,Vector2.zero,new(40,40),36,Gold);
            ball.text = "●";
            ball.alignment = TextAlignmentOptions.Center;
            ballLabels[i] = ball;
        }
        token = view.Block(course,"餐點",Center,Vector2.zero,new(22,22),Paper).rectTransform;
        pickupConfirm = view.MakeButton(pickupPanel,"領取餐點",new(390,-203),new(270,64),ConfirmPickup);
        ResetPickupAttempt();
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
            walkHint.text = MobileControlHints.Pick("餐點已取，回到機車旁按 E / A 上車", "餐點已取，回到機車旁點選上車");
            walkHint.gameObject.SetActive(true);
            run.SetStoryPhase(DeliveryPhase.PickupWalk);
        }, StartActionLabel);
    }

    void StopPickup()
    {
        StopParking();
        if (pickupPanel) { pickupPanel.gameObject.SetActive(false); Destroy(pickupPanel.gameObject); }
        if (walkHint) { walkHint.gameObject.SetActive(false); Destroy(walkHint.gameObject); }
    }
}
