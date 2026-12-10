using UnityEngine;

/// <summary>
/// One NPC pedestrian (made by Tools → 交通 → 建立車流與行人). TrafficSystem moves it; this swings the arms and legs,
/// bends the knees and elbows and lets the body dip as the legs spread, so the feet stay on the ground.
/// The pivot is between the feet, facing +z.
/// </summary>
public class Pedestrian : MonoBehaviour
{
    public Transform legL, legR, armL, armR;
    public Transform shinL, shinR, foreL, foreR;   // knees and elbows (children of the legs / arms)
    public Transform model;                        // the whole body: dips as the legs spread
    public GameObject hairLong;
    public TrafficColorSlot[] colorSlots = new TrafficColorSlot[0];

    const float HipHeight = .9f;
    float phase, swing;
    Quaternion armRestL = Quaternion.identity, armRestR = Quaternion.identity;
    Vector3 modelRest;
    bool rested;

    /// <summary>speed in m/s (0 = standing).</summary>
    public void Animate(float speed, float dt)
    {
        if (!rested)
        {
            rested = true;
            if (armL) armRestL = armL.localRotation;
            if (armR) armRestR = armR.localRotation;
            if (model) modelRest = model.localPosition;
        }
        phase = Mathf.Repeat(phase + speed * dt * 4.2f, Mathf.PI * 2f);
        swing = Mathf.MoveTowards(swing, speed > .05f ? Mathf.Clamp01(speed / 1.3f) : 0f, dt * 4f);
        float sn = Mathf.Sin(phase), cs = Mathf.Cos(phase);
        float leg = sn * 28f * swing, arm = sn * 22f * swing;

        // + x turns a limb backwards. A leg bends its knee while it swings forward (its angle falling).
        if (legL) legL.localRotation = Quaternion.Euler(leg, 0f, 0f);
        if (legR) legR.localRotation = Quaternion.Euler(-leg, 0f, 0f);
        if (shinL) shinL.localRotation = Quaternion.Euler(Knee(-cs), 0f, 0f);
        if (shinR) shinR.localRotation = Quaternion.Euler(Knee(cs), 0f, 0f);

        if (armL) armL.localRotation = armRestL * Quaternion.Euler(-arm, 0f, 0f);
        if (armR) armR.localRotation = armRestR * Quaternion.Euler(arm, 0f, 0f);
        // elbows always a little bent, more as the arm comes forward
        if (foreL) foreL.localRotation = Quaternion.Euler(-(8f + 22f * Mathf.Max(0f, sn) * swing), 0f, 0f);
        if (foreR) foreR.localRotation = Quaternion.Euler(-(8f + 22f * Mathf.Max(0f, -sn) * swing), 0f, 0f);

        // the hips drop as the straight leg leans: keep the planted foot on the ground
        if (model)
        {
            float lean = Mathf.Abs(leg) * Mathf.Deg2Rad;
            model.localPosition = modelRest + new Vector3(0f, -HipHeight * (1f - Mathf.Cos(lean)) * .9f, 0f);
        }
    }

    // knee bend in degrees; forward = how fast the leg is swinging forward (−1 … 1)
    float Knee(float forward) => (4f + 55f * Mathf.Pow(Mathf.Max(0f, forward), 1.5f)) * swing;
}
