using UnityEngine;

// The delivery encounters' actors (DeliveryEventActor) ride their own scripted paths outside this simulation, and the
// stage-3 slow bicycle packs ride right where traffic does on 工學院東路. Neither side used to see the other, so packs
// rode through cars (reported 2026/12/19: 腳踏車 NPC 穿模在車裡). Here traffic brakes for an actor in its path, an encounter
// vehicle keeps behind traffic going its way, and neither starts inside the other (a pack bicycle on a car, a car spawned
// onto a pack).
public partial class TrafficSystem
{
    // braking for the encounter actors ahead in our path (a pack ahead in the lane, a vehicle or a person crossing)
    float EventActorStop(Car c, float v0)
    {
        var actors = DeliveryEventActor.Active;
        float acc = 1000f;
        for (int i = 0; i < actors.Count; i++)
        {
            var a = actors[i];
            if (!a) continue;
            acc = Mathf.Min(acc, Probe(c, v0, a.Position, a.Heading, a.Speed, a.HalfLength, a.HalfWidth));
        }
        return acc;
    }

    /// <summary>The fastest an encounter vehicle at <paramref name="p"/> heading <paramref name="f"/> may go and not ride
    /// into traffic (float.MaxValue: nothing in its way): <paramref name="followGap"/> behind traffic going its way, and
    /// waiting for a vehicle crossing its path that isn't giving way to it (one that is, a car with this actor ahead of
    /// its nose, brakes in EventActorStop: so the two never wait for each other).</summary>
    internal float FollowSpeedBehindTraffic(Vector3 p, Vector3 f, float halfLen, float halfW, float look, float followGap)
    {
        float best = float.MaxValue;
        for (int i = 0; i < cars.Length; i++)
        {
            var c = cars[i];
            if (!c.active || c.lunch != Lunch.None) continue;
            float cos = f.x * c.fwd.x + f.z * c.fwd.z;
            if (cos >= .5f)
                best = Mathf.Min(best, DeliveryEventActor.FollowLimit(p, f, halfLen, halfW, c.pos, c.fwd, c.halfLen, c.halfW,
                    c.speed, look, followGap));
            else if (cos > -.5f && !GivesWay(c, p, f, halfLen, halfW))
                best = Mathf.Min(best, CrossingLimit(c, p, f, halfLen, halfW, look, followGap));
        }
        return best;
    }

    // c has an actor (centre p, heading f) ahead of its nose, in its way: it brakes for it (Probe's test)
    static bool GivesWay(Car c, Vector3 p, Vector3 f, float hl, float hw)
    {
        float rx = p.x - c.pos.x, rz = p.z - c.pos.z;
        float ahead = rx * c.fwd.x + rz * c.fwd.z;
        if (ahead <= 0f || ahead > 8f + c.speed * 3f + c.halfLen + hl) return false;
        float cosA = Mathf.Abs(f.x * c.fwd.x + f.z * c.fwd.z), sinA = Mathf.Abs(f.x * c.fwd.z - f.z * c.fwd.x);
        return Mathf.Abs(rx * c.fwd.z - rz * c.fwd.x) <= c.halfW + sinA * hl + cosA * hw + .3f;
    }

    // a vehicle across the actor's path ahead: stop followGap short of it until it has gone by
    static float CrossingLimit(Car c, Vector3 p, Vector3 f, float hl, float hw, float look, float followGap)
    {
        float rx = c.pos.x - p.x, rz = c.pos.z - p.z;
        float cos = Mathf.Abs(f.x * c.fwd.x + f.z * c.fwd.z), sin = Mathf.Abs(f.x * c.fwd.z - f.z * c.fwd.x);
        float along = rx * f.x + rz * f.z, reach = c.halfLen * cos + c.halfW * sin;
        if (along + reach <= 0f) return float.MaxValue;   // behind us
        if (Mathf.Abs(rx * f.z - rz * f.x) > hw + c.halfLen * sin + c.halfW * cos + .2f) return float.MaxValue;
        float gap = along - reach - hl;
        if (gap > look) return float.MaxValue;
        return Mathf.Max(0f, (gap - followGap) * 1.2f);
    }

    // spawning a vehicle at `at`: none of the encounter actors within `radius` (out of sight they still count: the pack
    // rides on into view)
    static bool EventActorNear(Vector3 at, float radius)
    {
        var actors = DeliveryEventActor.Active;
        for (int i = 0; i < actors.Count; i++)
        {
            var a = actors[i];
            if (a && FlatDist(a.Position, at) < radius + a.HalfLength) return true;
        }
        return false;
    }

    /// <summary>Whether a traffic vehicle on the road stands within <paramref name="margin"/> of this footprint.</summary>
    internal bool TrafficVehicleOverlaps(Vector3 p, Vector3 f, float halfLen, float halfW, float margin)
    {
        for (int i = 0; i < cars.Length; i++)
        {
            var c = cars[i];
            if (!c.active || c.lunch != Lunch.None) continue;
            if (BoxesOverlap(p, f, halfLen + margin, halfW + margin, c.pos, c.fwd, c.halfLen, c.halfW)) return true;
        }
        return false;
    }

    // two flat boxes (centre, unit heading, half length, half width) overlap: separating axis test on their four sides
    internal static bool BoxesOverlap(Vector3 pa, Vector3 fa, float hla, float hwa, Vector3 pb, Vector3 fb, float hlb, float hwb)
    {
        float dx = pb.x - pa.x, dz = pb.z - pa.z;
        for (int axis = 0; axis < 4; axis++)
        {
            Vector3 u = axis switch { 0 => fa, 1 => new Vector3(fa.z, 0f, -fa.x), 2 => fb, _ => new Vector3(fb.z, 0f, -fb.x) };
            float ra = hla * Mathf.Abs(fa.x * u.x + fa.z * u.z) + hwa * Mathf.Abs(fa.z * u.x - fa.x * u.z);
            float rb = hlb * Mathf.Abs(fb.x * u.x + fb.z * u.z) + hwb * Mathf.Abs(fb.z * u.x - fb.x * u.z);
            if (Mathf.Abs(dx * u.x + dz * u.z) > ra + rb) return false;
        }
        return true;
    }
}
