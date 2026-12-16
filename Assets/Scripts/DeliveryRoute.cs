using UnityEngine;

/// <summary>World-space stops on the inbound side of the road, in driving order.</summary>
public static class DeliveryRoute
{
    static Vector3 P(float x, float z) => new(x, 0, z);
    static readonly Vector3[] ToPickup = { P(20.4f,-236.4f),P(7,-230),P(7,-32),P(10.7f,-18) };
    internal static bool HasPickupParking { get; private set; }
    internal static readonly Vector3 GraduateStop = P(155.7f,494.2f);
    internal static readonly Vector3 Eastbound = new(.9396926f,0,-.3420201f);
    internal static Vector3 CsieEntrance { get; private set; }
    internal static Vector3 CsieOutward { get; private set; } = Vector3.back;
    static readonly Vector3[][] Routes = {
        new[] { P(10.7f,-18), P(7,-13), P(7,8), P(7,148), P(10.69f,170.59f),
            P(18.16f,176.41f), P(23.53f,179.21f), P(27.69f,185.15f) },
        // Continue past the bridge and turn east to meet the graduate student.
        new[] { P(27.69f,185.15f), P(28.54f,189.94f), P(27.69f,194.73f), P(26.64f,206.82f),
            P(43.74f,253.80f), P(55.37f,285.75f), P(88.20f,375.96f), P(99.15f,406.03f), P(106.96f,432.98f),
            P(131.13f,493.89f), P(142.95f,498.90f), GraduateStop },
        // past the end of the crossroad's east arm into the engineering area (Ting's engBuilding roads): the south road's
        // right lane, left into the east road, then straight to the CSIE main entrance.
        new[] { GraduateStop,
            P(189.94f,481.80f), P(230.34f,467.09f), P(258.18f,457.33f), P(271.43f,453.09f),
            P(310.82f,460.04f), P(350.22f,466.99f), P(379.76f,472.20f), P(388.96f,474.54f), P(395.16f,478.14f),
            P(399.14f,484.14f), Vector3.zero, Vector3.zero }
    };
    internal static void SetEngineeringGoal(Transform engineering)
    {
        Vector3 Local(float x,float z)
        {
            var p = engineering ? engineering.TransformPoint(P(x,z)) :
                P(260.3725f,463.3443f) + Quaternion.Euler(0,20,0)*P(x,z);
            return P(p.x,p.z);
        }
        // The east-facing portico with the 資工館 lettering, in CCU_Engneering_Building1's frame.
        var building = engineering ? engineering.Find("CCU_Engneering_Building1") : null;
        CsieEntrance = building ? building.TransformPoint(new Vector3(91.5f,0,28.5f)) : Local(103.6f,340.5f);
        float entranceZ = engineering ? engineering.InverseTransformPoint(CsieEntrance).z : 340.5f;
        CsieOutward = Vector3.ProjectOnPlane(Local(123.32f,entranceZ)-CsieEntrance,Vector3.up).normalized;
        Routes[2][^2] = Local(123.32f,287);
        Routes[2][^1] = Local(123.32f,entranceZ);
    }
    internal static void SetPickupParking(Vector3 parking, bool available)
    {
        ToPickup[^1] = parking;
        HasPickupParking = available;
    }
    internal static Vector3[] PointsFor(DeliveryPhase phase) => phase == DeliveryPhase.PickupRide ? ToPickup : Points;

    internal static void SetDeliveryDeparture(Vector3 parking)
    {
        Routes[0][0] = P(parking.x,parking.z);
        Routes[0][1] = P(7,Mathf.Min(5,parking.z+5));
    }
    public static Vector3[] Points => Routes[GameProgress.Level - 1];
    public static Vector3 Goal => Points[Points.Length - 1];
    // finish circle of the current stage (sizes and why: DeliveryRules)
    public static float Radius => DeliveryRules.ForStage(GameProgress.Level).FinishRadius;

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
