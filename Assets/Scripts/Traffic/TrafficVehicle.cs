using System;
using UnityEngine;

/// <summary>
/// One NPC vehicle (made by Tools → 交通 → 建立車流與行人). TrafficSystem moves it; this only holds its parts.
/// The pivot is on the ground at the middle of the vehicle, facing +z.
/// </summary>
public class TrafficVehicle : MonoBehaviour
{
    public float length = 4.5f, width = 1.8f;
    public bool scooter;
    public TrafficColorSlot[] colorSlots = new TrafficColorSlot[0];
    public GameObject brakeLights;
    public GameObject blinkLeft, blinkRight;
    public Transform[] wheels = new Transform[0];
    public float wheelRadius = .32f;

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
    public float thighLength = .46f, shinLength = .47f;

    [NonSerialized] public float wheelSpin, crankSpin;

    public void SetLights(bool braking, int blink, bool blinkOn)
    {
        if (brakeLights && brakeLights.activeSelf != braking) brakeLights.SetActive(braking);
        bool l = blink < 0 && blinkOn, r = blink > 0 && blinkOn;
        if (blinkLeft && blinkLeft.activeSelf != l) blinkLeft.SetActive(l);
        if (blinkRight && blinkRight.activeSelf != r) blinkRight.SetActive(r);
    }

    public void SpinWheels(float distance)
    {
        if (wheels.Length == 0) return;
        wheelSpin = Mathf.Repeat(wheelSpin + distance / wheelRadius * Mathf.Rad2Deg, 360f);
        foreach (var w in wheels) if (w) w.localRotation = Quaternion.Euler(wheelSpin, 0f, 0f);
        if (crank && !electric) Pedal(distance);
    }

    // feet on the pedals with the cranks level (an electric bicycle's rider doesn't pedal)
    public void RestFeet()
    {
        crankSpin = 90f;
        if (crank) Pedal(0f);
    }

    void Pedal(float distance)
    {
        crankSpin = Mathf.Repeat(crankSpin + distance / wheelRadius * Mathf.Rad2Deg / gearRatio, 360f);
        crank.localRotation = Quaternion.Euler(crankSpin, 0f, 0f);
        int n = Mathf.Min(thighs.Length, shins.Length);
        for (int i = 0; i < n; i++) Leg(thighs[i], shins[i], (crankSpin + i * 180f) * Mathf.Deg2Rad);
    }

    // Two-bone IK in the bike's side plane (y, z): hip fixed, foot on the pedal, knee forward.
    // A rotation of a about x turns a leg hanging straight down to (y, z) = (-cos a, -sin a).
    void Leg(Transform thigh, Transform shin, float a)
    {
        if (!thigh || !shin) return;
        Vector3 c = crank.localPosition, h = thigh.localPosition;
        float py = c.y - crankRadius * Mathf.Cos(a), pz = c.z - crankRadius * Mathf.Sin(a);
        float dy = py - h.y, dz = pz - h.z;
        float d = Mathf.Clamp(Mathf.Sqrt(dy * dy + dz * dz), .05f, thighLength + shinLength - .001f);
        float toPedal = Mathf.Atan2(-dz, -dy);
        float cosK = (thighLength * thighLength + d * d - shinLength * shinLength) / (2f * thighLength * d);
        float thighA = toPedal - Mathf.Acos(Mathf.Clamp(cosK, -1f, 1f));
        float ky = h.y - thighLength * Mathf.Cos(thighA), kz = h.z - thighLength * Mathf.Sin(thighA);
        float shinA = Mathf.Atan2(-(pz - kz), -(py - ky));
        thigh.localRotation = Quaternion.Euler(thighA * Mathf.Rad2Deg, 0f, 0f);
        shin.localRotation = Quaternion.Euler((shinA - thighA) * Mathf.Rad2Deg, 0f, 0f);
    }
}
