using UnityEngine;

/// <summary>
/// The rider's arms, seen from the rider's eyes. The shoulders sit on the bike body (they lean with it),
/// the hands hold the grips (they turn with the handlebar), and a two-bone IK bends the elbows in between.
/// The right hand twists the throttle.
///
/// Built by Tools → 機車 → 建立騎士手臂 (Assets/Editor/RiderArmsBuilder.cs) inside PlayerMotorcycle.prefab.
/// </summary>
[DefaultExecutionOrder(120)]
public class RiderArms : MonoBehaviour
{
    [System.Serializable]
    public class Arm
    {
        public Transform shoulder;   // fixed point on the body
        public Transform wrist;      // child of the hand, which sits on the grip
        public Transform upperArm;   // pivot at the shoulder, +Y along the bone
        public Transform forearm;    // pivot at the elbow, +Y along the bone
        public float side = 1f;      // -1 left, +1 right: which way the elbow points
    }

    [SerializeField] MotorcycleController bike;
    [SerializeField] Arm left = new() { side = -1f };
    [SerializeField] Arm right = new() { side = 1f };
    [SerializeField] float upperArmLength = 0.4f;
    [SerializeField] float forearmLength = 0.4f;

    [Header("Elbow direction (bike space)")]
    [SerializeField] float elbowOut = 0.7f;
    [SerializeField] float elbowDown = 1f;
    [SerializeField] float elbowBack = 0.3f;

    [Header("Throttle")]
    [SerializeField] Transform throttleHand;     // right fist, rotated about the grip axis
    [SerializeField] float throttleTwist = 25f;  // degrees at full throttle

    float twist;

    void LateUpdate()
    {
        if (Time.deltaTime <= 0f) return;
        if (throttleHand != null && bike != null)
        {
            twist = Mathf.MoveTowards(twist, bike.Throttle01 * throttleTwist, 200f * Time.deltaTime);
            throttleHand.localRotation = Quaternion.Euler(-twist, 0f, 0f);
        }
        Pose();
    }

    // Solve after the throttle twist so the sleeve meets the wrist in this frame.
    public void Pose()
    {
        Solve(left);
        Solve(right);
    }

    void Solve(Arm arm)
    {
        if (arm.shoulder == null || arm.wrist == null || arm.upperArm == null || arm.forearm == null) return;

        float a = upperArmLength, b = forearmLength;
        Vector3 s = arm.shoulder.position;
        Vector3 w = arm.wrist.position;
        Vector3 toWrist = w - s;
        float d = toWrist.magnitude;
        if (d < 1e-4f) return;
        Vector3 dir = toWrist / d;

        // grip too far (handlebar turned all the way): the rider leans forward instead of the hand letting go
        float reach = (a + b) * 0.995f;
        if (d > reach)
        {
            s += dir * (d - reach);
            d = reach;
        }
        d = Mathf.Max(d, Mathf.Abs(a - b) + 1e-3f);

        // law of cosines: angle at the shoulder between the shoulder→wrist line and the upper arm
        float cosA = Mathf.Clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f);
        float sinA = Mathf.Sqrt(1f - cosA * cosA);

        Transform body = transform;
        Vector3 hint = body.right * (elbowOut * arm.side) - body.up * elbowDown - body.forward * elbowBack;
        Vector3 bend = Vector3.ProjectOnPlane(hint, dir);
        if (bend.sqrMagnitude < 1e-6f) bend = -body.up;
        bend.Normalize();

        Vector3 elbow = s + dir * (a * cosA) + bend * (a * sinA);

        // the arm pieces are round, so only the direction of each bone matters, not its twist
        arm.upperArm.SetPositionAndRotation(s, Quaternion.FromToRotation(Vector3.up, elbow - s));
        arm.forearm.SetPositionAndRotation(elbow, Quaternion.FromToRotation(Vector3.up, w - elbow));
    }
}
