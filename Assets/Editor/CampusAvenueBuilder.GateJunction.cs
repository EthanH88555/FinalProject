using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static partial class CampusAvenueBuilder
{
    [MenuItem("Tools/校園/更新校門西側路口")]
    public static void UpdateGateJunction()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath || scene.isDirty || Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("請在已儲存的主場景編輯模式更新路口");

        ApplyGateJunction();
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("儲存路口失敗");
    }

    static void ApplyGateJunction()
    {
        var road = GameObject.Find("Campus_Left_Turn_Road").transform;
        var surface = GameObject.Find("ShennongContinuousRoadSurface").GetComponent<MeshCollider>();
        var entrance = GameObject.Find("Compact_Left_Pedestrian_Entrance").transform;
        var skirts = GameObject.Find("CampusPavingSkirts").transform;
        const float center = 148 + SideC, south = center - SideHw, north = center + SideHw;
        var paving = new (string name, float lo, float hi)[] {
            ("Small_Left_Front_Apron", 181, south),
            ("Ordinary_Left_Sidewalk_After_Turn", north, 218),
            ("Small_Left_Turn_Corner_Apron", north, 208.5f),
            ("Corner_Terracotta_Crossing_Band", north + .5f, north + 2),
            ("Narrow_Terracotta_Sidewalk_Band", north + 2, 218)
        };
        var parts = paving.Select(p => (p, walk: entrance.Find(p.name).GetComponent<MeshFilter>(),
            skirt: skirts.Find($"Skirt_{entrance.name}_{p.name}").GetComponent<MeshFilter>())).ToArray();
        if (parts.Any(x => x.walk.sharedMesh.vertexCount != 4))
            throw new InvalidOperationException("路口鋪面形狀已變更");

        // The continuous collider has a separate quad for this arm. Locate its four corners
        // in gate coordinates, leaving all other road and roundabout vertices untouched.
        var vertices = surface.sharedMesh.vertices;
        float oldCenter = road.localPosition.z - 116;
        foreach (float b in new[]{SideEnd, -HalfRoad})
        foreach (float edge in new[]{-SideHw, SideHw})
        {
            var old = World(GateOffset.a + oldCenter + edge, GateOffset.b + b);
            int index = Enumerable.Range(0, vertices.Length).Single(i => {
                var w = surface.transform.TransformPoint(vertices[i]);
                return Vector2.Distance(new(w.x,w.z), old) < .01f;
            });
            var target = World(GateOffset.a + SideC + edge, GateOffset.b + b);
            float y = surface.transform.TransformPoint(vertices[index]).y;
            vertices[index] = surface.transform.InverseTransformPoint(new(target.x,y,target.y));
        }

        var hedge = GameObject.Find("Left_Front_Apron_Outer_Hedge").transform;
        var bounds = hedge.GetComponentInChildren<MeshFilter>().sharedMesh.bounds;
        // Anchor the southern end. Scale the visible hedge and its three blockers together.
        float scale = (south - .26f - bounds.min.z) / bounds.size.z;
        UpdateBridge();
        Undo.RecordObject(hedge, "縮短支路口綠籬");
        hedge.localScale = new(1, 1, scale);
        hedge.localPosition = new(0, 0, bounds.min.z * (1 - scale));
        Undo.RecordObject(road, "移動校門支路");
        road.localPosition = new(road.localPosition.x, road.localPosition.y, 116 + SideC);
        var mesh = UnityEngine.Object.Instantiate(surface.sharedMesh);
        mesh.vertices = vertices;
        mesh.RecalculateBounds();
        Undo.RecordObject(surface, "更新支路碰撞");
        surface.sharedMesh = StoreMesh("GateJunctionRoadSurface", mesh);
        foreach (var (p, walk, _) in parts)
        {
            var copy = UnityEngine.Object.Instantiate(walk.sharedMesh);
            var v = copy.vertices;
            for (int i = 0; i < v.Length; i++) v[i].z = v[i].z < copy.bounds.center.z ? p.lo : p.hi;
            copy.vertices = v;
            copy.RecalculateBounds();
            Undo.RecordObject(walk, "調整路口鋪面");
            walk.sharedMesh = StoreMesh("GateJunction_" + p.name, copy);
            if (walk.TryGetComponent<MeshCollider>(out var collider))
            {
                Undo.RecordObject(collider, "調整路口鋪面碰撞");
                collider.sharedMesh = walk.sharedMesh;
            }
        }
        Physics.SyncTransforms();
        foreach (var (_, walk, skirt) in parts)
        {
            Undo.RecordObject(skirt, "更新路口路緣");
            skirt.sharedMesh = StoreMesh(walk.sharedMesh.name + "_Skirt", CampusGroundingBuilder.Skirt(walk, out _));
        }
        AssetDatabase.SaveAssetIfDirty(AssetDatabase.LoadMainAssetAtPath(MeshPath));
    }
}
