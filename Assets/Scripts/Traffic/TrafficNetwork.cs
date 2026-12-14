using System;
using UnityEngine;

/// <summary>
/// The road and sidewalk graph the NPC traffic and pedestrians follow. Made by Tools → 交通 → 建立車流與行人
/// (Assets/Editor/TrafficBuilder.cs): don't edit the asset by hand, change the road table in the builder and run it again.
///
/// Vehicles: every lane between two junctions is a segment, and so is every way through a junction (a "connection",
/// from the end of one lane to the start of another). Lanes end at the stop line.
/// Pedestrians: sidewalk lines and crosswalks, as edges between nodes.
/// </summary>
public class TrafficNetwork : ScriptableObject
{
    public enum Turn { Straight, Right, Left, UTurn }

    [Serializable]
    public class Segment
    {
        public string name;
        public Vector3[] p;          // polyline (world)
        public float[] d;            // distance along it at each point
        public float length;
        public float speed;          // m/s, already lowered for tight curves
        public bool connection;
        public int[] next;           // lane: the connections leaving its end; connection: the lane it leads to
        public int node = -1;        // lane: the junction at its end (-1 = map edge); connection: its junction
        public int signalGroup = -1; // lane ending at a signal: 0 = main road (神農路), 1 = cross street
        public bool sink;            // lane runs off the map: vehicles leave here
        public int laneIndex, laneCount;  // lane: 0 = the inner lane (next to the centre line)
        public int rank;             // lane: how big the road is (5 大學路, 4 神農路, 3 裕農路／富農路, 2 三興路／公園路, 1 others)
        public Turn turn;            // connection
        public int level;            // connection: priority, 2 = main road straight / right, 1 = main road left, 0 = side street
        public int[] conflicts;      // connection: other connections of the same junction that cross or merge with it
        public float[] conflictS;    // where (distance along this one)
        public float[] conflictOtherS;  // where (distance along the other one)
        public int[] crosswalks;     // crosswalks this segment drives over
        public float[] crosswalkS;   // distance along it where the crosswalk begins (the near edge of the 4 m band)
        public float busy = 1f;      // how crowded it should be (the shop street out of the roundabout most)
        public bool noScooter;       // lane: scooters may not use it (the campus: 機車不能進校園)
        public float[] bikeShift;    // lane (per point, or null): how far right of their usual place bicycles ride here (the
                                     // campus avenue: in its cycle lanes, 進出校園的腳踏車只騎自行車道)
        public float[] bikeLeft;     // lane (per point, or null): the furthest left a bicycle's side may come, from the lane's
                                     // middle (NoBikeLeft: no limit) — a divider beside its cycle lane (the campus crossroad's
                                     // arms: 分隔島), which bicycles pass each other or go round things without crossing
    }

    public const float NoBikeLeft = -99f;

    [Serializable]
    public class Node
    {
        public string name;
        public Vector3 pos;
        public bool signal;          // run by the TrafficLightController standing here
    }

    [Serializable]
    public class Crosswalk
    {
        public string name;
        public Vector3 center;
        public int signalNode = -1;  // -1 = no signal: walk when the road is clear
        public int roadGroup;        // the road it crosses: 0 = main road (神農路), 1 = cross street
    }

    [Serializable]
    public class PedEdge
    {
        public bool freeOnly;        // extra sidewalks outside the delivery pedestrian plan
        public int a, b;             // nodes
        public Vector3[] p;          // polyline from a to b, heights from the ground
        public float[] d;
        public float length;
        public int crosswalk = -1;
        public float halfWidth = .9f;  // how far people spread from the line
        public Vector3 shopSide;     // storefronts this way (zero = none): people stop and look sometimes
        public float busy = 1f;      // how crowded it should be
    }

    [Serializable]
    public class PedNode
    {
        public Vector3 pos;
        public int[] edges;
    }

    /// <summary>
    /// Where a student rides up onto the sidewalk and leaves the bicycle while buying lunch (大吃: in the storefront band, in
    /// front of the shop, at right angles to the road). The ways in and out (curves through inPts / outPts, see PathPoint)
    /// clear the trees, lamps, planters and the scooters already parked along the kerb: straight up from the lane, or where
    /// the kerb is lined with parked scooters, through a gap between them and along the sidewalk.
    /// </summary>
    [Serializable]
    public class ParkSpot
    {
        public Vector3 pos;          // the middle of the bicycle, on the ground
        public Vector3 face;         // the way the bicycle points (into the shop)
        public int lane;             // the lane it is ridden in from and out to (the outer lane on that side)
        public float inS, outS;      // where along that lane it leaves it (inPts[0]), and comes back into it (outPts' last)
        public Vector3[] inPts;      // from the lane to pos
        public Vector3[] outPts;     // from pos − face × ParkBackUp (pushed back off the spot) to the lane
    }

    public float engineeringStart;  // distance along 圓環_進校園 where the narrower cycle lane begins
    public Segment[] segments = new Segment[0];
    public Node[] nodes = new Node[0];
    public Crosswalk[] crosswalks = new Crosswalk[0];
    public PedNode[] pedNodes = new PedNode[0];
    public PedEdge[] pedEdges = new PedEdge[0];
    public ParkSpot[] parkSpots = new ParkSpot[0];

    public const float ParkBackUp = 1.4f;   // leaving: first pushed back this far (still facing the shop)
    public const float ParkLaneLat = 1.1f;  // ridden in from / out to this far right of the outer lane's middle
    public const int ParkMaxPts = 8;

    /// <summary>
    /// The way a bicycle is ridden onto and off the sidewalk: a Catmull-Rom curve through p[0..n-1] (u = 0 … n−1), heading
    /// from `before` at the start and towards `after` at the end. The builder checks the same curve the bicycles follow.
    /// </summary>
    public static Vector3 PathPoint(Vector3[] p, int n, Vector3 before, Vector3 after, float u)
    {
        int i = Mathf.Clamp((int)u, 0, n - 2);
        float t = Mathf.Clamp01(u - i);
        Vector3 p0 = i > 0 ? p[i - 1] : before, p1 = p[i], p2 = p[i + 1], p3 = i + 2 < n ? p[i + 2] : after;
        float t2 = t * t, t3 = t2 * t;
        return .5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3);
    }

    /// <summary>Point and direction at distance s along a polyline (hint: index to start searching from, updated).</summary>
    // a value given per point (v, along with p's d) at distance s, near point hint
    public static float SampleValue(float[] v, float[] d, float s, int hint)
    {
        int n = d.Length;
        if (v == null || v.Length != n || n < 2) return 0f;
        if (s <= 0f) return v[0];
        if (s >= d[n - 1]) return v[n - 1];
        int i = Mathf.Clamp(hint, 0, n - 2);
        while (i > 0 && d[i] > s) i--;
        while (i < n - 2 && d[i + 1] < s) i++;
        float len = d[i + 1] - d[i];
        return Mathf.LerpUnclamped(v[i], v[i + 1], len > 1e-5f ? (s - d[i]) / len : 0f);
    }

    public static Vector3 Sample(Vector3[] p, float[] d, float s, ref int hint, out Vector3 dir)
    {
        int n = p.Length;
        if (s <= 0f) { hint = 0; dir = (p[1] - p[0]).normalized; return p[0]; }
        if (s >= d[n - 1]) { hint = n - 2; dir = (p[n - 1] - p[n - 2]).normalized; return p[n - 1]; }
        int i = Mathf.Clamp(hint, 0, n - 2);
        while (i > 0 && d[i] > s) i--;
        while (i < n - 2 && d[i + 1] < s) i++;
        hint = i;
        float len = d[i + 1] - d[i];
        float t = len > 1e-5f ? (s - d[i]) / len : 0f;
        dir = p[i + 1] - p[i];
        dir = dir.sqrMagnitude > 1e-8f ? dir.normalized : Vector3.forward;
        return Vector3.LerpUnclamped(p[i], p[i + 1], t);
    }
}
