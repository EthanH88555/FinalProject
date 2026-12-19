using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class CCUGateRoadLayout
{
    const string F="Assets/CCU_Gate_Additions";
    const string ScenePath="Assets/Scenes/FirstPerson_CCU_Gate.unity";
    static Transform root;
    static Material stone, paving, white, iron, metal, green, leaf, bark, red, asphalt, flowers, lime;
    static CCUGateRoadLayout(){EditorApplication.delayCall+=Run;}
    static void Run(){
        if(File.Exists(F+"/RoadLayoutReport.txt"))return;
        if(EditorApplication.isCompiling||EditorApplication.isUpdating){EditorApplication.delayCall+=Run;return;}
        if(Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)return;
        if(SceneManager.GetActiveScene().path!=ScenePath)return;
        try{Build();}catch(Exception e){File.WriteAllText(F+"/RoadLayoutReport.txt","FAILED\n"+e);Debug.LogException(e);}
    }
    static string Hash(string p){using(var s=SHA256.Create())return BitConverter.ToString(s.ComputeHash(File.ReadAllBytes(p)));}
    static string Snapshot(GameObject[] roots)=>string.Join("\n",roots.SelectMany(r=>r.GetComponentsInChildren<Transform>(true)).SelectMany(t=>new[]{EditorJsonUtility.ToJson(t.gameObject)}.Concat(t.GetComponents<Component>().Where(c=>c!=null).Select(c=>EditorJsonUtility.ToJson(c)))));
    static Material Load(string n)=>AssetDatabase.LoadAssetAtPath<Material>(F+"/Materials/"+n+".mat");
    static Material NewMat(string n,string color){ColorUtility.TryParseHtmlString(color,out var c);var m=new Material(Shader.Find("Universal Render Pipeline/Lit"));m.SetColor("_BaseColor",c);m.SetFloat("_Smoothness",.15f);AssetDatabase.CreateAsset(m,F+"/Materials/"+n+".mat");return m;}
    static Transform Group(string n,Transform p){var t=new GameObject(n).transform;t.SetParent(p,false);return t;}
    static GameObject Obj(string n,Transform p,PrimitiveType type,Vector3 pos,Vector3 scale,Material m,bool collide=true){var g=GameObject.CreatePrimitive(type);if(type==PrimitiveType.Sphere)g.GetComponent<MeshFilter>().sharedMesh=StreetDetailMeshes.Sphere();g.name=n;g.transform.SetParent(p,false);g.transform.localPosition=pos;g.transform.localScale=scale;g.GetComponent<Renderer>().sharedMaterial=m;if(!collide)UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());return g;}
    static GameObject Box(string n,Transform p,float x,float y,float z,float w,float h,float d,Material m,bool c=true)=>Obj(n,p,PrimitiveType.Cube,new Vector3(x,y,z),new Vector3(w,h,d),m,c);
    static GameObject Cyl(string n,Transform p,float x,float y,float z,float w,float h,float d,Material m,bool c=true)=>Obj(n,p,PrimitiveType.Cylinder,new Vector3(x,y,z),new Vector3(w,h/2,d),m,c);
    static void Move(Transform t,Vector3 target){var rs=t.GetComponentsInChildren<Renderer>();var b=rs[0].bounds;foreach(var r in rs)b.Encapsulate(r.bounds);t.position+=target-new Vector3(b.center.x,b.min.y,b.center.z);}
    static void Build(){
        var scene=SceneManager.GetActiveScene();root=scene.GetRootGameObjects().Single(g=>g.name=="CCU_Gate_Additions").transform;
        var originals=scene.GetRootGameObjects().Where(g=>g!=root.gameObject).ToArray();var before=Snapshot(originals);
        var files=Directory.GetFiles("Assets","*",SearchOption.AllDirectories).Where(p=>!p.Replace('\\','/').StartsWith(F)&&p.Replace('\\','/')!=ScenePath&&p.Replace('\\','/')!=ScenePath+".meta").ToDictionary(p=>p,Hash);
        var extensionArea=new Bounds(new Vector3(0,8,148),new Vector3(112,16,95));
        var blocking=originals.Where(g=>g.name!="Ground"&&g.name!="HUD").SelectMany(g=>g.GetComponentsInChildren<Renderer>(true)).Where(r=>r.enabled&&r.gameObject.activeInHierarchy&&r.bounds.Intersects(extensionArea)).Select(r=>r.name).ToArray();
        if(blocking.Length>0)throw new Exception("Existing geometry occupies extension: "+string.Join(",",blocking));
        Directory.CreateDirectory(F+"/Backups");
        EditorSceneManager.SaveScene(scene,F+"/Backups/Before_Road_Layout.unity",true);
        stone=Load("Grey_Granite");paving=Load("Plaza_Paving");white=Load("Warm_White");iron=Load("Gate_Iron");metal=Load("Silver_Band");green=Load("Grass");leaf=Load("Foliage_Dark");bark=Load("Tree_Bark");red=Load("Red_Granite");
        asphalt=NewMat("Campus_Asphalt","#42494B");flowers=NewMat("Garden_Red_Flowers","#C74D3E");lime=NewMat("Garden_Lime_Hedge","#88A943");
        // Only previously generated additions are rearranged. Preserve their names.
        foreach(Transform child in root){if(child.name=="Gate_Walls"||child.name=="Landscaping"||child.name=="Street_Details")child.gameObject.SetActive(false);}
        var main=root.Find("Gate_Main");
        Move(main.Find("Stone_Gatehouse_30"),new Vector3(-17,.15f,137));
        Move(main.Find("Stone_Gatehouse_52"),new Vector3(17,.15f,137));
        Move(main.Find("University_Name_Pillar"),new Vector3(24,.15f,125));
        var plan=Group("Campus_Entrance_Layout",root);
        var roads=Group("Roads_RoundGarden_Left_Forward_EV",plan);
        // Existing road finishes at z=100. Surface levels meet without rebuilding it.
        Box("Road_Connection_To_Existing_North_End",roads,0,.01f,103,19.5f,.02f,6,asphalt);
        Ring(roads,"Garden_Loop_Road",0,116,9.5f,10,16.5f,16,.02f,asphalt,true);
        Box("Gate_Two_Way_Road",roads,0,.01f,158,15,.02f,56,asphalt);
        Box("Campus_Left_Turn_Road",roads,-28,.01f,116 + CampusAvenueBuilder.SideC,56,.02f,2 * CampusAvenueBuilder.SideHw,asphalt);
        Box("Electric_Vehicle_Only_Entrance",roads,11,.01f,146,4,.02f,38,asphalt);
        Box("EV_Entry_Connection",roads,13,.01f,130,7,.02f,8,asphalt);
        Box("EV_Separator_Island",roads,8.25f,.18f,149,1,.36f,29,stone);
        Box("EV_Separator_Green",roads,8.25f,.39f,149,.7f,.06f,28,green);
        for(float z=139.5f;z+2f<=182.5f;z+=10)Box("Two_Way_Centre_Line",roads,0,.035f,z,.14f,.01f,4,white,false); // 4 m dash, 6 m gap
        for(int z=136;z<163;z+=6)Arrow(roads,11,z);
        for(int z=145;z<182;z+=12){Arrow(roads,4,z);Arrow(roads,-4,z,180);}
        Box("Gate_Stop_Line",roads,4,.035f,134,6,.01f,.3f,white,false);
        var garden=Group("Central_Garden_Between_Towers",plan);
        Cyl("Oval_Stone_Garden_Kerb",garden,0,.14f,116,19,.28f,20,stone);
        Cyl("Oval_Grass",garden,0,.3f,116,18.4f,.08f,19.4f,green);
        Ring(garden,"Low_Lime_Hedge_Border",0,116,8.1f,8.6f,9,9.5f,.62f,lime,false);
        Ring(garden,"Red_Flower_Border",0,116,7,7.5f,8.1f,8.6f,.4f,flowers,false);
        // Name stone centered inside the island, directly between the guard towers.
        Box("Horizontal_Name_Base",garden,0,.55f,118,12,.55f,2.1f,stone);
        Box("Horizontal_Name_Stone",garden,0,1.65f,118,11.2f,1.8f,.75f,red);
        var signMat=Load("Horizontal_University_Name");
        Obj("University_Horizontal_Sign",garden,PrimitiveType.Quad,new Vector3(0,1.65f,117.61f),new Vector3(10.7f,1.5f,1),signMat,false);
        for(int i=0;i<5;i++){var x=-6+i*3;Box("Garden_Uplight_Base",garden,x,.4f,110.8f,.35f,.18f,.35f,iron,false);var light=Box("Garden_Uplight_Head",garden,x,.59f,110.8f,.4f,.18f,.22f,metal,false);light.transform.localRotation=Quaternion.Euler(30,0,0);}
        var walk=Group("Covered_Pedestrian_Exits",plan);
        foreach(int side in new[]{-1,1}){
            float x=side*24;
            Box("Outer_Pedestrian_Pavement",walk,x,.075f,137,9,.15f,7,paving);
            Box("Guardhouse_Extended_Roof",walk,side*23,3.72f,137,8,.32f,4.1f,stone);
            foreach(float xx in new[]{side*21,side*26.5f})foreach(float zz in new[]{135.5f,138.5f})Box("Roof_To_Ground_Column",walk,xx,1.85f,zz,.42f,3.4f,.42f,stone);
            Box("Exit_Sidewalk_To_Front",walk,side*27,.075f,127,2.5f,.15f,19,paving);
            Box("Exit_Sidewalk_Kerb",walk,side*28.3f,.16f,127,.16f,.32f,19,stone);
            for(int i=0;i<6;i++)Box("Pedestrian_Exit_Bollard",walk,side*(20+i*1.5f),.52f,133.9f,.14f,.9f,.14f,metal);
        }
        // Raised boom gate belongs to the requested left guardhouse.
        var barrier=Group("Raised_Barrier_Arm",main.Find("Stone_Gatehouse_30"));barrier.position=Vector3.zero;
        Box("Barrier_Motor_Housing",barrier,-13.5f,.68f,136,.6f,1.2f,.65f,iron);
        var arm=Box("Upright_Barrier_Boom",barrier,-13.5f,3.55f,136,.16f,5.5f,.16f,white,false);
        for(int i=0;i<6;i++)Box("Boom_Red_Reflector",barrier,-13.5f,1.3f+i*.85f,135.91f,.17f,.32f,.025f,flowers,false);
        var trees=Group("Right_Side_Tree_Reserve",plan);
        foreach(float x in new[]{20f,28f,36f})foreach(float z in new[]{150f,160f,171f,182f})Tree(trees,x,z);
        foreach(float x in new[]{-25f,-33f,-41f})Tree(trees,x,181);
        var furniture=Group("Entrance_Details",plan);
        foreach(float x in new[]{-22f,22f})foreach(float z in new[]{116f,145f})Lamp(furniture,x,z);
        foreach(int side in new[]{-1,1}){Box("Guardhouse_Crosswalk",furniture,side*10,.035f,140,4,.012f,1,white,false);}
        // A visible EV-only sign uses the existing local system font (no downloads).
        var font=Font.CreateDynamicFontFromOSFont("Microsoft JhengHei",64);
        var fontPath=F+"/CampusSignFont.fontsettings";AssetDatabase.CreateAsset(font,fontPath);AssetDatabase.SaveAssetIfDirty(font);
        Text(furniture,"電動車專用",new Vector3(14,2.8f,133),font,.24f);
        Text(furniture,"← 校內道路     直行 →",new Vector3(-7,3.4f,158),font,.2f);
        if(Snapshot(originals)!=before)throw new Exception("Original object state changed; stopping before save.");
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        var changed=files.Where(k=>Hash(k.Key)!=k.Value).Select(k=>k.Key).ToArray();
        File.WriteAllText(F+"/RoadLayoutReport.txt","COMPLETE\nOriginal scene objects/components: unchanged\nExisting asset files changed: "+changed.Length+"\n"+string.Join("\n",changed)+"\nLocation: north end, z=100..186; original objects envelope clear (supporting Ground excluded).\nNew layout: garden loop, centred sign, twin towers, pedestrian roofs and columns, raised barrier, left/forward roads, EV lane and right tree reserve.\n");
        Selection.activeGameObject=plan.gameObject;
        var view=SceneView.lastActiveSceneView;if(view!=null){view.in2DMode=false;view.LookAt(new Vector3(0,1,138),Quaternion.Euler(40,0,0),64,false,true);}
        Debug.Log("CCU_ROAD_LAYOUT_COMPLETE");
    }
    static void Ring(Transform p,string name,float cx,float cz,float ix,float iz,float ox,float oz,float y,Material m,bool collider){
        const int N=80;var vs=new Vector3[(N+1)*2];var ts=new int[N*6];for(int i=0;i<=N;i++){float a=i*Mathf.PI*2/N;vs[i*2]=new Vector3(cx+Mathf.Cos(a)*ix,y,cz+Mathf.Sin(a)*iz);vs[i*2+1]=new Vector3(cx+Mathf.Cos(a)*ox,y,cz+Mathf.Sin(a)*oz);if(i<N){int b=i*2,k=i*6;ts[k]=b;ts[k+1]=b+2;ts[k+2]=b+1;ts[k+3]=b+1;ts[k+4]=b+2;ts[k+5]=b+3;}}
        var mesh=new Mesh{name=name};mesh.vertices=vs;mesh.triangles=ts;mesh.RecalculateNormals();mesh.RecalculateBounds();Directory.CreateDirectory(F+"/Meshes");AssetDatabase.CreateAsset(mesh,F+"/Meshes/"+name+".asset");
        var g=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(p,false);g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<Renderer>().sharedMaterial=m;if(collider)g.AddComponent<MeshCollider>().sharedMesh=mesh;
    }
    static void Arrow(Transform p,float x,float z,float angle=0){var t=Group("Road_Direction_Arrow",p);t.localPosition=new Vector3(x,.04f,z);t.localRotation=Quaternion.Euler(0,angle,0);Box("Stem",t,0,0,0,.18f,.01f,1.5f,white,false);foreach(int side in new[]{-1,1}){var b=Box("Head",t,side*.22f,0,.65f,.16f,.01f,.75f,white,false);b.transform.localRotation=Quaternion.Euler(0,side*40,0);}}
    static void Tree(Transform p,float x,float z){Cyl("Tree_Trunk",p,x,2.2f,z,.45f,4.4f,.45f,bark);Obj("Broad_Canopy",p,PrimitiveType.Sphere,new Vector3(x,5.5f,z),new Vector3(6,5,5.5f),leaf,false);Obj("Canopy_Lobe",p,PrimitiveType.Sphere,new Vector3(x+1.6f,5,z-.8f),new Vector3(4.5f,3.5f,4.5f),green,false);}
    static void Lamp(Transform p,float x,float z){Cyl("Globe_Lamp_Post",p,x,1.7f,z,.12f,3.4f,.12f,metal);Obj("Globe_Lamp",p,PrimitiveType.Sphere,new Vector3(x,3.5f,z),Vector3.one*.5f,white,false);}
    static void Text(Transform p,string s,Vector3 pos,Font font,float size){var g=new GameObject("Sign_"+s);g.transform.SetParent(p,false);g.transform.localPosition=pos;var t=g.AddComponent<TextMesh>();t.text=s;t.font=font;t.fontSize=64;t.characterSize=size;t.anchor=TextAnchor.MiddleCenter;t.color=Color.white;g.GetComponent<Renderer>().sharedMaterial=font.material;Box("Signboard",p,pos.x,pos.y,pos.z+.04f,5,1,.08f,iron);}
}
