using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.EventSystems;

/// <summary>Five live equipment frames plus a browsable catalogue of every obtainable database item.</summary>
public class DeliveryInventoryUI : MonoBehaviour
{
    public DeliveryLevel level;
    public static bool IsOpen { get; private set; }
    static int closedFrame=-1;
    public static bool BlocksInput => IsOpen||closedFrame==Time.frameCount;
    public int CatalogueCount { get; private set; }
    public int VisibleOwnedCount { get; private set; }
    Canvas canvas;GameObject overlay;TMP_Text count,details,title;
    TreasureIcon[] equipped=new TreasureIcon[5];Image[] slotFrames=new Image[5];
    TreasureData[] items;TreasureIcon[] icons;Image[] frames;TMP_Text[] statuses;
    Button closeButton;float savedScale;bool savedAudio;TreasureData selected;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset(){IsOpen=false;closedFrame=-1;}
    RectTransform Box(Transform parent,string name,Vector2 pos,Vector2 size,Vector2 anchor,Color colour)
    {
        var go=new GameObject(name,typeof(RectTransform),typeof(Image));go.transform.SetParent(parent,false);
        var rt=(RectTransform)go.transform;rt.anchorMin=rt.anchorMax=anchor;rt.pivot=new Vector2(0,1);rt.anchoredPosition=pos;rt.sizeDelta=size;
        var image=go.GetComponent<Image>();image.color=colour;image.raycastTarget=false;return rt;
    }
    TMP_Text Text(Transform parent,string name,string value,float size,Vector2 pos,Vector2 area)
    {
        var go=new GameObject(name,typeof(RectTransform),typeof(TextMeshProUGUI));go.transform.SetParent(parent,false);
        var t=go.GetComponent<TextMeshProUGUI>();t.font=level.config.font;t.text=value;t.fontSize=size;t.color=new Color(.92f,.95f,.96f);t.raycastTarget=false;
        t.textWrappingMode=TextWrappingModes.Normal;var rt=t.rectTransform;rt.anchorMin=rt.anchorMax=new Vector2(0,1);rt.pivot=new Vector2(0,1);rt.anchoredPosition=pos;rt.sizeDelta=area;return t;
    }
    TreasureIcon Icon(Transform parent,Vector2 pos,float size)
    {
        var go=new GameObject("ItemIcon",typeof(RectTransform),typeof(TreasureIcon));go.transform.SetParent(parent,false);
        var rt=(RectTransform)go.transform;rt.anchorMin=rt.anchorMax=new Vector2(0,1);rt.pivot=new Vector2(0,1);rt.anchoredPosition=pos;rt.sizeDelta=Vector2.one*size;
        var icon=go.GetComponent<TreasureIcon>();icon.raycastTarget=false;return icon;
    }
    Button Button(RectTransform rt,UnityEngine.Events.UnityAction action)
    {var image=rt.GetComponent<Image>();image.raycastTarget=true;var b=rt.gameObject.AddComponent<Button>();b.targetGraphic=image;b.onClick.AddListener(action);return b;}
    void Start()
    {
        var go=new GameObject("InventoryHUD",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));go.transform.SetParent(transform,false);
        canvas=go.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=62;
        var scaler=go.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=0;
        var root=(RectTransform)go.transform;
        var open=Box(root,"OpenInventory",new Vector2(40,-255),new Vector2(550,44),new Vector2(0,1),new Color(.05f,.11f,.13f,.94f));
        count=Text(open,"Count","",22,new Vector2(12,-5),new Vector2(526,35));Button(open,Toggle);
        for(int i=0;i<5;i++){
            var slot=Box(root,"EquipmentSlot_"+(i+1),new Vector2(40+i*112,-308),new Vector2(102,103),new Vector2(0,1),new Color(.06f,.11f,.13f,.92f));
            slotFrames[i]=slot.GetComponent<Image>();equipped[i]=Icon(slot,new Vector2(19,-11),64);
            Text(slot,"Number",(i+1).ToString(),16,new Vector2(8,-5),new Vector2(20,22));
            Text(slot,"Empty","—",18,new Vector2(32,-76),new Vector2(70,25));Button(slot,Open);
        }
        var shade=Box(root,"Catalogue",Vector2.zero,Vector2.zero,new Vector2(0,1),new Color(.015f,.025f,.04f,.94f));
        shade.anchorMin=Vector2.zero;shade.anchorMax=Vector2.one;shade.offsetMin=shade.offsetMax=Vector2.zero;shade.GetComponent<Image>().raycastTarget=true;overlay=shade.gameObject;
        var panel=Box(shade,"CataloguePanel",Vector2.zero,new Vector2(1560,770),new Vector2(.5f,.5f),new Color(.045f,.075f,.09f));panel.pivot=new Vector2(.5f,.5f);
        title=Text(panel,"Title","物品欄・全部可獲得道具",32,new Vector2(30,-24),new Vector2(1230,58));
        Text(panel,"Hint","點選道具查看效果與取得關卡。TAB / ESC 關閉；查看時遊戲暫停。",21,new Vector2(30,-82),new Vector2(1420,43));
        var close=Box(panel,"Close",new Vector2(1400,-24),new Vector2(125,48),new Vector2(0,1),new Color(.14f,.3f,.29f));
        Text(close,"Label","關閉",22,new Vector2(23,-7),new Vector2(95,35));closeButton=Button(close,Close);
        var db=TreasureDatabase.Load();items=db?db.treasures:System.Array.Empty<TreasureData>();
        CatalogueCount=items.Length;icons=new TreasureIcon[items.Length];frames=new Image[items.Length];statuses=new TMP_Text[items.Length];
        for(int i=0;i<items.Length;i++){
            var t=items[i];int col=i%7,row=i/7;
            var card=Box(panel,"Item_"+t.id,new Vector2(30+col*152,-145-row*176),new Vector2(140,164),new Vector2(0,1),new Color(.09f,.14f,.17f));frames[i]=card.GetComponent<Image>();
            icons[i]=Icon(card,new Vector2(34,-18),72);icons[i].SetItem(t);
            var tier=Text(card,"Tier",t.tier.ToString(),18,new Vector2(9,-7),new Vector2(32,28));tier.color=t.TierColor;
            var name=Text(card,"Name",t.displayName,17,new Vector2(8,-94),new Vector2(124,45));name.alignment=TextAlignmentOptions.Center;
            statuses[i]=Text(card,"Status","",15,new Vector2(9,-140),new Vector2(122,24));statuses[i].alignment=TextAlignmentOptions.Center;
            Button(card,()=>Select(t));
        }
        var info=Box(panel,"Details",new Vector2(1110,-145),new Vector2(416,570),new Vector2(0,1),new Color(.075f,.12f,.14f));
        details=Text(info,"Details","",24,new Vector2(22,-24),new Vector2(372,520));
        Text(panel,"Footer","最多裝備 5 個；未取得的道具也能查看。過關 50% 機率抽寶物。",20,new Vector2(30,-710),new Vector2(1420,35));
        if(items.Length>0)Select(items[0]);overlay.SetActive(false);
        TreasureInventory.Changed+=Refresh;Refresh();
    }
    void Select(TreasureData item)
    {
        selected=item;
        details.text=item.tier+" 級　"+item.displayName+"\n\n取得關卡：第 "+item.level+" 關\n"+(TreasureInventory.Owns(item)?"已取得・裝備中":"尚未取得")+"\n\n"+item.description;
        for(int i=0;i<frames.Length;i++)frames[i].color=items[i]==item?new Color(.16f,.32f,.33f):new Color(.09f,.14f,.17f);
    }
    public void Refresh()
    {
        if(!count)return;var owned=TreasureInventory.Owned;VisibleOwnedCount=owned.Count;
        count.text="裝備 "+owned.Count+" / 5　　　　物品欄 [TAB]";
        for(int i=0;i<5;i++){
            bool on=i<owned.Count;equipped[i].SetItem(on?owned[i].Data:null);slotFrames[i].color=on?new Color(.12f,.25f,.25f,.96f):new Color(.06f,.11f,.13f,.92f);
            var label=slotFrames[i].transform.Find("Empty").GetComponent<TMP_Text>();label.text=on?owned[i].Data.tier+" 級":"—";
        }
        for(int i=0;i<items.Length;i++){bool has=TreasureInventory.Owns(items[i]);icons[i].color=has?Color.white:new Color(.65f,.7f,.75f,1);statuses[i].text=has?"已取得":"第 "+items[i].level+" 關";}
        if(selected)Select(selected);
    }
    public void Toggle(){if(IsOpen)Close();else Open();}
    public void Open()
    {
        if(IsOpen||PauseMenu.IsPaused||PickupInteraction.BlocksInput||!overlay)return;
        savedScale=Time.timeScale;savedAudio=AudioListener.pause;IsOpen=true;canvas.sortingOrder=120;
        Time.timeScale=0;AudioListener.pause=true;overlay.SetActive(true);CursorLock.Set(false);Refresh();MenuInput.SelectFirst(closeButton);
    }
    public void Close()
    {
        if(!IsOpen)return;if(overlay)overlay.SetActive(false);if(canvas)canvas.sortingOrder=62;IsOpen=false;closedFrame=Time.frameCount;
        Time.timeScale=savedScale;AudioListener.pause=savedAudio;
        if(!DeliveryLevel.IsResult&&!PauseMenu.IsPaused)CursorLock.Set(true);
        if(EventSystem.current)EventSystem.current.SetSelectedGameObject(null);
    }
    void Update()
    {
        if(Keyboard.current?.tabKey.wasPressedThisFrame==true)Toggle();
        else if(IsOpen&&Keyboard.current?.escapeKey.wasPressedThisFrame==true)Close();
    }
    void OnDestroy(){TreasureInventory.Changed-=Refresh;if(IsOpen){Time.timeScale=savedScale;AudioListener.pause=savedAudio;}IsOpen=false;}
}
