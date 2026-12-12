using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// As a scene with the rider's scooter loads, gives the street furniture it could ride straight through a box collider:
/// street-light poles, parked bicycles, shrubs, road barriers, standing signs, lamp posts, flag poles... (小組 2026/12/12:
/// 騎機車會直接穿過物件). Many builders and prefabs (ours and the campus ones) made these as meshes only; rather than
/// edit every one of them and the main scene, this finds them at load: a mesh standing on the ground, sticking up into
/// the scooter's height, with no collider where it stands. Only its low part counts (up to BandTop above its ground: a
/// street light's pole, not its arm), and things that start higher up (signs over the pavement, awnings) are ridden under.
/// Runs once per scene load, on the main thread; NPC vehicles and people (moved by TrafficSystem, with their own
/// colliders), the scooter, and pickups (trigger colliders) are left alone.
/// </summary>
public static class StaticColliderPatch
{
    const float BandTop = 1.8f;      // the part of a thing up to this high above its ground is what the scooter runs into
    const float MinHeight = .35f;    // lower than this (tree-pit rims, grass, edging no higher than a kerb): left as it is
    const float MaxStartGap = .6f;   // starting higher than this above its ground (an overhead sign, an awning): ridden under
    const float MaxSize = 8f;        // bigger things (buildings, fields, lots, roads) have their own colliders
    const float WideTall = 2.5f;     // wider than this low down and taller than TallTop: it stands on legs or posts
    const float TallTop = 2.2f;      // (an awning, a gate, a shelter): one box would wall off the way between them
    const float MinThick = .06f;

    public static int LastAdded { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        SceneManager.sceneLoaded -= OnLoaded;
        SceneManager.sceneLoaded += OnLoaded;
        Patch();   // the first scene was loaded before we were listening
    }

    static void OnLoaded(Scene scene, LoadSceneMode mode) => Patch();

    public static void Patch()
    {
        if (!Object.FindAnyObjectByType<MotorcycleController>()) return;
        float t0 = Time.realtimeSinceStartup;
        Physics.SyncTransforms();

        var list = new List<(MeshRenderer r, Bounds b)>();
        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            if (!r.enabled) continue;
            var b = r.bounds;
            if (b.size.x > MaxSize || b.size.z > MaxSize || b.size.y < MinHeight * .5f) continue;
            if (Skip(r.transform)) continue;
            list.Add((r, b));
        }
        // the bigger parts first, so a parked bicycle's wheel covers its spokes
        list.Sort((x, y) => (y.b.size.x * y.b.size.z).CompareTo(x.b.size.x * x.b.size.z));

        var cache = new Dictionary<Mesh, Vector3[]>();
        var hits = new Collider[8];
        int added = 0;
        foreach (var (r, b) in list)
        {
            // its ground: whatever is under it (the road, the pavement, a planter it stands in)
            float ground = b.min.y;
            if (Physics.Raycast(new Vector3(b.center.x, b.min.y + .05f, b.center.z), Vector3.down, out var gh, 3f, ~0, QueryTriggerInteraction.Ignore))
                ground = gh.point.y;
            if (b.min.y - ground > MaxStartGap || b.max.y - ground < MinHeight) continue;

            var mf = r.GetComponent<MeshFilter>();
            var mesh = mf ? mf.sharedMesh : null;
            if (!mesh) continue;
            var tr = r.transform;
            float top = ground + BandTop;
            Bounds local;
            if (mesh.isReadable)
            {
                if (!cache.TryGetValue(mesh, out var vs)) cache[mesh] = vs = mesh.vertices;
                var m = tr.localToWorldMatrix;
                bool any = false;
                local = default;
                foreach (var v in vs)
                {
                    if (m.MultiplyPoint3x4(v).y > top) continue;
                    if (!any) { local = new Bounds(v, Vector3.zero); any = true; }
                    else local.Encapsulate(v);
                }
                if (!any) continue;
                // a pole is only a ring of points at its foot and another at its top: stand the box up to BandTop
                if (b.max.y > top && tr.up.y > .9f)
                {
                    float localTop = Mathf.Min(tr.InverseTransformPoint(new Vector3(tr.position.x, top, tr.position.z)).y, mesh.bounds.max.y);
                    if (localTop > local.max.y) local.SetMinMax(local.min, new Vector3(local.max.x, localTop, local.max.z));
                }
            }
            else
            {
                if (b.max.y - ground > BandTop + .5f) continue;   // can't see its shape: only whole low things
                local = mesh.bounds;
            }

            var scale = tr.lossyScale;
            var sx = Mathf.Abs(scale.x); var sy = Mathf.Abs(scale.y); var sz = Mathf.Abs(scale.z);
            if (sx < 1e-4f || sy < 1e-4f || sz < 1e-4f) continue;
            float wide = Mathf.Max(local.size.x * sx, local.size.z * sz);
            if (wide > WideTall && b.max.y - ground > TallTop) continue;
            if (local.size.y * sy < MinHeight * .5f) continue;

            // already has one there (its own, or the thing it is part of)
            var half = new Vector3(Mathf.Max(local.extents.x * sx * .6f, .02f), Mathf.Max(local.extents.y * sy * .6f, .02f), Mathf.Max(local.extents.z * sz * .6f, .02f));
            int n = Physics.OverlapBoxNonAlloc(tr.TransformPoint(local.center), half, hits, tr.rotation, ~0, QueryTriggerInteraction.Ignore);
            bool covered = false;
            for (int i = 0; i < n && !covered; i++) covered = hits[i].attachedRigidbody == null;
            if (covered) continue;

            var size = local.size;
            size.x = Mathf.Max(size.x, MinThick / sx);
            size.y = Mathf.Max(size.y, MinThick / sy);
            size.z = Mathf.Max(size.z, MinThick / sz);
            var bc = r.gameObject.AddComponent<BoxCollider>();
            bc.center = local.center;
            bc.size = size;
            added++;
        }
        LastAdded = added;
        Debug.Log($"StaticColliderPatch: {added} colliders added to street furniture ({(Time.realtimeSinceStartup - t0) * 1000f:F0} ms)");
    }

    // NPC vehicles and people, the scooter, pickups, UI: not street furniture
    static bool Skip(Transform t)
    {
        if (t.GetComponentInParent<Rigidbody>()) return true;
        if (t.GetComponentInParent<Canvas>()) return true;
        if (t.GetComponentInParent<TrafficVehicle>(true) || t.GetComponentInParent<Pedestrian>(true)) return true;
        foreach (var c in t.GetComponentsInParent<Collider>(true)) if (c.isTrigger) return true;
        return false;
    }
}
