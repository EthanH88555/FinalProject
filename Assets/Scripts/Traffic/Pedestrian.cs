using UnityEngine;

/// <summary>
/// One NPC pedestrian (made by Tools → 交通 → 建立車流與行人). TrafficSystem moves it; this swings the arms and legs,
/// bends the knees and elbows and lets the body dip as the legs spread, so the feet stay on the ground.
/// The pivot is between the feet, facing +z.
/// </summary>
public partial class Pedestrian : MonoBehaviour
{
    public Transform legL, legR, armL, armR;
    public Transform shinL, shinR, foreL, foreR;   // knees and elbows (children of the legs / arms)
    public Transform model;                        // the whole body: dips as the legs spread
    public GameObject hairLong;
    public TrafficColorSlot[] colorSlots = new TrafficColorSlot[0];

    public Transform footL, footR, head;
    const float Stance = .56f;
    float cycle, swing, rhythm, stride, idle, gaze, gazeTime;
    bool ready;

    void Awake()
    {
        // Both modes use the actual bike capsule. A kinematic pedestrian must not stop it like a wall.
        GetComponent<CapsuleCollider>().isTrigger = true;
    }

    void OnTriggerEnter(Collider other)
    {
        if (Reacting || PauseMenu.IsPaused || DeliveryRun.ShouldFreezeGameplay ||
            !other.attachedRigidbody || !other.attachedRigidbody.TryGetComponent<MotorcycleController>(out var bike)) return;
        // Scripted crossings own their one-shot hit and treasure yield state.
        if (TryGetComponent<DeliveryEventActor>(out _)) return;
        if (GameMode.IsFree)
        {
            if (!ReactToBike(bike)) return;
            bike.ApplyDeliverySlow(DeliveryRules.Impact(HitKind.Pedestrian).SlowFraction);
            bike.PlayDeliveryHitFeedback();
        }
        else if (DeliveryRun.Instance) DeliveryRun.Instance.ResolveHit(HitKind.Pedestrian, transform);
    }

    // The planted foot travels backwards in local space at walking speed. During
    // swing, lift the heel and bring the ankle through before the next contact.
    public void Animate(float speed, float dt)
    {
        if (dt <= 0) return;
        if (!ready)
        {
            // Decorrelate gait without consuming the traffic generator's random stream.
            float seed = Mathf.Repeat((GetEntityId().GetHashCode() & 1023) * .0137f, 1f);
            cycle = seed;
            rhythm = .92f + .16f * seed;
            idle = seed * 6.28f;
            stride = 1.12f;
            ready = true;
        }
        float localSpeed = Mathf.Max(0,speed) / transform.localScale.y;
        float blend = 1f - Mathf.Exp(-10f*dt);
        swing = Mathf.MoveTowards(swing, localSpeed > .08f ? 1f : 0f, dt*5f);
        stride = Mathf.Lerp(stride, Mathf.Clamp(.78f + localSpeed*.31f, .85f, 1.42f)*rhythm, blend);
        cycle = Mathf.Repeat(cycle + dt*localSpeed/stride, 1f);
        idle += dt * rhythm;
        float phase = cycle * (2*Mathf.PI);
        float forward = Mathf.Cos(phase);
        float weight = Mathf.Sin(phase);
        float idleWeight = Mathf.Sin(idle*1.55f) * (1-swing);
        float reach = stride * Stance * .5f;
        float drop = (.014f + reach*reach * .57f * forward*forward) * swing;
        model.localPosition = new Vector3(-.022f*weight*swing + .01f*idleWeight,-drop,0);
        PlaceFoot(legL,shinL,footL,cycle,drop);
        PlaceFoot(legR,shinR,footR,Mathf.Repeat(cycle+.5f,1f),drop);

        float arm = 19f*forward*swing;
        armL.localRotation = Quaternion.Euler(arm + idleWeight,0,-3);
        armR.localRotation = Quaternion.Euler(-arm - idleWeight,0,3);
        foreL.localRotation = Quaternion.Euler(-10f - Mathf.Max(-arm,0)*.88f,0,0);
        foreR.localRotation = Quaternion.Euler(-10f - Mathf.Max(arm,0)*.88f,0,0);
        // Small, staggered glances while queuing. Keep eye level steady during a stride.
        gazeTime -= dt;
        if (gazeTime <= 0)
        {
            gazeTime = 2.8f + 1.25f*Mathf.Sin(idle);
            gaze = 18f*Mathf.Sin(idle*2.3f);
        }
        var aim = Quaternion.Euler(3f+idleWeight*2, gaze*(1-.76f*swing), 1.6f*weight*swing);
        head.localRotation = Quaternion.Slerp(head.localRotation,aim,1f-Mathf.Exp(-4f*dt));
    }

    void PlaceFoot(Transform thigh, Transform shin, Transform foot, float t, float drop)
    {
        float u = Mathf.Clamp01((t-Stance)/(1-Stance));
        float lift = Mathf.Sin(u*Mathf.PI)*swing;
        float z = (t < Stance ? Stance*.5f-t : Stance*(Mathf.SmoothStep(0,1,u)-.5f))*stride*swing - .01f;
        float down = .78f - drop - lift*(.118f-.059f*u);
        // Rest bone directions follow the slightly flexed Blender bind pose.
        const float a=.41024f, b=.37078f;
        float d = Mathf.Min(a+b,Mathf.Sqrt(z*z+down*down));
        float hip = Mathf.Atan2(-z,down)-Mathf.Acos(Mathf.Clamp((a*a+d*d-b*b)/(2*a*d),-1,1));
        float knee = Mathf.Atan2(-z-a*Mathf.Sin(hip),down-a*Mathf.Cos(hip));
        float upperAngle=hip*Mathf.Rad2Deg+1.956f;
        float lowerAngle=knee*Mathf.Rad2Deg-3.711f;
        thigh.localRotation=Quaternion.AngleAxis(upperAngle,Vector3.right);
        shin.localRotation=Quaternion.AngleAxis(lowerAngle-upperAngle,Vector3.right);
        foot.localRotation=Quaternion.AngleAxis(lift*(24f-30f*u)-lowerAngle,Vector3.right);
    }
}
