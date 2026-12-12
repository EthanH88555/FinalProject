using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using UnityEditor.SceneManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Editor-only inspection and repair of the extension ground at Ningjing Lake.
[InitializeOnLoad]
public static class CCULakeGrassFix
{
    const string Work = "Library/CCULakeGrassFix";
    const string MeshPath = "Assets/CCU_Gate_Additions/LakeGrassFix/Meshes/Ground_North_LakeCut.asset";
    const string ScenePath = "Assets/Scenes/FirstPerson_CCU_Gate.unity";
    const string PrefabPath = "Assets/Prefabs/ShennongRoad.prefab";
    static readonly string Backup = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        "UnityBackups/FinalProject_LakeGrassFix_20261206");
    static CCULakeGrassFix() { EditorApplication.delayCall += AuditOnce; EditorApplication.update += CheckRequest; }

    static void CheckRequest()
    {
        if (!File.Exists(Work + "/Apply.request") || File.Exists(Work + "/Result.txt")) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || Application.isPlaying ||
            EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (SceneManager.GetActiveScene().path != ScenePath) return;
        EditorApplication.update -= CheckRequest;
        try { Apply(); }
        catch (Exception e) { File.WriteAllText(Work + "/Result.txt", "FAILED\n" + e); Debug.LogException(e); }
    }

    static Transform LakeFrame()
    {
        var matches = SceneManager.GetActiveScene().GetRootGameObjects()
            .SelectMany(g => g.GetComponentsInChildren<Transform>(true))
            .Where(t => t.name == "Lake_Water_Surface" && t.gameObject.activeInHierarchy).ToArray();
        if (matches.Length != 1) throw new Exception("Cannot uniquely locate the active lake surface.");
        return matches[0];
    }

    // The existing lake, its extended south shore and its side banks occupy this rectangle
    // in the water mesh's design frame. Use that frame, not world axes: the campus is turned.
    static float Distance(Vector3 p, int edge)
    {
        switch (edge) { case 0: return p.x + 110f; case 1: return 110f - p.x;
            case 2: return p.z - 200f; default: return 370.1f - p.z; }
    }
    struct Vertex
    {
        public Vector3 p, lake, normal;
        public Vector2 uv;
        public Vector4 tangent;
        public static Vertex Lerp(Vertex a, Vertex b, float t) => new Vertex {
            p=Vector3.LerpUnclamped(a.p,b.p,t),lake=Vector3.LerpUnclamped(a.lake,b.lake,t),
            normal=Vector3.LerpUnclamped(a.normal,b.normal,t).normalized,
            uv=Vector2.LerpUnclamped(a.uv,b.uv,t),tangent=Vector4.LerpUnclamped(a.tangent,b.tangent,t)};
    }
    static List<Vertex> Clip(List<Vertex> poly, int edge, bool inside)
    {
        var result = new List<Vertex>(); if (poly.Count == 0) return result;
        var a = poly[poly.Count-1]; float da = Distance(a.lake,edge); bool ka = inside ? da>=0 : da<=0;
        foreach (var b in poly) {
            float db=Distance(b.lake,edge);bool kb=inside?db>=0:db<=0;
            if (ka!=kb) result.Add(Vertex.Lerp(a,b,da/(da-db)));
            if (kb) result.Add(b); a=b;da=db;ka=kb;
        }
        return result;
    }
    static Mesh CutMesh(MeshFilter mf, Transform lake)
    {
        var source=mf.sharedMesh;
        if (!source || !source.isReadable || source.subMeshCount!=1) throw new Exception("Expected readable ground mesh with one material.");
        var v=source.vertices;var n=source.normals;var uv=source.uv;var tan=source.tangents;
        var toLake=lake.worldToLocalMatrix*mf.transform.localToWorldMatrix;
        var vertices=new Vertex[v.Length];
        for(int i=0;i<v.Length;i++) vertices[i]=new Vertex {p=v[i],lake=toLake.MultiplyPoint3x4(v[i]),
            normal=n.Length==v.Length?n[i]:Vector3.up,uv=uv.Length==v.Length?uv[i]:Vector2.zero,
            tangent=tan.Length==v.Length?tan[i]:new Vector4(1,0,0,-1)};
        var output=new List<Vertex>();var triangles=new List<int>();
        void Emit(List<Vertex> poly) {
            for(int k=1;k+1<poly.Count;k++) {
                if(Vector3.Cross(poly[k].p-poly[0].p,poly[k+1].p-poly[0].p).sqrMagnitude<1e-14f)continue;
                int s=output.Count;output.Add(poly[0]);output.Add(poly[k]);output.Add(poly[k+1]);
                triangles.Add(s);triangles.Add(s+1);triangles.Add(s+2);
            }
        }
        var indices=source.triangles;
        for(int i=0;i<indices.Length;i+=3) {
            var remaining=new List<Vertex>{vertices[indices[i]],vertices[indices[i+1]],vertices[indices[i+2]]};
            // Keep each outside fragment; only the part inside all four planes is discarded.
            for(int edge=0;edge<4&&remaining.Count>=3;edge++) {
                Emit(Clip(remaining,edge,false));remaining=Clip(remaining,edge,true);
            }
        }
        if(output.Count==0)throw new Exception("Clipping removed the entire ground unexpectedly.");
        var mesh=new Mesh {name="Ground_North_With_Ningjing_Lake_Opening"};
        mesh.SetVertices(output.Select(x=>x.p).ToList());mesh.SetNormals(output.Select(x=>x.normal).ToList());
        mesh.SetUVs(0,output.Select(x=>x.uv).ToList());mesh.SetTangents(output.Select(x=>x.tangent).ToList());
        mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();return mesh;
    }
    static Mesh StoreMesh(Mesh mesh)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(MeshPath));
        var stored=AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
        if (stored) { EditorUtility.CopySerialized(mesh,stored);UnityEngine.Object.DestroyImmediate(mesh);EditorUtility.SetDirty(stored); }
        else { stored=mesh;AssetDatabase.CreateAsset(stored,MeshPath); }
        return stored;
    }
    static void SetMesh(GameObject ground, Mesh mesh)
    {
        ground.GetComponent<MeshFilter>().sharedMesh=mesh;
        foreach(var c in ground.GetComponents<MeshCollider>()) {c.sharedMesh=null;c.sharedMesh=mesh;}
    }
    // Called by the road generator so a future rebuild does not put the flat plane over the lake again.
    public static void ClipGeneratedGround(GameObject ground)
    {
        var mesh=StoreMesh(CutMesh(ground.GetComponent<MeshFilter>(),LakeFrame()));SetMesh(ground,mesh);
    }

    static Dictionary<UnityEngine.Object,string> Snapshot(Scene scene, GameObject target)
    {
        var values=new Dictionary<UnityEngine.Object,string>();
        foreach(var t in scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true))) {
            values[t.gameObject]=EditorJsonUtility.ToJson(t.gameObject);
            foreach(var c in t.GetComponents<Component>()) {
                if (!c || (t.gameObject==target&&(c is MeshFilter||c is MeshCollider)))continue;
                values[c]=EditorJsonUtility.ToJson(c);
            }
        }
        return values;
    }
    static string RoadProbe(Transform lake)
    {
        var values=new List<string>();
        foreach(float x in new[]{-9.5f,-4.5f,4.5f,9.5f})for(float z=179;z<=475;z+=3) {
            var w=lake.TransformPoint(new Vector3(x,12,z));
            var hits=Physics.RaycastAll(w,Vector3.down,15,~0,QueryTriggerInteraction.Ignore)
                .OrderByDescending(h=>h.point.y).ToArray();
            values.Add(hits.Length==0?"none":PathOf(hits[0].collider.transform)+":"+hits[0].point.y.ToString("F3"));
        }
        return string.Join("|",values);
    }
    static string HashFile(string path) { using(var sha=SHA256.Create())using(var f=File.OpenRead(path))return BitConverter.ToString(sha.ComputeHash(f)); }

    static void Capture(string name, Transform lake)
    {
        var go=new GameObject("LakeGrassInspectionCamera"){hideFlags=HideFlags.HideAndDontSave};
        RenderTexture rt=null;Texture2D tex=null;var previous=RenderTexture.active;
        try {
            var cam=go.AddComponent<Camera>();cam.enabled=false;cam.clearFlags=CameraClearFlags.Skybox;
            cam.nearClipPlane=.3f;cam.farClipPlane=1500;cam.fieldOfView=53;
            go.transform.position=lake.TransformPoint(new Vector3(8,205,70));
            go.transform.LookAt(lake.TransformPoint(new Vector3(0,-2,285)),lake.up);
            var data=go.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=false;
            rt=new RenderTexture(1400,1100,24);rt.Create();cam.targetTexture=rt;
            var request=new UniversalRenderPipeline.SingleCameraRequest{destination=rt};
            if(RenderPipeline.SupportsRenderRequest(cam,request))RenderPipeline.SubmitRenderRequest(cam,request);else cam.Render();
            RenderTexture.active=rt;tex=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
            tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);tex.Apply();
            File.WriteAllBytes(Path.Combine(Backup,name+".png"),tex.EncodeToPNG());
        } finally {
            RenderTexture.active=previous;
            if(tex)UnityEngine.Object.DestroyImmediate(tex);
            if(rt){rt.Release();UnityEngine.Object.DestroyImmediate(rt);}
            UnityEngine.Object.DestroyImmediate(go);
        }
    }

    [MenuItem("Tools/CCU/Lake grass/Repair extension ground")]
    public static void Apply()
    {
        if(Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Stop Play mode first.");
        var scene=SceneManager.GetActiveScene();if(scene.path!=ScenePath)throw new Exception("Open the CCU gate scene first.");
        if(scene.isDirty)throw new Exception("Scene has unsaved changes; save or review them before running this repair.");
        var root=scene.GetRootGameObjects().Single(g=>g.name=="ShennongRoad");
        var ground=root.transform.Find("Ground_North").gameObject;var lake=LakeFrame();
        Directory.CreateDirectory(Work);Directory.CreateDirectory(Backup);
        foreach(var p in new[]{ScenePath,PrefabPath}) {
            string backup=Path.Combine(Backup,Path.GetFileName(p));if(!File.Exists(backup))File.Copy(p,backup);
        }
        string sceneBefore=HashFile(ScenePath);
        Capture("Before",lake);Physics.SyncTransforms();
        var unchanged=Snapshot(scene,ground);string roadBefore=RoadProbe(lake);
        var mesh=StoreMesh(CutMesh(ground.GetComponent<MeshFilter>(),lake));
        var prefab=PrefabUtility.LoadPrefabContents(PrefabPath);
        try { SetMesh(prefab.transform.Find("Ground_North").gameObject,mesh);PrefabUtility.SaveAsPrefabAsset(prefab,PrefabPath); }
        finally { PrefabUtility.UnloadPrefabContents(prefab); }
        SetMesh(ground,mesh);Physics.SyncTransforms();
        var after=Snapshot(scene,ground);
        var changed=unchanged.Where(k=>!after.ContainsKey(k.Key)||after[k.Key]!=k.Value).ToArray();
        if(changed.Length!=0) {
            File.WriteAllText(Work+"/UnexpectedChanges.txt",string.Join("\n",changed.Select(k=>k.Key+"\nBEFORE "+k.Value+"\nAFTER "+(after.ContainsKey(k.Key)?after[k.Key]:"missing"))));
            throw new Exception("Unexpected changes outside ground mesh: "+changed.Length);
        }
        if(RoadProbe(lake)!=roadBefore)throw new Exception("Existing road collider probes changed.");
        int open=0;var collider=ground.GetComponent<MeshCollider>();
        foreach(float x in new[]{-80f,-60,-40,40,60,80})for(float z=224;z<=340;z+=4) {
            var w=lake.TransformPoint(new Vector3(x,10,z));
            if(collider.Raycast(new Ray(w,Vector3.down),out _,30))throw new Exception("Ground still covers lake at "+x+","+z);
            open++;
        }
        int missing=ground.GetComponent<Renderer>().sharedMaterials.Count(m=>!m||!m.shader);
        if(missing>0)throw new Exception("Missing ground material.");
        AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        Capture("After",lake);
        string minimap=MinimapBuilder.Build();
        Selection.activeObject=null;SceneView.RepaintAll();
        string report="COMPLETE\nScene: "+ScenePath+"\nBackup: "+Backup+"\nBefore SHA256: "+sceneBefore+
            "\nOnly Ground_North mesh and collider replaced in scene and owning prefab. Transform/material unchanged."+
            "\nUnchanged existing object/component snapshots: "+unchanged.Count+
            "\nRoad/bicycle route probes unchanged: 396\nOpen lake probes: "+open+
            "\nGround vertices: "+mesh.vertexCount+"\nMissing ground materials: "+missing+"\n"+minimap;
        File.WriteAllText(Work+"/Result.txt",report);Debug.Log("CCU_LAKE_GRASS_FIXED\n"+report);
    }

    [Serializable] public class Item
    {
        public string path, mesh, asset, prefab;
        public bool active;
        public Vector3 position, euler, scale, meshMin, meshMax, worldMin, worldMax;
        public Matrix4x4 matrix;
    }
    [Serializable] public class AuditData
    {
        public string scene, selected;
        public bool playing, dirty;
        public Item[] items;
    }
    static string PathOf(Transform t) => t.parent ? PathOf(t.parent) + "/" + t.name : t.name;
    static void AuditOnce()
    {
        if (File.Exists(Work + "/Audit.json")) return;
        Audit();
    }
    [MenuItem("Tools/CCU/Lake grass/Inspect overlap")]
    public static void Audit()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != "Assets/Scenes/FirstPerson_CCU_Gate.unity") return;
        var all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true));
        var data = new AuditData {
            scene = scene.path, playing = Application.isPlaying, dirty = scene.isDirty,
            selected = Selection.activeGameObject ? PathOf(Selection.activeGameObject.transform) : "",
            items = all.Where(t => t.name == "Ground" || t.name.StartsWith("Ground_") ||
                t.name.Contains("Grassed_Sloping_Bank") || t.name.Contains("Lake_Water_Surface") ||
                t.name == "CCU_CampusBridge_Additions" || t.name.Contains("Campus_Ground") ||
                t.name.Contains("Lake_Extension_Into") || t.name.Contains("Bank_Ground") ||
                t.name == "CCU_Gate_Additions" || t.name == "ShennongRoad")
                .Select(t => {
                    var mf = t.GetComponent<MeshFilter>(); var r = t.GetComponent<Renderer>(); var m = mf ? mf.sharedMesh : null;
                    return new Item {path=PathOf(t),active=t.gameObject.activeInHierarchy,
                        position=t.position,euler=t.eulerAngles,scale=t.lossyScale,matrix=t.localToWorldMatrix,
                        mesh=m?m.name:"",asset=m?AssetDatabase.GetAssetPath(m):"",
                        prefab=PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject),
                        meshMin=m?m.bounds.min:Vector3.zero,meshMax=m?m.bounds.max:Vector3.zero,
                        worldMin=r?r.bounds.min:Vector3.zero,worldMax=r?r.bounds.max:Vector3.zero};
                }).ToArray()
        };
        Directory.CreateDirectory(Work);
        File.WriteAllText(Work + "/Audit.json", JsonUtility.ToJson(data,true));
        Debug.Log("CCU lake grass: read-only audit ready at " + Work);
    }
}
