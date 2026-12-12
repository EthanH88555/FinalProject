using UnityEngine;

/// <summary>Legacy throttle clip is retired. Keep the component loadable in existing scenes, but never play it.</summary>
[RequireComponent(typeof(AudioSource))]
public class ThrottleSound : MonoBehaviour
{
    void Awake()
    {
        var source=GetComponent<AudioSource>();source.Stop();source.playOnAwake=false;source.loop=false;source.clip=null;enabled=false;
    }
}
