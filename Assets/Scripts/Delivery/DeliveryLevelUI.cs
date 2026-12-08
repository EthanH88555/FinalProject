using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

/// <summary>Small, screen-scaled mission HUD and result screen. No scene geometry is changed.</summary>
public class DeliveryLevelUI : MonoBehaviour
{
    public DeliveryLevel level;
    Canvas canvas;
    RectTransform root,marker;
    TMP_Text heading,objective,timer,meals,notice,resultTitle,resultBody,controls,taskStep,laneWarning;
    Image progress;
    GameObject result;
    Minimap minimap;
    bool boundMap;
    float nextRefresh;
    Button firstResult;
    void Start()
    {
        var go=new GameObject("DeliveryHUD",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
        go.transform.SetParent(transform,false);canvas=go.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=60;
        var scaler=go.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=0;root=(RectTransform)go.transform;
        var panel=Panel(root,"Mission",new Vector2(40,-40),new Vector2(590,215),new Vector2(0,1),new Color(.045f,.07f,.08f,.91f));
        heading=Text(panel,"Heading","第一關：大吃取餐戰",27,new Vector2(24,-18),new Vector2(545,38));heading.color=new Color(.32f,.91f,.78f);
        objective=Text(panel,"Target","",25,new Vector2(24,-61),new Vector2(545,39));
        timer=Text(panel,"Timer","",34,new Vector2(24,-107),new Vector2(260,45));
        meals=Text(panel,"Meals","",28,new Vector2(280,-111),new Vector2(275,45));
        var track=Panel(panel,"PickupProgress",new Vector2(24,-177),new Vector2(540,10),new Vector2(0,1),new Color(1,1,1,.15f));
        progress=Panel(track,"Fill",Vector2.zero,new Vector2(540,10),new Vector2(0,1),new Color(.3f,.9f,.75f)).GetComponent<Image>();
        taskStep=Text(root,"TaskStep","",22,new Vector2(40,-430),new Vector2(700,75));
        laneWarning=Text(root,"LaneWarning","",30,new Vector2(0,-45),new Vector2(940,100));
        laneWarning.rectTransform.anchorMin=laneWarning.rectTransform.anchorMax=new Vector2(.5f,1);laneWarning.rectTransform.pivot=new Vector2(.5f,1);laneWarning.alignment=TextAlignmentOptions.Center;laneWarning.color=new Color(1,.27f,.2f);
        var bar=(RectTransform)progress.transform;bar.pivot=new Vector2(0,1);
        notice=Text(root,"Notice","",30,new Vector2(0,275),new Vector2(950,60));
        notice.rectTransform.anchorMin=notice.rectTransform.anchorMax=new Vector2(.5f,0);notice.rectTransform.pivot=new Vector2(.5f,0);notice.alignment=TextAlignmentOptions.Center;
        var hint=Text(root,"Controls","",22,new Vector2(0,130),new Vector2(1500,80));controls=hint;
        hint.rectTransform.anchorMin=hint.rectTransform.anchorMax=new Vector2(.5f,0);hint.rectTransform.pivot=new Vector2(.5f,0);hint.alignment=TextAlignmentOptions.Center;
        BuildResults();
    }
    RectTransform Panel(Transform parent,string name,Vector2 pos,Vector2 size,Vector2 anchor,Color colour)
    {
        var go=new GameObject(name,typeof(RectTransform),typeof(Image));go.transform.SetParent(parent,false);
        var rt=(RectTransform)go.transform;rt.anchorMin=rt.anchorMax=anchor;rt.pivot=new Vector2(0,1);rt.anchoredPosition=pos;rt.sizeDelta=size;
        go.GetComponent<Image>().color=colour;go.GetComponent<Image>().raycastTarget=false;return rt;
    }
    TMP_Text Text(Transform parent,string name,string words,float size,Vector2 pos,Vector2 area)
    {
        var go=new GameObject(name,typeof(RectTransform),typeof(TextMeshProUGUI));go.transform.SetParent(parent,false);
        var t=go.GetComponent<TextMeshProUGUI>();t.font=level.config.font;t.fontSize=size;t.color=new Color(.94f,.96f,.97f);
        t.text=words;t.raycastTarget=false;t.textWrappingMode=TextWrappingModes.Normal;
        var rt=t.rectTransform;rt.anchorMin=rt.anchorMax=new Vector2(0,1);rt.pivot=new Vector2(0,1);rt.anchoredPosition=pos;rt.sizeDelta=area;return t;
    }
    void BuildResults()
    {
        var shade=Panel(root,"ResultOverlay",Vector2.zero,Vector2.zero,new Vector2(0,1),new Color(.015f,.025f,.035f,.86f));
        shade.anchorMin=Vector2.zero;shade.anchorMax=Vector2.one;shade.offsetMin=shade.offsetMax=Vector2.zero;shade.GetComponent<Image>().raycastTarget=true;
        result=shade.gameObject;
        var card=Panel(shade,"Card",Vector2.zero,new Vector2(800,560),new Vector2(.5f,.5f),new Color(.06f,.09f,.1f));card.pivot=new Vector2(.5f,.5f);
        resultTitle=Text(card,"Title","",44,new Vector2(45,-40),new Vector2(710,70));
        resultBody=Text(card,"Summary","",27,new Vector2(45,-133),new Vector2(710,225));
        firstResult=Button(card,"Retry","再玩第一關",new Vector2(45,-400),level.Retry);
        Button(card,"Title","返回主選單",new Vector2(420,-400),level.ReturnToTitle);
        result.SetActive(false);
    }
    Button Button(Transform parent,string name,string label,Vector2 pos,UnityEngine.Events.UnityAction action)
    {
        var rt=Panel(parent,name,pos,new Vector2(335,82),new Vector2(0,1),new Color(.12f,.4f,.35f));rt.GetComponent<Image>().raycastTarget=true;
        var button=rt.gameObject.AddComponent<Button>();button.targetGraphic=rt.GetComponent<Image>();button.onClick.AddListener(action);
        var t=Text(rt,"Label",label,27,new Vector2(10,-18),new Vector2(315,48));t.alignment=TextAlignmentOptions.Center;
        return button;
    }
    void BindMap()
    {
        minimap=FindAnyObjectByType<Minimap>();if(!minimap||!minimap.Window)return;
        foreach(Transform child in minimap.transform)if(child is RectTransform rt){
            rt.anchorMin=rt.anchorMax=new Vector2(1,1);var pos=rt.anchoredPosition;pos.x=-Mathf.Abs(pos.x);rt.anchoredPosition=pos;
        }
        marker=Panel(minimap.Window,"PickupMarker",Vector2.zero,new Vector2(25,25),new Vector2(.5f,.5f),new Color(.1f,1,.8f));
        marker.pivot=new Vector2(.5f,.5f);var image=marker.GetComponent<Image>();image.sprite=level.config.markerSprite;
        var arrow=minimap.Window.Find("Player");if(arrow)marker.SetSiblingIndex(arrow.GetSiblingIndex());
        // Treasure information has its own existing top-right list; this HUD presents it on the left instead.
        var treasure=FindAnyObjectByType<TreasureHUD>();if(treasure)treasure.gameObject.SetActive(false);
        boundMap=true;
    }
    void Update()
    {
        if(!level||!level.config||level.Run==null||!heading)return;
        if(!boundMap)BindMap();
        if(marker&&minimap){var p=minimap.WorldToWindow(level.NavigationPoint);float r=minimap.Window.rect.width*.5f-18;marker.anchoredPosition=Vector2.ClampMagnitude(p,r);}
        if(Time.unscaledTime<nextRefresh)return;nextRefresh=Time.unscaledTime+.1f;
        var traversal=level.Traversal;bool walking=traversal&&traversal.OnFoot,food=traversal&&traversal.HasFood;
        laneWarning.text=level.Lane&&level.Lane.IsWrong&&!walking&&!DeliveryLevel.IsResult?"違反交通規則\n請回到靠停車格的右側外側車道！":"";
        objective.text=(food?"返回機車：":"目標："+level.Target.displayName+"　")+Mathf.RoundToInt(level.Distance)+" m";
        taskStep.text=food?"③ 回到機車旁，上車完成取餐":walking?"② 步行到店員面前，按 E 領餐":"① 尋找主幹道旁空格，煞停後按 E 下車";
        controls.text=(traversal?traversal.Hint:"")+"\n"+(walking?"WASD 步行　滑鼠轉頭　Shift 快走　E 互動":"WASD 騎乘　S 煞車　空白鍵 喇叭")+"　TAB 物品欄　ESC 暫停";
        int secs=Mathf.CeilToInt(level.Run.State==DeliveryRunState.Ready?level.config.timeLimit:level.Run.Seconds);
        timer.text="時間 "+secs/60+":"+(secs%60).ToString("00");
        timer.color=secs<=10?new Color(1,.38f,.3f):Color.white;
        meals.text="餐點 "+(level.Run.State==DeliveryRunState.Ready?PlayerStats.MaxDeliveries:level.Run.Meals)+" / "+PlayerStats.MaxDeliveries;
        progress.rectTransform.sizeDelta=new Vector2(540*Mathf.Clamp01(level.PickupProgress),10);
        notice.text=level.ReadyCount>0?"準備出發　"+level.ReadyCount:level.Notice;
        if(DeliveryLevel.IsResult&&!result.activeSelf){
            bool won=level.Run.State==DeliveryRunState.Won;
            resultTitle.text=won?"第一關取餐完成！":"第一關失敗";
            resultTitle.color=won?new Color(.32f,.91f,.78f):new Color(1,.4f,.32f);
            resultBody.text=won?"已在 "+level.Target.displayName+" 領餐並返回機車\n剩餘餐點："+level.Run.Meals+" 份　剩餘時間："+Mathf.CeilToInt(level.Run.Seconds)+" 秒\n領餐耗時："+level.Interaction.ServiceSeconds.ToString("0.0")+" 秒　失誤："+level.Interaction.TotalMistakes+" 次\n"+(level.Reward?"過關寶物："+level.Reward.displayName:"本次未抽中寶物（機率 50%）"):
                (level.Run.Meals==0?"餐點歸零":"時間用完了")+"\n本局寶物已全數沒收。\n重試會重新抽取目標店家。";
            result.SetActive(true);
            MenuInput.SelectFirst(firstResult);
        }
    }
}
