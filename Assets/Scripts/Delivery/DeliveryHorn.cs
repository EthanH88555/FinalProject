using UnityEngine;
using UnityEngine.InputSystem;

public class DeliveryHorn : MonoBehaviour
{
    AudioSource source;AudioClip clip;float next;
    void Awake()
    {
        var sound=new GameObject("Delivery_Horn_Audio");sound.transform.SetParent(transform,false);
        source=sound.AddComponent<AudioSource>();source.spatialBlend=0;source.playOnAwake=false;source.volume=.3f;
        const int rate=22050;var samples=new float[rate/4];
        for(int i=0;i<samples.Length;i++){float t=(float)i/rate;float env=Mathf.Min(1,t*60)*Mathf.Min(1,(.25f-t)*35);
            samples[i]=env*(Mathf.Sin(2*Mathf.PI*440*t)+.4f*Mathf.Sin(2*Mathf.PI*554*t))*.45f;}
        clip=AudioClip.Create("ScooterHorn",samples.Length,1,rate,false);clip.SetData(samples,0);
    }
    void Update()
    {
        if(PauseMenu.IsPaused||DeliveryLevel.ControlsBlocked||DeliveryInventoryUI.BlocksInput||Time.time<next)return;
        bool pressed=Keyboard.current?.spaceKey.wasPressedThisFrame==true||Gamepad.current?.leftShoulder.wasPressedThisFrame==true;
        if(!pressed)return;next=Time.time+.55f;source.PlayOneShot(clip);
        if(PlayerStats.Has(TreasureAbility.HornPush)&&TrafficSystem.Instance)
            TrafficSystem.Instance.Horn(transform.position,transform.forward,8*PlayerStats.HornRangeMultiplier);
    }
    void OnDestroy(){if(clip)Destroy(clip);}
}
