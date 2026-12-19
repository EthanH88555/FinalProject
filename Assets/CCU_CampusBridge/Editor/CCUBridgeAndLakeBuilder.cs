using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

// One-time editor construction. No runtime component, network access, or original asset writes.
[InitializeOnLoad]
public static class CCUBridgeAndLakeBuilder
{
    const string Folder="Assets/CCU_CampusBridge";
    const string ScenePath="Assets/Scenes/FirstPerson_CCU_Gate.unity";
    const string Report=Folder+"/BridgeBuildReport.txt";
    static Transform root;
    static Material road,tile,lineWhite,lineYellow,stone,stoneLight,stoneDark,metal,glass,wood,green,foliage,foliageLight,trunk,water,waterLight,soil,gold;
    static int meshNumber;
    static float tail,start,end;
    static double nextCheck;
    static CCUBridgeAndLakeBuilder(){EditorApplication.update+=Check;}
    static void Check(){
        if(EditorApplication.timeSinceStartup<nextCheck)return;nextCheck=EditorApplication.timeSinceStartup+1;
        if(File.Exists(Report)){EditorApplication.update-=Check;return;}
        if(EditorApplication.isCompiling||EditorApplication.isUpdating||Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)return;
        if(SceneManager.GetActiveScene().path!=ScenePath)return;
        EditorApplication.update-=Check;
        try{Build();}catch(Exception e){File.WriteAllText(Report,"FAILED\n"+e);Debug.LogException(e);}
    }
    [MenuItem("Tools/CCU/Build central booth, bridge and lake")]
    public static void Build(){
        if(Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Stop Play mode before construction.");
        var scene=SceneManager.GetActiveScene();if(scene.path!=ScenePath)throw new Exception("Open the CCU gate scene first.");
        if(scene.GetRootGameObjects().Any(g=>g.name=="CCU_CampusBridge_Additions")){Debug.Log("Bridge already exists; skipped.");return;}
        Directory.CreateDirectory(Folder+"/Materials");Directory.CreateDirectory(Folder+"/Meshes");Directory.CreateDirectory(Folder+"/Prefabs");Directory.CreateDirectory(Folder+"/Backups");
        var originals=scene.GetRootGameObjects();
        var roads=originals.SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).Where(t=>t.name=="Gate_Two_Way_Road").ToArray();
        if(roads.Length!=1)throw new Exception("Cannot uniquely locate the existing campus road.");
        var roadBounds=roads[0].GetComponent<Renderer>().bounds;tail=roadBounds.max.z;
        float groundEnd=originals.SelectMany(g=>g.GetComponentsInChildren<Renderer>(true)).Where(r=>r.name=="Ground"||r.name=="Campus_Ground_Extension_Beyond_Old_Map").Select(r=>r.bounds.max.z).DefaultIfEmpty(tail).Max();
        start=Mathf.Max(tail+34,groundEnd+12);end=start+96;
        var extensionEnvelope=new Bounds(new Vector3(0,1,(tail+end+50)/2),new Vector3(230,22,end+50-tail));
        extensionEnvelope.min=new Vector3(-115,-10,tail+.1f);
        var blocked=originals.Where(g=>g.name!="Ground").SelectMany(g=>g.GetComponentsInChildren<Renderer>(true)).Where(r=>r.enabled&&r.gameObject.activeInHierarchy&&r.name!="Campus_Ground_Extension_Beyond_Old_Map"&&r.bounds.Intersects(extensionEnvelope)).Select(r=>r.name).Distinct().ToArray();
        if(blocked.Length>0)throw new Exception("Existing geometry occupies bridge extension: "+string.Join(", ",blocked));
        var hashes=Directory.GetFiles("Assets","*",SearchOption.AllDirectories)
            .Concat(Directory.GetFiles("ProjectSettings","*",SearchOption.AllDirectories))
            .Concat(Directory.GetFiles("Packages","*",SearchOption.TopDirectoryOnly))
            .Where(p=>!p.Replace('\\','/').StartsWith(Folder)&&p.Replace('\\','/')!=ScenePath&&p.Replace('\\','/')!=ScenePath+".meta")
            .ToDictionary(p=>p,Hash);
        EditorSceneManager.SaveScene(scene,Folder+"/Backups/Before_Campus_Bridge.unity",true);
        string originalSnapshot=Snapshot(originals);
        SetupMaterials();
        root=Group("CCU_CampusBridge_Additions",null);SceneManager.MoveGameObjectToScene(root.gameObject,scene);
        var booth=Group("Central_Entrance_Guard_Booth",root);
        var bridge=Group("Ningjing_Lake_Three_Arch_Bridge",root);
        var lake=Group("Ningjing_Lake_And_Lower_Banks",root);
        var avenue=Group("Avenue_Approaches_And_Extension",root);
        var landscape=Group("Lakeside_Planting_And_Paths",root);
        BuildBooth(booth,Mathf.Min(tail-40,174));
        BuildAvenue(avenue);BuildBridge(bridge);BuildLake(lake);PlantBanks(landscape);
        if(Snapshot(originals)!=originalSnapshot)throw new Exception("Existing object/component comparison failed. Scene not saved.");
        var validation=Validate(booth,bridge,lake,avenue);
        if(validation.Any(s=>s.StartsWith("FAIL")))throw new Exception(string.Join("\n",validation));
        PrefabUtility.SaveAsPrefabAsset(root.gameObject,Folder+"/Prefabs/CCU_CampusBridge_Additions.prefab");
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        var changes=hashes.Where(k=>!File.Exists(k.Key)||Hash(k.Key)!=k.Value).Select(k=>k.Key).ToArray();
        var message="COMPLETE\nScene: "+ScenePath+"\nPlaying during build: "+Application.isPlaying
            +"\nOriginal objects/components: unchanged\nExisting asset/settings/package file changes: "+changes.Length+"\n"+string.Join("\n",changes)
            +"\nExisting road end z="+tail+"; bridge z="+start+".."+end
            +"\nBridge deck road y=1.02, lake surface y=-7.3; elevation difference 8.32 m (game-scale estimate)."
            +"\nThree main arch spans of 32 m, inset spandrel columns, pedestrian sidewalks, right bicycle lane, parapets and lamps."
            +"\nRoot objects added: "+root.GetComponentsInChildren<Transform>(true).Length
            +"\n"+string.Join("\n",validation)
            +"\nReference dimensions are visual estimates from supplied photos, not surveyed measurements. No traffic NPCs or pedestrians were added.\n";
        File.WriteAllText(Report,message);Debug.Log("CCU_BRIDGE_LAKE_COMPLETE\n"+message);
        Selection.activeGameObject=bridge.gameObject;
        var view=SceneView.lastActiveSceneView;if(view!=null){view.in2DMode=false;view.LookAt(new Vector3(1,-2,(start+end)/2),Quaternion.Euler(15,65,0),85,false,true);}
    }
    static string Hash(string p){using(var s=SHA256.Create())return BitConverter.ToString(s.ComputeHash(File.ReadAllBytes(p))).Replace("-","");}
    static string Snapshot(GameObject[] gs)=>string.Join("\n",gs.SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).SelectMany(t=>new[]{EditorJsonUtility.ToJson(t.gameObject)}.Concat(t.GetComponents<Component>().Where(c=>c!=null).Select(c=>EditorJsonUtility.ToJson(c)))));
    static Transform Group(string n,Transform p){var t=new GameObject(n).transform;if(p!=null)t.SetParent(p,false);return t;}
    static Material Original(string n)=>AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/"+n+".mat");
    static Material Mat(string n,string hex,float smooth=.22f,float metallic=0){ColorUtility.TryParseHtmlString(hex,out var c);var m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=n};m.SetColor("_BaseColor",c);m.SetFloat("_Smoothness",smooth);m.SetFloat("_Metallic",metallic);AssetDatabase.CreateAsset(m,Folder+"/Materials/"+n+".mat");return m;}
    static void SetupMaterials(){
        road=Original("Asphalt");tile=Original("Sidewalk");lineWhite=Original("LineWhite");lineYellow=Original("LineYellow");
        if(road==null||tile==null||lineWhite==null||lineYellow==null)throw new Exception("Original road materials unavailable.");
        stone=Mat("Weathered_Warm_Concrete","#AEA88F");stoneLight=Mat("Pale_Concrete_Trim","#D0C9AE");stoneDark=Mat("Bridge_Stone_Shadow","#777B69");metal=Mat("Brushed_Silver","#A3AFAB",.5f,.5f);
        glass=Mat("Guardroom_Tinted_Glass","#35585B",.8f,.25f);wood=Mat("Booth_Dark_Fascia","#293D35");
        green=Mat("Lake_Bank_Grass","#647F43");foliage=Mat("Lake_Tree_Leaves","#355B35");foliageLight=Mat("Lake_Tree_Leaves_Light","#657E43");trunk=Mat("Lake_Tree_Trunk","#6E5B45");
        water=Mat("Ningjing_Lake_Water","#4C7069",.88f,.32f);waterLight=Mat("Lake_Ripple_Highlight","#6D8B7F",.7f,.2f);soil=Mat("Lake_Bed_And_Shore","#605C43");gold=Mat("Barrier_Yellow","#DEAF3C");
    }
    static GameObject Primitive(string n,Transform p,PrimitiveType type,Vector3 pos,Vector3 scale,Material m,bool collider=true){var g=GameObject.CreatePrimitive(type);if(type==PrimitiveType.Sphere)g.GetComponent<MeshFilter>().sharedMesh=StreetDetailMeshes.Sphere();g.name=n;g.transform.SetParent(p,false);g.transform.localPosition=pos;g.transform.localScale=scale;g.GetComponent<Renderer>().sharedMaterial=m;if(!collider)UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());return g;}
    static GameObject Box(string n,Transform p,Vector3 v,Vector3 s,Material m,bool c=true)=>Primitive(n,p,PrimitiveType.Cube,v,s,m,c);
    static GameObject Cylinder(string n,Transform p,Vector3 v,float diameter,float height,Material m,bool c=true)=>Primitive(n,p,PrimitiveType.Cylinder,v,new Vector3(diameter,height/2,diameter),m,c);
    static void Beam(string n,Transform p,Vector3 a,Vector3 b,float width,float depth,Material m,bool collide=false){var g=Box(n,p,(a+b)/2,new Vector3(width,Vector3.Distance(a,b),depth),m,collide);g.transform.up=(b-a).normalized;}
    static void Surface(string n,Transform p,List<Vector3> v,List<int> t,Material m,bool collider){var mesh=new Mesh{name=n};if(v.Count>65535)mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;mesh.SetVertices(v);mesh.SetTriangles(t,0);mesh.uv=v.Select(a=>new Vector2(a.x,a.z)).ToArray();mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,Folder+"/Meshes/"+(meshNumber++).ToString("D3")+"_"+n+".asset");var g=new GameObject(n,typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(p,false);g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<Renderer>().sharedMaterial=m;if(collider)g.AddComponent<MeshCollider>().sharedMesh=mesh;}
    static void Quad(string n,Transform p,Vector3 a,Vector3 b,Vector3 c,Vector3 d,Material m,bool collider=true){var v=new List<Vector3>{a,b,c,d};var t=new List<int>{0,1,2,0,2,3};if(Vector3.Cross(b-a,c-a).y<0)t=new List<int>{0,2,1,0,3,2};Surface(n,p,v,t,m,collider);}
    static void Ribbon(string n,Transform p,float xl,float xr,float za,float zb,float ya,float yb,Material m,bool c=true)=>Quad(n,p,new Vector3(xl,ya,za),new Vector3(xl,yb,zb),new Vector3(xr,yb,zb),new Vector3(xr,ya,za),m,c);
    static Material SignMaterial(string file){var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(Folder+"/Textures/"+file+".png");if(tex==null)throw new Exception("Missing local sign texture "+file);var m=new Material(Shader.Find("Universal Render Pipeline/Unlit")){name=file};m.SetTexture("_BaseMap",tex);m.SetColor("_BaseColor",Color.white);AssetDatabase.CreateAsset(m,Folder+"/Materials/"+file+".mat");return m;}
    static void Sign(string n,Transform p,Vector3 pos,Vector2 size,Material m,float yaw=0){var g=Primitive(n,p,PrimitiveType.Quad,pos,new Vector3(size.x,size.y,1),m,false);g.transform.localRotation=Quaternion.Euler(0,yaw,0);}
    static void BuildBooth(Transform p,float z){
        var island=Group("Central_Safety_Island",p);
        Box("Central_Island_Kerb",island,new Vector3(0,.14f,z),new Vector3(3.3f,.28f,9),stoneLight);
        Cylinder("Island_Rounded_Nose",island,new Vector3(0,.14f,z-4.5f),3.3f,.28f,stoneLight);
        Cylinder("Island_Rounded_Tail",island,new Vector3(0,.14f,z+4.5f),3.3f,.28f,stoneLight);
        Cylinder("Guard_Booth_Stone_Plinth",p,new Vector3(0,.55f,z),2.9f,.82f,stoneDark);
        Cylinder("Guard_Booth_Window_Base",p,new Vector3(0,1.04f,z),3.02f,.16f,metal);
        for(int i=0;i<10;i++){
            float angle=i*Mathf.PI*2/10;var centre=new Vector3(Mathf.Sin(angle)*1.35f,2.02f,z+Mathf.Cos(angle)*1.35f);
            var panel=Box("Faceted_Glass_Window",p,centre,new Vector3(.82f,1.8f,.06f),glass,false);panel.transform.localRotation=Quaternion.Euler(0,i*36,0);
            Cylinder("Vertical_Window_Mullion",p,new Vector3(Mathf.Sin(angle+Mathf.PI/10)*1.39f,2.03f,z+Mathf.Cos(angle+Mathf.PI/10)*1.39f),.075f,1.9f,metal,false);
        }
        Cylinder("Roof_Fascia",p,new Vector3(0,3.13f,z),3.35f,.5f,wood);
        Cylinder("Flat_Canopy_Roof",p,new Vector3(0,3.46f,z),3.8f,.18f,stoneDark);
        Box("Rear_Staff_Door",p,new Vector3(0,1.45f,z+1.4f),new Vector3(.8f,2.3f,.08f),wood);
        var name=SignMaterial("GateBoothName");Sign("Booth_University_Name",p,new Vector3(0,3.13f,z-1.7f),new Vector2(3.2f,.62f),name);
        Sign("Booth_Rear_Name",p,new Vector3(0,3.13f,z+1.7f),new Vector2(3.2f,.62f),name,180);
        foreach(int side in new[]{-1,1}){
            // Inbound boom sits beside the planted median, outbound stays by the booth.
            float boomZ = side > 0 ? z + 10f : z - 2.5f;
            Box("Yellow_Barrier_Housing",p,new Vector3(side*1.95f,.72f,boomZ),new Vector3(.55f,1.35f,.6f),gold);
            var a=new Vector3(side*1.95f,1.28f,boomZ);var b=a+new Vector3(side*.8f,4.2f,0);Beam("Raised_Central_Boom",p,a,b,.12f,.12f,lineWhite);
            for(int i=0;i<6;i++){var q=Vector3.Lerp(a,b,(i+.3f)/6);var bar=Box("Boom_Reflective_Band",p,q,new Vector3(.13f,.28f,.13f),gold,false);bar.transform.up=(b-a).normalized;}
            for(int j=0;j<5;j++){
                var q=new Vector3(side*2.15f,.45f,z-6+j*2.3f);Cylinder("Entrance_Flexible_Bollard",p,q,.1f,.85f,gold);Cylinder("Bollard_Reflective_Ring",p,q+Vector3.up*.2f,.105f,.12f,lineWhite,false);
            }
            Cylinder("Flag_Pole",p,new Vector3(side*2.25f,4,z+1.5f),.065f,7.7f,metal,false);
        }
        // Visual speed humps remain low so the existing motorcycle can pass normally.
        for(int i=0;i<12;i++)Box("Entrance_Yellow_Black_Hump",p,new Vector3(-6.6f+i*1.2f,.045f,z-9),new Vector3(1.16f,.05f,.5f),i%2==0?gold:wood,false);
    }
    static float RoadHeight(float z){if(z<start)return Mathf.Lerp(.02f,1.02f,Mathf.InverseLerp(tail,start,z));if(z<=end)return 1.02f;return Mathf.Lerp(1.02f,.02f,Mathf.InverseLerp(end,end+32,z));}
    static void BuildAvenue(Transform p){
        Ribbon("South_Approach_Drivable_Slope",p,-7.5f,7.5f,tail,start,.02f,1.02f,road);
        Ribbon("South_Approach_Right_Cycle_Lane",p,7.5f,11.5f,tail,start,.02f,1.02f,road);
        Ribbon("South_Approach_Left_Walk",p,-11.3f,-7.5f,tail,start,.17f,1.17f,tile);
        Ribbon("South_Approach_Right_Walk",p,11.5f,14.7f,tail,start,.17f,1.17f,tile);
        Ribbon("North_Exit_Drivable_Slope",p,-7.5f,7.5f,end,end+32,1.02f,.02f,road);
        Ribbon("North_Exit_Right_Cycle_Lane",p,7.5f,11.5f,end,end+32,1.02f,.02f,road);
        Ribbon("North_Exit_Left_Walk",p,-11.3f,-7.5f,end,end+32,1.17f,.17f,tile);
        Ribbon("North_Exit_Right_Walk",p,11.5f,14.7f,end,end+32,1.17f,.17f,tile);
        Ribbon("Campus_Road_Continuation",p,-7.5f,11.5f,end+32,end+56,.02f,.02f,road);
        Ribbon("Continuation_Left_Walk",p,-11.3f,-7.5f,end+32,end+56,.17f,.17f,tile);
        Ribbon("Continuation_Right_Walk",p,11.5f,14.7f,end+32,end+56,.17f,.17f,tile);
        foreach(float x in new[]{-.15f,.15f}){
            Ribbon("Double_Yellow_South",p,x-.05f,x+.05f,tail,start,.038f,1.038f,lineYellow,false);
            Ribbon("Double_Yellow_Bridge",p,x-.05f,x+.05f,start,end,1.038f,1.038f,lineYellow,false);
            Ribbon("Double_Yellow_North",p,x-.05f,x+.05f,end,end+32,1.038f,.038f,lineYellow,false);
            Ribbon("Double_Yellow_Continuation",p,x-.05f,x+.05f,end+32,end+56,.038f,.038f,lineYellow,false);
        }
        foreach(float x in new[]{-6.9f,7.5f,11.2f}){
            Ribbon("White_Edge_South",p,x-.055f,x+.055f,tail,start,.04f,1.04f,lineWhite,false);
            Ribbon("White_Edge_Bridge",p,x-.055f,x+.055f,start,end,1.04f,1.04f,lineWhite,false);
            Ribbon("White_Edge_North",p,x-.055f,x+.055f,end,end+32,1.04f,.04f,lineWhite,false);
        }
        for(int i=0;i<9;i++){
            float x=-6.5f+i*2;float z=tail+5;float y=RoadHeight(z)+.018f;
            Ribbon("Bridge_Entrance_Zebra",p,x,x+.8f,z-1.5f,z+1.5f,RoadHeight(z-1.5f)+.02f,RoadHeight(z+1.5f)+.02f,lineWhite,false);
        }
        // (the 25 km/h sign by the bridge-foot crosswalk was removed, 2026/12/7)
        // bike symbols every 12 m; the first one (tail+4) sat on the bridge-foot crosswalk, so they start at tail+16
        for(float z=tail+16;z<end+54;z+=12){CycleMark(p,9.5f,z,RoadHeight(Mathf.Min(z,end+32))+.025f);}
    }
    static void CycleMark(Transform p,float x,float z,float y){
        foreach(float dz in new[]{-.36f,.36f}){
            var ring=Primitive("Cycle_Symbol_Wheel",p,PrimitiveType.Cylinder,new Vector3(x,y,z+dz),new Vector3(.38f,.003f,.38f),lineWhite,false);
            var centre=Primitive("Cycle_Wheel_Inset",p,PrimitiveType.Cylinder,new Vector3(x,y+.004f,z+dz),new Vector3(.25f,.003f,.25f),road,false);
        }
        Beam("Cycle_Frame",p,new Vector3(x-.25f,y,z-.2f),new Vector3(x+.25f,y,z+.2f),.055f,.055f,lineWhite);
        Beam("Cycle_Frame",p,new Vector3(x+.25f,y,z-.2f),new Vector3(x-.25f,y,z+.2f),.055f,.055f,lineWhite);
    }
    static void BuildBridge(Transform p){
        Box("Continuous_Reinforced_Deck",p,new Vector3(1.7f,.675f,(start+end)/2),new Vector3(26.4f,.65f,end-start),stone);
        Ribbon("Bridge_Main_Road",p,-7.5f,7.5f,start,end,1.02f,1.02f,road);
        Ribbon("Bridge_Right_Cycle_Lane",p,7.5f,11.5f,start,end,1.02f,1.02f,road);
        Box("Left_Raised_Sidewalk_Support",p,new Vector3(-9.4f,1.06f,(start+end)/2),new Vector3(3.8f,.2f,end-start),stoneLight);
        Box("Right_Raised_Sidewalk_Support",p,new Vector3(13.1f,1.06f,(start+end)/2),new Vector3(3.2f,.2f,end-start),stoneLight);
        Ribbon("Bridge_Left_Tiled_Walkway",p,-11.3f,-7.5f,start,end,1.17f,1.17f,tile);
        Ribbon("Bridge_Right_Tiled_Walkway",p,11.5f,14.7f,start,end,1.17f,1.17f,tile);
        foreach(float x in new[]{-11.4f,14.8f}){
            Box("Bridge_Edge_Stringcourse",p,new Vector3(x,.63f,(start+end)/2),new Vector3(.45f,.45f,end-start),stoneLight);
            Box("Stone_Parapet_Lower_Rail",p,new Vector3(x,1.38f,(start+end)/2),new Vector3(.3f,.25f,end-start),stone);
            Box("Stone_Parapet_Top_Rail",p,new Vector3(x,2.2f,(start+end)/2),new Vector3(.4f,.18f,end-start),stoneLight);
            for(float z=start;z<=end+.1f;z+=3.2f){Box("Stone_Parapet_Post",p,new Vector3(x,1.76f,z),new Vector3(.28f,1,.34f),stone);Box("Parapet_Post_Cap",p,new Vector3(x,2.3f,z),new Vector3(.46f,.12f,.48f),stoneLight);}
            for(int span=0;span<3;span++){
                float za=start+32*span;Arch(p,x,za,za+32);
                for(int i=0;i<=10;i++){
                    float z=za+i*3.2f;float u=(z-(za+16))/16;
                    float bottom=-6.8f+5.45f*Mathf.Sqrt(Mathf.Max(0,1-u*u))+.62f;
                    float height=.36f-bottom;
                    if(height>.15f)Box("Open_Spandrel_Vertical_Column",p,new Vector3(x,bottom+height/2,z),new Vector3(.84f,height,.65f),stoneLight);
                }
            }
        }
        for(int i=0;i<=3;i++){
            float z=start+32*i;
            Box("Pier_Submerged_Footing",p,new Vector3(1.7f,-8.2f,z),new Vector3(29,1.1f,3.5f),stoneDark);
            foreach(float x in new[]{-11.4f,1.7f,14.8f})Box("Bridge_Pier",p,new Vector3(x,-4.1f,z),new Vector3(1.65f,7.1f,2.15f),stone);
            Box("Pier_Crossbeam",p,new Vector3(1.7f,-.12f,z),new Vector3(26.6f,.85f,1.6f),stone);
        }
        var banner=SignMaterial("CampusBanner");
        for(float z=start+4;z<end;z+=14){AvenueLamp(p,-10.5f,z,1.17f,1,banner);AvenueLamp(p,13.8f,z,1.17f,-1,banner);}
        // Small periodic expansion joints follow the riding surface.
        foreach(float z in new[]{start+.15f,start+32,start+64,end-.15f})Box("Deck_Expansion_Joint",p,new Vector3(1.5f,1.028f,z),new Vector3(20,.008f,.045f),stoneDark,false);
    }
    static void Face(List<Vector3> v,List<int> t,int a,int b,int c,int d,Vector3 desired){if(Vector3.Dot(Vector3.Cross(v[b]-v[a],v[c]-v[a]),desired)>=0)t.AddRange(new[]{a,b,c,a,c,d});else t.AddRange(new[]{a,c,b,a,d,c});}
    static void Arch(Transform p,float x,float za,float zb){
        const int N=48;var v=new List<Vector3>();var t=new List<int>();
        for(int i=0;i<=N;i++){float z=Mathf.Lerp(za,zb,i/(float)N);float u=(z-(za+zb)/2)/((zb-za)/2);float y=-6.8f+5.45f*Mathf.Sqrt(Mathf.Max(0,1-u*u));v.Add(new Vector3(x-.52f,y,z));v.Add(new Vector3(x+.52f,y,z));v.Add(new Vector3(x-.52f,y+.65f,z));v.Add(new Vector3(x+.52f,y+.65f,z));}
        for(int i=0;i<N;i++){int b=i*4;Face(v,t,b,b+4,b+6,b+2,Vector3.left);Face(v,t,b+1,b+3,b+7,b+5,Vector3.right);Face(v,t,b+2,b+6,b+7,b+3,Vector3.up);Face(v,t,b,b+1,b+5,b+4,Vector3.down);}
        Face(v,t,0,2,3,1,Vector3.back);int e=N*4;Face(v,t,e,e+1,e+3,e+2,Vector3.forward);
        Surface("Main_Concrete_Arch",p,v,t,stoneLight,false);
    }
    static void AvenueLamp(Transform p,float x,float z,float ground,int inward,Material banner){
        Cylinder("Lamp_Stone_Base",p,new Vector3(x,ground+.18f,z),.42f,.36f,stoneDark);
        Cylinder("Tall_Avenue_Lamp",p,new Vector3(x,ground+4.9f,z),.13f,9.8f,metal);
        Beam("Lamp_Inward_Arm",p,new Vector3(x,ground+9.65f,z),new Vector3(x+inward*1.35f,ground+9.8f,z),.1f,.1f,metal);
        Box("Avenue_Lamp_Head",p,new Vector3(x+inward*1.35f,ground+9.77f,z),new Vector3(1.25f,.17f,.45f),stoneDark,false);
        Box("Avenue_Lamp_Diffuser",p,new Vector3(x+inward*1.35f,ground+9.67f,z),new Vector3(.9f,.025f,.3f),lineWhite,false);
        Sign("CCU_Blue_Avenue_Banner",p,new Vector3(x+inward*.4f,ground+5,z),new Vector2(.7f,2),banner);
        Sign("CCU_Banner_Reverse",p,new Vector3(x+inward*.4f,ground+5,z+.015f),new Vector2(.7f,2),banner,180);
    }
    static void BuildLake(Transform p){
        float south=start-4,north=end+4;
        Box("Lake_Bed_Below_Water",p,new Vector3(0,-9.4f,(south+north)/2),new Vector3(180,.5f,north-south),soil);
        Ribbon("Lake_Water_Surface",p,-90,90,south,north,-7.3f,-7.3f,water,false);
        Ribbon("South_Grassed_Sloping_Bank",p,-90,90,start-12,south,0,-9,green);
        Ribbon("North_Grassed_Sloping_Bank",p,-90,90,north,end+18,-9,0,green);
        Quad("West_Grassed_Sloping_Bank",p,new Vector3(-110,0,south),new Vector3(-110,0,north),new Vector3(-90,-9,north),new Vector3(-90,-9,south),green);
        Quad("East_Grassed_Sloping_Bank",p,new Vector3(90,-9,south),new Vector3(90,-9,north),new Vector3(110,0,north),new Vector3(110,0,south),green);
        Box("Far_Shore_Campus_Ground",p,new Vector3(0,-.2f,end+37),new Vector3(220,.4f,38),green);
        Box("West_Bank_Ground",p,new Vector3(-120,-.2f,(south+north)/2),new Vector3(20,.4f,north-south+24),green);
        Box("East_Bank_Ground",p,new Vector3(120,-.2f,(south+north)/2),new Vector3(20,.4f,north-south+24),green);
        // Water ripples are static low-poly highlights, with no expensive reflection camera.
        var random=new System.Random(931);
        for(int i=0;i<110;i++){float x=(float)(random.NextDouble()*170-85),z=Mathf.Lerp(south+2,north-2,(float)random.NextDouble());if(x>-14&&x<18)continue;Box("Water_Ripple",p,new Vector3(x,-7.288f,z),new Vector3(1+(float)random.NextDouble()*3,.006f,.025f),waterLight,false);}
        // Retaining terraces and lower lake path make the elevation legible from the side.
        Ribbon("Lower_Lake_Walk",p,-76,-16,south+2,south+4,-6.65f,-6.65f,stoneDark);
        Box("South_Retaining_Stone_Base",p,new Vector3(-47,-7.1f,south+2),new Vector3(60,.9f,.7f),stone);
        for(int i=0;i<18;i++){float z=start-11+i*.54f,y=-i*.36f;Box("Lakeside_Descending_Step",p,new Vector3(-20,y-.15f,z),new Vector3(2.3f,.3f,.6f),stoneLight);}
        var name=SignMaterial("LakeName");Box("Lake_Name_Stone",p,new Vector3(-27,.8f,start-13),new Vector3(3.6f,1.4f,.65f),stone);Sign("Ningjing_Lake_Name",p,new Vector3(-27,.8f,start-13.34f),new Vector2(3.25f,1),name);
    }
    static void PlantBanks(Transform p){
        for(int side=-1;side<=1;side+=2){
            for(int i=0;i<8;i++)Tree(p,side*(25+i*9),start-14,6+(i%3),i);
            for(int i=0;i<8;i++)Tree(p,side*(25+i*9),end+19,7+(i%3),i+2);
            for(int i=0;i<7;i++)Tree(p,side*113,start-2+i*16,6+(i%3),i+1);
        }
        for(float z=tail+2;z<start-11;z+=7){Tree(p,-15,z,7,1);Tree(p,18,z,7,2);}
        for(float z=end+22;z<end+55;z+=9){Tree(p,-16,z,7,1);Tree(p,19,z,7,2);}
        // Low hedges frame the approach but stop before the lake so the bridge side remains visible.
        for(float z=tail;z<start-10;z+=2.5f){Shrub(p,-12.8f,z);Shrub(p,16.2f,z);}
        for(int i=0;i<10;i++){Shrub(p,-37-i*5,start-10);Shrub(p,35+i*5,end+16);}
    }
    static void Tree(Transform p,float x,float z,float h,int variation){var t=Group("Lakeside_Broadleaf_Tree",p);Cylinder("Tree_Trunk",t,new Vector3(x,h*.31f,z),.48f,h*.62f,trunk);Primitive("Broad_Crown",t,PrimitiveType.Sphere,new Vector3(x,h*.8f,z),new Vector3(5.5f,h*.55f,5),variation%2==0?foliage:foliageLight,false);Primitive("Crown_Lobe",t,PrimitiveType.Sphere,new Vector3(x-1.7f,h*.72f,z-.8f),new Vector3(4,h*.4f,4),foliage,false);}
    static void Shrub(Transform p,float x,float z)=>Primitive("Bank_Hedge",p,PrimitiveType.Sphere,new Vector3(x,.65f,z),new Vector3(2,1.2f,2),foliage,false);
    static List<string> Validate(Transform booth,Transform bridge,Transform lake,Transform avenue){
        Physics.SyncTransforms();var result=new List<string>();
        int samples=0;foreach(float x in new[]{-4f,4f,9.5f})for(float z=tail+.5f;z<=end+54;z+=2){
            if(!Physics.Raycast(new Vector3(x,6,z),Vector3.down,out var hit,20)||!hit.transform.IsChildOf(root))result.Add("FAIL: road collider missing at "+x+","+z);
            else if(Mathf.Abs(hit.point.y-RoadHeight(Mathf.Min(z,end+32)))>.15f)result.Add("FAIL: drivable height mismatch at "+x+","+z+" got "+hit.point.y);
            samples++;
        }
        foreach(float z in new[]{start+8,start+45,end-8})if(!Physics.Raycast(new Vector3(32,4,z),Vector3.down,out var h,20)||h.point.y>-8)result.Add("FAIL: ground hides lake depression at z="+z);
        int missingMat=root.GetComponentsInChildren<Renderer>(true).Count(r=>r.sharedMaterials.Any(m=>m==null||m.shader==null));
        if(missingMat>0)result.Add("FAIL: missing renderer materials "+missingMat);
        int missingScript=root.GetComponentsInChildren<Transform>(true).Sum(t=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));
        if(missingScript>0)result.Add("FAIL: missing scripts "+missingScript);
        if(!result.Any(s=>s.StartsWith("FAIL")))result.Add("PASS: "+samples+" road/cycle-lane collider and surface-height samples; three open lake-depth probes; material/script checks.");
        return result;
    }
}
