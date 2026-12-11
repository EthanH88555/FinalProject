using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering.Universal;

[InitializeOnLoad]
public static class CCUActivityCenter45
{
    const string F="Assets/CCU_Gate_Additions/ActivityCenter45";
    const string ScenePath="Assets/Scenes/FirstPerson_CCU_Gate.unity";
    const string Report=F+"/RotationAndRearBuildingReport.txt";
    static Transform gate,bridge,revision,root,complex,main,rear;
    static Material brick,pale,stone,dark,glass,metal,paving,grass,white;
    static Quaternion beforeRotation;
    static Vector3 beforePosition,shift;
    static double next;
    static int meshId;
    static CCUActivityCenter45(){EditorApplication.update+=Check;}
    static void Check(){
        if(EditorApplication.timeSinceStartup<next)return;next=EditorApplication.timeSinceStartup+1;
        if(File.Exists(Report)){EditorApplication.update-=Check;return;}
        if(EditorApplication.isCompiling||EditorApplication.isUpdating||Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)return;
        if(SceneManager.GetActiveScene().path!=ScenePath)return;
        EditorApplication.update-=Check;
        try{Build();}catch(Exception e){Directory.CreateDirectory(F);File.WriteAllText(Report,"FAILED\n"+e);Debug.LogException(e);}
    }
    static string Hash(string p){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(p))).Replace("-","");}
    static string Snapshot(GameObject[] gs)=>string.Join("\n",gs.SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).SelectMany(t=>new[]{EditorJsonUtility.ToJson(t.gameObject)}.Concat(t.GetComponents<Component>().Where(c=>c!=null).Select(c=>EditorJsonUtility.ToJson(c)))));
    static Transform Group(string name,Transform parent){var t=new GameObject(name).transform;t.SetParent(parent,false);return t;}
    static Material Old(string folder,string name)=>AssetDatabase.LoadAssetAtPath<Material>(folder+"/Materials/"+name+".mat");
    static void Build(){
        if(Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Stop Play mode first.");
        var scene=SceneManager.GetActiveScene();gate=scene.GetRootGameObjects().Single(g=>g.name=="CCU_Gate_Additions").transform;bridge=scene.GetRootGameObjects().Single(g=>g.name=="CCU_CampusBridge_Additions").transform;
        revision=gate.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="CCU_ActivityCenter_ReferenceRevision");main=revision.Find("North_Facing_Activity_Center_And_Front_Plaza");if(main==null)throw new Exception("Cannot uniquely locate current activity-center assembly.");
        foreach(var name in new[]{"Meshes","Materials","Prefabs","Backups"})Directory.CreateDirectory(F+"/"+name);
        var originals=scene.GetRootGameObjects().Where(g=>g.transform!=gate&&g.transform!=bridge).ToArray();var snapshot=Snapshot(originals);var firstPersonHash=Hash("Assets/Scenes/FirstPerson.unity");
        var hashes=Directory.GetFiles("Assets","*",SearchOption.AllDirectories).Concat(Directory.GetFiles("ProjectSettings","*",SearchOption.AllDirectories)).Concat(Directory.GetFiles("Packages","*",SearchOption.TopDirectoryOnly)).Where(p=>!p.Replace('\\','/').StartsWith(F+"/")&&p.Replace('\\','/')!=ScenePath&&p.Replace('\\','/')!=ScenePath+".meta").ToDictionary(p=>p,Hash);
        if(!EditorSceneManager.SaveScene(scene,F+"/Backups/Before_45_Degree_Rotation.unity",true))throw new Exception("Backup failed.");
        beforeRotation=main.rotation;beforePosition=main.position;var scale=main.lossyScale;SetupMaterials();
        root=Group("CCU_ActivityCenter_45Degree_Update",gate);root.position=Vector3.zero;complex=Group("Activity_Center_45_Degree_Complex",root);complex.position=beforePosition;complex.rotation=Quaternion.AngleAxis(45,Vector3.up)*beforeRotation;complex.localScale=scale;
        main.SetParent(complex,false);main.localPosition=Vector3.zero;main.localRotation=Quaternion.identity;main.localScale=Vector3.one;main.name="Main_Activity_Center_And_Aligned_Front_Plaza";
        // Keep the rotated frontage clear of the existing avenue without moving any road.
        var proposed=BoundsIn(null,main);float dx=Mathf.Min(0,-18.4f-proposed.max.x);complex.position+=Vector3.right*dx;
        Vector2[] baseFootprint={new Vector2(-30,18),new Vector2(30,18),new Vector2(-30,4),new Vector2(30,4),new Vector2(-8,-12),new Vector2(8,-12)};float dz=0;
        foreach(var v in baseFootprint){var world=complex.TransformPoint(new Vector3(v.x,0,v.y));dz=Mathf.Max(dz,ShoreZ(world.x)+2-world.z);}dz=Mathf.Ceil(Mathf.Max(0,dz));complex.position+=Vector3.forward*dz;shift=complex.position-beforePosition;
        BuildRearBuilding();ExtendGroundAndReconnectPlaza();RepositionTrees();Physics.SyncTransforms();
        if(Snapshot(originals)!=snapshot)throw new Exception("Original objects/components changed.");
        var checks=Validate();if(checks.Any(s=>s.StartsWith("FAIL")))throw new Exception(string.Join("\n",checks));
        PrefabUtility.SaveAsPrefabAsset(complex.gameObject,F+"/Prefabs/ActivityCenter_45_Degree_Complex.prefab");PrefabUtility.SaveAsPrefabAsset(root.gameObject,F+"/Prefabs/Rotation_RearBuilding_And_Connections.prefab");PrefabUtility.SaveAsPrefabAsset(gate.gameObject,F+"/Prefabs/CCU_Current_Gate_And_Campus.prefab");
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        var changed=hashes.Where(k=>!File.Exists(k.Key)||Hash(k.Key)!=k.Value).Select(k=>k.Key).ToArray();
        string result="COMPLETE\nScene: "+ScenePath+"\nBackup includes current in-memory user edits.\nOriginal objects/components unchanged: True\nOriginal FirstPerson.unity unchanged: "+(firstPersonHash==Hash("Assets/Scenes/FirstPerson.unity"))+"\nExisting asset/settings/package files modified: "+changed.Length+"\n"+string.Join("\n",changed)+"\n"+string.Join("\n",checks)+"\n\nActivity center, freestanding canopy and front plaza rotated together by +45 degrees toward the supplied screenshot's viewpoint.\nPrevious world yaw: "+beforeRotation.eulerAngles.y+"; current yaw: "+complex.eulerAngles.y+"\nPosition adjusted only to keep the rotated complex clear of road and lake: "+shift+"\nRear four-storey campus building and covered connection added from visible reference massing. Its identity and precise elevations are not inferred from the low-resolution photo.\nBus shelter retained beside avenue; a paved pedestrian connection rebuilt. No additional vehicle road added.\nOriginal gate, bridge, cameras, gameplay, lighting, input and packages unchanged. All new files under "+F+". No external downloads.\n";
        File.WriteAllText(Report,result);Debug.Log("CCU_ACTIVITY_45_COMPLETE\n"+result);CapturePreviews();Overview();
    }
    static void SetupMaterials(){
        const string E="Assets/CCU_Gate_Additions/EntranceRefit",A="Assets/CCU_Gate_Additions/ActivityCenter";
        pale=Old(E,"Pale_Granite_Columns");stone=Old(E,"Granite_Gate_Gray");dark=Old(E,"Dark_Gate_Metal");metal=Old(E,"Lamp_Silver");paving=Old(E,"Gray_Stone_Slabs");grass=Old(E,"Garden_Lawn");white=Old(E,"Warm_White");glass=Old(A,"Atrium_Blue_Glass");brick=new Material(Old(A,"Activity_Center_Warm_Brick")){name="Rear_Building_Warm_Brick"};brick.SetTextureScale("_BaseMap",new Vector2(5,2));AssetDatabase.CreateAsset(brick,F+"/Materials/Rear_Building_Warm_Brick.mat");
    }
    static float ShoreZ(float x)=>366+4*Mathf.Sin(Mathf.Clamp01((x+90)/74.65f)*Mathf.PI);
    static GameObject Prim(string n,Transform p,PrimitiveType type,Vector3 pos,Vector3 size,Material m,bool collide=false){var g=GameObject.CreatePrimitive(type);g.name=n;g.transform.SetParent(p,false);g.transform.localPosition=pos;g.transform.localScale=size;g.GetComponent<Renderer>().sharedMaterial=m;if(!collide)UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());return g;}
    static GameObject Box(string n,Transform p,Vector3 pos,Vector3 size,Material m,bool c=false)=>Prim(n,p,PrimitiveType.Cube,pos,size,m,c);
    static void BuildRearBuilding(){
        rear=Group("Rear_Campus_Building_From_Aerial_Reference",complex);rear.localPosition=new Vector3(60,0,22);
        Box("Four_Storey_Rear_Building",rear,new Vector3(0,7.6f,0),new Vector3(38,15.2f,20),brick,true);
        foreach(float y in new[]{.55f,4.1f,7.75f,11.4f,15.1f})Box("Horizontal_Concrete_Floor_Band",rear,new Vector3(0,y,0),new Vector3(38.3f,.3f,20.3f),pale);
        foreach(int face in new[]{-1,1})foreach(float y in new[]{2.25f,5.9f,9.55f,13.2f})for(int i=0;i<10;i++){
            float x=-16.2f+i*3.6f;Box("Rear_Block_Window_Frame",rear,new Vector3(x,y,face*10.07f),new Vector3(2.85f,1.65f,.14f),dark);Box("Rear_Block_Blue_Window",rear,new Vector3(x,y,face*10.16f),new Vector3(2.62f,1.43f,.035f),glass);
        }
        foreach(int side in new[]{-1,1})foreach(float y in new[]{2.25f,5.9f,9.55f,13.2f})for(int i=0;i<4;i++){
            float z=-6.9f+i*4.6f;Box("Side_Window_Frame",rear,new Vector3(side*19.07f,y,z),new Vector3(.14f,1.65f,2.8f),dark);Box("Side_Blue_Window",rear,new Vector3(side*19.16f,y,z),new Vector3(.035f,1.43f,2.57f),glass);
        }
        foreach(int side in new[]{-1,1}){Box("Roof_Parapet_Front_Back",rear,new Vector3(0,15.65f,side*10),new Vector3(38.4f,.85f,.25f),pale);Box("Roof_Parapet_Sides",rear,new Vector3(side*19,15.65f,0),new Vector3(.25f,.85f,20),pale);}
        Box("Rear_Roof_Stair_Head",rear,new Vector3(11,16.25f,3),new Vector3(5.2f,2.2f,5.8f),stone);
        foreach(float x in new[]{-12f,-3,5}){Box("Low_Rooftop_Service_Unit",rear,new Vector3(x,15.85f,2),new Vector3(3.2f,1.3f,3.4f),white);Box("Service_Unit_Dark_Grille",rear,new Vector3(x,15.85f,.27f),new Vector3(2.5f,.8f,.035f),dark);}
        Box("Rear_Building_Entrance_Canopy",rear,new Vector3(0,3.6f,-11),new Vector3(8,.28f,2.8f),pale,true);Box("Rear_Building_Entry_Door",rear,new Vector3(0,1.7f,-10.17f),new Vector3(3.6f,3.1f,.08f),glass,true);
        Combine(rear,"Rear_Block_Combined");
        var connection=Group("Covered_Connection_To_Rear_Block",complex);
        Box("Connection_Paved_Walk",connection,new Vector3(35.5f,.17f,14),new Vector3(11,.18f,3.2f),paving,true);Box("Connection_Light_Roof",connection,new Vector3(35.5f,3.6f,14),new Vector3(11,.25f,3.5f),pale);
        foreach(float x in new[]{31f,36,40})foreach(int side in new[]{-1,1})Box("Connection_Stone_Column",connection,new Vector3(x,1.85f,14+side*1.25f),new Vector3(.25f,3.3f,.25f),stone,true);
        Combine(connection,"Rear_Connection_Combined");
    }
    static void AddQuad(List<Vector3> v,List<int> t,Vector3 a,Vector3 b,Vector3 c,Vector3 d){int i=v.Count;v.AddRange(new[]{a,b,c,d});if(Vector3.Cross(b-a,c-a).y>=0)t.AddRange(new[]{i,i+1,i+2,i,i+2,i+3});else t.AddRange(new[]{i,i+2,i+1,i,i+3,i+2});}
    static void MeshObject(string n,Transform p,List<Vector3> v,List<int> t,Material mat,bool collide=true){var mesh=new Mesh{name=n,indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};mesh.SetVertices(v);mesh.SetTriangles(t,0);mesh.uv=v.Select(q=>new Vector2(q.x,q.z)).ToArray();mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,F+"/Meshes/"+(meshId++).ToString("D3")+"_"+n+".asset");var g=new GameObject(n,typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(p,false);g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<Renderer>().sharedMaterial=mat;if(collide)g.AddComponent<MeshCollider>().sharedMesh=mesh;}
    static void Surface(string n,Transform p,float xl,float xr,float za,float zb,float y,Material m){var v=new List<Vector3>();var t=new List<int>();AddQuad(v,t,new Vector3(xl,y,za),new Vector3(xl,y,zb),new Vector3(xr,y,zb),new Vector3(xr,y,za));MeshObject(n,p,v,t,m);}
    static void ExtendGroundAndReconnectPlaza(){
        var p=Group("Campus_Ground_Extension_And_Pedestrian_Reconnection",root);var rearBounds=BoundsIn(null,rear);var frontBounds=BoundsIn(null,main);float west=Mathf.Floor(Mathf.Min(rearBounds.min.x,frontBounds.min.x)-8),north=Mathf.Ceil(Mathf.Max(rearBounds.max.z,frontBounds.max.z)+12);
        Surface("West_Campus_Ground_For_Rear_Block",p,west,-110,390,north,0,grass);Surface("North_Campus_Ground_For_Rotated_Plaza",p,-110,-15.35f,454,north,0,grass);
        var oldLink=revision.Find("Restored_Avenue_And_Pedestrian_Access_Only").Find("Pedestrian_Connection_To_Front_Plaza");if(oldLink!=null)oldLink.gameObject.SetActive(false);
        var oldBus=revision.Find("Bus_Stop_At_North_Plaza_Access");if(oldBus!=null){oldBus.SetParent(root,true);oldBus.position=new Vector3(-18.7f,oldBus.position.y,421.5f);}
        // Intersect the rotated plaza's front edge with two constant-z lines, preserving a flush connection.
        var a=complex.TransformPoint(new Vector3(-36,.17f,-44));var b=complex.TransformPoint(new Vector3(36,.17f,-44));Func<float,float> xAt=z=>Mathf.LerpUnclamped(a.x,b.x,(z-a.z)/(b.z-a.z));float low=416,high=427;
        var v=new List<Vector3>();var t=new List<int>();AddQuad(v,t,new Vector3(-14.7f,.174f,low),new Vector3(-14.7f,.174f,high),new Vector3(xAt(high)-.05f,.174f,high),new Vector3(xAt(low)-.05f,.174f,low));MeshObject("Stone_Pedestrian_Link_To_45_Degree_Plaza",p,v,t,paving);
        // Side approach to the rear wing follows the rotated complex, without becoming a vehicle road.
        var walk=Group("Rear_Block_Pedestrian_Access",complex);Surface("Side_Pedestrian_Walk",walk,34,42,-20,14,.17f,paving);Surface("Rear_Entry_Apron",walk,42,79,9,12,.17f,paving);
    }
    static void RepositionTrees(){
        var old=revision.Find("Small_Garden_Tree_Pits_Beside_Plaza");if(old!=null)old.gameObject.SetActive(false);
        var p=Group("Tree_Pits_Outside_Rotated_Building_Footprints",root);foreach(var q in new[]{new Vector2(-160,416),new Vector2(-159,444),new Vector2(-21,397),new Vector2(-21,443),new Vector2(-88,470)}){
            Box("Stone_Tree_Pit",p,new Vector3(q.x,.22f,q.y),new Vector3(2,.18f,2),stone);Prim("Tree_Trunk",p,PrimitiveType.Cylinder,new Vector3(q.x,2.45f,q.y),new Vector3(.3f,2.3f,.3f),Old("Assets/CCU_Gate_Additions/EntranceRefit","Tree_Bark"),true);Prim("Low_Polygon_Tree_Crown",p,PrimitiveType.Sphere,new Vector3(q.x,5.5f,q.y),new Vector3(4.2f,3.2f,4.2f),Old("Assets/CCU_Gate_Additions/EntranceRefit","Dense_Hedge_Green"));
        }
    }
    static void Combine(Transform parent,string prefix){
        var parts=parent.GetComponentsInChildren<MeshFilter>().Where(m=>m.gameObject.activeInHierarchy&&m.GetComponent<Renderer>()!=null&&m.GetComponent<Renderer>().enabled).ToArray();int i=0;
        foreach(var group in parts.GroupBy(m=>m.GetComponent<Renderer>().sharedMaterial)){var mesh=new Mesh{name=prefix+"_"+i,indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};mesh.CombineMeshes(group.Select(m=>new CombineInstance{mesh=m.sharedMesh,transform=parent.worldToLocalMatrix*m.transform.localToWorldMatrix}).ToArray(),true,true);mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,F+"/Meshes/"+prefix+"_"+i+".asset");var g=new GameObject(prefix+"_"+i,typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(parent,false);g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<Renderer>().sharedMaterial=group.Key;i++;}foreach(var part in parts)part.GetComponent<Renderer>().enabled=false;
    }
    static Bounds BoundsIn(Transform frame,Transform target){
        bool initial=true;var bounds=new Bounds();foreach(var mf in target.GetComponentsInChildren<MeshFilter>()){var r=mf.GetComponent<Renderer>();if(r==null||!r.enabled||!r.gameObject.activeInHierarchy||mf.sharedMesh==null)continue;foreach(var vertex in mf.sharedMesh.vertices){var point=mf.transform.TransformPoint(vertex);if(frame!=null)point=frame.InverseTransformPoint(point);if(initial){bounds=new Bounds(point,Vector3.zero);initial=false;}else bounds.Encapsulate(point);}}if(initial)throw new Exception("No active mesh geometry below "+target.name);return bounds;
    }
    static float RoadY(float z){if(z<218)return .02f;if(z<252)return Mathf.Lerp(.02f,1.02f,(z-218)/34);if(z<=348)return 1.02f;if(z<380)return Mathf.Lerp(1.02f,.02f,(z-348)/32);return .02f;}
    static List<string> Validate(){
        var r=new List<string>();float angle=Quaternion.Angle(beforeRotation,complex.rotation);r.Add((Mathf.Abs(angle-45)<.01f?"PASS":"FAIL")+" activity center rotation delta: "+angle+" degrees");var world=BoundsIn(null,main);r.Add((world.max.x<=-17.5f?"PASS":"FAIL")+" rotated main/plaza eastern edge clear of avenue: x="+world.max.x);
        var body=main.Find("Half_Hexagonal_Brick_Building_With_Open_Lake_Facade");var shade=main.Find("Independent_Entrance_Sunshade");var b=BoundsIn(complex,body);var s=BoundsIn(complex,shade);float gap=b.min.z-s.max.z;r.Add((gap>2?"PASS":"FAIL")+" independent sunshade gap retained: "+gap+" m");
        var rb=BoundsIn(complex,rear);r.Add((rb.min.x>b.max.x+3?"PASS":"FAIL")+" new rear block separated from main building (local x): "+rb.min.x+" vs "+b.max.x);
        int blocked=0,holes=0;foreach(float x in new[]{-9.5f,-4.5f,4.5f,9.5f})for(float z=181;z<=451;z+=2){var hits=Physics.RaycastAll(new Vector3(x,35,z),Vector3.down,55).Where(h=>h.collider.gameObject.activeInHierarchy).OrderByDescending(h=>h.point.y).ToArray();if(hits.Length==0){holes++;continue;}if(hits[0].point.y>RoadY(z)+.19f)blocked++;}r.Add((blocked==0&&holes==0?"PASS":"FAIL")+" road/cycle samples: obstacles="+blocked+", holes="+holes);
        int missing=root.GetComponentsInChildren<Renderer>().Count(x=>x.enabled&&x.gameObject.activeInHierarchy&&x.sharedMaterials.Any(m=>m==null||m.shader==null||m.shader.name=="Hidden/InternalErrorShader"));r.Add((missing==0?"PASS":"FAIL")+" missing materials: "+missing);
        int shore=0;foreach(var q in new[]{new Vector3(-30,0,18),new Vector3(30,0,18),new Vector3(-18,0,18),new Vector3(18,0,18)}){var p=complex.TransformPoint(q);if(p.z<ShoreZ(p.x)+1.5f)shore++;}r.Add((shore==0?"PASS":"FAIL")+" rotated building base intrusions into protected lake bank: "+shore);
        int scripts=SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).Where(t=>t.gameObject.activeInHierarchy).Sum(t=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));r.Add((scripts==0?"PASS":"FAIL")+" missing scripts: "+scripts);return r;
    }
    [MenuItem("Tools/CCU/Views/45 degree activity center")]
    public static void Overview(){Selection.activeObject=null;var v=SceneView.lastActiveSceneView;if(v==null)return;v.in2DMode=false;v.orthographic=false;v.LookAtDirect(new Vector3(-94,5,424),Quaternion.Euler(30,-135,0),72);v.Repaint();}
    static void CapturePreviews(){string output=Path.GetFullPath("outputs/CCUActivityCenter45Preview");Directory.CreateDirectory(output);var front=complex.TransformDirection(Vector3.back);Capture(output+"/front-45-degree.png",complex.position+front*67+Vector3.up*11,complex.position+front*12+Vector3.up*5,61);Capture(output+"/main-and-rear-building.png",new Vector3(-10,67,471),new Vector3(-100,4,424),62);Capture(output+"/lake-bridge-and-complex.png",new Vector3(45,73,310),new Vector3(-62,2,397),66);}
    static void Capture(string path,Vector3 position,Vector3 target,float fov){var g=new GameObject("CCU_45_Temporary_Preview_Camera"){hideFlags=HideFlags.HideAndDontSave};var c=g.AddComponent<Camera>();c.enabled=false;c.clearFlags=CameraClearFlags.Skybox;c.nearClipPlane=.15f;c.farClipPlane=1500;c.fieldOfView=fov;var data=g.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=false;data.renderShadows=true;g.transform.position=position;g.transform.LookAt(target);var rt=new RenderTexture(1600,900,24,RenderTextureFormat.ARGB32);rt.Create();c.targetTexture=rt;c.aspect=1600f/900;var previous=RenderTexture.active;Texture2D tex=null;try{c.Render();RenderTexture.active=rt;tex=new Texture2D(1600,900,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1600,900),0,0);tex.Apply();File.WriteAllBytes(path,tex.EncodeToPNG());}finally{RenderTexture.active=previous;c.targetTexture=null;rt.Release();UnityEngine.Object.DestroyImmediate(rt);if(tex!=null)UnityEngine.Object.DestroyImmediate(tex);UnityEngine.Object.DestroyImmediate(g);}}
}
