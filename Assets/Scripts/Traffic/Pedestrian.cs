using UnityEngine;

/// <summary>
/// One NPC pedestrian (made by Tools → 交通 → 建立車流與行人). TrafficSystem moves it; this swings the arms and legs.
/// The pivot is between the feet, facing +z.
/// </summary>
public class Pedestrian : MonoBehaviour
{
    public Transform legL, legR, armL, armR;
    public GameObject hairLong;
    public TrafficColorSlot[] colorSlots = new TrafficColorSlot[0];

    float phase, swing;

    /// <summary>speed in m/s (0 = standing).</summary>
    public void Animate(float speed, float dt)
    {
        phase = Mathf.Repeat(phase + speed * dt * 4.2f, Mathf.PI * 2f);
        swing = Mathf.MoveTowards(swing, speed > .05f ? Mathf.Clamp01(speed / 1.3f) : 0f, dt * 4f);
        float leg = Mathf.Sin(phase) * 28f * swing, arm = Mathf.Sin(phase) * 22f * swing;
        if (legL) legL.localRotation = Quaternion.Euler(leg, 0f, 0f);
        if (legR) legR.localRotation = Quaternion.Euler(-leg, 0f, 0f);
        if (armL) armL.localRotation = Quaternion.Euler(-arm, 0f, 0f);
        if (armR) armR.localRotation = Quaternion.Euler(arm, 0f, 0f);
    }
}
