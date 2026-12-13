using UnityEngine;
using UnityEngine.Rendering;

// The player's eyes sit inside the helmet. Keep its silhouette in the rider's shadow.
[DefaultExecutionOrder(100)]
public sealed class ScooterInstruments : MonoBehaviour
{
    public MotorcycleController bike;
    public Transform needle;
    public Renderer helmet;

    public Renderer jacket;
    public Transform leftBrake, rightBrake;
    Transform shoulders;
    Vector3 headRest;
    float compression, squeeze, sway, previousSpeed, shownSpeed;


    void Awake()
    {
        shoulders = transform.Find("RiderArms");
        headRest = helmet.transform.localPosition;
        previousSpeed = bike.SpeedKmh / 3.6f;
        helmet.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        jacket.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        float speed = bike.SpeedKmh / 3.6f;
        float acceleration = Mathf.Clamp((speed - previousSpeed) / dt, -10f, 8f);
        previousSpeed = speed;
        float response = 1f - Mathf.Exp(-9f * dt);
        shownSpeed = Mathf.Lerp(shownSpeed, Mathf.Min(100, Mathf.Abs(bike.SpeedKmh)), response);
        needle.localRotation = Quaternion.Euler(0, 0, 125 - 2.5f * shownSpeed);
        squeeze = Mathf.MoveTowards(squeeze, bike.Brake01, 8f * dt);
        if (leftBrake) leftBrake.localRotation = Quaternion.Euler(0, -8f * squeeze, 0);
        if (rightBrake) rightBrake.localRotation = Quaternion.Euler(0, 8f * squeeze, 0);

        // Pivot at the hips. Move shoulder anchors with the jacket; never move the camera or collider.
        compression = Mathf.Lerp(compression, -acceleration * .48f, response);
        sway = Mathf.Lerp(sway, -bike.SteerInput * Mathf.Clamp01(Mathf.Abs(speed) / 6f) * 4f, response);
        float breath = Mathf.Sin(Time.time * 1.65f) * .33f;
        Quaternion tilt = Quaternion.Euler(compression + breath, 0f, sway);
        var hip = jacket.transform.localPosition;
        jacket.transform.localRotation = tilt;
        shoulders.SetLocalPositionAndRotation(hip - tilt * hip, tilt);
        helmet.transform.SetLocalPositionAndRotation(hip + tilt * (headRest - hip),
            Quaternion.Euler(compression * .5f, bike.SteerInput * 12f, sway * .45f));
    }
}
