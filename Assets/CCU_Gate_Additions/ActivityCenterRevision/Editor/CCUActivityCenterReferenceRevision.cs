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

// A one-time editor revision based on the five photographs supplied on 2026-11-28.
[InitializeOnLoad]
public static class CCUActivityCenterReferenceRevision
{
    const string F="Assets/CCU_Gate_Additions/ActivityCenterRevision";
    const string A="Assets/CCU_Gate_Additions/ActivityCenter";
    const string E="Assets/CCU_Gate_Additions/EntranceRefit";
    const string ScenePath="Assets/Scenes/FirstPerson_CCU_Gate.unity";
    const string Report=F+"/ReferenceRevisionReport.txt";
    static Transform gate,bridge,oldActivity,oldCenter,root,model,building,canopy;
    static Material stone,pale,dark,metal,brick,glass,roof,pv,slab,paving,grass,leaf,water,bed,white,yellow,asphalt;
    static int meshId;
    static double next;
    static readonly List<string> notes=new List<string>();
    static CCUActivityCenterReferenceRevision(){EditorApplication.update+=Check;}
    static void Check(){
        if(EditorApplication.timeSinceStartup<next)return;next=EditorApplication.timeSinceStartup+1;
        if(File.Exists(Report)){EditorApplication.update-=Check;return;}
        if(EditorApplication.isCompiling||EditorApplication.isUpdating||Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)return;
        if(SceneManager.GetActiveScene().path!=ScenePath)return;
        EditorApplication.update-=Check;
        try{Build();}catch(Exception ex){Directory.CreateDirectory(F);File.WriteAllText(Report,"FAILED\n"+ex);Debug.LogException(ex);}
    }
    static string Hash(string p){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(p))).Replace("-","");}
    static string Snapshot(GameObject[] gs)=>string.Join("\n",gs.SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).SelectMany(t=>new[]{EditorJsonUtility.ToJson(t.gameObject)}.Concat(t.GetComponents<Component>().Where(c=>c!=null).Select(c=>EditorJsonUtility.ToJson(c)))));
    static Transform Group(string name,Transform parent){var t=new GameObject(name).transform;t.SetParent(parent,false);return t;}
    static Material OldMat(string folder,string name)=>AssetDatabase.LoadAssetAtPath<Material>(folder+"/Materials/"+name+".mat");
    static void Build(){
        if(Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Stop Play mode before editing.");
        var scene=SceneManager.GetActiveScene();gate=scene.GetRootGameObjects().Single(g=>g.name=="CCU_Gate_Additions").transform;bridge=scene.GetRootGameObjects().Single(g=>g.name=="CCU_CampusBridge_Additions").transform;
        oldActivity=gate.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="CCU_ActivityCenter_And_LakeBoundary");oldCenter=oldActivity.Find("Activity_Center_Plaza_After_Bridge_Left");
        if(gate.GetComponentsInChildren<Transform>(true).Any(t=>t.name=="CCU_ActivityCenter_ReferenceRevision"))throw new Exception("Reference revision already exists.");
        foreach(var d in new[]{"Meshes","Materials","Prefabs","Backups","Textures"})Directory.CreateDirectory(F+"/"+d);
        var originals=scene.GetRootGameObjects().Where(g=>g.transform!=gate&&g.transform!=bridge).ToArray();string snapshot=Snapshot(originals);string originalHash=Hash("Assets/Scenes/FirstPerson.unity");
        var hashes=Directory.GetFiles("Assets","*",SearchOption.AllDirectories).Concat(Directory.GetFiles("ProjectSettings","*",SearchOption.AllDirectories)).Concat(Directory.GetFiles("Packages","*",SearchOption.TopDirectoryOnly)).Where(p=>!p.Replace('\\','/').StartsWith(F+"/")&&p.Replace('\\','/')!=ScenePath&&p.Replace('\\','/')!=ScenePath+".meta").ToDictionary(p=>p,Hash);
        if(!EditorSceneManager.SaveScene(scene,F+"/Backups/Before_ReferenceRevision.unity",true))throw new Exception("Could not preserve current scene backup.");
        SetupMaterials();root=Group("CCU_ActivityCenter_ReferenceRevision",gate);root.position=Vector3.zero;
        RestoreLeftStoneWall();RebuildLakeAndNorthGround();ReplaceActivityCenter();
        Physics.SyncTransforms();if(Snapshot(originals)!=snapshot)throw new Exception("Original objects/components changed; scene not saved.");
        var checks=Validate();if(checks.Any(t=>t.StartsWith("FAIL")))throw new Exception(string.Join("\n",checks));
        PrefabUtility.SaveAsPrefabAsset(root.gameObject,F+"/Prefabs/ActivityCenter_ReferenceRevision.prefab");PrefabUtility.SaveAsPrefabAsset(gate.gameObject,F+"/Prefabs/CCU_Current_Gate_And_Campus.prefab");PrefabUtility.SaveAsPrefabAsset(bridge.gameObject,F+"/Prefabs/CCU_Current_Bridge.prefab");
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        var changed=hashes.Where(k=>!File.Exists(k.Key)||Hash(k.Key)!=k.Value).Select(k=>k.Key).ToArray();
        string message="COMPLETE\nScene: "+ScenePath+"\nBackup contains current in-memory user changes.\nOriginal objects/components unchanged: True\nOriginal FirstPerson.unity unchanged: "+(Hash("Assets/Scenes/FirstPerson.unity")==originalHash)+"\nPreviously existing asset/settings/package files modified: "+changed.Length+"\n"+string.Join("\n",changed)+"\n"+string.Join("\n",checks)+"\n\nChanges:\n"+string.Join("\n",notes)+"\n\nNew hierarchy:\n"+string.Join("\n",root.Cast<Transform>().Select(t=>t.name))+"\nOrientation and dimensions are visual estimates from the five supplied photos, not surveyed geometry. Entrance faces campus/north; the open colonnaded lake facade faces the gate/south. Bus shelter is static scenery. No external assets or packages downloaded.\n";
        File.WriteAllText(Report,message);Debug.Log("CCU_ACTIVITY_REFERENCE_REVISION_COMPLETE\n"+message);CapturePreviews();Overview();
    }
    static void SetupMaterials(){
        stone=OldMat(E,"Granite_Gate_Gray");pale=OldMat(E,"Pale_Granite_Columns");dark=OldMat(E,"Dark_Gate_Metal");metal=OldMat(E,"Lamp_Silver");paving=OldMat(E,"Gray_Stone_Slabs");grass=OldMat(E,"Garden_Lawn");leaf=OldMat(E,"Dense_Hedge_Green");white=OldMat(E,"Warm_White");yellow=OldMat(E,"Safety_Yellow");
        glass=OldMat(A,"Atrium_Blue_Glass");roof=OldMat(A,"Pale_Green_Canopy_Glass");pv=OldMat(A,"Photovoltaic_Panels");slab=OldMat(A,"Activity_Plaza_Stone");water=OldMat("Assets/CCU_CampusBridge","Ningjing_Lake_Water");bed=OldMat("Assets/CCU_CampusBridge","Lake_Bed_And_Shore");asphalt=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Asphalt.mat");
        brick=new Material(OldMat(A,"Activity_Center_Warm_Brick")){name="Angled_Wing_Warm_Brick"};brick.SetTextureScale("_BaseMap",new Vector2(.14f,.14f));AssetDatabase.CreateAsset(brick,F+"/Materials/Angled_Wing_Warm_Brick.mat");
    }
    static GameObject Prim(string name,Transform parent,PrimitiveType type,Vector3 position,Vector3 scale,Material mat,bool collide=false){var g=GameObject.CreatePrimitive(type);g.name=name;g.transform.SetParent(parent,false);g.transform.localPosition=position;g.transform.localScale=scale;g.GetComponent<Renderer>().sharedMaterial=mat;if(!collide)UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());return g;}
    static GameObject Box(string n,Transform p,Vector3 pos,Vector3 size,Material m,bool c=false)=>Prim(n,p,PrimitiveType.Cube,pos,size,m,c);
    static GameObject Cyl(string n,Transform p,Vector3 pos,float diameter,float height,Material m,bool c=false)=>Prim(n,p,PrimitiveType.Cylinder,pos,new Vector3(diameter,height/2,diameter),m,c);
    static void Beam(string n,Transform p,Vector3 a,Vector3 b,float w,float d,Material m,bool c=false){var g=Box(n,p,(a+b)/2,new Vector3(w,Vector3.Distance(a,b),d),m,c);g.transform.localRotation=Quaternion.FromToRotation(Vector3.up,(b-a).normalized);}
    static void AddQuad(List<Vector3> v,List<int> t,Vector3 a,Vector3 b,Vector3 c,Vector3 d){int n=v.Count;v.AddRange(new[]{a,b,c,d});if(Vector3.Cross(b-a,c-a).y>=0)t.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});else t.AddRange(new[]{n,n+2,n+1,n,n+3,n+2});}
    static GameObject MeshObject(string name,Transform parent,List<Vector3> vertices,List<int> triangles,Material mat,bool collider=false,Vector2[] uv=null){var mesh=new Mesh{name=name,indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.uv=uv??vertices.Select(v=>new Vector2(v.x,v.z)).ToArray();mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,F+"/Meshes/"+(meshId++).ToString("D3")+"_"+name+".asset");var g=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(parent,false);g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<Renderer>().sharedMaterial=mat;if(collider)g.AddComponent<MeshCollider>().sharedMesh=mesh;return g;}
    static void Ribbon(string n,Transform p,float xl,float xr,float za,float zb,float ya,float yb,Material mat,bool collide=true){var v=new List<Vector3>();var t=new List<int>();AddQuad(v,t,new Vector3(xl,ya,za),new Vector3(xl,yb,zb),new Vector3(xr,yb,zb),new Vector3(xr,ya,za));MeshObject(n,p,v,t,mat,collide);}
    static float RoadY(float z){if(z<218)return .02f;if(z<252)return Mathf.Lerp(.02f,1.02f,(z-218)/34);if(z<=348)return 1.02f;if(z<380)return Mathf.Lerp(1.02f,.02f,(z-348)/32);return .02f;}
    static void RestoreLeftStoneWall(){
        var walls=oldActivity.Find("Stone_Boundary_Wall_Combinations_Both_Sides");var source=walls.Find("Right_Low_Stone_Boundary_Wall_Combination");if(source==null)throw new Exception("Right stone wall source is unavailable.");
        var previous=walls.Find("Left_Low_Stone_Boundary_Wall_Combination");if(previous!=null)previous.gameObject.SetActive(false);
        var left=Group("Restored_Left_School_Stone_Wall",root);
        foreach(Transform child in source){
            var g=UnityEngine.Object.Instantiate(child.gameObject,left,false);g.name=child.name;var pos=child.localPosition;pos.x=-pos.x;g.transform.localPosition=pos;var q=child.localRotation;g.transform.localRotation=new Quaternion(q.x,-q.y,-q.z,q.w);g.transform.localScale=child.localScale;g.SetActive(true);
            if(child.name.StartsWith("Stone_Boundary_Combined")){
                var original=child.GetComponent<MeshFilter>().sharedMesh;var mesh=UnityEngine.Object.Instantiate(original);mesh.name="Independent_Left_Stone_Wall_"+meshId;var vertices=mesh.vertices;for(int i=0;i<vertices.Length;i++)vertices[i].x=-vertices[i].x;var indices=mesh.triangles;for(int i=0;i<indices.Length;i+=3){int temp=indices[i+1];indices[i+1]=indices[i+2];indices[i+2]=temp;}mesh.vertices=vertices;mesh.triangles=indices;mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,F+"/Meshes/"+(meshId++).ToString("D3")+"_Independent_Left_Stone_Wall.asset");g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<Renderer>().enabled=true;
            }
            else if(g.GetComponent<Renderer>()!=null)g.GetComponent<Renderer>().enabled=false;
        }
        notes.Add("Restored the left stone wall with independent mirrored meshes and correctly reflected colliders. Prior left assembly disabled; the right wall and all existing mesh assets remain untouched.");
    }
    static float ShoreZ(float x)=>366+4*Mathf.Sin(Mathf.Clamp01((x+90)/74.65f)*Mathf.PI);
    static void RebuildLakeAndNorthGround(){
        var p=Group("Curved_North_Lake_Bank_And_Campus_Ground",root);var lake=bridge.Find("Ningjing_Lake_And_Lower_Banks");
        foreach(var t in lake.GetComponentsInChildren<Transform>(true).Where(t=>t.name=="North_Grassed_Sloping_Bank"||t.name=="Far_Shore_Campus_Ground"))t.gameObject.SetActive(false);
        foreach(var t in oldActivity.GetComponentsInChildren<Transform>(true).Where(t=>t.name=="Closed_North_Outer_Shore_Corner_-1"))t.gameObject.SetActive(false);
        var v=new List<Vector3>();var triangles=new List<int>();for(float x=-110;x< -15.35f;x+=.65f){float b=Mathf.Min(-15.35f,x+.65f);AddQuad(v,triangles,new Vector3(x,0,ShoreZ(x)),new Vector3(x,0,454),new Vector3(b,0,454),new Vector3(b,0,ShoreZ(b)));}MeshObject("North_Campus_Ground_Follows_Curved_Shore",p,v,triangles,grass,true);
        Ribbon("North_East_Campus_Ground",p,-15.35f,110,366,454,0,0,grass);
        v.Clear();triangles.Clear();for(float x=-90;x< -15.35f;x+=.65f){float b=Mathf.Min(-15.35f,x+.65f);AddQuad(v,triangles,new Vector3(x,-9,ShoreZ(x)-10),new Vector3(x,0,ShoreZ(x)),new Vector3(b,0,ShoreZ(b)),new Vector3(b,-9,ShoreZ(b)-10));}MeshObject("Curved_Lake_Bank_Below_Activity_Center",p,v,triangles,grass,true);
        Ribbon("Preserved_East_North_Sloping_Bank",p,-15.35f,90,352,366,-9,0,grass);
        Ribbon("Lake_Extension_Into_Curved_North_Cove",p,-90,-15.35f,352,370.1f,-7.3f,-7.3f,water,false);Box("Submerged_North_Cove_Bed",p,new Vector3(-52.675f,-9.4f,361.05f),new Vector3(74.65f,.5f,18.1f),bed,true);
        v=new List<Vector3>{new Vector3(-110,0,352),new Vector3(-110,0,366),new Vector3(-90,0,366),new Vector3(-90,-9,356),new Vector3(-90,-9,352)};triangles=new List<int>{0,1,2,0,2,3,0,3,4};MeshObject("Rounded_West_North_Shore_Transition",p,v,triangles,grass,true);
        var oldPerimeter=oldActivity.Find("Closed_Lake_Perimeter_Hedges_And_Blockers").Find("Left_Shore_Closed_Outer_Perimeter");oldPerimeter.gameObject.SetActive(false);
        var path=new List<Vector2>{new Vector2(-15.35f,209.2f),new Vector2(-31.5f,209.2f),new Vector2(-35,202.4f),new Vector2(-109,202.4f),new Vector2(-109,366)};for(float x=-106;x< -15.35f;x+=3)path.Add(new Vector2(x,ShoreZ(x)));path.Add(new Vector2(-15.35f,ShoreZ(-15.35f)));HedgePath("Closed_Left_Lake_Perimeter_Along_Curved_Shore",p,path);
        var landscape=bridge.Find("Lakeside_Planting_And_Paths");int cleared=0;foreach(Transform child in landscape){var rr=child.GetComponentsInChildren<Renderer>();if(rr.Length==0)continue;var b=rr[0].bounds;foreach(var r in rr)b.Encapsulate(r.bounds);if(child.gameObject.activeSelf&&b.center.x< -14&&b.center.x> -111&&b.center.z>351&&b.center.z<454){child.gameObject.SetActive(false);cleared++;}}
        notes.Add("Curved the north-west lake shoreline beneath the activity center, brought its lake-facing rear to z=372 and kept a protected green bank between building and water. Cleared generated planting conflicting with the corrected area: "+cleared);
    }
    static void HedgePath(string name,Transform parent,List<Vector2> points){
        var p=Group(name,parent);for(int i=0;i<points.Count-1;i++){
            var a=new Vector3(points[i].x,0,points[i].y);var b=new Vector3(points[i+1].x,0,points[i+1].y);var rotation=Quaternion.LookRotation((b-a).normalized);float len=Vector3.Distance(a,b);int pieces=Mathf.CeilToInt(len/2);
            for(int j=0;j<pieces;j++){var q=Vector3.Lerp(a,b,(j+.5f)/pieces);var bush=Box("Continuous_Protective_Hedge",p,q+Vector3.up*.76f,new Vector3(1.1f,1.38f,len/pieces+.12f),leaf);bush.transform.localRotation=rotation;}
            var block=new GameObject("Lake_No_Entry_Blocker",typeof(BoxCollider));block.transform.SetParent(p,false);block.transform.localPosition=(a+b)/2+Vector3.up*2;block.transform.localRotation=rotation;block.GetComponent<BoxCollider>().size=new Vector3(1.15f,4.4f,len+.15f);
        }
        Combine(p,"Curved_Shore_Hedge");
    }
    static List<int> Triangulate(Vector2[] polygon){
        float area=0;for(int i=0;i<polygon.Length;i++){var a=polygon[i];var b=polygon[(i+1)%polygon.Length];area+=a.x*b.y-b.x*a.y;}var list=Enumerable.Range(0,polygon.Length).ToList();if(area<0)list.Reverse();var result=new List<int>();int guard=0;
        Func<Vector2,Vector2,Vector2,float> cross=(a,b,c)=>(b.x-a.x)*(c.y-a.y)-(b.y-a.y)*(c.x-a.x);
        while(list.Count>3&&guard++<polygon.Length*polygon.Length){bool removed=false;for(int i=0;i<list.Count;i++){int a=list[(i+list.Count-1)%list.Count],b=list[i],c=list[(i+1)%list.Count];if(cross(polygon[a],polygon[b],polygon[c])<=.00001f)continue;bool inside=list.Any(j=>j!=a&&j!=b&&j!=c&&cross(polygon[a],polygon[b],polygon[j])>=0&&cross(polygon[b],polygon[c],polygon[j])>=0&&cross(polygon[c],polygon[a],polygon[j])>=0);if(inside)continue;result.AddRange(new[]{a,c,b});list.RemoveAt(i);removed=true;break;}if(!removed)throw new Exception("Could not triangulate revised polygon.");}
        if(list.Count==3)result.AddRange(new[]{list[0],list[2],list[1]});return result;
    }
    static void FlatPolygon(string n,Transform p,Vector2[] polygon,float y,Material m,bool collider=true)=>MeshObject(n,p,polygon.Select(q=>new Vector3(q.x,y,q.y)).ToList(),Triangulate(polygon),m,collider);
    static void Prism(string name,Transform parent,Vector2[] polygon,float bottom,float top,Material mat){
        var v=polygon.Select(q=>new Vector3(q.x,top,q.y)).ToList();var t=Triangulate(polygon);var uv=polygon.ToList();float area=0;for(int i=0;i<polygon.Length;i++){var a=polygon[i];var b=polygon[(i+1)%polygon.Length];area+=a.x*b.y-b.x*a.y;}
        for(int i=0;i<polygon.Length;i++){var a=polygon[i];var b=polygon[(i+1)%polygon.Length];int n=v.Count;v.AddRange(new[]{new Vector3(a.x,bottom,a.y),new Vector3(b.x,bottom,b.y),new Vector3(b.x,top,b.y),new Vector3(a.x,top,a.y)});if(area>0)t.AddRange(new[]{n,n+2,n+1,n,n+3,n+2});else t.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});float len=Vector2.Distance(a,b);uv.AddRange(new[]{new Vector2(0,bottom),new Vector2(len,bottom),new Vector2(len,top),new Vector2(0,top)});}
        MeshObject(name,parent,v,t,mat,true,uv.ToArray());
    }
    static void ReplaceActivityCenter(){
        oldCenter.gameObject.SetActive(false);
        var refit=gate.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="CCU_EntranceRefit_Additions");var originalWalk=refit.Find("Symmetric_Bicycle_Lanes_And_Bridge_Walkways").Find("Left_Pedestrian_Walkway_2");if(originalWalk!=null)originalWalk.gameObject.SetActive(true);
        var routes=Group("Restored_Avenue_And_Pedestrian_Access_Only",root);
        Ribbon("Avenue_After_Original_End",routes,-11.5f,11.5f,404,452,.02f,.02f,asphalt);
        foreach(int side in new[]{-1,1}){Ribbon("Avenue_Sidewalk",routes,side<0?-14.7f:11.5f,side<0?-11.5f:14.7f,404,452,.17f,.17f,paving);foreach(float x in new[]{7.5f,11.3f})Ribbon("Cycle_Lane_White_Edge",routes,side*x-.05f,side*x+.05f,404,452,.04f,.04f,white,false);}
        foreach(float x in new[]{-.15f,.15f})Ribbon("Avenue_Double_Yellow",routes,x-.045f,x+.045f,404,452,.04f,.04f,yellow,false);
        Ribbon("Pedestrian_Connection_To_Front_Plaza",routes,-23,-14.7f,419,428,.17f,.17f,paving);
        model=Group("North_Facing_Activity_Center_And_Front_Plaza",root);model.localPosition=new Vector3(-55,0,390);model.localRotation=Quaternion.Euler(0,180,0);
        building=Group("Half_Hexagonal_Brick_Building_With_Open_Lake_Facade",model);BuildBuilding();canopy=Group("Independent_Entrance_Sunshade",model);BuildCanopy();BuildPlaza();MoveBusStop();
        notes.Add("Disabled the previous east-facing rectangular activity-center group, including its invented westward road and crossing. Restored the continuous left bridge-exit sidewalk. The main avenue and bicycle lanes remain in their original position.");
        notes.Add("The activity center now faces campus/north, with a splayed half-hexagonal front, a separate entrance sunshade, and open multi-storey lake-side colonnades facing the gate/south. The front plaza and bus shelter are on the north/east access side.");
    }
    static void BuildBuilding(){
        var left=new[]{new Vector2(-30,18),new Vector2(-18,18),new Vector2(-18,2),new Vector2(-8,-12),new Vector2(-17,-8),new Vector2(-30,4)};
        Prism("Splayed_Left_Brick_Wing",building,left,.2f,12.7f,brick);Prism("Splayed_Right_Brick_Wing",building,left.Select(q=>new Vector2(-q.x,q.y)).ToArray(),.2f,12.7f,brick);
        foreach(int side in new[]{-1,1}){
            WindowBand(new Vector2(side*30,4),new Vector2(side*17,-8));WindowBand(new Vector2(side*17,-8),new Vector2(side*8,-12));
            for(float x=19.5f;x<29;x+=3.2f)foreach(float y in new[]{3.1f,6.9f,10.6f}){Box("Lake_Wing_Window_Frame",building,new Vector3(side*x,y,18.07f),new Vector3(2.35f,1.7f,.12f),dark);Box("Lake_Wing_Tinted_Window",building,new Vector3(side*x,y,18.15f),new Vector3(2.13f,1.48f,.035f),glass);}
        }
        Box("Recessed_Entry_Glass_Facade",building,new Vector3(0,6.6f,-11.94f),new Vector3(16,12.6f,.12f),glass,true);
        foreach(float x in new[]{-8f,-4,0,4,8})Beam("Front_Atrium_Steel_Post",building,new Vector3(x,.25f,-12.05f),new Vector3(x,13.4f,-12.05f),.12f,.13f,metal);
        foreach(float y in new[]{.3f,3.8f,7.6f,10.4f,13.4f})Beam("Front_Atrium_Crossbar",building,new Vector3(-8,y,-12.08f),new Vector3(8,y,-12.08f),.12f,.12f,metal);
        Box("Atrium_Deep_Recess_Backdrop",building,new Vector3(0,6.2f,-4.5f),new Vector3(35,12,.2f),dark,true);
        foreach(float y in new[]{.24f,4.35f,8.45f,12.55f}){
            Box("Open_Lake_Gallery_Slab",building,new Vector3(0,y,15.8f),new Vector3(36,.24f,4.4f),pale,y<1);
            foreach(int side in new[]{-1,1})Box("Atrium_Side_Gallery",building,new Vector3(side*16,y,6),new Vector3(4,.24f,20),pale);
            if(y>1){Beam("Lake_Gallery_Handrail",building,new Vector3(-17.5f,y+1.05f,18.1f),new Vector3(17.5f,y+1.05f,18.1f),.07f,.07f,metal);for(float x=-16.5f;x<=16.5f;x+=1.5f)Beam("Gallery_Rail_Post",building,new Vector3(x,y+.1f,18.1f),new Vector3(x,y+1.05f,18.1f),.045f,.045f,metal);}
        }
        foreach(float x in new[]{-18f,-9,0,9,18}){Cyl("Tall_Open_Lake_Colonnade_Column",building,new Vector3(x,7.4f,18.3f),.62f,14.4f,pale,true);Cyl("Rear_Column_Base",building,new Vector3(x,.45f,18.3f),1,.5f,stone);}
        foreach(float x in new[]{-18f,-9,0,9}){Beam("Lower_Lake_Facade_Diagonal",building,new Vector3(x,.6f,18.15f),new Vector3(x+9,4.3f,18.15f),.1f,.1f,metal);}
        BuildRoofs();
        Box("Entry_Name_Stone_Fascia",building,new Vector3(0,3.93f,-12.2f),new Vector3(14,.95f,.3f),stone,true);Sign("Activity_Center_Entrance_Name",building,new Vector3(0,3.93f,-12.37f),new Vector2(10,.98f),OldMat(A,"ActivityCenterName"));
        Box("Entrance_Screen_Frame",building,new Vector3(0,6.5f,-12.16f),new Vector3(7.7f,3.7f,.3f),dark);Sign("Entrance_Information_Screen",building,new Vector3(0,6.5f,-12.33f),new Vector2(7.35f,3.4f),OldMat(A,"ActivityCenterScreen"));
        for(int i=0;i<4;i++){float x=-4.05f+i*2.7f;Box("Main_Entry_Door",building,new Vector3(x,1.85f,-12.12f),new Vector3(2.55f,3.25f,.1f),glass,true);foreach(int s in new[]{-1,1})Box("Door_Trim",building,new Vector3(x+s*1.3f,1.85f,-12.21f),new Vector3(.065f,3.4f,.09f),metal);Box("Door_Handle",building,new Vector3(x+.65f,1.45f,-12.25f),new Vector3(.05f,.6f,.07f),metal);}
        foreach(int side in new[]{-1,1}){
            var a=new Vector3(side*9,0,-12.4f);var b=new Vector3(side*30,0,3.7f);for(int i=0;i<=5;i++){var q=Vector3.Lerp(a,b,i/5f);Box("Angled_Front_Colonnade_Column",building,q+Vector3.up*2.4f,new Vector3(.55f,4.45f,.55f),pale,true);}
            var portico=Box("Splayed_Pedestrian_Portico_Beam",building,(a+b)/2+Vector3.up*4.72f,new Vector3(2.5f,.48f,Vector3.Distance(a,b)),stone,true);portico.transform.localRotation=Quaternion.LookRotation((b-a).normalized);
        }
        var source=oldCenter.Find("Brick_Activity_Center_With_Glass_Steel_Roof").Find("Pale_Side_Tower_From_Reference");if(source!=null){var g=UnityEngine.Object.Instantiate(source.gameObject,building,false);g.name="Side_Tower_From_Photo";foreach(var r in g.GetComponentsInChildren<Renderer>(true))r.enabled=true;}
        Combine(building,"North_Facing_Revised_Building");
    }
    static void WindowBand(Vector2 a,Vector2 b){
        var direction=new Vector3(b.x-a.x,0,b.y-a.y).normalized;var normal=Vector3.Cross(Vector3.up,direction);if(normal.z>0)normal=-normal;var rotation=Quaternion.LookRotation(normal);int count=Mathf.Max(2,Mathf.FloorToInt(Vector2.Distance(a,b)/3.1f));
        foreach(float y in new[]{3.2f,7,10.6f})for(int i=0;i<count;i++){var q=Vector2.Lerp(a,b,(i+.5f)/count);var pos=new Vector3(q.x,y,q.y);var frame=Box("Splayed_Facade_Window_Frame",building,pos+normal*.065f,new Vector3(1.9f,1.55f,.12f),dark);frame.transform.localRotation=rotation;var pane=Box("Splayed_Facade_Window",building,pos+normal*.14f,new Vector3(1.7f,1.35f,.035f),glass);pane.transform.localRotation=rotation;}
    }
    static void RoofPanel(string name,Transform p,Vector3 a,Vector3 b,Vector3 c,Vector3 d,Material mat){var v=new List<Vector3>();var t=new List<int>();AddQuad(v,t,a,b,c,d);MeshObject(name,p,v,t,mat);}
    static void BuildRoofs(){
        for(int module=0;module<8;module++){
            float a=-24+module*6,m=a+3,b=a+6;
            foreach(var pair in new[]{new[]{a,m},new[]{m,b}}){float ya=pair[0]==m?15.7f:14.8f,yb=pair[1]==m?15.7f:14.8f;
                RoofPanel("Repeated_Lake_Roof_Fold",building,new Vector3(pair[0],ya+1.7f,1),new Vector3(pair[0],ya,21),new Vector3(pair[1],yb,21),new Vector3(pair[1],yb+1.7f,1),pv);
                for(int i=0;i<=3;i++){float f=i/3f;Beam("PV_Module_Longitudinal_Grid",building,new Vector3(Mathf.Lerp(pair[0],pair[1],f),Mathf.Lerp(ya,yb,f)+1.75f,1),new Vector3(Mathf.Lerp(pair[0],pair[1],f),Mathf.Lerp(ya,yb,f)+.05f,21),.055f,.055f,metal);}
                for(float z=1;z<=21;z+=2.5f){float slope=1.7f*(21-z)/20;Beam("PV_Module_Cross_Grid",building,new Vector3(pair[0],ya+slope+.05f,z),new Vector3(pair[1],yb+slope+.05f,z),.05f,.05f,metal);}
                Beam("White_Rear_Fold_Edge",building,new Vector3(pair[0],ya,21.05f),new Vector3(pair[1],yb,21.05f),.16f,.16f,pale);
            }
            foreach(float x in new[]{a,m})Beam("Lake_Roof_Support",building,new Vector3(x,12.65f,17.5f),new Vector3(x,x==m?15.7f:14.8f,17.5f),.14f,.14f,metal);
        }
        float[] xedge={-12,-6,0,6,12};float[] yedge={14.6f,16.7f,14.6f,16.7f,14.6f};for(int i=0;i<4;i++){
            RoofPanel("Twin_Folded_Entrance_Roof",building,new Vector3(xedge[i],yedge[i],-12.8f),new Vector3(xedge[i],yedge[i],1),new Vector3(xedge[i+1],yedge[i+1],1),new Vector3(xedge[i+1],yedge[i+1],-12.8f),pv);
            for(float z=-12.8f;z<1;z+=2.3f)Beam("Front_Roof_Metal_Grid",building,new Vector3(xedge[i],yedge[i]+.04f,z),new Vector3(xedge[i+1],yedge[i+1]+.04f,z),.07f,.07f,metal);
            Beam("Entrance_Roof_Support",building,new Vector3(xedge[i],12.8f,-9),new Vector3(xedge[i],yedge[i],-9),.16f,.16f,metal);
        }
    }
    static void BuildCanopy(){
        for(float x=-14;x<14;x+=3.5f){RoofPanel("Freestanding_Green_Glass_Sunshade",canopy,new Vector3(x,6.9f,-15.5f),new Vector3(x,8.2f,-22.7f),new Vector3(x+3.45f,8.2f,-22.7f),new Vector3(x+3.45f,6.9f,-15.5f),roof);Beam("Independent_Sunshade_Rafter",canopy,new Vector3(x,6.8f,-15.4f),new Vector3(x,8.23f,-22.85f),.16f,.16f,dark);}
        foreach(float z in new[]{-15.5f,-19,-22.7f}){float y=Mathf.Lerp(6.9f,8.2f,(-z-15.5f)/7.2f);Beam("Canopy_Cross_Steel",canopy,new Vector3(-14,y-.13f,z),new Vector3(14,y-.13f,z),.16f,.16f,metal);}
        foreach(int side in new[]{-1,1}){
            Cyl("Tall_Front_Sunshade_Stone_Column",canopy,new Vector3(side*12,3.85f,-21.2f),1.05f,7.4f,pale,true);Cyl("Sunshade_Column_Foot",canopy,new Vector3(side*12,.4f,-21.2f),1.32f,.45f,stone,true);Box("Column_Vertical_Dark_Inlay",canopy,new Vector3(side*12,3.8f,-21.73f),new Vector3(.05f,6.8f,.018f),dark);
            Cyl("Rear_Independent_Canopy_Column",canopy,new Vector3(side*10.3f,3.42f,-15.7f),.8f,6.55f,pale,true);
        }
        Combine(canopy,"Independent_Sunshade_Baked");
    }
    static void BuildPlaza(){
        var p=Group("Splayed_Front_Stone_Plaza_And_Street_Furniture",model);Vector2[] polygon={new Vector2(-36,-44),new Vector2(36,-44),new Vector2(36,0),new Vector2(30,4),new Vector2(17,-8),new Vector2(8,-12),new Vector2(-8,-12),new Vector2(-17,-8),new Vector2(-30,4),new Vector2(-36,0)};FlatPolygon("Splayed_Entry_Plaza_Paving",p,polygon,.17f,slab);
        Ribbon("Clear_Central_Entrance_Walk",p,-5,5,-44,-12,.176f,.176f,paving,false);
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(E+"/Prefabs/Static_Bicycle.prefab");foreach(int side in new[]{-1,1})for(int row=0;row<2;row++)for(int i=0;i<8;i++){var g=(GameObject)PrefabUtility.InstantiatePrefab(prefab);g.name="Organized_Bicycle_Parking";g.transform.SetParent(p,false);g.transform.localPosition=new Vector3(side*(24+row*3),.18f,-34+i*1.55f);g.transform.localRotation=Quaternion.Euler(0,90,0);}
        foreach(int side in new[]{-1,1}){
            foreach(float x in new[]{24f,27})Beam("Bicycle_Parking_Rail",p,new Vector3(side*x,.55f,-34.7f),new Vector3(side*x,.55f,-22.3f),.06f,.06f,metal);
            foreach(float z in new[]{-39f,-28}){Cyl("Plaza_Light_Post",p,new Vector3(side*18,2.9f,z),.14f,5.5f,metal);Box("Plaza_Light_Diffuser",p,new Vector3(side*18,4.9f,z),new Vector3(.2f,1.1f,.2f),white);}
            Box("Low_Stone_Planter",p,new Vector3(side*13,.52f,-36),new Vector3(3,.72f,3),stone,true);Box("Trimmed_Plaza_Planting",p,new Vector3(side*13,1.1f,-36),new Vector3(2.7f,.9f,2.7f),leaf);Box("Plaza_Stone_Bench",p,new Vector3(side*15,.55f,-40),new Vector3(3.6f,.45f,1),pale,true);
        }
        var vertical=NewSignMaterial("ActivityCenterVertical");Box("Vertical_Activity_Center_Wayfinding_Backing",p,new Vector3(32,1.9f,-39),new Vector3(1.45f,3.45f,.13f),dark,true);Sign("Vertical_Activity_Center_Wayfinding",p,new Vector3(32,1.9f,-39.08f),new Vector2(1.4f,2.8f),vertical);
        for(float x=-9;x<=9;x+=3){Cyl("Entry_Black_Yellow_Bollard",p,new Vector3(x,.59f,-43),.28f,.84f,dark,true);Cyl("Bollard_Yellow_Band",p,new Vector3(x,.72f,-43),.285f,.15f,yellow);}
        Combine(p,"Revised_Entry_Plaza_Baked");
        var landscape=Group("Small_Garden_Tree_Pits_Beside_Plaza",root);foreach(var q in new[]{new Vector2(-96,394),new Vector2(-97,418),new Vector2(-94,441),new Vector2(-20,390),new Vector2(-20,405),new Vector2(-20,443)})Tree(landscape,q.x,q.y);
    }
    static Material NewSignMaterial(string name){string path=F+"/Textures/"+name+".png";AssetDatabase.ImportAsset(path);var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(path);if(tex==null)throw new Exception("Missing label texture.");var mat=new Material(Shader.Find("Universal Render Pipeline/Unlit")){name=name};mat.SetTexture("_BaseMap",tex);mat.SetColor("_BaseColor",Color.white);AssetDatabase.CreateAsset(mat,F+"/Materials/"+name+".mat");return mat;}
    static void Sign(string n,Transform p,Vector3 position,Vector2 size,Material mat){Prim(n,p,PrimitiveType.Quad,position,new Vector3(size.x,size.y,1),mat);}
    static void Tree(Transform p,float x,float z){Box("Closed_Tree_Pit",p,new Vector3(x,.23f,z),new Vector3(2,.18f,2),stone);Cyl("Small_Tree_Trunk",p,new Vector3(x,2.45f,z),.3f,4.6f,OldMat(E,"Tree_Bark"),true);Prim("Small_Tree_Crown",p,PrimitiveType.Sphere,new Vector3(x,5.6f,z),new Vector3(4.2f,3.2f,4.2f),leaf);}
    static void MoveBusStop(){
        var source=oldCenter.Find("Activity_Center_Front_Bus_Stop");var g=UnityEngine.Object.Instantiate(source.gameObject,root,false);g.name="Bus_Stop_At_North_Plaza_Access";g.SetActive(true);g.transform.localPosition=new Vector3(-18.7f,0,423);g.transform.localRotation=Quaternion.Euler(0,-90,0);
        notes.Add("Kept the existing bus-shelter design but relocated it beside the north-front plaza access at z=423, with a pedestrian connection to the avenue. No replacement vehicle road was added to the west side.");
    }
    static void Combine(Transform parent,string uniquePrefix){
        var filters=parent.GetComponentsInChildren<MeshFilter>().Where(f=>f.gameObject.activeInHierarchy&&f.GetComponent<Renderer>()!=null&&f.GetComponent<Renderer>().enabled&&f.sharedMesh!=null).ToArray();int index=0;
        foreach(var group in filters.GroupBy(f=>f.GetComponent<Renderer>().sharedMaterial)){var mesh=new Mesh{name=uniquePrefix+"_"+index,indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};mesh.CombineMeshes(group.Select(f=>new CombineInstance{mesh=f.sharedMesh,transform=parent.worldToLocalMatrix*f.transform.localToWorldMatrix}).ToArray(),true,true);mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,F+"/Meshes/"+uniquePrefix+"_"+index+".asset");var g=new GameObject(uniquePrefix+"_"+index,typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(parent,false);g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<Renderer>().sharedMaterial=group.Key;index++;}foreach(var f in filters)f.GetComponent<Renderer>().enabled=false;
    }
    static Bounds ActiveBounds(Transform p){var rr=p.GetComponentsInChildren<Renderer>().Where(r=>r.enabled&&r.gameObject.activeInHierarchy).ToArray();if(rr.Length==0)throw new Exception("No visible renderer below "+p.name);var b=rr[0].bounds;foreach(var r in rr)b.Encapsulate(r.bounds);return b;}
    static List<string> Validate(){
        var r=new List<string>();var left=ActiveBounds(root.Find("Restored_Left_School_Stone_Wall"));r.Add((left.max.x<0?"PASS":"FAIL")+" independently visible left stone wall bounds: "+left.min.x+".."+left.max.x);
        int missing=root.GetComponentsInChildren<Renderer>().Count(x=>x.enabled&&x.gameObject.activeInHierarchy&&x.sharedMaterials.Any(m=>m==null||m.shader==null||m.shader.name=="Hidden/InternalErrorShader"));r.Add((missing==0?"PASS":"FAIL")+" missing materials: "+missing);
        int badMesh=root.GetComponentsInChildren<MeshFilter>().Count(x=>x.GetComponent<Renderer>()!=null&&x.GetComponent<Renderer>().enabled&&x.sharedMesh==null);r.Add((badMesh==0?"PASS":"FAIL")+" missing visible meshes: "+badMesh);
        float separation=ActiveBounds(canopy).min.z-ActiveBounds(building).max.z;r.Add((separation>2?"PASS":"FAIL")+" independent sunshade-to-building separation: "+separation+" m");
        r.Add((Vector3.Dot(model.forward,Vector3.back)>.99f?"PASS":"FAIL")+" entrance faces north/campus; open rear faces south/gate");
        bool oldRoad=oldCenter.GetComponentsInChildren<Transform>(true).Any(t=>t.name=="After_Bridge_Left_Turn_Access_Road"&&t.gameObject.activeInHierarchy);r.Add((!oldRoad?"PASS":"FAIL")+" invented west-side vehicle road disabled");
        int blocked=0,holes=0;foreach(float x in new[]{-9.5f,-4.5f,4.5f,9.5f})for(float z=181;z<=451;z+=2){var hits=Physics.RaycastAll(new Vector3(x,30,z),Vector3.down,50).Where(h=>h.collider.gameObject.activeInHierarchy).OrderByDescending(h=>h.point.y).ToArray();if(hits.Length==0){holes++;continue;}if(hits[0].point.y>RoadY(z)+.19f)blocked++;}r.Add((blocked==0&&holes==0?"PASS":"FAIL")+" road/cycle samples: obstacles="+blocked+", holes="+holes);
        int open=0;var hedge=root.Find("Curved_North_Lake_Bank_And_Campus_Ground").Find("Closed_Left_Lake_Perimeter_Along_Curved_Shore");for(float x=-85;x< -20;x+=5){var from=new Vector3(x,1,ShoreZ(x)+2);if(!Physics.RaycastAll(from,Vector3.back,4).Any(h=>h.collider.transform.IsChildOf(hedge)))open++;}r.Add((open==0?"PASS":"FAIL")+" curved lake boundary crossing probes without blocker: "+open);
        int scripts=SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).Where(t=>t.gameObject.activeInHierarchy).Sum(t=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));r.Add((scripts==0?"PASS":"FAIL")+" missing scripts: "+scripts);return r;
    }
    [MenuItem("Tools/CCU/Views/Revised activity center from gate")]
    public static void Overview(){Selection.activeObject=null;var v=SceneView.lastActiveSceneView;if(v==null)return;v.in2DMode=false;v.orthographic=false;v.LookAtDirect(new Vector3(-45,5,379),Quaternion.Euler(15,0,0),62);v.Repaint();}
    public static void Finish(){
        if(Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Stop Play mode first.");
        var scene=SceneManager.GetActiveScene();gate=scene.GetRootGameObjects().Single(g=>g.name=="CCU_Gate_Additions").transform;bridge=scene.GetRootGameObjects().Single(g=>g.name=="CCU_CampusBridge_Additions").transform;oldActivity=gate.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="CCU_ActivityCenter_And_LakeBoundary");oldCenter=oldActivity.Find("Activity_Center_Plaza_After_Bridge_Left");root=gate.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="CCU_ActivityCenter_ReferenceRevision");model=root.Find("North_Facing_Activity_Center_And_Front_Plaza");building=model.Find("Half_Hexagonal_Brick_Building_With_Open_Lake_Facade");canopy=model.Find("Independent_Entrance_Sunshade");
        var originals=scene.GetRootGameObjects().Where(g=>g.transform!=gate&&g.transform!=bridge).ToArray();string snapshot=Snapshot(originals);
        var hashes=Directory.GetFiles("Assets","*",SearchOption.AllDirectories).Concat(Directory.GetFiles("ProjectSettings","*",SearchOption.AllDirectories)).Concat(Directory.GetFiles("Packages","*",SearchOption.TopDirectoryOnly)).Where(p=>!p.Replace('\\','/').StartsWith(F+"/")&&p.Replace('\\','/')!=ScenePath&&p.Replace('\\','/')!=ScenePath+".meta").ToDictionary(p=>p,Hash);
        canopy.localPosition=new Vector3(0,0,-.9f);Physics.SyncTransforms();
        if(Snapshot(originals)!=snapshot)throw new Exception("Original objects changed during final spacing adjustment.");
        var checks=Validate();if(checks.Any(s=>s.StartsWith("FAIL")))throw new Exception(string.Join("\n",checks));
        PrefabUtility.SaveAsPrefabAsset(root.gameObject,F+"/Prefabs/ActivityCenter_ReferenceRevision.prefab");PrefabUtility.SaveAsPrefabAsset(gate.gameObject,F+"/Prefabs/CCU_Current_Gate_And_Campus.prefab");PrefabUtility.SaveAsPrefabAsset(bridge.gameObject,F+"/Prefabs/CCU_Current_Bridge.prefab");EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        var changed=hashes.Where(k=>!File.Exists(k.Key)||Hash(k.Key)!=k.Value).Select(k=>k.Key).ToArray();
        string report="COMPLETE\nScene: "+ScenePath+"\nOriginal objects/components unchanged during model construction and final spacing checks.\nOriginal FirstPerson.unity SHA256: "+Hash("Assets/Scenes/FirstPerson.unity")+"\nExisting asset/settings/package files changed during finalization: "+changed.Length+"\n"+string.Join("\n",changed)+"\n"+string.Join("\n",checks)+"\n\nChanges:\nLeft stone wall restored with independent meshes.\nOld west-side activity-center road removed; continuous bridge-exit sidewalk restored.\nEntrance faces campus/north, while the gate-facing side is the open multi-storey lake colonnade.\nSplayed half-hexagonal brick wings replace the rectangular frontage.\nFreestanding sunshade uses its own columns and a visible gap from the building.\nCurved north-west lake bank moved closer to the building and the closed hedge perimeter rebuilt.\nFront plaza, organized bicycle racks, wayfinding sign and bus shelter follow the corrected entrance side.\n\nNew hierarchy:\n"+string.Join("\n",root.Cast<Transform>().Select(t=>t.name))+"\nModel is based on visual interpretation of the five supplied photos; dimensions and orientation are game-scale estimates, not survey data. No external downloads or runtime scripts.\n";
        File.WriteAllText(Report,report);Debug.Log("CCU_ACTIVITY_REFERENCE_REVISION_COMPLETE\n"+report);CapturePreviews();Overview();
    }
    static void CapturePreviews(){string output=Path.GetFullPath("outputs/CCUActivityCenterRevisionPreview");Directory.CreateDirectory(output);Capture(output+"/lake-facing-building-from-entry.png",new Vector3(13,19,320),new Vector3(-50,6,382),60);Capture(output+"/north-front-and-independent-canopy.png",new Vector3(-55,4.4f,438),new Vector3(-55,5.2f,400),63);Capture(output+"/half-hexagon-and-front-plaza.png",new Vector3(-7,46,442),new Vector3(-55,2,397),61);Capture(output+"/lake-bridge-building-relation.png",new Vector3(53,65,276),new Vector3(-28,0,355),66);Capture(output+"/restored-left-stone-wall.png",new Vector3(-39,4.5f,130),new Vector3(-27,1.8f,154),65);}
    static void Capture(string path,Vector3 position,Vector3 target,float fov){var g=new GameObject("CCU_Revision_Temporary_Preview_Camera"){hideFlags=HideFlags.HideAndDontSave};var c=g.AddComponent<Camera>();c.enabled=false;c.clearFlags=CameraClearFlags.Skybox;c.nearClipPlane=.15f;c.farClipPlane=1500;c.fieldOfView=fov;var data=g.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=false;data.renderShadows=true;g.transform.position=position;g.transform.LookAt(target);var rt=new RenderTexture(1600,900,24,RenderTextureFormat.ARGB32);rt.Create();c.targetTexture=rt;c.aspect=1600f/900;var previous=RenderTexture.active;Texture2D tex=null;try{c.Render();RenderTexture.active=rt;tex=new Texture2D(1600,900,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1600,900),0,0);tex.Apply();File.WriteAllBytes(path,tex.EncodeToPNG());}finally{RenderTexture.active=previous;c.targetTexture=null;rt.Release();UnityEngine.Object.DestroyImmediate(rt);if(tex!=null)UnityEngine.Object.DestroyImmediate(tex);UnityEngine.Object.DestroyImmediate(g);}}
}
