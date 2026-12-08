using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>Single auto-forward obstacle course. Only reaching the far end unlocks the actual pickup button.</summary>
public class PickupInteraction : MonoBehaviour
{
    public DeliveryLevel level;
    public static bool IsOpen {get;private set;}
    static int closedFrame=-1;
    public static bool BlocksInput=>IsOpen||closedFrame==Time.frameCount;
    public PickupChallenge Challenge {get;private set;}
    public float ServiceSeconds {get;private set;}
    public int TotalMistakes {get;private set;}
    public RectTransform GameArea {get;private set;}
    GameObject overlay;RectTransform runner;RectTransform[] balls;Image runnerImage;TMP_Text status,clock,runnerText;
    Button confirm,start;float savedScale;bool savedAudio,finished;PickupRunnerState shownState;
    readonly Color teal=new(.06f,.28f,.36f),cream=new(.96f,.96f,.91f),red=new(.88f,.24f,.25f);
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset(){IsOpen=false;closedFrame=-1;}
    RectTransform Box(Transform parent,string name,Vector2 p,Vector2 size,Color color)
    {
        var go=new GameObject(name,typeof(RectTransform),typeof(Image));go.transform.SetParent(parent,false);var rt=(RectTransform)go.transform;
        rt.anchorMin=rt.anchorMax=new Vector2(0,1);rt.pivot=new Vector2(0,1);rt.anchoredPosition=p;rt.sizeDelta=size;
        var image=go.GetComponent<Image>();image.color=color;image.raycastTarget=false;return rt;
    }
    TMP_Text Text(Transform parent,string name,string words,float size,Vector2 p,Vector2 bounds,Color color)
    {
        var go=new GameObject(name,typeof(RectTransform),typeof(TextMeshProUGUI));go.transform.SetParent(parent,false);var text=go.GetComponent<TextMeshProUGUI>();
        text.font=level.config.font;text.fontSize=size;text.text=words;text.color=color;text.raycastTarget=false;text.textWrappingMode=TextWrappingModes.Normal;
        var rt=text.rectTransform;rt.anchorMin=rt.anchorMax=new Vector2(0,1);rt.pivot=new Vector2(0,1);rt.anchoredPosition=p;rt.sizeDelta=bounds;return text;
    }
    Button Button(Transform parent,string name,string words,Vector2 p,Vector2 size,UnityEngine.Events.UnityAction action)
    {
        var rt=Box(parent,name,p,size,teal);var image=rt.GetComponent<Image>();image.raycastTarget=true;var button=rt.gameObject.AddComponent<Button>();button.targetGraphic=image;button.navigation=new Navigation{mode=Navigation.Mode.None};button.onClick.AddListener(action);
        var label=Text(rt,"Label",words,32,new Vector2(7,-5),size-new Vector2(14,10),Color.white);label.alignment=TextAlignmentOptions.Center;return button;
    }
    void Start(){Build();}
    void Build()
    {
        var go=new GameObject("PickupRunnerUI",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));go.transform.SetParent(transform,false);
        var canvas=go.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=130;
        var scaler=go.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=0;
        var shade=Box(go.transform,"CounterOverlay",Vector2.zero,Vector2.zero,new Color(.01f,.04f,.06f,.84f));shade.anchorMin=Vector2.zero;shade.anchorMax=Vector2.one;shade.offsetMin=shade.offsetMax=Vector2.zero;shade.GetComponent<Image>().raycastTarget=true;overlay=shade.gameObject;
        var panel=Box(shade,"CounterPanel",Vector2.zero,new Vector2(1490,950),cream);panel.anchorMin=panel.anchorMax=new Vector2(.5f,.5f);panel.pivot=new Vector2(.5f,.5f);
        var header=Box(panel,"Header",Vector2.zero,new Vector2(1490,88),teal);
        Text(header,"Title",level.Target.displayName+"  /  我只想領個餐",42,new Vector2(30,-16),new Vector2(1150,62),Color.white);
        Button(header,"Leave","離開 [ESC]",new Vector2(1230,-17),new Vector2(230,56),Cancel);
        Text(panel,"Dialogue","老闆：先讓領餐按鈕活著抵達最右邊，我就給你餐！",36,new Vector2(60,-113),new Vector2(1370,55),teal);
        Text(panel,"Instructions","按鈕自動往右。W / S、↑ / ↓ 控制上下。\n避開牆壁與紅球；碰撞或碰到上下邊界就重來。",32,new Vector2(60,-180),new Vector2(1370,88),teal);
        GameArea=Box(panel,"RunnerArena",new Vector2(60,-290),new Vector2(PickupChallenge.Width,PickupChallenge.Height),new Color(.87f,.92f,.93f));
        Box(GameArea,"TopBoundary",Vector2.zero,new Vector2(PickupChallenge.Width,5),teal);Box(GameArea,"BottomBoundary",new Vector2(0,-425),new Vector2(PickupChallenge.Width,5),teal);
        Box(GameArea,"FinishZone",new Vector2(1240,-5),new Vector2(125,420),new Color(.63f,.84f,.67f));
        Text(GameArea,"FinishLabel","終\n點",36,new Vector2(1310,-145),new Vector2(55,130),teal);
        int index=0;foreach(var wall in PickupChallenge.Walls){
            var rt=Box(GameArea,"Obstacle_"+index++,new Vector2(wall.x,-wall.y),wall.size,teal);
            // Contrasting teeth make the contact edges readable at a glance.
            float edge=wall.y==0?wall.height-7:0;Box(rt,"DangerEdge",new Vector2(0,-edge),new Vector2(wall.width,7),new Color(1,.67f,.25f));
        }
        balls=new RectTransform[PickupChallenge.Balls.Length];
        for(int i=0;i<balls.Length;i++){float radius=PickupChallenge.Balls[i].y;balls[i]=Box(GameArea,"MovingBall_"+i,Vector2.zero,Vector2.one*radius*2,red);balls[i].GetComponent<Image>().sprite=level.config.markerSprite;balls[i].pivot=Vector2.one*.5f;}
        confirm=Button(GameArea,"ConfirmPickup","確認領餐",Vector2.zero,new Vector2(PickupChallenge.HalfWidth*2,PickupChallenge.HalfHeight*2),Confirm);
        runner=(RectTransform)confirm.transform;runner.pivot=Vector2.one*.5f;runnerImage=runner.GetComponent<Image>();runnerText=runner.GetComponentInChildren<TMP_Text>();
        runnerText.rectTransform.anchorMin=Vector2.zero;runnerText.rectTransform.anchorMax=Vector2.one;runnerText.rectTransform.offsetMin=new Vector2(4,0);runnerText.rectTransform.offsetMax=new Vector2(-4,0);runnerText.textWrappingMode=TextWrappingModes.NoWrap;confirm.transition=Selectable.Transition.None;
        var outline=runner.gameObject.AddComponent<Outline>();outline.effectColor=teal;outline.effectDistance=new Vector2(3,-3);
        start=Button(GameArea,"StartRun","開始闖關 [Enter]",new Vector2(420,-165),new Vector2(410,90),StartRun);
        status=Text(panel,"Status","",34,new Vector2(60,-745),new Vector2(1370,60),teal);
        clock=Text(panel,"ServiceClock","",28,new Vector2(60,-825),new Vector2(1370,88),teal);overlay.SetActive(false);
    }
    public void Begin()
    {
        if(IsOpen||DeliveryLevel.IsResult||PauseMenu.IsPaused||!level.Traversal.NearCounter)return;if(!overlay)Build();
        Challenge=new PickupChallenge();finished=false;savedScale=Time.timeScale;savedAudio=AudioListener.pause;IsOpen=true;
        Time.timeScale=0;AudioListener.pause=true;CursorLock.Set(false);overlay.SetActive(true);start.gameObject.SetActive(true);shownState=(PickupRunnerState)(-1);Draw();MenuInput.SelectFirst(start);
    }
    public void StartRun(){if(!IsOpen)return;Challenge.Start();start.gameObject.SetActive(false);if(EventSystem.current)EventSystem.current.SetSelectedGameObject(null);}
    void Update()
    {
        if(!IsOpen)return;ServiceSeconds+=Time.unscaledDeltaTime;
        float vertical=0;var kb=Keyboard.current;
        if(kb!=null){if(kb.wKey.isPressed||kb.upArrowKey.isPressed)vertical-=1;if(kb.sKey.isPressed||kb.downArrowKey.isPressed)vertical+=1;}
        if(Gamepad.current!=null)vertical-=Gamepad.current.leftStick.y.ReadValue();
        Challenge.Step(Time.unscaledDeltaTime,vertical);Draw();
        if(kb?.enterKey.wasPressedThisFrame==true||Gamepad.current?.buttonSouth.wasPressedThisFrame==true){if(Challenge.State==PickupRunnerState.Ready)StartRun();else Confirm();}
        if(kb?.escapeKey.wasPressedThisFrame==true||Gamepad.current?.buttonEast.wasPressedThisFrame==true)Cancel();
    }
    void Draw()
    {
        runner.anchoredPosition=new Vector2(Challenge.X,-Challenge.Y);
        for(int i=0;i<balls.Length;i++){var p=Challenge.BallPosition(i);balls[i].anchoredPosition=new Vector2(p.x,-p.y);}
        bool goal=Challenge.State==PickupRunnerState.Goal;confirm.interactable=goal;runnerImage.color=Challenge.State==PickupRunnerState.Dead?red:goal?new Color(.15f,.55f,.28f):Color.white;
        runner.sizeDelta=goal?new Vector2(210,64):new Vector2(PickupChallenge.HalfWidth*2,PickupChallenge.HalfHeight*2);
        if(goal)runner.anchoredPosition=new Vector2(PickupChallenge.Width-115,-Mathf.Clamp(Challenge.Y,36,PickupChallenge.Height-36));
        runnerText.fontSize=goal?32:24;runnerText.color=goal?Color.white:teal;runnerText.text=goal?"確認領餐":"領餐";
        if(shownState!=Challenge.State){shownState=Challenge.State;if(goal)MenuInput.SelectFirst(confirm);}
        status.text=Challenge.State==PickupRunnerState.Ready?"準備好了再開始；沒有抵達終點不能確認。":Challenge.State==PickupRunnerState.Dead?Challenge.DeathReason+"！回到起點重來……":goal?"成功抵達！點擊按鈕或按 Enter 確認領餐。":"保持移動！進度 "+Mathf.RoundToInt((Challenge.X-64)/(PickupChallenge.Width-129)*100)+"%   死亡 "+Challenge.Mistakes+" 次";
        clock.text="領餐耗時 "+ServiceSeconds.ToString("0.0")+" 秒　　路上倒數與車流暫停\n死亡會重置本次闖關進度";
    }
    public void Confirm(){if(!IsOpen||finished||!Challenge.Confirm())return;finished=true;TotalMistakes+=Challenge.Mistakes;Close();level.Traversal.ReceiveFood();}
    public void Cancel(){if(!IsOpen)return;TotalMistakes+=Challenge?.Mistakes??0;Close();level.Announce("已離開櫃檯；再次交談會從起點開始");}
    void Close(){overlay.SetActive(false);IsOpen=false;closedFrame=Time.frameCount;Time.timeScale=savedScale;AudioListener.pause=savedAudio;CursorLock.Set(true);if(EventSystem.current)EventSystem.current.SetSelectedGameObject(null);}
    void OnDestroy(){if(IsOpen){Time.timeScale=savedScale;AudioListener.pause=savedAudio;}IsOpen=false;}
}
