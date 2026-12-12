using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Reusable crash burst, thud, meal-loss flash and short additive camera shake.</summary>
[DefaultExecutionOrder(-10)]
public class DeliveryImpactEffects : MonoBehaviour
{
    public DeliveryLevel level;
    public int BurstCount { get; private set; }
    public int ActiveSparks => sparks ? sparks.particleCount : 0;
    Transform eye; Vector3 previousOffset;
    ParticleSystem sparks;Material sparkMaterial;AudioSource sound;AudioClip thud;
    Image[] borders;TMP_Text loss;
    float remaining,duration,strength;
    void Start()
    {
        var cameras=GetComponentsInChildren<Camera>();foreach(var cam in cameras)if(cam.isActiveAndEnabled){eye=cam.transform;break;}
        var go=new GameObject("CrashSparks");go.transform.SetParent(transform,false);
        sparks=go.AddComponent<ParticleSystem>();sparks.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main=sparks.main;main.loop=false;main.playOnAwake=false;main.maxParticles=96;main.simulationSpace=ParticleSystemSimulationSpace.World;
        main.startLifetime=new ParticleSystem.MinMaxCurve(.12f,.45f);main.startSpeed=new ParticleSystem.MinMaxCurve(1.5f,4f);
        main.startSize=new ParticleSystem.MinMaxCurve(.015f,.055f);main.startColor=new Color(1,.64f,.16f);main.gravityModifier=1;
        var emission=sparks.emission;emission.enabled=false;var shape=sparks.shape;shape.enabled=false;
        sparkMaterial=new Material(level.config.impactMaterial);
        sparks.GetComponent<ParticleSystemRenderer>().sharedMaterial=sparkMaterial;
        sound=go.AddComponent<AudioSource>();sound.playOnAwake=false;sound.spatialBlend=0;sound.volume=.45f;
        const int rate=22050;var samples=new float[rate/5];uint seed=571;
        for(int i=0;i<samples.Length;i++){seed^=seed<<13;seed^=seed>>17;seed^=seed<<5;float t=(float)i/rate;
            samples[i]=((seed&65535)/32767.5f-1)*Mathf.Exp(-30*t)*.4f+Mathf.Sin(t*2*Mathf.PI*85)*Mathf.Exp(-24*t)*.5f;}
        thud=AudioClip.Create("CrashThud",samples.Length,1,rate,false);thud.SetData(samples,0);
        var ui=new GameObject("CrashFeedback",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));ui.transform.SetParent(transform,false);
        var canvas=ui.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=65;
        var scaler=ui.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=.5f;
        borders=new Image[4];
        for(int i=0;i<4;i++){
            var edge=new GameObject("DamageEdge",typeof(RectTransform),typeof(Image));edge.transform.SetParent(ui.transform,false);var rt=(RectTransform)edge.transform;
            rt.anchorMin=i<2?new Vector2(i,0):new Vector2(0,i-2);rt.anchorMax=i<2?new Vector2(i,1):new Vector2(1,i-2);
            rt.pivot=i<2?new Vector2(i,.5f):new Vector2(.5f,i-2);rt.sizeDelta=i<2?new Vector2(24,0):new Vector2(0,24);
            borders[i]=edge.GetComponent<Image>();borders[i].raycastTarget=false;borders[i].color=Color.clear;
        }
        var text=new GameObject("MealsLost",typeof(RectTransform),typeof(TextMeshProUGUI));text.transform.SetParent(ui.transform,false);
        loss=text.GetComponent<TextMeshProUGUI>();loss.font=level.config.font;loss.fontSize=52;loss.alignment=TextAlignmentOptions.Center;loss.raycastTarget=false;loss.color=Color.clear;
        loss.rectTransform.anchorMin=loss.rectTransform.anchorMax=new Vector2(.5f,.58f);loss.rectTransform.sizeDelta=new Vector2(520,90);
    }
    public void Play(DeliveryImpact kind)
    {
        if(!sparks)return;BurstCount++;
        duration=kind==DeliveryImpact.Car?.55f:.32f;remaining=duration;strength=kind==DeliveryImpact.Car?.085f:.035f;
        loss.text="餐點 -"+DeliveryRun.Damage(kind);sound.pitch=kind==DeliveryImpact.Car?.8f:1.1f;sound.PlayOneShot(thud);
        sparks.transform.position=level.PlayerPosition+(level.Traversal?level.Traversal.ActiveTransform.forward:transform.forward)*2.2f+Vector3.up*1.1f;
        sparks.Play();
        int count=kind==DeliveryImpact.Car?32:16;
        for(int i=0;i<count;i++){
            var emit=new ParticleSystem.EmitParams{position=sparks.transform.position,
                velocity=Random.insideUnitSphere*3.5f+Vector3.up*1.4f,
                startLifetime=Random.Range(.25f,.5f),startSize=Random.Range(.025f,.075f),
                startColor=new Color(1,Random.Range(.45f,.8f),.1f)};
            sparks.Emit(emit,1);
        }
    }
    void Update()
    {
        if(eye)eye.localPosition-=previousOffset;previousOffset=Vector3.zero;
        if(!PauseMenu.IsPaused&&!DeliveryInventoryUI.IsOpen)remaining=Mathf.Max(0,remaining-(DeliveryLevel.IsResult?Time.unscaledDeltaTime:Time.deltaTime));
        float a=duration>0?remaining/duration:0;
        if(borders!=null)foreach(var b in borders)b.color=new Color(1,.12f,.08f,a*.6f);
        if(loss)loss.color=new Color(1,.33f,.22f,a);
    }
    void LateUpdate()
    {
        if(!eye||remaining<=0||PauseMenu.IsPaused||DeliveryInventoryUI.IsOpen)return;
        float a=remaining/duration;float t=Time.time*75;
        previousOffset=new Vector3(Mathf.Sin(t*1.3f),Mathf.Cos(t*1.7f),0)*strength*a;eye.localPosition+=previousOffset;
    }
    void OnDestroy(){if(eye)eye.localPosition-=previousOffset;if(thud)Destroy(thud);if(sparkMaterial)Destroy(sparkMaterial);}
}
