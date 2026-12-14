using UnityEngine;

/// <summary>World-space stops on the inbound side of the road, in driving order.</summary>
public static class DeliveryRoute
{
    static Vector3 P(float x, float z) => new(x, 0, z);
    // engBuilding frame. The loading bay runs along the north kerb at z=302.
    static readonly Quaternion EngineeringRotation = Quaternion.Euler(0, 20, 0);
    static Vector3 Engineering(float x, float z) => P(260.3725f, 463.3443f) + EngineeringRotation * P(x, z);
    static readonly Vector3[][] Routes = {
        new[] { P(20.4f,-236.4f), P(7,-230), P(7,148), P(10.69f,170.59f),
            P(18.16f,176.41f), P(23.53f,179.21f), P(27.69f,185.15f) },
        // ends in the middle of the avenue's northbound carriageway (b 3.75, between the centre line and the bike lane)
        new[] { P(27.69f,185.15f), P(28.54f,189.94f), P(27.69f,194.73f), P(26.64f,206.82f),
            P(43.74f,253.80f), P(55.37f,285.75f), P(88.20f,375.96f), P(99.15f,406.03f), P(106.96f,432.98f) },
        // At the opening in the planted strips, turn left into EngNorth,
        // follow the westbound lane past the bays, then pull into the yellow box.
        new[] { P(106.96f,432.98f), P(131.13f,493.89f), P(142.95f,498.90f),
            P(189.94f,481.80f), P(230.34f,467.09f), P(258.18f,457.33f), P(271.43f,453.09f),
            P(310.82f,460.04f), P(350.22f,466.99f), P(379.76f,472.20f), P(388.96f,474.54f), P(395.16f,478.14f),
            P(399.14f,484.14f), Engineering(123.32f,287f), Engineering(122.5f,291.5f),
            Engineering(120f,295.5f), Engineering(116f,297.7f), Engineering(111f,298.25f),
            Engineering(83f,298.25f), Engineering(78.5f,299.5f),
            Engineering((DeliveryRules.LoadingStart + DeliveryRules.LoadingEnd)*.5f,302f - DeliveryRules.LoadingWidth*.5f) }
    };
    public static Vector3[] Points => Routes[GameProgress.Level - 1];
    public static Vector3 Goal => Points[Points.Length - 1];
    public static bool LoadingBay => GameProgress.Level == 3;
    public static Quaternion FinishRotation => LoadingBay ? EngineeringRotation : Quaternion.identity;
    public static float Radius => DeliveryRules.ForStage(GameProgress.Level).FinishRadius;
    public static float HalfLength => LoadingBay ? (DeliveryRules.LoadingEnd - DeliveryRules.LoadingStart)*.5f : Radius;

    public static bool Contains(Vector3 position)
    {
        var delta = position - Goal;
        if (!LoadingBay) return delta.x*delta.x + delta.z*delta.z <= Radius*Radius;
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
