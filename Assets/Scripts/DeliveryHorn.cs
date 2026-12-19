using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The horn: Space (user, 2026/12/13; H still works too) or gamepad west. Also in 自由模式 (FreeRide).
/// With 民雄星巴克的冰美式 (TreasureAbility.HornPush) a honk makes the vehicles up to PlayerStats.HornPushDistance ahead
/// move aside: TrafficSystem.MakeWay for the traffic, DeliveryTrafficEvents.ApplyTreasureYield for the event riders.
/// </summary>
public sealed class DeliveryHorn : MonoBehaviour
{
    static float until;
    AudioSource sound;
    public static bool Active => Time.time < until && PlayerStats.Has(TreasureAbility.HornPush);

    void Awake()
    {
        until = 0;
        sound = gameObject.AddComponent<AudioSource>();
        sound.playOnAwake = false;
        const int rate = 22050;
        var data = new float[rate/4];
        for (int i=0;i<data.Length;i++)
        {
            float t = i/(float)rate;
            float envelope = Mathf.Clamp01(Mathf.Min(t*100,(.25f-t)*22));
            data[i] = envelope * .16f * (Mathf.Sin(2*Mathf.PI*385*t)+Mathf.Sin(2*Mathf.PI*487*t));
        }
        sound.clip = AudioClip.Create("Scooter horn",data.Length,1,rate,false);
        sound.clip.SetData(data,0);
    }

    void OnDestroy() { if (sound && sound.clip) Destroy(sound.clip); }

    void Update()
    {
        if (PauseMenu.IsPaused || DeliveryRun.ShouldFreezeGameplay || sound.isPlaying) return;
        if (!DeliveryRun.Instance && !GameMode.IsFree) return; // 自由模式 has no delivery run but keeps the horn
        var kb = Keyboard.current;
        bool pressed = kb != null && (kb.spaceKey.wasPressedThisFrame || kb.hKey.wasPressedThisFrame) ||
            MobileInput.Mode == MobileControlMode.Ride && MobileInput.HornPressed;
        if (!pressed && Gamepad.current?.buttonWest.wasPressedThisFrame != true) return;
        sound.Play();
        if (PlayerStats.Has(TreasureAbility.HornPush)) until = Time.time + 1.5f;
    }
}
