using UnityEngine;

public partial class Pedestrian
{
    internal void Eject(TrafficVehicle mount, Collider player, Collider frame,
        Vector3 momentum, Vector3 impulse, float side)
    {
        SeatPose(mount, 1);
        // The rider retains forward speed while the lighter frame skids out
        // underneath. Deflect away from its roll and pitch over the bars.
        float strength = impulse.magnitude;
        var kick = impulse * .38f;
        kick.x -= side * Mathf.Clamp(strength * .26f, 1.6f, 3.8f);
        kick.y = Mathf.Clamp(strength * .26f, .8f, 3.5f);
        var velocity = Vector3.ClampMagnitude(momentum + transform.TransformDirection(kick), 12);
        var spin = transform.TransformDirection(new Vector3(
            Mathf.Clamp(1.6f - .18f * impulse.z, -3, 4.5f), side * .95f, side * 2.8f));
        StartCoroutine(Fall(player, velocity, spin, mount, frame, side));
    }

    // Match the Blender seat and current pedal phase on release and remount.
    // The walking skeleton's origin is at the soles, not the saddle.
    internal void SeatPose(TrafficVehicle mount, float amount)
    {
        bool scooter = mount.scooter;
        float lean = scooter ? 24f : mount.electric ? 20f : 22f;
        Vector3 seat = scooter ? new Vector3(0,.955f,-.22f) : new Vector3(0,1.05f,-.25f);
        model.localRotation = Quaternion.Euler(lean * amount,0,0);
        var hip = Vector3.up * .885f;
        model.localPosition = Vector3.Lerp(hip, seat, amount) - model.localRotation * hip;
        head.localRotation = Quaternion.Euler((-lean - 6f)*amount,0,0);
        armL.localRotation = Quaternion.Euler(-65*amount,0,-10*amount);
        armR.localRotation = Quaternion.Euler(-65*amount,0,10*amount);
        foreL.localRotation = foreR.localRotation = Quaternion.Euler(-36*amount,0,0);

        void Leg(int i, Transform thigh, Transform shin, Transform foot)
        {
            float upper = scooter ? -86 : Mathf.DeltaAngle(0, mount.thighs[i].localEulerAngles.x);
            float knee = scooter ? 95 : Mathf.DeltaAngle(0, mount.shins[i].localEulerAngles.x);
            float spread = (i == 0 ? -1 : 1) * (11f + 24f * Mathf.Sin(amount*Mathf.PI));
            thigh.localRotation = Quaternion.Euler((upper - lean)*amount,spread*amount,0);
            shin.localRotation = Quaternion.Euler(knee*amount,0,0);
            foot.localRotation = Quaternion.Euler(-(upper+knee)*amount,0,0);
        }
        Leg(0,legL,shinL,footL);
        Leg(1,legR,shinR,footR);
    }
}
