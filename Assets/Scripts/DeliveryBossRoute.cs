using System.Collections.Generic;
using UnityEngine;

/// <summary>The final delivery uses both halves of the CSIE road, with turnarounds at existing gaps.</summary>
internal sealed class DeliveryBossRoute
{
    const float Center = 121.05f, Offset = 2.43f;
    public readonly Vector3[] Points;
    readonly float[] distances;
    public float Total => distances[^1];
    public float First { get; }
    public float Second { get; }
    public float Crossing { get; }
    public float Shortcut { get; }
    public float NorthTurn { get; }
    public float SouthTurn { get; }
    public float Finish => Total;

    public DeliveryBossRoute(Transform campus)
    {
        var points = new List<Vector3>();
        var routeDistances = new List<float>();
        void Add(float x, float z)
        {
            Vector3 p = DeliveryStory.Ground(campus.TransformPoint(new Vector3(x,0,z)));
            routeDistances.Add(points.Count == 0 ? 0 : routeDistances[^1]+Vector3.Distance(points[^1],p));
            points.Add(p);
        }
        void Turn(float z, int sign)
        {
            for (int i=0;i<=14;i++)
            {
                float theta = Mathf.PI * i/14;
                Add(Center+sign*Offset*Mathf.Cos(theta),z+sign*Offset*Mathf.Sin(theta));
            }
        }
        Add(Center+Offset,347);
        Turn(375.5f,1);
        NorthTurn = routeDistances[points.Count-8];
        Add(Center-Offset,344);
        First = routeDistances[^1];
        Add(Center-Offset,196);
        Shortcut = routeDistances[^1];
        Turn(181.5f,-1);
        SouthTurn = routeDistances[points.Count-8];
        Add(Center+Offset,215);
        Second = routeDistances[^1];
        Add(Center+Offset,282);
        Crossing = routeDistances[^1];
        Add(Center+Offset,347.6f);
        Points = points.ToArray();
        distances = routeDistances.ToArray();
    }

    public Vector3 At(float along, out Vector3 heading)
    {
        along = Mathf.Clamp(along,0,Total);
        int i = 1;
        while (i < Points.Length-1 && along > distances[i]) i++;
        Vector3 a = Points[i-1], b = Points[i];
        heading = new Vector3(b.x-a.x,0,b.z-a.z).normalized;
        return Vector3.Lerp(a,b,Mathf.InverseLerp(distances[i-1],distances[i],along));
    }

    public float Project(Vector3 position,float min,float max,out float error)
    {
        float result = min;
        error = float.PositiveInfinity;
        position.y = 0;
        for (int i=1;i<Points.Length;i++)
        {
            if (distances[i-1] > max || distances[i] < min) continue;
            Vector3 a = Points[i-1], b = Points[i];
            a.y = b.y = 0;
            float span = distances[i]-distances[i-1];
            Vector3 d = b-a;
            float t = Mathf.Clamp(Vector3.Dot(position-a,d)/Mathf.Max(.0001f,d.sqrMagnitude),
                Mathf.Clamp01((min-distances[i-1])/span),Mathf.Clamp01((max-distances[i-1])/span));
            float gap = (position-a-d*t).sqrMagnitude;
            if (gap >= error) continue;
            error = gap;
            result = distances[i-1]+span*t;
        }
        return result;
    }
}
