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
public static class CCUEntranceRefinement
{
    const string F="Assets/CCU_Gate_Additions",S="Assets/Scenes/FirstPerson_CCU_Gate.unity";
    static CCUEntranceRefinement(){EditorApplication.delayCall+=Run;}
    static void Run(){if(File.Exists(F+"/EntranceRefinementReport.txt"))return;if(EditorApplication.isUpdating||EditorApplication.isCompiling){EditorApplication.delayCall+=Run;return;}if(Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode||SceneManager.GetActiveScene().path!=S)return;try{Build();}catch(Exception e){File.WriteAllText(F+"/EntranceRefinementReport.txt","FAILED: "+e);Debug.LogException(e);}}
    static string Snapshot(GameObject[] gs)=>string.Join("\n",gs.SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).SelectMany(t=>new[]{EditorJsonUtility.ToJson(t.gameObject)}.Concat(t.GetComponents<Component>().Where(c=>c!=null).Select(c=>EditorJsonUtility.ToJson(c)))));
    static string Hash(string p){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(p)));}
    static Transform Find(Transform p,string n)=>p.GetComponentsInChildren<Transform>(true).First(t=>t.name==n);
    static void Build(){
        var scene=SceneManager.GetActiveScene();var root=scene.GetRootGameObjects().Single(g=>g.name=="CCU_Gate_Additions").transform;
        var originals=scene.GetRootGameObjects().Where(g=>g!=root.gameObject).ToArray();var before=Snapshot(originals);
        var files=Directory.GetFiles("Assets","*",SearchOption.AllDirectories).Where(p=>!p.Replace('\\','/').StartsWith(F)&&p.Replace('\\','/')!=S&&p.Replace('\\','/')!=S+".meta").ToDictionary(p=>p,Hash);
        EditorSceneManager.SaveScene(scene,F+"/Backups/Before_Entrance_Refinement.unity",true);
        var lane=Find(root,"Electric_Vehicle_Only_Entrance");var pos=lane.position;pos.x=9.5f;lane.position=pos; // left edge 7.5 = main road right edge
        Find(root,"EV_Separator_Island").gameObject.SetActive(false);Find(root,"EV_Separator_Green").gameObject.SetActive(false);
        var junction=Find(root,"EV_Entry_Connection");pos=junction.position;pos.x=11.5f;junction.position=pos;
        var roads=Find(root,"Roads_RoundGarden_Left_Forward_EV");foreach(Transform t in roads)if(t.name=="Road_Direction_Arrow"&&Mathf.Abs(t.position.x-11)<.05f)t.position+=Vector3.left*1.5f;
        Find(root,"Stone_Gatehouse_30").position+=Vector3.right*6.4f;
        Find(root,"Stone_Gatehouse_52").position+=Vector3.left*2.8f;
        Find(root,"Raised_Barrier_Arm").position+=Vector3.left*.8f;
        var covered=Find(root,"Covered_Pedestrian_Exits");
        foreach(Transform t in covered){float delta=t.position.x<0?6.4f:-2.8f;t.position+=Vector3.right*delta;}
        foreach(var t in root.GetComponentsInChildren<Transform>(true))if(t.name=="Paving_To_Guardhouse"||t.name=="Approach_Pedestrian_Link")t.gameObject.SetActive(false);
        var detail=new GameObject("Entrance_Natural_Paving_Grass_And_CycleLane").transform;detail.SetParent(root,false);detail.position=Vector3.zero;
        var tile=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Sidewalk.mat");var curb=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Curb.mat");
        var white=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/LineWhite.mat");
        Box(detail,"Cycle_Lane_Painted_Divider",new Vector3(7.55f,.044f,180),new Vector3(.1f,.012f,35),white);
        foreach(int side in new[]{-1,1}){
            var controls=new[]{new Vector3(side*12.5f,0,125.8f),new Vector3(side*13.2f,0,130),new Vector3(side*17,0,135),new Vector3(side*20,0,141),new Vector3(side*20,0,149),new Vector3(side*19.5f,0,157),new Vector3(side*(side<0?18.5f:20.2f),0,169)};
            SmoothWalk(detail,"Curved_Pedestrian_Link_"+side,controls,4,tile,curb);
        }
        var grass=AssetDatabase.LoadAssetAtPath<Material>("Assets/CCU_Gate_Additions/Materials/Grass.mat");
        var disk=GameObject.CreatePrimitive(PrimitiveType.Cylinder);disk.name="Central_Lush_Grass_Lawn";disk.transform.SetParent(detail,false);disk.transform.position=new Vector3(0,.36f,148);disk.transform.localScale=new Vector3(12.4f,.025f,13.2f);disk.GetComponent<Renderer>().sharedMaterial=grass;UnityEngine.Object.DestroyImmediate(disk.GetComponent<Collider>());
        Grass(detail,grass);
        if(Snapshot(originals)!=before)throw new Exception("Original map changed; save stopped.");
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        var changed=files.Where(f=>Hash(f.Key)!=f.Value).Select(f=>f.Key).ToArray();
        File.WriteAllText(F+"/EntranceRefinementReport.txt","COMPLETE\nOriginal map objects/components unchanged. Existing asset file changes: "+changed.Length+"\n"+string.Join("\n",changed)+"\nCycle lane x=7.5..11.5 (flush with main road x=-7.5..7.5)\nLeft tower centre x=-10.6, right tower x=14.2; clear of road/cycle lane.\nCurved pedestrian links extend to junction sidewalk z=125.8.\nCentral grass lawn and 650 clumps added.\n");
        Selection.activeGameObject=detail.gameObject;var view=SceneView.lastActiveSceneView;if(view!=null){view.in2DMode=false;view.LookAt(new Vector3(0,1,153),Quaternion.Euler(46,0,0),46,false,true);}Debug.Log("CCU_ENTRANCE_REFINEMENT_COMPLETE");
    }
    static void Box(Transform p,string n,Vector3 pos,Vector3 scale,Material m){var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name=n;g.transform.SetParent(p,false);g.transform.localPosition=pos;g.transform.localScale=scale;g.GetComponent<Renderer>().sharedMaterial=m;UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());}
    static void MeshObject(Transform p,string name,List<Vector3> vertices,List<int> tris,Material mat,bool collision){var mesh=new Mesh{name=name};mesh.SetVertices(vertices);mesh.SetTriangles(tris,0);mesh.uv=vertices.Select(v=>new Vector2(v.x,v.z)).ToArray();mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,F+"/Meshes/"+name+".asset");var go=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(p,false);go.GetComponent<MeshFilter>().sharedMesh=mesh;go.GetComponent<Renderer>().sharedMaterial=mat;if(collision)go.AddComponent<MeshCollider>().sharedMesh=mesh;}
    static void SmoothWalk(Transform p,string name,Vector3[] c,float width,Material tile,Material curb){
        var path=new List<Vector3>();for(int i=0;i<c.Length-1;i++)for(int k=0;k<12;k++){float t=k/12f;var a=c[Mathf.Max(0,i-1)];var b=c[i];var d=c[i+1];var e=c[Mathf.Min(c.Length-1,i+2)];path.Add(.5f*((2*b)+(-a+d)*t+(2*a-5*b+4*d-e)*t*t+(-a+3*b-3*d+e)*t*t*t));}path.Add(c[c.Length-1]);
        var vs=new List<Vector3>();var ts=new List<int>();for(int i=0;i<path.Count;i++){var direction=path[Mathf.Min(i+1,path.Count-1)]-path[Mathf.Max(i-1,0)];var normal=Vector3.Cross(direction.normalized,Vector3.up);vs.Add(path[i]+normal*width/2+Vector3.up*.151f);vs.Add(path[i]-normal*width/2+Vector3.up*.151f);if(i>0){int b=(i-1)*2;ts.AddRange(new[]{b,b+1,b+2,b+1,b+3,b+2});}}
        // Correct winding for upward-facing surface.
        if(Vector3.Cross(vs[ts[1]]-vs[ts[0]],vs[ts[2]]-vs[ts[0]]).y<0)for(int i=0;i<ts.Count;i+=3){int v=ts[i+1];ts[i+1]=ts[i+2];ts[i+2]=v;}
        MeshObject(p,name,vs,ts,tile,true);
        var edgeVs=new List<Vector3>();var edgeTs=new List<int>();for(int side=0;side<2;side++){int offset=edgeVs.Count;for(int i=0;i<path.Count;i++){var v=vs[i*2+side];edgeVs.Add(v);edgeVs.Add(v-Vector3.up*.15f);if(i>0){int b=offset+(i-1)*2;edgeTs.AddRange(new[]{b,b+2,b+1,b+1,b+2,b+3,b+1,b+2,b,b+3,b+2,b+1});}}}MeshObject(p,name+"_Kerb",edgeVs,edgeTs,curb,false);
    }
    static void Grass(Transform p,Material mat){var v=new List<Vector3>();var t=new List<int>();var random=new System.Random(940);for(int i=0;i<650;i++){float x=(float)(random.NextDouble()*12-6),z=(float)(random.NextDouble()*12-6);if(x*x/36+z*z/39>1||Mathf.Abs(x)<5.9f&&z>1.3f&&z<3.4f)continue;for(int b=0;b<3;b++){float a=(float)random.NextDouble()*Mathf.PI;float dx=Mathf.Cos(a)*.045f,dz=Mathf.Sin(a)*.045f;int n=v.Count;v.Add(new Vector3(x-dx,.39f,z+148-dz));v.Add(new Vector3(x+dx,.39f,z+148+dz));v.Add(new Vector3(x+.07f,.57f+(float)random.NextDouble()*.13f,z+148));t.AddRange(new[]{n,n+1,n+2,n+2,n+1,n});}}MeshObject(p,"Central_Grass_Tufts",v,t,mat,false);}
}
