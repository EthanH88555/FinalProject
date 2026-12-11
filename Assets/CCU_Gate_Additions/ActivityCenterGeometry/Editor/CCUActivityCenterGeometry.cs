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

// Rebuilds the building geometry while keeping the existing entrance and canopy poses.
[InitializeOnLoad]
public static class CCUActivityCenterGeometry
{
    const string F="Assets/CCU_Gate_Additions/ActivityCenterGeometry";
    const string A="Assets/CCU_Gate_Additions/ActivityCenter";
    const string E="Assets/CCU_Gate_Additions/EntranceRefit";
    const string ScenePath="Assets/Scenes/FirstPerson_CCU_Gate.unity";
    const string Report=F+"/GeometryRebuildReport.txt";
    static Transform gate,bridge,complex,main,oldBody,canopy,root,frame,entrance,court,roofGroup,rear;
    static Material brick,worldBrick,stone,pale,dark,metal,glass,roofGlass,pv,paving,grass,white,courtStone;
    static Vector3 complexPosition,complexScale,canopyPosition;
    static Quaternion complexRotation,canopyRotation;
    static readonly List<Transform> sourceDoors=new List<Transform>();
    static readonly List<Transform> keptDoors=new List<Transform>();
    static readonly List<Vector3> doorPositions=new List<Vector3>();
    static readonly List<Quaternion> doorRotations=new List<Quaternion>();
    static GameObject leftWing,rightWing;
    static Vector2 doorA,doorB;
    static int meshId;
    static double next;
    static CCUActivityCenterGeometry(){EditorApplication.update+=Check;}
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
    static Material Old(string folder,string name)=>AssetDatabase.LoadAssetAtPath<Material>(folder+"/Materials/"+name+".mat");
    static Transform Group(string n,Transform p){var t=new GameObject(n).transform;t.SetParent(p,false);return t;}
    static void Build(){
        if(Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Stop Play mode first.");
        var scene=SceneManager.GetActiveScene();gate=scene.GetRootGameObjects().Single(g=>g.name=="CCU_Gate_Additions").transform;bridge=scene.GetRootGameObjects().Single(g=>g.name=="CCU_CampusBridge_Additions").transform;
        complex=gate.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="Activity_Center_45_Degree_Complex");main=complex.Find("Main_Activity_Center_And_Aligned_Front_Plaza");oldBody=main.Find("Half_Hexagonal_Brick_Building_With_Open_Lake_Facade");canopy=main.Find("Independent_Entrance_Sunshade");rear=complex.Find("Rear_Campus_Building_From_Aerial_Reference");
        foreach(string d in new[]{"Meshes","Materials","Prefabs","Backups"})Directory.CreateDirectory(F+"/"+d);
        var originals=scene.GetRootGameObjects().Where(g=>g.transform!=gate&&g.transform!=bridge).ToArray();string snapshot=Snapshot(originals),firstPersonHash=Hash("Assets/Scenes/FirstPerson.unity");
        var hashes=Directory.GetFiles("Assets","*",SearchOption.AllDirectories).Concat(Directory.GetFiles("ProjectSettings","*",SearchOption.AllDirectories)).Concat(Directory.GetFiles("Packages","*",SearchOption.TopDirectoryOnly)).Where(p=>!p.Replace('\\','/').StartsWith(F+"/")&&p.Replace('\\','/')!=ScenePath&&p.Replace('\\','/')!=ScenePath+".meta").ToDictionary(p=>p,Hash);
        if(!EditorSceneManager.SaveScene(scene,F+"/Backups/Before_Geometry_Rebuild.unity",true))throw new Exception("Backup failed.");
        complexPosition=complex.position;complexRotation=complex.rotation;complexScale=complex.lossyScale;canopyPosition=canopy.position;canopyRotation=canopy.rotation;
        sourceDoors.AddRange(oldBody.GetComponentsInChildren<Transform>(true).Where(t=>t.name=="Main_Entry_Door"));foreach(var t in sourceDoors){doorPositions.Add(t.position);doorRotations.Add(t.rotation);}
        SetupMaterials();root=Group("CCU_ActivityCenter_Geometry_Rebuild",gate);root.position=Vector3.zero;
        PreserveEntranceAndTower();
        var entry=oldBody.TransformPoint(new Vector3(0,0,-12));frame=Group("Flat_Lake_Facade_Building_Frame",root);frame.position=entry-new Vector3(21.515f,0,35.285f);frame.rotation=Quaternion.Euler(0,-18,0);
        var da=frame.InverseTransformPoint(oldBody.TransformPoint(new Vector3(-8,0,-12)));var db=frame.InverseTransformPoint(oldBody.TransformPoint(new Vector3(8,0,-12)));doorA=new Vector2(da.x,da.z);doorB=new Vector2(db.x,db.z);
        oldBody.gameObject.SetActive(false);
        BuildWingsAndNorthConnection();BuildOpenCourt();BuildGlazedRoof();BuildSideSolarArrays();BuildExternalStairAndBicycleArea();AdjustRearBlockAndFoundations();
        Physics.SyncTransforms();if(Snapshot(originals)!=snapshot)throw new Exception("Original scene objects changed.");
        var checks=Validate();if(checks.Any(s=>s.StartsWith("FAIL")))throw new Exception(string.Join("\n",checks));
        PrefabUtility.SaveAsPrefabAsset(root.gameObject,F+"/Prefabs/ActivityCenter_Rebuilt_Geometry.prefab");PrefabUtility.SaveAsPrefabAsset(gate.gameObject,F+"/Prefabs/CCU_Current_Gate_And_Campus.prefab");
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        var changed=hashes.Where(k=>!File.Exists(k.Key)||Hash(k.Key)!=k.Value).Select(k=>k.Key).ToArray();
        string result="COMPLETE\nScene: "+ScenePath+"\nCurrent in-memory scene backed up before rebuilding.\nOriginal objects/components unchanged: True\nOriginal FirstPerson.unity unchanged: "+(Hash("Assets/Scenes/FirstPerson.unity")==firstPersonHash)+"\nExisting asset/settings/package files modified: "+changed.Length+"\n"+string.Join("\n",changed)+"\n"+string.Join("\n",checks)+"\n\nGeometry changes:\nThe existing entrance location/direction, independent sunshade and parent complex orientation are preserved exactly.\nThe former angled body is disabled, replaced by a flat lake-facing structural line, asymmetric side wings, and a north connection wrapping around the unchanged entrance.\nCentral open court has three upper galleries, seven tall coplanar columns, a large pale glazed roof with a sheared plan, exposed structural grid and selective dark cells.\nPhotovoltaic arrays are placed on the two lower side-wing roofs rather than replacing the entire central glass roof.\nAdded a 52-step external side stair, roof landing, railings and three organized bicycle-parking rows beside it.\nRetained the rear building but aligned its massing with the rebuilt body and replaced its covered connection.\nExterior dimensions are visual estimates from the four supplied photos, not survey data. No external assets, packages or runtime scripts added.\n\nHierarchy:\n"+string.Join("\n",root.Cast<Transform>().Select(t=>t.name));
        File.WriteAllText(Report,result);Debug.Log("CCU_ACTIVITY_GEOMETRY_COMPLETE\n"+result);CapturePreviews();Overview();
    }
    static void SetupMaterials(){
        stone=Old(E,"Granite_Gate_Gray");pale=Old(E,"Pale_Granite_Columns");dark=Old(E,"Dark_Gate_Metal");metal=Old(E,"Lamp_Silver");paving=Old(E,"Gray_Stone_Slabs");grass=Old(E,"Garden_Lawn");white=Old(E,"Warm_White");glass=Old(A,"Atrium_Blue_Glass");pv=Old(A,"Photovoltaic_Panels");
        brick=new Material(Old(A,"Activity_Center_Warm_Brick")){name="Flat_Wing_Brick"};brick.SetTextureScale("_BaseMap",new Vector2(2,2));AssetDatabase.CreateAsset(brick,F+"/Materials/Flat_Wing_Brick.mat");
        worldBrick=new Material(brick){name="North_Connection_Brick"};worldBrick.SetTextureScale("_BaseMap",new Vector2(.14f,.14f));AssetDatabase.CreateAsset(worldBrick,F+"/Materials/North_Connection_Brick.mat");
        roofGlass=new Material(Old(A,"Pale_Green_Canopy_Glass")){name="Central_Pale_Glazed_Roof"};ColorUtility.TryParseHtmlString("#CADBD3",out var color);roofGlass.SetColor("_BaseColor",color);roofGlass.SetFloat("_Cull",0);roofGlass.SetFloat("_Smoothness",.5f);AssetDatabase.CreateAsset(roofGlass,F+"/Materials/Central_Pale_Glazed_Roof.mat");
        courtStone=new Material(Old(A,"Activity_Plaza_Stone")){name="Court_Stone_Paving"};courtStone.SetColor("_BaseColor",new Color(.76f,.73f,.68f));AssetDatabase.CreateAsset(courtStone,F+"/Materials/Court_Stone_Paving.mat");
    }
    static GameObject Prim(string n,Transform p,PrimitiveType type,Vector3 pos,Vector3 scale,Material m,bool collide=false){var g=GameObject.CreatePrimitive(type);g.name=n;g.transform.SetParent(p,false);g.transform.localPosition=pos;g.transform.localScale=scale;g.GetComponent<Renderer>().sharedMaterial=m;if(!collide)UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());return g;}
    static GameObject Box(string n,Transform p,Vector3 pos,Vector3 size,Material m,bool c=false)=>Prim(n,p,PrimitiveType.Cube,pos,size,m,c);
    static GameObject Cyl(string n,Transform p,Vector3 pos,float diameter,float height,Material m,bool c=false)=>Prim(n,p,PrimitiveType.Cylinder,pos,new Vector3(diameter,height/2,diameter),m,c);
    static void Beam(string n,Transform p,Vector3 a,Vector3 b,float w,float d,Material m,bool c=false){var g=Box(n,p,(a+b)/2,new Vector3(w,Vector3.Distance(a,b),d),m,c);g.transform.localRotation=Quaternion.FromToRotation(Vector3.up,(b-a).normalized);}
    static void PreserveEntranceAndTower(){
        entrance=Group("Existing_Entrance_Position_And_Direction_Locked",root);entrance.position=oldBody.position;entrance.rotation=oldBody.rotation;entrance.localScale=oldBody.lossyScale;
        string[] names={"Recessed_Entry_Glass_Facade","Front_Atrium_Steel_Post","Front_Atrium_Crossbar","Entry_Name_Stone_Fascia","Activity_Center_Entrance_Name","Entrance_Screen_Frame","Entrance_Information_Screen","Main_Entry_Door","Door_Trim","Door_Handle"};
        foreach(Transform t in oldBody)if(names.Contains(t.name)){var g=UnityEngine.Object.Instantiate(t.gameObject,entrance,false);g.name=t.name;g.SetActive(true);foreach(var r in g.GetComponentsInChildren<Renderer>(true))r.enabled=true;if(t.name=="Main_Entry_Door")keptDoors.Add(g.transform);}
        var tower=oldBody.Find("Side_Tower_From_Photo");if(tower!=null){var copy=UnityEngine.Object.Instantiate(tower.gameObject,root,true);copy.name="Existing_Side_Tower_Retained";copy.SetActive(true);foreach(var r in copy.GetComponentsInChildren<Renderer>(true))r.enabled=true;}
    }
    static void AddQuad(List<Vector3> v,List<int> t,Vector3 a,Vector3 b,Vector3 c,Vector3 d){int n=v.Count;v.AddRange(new[]{a,b,c,d});if(Vector3.Cross(b-a,c-a).y>=0)t.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});else t.AddRange(new[]{n,n+2,n+1,n,n+3,n+2});}
    static GameObject MeshObject(string n,Transform p,List<Vector3> v,List<int> t,Material mat,bool collide=false,Vector2[] uv=null){var mesh=new Mesh{name=n,indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};mesh.SetVertices(v);mesh.SetTriangles(t,0);mesh.uv=uv??v.Select(q=>new Vector2(q.x,q.z)).ToArray();mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,F+"/Meshes/"+(meshId++).ToString("D3")+"_"+n+".asset");var g=new GameObject(n,typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(p,false);g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<Renderer>().sharedMaterial=mat;if(collide)g.AddComponent<MeshCollider>().sharedMesh=mesh;return g;}
    static void Panel(string n,Transform p,Vector3 a,Vector3 b,Vector3 c,Vector3 d,Material m,bool collider=false){var v=new List<Vector3>();var t=new List<int>();AddQuad(v,t,a,b,c,d);MeshObject(n,p,v,t,m,collider);}
    static void Surface(string n,Transform p,float xl,float xr,float za,float zb,float y,Material m,bool collider=true)=>Panel(n,p,new Vector3(xl,y,za),new Vector3(xl,y,zb),new Vector3(xr,y,zb),new Vector3(xr,y,za),m,collider);
    static List<int> Triangulate(Vector2[] polygon){float area=0;for(int i=0;i<polygon.Length;i++){var a=polygon[i];var b=polygon[(i+1)%polygon.Length];area+=a.x*b.y-b.x*a.y;}var ids=Enumerable.Range(0,polygon.Length).ToList();if(area<0)ids.Reverse();var result=new List<int>();Func<Vector2,Vector2,Vector2,float> cross=(a,b,c)=>(b.x-a.x)*(c.y-a.y)-(b.y-a.y)*(c.x-a.x);int guard=0;while(ids.Count>3&&guard++<polygon.Length*polygon.Length){bool found=false;for(int i=0;i<ids.Count;i++){int a=ids[(i+ids.Count-1)%ids.Count],b=ids[i],c=ids[(i+1)%ids.Count];if(cross(polygon[a],polygon[b],polygon[c])<=.00001f)continue;if(ids.Any(j=>j!=a&&j!=b&&j!=c&&cross(polygon[a],polygon[b],polygon[j])>=0&&cross(polygon[b],polygon[c],polygon[j])>=0&&cross(polygon[c],polygon[a],polygon[j])>=0))continue;result.AddRange(new[]{a,c,b});ids.RemoveAt(i);found=true;break;}if(!found)throw new Exception("Invalid rebuilt footprint polygon.");}if(ids.Count==3)result.AddRange(new[]{ids[0],ids[2],ids[1]});return result;}
    static GameObject Prism(string name,Transform parent,Vector2[] polygon,float bottom,float top,Material mat,int skipWall=-1){var v=polygon.Select(q=>new Vector3(q.x,top,q.y)).ToList();var t=Triangulate(polygon);var uv=polygon.ToList();float area=0;for(int i=0;i<polygon.Length;i++){var a=polygon[i];var b=polygon[(i+1)%polygon.Length];area+=a.x*b.y-b.x*a.y;}
        for(int i=0;i<polygon.Length;i++){if(i==skipWall)continue;var a=polygon[i];var b=polygon[(i+1)%polygon.Length];int n=v.Count;v.AddRange(new[]{new Vector3(a.x,bottom,a.y),new Vector3(b.x,bottom,b.y),new Vector3(b.x,top,b.y),new Vector3(a.x,top,a.y)});if(area>0)t.AddRange(new[]{n,n+2,n+1,n,n+3,n+2});else t.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});float len=Vector2.Distance(a,b);uv.AddRange(new[]{new Vector2(0,bottom),new Vector2(len,bottom),new Vector2(len,top),new Vector2(0,top)});}return MeshObject(name,parent,v,t,mat,true,uv.ToArray());}
    static void BuildWingsAndNorthConnection(){
        var p=Group("Straight_Lake_Front_Left_And_Right_Wings",frame);
        leftWing=Box("Left_Wing_Main_Block",p,new Vector3(-25.5f,6.1f,13.2f),new Vector3(19,11.8f,26.4f),brick,true);
        rightWing=Prism("Right_Wing_Main_Block",p,new[]{new Vector2(16,0),new Vector2(35,0),doorA,doorB,new Vector2(16,doorB.y)},.2f,12.8f,worldBrick,2);
        Prism("North_Wing_Around_Unchanged_Entrance",p,new[]{new Vector2(-35,26.4f),new Vector2(16,26.4f),new Vector2(16,doorB.y),new Vector2(-27,doorB.y),new Vector2(-35,doorB.y-6)},.2f,13.3f,worldBrick);
        foreach(int side in new[]{-1,1}){
            float x1=side<0?-33:-13+32;float x2=side<0?-18.5f:33;
            for(float x=x1;x<=x2;x+=3.3f)foreach(float y in new[]{2.3f,5.9f,9.5f})Window(p,new Vector3(x,y,-.075f),2.65f,1.55f,Quaternion.identity);
            if(side<0){Box("Left_Flat_Front_Platform_Band",p,new Vector3(-25.5f,.68f,-.06f),new Vector3(19,1,.16f),stone);}
            else Box("Right_Flat_Front_Platform_Band",p,new Vector3(25.5f,.68f,-.06f),new Vector3(19,1,.16f),stone);
        }
        for(float z=3;z<18;z+=4.5f)foreach(float y in new[]{2.3f,5.9f,9.5f})Window(p,new Vector3(35.075f,y,z),2.7f,1.55f,Quaternion.Euler(0,-90,0));
        for(float z=3;z<25;z+=4.5f)foreach(float y in new[]{2.3f,5.9f,9.5f})Window(p,new Vector3(-35.075f,y,z),2.7f,1.55f,Quaternion.Euler(0,90,0));
        foreach(float y in new[]{4.1f,7.8f,11.5f}){Box("Left_Horizontal_Concrete_Course",p,new Vector3(-25.5f,y,-.08f),new Vector3(19,.14f,.17f),pale);Box("Right_Horizontal_Concrete_Course",p,new Vector3(25.5f,y,-.08f),new Vector3(19,.14f,.17f),pale);}
        Combine(p,"Flat_Wings_Baked");
    }
    static void Window(Transform p,Vector3 pos,float width,float height,Quaternion rotation){var f=Box("Window_Stone_Frame",p,pos,new Vector3(width,height,.13f),dark);f.transform.localRotation=rotation;var pane=Box("Blue_Window_Pane",p,pos+rotation*Vector3.back*.075f,new Vector3(width-.18f,height-.18f,.03f),glass);pane.transform.localRotation=rotation;}
    static void BuildOpenCourt(){
        court=Group("Flat_Open_Lake_Facade_And_Courtyard",frame);
        Surface("Courtyard_Ground_Paving",court,-16,16,0,26.4f,.24f,courtStone);
        foreach(float y in new[]{4.35f,8.45f,12.55f}){
            Box("Front_Open_Gallery_Slab",court,new Vector3(0,y,1.9f),new Vector3(32,.25f,3.2f),pale);
            foreach(int side in new[]{-1,1})Box("Side_Gallery_Around_Open_Court",court,new Vector3(side*14.8f,y,13.2f),new Vector3(2.4f,.25f,26.4f),pale);
            Box("Rear_Gallery_Around_Open_Court",court,new Vector3(0,y,25),new Vector3(32,.25f,2.8f),pale);
            Beam("Straight_Lake_Gallery_Handrail",court,new Vector3(-16,y+1.02f,.25f),new Vector3(16,y+1.02f,.25f),.065f,.065f,metal);
            for(float x=-15;x<=15;x+=1.5f)Beam("Gallery_Rail_Post",court,new Vector3(x,y+.13f,.25f),new Vector3(x,y+1.02f,.25f),.04f,.04f,metal);
        }
        for(int i=0;i<7;i++){float x=-16+i*32/6;Cyl("Tall_Column_On_Flat_Lake_Line",court,new Vector3(x,8.1f,.25f),.48f,15.8f,pale,true);Cyl("Lake_Column_Foot",court,new Vector3(x,.45f,.25f),.8f,.5f,stone);}
        foreach(float y in new[]{4.3f,8.4f,12.5f})Beam("Continuous_Flat_Front_Concrete_Beam",court,new Vector3(-16,y,.25f),new Vector3(16,y,.25f),.24f,.28f,pale);
        Combine(court,"Flat_Courtyard_Baked");
    }
    static float RoofY(float x,float z){float shear=8*(z+1)/29;float index=(x-shear+16)/4;float frac=index-Mathf.Floor(index);return Mathf.Lerp(16,17.6f,(z+1)/29)+.62f*(1-Mathf.Abs(frac*2-1));}
    static void BuildGlazedRoof(){
        roofGroup=Group("Large_Pale_Glass_Roof_With_Sheared_Plan",frame);
        for(int strip=0;strip<8;strip++){
            float a=-16+strip*4,m=a+2,b=a+4;
            foreach(var pair in new[]{new[]{a,m},new[]{m,b}}){float ha=pair[0]==m?.62f:0,hb=pair[1]==m?.62f:0;
                Panel("Pale_Glass_Structural_Roof_Strip",roofGroup,new Vector3(pair[0],16+ha,-1),new Vector3(pair[0]+8,17.6f+ha,28),new Vector3(pair[1]+8,17.6f+hb,28),new Vector3(pair[1],16+hb,-1),roofGlass);
                Beam("Roof_Lake_Edge_White_Fold",roofGroup,new Vector3(pair[0],16+ha,-1.05f),new Vector3(pair[1],16+hb,-1.05f),.13f,.13f,pale);
                for(int col=0;col<=2;col++){float f=col/2f;Beam("Long_Roof_Steel_Mullion",roofGroup,new Vector3(Mathf.Lerp(pair[0],pair[1],f),16+Mathf.Lerp(ha,hb,f)+.04f,-1),new Vector3(Mathf.Lerp(pair[0],pair[1],f)+8,17.6f+Mathf.Lerp(ha,hb,f)+.04f,28),.055f,.055f,metal);}
                for(int row=0;row<=10;row++){float f=row/10f;Beam("Cross_Roof_Grid",roofGroup,new Vector3(pair[0]+8*f,Mathf.Lerp(16,17.6f,f)+ha+.04f,Mathf.Lerp(-1,28,f)),new Vector3(pair[1]+8*f,Mathf.Lerp(16,17.6f,f)+hb+.04f,Mathf.Lerp(-1,28,f)),.05f,.05f,metal);}
            }
        }
        for(int strip=0;strip<8;strip++)for(int row=0;row<10;row++)if((strip*7+row*3)%11==0){float z=-1+(row+.5f)*2.9f,x=-16+strip*4+1+8*(z+1)/29;float ya=RoofY(x-.5f,z-.7f)+.06f,yb=RoofY(x-.5f,z+.7f)+.06f,yc=RoofY(x+.5f,z+.7f)+.06f,yd=RoofY(x+.5f,z-.7f)+.06f;Panel("Selective_Dark_Roof_Cell",roofGroup,new Vector3(x-.5f,ya,z-.7f),new Vector3(x-.5f,yb,z+.7f),new Vector3(x+.5f,yc,z+.7f),new Vector3(x+.5f,yd,z-.7f),pv);}
        foreach(float x in new[]{-8f,0,8,16,24}){Beam("North_Roof_Support_Post",roofGroup,new Vector3(x,13.3f,27),new Vector3(x,17.6f,27),.18f,.18f,metal);}
        for(float x=-16;x<=16;x+=32/6f)Beam("Roof_Deep_Steel_Rafter",roofGroup,new Vector3(x,15.75f,0),new Vector3(x+8,17.35f,27),.12f,.16f,metal);
        // Narrow glazed continuation toward the fixed entrance, visible in the supplied overhead photos.
        var entry=frame.InverseTransformPoint(oldBody.TransformPoint(new Vector3(0,0,-12)));var a2=new Vector3(8,17.4f,27);var b2=new Vector3(entry.x,15.4f,entry.z);var direction=new Vector3(b2.x-a2.x,0,b2.z-a2.z).normalized;var normal=Vector3.Cross(Vector3.up,direction)*2;
        Panel("Narrow_Glazed_Entrance_Roof_Continuation",roofGroup,a2-normal,b2-normal,b2+normal,a2+normal,roofGlass);foreach(int side in new[]{-1,1})Beam("Entrance_Roof_Link_Edge",roofGroup,a2+normal*side,b2+normal*side,.12f,.12f,metal);
        Combine(roofGroup,"Central_Glazed_Roof_Baked");
    }
    static void BuildSideSolarArrays(){
        var p=Group("Separate_Side_Wing_Photovoltaic_Arrays",frame);
        foreach(int side in new[]{-1,1}){
            float xl=side<0?-33.5f:17.5f,xr=side<0?-18:33;float roofHeight=side<0?12:12.8f;int rows=side<0?4:3;
            for(int row=0;row<rows;row++){float za=2+row*5.2f,zb=za+4.2f;
                Panel("Side_Wing_Tilted_PV_Array",p,new Vector3(xl,roofHeight+.3f,za),new Vector3(xl,roofHeight+1.05f,zb),new Vector3(xr,roofHeight+1.05f,zb),new Vector3(xr,roofHeight+.3f,za),pv);
                for(float x=xl;x<=xr;x+=1.3f)Beam("PV_Array_Long_Grid",p,new Vector3(x,roofHeight+.34f,za),new Vector3(x,roofHeight+1.09f,zb),.04f,.04f,metal);
                for(int j=0;j<=4;j++){float f=j/4f;Beam("PV_Array_Cross_Grid",p,new Vector3(xl,roofHeight+.34f+f*.75f,Mathf.Lerp(za,zb,f)),new Vector3(xr,roofHeight+.34f+f*.75f,Mathf.Lerp(za,zb,f)),.04f,.04f,metal);}
            }
            if(side<0){Box("Left_Roof_Outer_Parapet",p,new Vector3(-35,12.2f,13.2f),new Vector3(.22f,.4f,26.4f),pale);}else Box("Right_Roof_Outer_Parapet_Leaves_Stair_Opening",p,new Vector3(35,13,8),new Vector3(.22f,.4f,16),pale);
        }
        Combine(p,"Side_Solar_Arrays_Baked");
    }
    static void BuildExternalStairAndBicycleArea(){
        var p=Group("Long_Side_Stair_And_Bicycle_Parking",frame);float rise=12.8f/52,run=.35f;
        for(int i=0;i<52;i++)Box("External_Stair_Tread",p,new Vector3(36.5f,(i+.5f)*rise,.8f+(i+.5f)*run),new Vector3(2.6f,rise,run+.015f),pale,true);
        foreach(int side in new[]{-1,1}){
            float x=36.5f+side*1.35f;Beam("Stair_Side_Stringer",p,new Vector3(x,.1f,.8f),new Vector3(x,12.8f,19),.15f,.22f,stone);Beam("Stair_Continuous_Handrail",p,new Vector3(x,1.1f,.8f),new Vector3(x,13.8f,19),.065f,.065f,metal);
            for(int i=0;i<=13;i++){float f=i/13f;Beam("Stair_Railing_Post",p,new Vector3(x,12.8f*f,.8f+18.2f*f),new Vector3(x,12.8f*f+1.05f,.8f+18.2f*f),.045f,.045f,metal);}
        }
        Box("Stair_Upper_Landing",p,new Vector3(35.8f,12.68f,18.9f),new Vector3(4.4f,.24f,2.1f),pale,true);Box("Stair_Bottom_Landing",p,new Vector3(36.5f,.15f,.2f),new Vector3(3.2f,.3f,1.4f),pale,true);
        Surface("Side_Bicycle_Parking_Paving",p,39.5f,55,0,22,.19f,paving);
        var bicycle=AssetDatabase.LoadAssetAtPath<GameObject>(E+"/Prefabs/Static_Bicycle.prefab");
        for(int row=0;row<3;row++){float x=42+row*5;Beam("Side_Bicycle_Rack_Rail",p,new Vector3(x,.58f,1),new Vector3(x,.58f,20),.06f,.06f,metal);
            for(int i=0;i<12;i++){var g=(GameObject)PrefabUtility.InstantiatePrefab(bicycle);g.name="Side_Parked_Bicycle";g.transform.SetParent(p,false);g.transform.localPosition=new Vector3(x,.2f,1.8f+i*1.55f);g.transform.localRotation=Quaternion.Euler(0,90,0);}
        }
        Combine(p,"Side_Stair_And_Bicycle_Area_Baked");
    }
    static void AdjustRearBlockAndFoundations(){
        if(rear!=null){rear.position=frame.TransformPoint(new Vector3(-20,0,64));rear.rotation=frame.rotation;}
        var previous=complex.Find("Covered_Connection_To_Rear_Block");if(previous!=null)previous.gameObject.SetActive(false);
        var p=Group("Rebuilt_Rear_Covered_Connection",frame);var a=new Vector3(-25,0,doorB.y+.4f);var b=new Vector3(-20,0,53.8f);var direction=(b-a).normalized;var normal=Vector3.Cross(Vector3.up,direction)*1.55f;
        Panel("Rear_Connection_Stone_Walk",p,a-normal+Vector3.up*.18f,b-normal+Vector3.up*.18f,b+normal+Vector3.up*.18f,a+normal+Vector3.up*.18f,paving,true);Panel("Rear_Connection_Canopy",p,a-normal+Vector3.up*3.6f,b-normal+Vector3.up*3.6f,b+normal+Vector3.up*3.6f,a+normal+Vector3.up*3.6f,pale);
        for(int i=0;i<=5;i++)foreach(int side in new[]{-1,1}){var q=Vector3.Lerp(a,b,i/5f)+normal*(side*.85f);Box("Rear_Walk_Stone_Column",p,q+Vector3.up*1.85f,new Vector3(.25f,3.3f,.25f),stone,true);}Combine(p,"Rebuilt_Rear_Link_Baked");
        var foundation=Group("Support_Ground_Under_Corrected_Wings",root);Surface("Northwest_Foundation_Strip",foundation,-130,-110,367,390,0,grass);
        // Only generated tree pits that physically intersect the rebuilt building envelope are removed.
        var trees=gate.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="Tree_Pits_Outside_Rotated_Building_Footprints");if(trees!=null){foreach(Transform tr in trees){if(!tr.name.Contains("Tree_Trunk")&&!tr.name.Contains("Tree_Crown")&&!tr.name.Contains("Stone_Tree_Pit"))continue;var local=frame.InverseTransformPoint(tr.position);if(local.x> -38&&local.x<57&&local.z> -2&&local.z<doorB.y+3)tr.gameObject.SetActive(false);}}
    }
    static void Combine(Transform p,string prefix){
        var source=p.GetComponentsInChildren<MeshFilter>().Where(m=>m.gameObject.activeInHierarchy&&m.sharedMesh!=null&&m.GetComponent<Renderer>()!=null&&m.GetComponent<Renderer>().enabled).ToArray();int index=0;
        foreach(var group in source.GroupBy(m=>m.GetComponent<Renderer>().sharedMaterial)){var mesh=new Mesh{name=prefix+"_"+index,indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};mesh.CombineMeshes(group.Select(m=>new CombineInstance{mesh=m.sharedMesh,transform=p.worldToLocalMatrix*m.transform.localToWorldMatrix}).ToArray(),true,true);mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,F+"/Meshes/"+(meshId++).ToString("D3")+"_"+prefix+"_"+index+".asset");var g=new GameObject(prefix+"_"+index,typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(p,false);g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<Renderer>().sharedMaterial=group.Key;index++;}foreach(var m in source)m.GetComponent<Renderer>().enabled=false;
    }
    static float RoadY(float z){if(z<218)return .02f;if(z<252)return Mathf.Lerp(.02f,1.02f,(z-218)/34);if(z<=348)return 1.02f;if(z<380)return Mathf.Lerp(1.02f,.02f,(z-348)/32);return .02f;}
    static List<string> Validate(){
        var r=new List<string>();bool parentSame=Vector3.Distance(complex.position,complexPosition)<.0001f&&Quaternion.Angle(complex.rotation,complexRotation)<.001f&&Vector3.Distance(complex.lossyScale,complexScale)<.0001f;r.Add((parentSame?"PASS":"FAIL")+" existing activity-center complex transform unchanged");
        int doorChanges=0;for(int i=0;i<keptDoors.Count;i++)if(Vector3.Distance(keptDoors[i].position,doorPositions[i])>.001f||Quaternion.Angle(keptDoors[i].rotation,doorRotations[i])>.001f)doorChanges++;r.Add((keptDoors.Count==4&&doorChanges==0?"PASS":"FAIL")+" entrance doors retain exact world positions and headings: count="+keptDoors.Count+", differences="+doorChanges);
        bool canopySame=Vector3.Distance(canopy.position,canopyPosition)<.0001f&&Quaternion.Angle(canopy.rotation,canopyRotation)<.001f;r.Add((canopySame?"PASS":"FAIL")+" existing independent entrance sunshade transform unchanged");
        var points=new[]{new Vector3(-35,0,0),new Vector3(35,0,0),new Vector3(-16,0,.01f),new Vector3(16,0,.01f)}.Select(frame.TransformPoint).ToArray();var direction=(points[1]-points[0]).normalized;float maxDeviation=points.Skip(2).Max(p=>Vector3.Cross(direction,p-points[0]).magnitude);r.Add((maxDeviation<.05f?"PASS":"FAIL")+" lake-facing wings/central column line coplanar deviation: "+maxDeviation+" m");
        int blocked=0,holes=0;foreach(float x in new[]{-9.5f,-4.5f,4.5f,9.5f})for(float z=181;z<=451;z+=2){var hits=Physics.RaycastAll(new Vector3(x,35,z),Vector3.down,55).Where(h=>h.collider.gameObject.activeInHierarchy).OrderByDescending(h=>h.point.y).ToArray();if(hits.Length==0){holes++;continue;}if(hits[0].point.y>RoadY(z)+.19f)blocked++;}r.Add((blocked==0&&holes==0?"PASS":"FAIL")+" road/cycle samples: obstacles="+blocked+", holes="+holes);
        int missing=root.GetComponentsInChildren<Renderer>().Count(x=>x.enabled&&x.gameObject.activeInHierarchy&&x.sharedMaterials.Any(m=>m==null||m.shader==null||m.shader.name=="Hidden/InternalErrorShader"));r.Add((missing==0?"PASS":"FAIL")+" missing new materials: "+missing);
        int scripts=SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).Where(t=>t.gameObject.activeInHierarchy).Sum(t=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));r.Add((scripts==0?"PASS":"FAIL")+" missing scripts: "+scripts);
        int steps=frame.GetComponentsInChildren<Transform>(true).Count(t=>t.name=="External_Stair_Tread");r.Add((steps==52?"PASS":"FAIL")+" side external staircase treads: "+steps);return r;
    }
    [MenuItem("Tools/CCU/Views/Rebuilt flat lake facade")]
    public static void Overview(){Selection.activeObject=null;var v=SceneView.lastActiveSceneView;if(v==null)return;v.in2DMode=false;v.orthographic=false;v.LookAtDirect(new Vector3(-88,6,395),Quaternion.Euler(20,-18,0),67);v.Repaint();}
    static void CapturePreviews(){var folder=Path.GetFullPath("outputs/CCUActivityCenterGeometryPreview");Directory.CreateDirectory(folder);var face=frame.TransformDirection(Vector3.back);var focus=frame.TransformPoint(new Vector3(0,7,7));Capture(folder+"/flat-lake-facade.png",frame.position+face*85+Vector3.up*18,focus,58);Capture(folder+"/overhead-glazed-roof-and-side-stair.png",frame.TransformPoint(new Vector3(74,62,-22)),frame.TransformPoint(new Vector3(4,5,17)),63);Capture(folder+"/side-stair-and-bicycle-area.png",frame.TransformPoint(new Vector3(70,28,-6)),frame.TransformPoint(new Vector3(29,6,12)),60);var front=entrance.TransformDirection(Vector3.back);Capture(folder+"/entrance-direction-preserved.png",entrance.position+front*62+Vector3.up*9,entrance.position+front*12+Vector3.up*5,62);Capture(folder+"/whole-building-and-lake.png",new Vector3(15,69,299),frame.TransformPoint(new Vector3(0,2,16)),65);}
    static void Capture(string path,Vector3 position,Vector3 target,float fov){var g=new GameObject("CCU_Geometry_Temporary_Preview_Camera"){hideFlags=HideFlags.HideAndDontSave};var c=g.AddComponent<Camera>();c.enabled=false;c.clearFlags=CameraClearFlags.Skybox;c.nearClipPlane=.15f;c.farClipPlane=1600;c.fieldOfView=fov;var data=g.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=false;data.renderShadows=true;g.transform.position=position;g.transform.LookAt(target);var rt=new RenderTexture(1600,900,24,RenderTextureFormat.ARGB32);rt.Create();c.targetTexture=rt;c.aspect=1600f/900;var old=RenderTexture.active;Texture2D tex=null;try{c.Render();RenderTexture.active=rt;tex=new Texture2D(1600,900,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1600,900),0,0);tex.Apply();File.WriteAllBytes(path,tex.EncodeToPNG());}finally{RenderTexture.active=old;c.targetTexture=null;rt.Release();UnityEngine.Object.DestroyImmediate(rt);if(tex!=null)UnityEngine.Object.DestroyImmediate(tex);UnityEngine.Object.DestroyImmediate(g);}}
}
