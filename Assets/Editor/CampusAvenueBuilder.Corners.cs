using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static partial class CampusAvenueBuilder
{
    // The original four longitudinal walks are 5 m wide. Each radius runs from
    // the inner edge to the seam with the cross street walk, leaving that walk intact.
    static float CornerRadius(int north) => north > 0 ? 5f : 5f - (BikeOuter - OriginalEdge);
    const int JunctionSteps = 24;
    const string SheetDir = "Assets/CCU_Gate_Additions/CampusAvenue/Meshes/";
    const string JunctionRoot = "Avenue_After_ActivityCenter_And_Campus_Crossroad";
    const string WalkSheet = "Campus_Avenue_Baked_1";

    // In the source mesh UVs x is b and y is a+148. Its frame is a few cm off
    // the markings' rounded origin. Use the same points for the paint and cut.
    static CornerKit WalkCorner(int east, int north) => new(
        new Vector2(east * (north > 0 ? OriginalEdge : BikeOuter), XC + north * XHw),
        Vector2.up * north, Vector2.right * east, CornerRadius(north));

    static void RoundedCrossroad(Transform root)
    {
        var paving = new MB();
        var edge = new MB();
        var asphalt = LoadMaterial("Assets/Materials/Asphalt.mat");
        var kerb = LoadMaterial("Assets/Materials/Curb.mat");
        var offset = Local(new Vector2(14.53587f,189.93690f));
        Vector2 RoadPoint(Vector2 q) => new(q.y+offset.a, q.x+offset.b);
        foreach (int east in new[]{-1,1})
        foreach (int north in new[]{-1,1})
        {
            var corner = WalkCorner(east,north);
            var arc = corner.Arc(CornerRadius(north),JunctionSteps);
            var inner = corner.Arc(CornerRadius(north)-.18f,JunctionSteps);
            var stripe = corner.Arc(CornerRadius(north)+.24f,JunctionSteps);
            var outer = corner.Arc(CornerRadius(north)+.36f,JunctionSteps);
            for (int i=0; i<JunctionSteps; i++)
            {
                // Fill just the cut-out at carriageway level, with a collision surface.
                paving.Flat(asphalt,new(){RoadPoint(corner.K),RoadPoint(arc[i]),RoadPoint(arc[i+1])},0);
                edge.Flat(kerb,new(){RoadPoint(arc[i]),RoadPoint(arc[i+1]),RoadPoint(inner[i+1]),RoadPoint(inner[i])},.154f);
                edge.Flat(yellow,new(){RoadPoint(stripe[i]),RoadPoint(stripe[i+1]),RoadPoint(outer[i+1]),RoadPoint(outer[i])});
            }
        }
        SetMesh(root,"活動中心路口圓角柏油","CampusCornerAsphalt",paving,true);
        SetMesh(root,"活動中心路口弧形收邊","CampusCornerEdges",edge);
    }

    // Cut the four matching corners from the visible sheet and the hidden collider sheets.
    // Copy all other rectangles as-is. Preserve the texture coordinates across both tangents.
    static Mesh CutWalk(Mesh original, int expected)
    {
        var uv = original.uv;
        var vertices = original.vertices;
        var points = new List<Vector3>();
        var tex = new List<Vector2>();
        var indices = new List<int>();
        int cuts = 0;
        for (int i=0; i<vertices.Length; i+=4)
        {
            int first = points.Count;
            var origin = uv[i];
            Vector3 across = (vertices[i+1]-vertices[i])/(uv[i+1].x-origin.x);
            Vector3 along = (vertices[i+3]-vertices[i])/(uv[i+3].y-origin.y);
            void Add(Vector2 q)
            {
                if (tex.Count>first && (tex[^1]-q).sqrMagnitude < .000001f) return;
                points.Add(vertices[i]+across*(q.x-origin.x)+along*(q.y-origin.y));
                tex.Add(q);
            }
            for (int k=0; k<4; k++)
            {
                var q = uv[i+k];
                int east = q.x>0 ? 1 : -1, north = q.y>XC+148 ? 1 : -1;
                if (north < 0 && Mathf.Abs(Mathf.Abs(q.x) - OriginalEdge) < .001f)
                    q.x = east * BikeOuter;
                var corner = WalkCorner(east,north);
                var shift = new Vector2(0,148);
                if ((q-shift-corner.K).sqrMagnitude>.0001f) { Add(q); continue; }
                var arc = corner.Arc(CornerRadius(north),JunctionSteps);
                if (east*north<0) arc.Reverse();
                foreach (var p in arc) Add(p+shift);
                cuts++;
            }
            if ((tex[first]-tex[^1]).sqrMagnitude < .000001f)
            {
                points.RemoveAt(points.Count-1);
                tex.RemoveAt(tex.Count-1);
            }
            for (int j=first+1; j+1<points.Count; j++)
            {
                indices.Add(first); indices.Add(j+1); indices.Add(j);
            }
        }
        if (cuts != expected || points.Any(p => !float.IsFinite(p.x) || !float.IsFinite(p.z)))
            throw new InvalidOperationException("人行道來源網格已變動，請檢查轉角座標");
        var mesh = new Mesh();
        mesh.SetVertices(points); mesh.SetUVs(0,tex); mesh.SetTriangles(indices,0);
        mesh.RecalculateNormals(); mesh.RecalculateTangents();
        return mesh;
    }

    [MenuItem("Tools/校園/更新活動中心路口圓角")]
    public static void UpdateJunctionCorners()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode || scene.path!=ScenePath || scene.isDirty)
            throw new InvalidOperationException("請在主場景已儲存的編輯模式更新");
        UpdateBridge();
        UpdateWalkSheets();
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("儲存活動中心路口失敗");
    }

    static void UpdateWalkSheets()
    {
        var junction = GameObject.Find(JunctionRoot).transform;
        var sheet = junction.Find(WalkSheet).GetComponent<MeshFilter>();
        var facing = GameObject.Find("CampusPavingSkirts/Skirt_"+JunctionRoot+"_"+WalkSheet).GetComponent<MeshFilter>();
        var filters = junction.Cast<Transform>()
            .Where(t => t.name is "Approach_Sidewalk" or "Campus_Avenue_Sidewalk" or WalkSheet)
            .Select(t => t.GetComponent<MeshFilter>()).ToArray();
        if (filters.Length!=5 || !facing) throw new InvalidOperationException("找不到完整的活動中心路口鋪面");
        foreach (var filter in filters)
        {
            string key = filter.sharedMesh.name.Replace("Round_","");
            var original = AssetDatabase.LoadAssetAtPath<Mesh>(SheetDir+key+".asset");
            if (!original) throw new InvalidOperationException("找不到 "+key);
            var copy = StoreMesh("Round_"+key, CutWalk(original,filter==sheet ? 4 : 1));
            Undo.RecordObject(filter,"更新活動中心圓角");
            filter.sharedMesh = copy;
            if (filter.TryGetComponent<MeshCollider>(out var collision))
            {
                Undo.RecordObject(collision,"更新圓角碰撞");
                collision.sharedMesh = copy;
            }
        }
        Physics.SyncTransforms();
        Undo.RecordObject(facing,"更新弧形路緣");
        facing.sharedMesh = StoreMesh("Round_CampusWalkSkirt", CampusGroundingBuilder.Skirt(sheet,out _));
    }
}
