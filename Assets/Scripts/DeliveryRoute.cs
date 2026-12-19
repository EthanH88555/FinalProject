using UnityEngine;

/// <summary>World-space stops on the inbound side of the road, in driving order.</summary>
public static class DeliveryRoute
{
    static Vector3 P(float x, float z) => new(x, 0, z);
    // Pickup: north on Shennong, right into 神農一街 and stop on its eastbound half in front of the a咖 door.
    // DeliveryStory.SetPickupStop moves the last point onto the actual storefront.
    static readonly Vector3[] ToPickup = { P(20.4f,-236.4f),P(7,-230),P(7,-9),P(10.5f,-3.2f),P(16,-2),P(35.9f,-5) };
    // Stage 2's original finish: the avenue's northbound carriageway by the 活動中心 (campus frame a 260, b 3.75),
    // where the graduate student also steps out.
    internal static readonly Vector3 GraduateStop = P(106.96f,432.98f);
    // The graduate's scene is shot where it was first designed (2026/12/15 plan): the right turn east at the crossroads
    // past the 活動中心, seen as if riding into it eastbound. Reaching GraduateStop starts it; the rider stays there and
    // stage 3 goes on from GraduateStop once it ends (2026/12/18, asked for).
    internal static readonly Vector3 GraduateScene = P(155.7f,494.2f);
    internal static readonly Vector3 Eastbound = new(.9396926f,0,-.3420201f);
    // engBuilding frame: the yellow loading box by the CSIE side door runs along the north road's kerb (z 302).
    static Quaternion engineeringRotation = Quaternion.Euler(0,20,0);
    /// <summary>Where the frog ending is staged, under the east-facing CSIE main entrance portico. Stage 3 itself ends in
    /// the side-door loading box; the ending stays at the main entrance (2026/12/19, asked for).</summary>
    public static Vector3 CsieEntrance { get; private set; }
    public static Vector3 CsieOutward { get; private set; } = Vector3.right;
    public static Vector3 CsieDoor => ToCsieDoor[^1];
    internal static Vector3 CsieWalkStart => ToCsieDoor[0];
    internal const float HandoffRadius = 1.55f;
    static readonly Vector3[] ToCsieDoor = new Vector3[6];
    static readonly Vector3[][] Routes = {
        // From the a咖 door: back west along 神農一街, right onto Shennong, then into the roundabout. The finish is
        // centred on the ring's lane divider (campus frame b 16) so it spans both roundabout lanes.
        new[] { P(35.9f,-5), P(28,2), P(16.7f,2), P(9.6f,4.6f), P(7,10), P(7,148), P(10.69f,170.59f),
            P(18.16f,176.41f), P(23.53f,179.21f), P(29.55f,184.48f) },
        // Over the bridge and up the avenue to the 活動中心; ends in the middle of the northbound carriageway.
        new[] { P(27.69f,185.15f), P(28.54f,189.94f), P(27.69f,194.73f), P(26.64f,206.82f),
            P(43.74f,253.80f), P(55.37f,285.75f), P(88.20f,375.96f), P(99.15f,406.03f), GraduateStop },
        // Right at the 活動中心 crossroads, past the end of its east arm into the engineering area (Ting's engBuilding
        // roads): the south road's right lane, left into the east road, left again at the north road, then along its
        // westbound lane into the yellow loading box by the CSIE side door. SetEngineeringGoal fills the engBuilding points.
        new[] { GraduateStop, P(131.13f,493.89f), P(142.95f,498.90f),
            P(189.94f,481.80f), P(230.34f,467.09f), P(258.18f,457.33f), P(271.43f,453.09f),
            P(310.82f,460.04f), P(350.22f,466.99f), P(379.76f,472.20f), P(388.96f,474.54f), P(395.16f,478.14f),
            P(399.14f,484.14f), default, default, default, default, default, default, default, default }
    };
    static readonly Vector2[] SideDoorApproach =
    {
        new(123.32f,287f), new(122.5f,291.5f), new(120f,295.5f), new(116f,297.7f), new(111f,298.25f),
        new(83f,298.25f), new(78.5f,299.5f),
        new((DeliveryRules.LoadingStart + DeliveryRules.LoadingEnd)*.5f,302f - DeliveryRules.LoadingWidth*.5f)
    };

    internal static void SetEngineeringGoal(Transform engineering)
    {
        engineeringRotation = engineering ? Quaternion.Euler(0,engineering.eulerAngles.y,0) : Quaternion.Euler(0,20,0);
        Vector3 Local(float x,float z)
        {
            var p = engineering ? engineering.TransformPoint(P(x,z)) :
                P(260.3725f,463.3443f) + Quaternion.Euler(0,20,0)*P(x,z);
            return P(p.x,p.z);
        }
        var facade = engineering ? engineering.Find("CCU_Engneering_Building1") : null;
        CsieEntrance = facade ? facade.TransformPoint(P(93.5f,28.5f)) : Local(105.6f,340.5f);
        float entranceZ = facade ? engineering.InverseTransformPoint(CsieEntrance).z : 340.5f;
        // The frog faces the east road in front of the portico.
        CsieOutward = Vector3.ProjectOnPlane(Local(123.32f,entranceZ) - CsieEntrance,Vector3.up).normalized;
        var stage3 = Routes[2];
        for (int i = 0; i < SideDoorApproach.Length; i++)
            stage3[stage3.Length - SideDoorApproach.Length + i] = Local(SideDoorApproach[i].x,SideDoorApproach[i].y);
        for (int i = 0; i < ToCsieDoor.Length; i++) ToCsieDoor[i] = CsieEntrance;
    }

    /// <summary>The pickup stop: on the road in front of the cafe door, clear of the storefront.</summary>
    internal static void SetPickupStop(Vector3 stop) => ToPickup[^1] = P(stop.x,stop.z);
    public static Vector3 PickupStop => ToPickup[^1];
    public static Vector3[] PointsFor(DeliveryPhase phase) => phase switch
    {
        DeliveryPhase.PickupRide => ToPickup,
        DeliveryPhase.FinalWalk => ToCsieDoor,
        _ => Points
    };

    internal static void SetDeliveryDeparture(Vector3 parking) => Routes[0][0] = P(parking.x,parking.z);

    public static Vector3[] Points => Routes[GameProgress.Level - 1];
    public static Vector3 Goal => Points[Points.Length - 1];
    /// <summary>Stage 3 ends with a handoff in the rectangular side-door loading box instead of a circle.</summary>
    public static bool HandoffZone => GameProgress.Level == 3;
    public static Quaternion FinishRotation => HandoffZone ? engineeringRotation : Quaternion.identity;
    // finish zone of the current stage (sizes and why: DeliveryRules): the circle's radius, or the box's half-width
    public static float Radius => DeliveryRules.ForStage(GameProgress.Level).FinishRadius;
    public static float HalfLength => HandoffZone ? (DeliveryRules.LoadingEnd - DeliveryRules.LoadingStart)*.5f : Radius;

    public static bool Contains(Vector3 position)
    {
        var delta = position - Goal;
        delta.y = 0;
        if (!HandoffZone) return delta.sqrMagnitude <= Radius*Radius;
        var local = Quaternion.Inverse(FinishRotation) * delta;
        return Mathf.Abs(local.x) <= HalfLength && Mathf.Abs(local.z) <= Radius;
    }

    // Project onto the current leg so a drop on a nearby cross street doesn't outrank one on the route.
    public static float Project(Vector3 position, out float distance)
    {
        position.y = 0;
        var path = Points;
        float best = float.PositiveInfinity, progress = 0, length = 0;
        for (int i = 1; i < path.Length; i++)
        {
            var d = path[i] - path[i - 1];
            float segment = d.magnitude;
            float t = Mathf.Clamp01(Vector3.Dot(position - path[i - 1], d) / d.sqrMagnitude);
            float error = (position - path[i - 1] - t * d).sqrMagnitude;
            if (error < best) { best = error; progress = length + t * segment; }
            length += segment;
        }
        distance = Mathf.Sqrt(best);
        return progress;
    }
}
