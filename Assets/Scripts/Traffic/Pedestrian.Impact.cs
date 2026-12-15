using System.Collections;
using UnityEngine;

public partial class Pedestrian
{
    // Only struck pedestrians need a physics rig. Keep the original skinned bones and
    // kinematic path root separate from the solver, including when a walker is recycled.
    public bool Reacting => parts != null;
    Part[] parts;
    GameObject rig;

    struct Part
    {
        public Transform bone;
        public Rigidbody body;
        public Quaternion pose;
    }

    public bool ReactToBike(MotorcycleController bike)
    {
        if (Reacting || !bike || !isActiveAndEnabled) return false;
        Vector3 velocity = bike.GetComponent<Rigidbody>().linearVelocity;
        velocity.y = 0;
        float speed = velocity.magnitude;
        if (speed < 1.1f) return false; // a walker brushing a parked bike
        Vector3 forward = velocity / speed;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        float side = Mathf.Clamp(Vector3.Dot(transform.position - bike.transform.position, right) / .55f, -1, 1);
        // A centred hit rolls off the front towards the walker's leading side.
        // Keep a sideways component so the trailing legs clear the moving scooter.
        float crossing = Vector3.Dot(transform.forward, right);
        float deflect = Mathf.Abs(side) < .12f ? Mathf.Sign(crossing) : Mathf.Sign(side);
        float lateral = deflect * Mathf.Max(.46f, Mathf.Abs(side) * 1.4f);
        Vector3 direction = (forward + right * lateral).normalized;
        float transfer = Mathf.Min(18f, speed * (1f - .55f * side * side));
        // At low speeds the feet lag behind the hips. Faster hits lift the whole body.
        float lift = Mathf.Clamp((transfer - 5f) * .32f, 0, 3.8f);
        Vector3 impulse = direction * (.45f * transfer) + Vector3.up * lift;
        Vector3 spin = Vector3.Cross(Vector3.up, direction) * Mathf.Clamp(transfer * .36f, 1.9f, 5.3f)
                     + Vector3.up * (side * 2f);
        StartCoroutine(Fall(bike.GetComponent<CapsuleCollider>(), impulse, spin));
        return true;
    }

    // Build joints in the bind pose, then start simulation from the current stride.
    // Joint axes follow the model's local right axis (knees and elbows bend opposite ways).
    void BuildRig(Collider bike, Vector3 impulse, Vector3 spin, Collider frame)
    {
        rig = new GameObject("Pedestrian impact");
        parts = new Part[10];
        float scale = transform.lossyScale.y;
        int count = 0;
        Rigidbody Link(Transform bone, Vector3 centre, float length, float radius, float mass,
            Rigidbody parent, float low, float high, float swingLimit)
        {
            var go = new GameObject(bone.name);
            var pose = bone.localRotation;
            bone.localRotation = Quaternion.identity;
            go.transform.SetParent(rig.transform, false);
            go.transform.SetPositionAndRotation(bone.position, bone.rotation);
            var capsule = go.AddComponent<CapsuleCollider>();
            capsule.center = centre * scale;
            capsule.radius = radius * scale;
            capsule.height = length * scale;
            Physics.IgnoreCollision(capsule, bike);
            // The seated pose starts astride the frame. Do not let overlapping
            // colliders launch the rider before the initial impulse is applied.
            if (frame) Physics.IgnoreCollision(capsule, frame);
            var body = go.AddComponent<Rigidbody>();
            body.mass = mass;
            body.solverIterations = 12;
            body.angularDamping = 1.5f;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            if (parent)
            {
                var joint = go.AddComponent<CharacterJoint>();
                joint.connectedBody = parent;
                joint.axis = Vector3.right;
                joint.swingAxis = Vector3.forward;
                joint.lowTwistLimit = new SoftJointLimit { limit = low };
                joint.highTwistLimit = new SoftJointLimit { limit = high };
                joint.swing1Limit = new SoftJointLimit { limit = swingLimit };
                joint.swing2Limit = new SoftJointLimit { limit = swingLimit };
                joint.enableProjection = true;
                joint.projectionDistance = .035f;
            }
            parts[count++] = new Part { bone = bone, body = body, pose = pose };
            return body;
        }

        var torso = Link(model, Vector3.up * 1.13f, .74f, .175f, 30, null, 0, 0, 0);
        Link(head, Vector3.up * .106f, .29f, .124f, 5, torso, -30, 38, 30);
        void Limbs(Transform leg, Transform shin, Transform arm, Transform fore)
        {
            var thigh = Link(leg, Vector3.down * .2f, .436f, .085f, 8, torso, -96, 30, 36);
            Link(shin, Vector3.down * .22f, .46f, .068f, 4, thigh, -5, 125, 6);
            var upper = Link(arm, Vector3.down * .14f, .31f, .058f, 3, torso, -105, 54, 70);
            Link(fore, Vector3.down * .16f, .35f, .048f, 2, upper, -130, 5, 8);
        }
        Limbs(legL, shinL, armL, foreL);
        Limbs(legR, shinR, armR, foreR);

        foreach (var part in parts)
        {
            part.bone.localRotation = part.pose;
            part.body.position = part.bone.position;
            part.body.rotation = part.bone.rotation;
            bool lowerLeg = part.bone == shinL || part.bone == shinR;
            part.body.linearVelocity = lowerLeg && !frame ? impulse * .72f : impulse;
            part.body.angularVelocity = spin;
        }
    }

    IEnumerator Fall(Collider bike, Vector3 impulse, Vector3 spin, TrafficVehicle mount = null,
        Collider frame = null, float side = 0)
    {
        Vector3 pathPoint = transform.position;
        Quaternion facing = transform.rotation;
        BuildRig(bike, impulse, spin, frame);
        float scale = transform.lossyScale.y;
        Vector3 hip = Vector3.up * (.885f * scale);
        var torso = parts[0].body;
        for (float elapsed = 0; elapsed < 4; elapsed += Time.deltaTime)
        {
            yield return null;
            Vector3 pelvis = torso.position + torso.rotation * hip;
            transform.position = new Vector3(pelvis.x, pathPoint.y, pelvis.z);
            model.position = torso.position;
            foreach (var part in parts) part.bone.rotation = part.body.rotation;
            if (frame && elapsed > .3f)
            {
                foreach (var part in parts)
                {
                    var shape = part.body.GetComponent<Collider>();
                    if (!shape.bounds.Intersects(frame.bounds)) Physics.IgnoreCollision(shape, frame, false);
                }
                frame = null;
            }
            if (elapsed > 1.65f && torso.linearVelocity.sqrMagnitude < .1f) break;
        }

        // Blend from the final physics pose through a crouch. Stand at the landing
        // point, then walk back to the paused route instead of snapping to it.
        rig.SetActive(false);
        Destroy(rig);
        rig = null;
        Vector3 landing = GroundAt(transform.position);
        Vector3 startHip = model.position + model.rotation * hip;
        var leftFoot = footL.localRotation;
        var rightFoot = footR.localRotation;
        for (int i = 0; i < parts.Length; i++) parts[i].pose = parts[i].bone.localRotation;
        transform.position = landing;
        for (float elapsed = 0; elapsed < 1.35f; elapsed += Time.deltaTime)
        {
            float sit = Mathf.SmoothStep(0, 1, elapsed / .8f);
            float rise = Mathf.SmoothStep(0, 1, (elapsed - .8f) / .55f);
            foreach (var part in parts)
            {
                var bone = part.bone;
                float bend = bone == model ? 25 : bone == legL || bone == legR ? -85 :
                    bone == shinL || bone == shinR ? 94 : bone == foreL || bone == foreR ? -42 :
                    bone == armL || bone == armR ? -31 : 0;
                bone.localRotation = Quaternion.Slerp(part.pose, Quaternion.Euler(bend * (1-rise), 0, 0), sit);
            }
            var ankle = Quaternion.Euler(-34 * (1-rise), 0, 0);
            footL.localRotation = Quaternion.Slerp(leftFoot, ankle, sit);
            footR.localRotation = Quaternion.Slerp(rightFoot, ankle, sit);
            model.position = Vector3.Lerp(startHip, landing + hip * .69f, sit) - model.rotation * hip;
            // Ankle pivots are 10.5 cm above the sole in the bind pose.
            float sole = Mathf.Min(footL.position.y, footR.position.y) - .105f * scale;
            float correction = landing.y - sole;
            model.position += Vector3.up * (correction > 0 ? correction : correction * sit);
            yield return null;
        }

        ResetPose();
        if (mount)
        {
            while (mount.Sliding) yield return null;
            // Approach the fallen frame from the nearest side, clear of the wheels.
            var delta = transform.position - mount.visual.position;
            float approach = Vector3.Dot(delta, mount.transform.right);
            float sign = Mathf.Abs(approach) < .05f ? -side : Mathf.Sign(approach);
            pathPoint = mount.visual.position + mount.transform.right * (sign * .58f);
            pathPoint.y = mount.transform.position.y;
            pathPoint = GroundAt(pathPoint);
        }
        Vector3 back = pathPoint - transform.position;
        back.y = 0;
        if (back.sqrMagnitude > .01f)
        {
            var heading = Quaternion.LookRotation(back);
            float distance = back.magnitude;
            for (float walked = 0; walked < distance; walked += Time.deltaTime * 1.65f)
            {
                transform.position = GroundAt(Vector3.Lerp(landing, pathPoint, walked / distance));
                transform.rotation = Quaternion.RotateTowards(transform.rotation, heading, Time.deltaTime * 320);
                Animate(1.65f, Time.deltaTime);
                yield return null;
            }
        }
        transform.position = pathPoint;
        while (Quaternion.Angle(transform.rotation, facing) > 1)
        {
            transform.rotation = Quaternion.RotateTowards(transform.rotation, facing, Time.deltaTime * 320);
            Animate(0, Time.deltaTime);
            yield return null;
        }
        transform.rotation = facing;
        parts = null;
    }

    static Vector3 GroundAt(Vector3 point)
    {
        if (Physics.Raycast(point + Vector3.up * .55f, Vector3.down, out var hit, 1.6f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !hit.rigidbody)
            point.y = hit.point.y;
        return point;
    }

    void ResetPose()
    {
        foreach (var part in parts) part.bone.localRotation = Quaternion.identity;
        footL.localRotation = footR.localRotation = Quaternion.identity;
        model.localPosition = Vector3.zero;
        swing = 0;
    }

    void OnDisable()
    {
        if (!Reacting) return;
        StopAllCoroutines();
        if (rig) Destroy(rig);
        ResetPose();
        parts = null;
    }
}
