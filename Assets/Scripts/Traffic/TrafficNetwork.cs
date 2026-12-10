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
    }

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

    public Segment[] segments = new Segment[0];
    public Node[] nodes = new Node[0];
    public Crosswalk[] crosswalks = new Crosswalk[0];
    public PedNode[] pedNodes = new PedNode[0];
    public PedEdge[] pedEdges = new PedEdge[0];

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
