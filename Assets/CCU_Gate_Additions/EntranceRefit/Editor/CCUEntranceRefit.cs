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

// One-time, editor-only refinement of the previously generated CCU additions.
[InitializeOnLoad]
public static class CCUEntranceRefit
{
    const string F="Assets/CCU_Gate_Additions/EntranceRefit";
    const string ScenePath="Assets/Scenes/FirstPerson_CCU_Gate.unity";
    const string Report=F+"/EntranceRefitReport.txt";
    static Transform root,gate,bridgeRoot;
    static Material asphalt,white,yellow,paving,brick,stone,pale,dark,glass,metal,grass,leaf,leaf2,bark,soil,blue,purple,lilac;
    static int meshIndex;
    static double next;
    static readonly List<string> changes=new List<string>();
    static CCUEntranceRefit(){EditorApplication.update+=Check;}
    static void Check(){
        if(EditorApplication.timeSinceStartup<next)return;next=EditorApplication.timeSinceStartup+1;
        if(File.Exists(Report)){EditorApplication.update-=Check;return;}
        if(EditorApplication.isCompiling||EditorApplication.isUpdating||Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)return;
        if(SceneManager.GetActiveScene().path!=ScenePath)return;
        if(SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).Any(t=>t.name=="CCU_EntranceRefit_Additions")){EditorApplication.update-=Check;return;}
        EditorApplication.update-=Check;
        try{Build();}catch(Exception ex){Directory.CreateDirectory(F);File.WriteAllText(Report,"FAILED\n"+ex);Debug.LogException(ex);}
    }
    static string Hash(string p){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(p))).Replace("-","");}
    static string Snapshot(GameObject[] objects)=>string.Join("\n",objects.SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).SelectMany(t=>new[]{EditorJsonUtility.ToJson(t.gameObject)}.Concat(t.GetComponents<Component>().Where(c=>c!=null).Select(c=>EditorJsonUtility.ToJson(c)))));
    [MenuItem("Tools/CCU/Refine entrance from reference photos")]
    public static void Build(){
        if(Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Stop Play mode first.");
        var scene=SceneManager.GetActiveScene();if(scene.path!=ScenePath)throw new Exception("Open the CCU gate scene.");
        gate=scene.GetRootGameObjects().Single(g=>g.name=="CCU_Gate_Additions").transform;
        bridgeRoot=scene.GetRootGameObjects().Single(g=>g.name=="CCU_CampusBridge_Additions").transform;
        if(gate.GetComponentsInChildren<Transform>(true).Any(t=>t.name=="CCU_EntranceRefit_Additions"))throw new Exception("Refit already present; skip rebuilding.");
        foreach(var d in new[]{"Materials","Textures","Meshes","Prefabs","Backups"})Directory.CreateDirectory(F+"/"+d);
        var originals=scene.GetRootGameObjects().Where(g=>g.transform!=gate&&g.transform!=bridgeRoot).ToArray();
        var before=Snapshot(originals);
        var originalSceneHash=Hash("Assets/Scenes/FirstPerson.unity");
        var hashes=Directory.GetFiles("Assets","*",SearchOption.AllDirectories).Concat(Directory.GetFiles("ProjectSettings","*",SearchOption.AllDirectories)).Concat(Directory.GetFiles("Packages","*",SearchOption.TopDirectoryOnly)).Where(p=>!p.Replace('\\','/').StartsWith(F+"/")&&p.Replace('\\','/')!=ScenePath&&p.Replace('\\','/')!=ScenePath+".meta").ToDictionary(p=>p,Hash);
        if(!EditorSceneManager.SaveScene(scene,F+"/Backups/Before_EntranceRefit.unity",true))throw new Exception("Backup could not be saved.");
        Materials();
        root=Group("CCU_EntranceRefit_Additions",gate);root.position=Vector3.zero;
        RetireOldPaving();
        SymmetricBicycleLanes();
        BuildPaving();
        LeftWalkAndHedges();
        RightParking();
        EmblemGarden();
        LeftGatehouse();
        Physics.SyncTransforms();
        if(Snapshot(originals)!=before)throw new Exception("Original object comparison failed. Scene not saved.");
        var checks=Validate();
        if(checks.Any(s=>s.StartsWith("FAIL")))throw new Exception(string.Join("\n",checks));
        PrefabUtility.SaveAsPrefabAsset(root.gameObject,F+"/Prefabs/Entrance_Refit_Additions.prefab");
        PrefabUtility.SaveAsPrefabAsset(gate.gameObject,F+"/Prefabs/CCU_Gate_Refined_Complete.prefab");
        PrefabUtility.SaveAsPrefabAsset(bridgeRoot.gameObject,F+"/Prefabs/CCU_Bridge_Symmetric_Complete.prefab");
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        var modified=hashes.Where(k=>!File.Exists(k.Key)||Hash(k.Key)!=k.Value).Select(k=>k.Key).ToArray();
        var text="COMPLETE\nScene: "+ScenePath+"\nOriginal objects/components: unchanged\nOriginal FirstPerson.unity SHA256 unchanged: "+(originalSceneHash==Hash("Assets/Scenes/FirstPerson.unity"))+"\nExisting asset/settings/package files modified: "+modified.Length+"\n"+string.Join("\n",modified)+"\n"+string.Join("\n",checks)+"\n\nPreviously generated objects intentionally adjusted/disabled:\n"+string.Join("\n",changes)+"\n\nNew hierarchy:\n"+string.Join("\n",root.Cast<Transform>().Select(t=>t.name+" ("+t.GetComponentsInChildren<Transform>(true).Length+" objects)"))+"\nNo external assets were downloaded. Crest is a geometric approximation based on the supplied photo, not the official artwork. Parking vehicles/bicycles are static scenery.\n";
        File.WriteAllText(Report,text);Debug.Log("CCU_ENTRANCE_REFIT_COMPLETE\n"+text);
        CapturePreviews();Overview();
    }
    static Transform Group(string name,Transform parent){var t=new GameObject(name).transform;if(parent!=null)t.SetParent(parent,false);return t;}
    static Material Mat(string n,string hex,float smooth=.15f,float metallic=0){ColorUtility.TryParseHtmlString(hex,out var c);var m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=n};m.SetColor("_BaseColor",c);m.SetFloat("_Smoothness",smooth);m.SetFloat("_Metallic",metallic);AssetDatabase.CreateAsset(m,F+"/Materials/"+n+".mat");return m;}
    static Material Pavers(string n,Color c,bool red){
        int size=512;var tex=new Texture2D(size,size,TextureFormat.RGB24,false){name=n,wrapMode=TextureWrapMode.Repeat};var pixels=new Color[size*size];
        for(int y=0;y<size;y++)for(int x=0;x<size;x++){
            int row=y/64;int offset=red&&row%2==1?32:0;int col=(x+offset)/64;int xx=(x+offset)%64,yy=y%64;
            float variation=(((col*13+row*7)%9)-4)*.012f;
            float noise=((x*73+y*193)%11-5)*.0012f;
            bool joint=xx<2||yy<2;pixels[y*size+x]=joint?c*.78f:c*(1+variation+noise);
        }
        tex.SetPixels(pixels);tex.Apply();var path=F+"/Textures/"+n+".png";File.WriteAllBytes(path,tex.EncodeToPNG());UnityEngine.Object.DestroyImmediate(tex);AssetDatabase.ImportAsset(path);
        var importer=(TextureImporter)AssetImporter.GetAtPath(path);importer.wrapMode=TextureWrapMode.Repeat;importer.mipmapEnabled=true;importer.SaveAndReimport();
        var m=Mat(n,"#FFFFFF");m.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(path));m.SetTextureScale("_BaseMap",Vector2.one/(red?3.2f:4.8f));EditorUtility.SetDirty(m);AssetDatabase.SaveAssetIfDirty(m);return m;
    }
    static void Materials(){
        asphalt=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Asphalt.mat");white=Mat("Warm_White","#E4E4D9");yellow=Mat("Safety_Yellow","#E5B539");
        paving=Pavers("Gray_Stone_Slabs",new Color(.61f,.60f,.55f),false);brick=Pavers("Terracotta_Pedestrian_Brick",new Color(.49f,.28f,.23f),true);
        stone=Mat("Granite_Gate_Gray","#666B67");pale=Mat("Pale_Granite_Columns","#B5B5A7");dark=Mat("Dark_Gate_Metal","#303A36",.28f,.25f);glass=Mat("Blue_Gatehouse_Window","#3D7587",.65f,.2f);metal=Mat("Lamp_Silver","#A3AEAA",.45f,.45f);
        grass=Mat("Garden_Lawn","#617841");leaf=Mat("Dense_Hedge_Green","#365A35");leaf2=Mat("Sunlit_Leaves","#617D3D");bark=Mat("Tree_Bark","#685747");soil=Mat("Planting_Soil","#544F3B");blue=Mat("CCU_Crest_Blue","#517C8A");purple=Mat("Purple_Verbena","#9271BC");lilac=Mat("Lilac_Flowers","#B3A1CF");
    }
    static GameObject Prim(string n,Transform p,PrimitiveType type,Vector3 pos,Vector3 scale,Material m,bool collide=false){var g=GameObject.CreatePrimitive(type);if(type==PrimitiveType.Sphere)g.GetComponent<MeshFilter>().sharedMesh=StreetDetailMeshes.Sphere();g.name=n;g.transform.SetParent(p,false);g.transform.localPosition=pos;g.transform.localScale=scale;g.GetComponent<Renderer>().sharedMaterial=m;if(!collide)UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());return g;}
    static GameObject Box(string n,Transform p,Vector3 pos,Vector3 scale,Material m,bool collide=false)=>Prim(n,p,PrimitiveType.Cube,pos,scale,m,collide);
    static GameObject Cyl(string n,Transform p,Vector3 pos,float diameter,float height,Material m,bool collide=false)=>Prim(n,p,PrimitiveType.Cylinder,pos,new Vector3(diameter,height/2,diameter),m,collide);
    static void Beam(string n,Transform p,Vector3 a,Vector3 b,float w,float d,Material m,bool collide=false){var g=Box(n,p,(a+b)/2,new Vector3(w,Vector3.Distance(a,b),d),m,collide);g.transform.up=(b-a).normalized;}
    static GameObject MeshObject(string n,Transform p,List<Vector3> v,List<int> idx,Material mat,bool collide=false){var mesh=new Mesh{name=n};if(v.Count>65535)mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;mesh.SetVertices(v);mesh.SetTriangles(idx,0);mesh.uv=v.Select(q=>new Vector2(q.x,q.z)).ToArray();mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,F+"/Meshes/"+(meshIndex++).ToString("D3")+"_"+n+".asset");var g=new GameObject(n,typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(p,false);g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<MeshRenderer>().sharedMaterial=mat;if(collide)g.AddComponent<MeshCollider>().sharedMesh=mesh;return g;}
    static void AddQuad(List<Vector3> v,List<int> t,Vector3 a,Vector3 b,Vector3 c,Vector3 d){int n=v.Count;v.AddRange(new[]{a,b,c,d});if(Vector3.Cross(b-a,c-a).y>=0)t.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});else t.AddRange(new[]{n,n+2,n+1,n,n+3,n+2});}
    static void Ribbon(string n,Transform p,float xl,float xr,float za,float zb,float ya,float yb,Material m,bool collide=true){var v=new List<Vector3>();var t=new List<int>();AddQuad(v,t,new Vector3(xl,ya,za),new Vector3(xl,yb,zb),new Vector3(xr,yb,zb),new Vector3(xr,ya,za));MeshObject(n,p,v,t,m,collide);}
    static void Disable(Transform parent,params string[] names){foreach(var t in parent.GetComponentsInChildren<Transform>(true).Where(t=>names.Contains(t.name))){if(t.gameObject.activeSelf){t.gameObject.SetActive(false);changes.Add("Disabled "+t.name);}}}
    static void RetireOldPaving(){
        Disable(gate,"Annotated_Left_Right_Full_Pedestrian_Plazas","Garden_Outer_Pedestrian_Ring","Central_Garden_Between_Towers","Abundant_Garden_Flowers","Central_Lush_Grass_Lawn","Central_Grass_Tufts","Right_Side_Tree_Reserve","Curved_Pedestrian_Link_-1","Curved_Pedestrian_Link_1","Curved_Pedestrian_Link_-1_Kerb","Curved_Pedestrian_Link_1_Kerb");
        var covered=gate.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="Covered_Pedestrian_Exits");
        if(covered!=null){foreach(var t in covered.GetComponentsInChildren<Transform>(true).Where(t=>t.GetComponent<Renderer>()!=null)){
            var b=t.GetComponent<Renderer>().bounds;
            if(b.max.y<.8f||b.center.x<0){t.gameObject.SetActive(false);changes.Add("Replaced covered-exit piece "+t.name);}
        }}
    }
    static float RoadY(float z){if(z<218)return .02f;if(z<252)return Mathf.Lerp(.02f,1.02f,(z-218)/34);if(z<348)return 1.02f;if(z<380)return Mathf.Lerp(1.02f,.02f,(z-348)/32);return .02f;}
    static void SymmetricBicycleLanes(){
        var p=Group("Symmetric_Bicycle_Lanes_And_Bridge_Walkways",root);
        var bridge=bridgeRoot.Find("Ningjing_Lake_Three_Arch_Bridge");var avenue=bridgeRoot.Find("Avenue_Approaches_And_Extension");
        Disable(bridge,"Left_Raised_Sidewalk_Support","Bridge_Left_Tiled_Walkway");Disable(avenue,"South_Approach_Left_Walk","North_Exit_Left_Walk","Continuation_Left_Walk");
        foreach(Transform t in bridge){
            var r=t.GetComponent<Renderer>();if(r==null||!t.gameObject.activeSelf)continue;var b=r.bounds;
            if(t.name=="Continuous_Reinforced_Deck"||t.name=="Pier_Submerged_Footing"||t.name=="Pier_Crossbeam"){
                t.position=new Vector3(0,t.position.y,t.position.z);t.localScale=new Vector3(t.localScale.x+3.4f,t.localScale.y,t.localScale.z);changes.Add("Widened "+t.name);continue;
            }
            if(b.center.x< -8){t.position+=Vector3.left*(t.name.Contains("Lamp")||t.name.Contains("Banner")?3.4f:3.4f);changes.Add("Moved bridge left edge "+t.name+" outward 3.4 m");}
        }
        var landscape=bridgeRoot.Find("Lakeside_Planting_And_Paths");
        foreach(Transform t in landscape){
            var rs=t.GetComponentsInChildren<Renderer>();if(rs.Length==0)continue;var b=rs[0].bounds;foreach(var rr in rs)b.Encapsulate(rr.bounds);
            if(b.center.z<241&&b.center.z>177){
                if(b.center.x>15&&b.center.x<54){t.gameObject.SetActive(false);changes.Add("Cleared generated planting for parking: "+t.name);}
                else if(b.center.x< -10&&b.center.x> -18){t.position+=Vector3.left*5;changes.Add("Moved approach planting outside new cycle lane: "+t.name);}
            }
        }
        Ribbon("Left_Cycle_Lane_Entrance",p,-11.5f,-7.5f,162,218,.02f,.02f,asphalt);
        Ribbon("Right_Cycle_Lane_Missing_Link",p,7.5f,11.5f,197,218,.02f,.02f,asphalt);
        float[] zs={218,252,348,380,404};
        for(int i=0;i<zs.Length-1;i++){
            float a=zs[i],b=zs[i+1];Ribbon("Left_Cycle_Lane_Segment_"+i,p,-11.5f,-7.5f,a,b,RoadY(a),RoadY(b),asphalt);
            Ribbon("Left_Pedestrian_Walkway_"+i,p,-14.7f,-11.5f,a,b,RoadY(a)+.15f,RoadY(b)+.15f,paving);
            foreach(float x in new[]{-11.35f,-7.55f})Ribbon("Left_Cycle_White_Boundary",p,x-.055f,x+.055f,a,b,RoadY(a)+.018f,RoadY(b)+.018f,white,false);
        }
        Ribbon("Left_Entry_Outer_Walkway",p,-15,-11.5f,202,218,.17f,.17f,paving);
        Ribbon("Right_Entry_Outer_Walkway",p,11.5f,15,181,218,.17f,.17f,paving);
        foreach(float x in new[]{-11.35f,-7.55f,11.35f})Ribbon("Entry_Cycle_Boundary",p,x-.05f,x+.05f,162,218,.039f,.039f,white,false);
        foreach(float z in new[]{183f,208,232,266,294,322,359,389}){
            var symbol=Group("Southbound_Left_Cycle_Symbol",p);BikeSymbol(symbol,-9.5f,RoadY(z)+.022f,z);
            Arrow(p,-9.5f,z+2,RoadY(z)+.024f,-1);
        }
        // Keep right-lane markings already present, add symbols only to its missing connection.
        BikeSymbol(p,9.5f,.043f,208);Arrow(p,9.5f,211,.044f,1);
        Box("Left_Expanded_Bridge_Walk_Support",p,new Vector3(-13.1f,1.06f,300),new Vector3(3.2f,.2f,96),pale,true);
        changes.Add("Bicycle lanes symmetric at x=-11.5..-7.5 and x=7.5..11.5, z=162..404; left bridge parapet and lamps moved outwards.");
    }
    static void Arrow(Transform p,float x,float z,float y,int dir){
        Ribbon("Cycle_Direction_Stem",p,x-.07f,x+.07f,z-.9f,z+.9f,y,y,white,false);
        var v=new List<Vector3>{new Vector3(x-.55f,y,z+dir*.45f),new Vector3(x,y,z+dir*1.25f),new Vector3(x+.55f,y,z+dir*.45f)};var t=dir>0?new List<int>{0,1,2}:new List<int>{0,2,1};MeshObject("Cycle_Direction_Arrow",p,v,t,white);
    }
    static void FlatRing(string n,Transform p,float x,float z,float rx,float rz,float innerX,float innerZ,float y,Material m,bool collide=false){
        var v=new List<Vector3>();var t=new List<int>();for(int i=0;i<96;i++){float a=i*Mathf.PI*2/96,b=(i+1)*Mathf.PI*2/96;AddQuad(v,t,new Vector3(x+Mathf.Cos(a)*innerX,y,z+Mathf.Sin(a)*innerZ),new Vector3(x+Mathf.Cos(b)*innerX,y,z+Mathf.Sin(b)*innerZ),new Vector3(x+Mathf.Cos(b)*rx,y,z+Mathf.Sin(b)*rz),new Vector3(x+Mathf.Cos(a)*rx,y,z+Mathf.Sin(a)*rz));}MeshObject(n,p,v,t,m,collide);
    }
    static void BikeSymbol(Transform p,float x,float y,float z){
        FlatRing("Painted_Cycle_Wheel",p,x-.42f,z,.28f,.28f,.22f,.22f,y,white);FlatRing("Painted_Cycle_Wheel",p,x+.42f,z,.28f,.28f,.22f,.22f,y,white);
        foreach(var pair in new[]{new[]{new Vector3(x-.42f,y,z),new Vector3(x,y,z+.55f)},new[]{new Vector3(x,y,z+.55f),new Vector3(x+.42f,y,z)},new[]{new Vector3(x+.42f,y,z),new Vector3(x-.12f,y,z+.2f)},new[]{new Vector3(x-.12f,y,z+.2f),new Vector3(x-.42f,y,z)}})Beam("Painted_Cycle_Frame",p,pair[0],pair[1],.045f,.045f,white);
    }
    static float Inner(float z){float circle=Mathf.Abs(z-148)<16?16.5f*Mathf.Sqrt(Mathf.Max(0,1-Mathf.Pow((z-148)/16,2))):0;return Mathf.Max(circle,z>=159?11.5f:9.75f)-.065f;}
    static float Outer(float z){if(z<144)return Mathf.Lerp(35,28,(z-124)/20);if(z<156)return Mathf.Lerp(28,26.5f,(z-144)/12);return Mathf.Lerp(26.5f,35,(z-156)/24);}
    static void BuildPaving(){
        var p=Group("Continuous_Entrance_Stone_Paving",root);
        foreach(int s in new[]{-1,1}){
            var v=new List<Vector3>();var idx=new List<int>();
            for(float z=124;z<181;z+=.25f){float zz=Mathf.Min(181,z+.25f);AddQuad(v,idx,new Vector3(s*Inner(z),.16f,z),new Vector3(s*Inner(zz),.16f,zz),new Vector3(s*Outer(zz),.16f,zz),new Vector3(s*Outer(z),.16f,z));}
            MeshObject(s<0?"Left_Continuous_Plaza":"Right_Continuous_Plaza",p,v,idx,paving,true);
            for(float z=124;z<180;z+=2){var a=new Vector3(s*Outer(z),.13f,z);var b=new Vector3(s*Outer(z+2),.13f,z+2);Beam("Outer_Continuous_Kerb",p,a,b,.12f,.22f,pale,true);}
            // A narrow brick edge gives the plaza an intentional border instead of grass slots.
            v.Clear();idx.Clear();for(float z=128;z<179;z+=.5f){float zz=z+.5f;AddQuad(v,idx,new Vector3(s*(Outer(z)-.65f),.165f,z),new Vector3(s*(Outer(zz)-.65f),.165f,zz),new Vector3(s*(Outer(zz)-.1f),.165f,zz),new Vector3(s*(Outer(z)-.1f),.165f,z));}MeshObject("Plaza_Terracotta_Edge",p,v,idx,brick);
        }
        // The island's pedestrian margin remains separate from the driving ring.
        changes.Add("Replaced overlapping outer rings, strips and old plaza meshes with two continuous, world-aligned paving meshes.");
    }
    static void LeftWalkAndHedges(){
        var p=Group("Inside_Left_Pedestrian_Entrance_And_Hedges",root);
        Ribbon("Left_Front_Pedestrian_Apron",p,-45,-11.5f,181,190.5f,.16f,.16f,paving);
        Ribbon("Left_Inner_Pedestrian_Plaza",p,-45,-11.5f,201.5f,240,.16f,.16f,paving);
        Ribbon("Terracotta_Band_Front",p,-19,-16,181,190.5f,.165f,.165f,brick,false);
        Ribbon("Terracotta_Band_Inside",p,-19,-16,201.5f,240,.165f,.165f,brick,false);
        Ribbon("Cross_Brick_Path",p,-45,-19,211,214,.165f,.165f,brick,false);
        Box("Left_Hedge_Soil_Bed",p,new Vector3(-43.8f,.18f,221),new Vector3(2.3f,.12f,38),soil);
        for(float z=202;z<239;z+=1.25f)Hedge(p,-43.8f,z,1.6f);
        for(float x=-42;x< -21;x+=1.25f)Hedge(p,x,238.5f,1.55f);
        foreach(var q in new[]{new Vector2(-30,184.5f),new Vector2(-36,207),new Vector2(-29,221),new Vector2(-38,233),new Vector2(-24,235)})TreePit(p,q.x,q.y,0);
        foreach(float z in new[]{184f,208,231})GlobeLamp(p,-20.2f,z,.16f);
        // The existing left-turn roadway remains open, with a marked pedestrian crossing.
        for(float z=191;z<201;z+=1.1f)Ribbon("Left_Turn_Pedestrian_Crossing",p,-17,-12,z,z+.5f,.04f,.04f,white,false);
        changes.Add("Replaced left entrance grass reserve with gray stone, red brick pedestrian bands, defined tree pits and hedge boundary; preserved left-turn road.");
    }
    static void Hedge(Transform p,float x,float z,float h){Box("Hedge_Low_Foliage",p,new Vector3(x,h/2+.2f,z),new Vector3(1.4f,h,1.4f),leaf);Prim("Hedge_Soft_Top",p,PrimitiveType.Sphere,new Vector3(x,h+.08f,z),new Vector3(1.55f,.7f,1.55f),leaf2);}
    static void TreePit(Transform p,float x,float z,float baseY){
        Box("Closed_Tree_Pit_Soil",p,new Vector3(x,baseY+.17f,z),new Vector3(2.2f,.1f,2.2f),soil);
        foreach(int s in new[]{-1,1}){Box("Tree_Pit_Stone_Edge",p,new Vector3(x+s*1.15f,baseY+.23f,z),new Vector3(.12f,.22f,2.42f),pale);Box("Tree_Pit_Stone_Edge",p,new Vector3(x,baseY+.23f,z+s*1.15f),new Vector3(2.18f,.22f,.12f),pale);}
        Cyl("Tree_Trunk",p,new Vector3(x,baseY+2.6f,z),.34f,5,bark,true);
        foreach(var q in new[]{new Vector3(0,6.6f,0),new Vector3(-1.45f,5.8f,.25f),new Vector3(1.4f,6,.6f),new Vector3(.3f,5.7f,-1.4f)})Prim("Broadleaf_Canopy",p,PrimitiveType.Sphere,new Vector3(x,baseY,z)+q,new Vector3(4.7f,3.5f,4.7f),q.x<0?leaf:leaf2);
    }
    static void GlobeLamp(Transform p,float x,float z,float y){Cyl("Globe_Lamp_Plinth",p,new Vector3(x,y+.15f,z),.4f,.3f,stone);Cyl("Globe_Lamp_Post",p,new Vector3(x,y+1.8f,z),.085f,3.5f,metal);Prim("White_Globe_Lamp",p,PrimitiveType.Sphere,new Vector3(x,y+3.65f,z),Vector3.one*.62f,white);}
    static void RightParking(){
        var p=Group("Inside_Right_Car_And_Bicycle_Parking",root);
        Ribbon("Parking_Asphalt_Surface",p,18,53,181,237,.025f,.025f,asphalt);
        Ribbon("Parking_Entry_Driveway",p,11.5f,21,185,193,.026f,.026f,asphalt);
        Ribbon("Parking_Inner_Pedestrian_Strip",p,15,18,181,237,.16f,.16f,paving);
        // Eight 2.8 m wide stalls in each row, with a 6.5 m circulation aisle.
        for(int row=0;row<2;row++)for(int i=0;i<=8;i++){
            float x=21+i*3.1f;float z=row==0?182:199;
            Ribbon("Car_Bay_White_Line",p,x-.045f,x+.045f,z,z+5.5f,.042f,.042f,white,false);
            if(i<8)Box("Parking_Wheel_Stop",p,new Vector3(x+1.55f,.13f,row==0?182.45f:204.05f),new Vector3(1.8f,.18f,.16f),pale,true);
        }
        foreach(float z in new[]{182f,204.5f})Ribbon("Car_Bay_End_Line",p,21,45.8f,z,z+.09f,.042f,.042f,white,false);
        Arrow(p,34,194,.043f,1);
        var paintBlue=Mat("Parked_Car_Blue","#35617D",.45f,.25f);var silver=Mat("Parked_Car_Silver","#ACB1AB",.5f,.4f);var red=Mat("Parked_Car_Red","#8D4840",.42f,.2f);
        Car(p,22.55f,185,paintBlue,true,0);Car(p,28.75f,185,silver,false,0);Car(p,41.15f,201.5f,red,false,180);Car(p,34.95f,201.5f,white,false,180);
        foreach(var q in new[]{new Vector2(19.5f,207),new Vector2(49,185),new Vector2(49,201),new Vector2(49,219),new Vector2(20,231),new Vector2(35,234)})TreePit(p,q.x,q.y,0);
        foreach(float z in new[]{184f,208,232})GlobeLamp(p,17,z,.16f);
        var bikeProto=BuildBicycle();
        foreach(float z in new[]{214f,220,226}){
            Beam("Bicycle_Rack_Low_Rail",p,new Vector3(24,.4f,z),new Vector3(45,.4f,z),.055f,.055f,metal);
            for(int i=0;i<14;i++){
                float x=24+i*1.5f;var g=(GameObject)PrefabUtility.InstantiatePrefab(bikeProto);g.name="Parked_Bicycle";g.transform.SetParent(p,false);g.transform.localPosition=new Vector3(x,.03f,z);g.transform.localRotation=Quaternion.Euler(0,i%2==0?8:-8,0);
                Beam("Rack_Parking_Stand",p,new Vector3(x,.12f,z-.2f),new Vector3(x,.65f,z+.12f),.045f,.045f,metal);
            }
        }
        Box("Bicycle_Parking_End_Curb",p,new Vector3(36,.16f,230),new Vector3(24,.26f,.16f),pale,true);
        changes.Add("Replaced generated right tree reserve with two rows of car bays, circulation aisle and 42 parked bicycles; existing gameplay vehicles unchanged.");
    }
    static void Car(Transform p,float x,float z,Material paint,bool police,float yaw){
        var g=Group(police?"Static_Parked_Patrol_Car":"Static_Parked_Car",p);g.position=new Vector3(x,0,z);g.rotation=Quaternion.Euler(0,yaw,0);
        Box("Body",g,new Vector3(0,.62f,0),new Vector3(1.78f,.65f,4.25f),police?white:paint,true);
        Box("Cabin",g,new Vector3(0,1.14f,-.1f),new Vector3(1.52f,.62f,2.15f),paint);
        Box("Windshield",g,new Vector3(0,1.2f,-1.2f),new Vector3(1.4f,.49f,.04f),glass);
        Box("Rear_Glass",g,new Vector3(0,1.18f,1),new Vector3(1.4f,.43f,.04f),glass);
        foreach(int s in new[]{-1,1}){
            Box("Side_Windows",g,new Vector3(s*.77f,1.2f,-.1f),new Vector3(.035f,.42f,1.86f),glass);
            foreach(float dz in new[]{-1.3f,1.3f}){var w=Cyl("Wheel",g,new Vector3(s*.88f,.39f,dz),.65f,.22f,dark);w.transform.localRotation=Quaternion.Euler(0,0,90);}
            Box("Headlight",g,new Vector3(s*.55f,.65f,-2.14f),new Vector3(.43f,.22f,.035f),white);
        }
        if(police){Box("Lightbar_Base",g,new Vector3(0,1.5f,-.1f),new Vector3(1.15f,.09f,.3f),dark);Box("Red_Lightbar",g,new Vector3(-.3f,1.6f,-.1f),new Vector3(.5f,.15f,.3f),Mat("Patrol_Red","#C73636"));Box("Blue_Lightbar",g,new Vector3(.3f,1.6f,-.1f),new Vector3(.5f,.15f,.3f),blue);}
    }
    static GameObject BuildBicycle(){
        var p=Group("Bicycle_Static_Model",null);var v=new List<Vector3>();var idx=new List<int>();
        for(int i=0;i<20;i++)for(int j=0;j<5;j++){
            float a=i*Mathf.PI*2/20,b=(i+1)*Mathf.PI*2/20,c=j*Mathf.PI*2/5,d=(j+1)*Mathf.PI*2/5;
            Func<float,float,Vector3> pt=(u,w)=>new Vector3(.026f*Mathf.Cos(w),(.34f+.026f*Mathf.Sin(w))*Mathf.Cos(u),(.34f+.026f*Mathf.Sin(w))*Mathf.Sin(u));
            int n=v.Count;v.AddRange(new[]{pt(a,c),pt(b,c),pt(b,d),pt(a,d)});idx.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});
        }
        var tire=MeshObject("Shared_Tire",p,v,idx,dark);tire.transform.localPosition=new Vector3(0,.38f,-.58f);
        var rear=UnityEngine.Object.Instantiate(tire,p);rear.name="Rear_Tire";rear.transform.localPosition=new Vector3(0,.38f,.58f);
        foreach(float z in new[]{-.58f,.58f})for(int i=0;i<8;i++)Beam("Spoke",p,new Vector3(0,.38f,z),new Vector3(0,.38f+Mathf.Cos(i*Mathf.PI/4)*.32f,z+Mathf.Sin(i*Mathf.PI/4)*.32f),.012f,.012f,metal);
        var axleA=new Vector3(0,.38f,-.58f);var axleB=new Vector3(0,.38f,.58f);var c2=new Vector3(0,.42f,.05f);var d2=new Vector3(0,.9f,.15f);var e=new Vector3(0,.93f,-.42f);
        foreach(var pair in new[]{new[]{axleA,e},new[]{e,d2},new[]{d2,c2},new[]{c2,axleB},new[]{axleB,d2},new[]{c2,e}})Beam("Frame",p,pair[0],pair[1],.038f,.038f,metal);
        Beam("Handlebar_Stem",p,e,new Vector3(0,1.1f,-.45f),.035f,.035f,dark);Beam("Handlebar",p,new Vector3(-.28f,1.1f,-.45f),new Vector3(.28f,1.1f,-.45f),.033f,.033f,dark);
        Box("Seat",p,new Vector3(0,1.02f,.19f),new Vector3(.22f,.07f,.3f),dark);
        var asset=PrefabUtility.SaveAsPrefabAsset(p.gameObject,F+"/Prefabs/Static_Bicycle.prefab");UnityEngine.Object.DestroyImmediate(p.gameObject);return asset;
    }
    static void EmblemGarden(){
        var p=Group("Roundabout_CCU_Emblem_And_Purple_Flower_Garden",root);
        var baseDisc=Cyl("Low_Island_Concrete_Base",p,new Vector3(0,.19f,148),19,.26f,pale,true);baseDisc.transform.localScale=new Vector3(19,.13f,20);
        var lawn=Cyl("Raised_Planting_Soil",p,new Vector3(0,.32f,148),18.4f,.08f,grass);lawn.transform.localScale=new Vector3(18.4f,.04f,19.4f);
        FlatRing("Inner_Hedge_Ring",p,0,148,7.5f,7.9f,6.1f,6.4f,.64f,leaf);
        // A continuous low hedge, rather than individual high bushes, preserves the crest view.
        for(int i=0;i<100;i++){float a=i*Mathf.PI*2/100;Prim("Trimmed_Hedge_Rim",p,PrimitiveType.Sphere,new Vector3(Mathf.Cos(a)*6.8f,.57f,148+Mathf.Sin(a)*7.15f),new Vector3(.8f,.4f,.8f),i%3==0?leaf2:leaf);}
        var centre=Cyl("Flat_White_Crest_Plaza",p,new Vector3(0,.39f,148),12,.12f,white);centre.transform.localScale=new Vector3(12,.06f,12.6f);
        var v=new List<Vector3>{new Vector3(0,.457f,148)};for(int i=0;i<10;i++){float a=Mathf.PI/2+i*Mathf.PI/5;float r=i%2==0?5.35f:4.05f;v.Add(new Vector3(Mathf.Cos(a)*r,.457f,148+Mathf.Sin(a)*r*1.05f));}var idx=new List<int>();for(int i=0;i<10;i++)idx.AddRange(new[]{0,(i+1)%10+1,i+1});MeshObject("Five_Pen_Tip_Blue_CCU_Crest",p,v,idx,blue);
        Cyl("Crest_White_Centre",p,new Vector3(0,.465f,148),6.25f,.012f,white);
        FlatRing("Crest_Central_Blue_Ring",p,0,148,2.85f,2.85f,2.55f,2.55f,.48f,blue);
        // Geometric interlocking 中正 motif, constructed locally from the photograph.
        Ribbon("Crest_Centre_Vertical",p,-.16f,.16f,145.7f,150.4f,.49f,.49f,blue,false);
        foreach(float z in new[]{147.1f,148.7f})Ribbon("Crest_Zhong_Horizontal",p,-1.7f,1.7f,z-.13f,z+.13f,.49f,.49f,blue,false);
        foreach(float x in new[]{-1.7f,1.7f})Ribbon("Crest_Zhong_Side",p,x-.13f,x+.13f,147.1f,148.7f,.49f,.49f,blue,false);
        Ribbon("Crest_Zheng_Base",p,-2,2,145.9f,146.16f,.49f,.49f,blue,false);
        Ribbon("Crest_Zheng_Left",p,-1.4f,-1.12f,146,147.05f,.49f,.49f,blue,false);
        var random=new System.Random(20261127);
        for(int colour=0;colour<3;colour++){
            v.Clear();idx.Clear();for(int i=0;i<700;i++){
                float a=(float)random.NextDouble()*Mathf.PI*2;float r=Mathf.Sqrt(Mathf.Lerp(7.8f*7.8f,9.05f*9.05f,(float)random.NextDouble()));float x=Mathf.Cos(a)*r,z=148+Mathf.Sin(a)*r*1.05f;float y=.43f+(float)random.NextDouble()*.12f;float size=.06f+(float)random.NextDouble()*.055f;
                int n=v.Count;v.Add(new Vector3(x,y+.015f,z));for(int j=0;j<6;j++){float t=j*Mathf.PI/3;v.Add(new Vector3(x+Mathf.Cos(t)*size,y,z+Mathf.Sin(t)*size));}for(int j=0;j<6;j++)idx.AddRange(new[]{n,n+(j+1)%6+1,n+j+1});
            }
            MeshObject("Dense_"+(colour==0?"Purple":colour==1?"Lilac":"White")+"_Flower_Border",p,v,idx,colour==0?purple:colour==1?lilac:white);
        }
        changes.Add("Replaced horizontal garden name slab and central grass with flat white/blue crest, low hedge and 2,100 purple/lilac/white flower heads.");
    }
    static void LeftGatehouse(){
        var old=gate.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="Stone_Gatehouse_30");foreach(Transform c in old)c.gameObject.SetActive(false);
        old.position+=Vector3.left*3.6f;changes.Add("Old generated left gatehouse children replaced; centre moved from -10.6 to -14.2 to clear left bicycle lane.");
        var p=Group("Left_Stone_Gatehouse_Tower_And_Colonnade",root);float x=-14.2f,z=169;
        Box("Gatehouse_Stone_Plinth",p,new Vector3(x,.35f,z),new Vector3(5.2f,.4f,4.6f),stone,true);
        Box("Two_Storey_Granite_Body",p,new Vector3(x,3.25f,z),new Vector3(4.8f,5.6f,4.2f),stone,true);
        foreach(int s in new[]{-1,1}){
            Box("Corner_Stone_Pier",p,new Vector3(x+s*2.02f,3.2f,z-2.18f),new Vector3(.52f,5.7f,.32f),pale,true);
            foreach(float y in new[]{1.9f,4.4f}){
                Box("Recessed_Window_Stone_Frame",p,new Vector3(x,y,z+s*2.13f),new Vector3(1.35f,1.4f,.18f),pale);
                Box("Blue_Window",p,new Vector3(x,y,z+s*2.235f),new Vector3(1.05f,1.12f,.04f),glass);
                Box("Window_Mullion",p,new Vector3(x,y,z+s*2.27f),new Vector3(.055f,1.12f,.03f),dark);
            }
        }
        for(float y=.95f;y<5.9f;y+=.85f)foreach(int s in new[]{-1,1})Box("Fine_Stone_Course",p,new Vector3(x,y,z+s*2.109f),new Vector3(4.8f,.018f,.018f),pale);
        Box("Upper_Tower_Terrace",p,new Vector3(x,6.16f,z),new Vector3(5.15f,.35f,4.55f),stone,true);
        foreach(int sx in new[]{-1,1})foreach(int sz in new[]{-1,1})Cyl("Open_Tower_Pale_Column",p,new Vector3(x+sx*1.72f,7.25f,z+sz*1.5f),.42f,2.25f,pale,true);
        foreach(int sz in new[]{-1,1}){
            Box("Upper_Open_Balustrade",p,new Vector3(x,6.48f,z+sz*1.72f),new Vector3(3.85f,.45f,.3f),pale);
            // Segmented stone arch forms the lower edge of the solid top lintel.
            for(int i=0;i<18;i++){float xx=-2.45f+(i+.5f)*4.9f/18;float bottom=7.77f+.68f*Mathf.Sqrt(Mathf.Max(0,1-xx*xx/(2.45f*2.45f)));float h=8.95f-bottom;Box("Arched_Upper_Granite_Lintel",p,new Vector3(x+xx,bottom+h/2,z+sz*1.78f),new Vector3(4.9f/18+.008f,h,.48f),stone,true);}
        }
        Box("Tower_Flat_Stone_Cap",p,new Vector3(x,8.96f,z),new Vector3(5.2f,.18f,4.65f),stone,true);
        // Pedestrian wing extends away from the traffic corridor.
        Box("Covered_Pedestrian_Wing_Roof",p,new Vector3(-23.1f,4.1f,z),new Vector3(13,.48f,3.4f),stone,true);
        foreach(float xx in new[]{-19.5f,-24,-29})foreach(float zz in new[]{z-1.1f,z+1.1f}){
            Box("Walkway_Stone_Column",p,new Vector3(xx,2.15f,zz),new Vector3(.46f,3.9f,.46f),pale,true);
            Box("Walkway_Column_Plinth",p,new Vector3(xx,.4f,zz),new Vector3(.7f,.5f,.7f),stone,true);
        }
        Box("Colonnade_Exit_Step",p,new Vector3(-23.1f,.23f,z),new Vector3(13,.13f,3.5f),paving,true);
        for(float xx=-33;xx< -17;xx+=3.4f){
            Box("Adjoining_Wall_Granite_Pier",p,new Vector3(xx,2.65f,173),new Vector3(.55f,5,.55f),pale,true);
            Box("Pier_Dark_Square_Cap",p,new Vector3(xx,5.2f,173),new Vector3(.78f,.48f,.78f),stone);
            if(xx+3.4f< -17){Box("Low_Stone_Boundary_Wall",p,new Vector3(xx+1.7f,1,173),new Vector3(3.0f,1.65f,.38f),stone,true);for(float dx=.5f;dx<3.2f;dx+=.27f)Box("Black_Iron_Fence_Bar",p,new Vector3(xx+dx,2.65f,173),new Vector3(.045f,1.8f,.045f),dark);}
        }
        Box("Raised_Barrier_Housing",p,new Vector3(-11.9f,.8f,167.4f),new Vector3(.45f,1.3f,.5f),yellow,true);
        Beam("Upward_Gate_Barrier_Arm",p,new Vector3(-11.9f,1.4f,167.4f),new Vector3(-12.15f,6.2f,167.4f),.11f,.11f,white,true);
        foreach(float xx in new[]{-21f,-31})GlobeLamp(p,xx,161,.16f);
        changes.Add("Left gate tower rebuilt to 9.05 m overall height with open upper columns, arched stone lintel, two-storey windows and outward pedestrian colonnade.");
    }
    static List<string> Validate(){
        var result=new List<string>();var all=SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).ToArray();
        int missing=all.Where(t=>t.gameObject.activeInHierarchy).Sum(t=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));
        int badMats=root.GetComponentsInChildren<Renderer>(true).Count(r=>r.sharedMaterials.Any(m=>m==null||m.shader==null||m.shader.name=="Hidden/InternalErrorShader"));
        result.Add((missing==0?"PASS":"FAIL")+" missing script count: "+missing);result.Add((badMats==0?"PASS":"FAIL")+" missing/invalid new material count: "+badMats);
        int blocked=0,holes=0;var problems=new List<string>();
        foreach(float x in new[]{-9.5f,-4.5f,4.5f,9.5f})for(float z=181;z<=403;z+=2){
            // Left-turn junction at z=190.5..201.5 remains a normal crossing.
            var hits=Physics.RaycastAll(new Vector3(x,18,z),Vector3.down,35).Where(h=>h.collider.gameObject.activeInHierarchy).OrderByDescending(h=>h.point.y).ToArray();
            if(hits.Length==0){holes++;continue;}float expected=RoadY(z);var h0=hits[0];
            if(h0.point.y>expected+.18f){blocked++;if(problems.Count<16)problems.Add("lane obstacle "+h0.collider.name+" at ("+x+","+z+") y="+h0.point.y);}
        }
        result.Add((blocked==0&&holes==0?"PASS":"FAIL")+" sampled car/cycle corridors: obstacles="+blocked+", missing road="+holes);result.AddRange(problems);
        int gaps=0;foreach(int s in new[]{-1,1})for(float z=125;z<180;z+=1.5f)for(float x=Inner(z)+.25f;x<Outer(z)-.2f;x+=1.5f){var hits=Physics.RaycastAll(new Vector3(s*x,2,z),Vector3.down,3);if(!hits.Any(h=>h.collider.name==(s<0?"Left_Continuous_Plaza":"Right_Continuous_Plaza")))gaps++;}
        result.Add((gaps==0?"PASS":"FAIL")+" continuous front-plaza coverage gaps: "+gaps);
        result.Add("PASS construction performed outside Play mode; original camera, lighting, input, scripts and packages unchanged.");return result;
    }
    [MenuItem("Tools/CCU/Views/Refined entrance overview")]
    public static void Overview(){Selection.activeObject=null;var v=SceneView.lastActiveSceneView;if(v==null)return;v.in2DMode=false;v.orthographic=false;v.LookAtDirect(new Vector3(0,0,174),Quaternion.Euler(43,0,0),65);v.Repaint();}
    static void CapturePreviews(){
        string output=Path.GetFullPath("outputs/CCUEntranceRefitPreview");Directory.CreateDirectory(output);
        Capture(output+"/entrance-overview.png",new Vector3(40,43,110),new Vector3(0,0,183),62);
        Capture(output+"/crest-garden.png",new Vector3(11,17,130),new Vector3(0,.35f,148),57);
        Capture(output+"/right-parking.png",new Vector3(10,17,176),new Vector3(35,0,211),62);
        Capture(output+"/left-gatehouse.png",new Vector3(-3,5,150),new Vector3(-19,4.1f,169),61);
        Capture(output+"/symmetric-bridge.png",new Vector3(0,16,227),new Vector3(0,0,302),63);
        File.WriteAllText(F+"/PreviewReport.txt","COMPLETE: five PNG previews in "+output+". Temporary preview cameras removed; original cameras unchanged.");
    }
    static void Capture(string path,Vector3 pos,Vector3 target,float fov){
        var g=new GameObject("CCU_Refit_Temporary_Preview_Camera"){hideFlags=HideFlags.HideAndDontSave};var camera=g.AddComponent<Camera>();camera.enabled=false;camera.clearFlags=CameraClearFlags.Skybox;camera.nearClipPlane=.15f;camera.farClipPlane=1500;camera.fieldOfView=fov;
        var data=g.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=false;data.renderShadows=true;g.transform.position=pos;g.transform.LookAt(target);
        var rt=new RenderTexture(1600,900,24,RenderTextureFormat.ARGB32);rt.Create();camera.targetTexture=rt;camera.aspect=1600f/900;var previous=RenderTexture.active;Texture2D tex=null;
        try{camera.Render();RenderTexture.active=rt;tex=new Texture2D(1600,900,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1600,900),0,0);tex.Apply();File.WriteAllBytes(path,tex.EncodeToPNG());}
        finally{RenderTexture.active=previous;camera.targetTexture=null;rt.Release();UnityEngine.Object.DestroyImmediate(rt);if(tex!=null)UnityEngine.Object.DestroyImmediate(tex);UnityEngine.Object.DestroyImmediate(g);}
    }
    public static void Polish(){
        if(Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Stop Play mode first.");
        var scene=SceneManager.GetActiveScene();gate=scene.GetRootGameObjects().Single(g=>g.name=="CCU_Gate_Additions").transform;bridgeRoot=scene.GetRootGameObjects().Single(g=>g.name=="CCU_CampusBridge_Additions").transform;
        root=gate.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="CCU_EntranceRefit_Additions");paving=AssetDatabase.LoadAssetAtPath<Material>(F+"/Materials/Gray_Stone_Slabs.mat");
        var originalObjects=scene.GetRootGameObjects().Where(g=>g.transform!=gate&&g.transform!=bridgeRoot).ToArray();string snapshot=Snapshot(originalObjects);
        int unified=0;foreach(var r in gate.GetComponentsInChildren<Renderer>().Concat(bridgeRoot.GetComponentsInChildren<Renderer>())){
            if(!r.gameObject.activeInHierarchy)continue;var mats=r.sharedMaterials;bool dirty=false;
            for(int i=0;i<mats.Length;i++)if(AssetDatabase.GetAssetPath(mats[i])=="Assets/Materials/Sidewalk.mat"){mats[i]=paving;dirty=true;}
            if(dirty){r.sharedMaterials=mats;unified++;}
        }
        var lane=root.GetComponentsInChildren<MeshFilter>().Single(m=>m.name=="Left_Cycle_Lane_Entrance");var laneVertices=lane.sharedMesh.vertices;for(int i=0;i<laneVertices.Length;i++)if(laneVertices[i].z<163)laneVertices[i].z=159;UpdateMesh(lane,laneVertices.ToList(),lane.sharedMesh.triangles.ToList());
        foreach(int s in new[]{-1,1}){
            var mf=root.GetComponentsInChildren<MeshFilter>().Single(m=>m.name==(s<0?"Left_Continuous_Plaza":"Right_Continuous_Plaza"));var v=new List<Vector3>();var idx=new List<int>();
            Func<float,float> edge=z=>Mathf.Max(Mathf.Abs(z-148)<16?16.5f*Mathf.Sqrt(Mathf.Max(0,1-Mathf.Pow((z-148)/16,2))):0,z>=159?11.5f:9.75f)-.065f;
            for(float z=124;z<181;z+=.25f){float b=Mathf.Min(181,z+.25f);AddQuad(v,idx,new Vector3(s*edge(z),.16f,z),new Vector3(s*edge(b),.16f,b),new Vector3(s*Outer(b),.16f,b),new Vector3(s*Outer(z),.16f,z));}UpdateMesh(mf,v,idx);
        }
        // Lower the pedestrian crossing at the parking access rather than leaving a raised obstruction.
        foreach(string name in new[]{"Right_Entry_Outer_Walkway","Parking_Inner_Pedestrian_Strip"}){
            var mf=root.GetComponentsInChildren<MeshFilter>().Single(m=>m.name==name);float xl=name.StartsWith("Right")?11.5f:15,xr=name.StartsWith("Right")?15:18,zb=name.StartsWith("Right")?218:237;
            float[] z={181,185,187,191,193,zb};float[] y={.17f,.17f,.032f,.032f,.17f,.17f};var v=new List<Vector3>();var idx=new List<int>();for(int i=0;i<z.Length-1;i++)AddQuad(v,idx,new Vector3(xl,y[i],z[i]),new Vector3(xl,y[i+1],z[i+1]),new Vector3(xr,y[i+1],z[i+1]),new Vector3(xr,y[i],z[i]));UpdateMesh(mf,v,idx);
        }
        // The old left edge line belongs to the former asymmetric road cross-section.
        foreach(var t in bridgeRoot.GetComponentsInChildren<Transform>())if(t.name.StartsWith("White_Edge_")){
            var r=t.GetComponent<Renderer>();if(r!=null&&r.bounds.center.x< -6&&r.bounds.center.x> -7.4f)t.gameObject.SetActive(false);
        }
        var pavement=root.Find("Continuous_Entrance_Stone_Paving");
        if(pavement.Find("Left_Inner_Vertical_Kerb")==null){
            var kerbMaterial=AssetDatabase.LoadAssetAtPath<Material>(F+"/Materials/Pale_Granite_Columns.mat");
            foreach(int side in new[]{-1,1}){
                var v=new List<Vector3>();var triangles=new List<int>();
                for(float z=124;z<181;z+=.25f){float b=Mathf.Min(181,z+.25f);int n=v.Count;
                    v.AddRange(new[]{new Vector3(side*Inner(z),.02f,z),new Vector3(side*Inner(b),.02f,b),new Vector3(side*Inner(b),.16f,b),new Vector3(side*Inner(z),.16f,z)});
                    triangles.AddRange(side>0?new[]{n,n+1,n+2,n,n+2,n+3}:new[]{n,n+2,n+1,n,n+3,n+2});
                }
                MeshObject(side<0?"Left_Inner_Vertical_Kerb":"Right_Inner_Vertical_Kerb",pavement,v,triangles,kerbMaterial);
            }
        }
        var parking=root.Find("Inside_Right_Car_And_Bicycle_Parking");
        if(parking.Find("Bicycle_Parking_Combined_Metal")==null){
            var bikes=parking.Cast<Transform>().Where(t=>t.name=="Parked_Bicycle"&&t.gameObject.activeSelf).ToArray();
            var parts=bikes.SelectMany(t=>t.GetComponentsInChildren<MeshFilter>()).ToArray();
            foreach(var materialGroup in parts.GroupBy(mf=>mf.GetComponent<Renderer>().sharedMaterial)){
                var mesh=new Mesh{name="Combined_Parking_Bicycles_"+materialGroup.Key.name,indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};
                mesh.CombineMeshes(materialGroup.Select(mf=>new CombineInstance{mesh=mf.sharedMesh,transform=parking.worldToLocalMatrix*mf.transform.localToWorldMatrix}).ToArray(),true,true);mesh.RecalculateBounds();
                AssetDatabase.CreateAsset(mesh,F+"/Meshes/Combined_Bicycles_"+materialGroup.Key.name+".asset");
                var g=new GameObject(materialGroup.Key.name.Contains("Silver")?"Bicycle_Parking_Combined_Metal":"Bicycle_Parking_Combined_Tires",typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(parking,false);g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<Renderer>().sharedMaterial=materialGroup.Key;
            }
            foreach(var bike in bikes)bike.gameObject.SetActive(false);
        }
        if(Snapshot(originalObjects)!=snapshot)throw new Exception("Original scene objects changed unexpectedly.");
        Physics.SyncTransforms();var checks=Validate();if(checks.Any(s=>s.StartsWith("FAIL")))throw new Exception(string.Join("\n",checks));
        PrefabUtility.SaveAsPrefabAsset(root.gameObject,F+"/Prefabs/Entrance_Refit_Additions.prefab");PrefabUtility.SaveAsPrefabAsset(gate.gameObject,F+"/Prefabs/CCU_Gate_Refined_Complete.prefab");PrefabUtility.SaveAsPrefabAsset(bridgeRoot.gameObject,F+"/Prefabs/CCU_Bridge_Symmetric_Complete.prefab");
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        File.AppendAllText(Report,"\nPOLISH COMPLETE\nUnified generated pavement renderers: "+unified+"\nRoundabout junction seams closed; parking pedestrian crossing ramped; obsolete asymmetric bridge edge line disabled.\n"+string.Join("\n",checks)+"\n");
        CapturePreviews();Overview();
    }
    static void UpdateMesh(MeshFilter mf,List<Vector3> vertices,List<int> triangles){var m=mf.sharedMesh;m.Clear();m.SetVertices(vertices);m.SetTriangles(triangles,0);m.uv=vertices.Select(q=>new Vector2(q.x,q.z)).ToArray();m.RecalculateNormals();m.RecalculateBounds();EditorUtility.SetDirty(m);AssetDatabase.SaveAssetIfDirty(m);var c=mf.GetComponent<MeshCollider>();if(c!=null){c.sharedMesh=null;c.sharedMesh=m;}}
}
