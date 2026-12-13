using UnityEngine;

/// <summary>World-space stops on the inbound side of the road, in driving order.</summary>
public static class DeliveryRoute
{
    static Vector3 P(float x, float z) => new(x, 0, z);
    static readonly Vector3[][] Routes = {
        new[] { P(20.4f,-236.4f), P(7,-230), P(7,148), P(10.69f,170.59f),
            P(18.16f,176.41f), P(23.53f,179.21f), P(27.69f,185.15f) },
        // ends in the middle of the avenue's northbound carriageway (b 3.75, between the centre line and the bike lane)
        new[] { P(27.69f,185.15f), P(28.54f,189.94f), P(27.69f,194.73f), P(26.64f,206.82f),
            P(43.74f,253.80f), P(55.37f,285.75f), P(88.20f,375.96f), P(99.15f,406.03f), P(106.96f,432.98f) },
        // past the end of the crossroad's east arm into the engineering area (Ting's engBuilding roads): the south road's
        // right lane, left into the east road, north to 資工館 (the 資工館 sign on 工學院一館, model frame z 347); the stop
        // is the middle of the road between the two planted strips
        new[] { P(106.96f,432.98f), P(131.13f,493.89f), P(142.95f,498.90f),
            P(189.94f,481.80f), P(230.34f,467.09f), P(258.18f,457.33f), P(271.43f,453.09f),
            P(310.82f,460.04f), P(350.22f,466.99f), P(379.76f,472.20f), P(388.96f,474.54f), P(395.16f,478.14f),
            P(399.14f,484.14f), P(489.09f,731.28f), P(492.90f,748.30f) }
    };
    public static Vector3[] Points => Routes[GameProgress.Level - 1];
    public static Vector3 Goal => Points[Points.Length - 1];
    // The finish circle spans one road there: the roundabout's ring road (5.25 m), the avenue's northbound
    // carriageway (7.5 m), the 9 m road between the planted strips at 資工館.
    public static float Radius => GameProgress.Level == 1 ? 2.6f : GameProgress.Level == 2 ? 3.75f : 4.5f;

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
