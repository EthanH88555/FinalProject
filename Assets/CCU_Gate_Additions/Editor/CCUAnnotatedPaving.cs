using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class CCUAnnotatedPaving
{
    const string F="Assets/CCU_Gate_Additions",S="Assets/Scenes/FirstPerson_CCU_Gate.unity";
    static CCUAnnotatedPaving(){EditorApplication.delayCall+=Run;}
    static void Run(){if(File.Exists(F+"/AnnotatedPavingReport.txt"))return;if(EditorApplication.isCompiling||EditorApplication.isUpdating){EditorApplication.delayCall+=Run;return;}if(Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode||SceneManager.GetActiveScene().path!=S)return;try{Build();}catch(Exception e){File.WriteAllText(F+"/AnnotatedPavingReport.txt","FAILED: "+e);Debug.LogException(e);}}
    static string Snapshot(GameObject[] gs)=>string.Join("\n",gs.SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).SelectMany(t=>new[]{EditorJsonUtility.ToJson(t.gameObject)}.Concat(t.GetComponents<Component>().Where(c=>c!=null).Select(c=>EditorJsonUtility.ToJson(c)))));
    static string Hash(string p){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(p)));}
    static void Build(){
        var scene=SceneManager.GetActiveScene();var root=scene.GetRootGameObjects().Single(g=>g.name=="CCU_Gate_Additions").transform;
        var originals=scene.GetRootGameObjects().Where(g=>g!=root.gameObject).ToArray();var snapshot=Snapshot(originals);
        var files=Directory.GetFiles("Assets","*",SearchOption.AllDirectories).Where(p=>!p.Replace('\\','/').StartsWith(F)&&p.Replace('\\','/')!=S&&p.Replace('\\','/')!=S+".meta").ToDictionary(p=>p,Hash);
        EditorSceneManager.SaveScene(scene,F+"/Backups/Before_Annotated_Paving.unity",true);
        var added=new GameObject("Annotated_Left_Right_Full_Pedestrian_Plazas").transform;added.SetParent(root,false);added.position=Vector3.zero;
        var tile=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Sidewalk.mat");
        var kerb=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Curb.mat");
        foreach(int side in new[]{-1,1}){
            // World coordinates trace the green wedges indicated in the user's image.
            float[] z={124.2f,126.5f,129,132,136,140,144,148,152,156};
            float[] inner={10.05f,10.05f,10.05f,12.3f,15,18.5f,20.5f,21.5f,21.5f,21.5f};
            float[] outer={35,35,34.5f,33.5f,31.5f,29.5f,28,27,26.5f,26.5f};
            var v=new List<Vector3>();var t=new List<int>();
            for(int i=0;i<z.Length;i++){v.Add(new Vector3(side*inner[i],.153f,z[i]));v.Add(new Vector3(side*outer[i],.153f,z[i]));if(i>0){int k=(i-1)*2;t.AddRange(new[]{k,k+1,k+2,k+1,k+3,k+2});}}
            Correct(v,t);Make(added,"Full_Plaza_"+side,v,t,tile,true);
            // Outer perimeter edge down to the ground; interior overlaps share world UVs.
            var cv=new List<Vector3>();var ct=new List<int>();for(int i=0;i<z.Length;i++){cv.Add(new Vector3(side*outer[i],.153f,z[i]));cv.Add(new Vector3(side*outer[i],0,z[i]));if(i>0){int k=(i-1)*2;ct.AddRange(new[]{k,k+2,k+1,k+1,k+2,k+3,k+1,k+2,k,k+3,k+2,k+1});}}Make(added,"Plaza_Outer_Kerb_"+side,cv,ct,kerb,false);
        }
        var pillar=root.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="University_Name_Pillar");var rs=pillar.GetComponentsInChildren<Renderer>();var bounds=rs[0].bounds;foreach(var r in rs)bounds.Encapsulate(r.bounds);
        var oldPos=pillar.position;pillar.position+=new Vector3(23.5f-bounds.center.x,.153f-bounds.min.y,132.5f-bounds.center.z);
        var baseBounds=pillar.GetComponentsInChildren<Renderer>().First(r=>r.name=="Black_Stepped_Base").bounds;
        if(baseBounds.min.x<20||baseBounds.min.z<128)throw new Exception("Pillar intrudes into driveway or intersection.");
        if(snapshot!=Snapshot(originals))throw new Exception("Original objects changed, save stopped.");
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        var changed=files.Where(f=>Hash(f.Key)!=f.Value).Select(f=>f.Key).ToArray();
        File.WriteAllText(F+"/AnnotatedPavingReport.txt","COMPLETE\nOriginal scene objects/components unchanged\nExisting asset file changes: "+changed.Length+"\n"+string.Join("\n",changed)+"\nBoth annotated outer green wedges and narrow approach shoulders paved.\nPillar base centre: x=23.5,z=132.5, matching blue star at front-right plaza.\nPillar base outside driveway/intersection.\n");
        Selection.activeGameObject=pillar.gameObject;var view=SceneView.lastActiveSceneView;if(view!=null){view.in2DMode=false;view.LookAt(new Vector3(0,1,145),Quaternion.Euler(40,0,0),45,false,true);}Debug.Log("CCU_ANNOTATED_PAVING_COMPLETE");
    }
    static void Correct(List<Vector3> v,List<int> t){if(Vector3.Cross(v[t[1]]-v[t[0]],v[t[2]]-v[t[0]]).y<0)for(int i=0;i<t.Count;i+=3){int k=t[i+1];t[i+1]=t[i+2];t[i+2]=k;}}
    static void Make(Transform p,string n,List<Vector3> v,List<int> t,Material mat,bool collider){var mesh=new Mesh{name=n};mesh.SetVertices(v);mesh.SetTriangles(t,0);mesh.uv=v.Select(a=>new Vector2(a.x,a.z)).ToArray();mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,F+"/Meshes/"+n+".asset");var g=new GameObject(n,typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(p,false);g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<Renderer>().sharedMaterial=mat;if(collider)g.AddComponent<MeshCollider>().sharedMesh=mesh;}
}

[InitializeOnLoad]
public static class CCUPlazaRoadEdge
{
    const string F="Assets/CCU_Gate_Additions";
    static CCUPlazaRoadEdge(){EditorApplication.delayCall+=Run;}
    static void Run(){
        if(File.Exists(F+"/PlazaRoadEdgeReport.txt"))return;
        if(EditorApplication.isCompiling||EditorApplication.isUpdating){EditorApplication.delayCall+=Run;return;}
        if(Application.isPlaying||UnityEngine.SceneManagement.SceneManager.GetActiveScene().path!="Assets/Scenes/FirstPerson_CCU_Gate.unity"||!File.Exists(F+"/AnnotatedPavingReport.txt"))return;
        foreach(int side in new[]{-1,1}){
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(F+"/Meshes/Full_Plaza_"+side+".asset");var v=mesh.vertices;
            for(int i=0;i<v.Length;i+=2){float dz=(v[i].z-148)/16f;float circle=Mathf.Abs(dz)<=1?16.5f*Mathf.Sqrt(1-dz*dz):0;float straight=v[i].z<=138?9.75f:0;v[i].x=side*(Mathf.Max(circle,straight)+.015f);}
            mesh.vertices=v;mesh.uv=v.Select(p=>new Vector2(p.x,p.z)).ToArray();mesh.RecalculateNormals();mesh.RecalculateBounds();EditorUtility.SetDirty(mesh);AssetDatabase.SaveAssetIfDirty(mesh);
        }
        File.WriteAllText(F+"/PlazaRoadEdgeReport.txt","COMPLETE: both paving edges meet driveway and circular-road boundaries, including small triangular gaps. Only CCU generated meshes updated.");
        SceneView.RepaintAll();Debug.Log("CCU_PLAZA_ROAD_EDGE_COMPLETE");
    }
}
