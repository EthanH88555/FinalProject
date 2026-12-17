using System.Collections.Generic;
using UnityEngine;

public sealed partial class DeliveryLaneEnforcement
{
    static readonly Vector3 CampusOrigin = new(14.5f, 0, 189.9f);
    static readonly Vector3 Avenue = new(.3420201f, 0, .9396926f), Across = new(.9396926f, 0, -.3420201f);
    Transform engineering;
    Stroke[] networkStrokes = System.Array.Empty<Stroke>();
    float networkCheckLeft;
    bool networkWrong;
    Vector3 networkPosition;

    readonly struct Stroke
    {
        public readonly Vector3 a, b, direction;
        public readonly float lengthSq;
        public readonly bool connection;
        public Stroke(Vector3 from, Vector3 to, bool isConnection)
        {
            a = from; b = to;
            Vector3 delta = to - from; delta.y = 0;
            lengthSq = delta.sqrMagnitude;
            direction = delta.normalized;
            connection = isConnection;
        }
    }

    public void Configure(TrafficNetwork network, Transform engineeringFrame)
    {
        engineering = engineeringFrame;
        var strokes = new List<Stroke>();
        if (network && network.segments != null)
            foreach (var segment in network.segments)
            {
                if (segment?.p == null) continue;
                for (int i = 1; i < segment.p.Length; i++)
                {
                    var stroke = new Stroke(segment.p[i - 1], segment.p[i], segment.connection);
                    if (stroke.lengthSq > .001f) strokes.Add(stroke);
                }
            }
        networkStrokes = strokes.ToArray();
        networkCheckLeft = 0;
    }

    public static bool IsWrongLane(Vector3 position, Vector3 forward) =>
        TryKnownRoad(position, forward, out bool wrong) && wrong;

    static bool TryKnownRoad(Vector3 position, Vector3 forward, out bool wrong)
    {
        if (TryShennong(position, forward, out wrong)) return true;
        Vector3 delta = position - CampusOrigin;
        float a = Vector3.Dot(delta, Avenue), b = Vector3.Dot(delta, Across);
        float fa = Vector3.Dot(forward, Avenue), fb = Vector3.Dot(forward, Across);
        // Gate side road / campus crossroads: don't fine a player while turning through their junction.
        if ((Mathf.Abs(a - 48) <= 8 && Mathf.Abs(b) <= 14) ||
            (Mathf.Abs(a - 341) <= 12 && Mathf.Abs(b) <= 18)) { wrong = false; return true; }
        if (a >= 18 && a <= 532.05f && Mathf.Abs(b) <= 11.5f)
        {
            // Includes the entire raised bridge: ±7.5 m carriageway and its two cycle lanes.
            wrong = WrongDirection(b, fa);
            return true;
        }
        if (Mathf.Abs(a - 341) <= 9 && Mathf.Abs(b) <= 120)
        {
            wrong = WrongDirection(341 - a, fb); // +b eastbound keeps to the avenue's south side
            return true;
        }
        if (Mathf.Abs(a - 48) <= 5.5f && b >= -56 && b <= -12)
        {
            wrong = WrongDirection(48 - a, fb);
            return true;
        }
        float radius = Mathf.Sqrt(a * a + b * b);
        if (radius >= 11.55f && radius <= 17)
        {
            Vector3 counterClockwise = (-Across * a + Avenue * b).normalized;
            wrong = Vector3.Dot(forward, counterClockwise) < -.35f;
            return true;
        }
        wrong = false;
        return false;
    }

    static bool WrongDirection(float rightSide, float alongHeading) =>
        Mathf.Abs(rightSide) > .2f && alongHeading * Mathf.Sign(rightSide) < -.35f;

    bool QueryRoad(Vector3 position, Vector3 forward, float dt)
    {
        if (TryKnownRoad(position, forward, out bool wrong)) return wrong;
        if (engineering && TryEngineering(engineering.InverseTransformPoint(position),
            engineering.InverseTransformDirection(forward), out wrong)) return wrong;
        // Other district streets use the existing NPC lane directions, including the slanted Daxue Road.
        // This is read-only and throttled; it never rebuilds the traffic network.
        networkCheckLeft -= dt;
        if (networkCheckLeft > 0 && (position - networkPosition).sqrMagnitude < 16) return networkWrong;
        networkCheckLeft = .08f;
        networkPosition = position;
        float best = 2.2f * 2.2f;
        networkWrong = false;
        for (int i = 0; i < networkStrokes.Length; i++)
        {
            var stroke = networkStrokes[i];
            Vector3 delta = stroke.b - stroke.a, offset = position - stroke.a;
            delta.y = offset.y = 0;
            float t = Mathf.Clamp01(Vector3.Dot(offset, delta) / stroke.lengthSq);
            Vector3 nearest = Vector3.Lerp(stroke.a, stroke.b, t);
            if (Mathf.Abs(position.y - nearest.y) > 2) continue;
            Vector3 gap = position - nearest; gap.y = 0;
            float sq = gap.sqrMagnitude;
            if (sq >= best) continue;
            best = sq;
            networkWrong = !stroke.connection && Vector3.Dot(forward, stroke.direction) < -.35f;
        }
        return networkWrong;
    }

    sealed class EngineeringRoad
    {
        public Vector2[] path;
        public float half;
        public EngineeringRoad(float width, params (Vector2 p, float r)[] corners)
        {
            half = width;
            var points = new List<Vector2> { corners[0].p };
            // Same circular fillets as CampusAvenueBuilder.EngineeringMarkings. Widths are model-local metres.
            for (int i = 1; i + 1 < corners.Length; i++)
            {
                var (p, radius) = corners[i];
                Vector2 incoming = (p - corners[i - 1].p).normalized, outgoing = (corners[i + 1].p - p).normalized;
                float turn = Vector2.SignedAngle(incoming, outgoing) * Mathf.Deg2Rad;
                if (radius <= 0 || Mathf.Abs(turn) < .001f) { points.Add(p); continue; }
                Vector2 start = p - incoming * (radius * Mathf.Tan(Mathf.Abs(turn) / 2));
                Vector2 centre = start + new Vector2(-incoming.y, incoming.x) * (Mathf.Sign(turn) * radius);
                Vector2 from = start - centre;
                int steps = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(turn) * radius));
                for (int k = 0; k <= steps; k++)
                {
                    float angle = turn * k / steps;
                    points.Add(centre + new Vector2(from.x * Mathf.Cos(angle) - from.y * Mathf.Sin(angle),
                        from.x * Mathf.Sin(angle) + from.y * Mathf.Cos(angle)));
                }
            }
            points.Add(corners[^1].p);
            path = points.ToArray();
        }
    }

    static readonly EngineeringRoad[] EngineeringRoads =
    {
        new(9, (new(-17.5f, 0), 0), (new(19.5f, 0), 30), (new(121.05f, 58.6f), 20), (new(121.05f, 461.5f), 0)),
        new(7.5f, (new(0, 14.4f), 0), (new(0, 165), 0)),
        new(7.5f, (new(5, 193), 0), (new(5, 294.5f), 10), (new(107, 294.5f), 0)),
        new(7.5f, (new(23, 179.5f), 0), (new(107, 179.5f), 0)),
        new(7.5f, (new(135, 294.5f), 0), (new(189.5f, 294.5f), 0)),
    };

    public static bool IsEngineeringWrongLane(Vector3 position, Vector3 forward) =>
        TryEngineering(position, forward, out bool wrong) && wrong;

    static bool TryEngineering(Vector3 position, Vector3 forward, out bool wrong)
    {
        Vector2 p = new(position.x, position.z), f = new(forward.x, forward.z);
        // Side-road mouths: the real authoring tool omits the centre line here too.
        if ((p.x >= -13 && p.x <= 15 && p.y >= -9.5f && p.y <= 9.5f) ||
            Vector2.Distance(p, new(121.05f, 179.5f)) < 14 || Vector2.Distance(p, new(121.05f, 294.5f)) < 14 ||
            Vector2.Distance(p, new(5, 294.5f)) < 13) { wrong = false; return true; }
        float best = float.PositiveInfinity;
        bool found = false;
        wrong = false;
        foreach (var road in EngineeringRoads)
            for (int i = 1; i < road.path.Length; i++)
            {
                Vector2 start = road.path[i - 1], d = road.path[i] - start;
                float length = d.magnitude;
                if (length < .001f) continue;
                Vector2 direction = d / length;
                float along = Vector2.Dot(p - start, direction);
                if (along < -1 || along > length + 1) continue;
                Vector2 gap = p - (start + direction * Mathf.Clamp(along, 0, length));
                float distance = gap.sqrMagnitude;
                if (distance > road.half * road.half || distance >= best) continue;
                best = distance;
                found = true;
                float rightSide = Vector2.Dot(gap, new Vector2(direction.y, -direction.x));
                wrong = WrongDirection(rightSide, Vector2.Dot(f, direction));
            }
        return found;
    }
}
