using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Tools → 地圖 → 檢查地圖邊界 / 重新產生自動邊界牆
///
/// Finds every place where the player could ride off the edge of the world, starting from the player's motorcycle:
/// the map is sampled on a 1 m grid from above (the top of whatever a ray hits; nothing hit = void), and flooded from
/// the motorcycle through cells it can ride between (height step ≤ 0.45 m, so kerbs and ramps pass, walls, buildings
/// and the invisible boundary walls block). A reachable cell next to void is a leak: the player would fall off there.
///
/// 重新產生自動邊界牆 removes the old scene group MapBoundary_Auto, floods again with the hand-placed walls only
/// (DistrictRoads/MapBoundary, the Daxue Rd end walls, the lake blockers …), traces the leak edges into lines,
/// straightens them (Douglas–Peucker) and puts an invisible 2 m thick, 8 m high BoxCollider on each line, then
/// checks again. Run it after every change to the map's extent (new ground, roads, areas): see AGENTS.md.
/// </summary>
public static class MapBoundaryBuilder
{
    const string GroupName = "MapBoundary_Auto";
    const float Cell = 1f;          // grid step (m)
    const float StepUp = .45f;      // the largest height step the motorcycle can ride over
    const float VoidBelow = -3f;    // a hit lower than this counts as falling off
    const float WallT = 2f, WallY0 = -2f, WallY1 = 6f;
    const float Tolerance = .75f;   // how far a straightened wall line may stray from the traced edge

    sealed class Scan
    {
        public float X0, Z0; public int Nx, Nz;
        public float[,] Top;        // NaN = void
        public bool[,] Reach;
        public int Reached;
        public List<(Vector2Int a, Vector2Int b)> LeakEdges = new();   // lattice vertices (cell corners)
        public Vector3 Start;
        public Vector3 W(Vector2Int v) => new(X0 + v.x * Cell, 0f, Z0 + v.y * Cell);
    }

    [MenuItem("Tools/地圖/檢查地圖邊界（找出會掉出地圖的地方）")]
    static void CheckMenu()
    {
        try
        {
            var s = Run();
            Debug.Log(Report(s, "地圖邊界檢查"));
            if (s.LeakEdges.Count > 0)
                EditorUtility.DisplayDialog("地圖邊界", $"有 {s.LeakEdges.Count} 公尺的邊界沒有牆（詳細位置在 Console）。\n執行 Tools → 地圖 → 重新產生自動邊界牆 補上。", "OK");
            else EditorUtility.DisplayDialog("地圖邊界", "沒有缺口：從機車出發騎不出地圖。", "OK");
        }
        catch (Exception e) { EditorUtility.DisplayDialog("地圖邊界", e.Message, "OK"); throw; }
    }

    [MenuItem("Tools/地圖/重新產生自動邊界牆")]
    static void BuildMenu()
    {
        try { Debug.Log(Build()); }
        catch (Exception e) { EditorUtility.DisplayDialog("地圖邊界", e.Message, "OK"); throw; }
    }

    public static string Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        var scene = EditorSceneManager.GetActiveScene();
        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("重新產生自動邊界牆");
        int undo = Undo.GetCurrentGroup();
        var old = scene.GetRootGameObjects().FirstOrDefault(g => g.name == GroupName);
        if (old) Undo.DestroyObjectImmediate(old);
        Physics.SyncTransforms();

        var s = Run();
        var root = new GameObject(GroupName);
        Undo.RegisterCreatedObjectUndo(root, "auto walls");
        int walls = 0;
        foreach (var line in Chains(s.LeakEdges))
        {
            var pts = Simplify(line.Select(v => { var w = s.W(v); return new Vector2(w.x, w.z); }).ToList(), Tolerance);
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                Vector2 a = pts[i], b = pts[i + 1];
                float len = (b - a).magnitude;
                if (len < .01f) continue;
                var go = new GameObject("邊界牆");
                go.transform.SetParent(root.transform, false);
                var mid = (a + b) * .5f;
                go.transform.position = new Vector3(mid.x, (WallY0 + WallY1) * .5f, mid.y);
                go.transform.rotation = Quaternion.LookRotation(new Vector3(b.x - a.x, 0f, b.y - a.y));
                go.AddComponent<BoxCollider>().size = new Vector3(WallT, WallY1 - WallY0, len + WallT);   // overlaps the next piece at the joints
                walls++;
            }
        }
        Physics.SyncTransforms();
        var after = Run();
        Undo.CollapseUndoOperations(undo);
        EditorSceneManager.MarkSceneDirty(scene);
        return $"自動邊界牆：補上 {walls} 道牆（{s.LeakEdges.Count} m 的缺口）。" + Report(after, "補完後再檢查");
    }

    static string Report(Scan s, string title)
    {
        var groups = new List<List<Vector3>>();
        foreach (var (a, b) in s.LeakEdges)
        {
            var p = (s.W(a) + s.W(b)) * .5f;
            var g = groups.FirstOrDefault(gr => gr.Any(q => (q - p).sqrMagnitude < 9f));
            if (g == null) groups.Add(new List<Vector3> { p }); else g.Add(p);
        }
        var lines = groups.OrderByDescending(g => g.Count)
            .Select(g => $"\n  缺口 {g.Count} m：x {g.Min(p => p.x):F0}～{g.Max(p => p.x):F0}、z {g.Min(p => p.z):F0}～{g.Max(p => p.z):F0}");
        return $"{title}：從機車 ({s.Start.x:F0}, {s.Start.z:F0}) 出發可到 {s.Reached} m²，" +
               (s.LeakEdges.Count == 0 ? "沒有缺口。" : $"{s.LeakEdges.Count} m 的邊界會掉出地圖：" + string.Concat(lines));
    }

    static Scan Run()
    {
        var bike = GameObject.Find("PlayerMotorcycle") ?? throw new Exception("場景裡找不到 PlayerMotorcycle（出發點）。");
        var bikeCols = bike.GetComponentsInChildren<Collider>().Where(c => c.enabled).ToList();
        foreach (var c in bikeCols) c.enabled = false;
        try
        {
            // the grid covers every collider (huge ones aside), padded
            var all = Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude).Where(c => c.enabled && !c.isTrigger && c.bounds.size.x < 5000f && c.bounds.size.z < 5000f).ToList();
            float minX = all.Min(c => c.bounds.min.x) - 4f, maxX = all.Max(c => c.bounds.max.x) + 4f;
            float minZ = all.Min(c => c.bounds.min.z) - 4f, maxZ = all.Max(c => c.bounds.max.z) + 4f;
            float maxY = all.Max(c => c.bounds.max.y) + 5f;
            var s = new Scan { X0 = minX, Z0 = minZ, Nx = Mathf.CeilToInt((maxX - minX) / Cell), Nz = Mathf.CeilToInt((maxZ - minZ) / Cell), Start = bike.transform.position };
            s.Top = new float[s.Nx, s.Nz];
            s.Reach = new bool[s.Nx, s.Nz];
            var hits = new RaycastHit[16];
            for (int i = 0; i < s.Nx; i++)
                for (int j = 0; j < s.Nz; j++)
                {
                    var o = new Vector3(minX + (i + .5f) * Cell, maxY, minZ + (j + .5f) * Cell);
                    int n = Physics.RaycastNonAlloc(o, Vector3.down, hits, maxY + 50f, ~0, QueryTriggerInteraction.Ignore);
                    float top = float.NaN;
                    for (int k = 0; k < n; k++) if (float.IsNaN(top) || hits[k].point.y > top) top = hits[k].point.y;
                    s.Top[i, j] = !float.IsNaN(top) && top < VoidBelow ? float.NaN : top;
                }

            int si = (int)((s.Start.x - minX) / Cell), sj = (int)((s.Start.z - minZ) / Cell);
            if (float.IsNaN(s.Top[si, sj])) throw new Exception("機車下面沒有地面，無法檢查。");
            var q = new Queue<Vector2Int>();
            q.Enqueue(new Vector2Int(si, sj));
            s.Reach[si, sj] = true;
            var dirs = new[] { new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1) };
            while (q.Count > 0)
            {
                var c = q.Dequeue();
                s.Reached++;
                float h = s.Top[c.x, c.y];
                foreach (var d in dirs)
                {
                    var nb = c + d;
                    bool outside = nb.x < 0 || nb.y < 0 || nb.x >= s.Nx || nb.y >= s.Nz;
                    if (outside || float.IsNaN(s.Top[nb.x, nb.y]))
                    {
                        // the edge between c and nb, as two lattice corners
                        var a = d.x != 0 ? new Vector2Int(c.x + (d.x > 0 ? 1 : 0), c.y) : new Vector2Int(c.x, c.y + (d.y > 0 ? 1 : 0));
                        var b = d.x != 0 ? a + Vector2Int.up : a + Vector2Int.right;
                        s.LeakEdges.Add((a, b));
                        continue;
                    }
                    if (s.Reach[nb.x, nb.y] || Mathf.Abs(s.Top[nb.x, nb.y] - h) > StepUp) continue;
                    s.Reach[nb.x, nb.y] = true;
                    q.Enqueue(nb);
                }
            }
            return s;
        }
        finally { foreach (var c in bikeCols) if (c) c.enabled = true; }
    }

    // joins unit edges that share corners into polylines
    static List<List<Vector2Int>> Chains(List<(Vector2Int a, Vector2Int b)> edges)
    {
        var at = new Dictionary<Vector2Int, List<int>>();
        for (int i = 0; i < edges.Count; i++)
            foreach (var v in new[] { edges[i].a, edges[i].b })
            {
                if (!at.TryGetValue(v, out var l)) at[v] = l = new List<int>();
                l.Add(i);
            }
        var used = new bool[edges.Count];
        var chains = new List<List<Vector2Int>>();
        for (int e = 0; e < edges.Count; e++)
        {
            if (used[e]) continue;
            used[e] = true;
            var line = new LinkedList<Vector2Int>(new[] { edges[e].a, edges[e].b });
            foreach (bool forward in new[] { true, false })
                while (true)
                {
                    var end = forward ? line.Last.Value : line.First.Value;
                    int next = -1;
                    foreach (int k in at[end]) if (!used[k]) { next = k; break; }
                    if (next < 0) break;
                    used[next] = true;
                    var other = edges[next].a == end ? edges[next].b : edges[next].a;
                    if (forward) line.AddLast(other); else line.AddFirst(other);
                }
            chains.Add(line.ToList());
        }
        return chains;
    }

    static List<Vector2> Simplify(List<Vector2> p, float tol)
    {
        if (p.Count < 3) return p;
        var keep = new bool[p.Count];
        keep[0] = keep[^1] = true;
        void Step(int a, int b)
        {
            if (b <= a + 1) return;
            float worst = -1f; int idx = -1;
            for (int i = a + 1; i < b; i++)
            {
                float d = DistToSegment(p[i], p[a], p[b]);
                if (d > worst) { worst = d; idx = i; }
            }
            if (worst <= tol) return;
            keep[idx] = true;
            Step(a, idx); Step(idx, b);
        }
        // a closed loop starts and ends at the same corner: split it at the farthest point first
        if ((p[0] - p[^1]).sqrMagnitude < 1e-6f)
        {
            int far = 0;
            for (int i = 1; i < p.Count; i++) if ((p[i] - p[0]).sqrMagnitude > (p[far] - p[0]).sqrMagnitude) far = i;
            keep[far] = true;
            Step(0, far); Step(far, p.Count - 1);
        }
        else Step(0, p.Count - 1);
        return p.Where((_, i) => keep[i]).ToList();
    }

    static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        float t = ab.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return (a + ab * t - p).magnitude;
    }
}
