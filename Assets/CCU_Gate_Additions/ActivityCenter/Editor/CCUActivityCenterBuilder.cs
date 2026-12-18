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

// One-time editor construction; all geometry is baked, with no new runtime scripts.
[InitializeOnLoad]
public static class CCUActivityCenterBuilder
{
    const string F="Assets/CCU_Gate_Additions/ActivityCenter";
    const string P="Assets/CCU_Gate_Additions/EntranceRefit/Materials/";
    const string ScenePath="Assets/Scenes/FirstPerson_CCU_Gate.unity";
    const string Report=F+"/ActivityCenterBuildReport.txt";
    static Transform gate,bridge,refit,photo,root;
    static Material stone,pale,dark,paving,leaf,leafLight,grass,water,bed,asphalt,white,yellow,metal,brick,glass,roofGlass,pv,plaza,wood;
    static int meshIndex;
    static double next;
    static readonly List<string> notes=new List<string>();
    static readonly List<GameObject> newRoads=new List<GameObject>();
    static CCUActivityCenterBuilder(){EditorApplication.update+=Check;}
    static void Check(){
        if(EditorApplication.timeSinceStartup<next)return;next=EditorApplication.timeSinceStartup+1;
        if(File.Exists(Report)){EditorApplication.update-=Check;return;}
        if(EditorApplication.isCompiling||EditorApplication.isUpdating||Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)return;
        if(SceneManager.GetActiveScene().path!=ScenePath)return;
        EditorApplication.update-=Check;
        try{Build();}catch(Exception e){Directory.CreateDirectory(F);File.WriteAllText(Report,"FAILED\n"+e);Debug.LogException(e);}
    }
    static string Hash(string path){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(path))).Replace("-","");}
    static string Snapshot(GameObject[] objects)=>string.Join("\n",objects.SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).SelectMany(t=>new[]{EditorJsonUtility.ToJson(t.gameObject)}.Concat(t.GetComponents<Component>().Where(c=>c!=null).Select(c=>EditorJsonUtility.ToJson(c)))));
    static Transform Group(string n,Transform parent){var t=new GameObject(n).transform;t.SetParent(parent,false);return t;}
    static Material Existing(string n)=>AssetDatabase.LoadAssetAtPath<Material>(P+n+".mat");
    static Material Mat(string n,string hex,float smooth=.2f,float metallic=0){ColorUtility.TryParseHtmlString(hex,out var c);var m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=n};m.SetColor("_BaseColor",c);m.SetFloat("_Smoothness",smooth);m.SetFloat("_Metallic",metallic);AssetDatabase.CreateAsset(m,F+"/Materials/"+n+".mat");return m;}
    static void Build(){
        if(Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Stop Play mode first.");
        var scene=SceneManager.GetActiveScene();gate=scene.GetRootGameObjects().Single(g=>g.name=="CCU_Gate_Additions").transform;bridge=scene.GetRootGameObjects().Single(g=>g.name=="CCU_CampusBridge_Additions").transform;
        refit=gate.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="CCU_EntranceRefit_Additions");photo=refit.Find("Photo_Based_Entrance_Corrections");
        if(gate.GetComponentsInChildren<Transform>(true).Any(t=>t.name=="CCU_ActivityCenter_And_LakeBoundary"))throw new Exception("Activity center already exists.");
        foreach(var folder in new[]{"Materials","Meshes","Prefabs","Backups","Textures"})Directory.CreateDirectory(F+"/"+folder);
        var originals=scene.GetRootGameObjects().Where(g=>g.transform!=gate&&g.transform!=bridge).ToArray();string snapshot=Snapshot(originals);string originalHash=Hash("Assets/Scenes/FirstPerson.unity");
        var hashes=Directory.GetFiles("Assets","*",SearchOption.AllDirectories).Concat(Directory.GetFiles("ProjectSettings","*",SearchOption.AllDirectories)).Concat(Directory.GetFiles("Packages","*",SearchOption.TopDirectoryOnly)).Where(p=>!p.Replace('\\','/').StartsWith(F+"/")&&p.Replace('\\','/')!=ScenePath&&p.Replace('\\','/')!=ScenePath+".meta").ToDictionary(p=>p,Hash);
        if(!EditorSceneManager.SaveScene(scene,F+"/Backups/Before_ActivityCenter_And_LakeBoundary.unity",true))throw new Exception("Backup failed.");
        SetupMaterials();root=Group("CCU_ActivityCenter_And_LakeBoundary",gate);root.position=Vector3.zero;
        ReplaceOuterFences();TrimApproachAndExtendLake();CloseLakeAccess();CreateActivityCenter();
        Physics.SyncTransforms();if(Snapshot(originals)!=snapshot)throw new Exception("Original objects changed; scene not saved.");
        var checks=Validate();if(checks.Any(s=>s.StartsWith("FAIL")))throw new Exception(string.Join("\n",checks));
        PrefabUtility.SaveAsPrefabAsset(root.gameObject,F+"/Prefabs/ActivityCenter_And_LakeBoundary.prefab");
        PrefabUtility.SaveAsPrefabAsset(gate.gameObject,F+"/Prefabs/CCU_Gate_And_ActivityCenter_Complete.prefab");
        PrefabUtility.SaveAsPrefabAsset(bridge.gameObject,F+"/Prefabs/CCU_Bridge_Current_Complete.prefab");
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        var modified=hashes.Where(k=>!File.Exists(k.Key)||Hash(k.Key)!=k.Value).Select(k=>k.Key).ToArray();
        string report="COMPLETE\nScene: "+ScenePath+"\nBackup preserves current in-memory user edits.\nOriginal scene objects/components unchanged: True\nOriginal FirstPerson.unity unchanged: "+(originalHash==Hash("Assets/Scenes/FirstPerson.unity"))+"\nExisting asset/settings/package files modified: "+modified.Length+"\n"+string.Join("\n",modified)+"\n"+string.Join("\n",checks)+"\n\nChanges:\n"+string.Join("\n",notes)+"\n\nHierarchy:\n"+string.Join("\n",root.Cast<Transform>().Select(t=>t.name))+"\nExterior modeled from supplied photos; dimensions are game-scale estimates, not survey data. Bus shelter is scenery, with no timetable/boarding gameplay. No external models, textures or packages downloaded.\nReferences: https://specialedu.ccu.edu.tw/p/412-1169-1048.php?Lang=zh-tw ; https://www.ccu.edu.tw/p/404-1000-25665.php?Lang=zh-tw\n";
        File.WriteAllText(Report,report);Debug.Log("CCU_ACTIVITY_CENTER_COMPLETE\n"+report);CapturePreviews();Overview();
    }
    static void SetupMaterials(){
        stone=Existing("Granite_Gate_Gray");pale=Existing("Pale_Granite_Columns");dark=Existing("Dark_Gate_Metal");paving=Existing("Gray_Stone_Slabs");leaf=Existing("Dense_Hedge_Green");leafLight=Existing("Sunlit_Leaves");grass=Existing("Garden_Lawn");white=Existing("Warm_White");yellow=Existing("Safety_Yellow");metal=Existing("Lamp_Silver");
        water=AssetDatabase.LoadAssetAtPath<Material>("Assets/CCU_CampusBridge/Materials/Ningjing_Lake_Water.mat");bed=AssetDatabase.LoadAssetAtPath<Material>("Assets/CCU_CampusBridge/Materials/Lake_Bed_And_Shore.mat");asphalt=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Asphalt.mat");
        brick=BrickMaterial();glass=Mat("Atrium_Blue_Glass","#65929B",.7f,.18f);roofGlass=Mat("Pale_Green_Canopy_Glass","#A6C7BE",.62f,.12f);pv=Mat("Photovoltaic_Panels","#344D64",.62f,.25f);wood=Mat("Bus_Stop_Bench_Wood","#7C6750");
        plaza=new Material(paving){name="Activity_Plaza_Stone"};plaza.SetColor("_BaseColor",new Color(.76f,.83f,.86f));AssetDatabase.CreateAsset(plaza,F+"/Materials/Activity_Plaza_Stone.mat");
    }
    static Material BrickMaterial(){
        var tex=new Texture2D(512,512,TextureFormat.RGB24,true){name="Activity_Center_Brick",wrapMode=TextureWrapMode.Repeat};var pixels=new Color[512*512];
        for(int y=0;y<512;y++)for(int x=0;x<512;x++){int row=y/16,xx=(x+(row%2)*16)%32,yy=y%16;float n=(((x/32*17+row*13)%9)-4)*.009f;pixels[y*512+x]=xx<1||yy<1?new Color(.53f,.49f,.43f):new Color(.67f+n,.53f+n,.43f+n);}
        tex.SetPixels(pixels);tex.Apply();string path=F+"/Textures/Activity_Center_Brick.png";File.WriteAllBytes(path,tex.EncodeToPNG());UnityEngine.Object.DestroyImmediate(tex);AssetDatabase.ImportAsset(path);
        var ti=(TextureImporter)AssetImporter.GetAtPath(path);ti.wrapMode=TextureWrapMode.Repeat;ti.SaveAndReimport();var m=Mat("Activity_Center_Warm_Brick","#FFFFFF");m.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(path));m.SetTextureScale("_BaseMap",new Vector2(2,2));EditorUtility.SetDirty(m);AssetDatabase.SaveAssetIfDirty(m);return m;
    }
    static GameObject Prim(string n,Transform p,PrimitiveType type,Vector3 pos,Vector3 scale,Material m,bool collide=false){var g=GameObject.CreatePrimitive(type);g.name=n;g.transform.SetParent(p,false);g.transform.localPosition=pos;g.transform.localScale=scale;g.GetComponent<Renderer>().sharedMaterial=m;if(!collide)UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());return g;}
    static GameObject Box(string n,Transform p,Vector3 pos,Vector3 size,Material m,bool collide=false)=>Prim(n,p,PrimitiveType.Cube,pos,size,m,collide);
    static GameObject Cyl(string n,Transform p,Vector3 pos,float d,float h,Material m,bool collide=false)=>Prim(n,p,PrimitiveType.Cylinder,pos,new Vector3(d,h/2,d),m,collide);
    static void Beam(string n,Transform p,Vector3 a,Vector3 b,float w,float d,Material m,bool collide=false){var g=Box(n,p,(a+b)/2,new Vector3(w,Vector3.Distance(a,b),d),m,collide);g.transform.localRotation=Quaternion.FromToRotation(Vector3.up,(b-a).normalized);}
    static void AddQuad(List<Vector3> v,List<int> t,Vector3 a,Vector3 b,Vector3 c,Vector3 d){int n=v.Count;v.AddRange(new[]{a,b,c,d});if(Vector3.Cross(b-a,c-a).y>=0)t.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});else t.AddRange(new[]{n,n+2,n+1,n,n+3,n+2});}
    static GameObject MeshObject(string n,Transform p,List<Vector3> v,List<int> t,Material m,bool collider=false,Vector2[] uv=null){var mesh=new Mesh{name=n,indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};mesh.SetVertices(v);mesh.SetTriangles(t,0);mesh.uv=uv??v.Select(q=>new Vector2(q.x,q.z)).ToArray();mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,F+"/Meshes/"+(meshIndex++).ToString("D3")+"_"+n+".asset");var g=new GameObject(n,typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(p,false);g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<Renderer>().sharedMaterial=m;if(collider)g.AddComponent<MeshCollider>().sharedMesh=mesh;return g;}
    static GameObject Ribbon(string n,Transform p,float xl,float xr,float za,float zb,float ya,float yb,Material mat,bool collide=true){var v=new List<Vector3>();var t=new List<int>();AddQuad(v,t,new Vector3(xl,ya,za),new Vector3(xl,yb,zb),new Vector3(xr,yb,zb),new Vector3(xr,ya,za));return MeshObject(n,p,v,t,mat,collide);}
    static void Disable(Transform p,params string[] names){foreach(var t in p.GetComponentsInChildren<Transform>(true).Where(t=>names.Contains(t.name)))t.gameObject.SetActive(false);}
    static float RoadY(float z){if(z<218)return .02f;if(z<252)return Mathf.Lerp(.02f,1.02f,(z-218)/34);if(z<=348)return 1.02f;if(z<380)return Mathf.Lerp(1.02f,.02f,(z-348)/32);return .02f;}
    static float Outer(float z){if(z<144)return Mathf.Lerp(35,28,(z-124)/20);if(z<156)return Mathf.Lerp(28,26.5f,(z-144)/12);return Mathf.Lerp(26.5f,35,(z-156)/24);}
    static void ReplaceOuterFences(){
        var p=Group("Stone_Boundary_Wall_Combinations_Both_Sides",root);
        foreach(var t in photo.GetComponentsInChildren<Transform>(true).Where(t=>t.name=="Left_Campus_Boundary_Fence"||t.name=="Right_Campus_Boundary_Fence"))t.gameObject.SetActive(false);
        foreach(int side in new[]{-1,1}){
            var wall=Group(side<0?"Left_Low_Stone_Boundary_Wall_Combination":"Right_Low_Stone_Boundary_Wall_Combination",p);
            for(float z=128;z<179;z+=3.4f){float end=Mathf.Min(179,z+3.4f);var a=new Vector3(side*(Outer(z)-.375f),.17f,z);var b=new Vector3(side*(Outer(end)-.375f),.17f,end);var direction=(b-a).normalized;var rotation=Quaternion.LookRotation(direction);var mid=(a+b)/2;
                var body=Box("Low_Stone_Boundary_Wall",wall,mid+Vector3.up*.85f,new Vector3(.48f,1.65f,Vector3.Distance(a,b)),stone,true);body.transform.localRotation=rotation;
                var cap=Box("Stone_Wall_Coping",wall,mid+Vector3.up*1.74f,new Vector3(.62f,.16f,Vector3.Distance(a,b)),pale);cap.transform.localRotation=rotation;
                var normal=rotation*Vector3.right;foreach(int face in new[]{-1,1}){var ornament=Box("Inset_Diamond_Stone_Detail",wall,mid+Vector3.up*.91f+normal*(face*.27f),new Vector3(.06f,.55f,.55f),pale);ornament.transform.localRotation=rotation*Quaternion.Euler(45,0,0);}
                Box("Adjoining_Wall_Granite_Pier",wall,a+Vector3.up*1.67f,new Vector3(.64f,3.34f,.64f),pale,true);Box("Pier_Dark_Square_Cap",wall,a+Vector3.up*3.39f,new Vector3(.82f,.28f,.82f),stone);
                Box("Pier_Inset_Lantern",wall,a+Vector3.up*3.04f,new Vector3(.69f,.32f,.69f),dark);
            }
            CombineVisible(wall,"Stone_Boundary_Combined");
        }
        notes.Add("Both continuous metal fence assemblies replaced by low granite wall panels, coping, diamond insets and stone piers matching the existing Low_Stone_Boundary_Wall vocabulary.");
    }
    static void TrimApproachAndExtendLake(){
        var p=Group("Trimmed_Approach_And_Extended_Ningjing_Lake",root);
        Disable(gate,"Campus_Ground_Extension_Beyond_Old_Map");
        var lake=bridge.Find("Ningjing_Lake_And_Lower_Banks");Disable(lake,"South_Grassed_Sloping_Bank","Lakeside_Descending_Step","Lower_Lake_Walk","South_Retaining_Stone_Base");
        foreach(var t in lake.GetComponentsInChildren<Transform>(true).Where(t=>t.name=="Lake_Name_Stone"||t.name=="Ningjing_Lake_Name"))t.position+=new Vector3(0,0,-32);
        // Only keep foundations beneath the retained sidewalks, parking and the small tree corner.
        Box("Left_Corner_Only_Foundation",p,new Vector3(-24.5f,-.3f,205),new Vector3(18,.6f,10),stone,true);
        Box("Right_Parking_Only_Foundation",p,new Vector3(25.5f,-.3f,207),new Vector3(20,.6f,14),stone,true);
        foreach(int side in new[]{-1,1})Box("Narrow_Southern_Shore_Rim",p,new Vector3(side*72,-.3f,201.6f),new Vector3(77,.6f,3.2f),grass,true);
        foreach(var t in lake.Cast<Transform>().Where(t=>t.name=="West_Bank_Ground"||t.name=="East_Bank_Ground")){t.position=new Vector3(t.position.x,t.position.y,283);t.localScale=new Vector3(t.localScale.x,t.localScale.y,166);}
        Ribbon("New_South_Lake_Water",p,-90,90,200,248,-7.3f,-7.3f,water,false);
        Box("Extended_Submerged_Lake_Bed",p,new Vector3(0,-9.4f,224),new Vector3(180,.5f,48),bed,true);
        foreach(int side in new[]{-1,1}){
            var v=new List<Vector3>();var triangles=new List<int>();
            Func<float,float> shore=x=>side<0?(x< -35?203.2f:x< -31.5f?Mathf.Lerp(203.2f,209.8f,(x+35)/3.5f):209.8f):(x>38?203.2f:x>35?Mathf.Lerp(214.4f,203.2f,(x-35)/3):214.4f);
            float left=side<0?-90:15.9f,right=side<0?-15.9f:90;
            for(float x=left;x<right;x+=.5f){float xx=Mathf.Min(right,x+.5f),a=shore(x),b=shore(xx);AddQuad(v,triangles,new Vector3(x,0,a),new Vector3(x,-9,a+8),new Vector3(xx,-9,b+8),new Vector3(xx,0,b));}
            MeshObject("Reshaped_South_Shore_"+side,p,v,triangles,grass,true);
            float upper=side*110,lower=side*90;v.Clear();triangles.Clear();AddQuad(v,triangles,new Vector3(upper,0,200),new Vector3(upper,0,248),new Vector3(lower,-9,248),new Vector3(lower,-9,200));MeshObject("Extended_Outer_Sloping_Bank_"+side,p,v,triangles,grass,true);
        }
        // The road approach becomes a narrow supported causeway instead of two broad flat filler plots.
        for(float z=200;z<252;z+=2){float h=RoadY(z);Box("Narrow_Causeway_Edge_Support",p,new Vector3(0,h-.42f,z+1),new Vector3(31.8f,.8f,2.04f),stone,true);}
        foreach(float z in new[]{221f,233,245})foreach(int side in new[]{-1,1}){float top=RoadY(z)-.82f;Box("Approach_Water_Pier",p,new Vector3(side*12,(-9+top)/2,z),new Vector3(1.1f,top+9,1.8f),pale,true);}
        notes.Add("Removed the old 130 m wide approach ground extension. The two red-marked flat plots now open down toward the lake; only retained corner/parking foundations and a narrow road causeway remain. Descending lake steps and lower path disabled.");
    }
    static void AppendBox(List<Vector3> v,List<int> t,Vector3 centre,Vector3 size,Quaternion rotation){
        Vector3[] q={new Vector3(-1,-1,-1),new Vector3(1,-1,-1),new Vector3(1,1,-1),new Vector3(-1,1,-1),new Vector3(-1,-1,1),new Vector3(1,-1,1),new Vector3(1,1,1),new Vector3(-1,1,1)};int[][] faces={new[]{0,3,2,1},new[]{4,5,6,7},new[]{0,4,7,3},new[]{1,2,6,5},new[]{3,7,6,2},new[]{0,1,5,4}};
        foreach(var face in faces){int n=v.Count;foreach(int i in face)v.Add(centre+rotation*Vector3.Scale(q[i],size/2));t.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});}
    }
    static void HedgePath(Transform parent,string name,Vector2[] points,bool roadEdge=false){
        var p=Group(name,parent);var v=new List<Vector3>();var t=new List<int>();
        for(int leg=0;leg<points.Length-1;leg++){
            var a=points[leg];var b=points[leg+1];float length=Vector2.Distance(a,b);var rotation=Quaternion.LookRotation(new Vector3(b.x-a.x,0,b.y-a.y));int count=Mathf.CeilToInt(length/1.2f);
            for(int i=0;i<count;i++){var q=Vector2.Lerp(a,b,(i+.5f)/count);float floor=roadEdge?RoadY(q.y)+.15f:.15f;AppendBox(v,t,new Vector3(q.x,floor+.59f,q.y),new Vector3(1.1f,1.18f,length/count+.08f),rotation);AppendBox(v,t,new Vector3(q.x,floor+1.18f,q.y),new Vector3(.82f,.23f,length/count+.08f),rotation);}
            // Tall, continuous non-trigger colliders prevent a player or motorcycle jumping through a low visual hedge.
            int segments=Mathf.CeilToInt(length/4);for(int i=0;i<segments;i++){var aa=Vector2.Lerp(a,b,(float)i/segments);var bb=Vector2.Lerp(a,b,(float)(i+1)/segments);var q=(aa+bb)/2;float floor=roadEdge?RoadY(q.y)+.1f:0;
                var g=new GameObject("Lake_No_Entry_Collider",typeof(BoxCollider));g.transform.SetParent(p,false);g.transform.localPosition=new Vector3(q.x,floor+2,q.y);g.transform.localRotation=rotation;g.GetComponent<BoxCollider>().size=new Vector3(1.15f,4.4f,Vector2.Distance(aa,bb)+.15f);
            }
        }
        MeshObject("Continuous_Protective_Lake_Hedge",p,v,t,leaf);
    }
    static void CloseLakeAccess(){
        var p=Group("Closed_Lake_Perimeter_Hedges_And_Blockers",root);Disable(photo,"Continuous_PreBridge_Protective_Hedges");
        HedgePath(p,"Left_Shore_Closed_Outer_Perimeter",new[]{new Vector2(-15.35f,209.2f),new Vector2(-31.5f,209.2f),new Vector2(-35,202.4f),new Vector2(-109,202.4f),new Vector2(-109,366),new Vector2(-15.35f,366)});
        HedgePath(p,"Right_Shore_Closed_Outer_Perimeter",new[]{new Vector2(15.35f,213.8f),new Vector2(35,213.8f),new Vector2(38,202.4f),new Vector2(109,202.4f),new Vector2(109,366),new Vector2(15.35f,366)});
        foreach(int side in new[]{-1,1})HedgePath(p,"Bridge_And_Approach_Lake_Side_"+side,new[]{new Vector2(side*15.35f,side<0?209.2f:213.8f),new Vector2(side*15.35f,366)},true);
        HedgePath(p,"Retained_Parking_Outer_Hedge",new[]{new Vector2(34.5f,179),new Vector2(34.5f,213.8f)});
        HedgePath(p,"Left_Front_Apron_Outer_Hedge",new[]{new Vector2(-30,179),new Vector2(-30,148 + CampusAvenueBuilder.SideC - CampusAvenueBuilder.SideHw - .3f)});
        var sign=SignMat("LakeRestrictedArea");foreach(int side in new[]{-1,1})Sign("Lake_Closed_Access_Sign",p,new Vector3(side*26,1.3f,side<0?208.5f:213.2f),new Vector2(3,.53f),sign);
        notes.Add("Both lake halves are enclosed by visible hedge loops plus continuous non-trigger collision barriers; approach, bridge edges, far shore and outer banks protected. Existing road/bicycle corridors remain open.");
    }
    static Material SignMat(string name){string path=F+"/Textures/"+name+".png";AssetDatabase.ImportAsset(path);var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(path);if(tex==null)throw new Exception("Missing local sign "+name);var m=new Material(Shader.Find("Universal Render Pipeline/Unlit")){name=name};m.SetTexture("_BaseMap",tex);m.SetColor("_BaseColor",Color.white);AssetDatabase.CreateAsset(m,F+"/Materials/"+name+".mat");return m;}
    static void Sign(string name,Transform p,Vector3 pos,Vector2 size,Material m,float yaw=0){var g=Prim(name,p,PrimitiveType.Quad,pos,new Vector3(size.x,size.y,1),m);g.transform.localRotation=Quaternion.Euler(0,yaw,0);}
    static void CreateActivityCenter(){
        var p=Group("Activity_Center_Plaza_After_Bridge_Left",root);
        // Clear only our previously generated planting within the new exterior envelope.
        int cleared=0;var landscape=bridge.Find("Lakeside_Planting_And_Paths");foreach(Transform t in landscape){var rr=t.GetComponentsInChildren<Renderer>();if(rr.Length==0)continue;var b=rr[0].bounds;foreach(var r in rr)b.Encapsulate(r.bounds);if(t.gameObject.activeSelf&&b.center.x< -14&&b.center.x> -98&&b.center.z>369&&b.center.z<446){t.gameObject.SetActive(false);cleared++;}}
        Box("Activity_Center_Ground_Platform",p,new Vector3(-55,-.3f,411),new Vector3(82,.6f,66),grass,true);
        Ribbon("Open_Stone_Activity_Plaza",p,-50,-14.7f,382,439,.17f,.17f,plaza);
        Ribbon("Plaza_Southern_Walkway",p,-94,-11.5f,380,382,.17f,.17f,paving);
        // A short left turn immediately after the bridge gives access to the activity-center frontage.
        newRoads.Add(Ribbon("After_Bridge_Left_Turn_Access_Road",p,-94,0,372,380,RoadY(372),RoadY(380),asphalt));
        var oldWalk=refit.Find("Symmetric_Bicycle_Lanes_And_Bridge_Walkways").Find("Left_Pedestrian_Walkway_2");if(oldWalk!=null)oldWalk.gameObject.SetActive(false);
        Ribbon("Shortened_Left_Bridge_Exit_Walk",p,-14.7f,-11.5f,348,372,RoadY(348)+.15f,RoadY(372)+.15f,paving);
        for(float z=373;z<379.5f;z+=1.1f)Ribbon("Left_Turn_Pedestrian_Crossing",p,-17,-12,z,z+.5f,RoadY(z)+.022f,RoadY(z+.5f)+.022f,white,false);
        for(float x=-90;x< -15;x+=4)Ribbon("Left_Turn_Centre_Dashes",p,x,x+2,375.93f,376.07f,RoadY(376)+.02f,RoadY(376)+.02f,yellow,false);
        var extension=Group("Avenue_Extension_Beside_Activity_Center",p);
        Box("Avenue_Continuation_Ground_Support",extension,new Vector3(0,-.3f,424),new Vector3(31.8f,.6f,40),grass,true);
        newRoads.Add(Ribbon("Main_Road_Extension",extension,-7.5f,7.5f,404,444,.02f,.02f,asphalt));newRoads.Add(Ribbon("Left_Cycle_Extension",extension,-11.5f,-7.5f,404,444,.02f,.02f,asphalt));newRoads.Add(Ribbon("Right_Cycle_Extension",extension,7.5f,11.5f,404,444,.02f,.02f,asphalt));
        foreach(int side in new[]{-1,1}){Ribbon("Sidewalk_Extension",extension,side<0?-14.7f:11.5f,side<0?-11.5f:14.7f,404,444,.17f,.17f,paving);foreach(float xx in new[]{7.5f,11.3f})Ribbon("Cycle_Edge_Extension",extension,side*xx-.05f,side*xx+.05f,404,444,.04f,.04f,white,false);}
        foreach(float x in new[]{-.15f,.15f})Ribbon("Centre_Yellow_Extension",extension,x-.045f,x+.045f,404,444,.04f,.04f,yellow,false);
        var building=Group("Brick_Activity_Center_With_Glass_Steel_Roof",p);building.localPosition=new Vector3(-64,0,409);building.localRotation=Quaternion.Euler(0,-90,0);
        BuildBuilding(building);BuildPlazaFurniture(p);BuildBusStop(p);
        notes.Add("Activity center and stone plaza added on the left after the bridge, facing the avenue; a left-turn access road and avenue continuation added. Cleared only generated planting in the new envelope: "+cleared);
        notes.Add("Facade follows reference photos: warm brick wings, glazed atrium, silver diagonal bracing, folded photovoltaic roof, raised pale-green entrance canopy, large cylindrical columns and side tower. Bus shelter, benches, stop sign, notice boards and bicycle racks added.");
    }
    static void BuildBuilding(Transform p){
        foreach(int side in new[]{-1,1}){
            Box("Warm_Brick_Side_Wing",p,new Vector3(side*18.5f,6.7f,1),new Vector3(17,13.4f,27),brick,true);
            Box("Granite_Wing_Plinth",p,new Vector3(side*18.5f,.65f,1),new Vector3(17.2f,1.3f,27.2f),stone);
            for(float z=-8;z<12;z+=4)foreach(float y in new[]{3.1f,7.1f,10.8f}){
                Box("Side_Window_Frame",p,new Vector3(side*27.05f,y,z),new Vector3(.12f,2.6f,2.6f),dark);
                Box("Side_Tinted_Window",p,new Vector3(side*27.13f,y,z),new Vector3(.035f,2.3f,2.3f),glass);
            }
        }
        Box("Rear_Brick_Connection",p,new Vector3(0,6.7f,10),new Vector3(22,13.4f,9),brick,true);
        Box("Glazed_Central_Atrium",p,new Vector3(0,7.2f,-8.1f),new Vector3(20,14.1f,8.5f),glass,true);
        foreach(float x in new[]{-10f,-5,0,5,10})Beam("Atrium_Steel_Vertical",p,new Vector3(x,.3f,-12.5f),new Vector3(x,15,-12.5f),.14f,.16f,metal);
        foreach(float y in new[]{.4f,4,7.6f,11.2f,14.7f})Beam("Atrium_Steel_Crossbar",p,new Vector3(-10,y,-12.56f),new Vector3(10,y,-12.56f),.13f,.13f,metal);
        foreach(int side in new[]{-1,1}){Beam("Atrium_Diagonal_Brace",p,new Vector3(side*10,4,-12.65f),new Vector3(0,11.2f,-12.65f),.2f,.18f,metal);Beam("Atrium_Upper_Diagonal_Brace",p,new Vector3(side*10,11.2f,-12.65f),new Vector3(0,15,-12.65f),.2f,.18f,metal);}
        float[] xx={-22,-11,0,11,22};float[] yy={15.8f,18.5f,15.8f,18.5f,15.8f};
        for(int i=0;i<4;i++){
            var v=new List<Vector3>();var t=new List<int>();AddQuad(v,t,new Vector3(xx[i],yy[i],-13.8f),new Vector3(xx[i],yy[i],9),new Vector3(xx[i+1],yy[i+1],9),new Vector3(xx[i+1],yy[i+1],-13.8f));MeshObject("Folded_Photovoltaic_Roof_Panel",p,v,t,pv);
            for(float z=-13.8f;z<=9;z+=2.85f)Beam("Roof_Panel_Steel_Grid",p,new Vector3(xx[i],yy[i]+.06f,z),new Vector3(xx[i+1],yy[i+1]+.06f,z),.085f,.085f,metal);
            for(int j=0;j<=6;j++){float f=j/6f;Beam("Roof_Longitudinal_Steel_Grid",p,new Vector3(Mathf.Lerp(xx[i],xx[i+1],f),Mathf.Lerp(yy[i],yy[i+1],f)+.06f,-13.8f),new Vector3(Mathf.Lerp(xx[i],xx[i+1],f),Mathf.Lerp(yy[i],yy[i+1],f)+.06f,9),.065f,.065f,metal);}
        }
        for(float x=-31;x<31;x+=4.8f){
            var v=new List<Vector3>();var t=new List<int>();AddQuad(v,t,new Vector3(x,7.8f,-12.5f),new Vector3(x,9.3f,-20),new Vector3(x+4.7f,9.3f,-20),new Vector3(x+4.7f,7.8f,-12.5f));MeshObject("Raised_Pale_Green_Entrance_Canopy",p,v,t,roofGlass);
            Beam("Canopy_Exposed_Rafter",p,new Vector3(x,7.65f,-12.5f),new Vector3(x,9.4f,-20.4f),.18f,.18f,dark);
        }
        Beam("Canopy_Front_Fascia",p,new Vector3(-31,9.22f,-20.1f),new Vector3(31,9.22f,-20.1f),.22f,.22f,metal);
        foreach(float x in new[]{-26f,-12,12,26}){Cyl("Large_Entrance_Granite_Column",p,new Vector3(x,4.05f,-18),.95f,7.8f,pale,true);Cyl("Column_Stone_Base",p,new Vector3(x,.4f,-18),1.3f,.48f,stone,true);}
        Box("Entrance_Name_Fascia",p,new Vector3(0,4.2f,-13),new Vector3(16,.9f,.65f),dark,true);Sign("Activity_Center_Name",p,new Vector3(0,4.2f,-13.34f),new Vector2(13,.83f),SignMat("ActivityCenterName"));
        Box("Large_Front_Information_Screen_Frame",p,new Vector3(0,6.85f,-13),new Vector3(9.5f,4.2f,.35f),dark);Sign("Campus_Information_Display",p,new Vector3(0,6.85f,-13.2f),new Vector2(9.1f,3.85f),SignMat("ActivityCenterScreen"));
        for(int i=0;i<4;i++){float x=-4.2f+i*2.8f;Box("Entry_Glass_Door",p,new Vector3(x,1.9f,-12.7f),new Vector3(2.65f,3.4f,.1f),glass,true);foreach(int side in new[]{-1,1})Box("Door_Metal_Frame",p,new Vector3(x+side*1.35f,1.9f,-12.8f),new Vector3(.075f,3.5f,.14f),metal);Box("Door_Pull_Handle",p,new Vector3(x+.7f,1.6f,-12.9f),new Vector3(.06f,.65f,.08f),metal);}
        foreach(int side in new[]{-1,1})for(float x=17;x<32;x+=4.5f){Box("Side_Colonnade_Column",p,new Vector3(side*x,2.5f,-14.6f),new Vector3(.6f,4.6f,.6f),pale,true);Box("Side_Colonnade_Fascia",p,new Vector3(side*x,4.8f,-14.6f),new Vector3(4.6f,.5f,3.2f),stone,true);}
        var tower=Group("Pale_Side_Tower_From_Reference",p);float tx=33,tz=8;
        Box("Tower_Stone_Core",tower,new Vector3(tx,10.5f,tz),new Vector3(4.2f,21,4.2f),pale,true);
        for(float y=3.4f;y<21;y+=4.2f){Box("Tower_White_Collar",tower,new Vector3(tx,y,tz),new Vector3(5,.55f,5),white);foreach(int side in new[]{-1,1})Box("Tower_Vertical_Recess",tower,new Vector3(tx+side*2.13f,y+1.8f,tz),new Vector3(.06f,2.4f,1.05f),dark);}
        Box("Tower_Wide_Cap",tower,new Vector3(tx,22,tz),new Vector3(5.7f,.55f,5.7f),stone);foreach(int side in new[]{-1,1})Cyl("Tower_Antenna",tower,new Vector3(tx+side*.8f,24,tz),.04f,3.8f,metal);
        CombineVisible(p,"Activity_Center_Baked");
    }
    static void BuildPlazaFurniture(Transform p){
        var f=Group("Activity_Plaza_Lamps_Planters_Noticeboards_And_Bikes",p);var notice=SignMat("ActivityNotice");
        for(float z=386;z<437;z+=9){Cyl("Slender_Plaza_Light",f,new Vector3(-26,2.9f,z),.16f,5.5f,metal);Box("Vertical_Plaza_Lamp_Diffuser",f,new Vector3(-26,4.9f,z),new Vector3(.23f,1.1f,.23f),white);}
        foreach(float z in new[]{387f,409,432}){
            Box("Brick_Plaza_Planter",f,new Vector3(-36,.52f,z),new Vector3(3.2f,.75f,3.2f),brick,true);Box("Planter_Green_Foliage",f,new Vector3(-36,1.15f,z),new Vector3(2.8f,1,2.8f),leaf);
            Box("Noticeboard_Metal_Frame",f,new Vector3(-32,1.9f,z+2.2f),new Vector3(.16f,2.8f,1.65f),metal,true);Sign("Campus_Activity_Noticeboard",f,new Vector3(-31.91f,1.9f,z+2.2f),new Vector2(1.5f,2.55f),notice,-90);
            Box("Stone_Plaza_Bench",f,new Vector3(-40,.55f,z+4),new Vector3(1.2f,.45f,3.6f),pale,true);
        }
        var bikeAsset=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/CCU_Gate_Additions/EntranceRefit/Prefabs/Static_Bicycle.prefab");
        for(int row=0;row<2;row++)for(int i=0;i<12;i++){var g=(GameObject)PrefabUtility.InstantiatePrefab(bikeAsset);g.name="Activity_Plaza_Parked_Bicycle";g.transform.SetParent(f,false);g.transform.localPosition=new Vector3(-44+row*4,.18f,386+i*4.1f);g.transform.localRotation=Quaternion.Euler(0,90,0);}
        CombineVisible(f,"Plaza_Furniture_Baked");
    }
    static void BuildBusStop(Transform p){
        var b=Group("Activity_Center_Front_Bus_Stop",p);b.localPosition=new Vector3(-18.5f,0,396);b.localRotation=Quaternion.Euler(0,-90,0);
        Box("Bus_Stop_Paved_Platform",b,new Vector3(0,.11f,0),new Vector3(11,.22f,5),paving,true);
        foreach(float x in new[]{-4.5f,0,4.5f})Cyl("Shelter_Silver_Post",b,new Vector3(x,1.75f,1),.12f,3.2f,metal,true);
        var roof=Box("Bus_Shelter_Light_Canopy",b,new Vector3(0,3.42f,-.1f),new Vector3(11.5f,.18f,4.8f),roofGlass);roof.transform.localRotation=Quaternion.Euler(-6,0,0);
        Box("Shelter_Rear_Wind_Screen",b,new Vector3(0,1.55f,1.16f),new Vector3(10,2.35f,.07f),glass,true);
        foreach(float x in new[]{-2.5f,2.5f}){Box("Bus_Stop_Wood_Bench",b,new Vector3(x,.63f,.4f),new Vector3(3.8f,.16f,.65f),wood,true);foreach(int side in new[]{-1,1})Box("Bench_Metal_Leg",b,new Vector3(x+side*1.35f,.36f,.4f),new Vector3(.12f,.52f,.35f),metal);}
        var name=SignMat("ActivityBusStop");Box("Bus_Stop_Name_Fascia",b,new Vector3(0,3.02f,-1.5f),new Vector3(10,.7f,.15f),dark);Sign("Bus_Stop_Name",b,new Vector3(0,3.02f,-1.59f),new Vector2(9.7f,.65f),name);
        Cyl("Bus_Stop_Sign_Pole",b,new Vector3(-5.5f,1.6f,-1.8f),.09f,3,metal,true);Sign("Roadside_Bus_Stop_Panel",b,new Vector3(-5.5f,2.48f,-1.87f),new Vector2(1.9f,.58f),name);
        var timetable=SignMat("ActivityBusTimetable");Box("Timetable_Backing",b,new Vector3(4.1f,1.9f,1.05f),new Vector3(1.2f,1.7f,.08f),dark);Sign("Bus_Information_Panel",b,new Vector3(4.1f,1.9f,.99f),new Vector2(1.13f,1.6f),timetable);
        CombineVisible(b,"Bus_Stop_Baked");
    }
    static void CombineVisible(Transform p,string prefix){
        var source=p.GetComponentsInChildren<MeshFilter>().Where(m=>m.GetComponent<Renderer>()!=null&&m.GetComponent<Renderer>().enabled&&m.gameObject.activeInHierarchy).ToArray();int index=0;
        foreach(var materialGroup in source.GroupBy(m=>m.GetComponent<Renderer>().sharedMaterial)){
            var mesh=new Mesh{name=prefix+"_"+index,indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};mesh.CombineMeshes(materialGroup.Select(m=>new CombineInstance{mesh=m.sharedMesh,transform=p.worldToLocalMatrix*m.transform.localToWorldMatrix}).ToArray(),true,true);mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,F+"/Meshes/"+prefix+"_"+index+".asset");var g=new GameObject(prefix+"_"+index,typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(p,false);g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<Renderer>().sharedMaterial=materialGroup.Key;index++;
        }
        foreach(var m in source)m.GetComponent<Renderer>().enabled=false;
    }
    static List<string> Validate(){
        var r=new List<string>();int missing=root.GetComponentsInChildren<Renderer>().Count(x=>x.enabled&&x.sharedMaterials.Any(m=>m==null||m.shader==null||m.shader.name=="Hidden/InternalErrorShader"));r.Add((missing==0?"PASS":"FAIL")+" missing new materials: "+missing);
        int blocked=0,holes=0;foreach(float x in new[]{-9.5f,-4.5f,4.5f,9.5f})for(float z=181;z<=443;z+=2){var hits=Physics.RaycastAll(new Vector3(x,30,z),Vector3.down,50).Where(h=>h.collider.gameObject.activeInHierarchy).OrderByDescending(h=>h.point.y).ToArray();if(hits.Length==0){holes++;continue;}if(hits[0].point.y>RoadY(z)+.19f)blocked++;}r.Add((blocked==0&&holes==0?"PASS":"FAIL")+" road/cycle corridor samples: obstacles="+blocked+", holes="+holes);
        foreach(float x in new[]{-30f,30}){var hits=Physics.RaycastAll(new Vector3(x,2,230),Vector3.down,25).Where(h=>h.collider.gameObject.activeInHierarchy).ToArray();bool flat=hits.Any(h=>h.point.y> -2);r.Add((!flat?"PASS":"FAIL")+" former red-marked flat plot removed at x="+x+", z=230");}
        var hedge=root.Find("Closed_Lake_Perimeter_Hedges_And_Blockers");int open=0;foreach(var t in hedge.GetComponentsInChildren<BoxCollider>()){if(t.isTrigger||!t.enabled)open++;}r.Add((open==0?"PASS":"FAIL")+" lake collision barriers: "+hedge.GetComponentsInChildren<BoxCollider>().Length+", invalid="+open);
        int metalFences=photo.GetComponentsInChildren<Transform>().Count(t=>t.name=="Continuous_Metal_Rails_And_Pickets"&&t.gameObject.activeInHierarchy);r.Add((metalFences==0?"PASS":"FAIL")+" old continuous metal fence assemblies active: "+metalFences);
        int scripts=SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).Where(t=>t.gameObject.activeInHierarchy).Sum(t=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));r.Add((scripts==0?"PASS":"FAIL")+" missing scripts: "+scripts);return r;
    }
    [MenuItem("Tools/CCU/Views/Activity center and plaza")]
    public static void Overview(){Selection.activeObject=null;var v=SceneView.lastActiveSceneView;if(v==null)return;v.in2DMode=false;v.orthographic=false;v.LookAtDirect(new Vector3(-48,3,405),Quaternion.Euler(28,-63,0),55);v.Repaint();}
    static void CapturePreviews(){var output=Path.GetFullPath("outputs/CCUActivityCenterPreview");Directory.CreateDirectory(output);Capture(output+"/activity-center-plaza.png",new Vector3(-5,19,384),new Vector3(-61,7,409),66);Capture(output+"/activity-center-front.png",new Vector3(-28,5.2f,409),new Vector3(-63,7.5f,409),66);Capture(output+"/bus-stop.png",new Vector3(-8,3.3f,388),new Vector3(-19,1.9f,397),62);Capture(output+"/lake-and-trimmed-approach.png",new Vector3(75,40,180),new Vector3(0,-2,270),68);Capture(output+"/stone-boundary-wall.png",new Vector3(39,4.5f,130),new Vector3(27,1.8f,154),65);}
    public static void Polish(){
        if(Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Stop Play mode first.");
        var scene=SceneManager.GetActiveScene();gate=scene.GetRootGameObjects().Single(g=>g.name=="CCU_Gate_Additions").transform;bridge=scene.GetRootGameObjects().Single(g=>g.name=="CCU_CampusBridge_Additions").transform;refit=gate.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="CCU_EntranceRefit_Additions");photo=refit.Find("Photo_Based_Entrance_Corrections");root=gate.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="CCU_ActivityCenter_And_LakeBoundary");
        var originals=scene.GetRootGameObjects().Where(g=>g.transform!=gate&&g.transform!=bridge).ToArray();var snapshot=Snapshot(originals);
        metal=Existing("Lamp_Silver");grass=Existing("Garden_Lawn");
        foreach(string file in new[]{"Pale_Green_Canopy_Glass","Photovoltaic_Panels"}){var mat=AssetDatabase.LoadAssetAtPath<Material>(F+"/Materials/"+file+".mat");mat.SetFloat("_Cull",0);EditorUtility.SetDirty(mat);AssetDatabase.SaveAssetIfDirty(mat);}
        var center=root.Find("Activity_Center_Plaza_After_Bridge_Left");var building=center.Find("Brick_Activity_Center_With_Glass_Steel_Roof");Unbake(building,"Activity_Center_Baked");
        building.Find("Activity_Center_Name").localScale=new Vector3(10,.98f,1);var fascia=building.Find("Entrance_Name_Fascia");fascia.localScale=new Vector3(16,1.1f,.65f);
        if(building.Find("Roof_Truss_Support")==null){float[] xs={-22,-11,0,11,22};float[] ys={15.8f,18.5f,15.8f,18.5f,15.8f};for(int i=0;i<xs.Length;i++)foreach(float z in new[]{-10f,6})Beam("Roof_Truss_Support",building,new Vector3(xs[i],i==2?14.5f:13.4f,z),new Vector3(xs[i],ys[i],z),.18f,.18f,metal);}
        CombineVisible(building,"Activity_Center_Polished");
        var furniture=center.Find("Activity_Plaza_Lamps_Planters_Noticeboards_And_Bikes");Unbake(furniture,"Plaza_Furniture_Baked");
        var bikes=furniture.Cast<Transform>().Where(t=>t.name=="Activity_Plaza_Parked_Bicycle").ToList();var asset=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/CCU_Gate_Additions/EntranceRefit/Prefabs/Static_Bicycle.prefab");
        while(bikes.Count<40){var g=(GameObject)PrefabUtility.InstantiatePrefab(asset);g.name="Activity_Plaza_Parked_Bicycle";g.transform.SetParent(furniture,false);bikes.Add(g.transform);}
        for(int i=0;i<bikes.Count;i++){int cluster=i/20,row=i%20/10,index=i%10;bikes[i].localPosition=new Vector3(-45+row*4,.18f,(cluster==0?385.5f:421)+index*1.35f);bikes[i].localRotation=Quaternion.Euler(0,90,0);}
        foreach(int cluster in new[]{0,1})foreach(float x in new[]{-45f,-41})Beam("Organized_Bicycle_Rack_Rail",furniture,new Vector3(x,.6f,cluster==0?384.8f:420.3f),new Vector3(x,.6f,cluster==0?398.6f:434.1f),.06f,.06f,metal);
        CombineVisible(furniture,"Plaza_Furniture_Polished");
        var stop=center.Find("Activity_Center_Front_Bus_Stop");Unbake(stop,"Bus_Stop_Baked");var sign=stop.Find("Bus_Stop_Name");sign.localPosition=new Vector3(0,2.78f,-1.59f);sign.localScale=new Vector3(9.7f,.85f,1);var stopFascia=stop.Find("Bus_Stop_Name_Fascia");stopFascia.localPosition=new Vector3(0,2.78f,-1.5f);stopFascia.localScale=new Vector3(10,.95f,.15f);CombineVisible(stop,"Bus_Stop_Polished");
        var landscape=bridge.Find("Lakeside_Planting_And_Paths");int removed=0;foreach(Transform tr in landscape){var renderers=tr.GetComponentsInChildren<Renderer>();if(renderers.Length==0)continue;var bounds=renderers[0].bounds;foreach(var r in renderers)bounds.Encapsulate(r.bounds);if((tr.name=="Lakeside_Broadleaf_Tree"||tr.name=="Bank_Hedge")&&bounds.center.z>214&&bounds.center.z<248&&Mathf.Abs(bounds.center.x)<108&&tr.gameObject.activeSelf){tr.gameObject.SetActive(false);removed++;}}
        var bank=root.Find("Trimmed_Approach_And_Extended_Ningjing_Lake");foreach(int side in new[]{-1,1}){var v=new List<Vector3>();var triangles=new List<int>();AddQuad(v,triangles,new Vector3(side*110,0,352),new Vector3(side*110,0,366),new Vector3(side*90,-9,366),new Vector3(side*90,-9,352));MeshObject("Closed_North_Outer_Shore_Corner_"+side,bank,v,triangles,grass,true);}
        Physics.SyncTransforms();if(Snapshot(originals)!=snapshot)throw new Exception("Original objects changed.");var checks=Validate();
        int blockedLeftTurn=0;for(float x=-90;x< -12;x+=2){var hits=Physics.RaycastAll(new Vector3(x,15,376),Vector3.down,30).Where(h=>h.collider.gameObject.activeInHierarchy).OrderByDescending(h=>h.point.y).ToArray();if(hits.Length==0||hits[0].point.y>RoadY(376)+.19f)blockedLeftTurn++;}checks.Add((blockedLeftTurn==0?"PASS":"FAIL")+" left-turn access samples blocked: "+blockedLeftTurn);
        var perimeter=root.Find("Closed_Lake_Perimeter_Hedges_And_Blockers");int gaps=0;var probes=new[]{new[]{new Vector3(-70,1,200),new Vector3(-70,1,205)},new[]{new Vector3(70,1,200),new Vector3(70,1,205)},new[]{new Vector3(-113,1,280),new Vector3(-106,1,280)},new[]{new Vector3(113,1,280),new Vector3(106,1,280)},new[]{new Vector3(-70,1,369),new Vector3(-70,1,363)},new[]{new Vector3(70,1,369),new Vector3(70,1,363)},new[]{new Vector3(-13,2,300),new Vector3(-18,2,300)},new[]{new Vector3(13,2,300),new Vector3(18,2,300)},new[]{new Vector3(-13,1,230),new Vector3(-18,1,230)},new[]{new Vector3(13,1,230),new Vector3(18,1,230)}};
        foreach(var pair in probes)if(!Physics.RaycastAll(pair[0],(pair[1]-pair[0]).normalized,Vector3.Distance(pair[0],pair[1])).Any(h=>h.collider.transform.IsChildOf(perimeter)))gaps++;
        checks.Add((gaps==0?"PASS":"FAIL")+" lake/bridge boundary crossing probes without blocker: "+gaps);if(checks.Any(s=>s.StartsWith("FAIL")))throw new Exception(string.Join("\n",checks));
        PrefabUtility.SaveAsPrefabAsset(root.gameObject,F+"/Prefabs/ActivityCenter_And_LakeBoundary.prefab");PrefabUtility.SaveAsPrefabAsset(gate.gameObject,F+"/Prefabs/CCU_Gate_And_ActivityCenter_Complete.prefab");PrefabUtility.SaveAsPrefabAsset(bridge.gameObject,F+"/Prefabs/CCU_Bridge_Current_Complete.prefab");EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        File.AppendAllText(Report,"\nFINAL POLISH COMPLETE\nDouble-sided canopy/roof faces and structural supports added; original source planting stranded over the extended lake disabled: "+removed+"\n40 bicycles arranged in two side clusters with a clear central entry axis.\n"+string.Join("\n",checks)+"\n");CapturePreviews();Overview();
    }
    static void Unbake(Transform parent,string prefix){foreach(var t in parent.GetComponentsInChildren<Transform>(true).Where(t=>t.name.StartsWith(prefix)))t.gameObject.SetActive(false);foreach(var r in parent.GetComponentsInChildren<Renderer>())if(r.gameObject.activeInHierarchy)r.enabled=true;}
    static void Capture(string path,Vector3 position,Vector3 target,float fov){var g=new GameObject("CCU_Temporary_Activity_Preview_Camera"){hideFlags=HideFlags.HideAndDontSave};var c=g.AddComponent<Camera>();c.enabled=false;c.clearFlags=CameraClearFlags.Skybox;c.nearClipPlane=.15f;c.farClipPlane=1500;c.fieldOfView=fov;var data=g.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=false;data.renderShadows=true;g.transform.position=position;g.transform.LookAt(target);var rt=new RenderTexture(1600,900,24,RenderTextureFormat.ARGB32);rt.Create();c.targetTexture=rt;c.aspect=1600f/900;var prev=RenderTexture.active;Texture2D tex=null;try{c.Render();RenderTexture.active=rt;tex=new Texture2D(1600,900,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1600,900),0,0);tex.Apply();File.WriteAllBytes(path,tex.EncodeToPNG());}finally{RenderTexture.active=prev;c.targetTexture=null;rt.Release();UnityEngine.Object.DestroyImmediate(rt);if(tex!=null)UnityEngine.Object.DestroyImmediate(tex);UnityEngine.Object.DestroyImmediate(g);}}
}
