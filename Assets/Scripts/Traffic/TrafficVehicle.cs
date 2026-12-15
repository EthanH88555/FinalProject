using System;
using UnityEngine;

/// <summary>
/// One NPC vehicle (made by Tools → 交通 → 建立車流與行人). TrafficSystem moves it; this animates its visual rig.
/// The pivot is on the ground at the middle of the vehicle, facing +z.
/// </summary>
public partial class TrafficVehicle : MonoBehaviour
{
    public const float PedalSpeed = 20f / 3.6f; // m/s
    public float length = 4.5f, width = 1.8f;
    public bool scooter;
    public TrafficColorSlot[] colorSlots = new TrafficColorSlot[0];
    public GameObject brakeLights;
    public GameObject blinkLeft, blinkRight;
    public Transform[] wheels = new Transform[0];
    public float wheelRadius = .32f;
    public Transform visual, body;
    float roll, pitch, steering, previousSpeed;
    Vector3 previousForward;


    [Header("Bicycle")]
    public bool bicycle;
    [Tooltip("電動自行車: a bicycle that rides without pedalling (feet resting on level pedals); faster, overtakes bicycles")]
    public bool electric;
    [Tooltip("Top speed (m/s) whatever the road allows; 0 = no limit of its own")]
    public float maxSpeed;
    [Tooltip("Turns with the pedals (about local x). The rider's legs follow it.")]
    public Transform crank;
    public float crankRadius = .17f, gearRatio = 2.4f;   // wheel turns per crank turn
    [Tooltip("Thigh pivots at the hips (hanging down at rest), each with its shin as a child at the knee")]
    public Transform[] thighs = new Transform[0], shins = new Transform[0];
    public Transform[] shoes, platforms;
    public float thighLength = .43f, shinLength = .415f;

    [NonSerialized] public float wheelSpin, crankSpin;

    internal HitKind CollisionKind
    {
        get
        {
            string vehicleName = gameObject.name;
            if (vehicleName.IndexOf("bus", StringComparison.OrdinalIgnoreCase) >= 0) return HitKind.Bus;
            if (vehicleName.IndexOf("truck", StringComparison.OrdinalIgnoreCase) >= 0) return HitKind.Truck;
            if (bicycle) return electric ? HitKind.EBike : HitKind.Bicycle;
            if (scooter) return HitKind.Scooter;
            return HitKind.Car;
        }
    }

    public void SetLights(bool braking, int blink, bool blinkOn)
    {
        if (brakeLights && brakeLights.activeSelf != braking) brakeLights.SetActive(braking);
        bool l = blink < 0 && blinkOn, r = blink > 0 && blinkOn;
        if (blinkLeft && blinkLeft.activeSelf != l) blinkLeft.SetActive(l);
        if (blinkRight && blinkRight.activeSelf != r) blinkRight.SetActive(r);
    }

    // Pooled vehicles must not bank in response to a teleport or a parking reset.
    public void ResetMotion(float speed)
    {
        previousSpeed = speed;
        previousForward = transform.forward;
        steering = roll = pitch = 0;
        visual.localRotation = body.localRotation = Quaternion.identity;
        if (electric) RestFeet();
        SpinWheels(0);
    }

    public void Drive(float distance, float dt)
    {
        if (dt <= 0f) return;
        Vector3 forward = transform.forward;
        float speed = distance / dt;
        float turn = Mathf.Atan2(previousForward.z * forward.x - previousForward.x * forward.z,
            Vector3.Dot(previousForward,forward)) / dt;
        float accel = Mathf.Clamp((speed - previousSpeed) / dt, -8, 5);
        previousSpeed = speed;
        previousForward = forward;

        bool two = scooter || bicycle;
        float lateral = Mathf.Clamp(turn * speed, -5, 5);
        float wheelbase = wheels[0].localPosition.z - wheels[wheels.Length-1].localPosition.z;
        float steer = Mathf.Atan(turn * wheelbase / Mathf.Max(1.25f, speed)) * Mathf.Rad2Deg;
        steering = Mathf.Lerp(steering, Mathf.Clamp(steer, -26f, 26f), 1f - Mathf.Exp(-12f * dt));
        float response = 1f - Mathf.Exp(-7f * dt);
        roll = Mathf.Lerp(roll, two ? -Mathf.Atan(lateral / 9.81f) * 46f : lateral * .56f, response);
        pitch = Mathf.Lerp(pitch, -accel * (two ? .12f : .22f), response);
        if (two) visual.localRotation = Quaternion.AngleAxis(roll, Vector3.forward);
        // Four-wheel suspension moves the shell, not the contact patches.
        body.localRotation = Quaternion.Euler(pitch,0,two ? 0 : roll);
        SpinWheels(distance, accel < -.45f || speed < 0f);
    }

    public void SpinWheels(float distance, bool coast = false)
    {
        wheelSpin = Mathf.Repeat(wheelSpin + distance / wheelRadius * Mathf.Rad2Deg, 360f);
        Quaternion spin = Quaternion.AngleAxis(wheelSpin,Vector3.right);
        Quaternion front = Quaternion.AngleAxis(steering,Vector3.up) * spin;
        foreach (var wheel in wheels)
            wheel.localRotation = wheel.localPosition.z > 0 ? front : spin;
        if (crank && !electric && !coast) Pedal(distance);
    }

    public void RestFeet()
    {
        crankSpin = 90f;
        Pedal(0f);
    }

    void Pedal(float distance)
    {
        crankSpin = Mathf.Repeat(crankSpin + distance / wheelRadius * Mathf.Rad2Deg / gearRatio, 360f);
        crank.localRotation = Quaternion.AngleAxis(crankSpin,Vector3.right);
        for (int i = 0; i < thighs.Length; i++)
        {
            float angle = (crankSpin + i * 180f) * Mathf.Deg2Rad;
            float toe = electric ? 0 : 5f + 7f * Mathf.Sin(angle);
            platforms[i].localRotation = Quaternion.AngleAxis(toe - crankSpin, Vector3.right);
            // Solve for the ankle, not the pedal axle. Shoe sole is .105 m below
            // the ankle and its ball is .08 m forward. Platform top is .01 m high.
            Vector3 target = crank.localPosition + crank.localRotation * platforms[i].localPosition
                + Quaternion.AngleAxis(toe,Vector3.right) * new Vector3(0,.115f,-.08f);
            Vector3 delta = target - thighs[i].localPosition;
            float d = Mathf.Clamp(Mathf.Sqrt(delta.y*delta.y + delta.z*delta.z),.05f,thighLength+shinLength-.001f);
            float cos = (thighLength*thighLength + d*d - shinLength*shinLength)/(2f*thighLength*d);
            float hip = Mathf.Atan2(-delta.z,-delta.y) - Mathf.Acos(Mathf.Clamp(cos,-1,1));
            float knee = Mathf.Atan2(-delta.z - thighLength*Mathf.Sin(hip),-delta.y - thighLength*Mathf.Cos(hip));
            thighs[i].localRotation = Quaternion.AngleAxis(hip*Mathf.Rad2Deg,Vector3.right);
            shins[i].localRotation = Quaternion.AngleAxis((knee-hip)*Mathf.Rad2Deg,Vector3.right);
            shoes[i].localRotation = Quaternion.AngleAxis(toe-knee*Mathf.Rad2Deg,Vector3.right);
        }
    }
}
