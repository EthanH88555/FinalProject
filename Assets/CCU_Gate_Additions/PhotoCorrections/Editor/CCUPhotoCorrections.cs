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
public static class CCUPhotoCorrections
{
    const string F="Assets/CCU_Gate_Additions/PhotoCorrections";
    const string Previous="Assets/CCU_Gate_Additions/EntranceRefit";
    const string ScenePath="Assets/Scenes/FirstPerson_CCU_Gate.unity";
    const string Report=F+"/PhotoCorrectionsReport.txt";
    static Transform gate,bridge,refit,root;
    static Material paving,brick,stone,pale,dark,leaf,leaf2,bark,soil,asphalt,white,metal;
    static int meshIndex;
    static double next;
    static readonly List<string> edits=new List<string>();
    static CCUPhotoCorrections(){EditorApplication.update+=Check;}
    static void Check(){
        if(EditorApplication.timeSinceStartup<next)return;next=EditorApplication.timeSinceStartup+1;
        if(File.Exists(Report)){EditorApplication.update-=Check;return;}
        if(EditorApplication.isCompiling||EditorApplication.isUpdating||Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)return;
        if(SceneManager.GetActiveScene().path!=ScenePath)return;
        EditorApplication.update-=Check;
        try{Build();}catch(Exception ex){Directory.CreateDirectory(F);File.WriteAllText(Report,"FAILED\n"+ex);Debug.LogException(ex);}
    }
    static string Hash(string path){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(path))).Replace("-","");}
    static string Snapshot(GameObject[] gs)=>string.Join("\n",gs.SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).SelectMany(t=>new[]{EditorJsonUtility.ToJson(t.gameObject)}.Concat(t.GetComponents<Component>().Where(c=>c!=null).Select(c=>EditorJsonUtility.ToJson(c)))));
    static Transform Group(string n,Transform p){var t=new GameObject(n).transform;t.SetParent(p,false);return t;}
    static Material Mat(string name)=>AssetDatabase.LoadAssetAtPath<Material>(Previous+"/Materials/"+name+".mat");
    static void Build(){
        if(Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Stop Play mode first.");
        var scene=SceneManager.GetActiveScene();gate=scene.GetRootGameObjects().Single(g=>g.name=="CCU_Gate_Additions").transform;bridge=scene.GetRootGameObjects().Single(g=>g.name=="CCU_CampusBridge_Additions").transform;
        refit=gate.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="CCU_EntranceRefit_Additions");
        if(refit.Find("Photo_Based_Entrance_Corrections")!=null)throw new Exception("Photo corrections already exist.");
        foreach(string folder in new[]{"Textures","Materials","Meshes","Prefabs","Backups"})Directory.CreateDirectory(F+"/"+folder);
        var originalRoots=scene.GetRootGameObjects().Where(g=>g.transform!=gate&&g.transform!=bridge).ToArray();var originalSnapshot=Snapshot(originalRoots);
        var originalSceneHash=Hash("Assets/Scenes/FirstPerson.unity");
        var hashes=Directory.GetFiles("Assets","*",SearchOption.AllDirectories).Concat(Directory.GetFiles("ProjectSettings","*",SearchOption.AllDirectories)).Concat(Directory.GetFiles("Packages","*",SearchOption.TopDirectoryOnly)).Where(p=>!p.Replace('\\','/').StartsWith(F+"/")&&p.Replace('\\','/')!=ScenePath&&p.Replace('\\','/')!=ScenePath+".meta").ToDictionary(p=>p,Hash);
        if(!EditorSceneManager.SaveScene(scene,F+"/Backups/Before_Photo_Corrections.unity",true))throw new Exception("Backup failed.");
        paving=Mat("Gray_Stone_Slabs");brick=Mat("Terracotta_Pedestrian_Brick");stone=Mat("Granite_Gate_Gray");pale=Mat("Pale_Granite_Columns");dark=Mat("Dark_Gate_Metal");leaf=Mat("Dense_Hedge_Green");leaf2=Mat("Sunlit_Leaves");bark=Mat("Tree_Bark");soil=Mat("Planting_Soil");white=Mat("Warm_White");metal=Mat("Lamp_Silver");asphalt=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Asphalt.mat");
        root=Group("Photo_Based_Entrance_Corrections",refit);root.position=Vector3.zero;
        ExactCrest();CompactInterior();ApproachHedges();MatchingRightTower();RestoreEdgingAndFence();
        Physics.SyncTransforms();
        if(Snapshot(originalRoots)!=originalSnapshot)throw new Exception("Original objects/components changed; scene not saved.");
        var checks=Validate();if(checks.Any(s=>s.StartsWith("FAIL")))throw new Exception(string.Join("\n",checks));
        PrefabUtility.SaveAsPrefabAsset(root.gameObject,F+"/Prefabs/Photo_Based_Entrance_Corrections.prefab");
        PrefabUtility.SaveAsPrefabAsset(gate.gameObject,F+"/Prefabs/CCU_Gate_Current_Complete.prefab");
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        var changed=hashes.Where(k=>!File.Exists(k.Key)||Hash(k.Key)!=k.Value).Select(k=>k.Key).ToArray();
        string result="COMPLETE\nScene: "+ScenePath+"\nBackup includes the unsaved edits present when this task began.\nOriginal objects/components unchanged: True\nOriginal FirstPerson.unity unchanged: "+(Hash("Assets/Scenes/FirstPerson.unity")==originalSceneHash)+"\nExisting asset/settings/package files modified: "+changed.Length+"\n"+string.Join("\n",changed)+"\n"+string.Join("\n",checks)+"\n\nChanges:\n"+string.Join("\n",edits)+"\n\nHierarchy:\n"+string.Join("\n",root.Cast<Transform>().Select(t=>t.name))+"\nNo external downloads or runtime scripts. The crest texture is a byte-for-byte copy of the user-supplied PNG.\n";
        File.WriteAllText(Report,result);Debug.Log("CCU_PHOTO_CORRECTIONS_COMPLETE\n"+result);
        CapturePreviews();Overview();
    }
    static GameObject Prim(string n,Transform p,PrimitiveType type,Vector3 pos,Vector3 scale,Material m,bool collide=false){var g=GameObject.CreatePrimitive(type);g.name=n;g.transform.SetParent(p,false);g.transform.localPosition=pos;g.transform.localScale=scale;g.GetComponent<Renderer>().sharedMaterial=m;if(!collide)UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());return g;}
    static GameObject Box(string n,Transform p,Vector3 pos,Vector3 scale,Material m,bool collide=false)=>Prim(n,p,PrimitiveType.Cube,pos,scale,m,collide);
    static GameObject Cyl(string n,Transform p,Vector3 pos,float diameter,float height,Material m,bool collide=false)=>Prim(n,p,PrimitiveType.Cylinder,pos,new Vector3(diameter,height/2,diameter),m,collide);
    static void Quad(List<Vector3> v,List<int> t,Vector3 a,Vector3 b,Vector3 c,Vector3 d){int n=v.Count;v.AddRange(new[]{a,b,c,d});if(Vector3.Cross(b-a,c-a).y>=0)t.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});else t.AddRange(new[]{n,n+2,n+1,n,n+3,n+2});}
    static GameObject MeshObject(string n,Transform p,List<Vector3> v,List<int> t,Material m,bool collide=false,Vector2[] uv=null){var mesh=new Mesh{name=n};if(v.Count>65535)mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;mesh.SetVertices(v);mesh.SetTriangles(t,0);mesh.uv=uv??v.Select(q=>new Vector2(q.x,q.z)).ToArray();mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,F+"/Meshes/"+(meshIndex++).ToString("D3")+"_"+n+".asset");var g=new GameObject(n,typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(p,false);g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<Renderer>().sharedMaterial=m;if(collide)g.AddComponent<MeshCollider>().sharedMesh=mesh;return g;}
    static void Surface(string n,Transform p,float xl,float xr,float za,float zb,float y,Material m,bool collide=true){var v=new List<Vector3>();var t=new List<int>();Quad(v,t,new Vector3(xl,y,za),new Vector3(xl,y,zb),new Vector3(xr,y,zb),new Vector3(xr,y,za));MeshObject(n,p,v,t,m,collide);}
    static void Beam(string n,Transform p,Vector3 a,Vector3 b,float width,float depth,Material m,bool collide=false){var g=Box(n,p,(a+b)/2,new Vector3(width,Vector3.Distance(a,b),depth),m,collide);g.transform.up=(b-a).normalized;}
    static void ExactCrest(){
        var p=Group("Supplied_Exact_CCU_Crest",root);var garden=refit.Find("Roundabout_CCU_Emblem_And_Purple_Flower_Garden");
        foreach(Transform c in garden)if(c.name=="Five_Pen_Tip_Blue_CCU_Crest"||c.name.StartsWith("Crest_"))c.gameObject.SetActive(false);
        const string source="C:/Users/User/AppData/Local/Temp/codex-clipboard-58bb95e4-fb05-4e98-8a05-3b45ac942172.png";var path=F+"/Textures/CCU_Emblem_UserProvided.png";File.Copy(source,path,false);AssetDatabase.ImportAsset(path);
        var importer=(TextureImporter)AssetImporter.GetAtPath(path);importer.alphaIsTransparency=true;importer.mipmapEnabled=true;importer.textureCompression=TextureImporterCompression.Uncompressed;importer.maxTextureSize=1024;importer.wrapMode=TextureWrapMode.Clamp;importer.filterMode=FilterMode.Trilinear;importer.SaveAndReimport();
        var m=new Material(Shader.Find("Universal Render Pipeline/Unlit")){name="CCU_Exact_Emblem_AlphaCutout"};m.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(path));m.SetColor("_BaseColor",Color.white);m.SetFloat("_AlphaClip",1);m.SetFloat("_Cutoff",.05f);m.EnableKeyword("_ALPHATEST_ON");m.SetOverrideTag("RenderType","TransparentCutout");m.renderQueue=2450;AssetDatabase.CreateAsset(m,F+"/Materials/CCU_Exact_Emblem.mat");
        float width=10.65f,height=width*761/800;
        var v=new List<Vector3>{new Vector3(-width/2,.458f,148-height/2),new Vector3(-width/2,.458f,148+height/2),new Vector3(width/2,.458f,148+height/2),new Vector3(width/2,.458f,148-height/2)};
        MeshObject("Original_CCU_Emblem_Image_On_White_Centre",p,v,new List<int>{0,1,2,0,2,3},m,false,new[]{new Vector2(0,0),new Vector2(0,1),new Vector2(1,1),new Vector2(1,0)});
        edits.Add("Replaced approximate geometric crest with the exact user-provided 800 x 761 transparent PNG; image bytes preserved: "+(Hash(source)==Hash(path)));
    }
    static void CompactInterior(){
        var oldLeft=refit.Find("Inside_Left_Pedestrian_Entrance_And_Hedges");oldLeft.gameObject.SetActive(false);
        var oldParking=refit.Find("Inside_Right_Car_And_Bicycle_Parking");oldParking.gameObject.SetActive(false);
        var p=Group("Compact_Left_Pedestrian_Entrance",root);
        const float center = 148 + CampusAvenueBuilder.SideC, half = CampusAvenueBuilder.SideHw;
        Surface("Small_Left_Front_Apron",p,-29.5f,-11.5f,181,center-half,.16f,paving);
        Surface("Ordinary_Left_Sidewalk_After_Turn",p,-15,-11.5f,center+half,218,.17f,paving);
        Surface("Small_Left_Turn_Corner_Apron",p,-31,-15,center+half,208.5f,.16f,paving);
        Surface("Corner_Terracotta_Crossing_Band",p,-31,-15,center+half+.5f,center+half+2,.166f,brick,false);
        Surface("Narrow_Terracotta_Sidewalk_Band",p,-15,-14,center+half+2,218,.176f,brick,false);
        var trees=Group("Three_Trees_Right_Of_Left_Turn_Road",p);
        foreach(float x in new[]{-20.5f,-25,-29.5f})TreePit(trees,x,205.7f,5.7f);
        // Retire the extra generated approach grove near the left corner, preserving distant lake landscaping.
        var landscape=bridge.Find("Lakeside_Planting_And_Paths");int removed=0;
        foreach(Transform t in landscape){if(t.name!="Lakeside_Broadleaf_Tree")continue;var rr=t.GetComponentsInChildren<Renderer>();if(rr.Length==0)continue;var b=rr[0].bounds;foreach(var r in rr)b.Encapsulate(r.bounds);
            if(b.center.x< -14&&b.center.x> -46&&b.center.z>180&&b.center.z<252&&t.gameObject.activeSelf){t.gameObject.SetActive(false);removed++;}
        }
        var park=Group("Compact_Right_Parking",root);
        Surface("Compact_Parking_Asphalt",park,15,34,181,213,.026f,asphalt);
        Surface("Parking_Entry_Connection",park,11.5f,20,185,193,.028f,asphalt);
        for(int i=0;i<=4;i++)Surface("Four_Car_Bay_Lines",park,20+i*3.1f-.045f,20+i*3.1f+.045f,182,187.5f,.044f,white,false);
        Surface("Car_Bay_End_Line",park,20,32.4f,182,182.09f,.044f,white,false);
        for(int i=0;i<4;i++)Box("Compact_Parking_Wheel_Stop",park,new Vector3(21.55f+i*3.1f,.13f,182.45f),new Vector3(1.8f,.18f,.16f),pale,true);
        var oldCars=oldParking.Cast<Transform>().Where(t=>t.name.StartsWith("Static_Parked_")).Take(2).ToArray();
        for(int i=0;i<oldCars.Length;i++){var g=UnityEngine.Object.Instantiate(oldCars[i].gameObject,park,false);g.name=i==0?"Parked_Patrol_Car":"Parked_Silver_Car";g.transform.localPosition=new Vector3(21.55f+i*6.2f,0,185);}
        var bicycle=AssetDatabase.LoadAssetAtPath<GameObject>(Previous+"/Prefabs/Static_Bicycle.prefab");
        for(int row=0;row<2;row++)for(int i=0;i<8;i++){
            var g=(GameObject)PrefabUtility.InstantiatePrefab(bicycle);g.name="Compact_Parked_Bicycle";g.transform.SetParent(park,false);g.transform.localPosition=new Vector3(20.3f+i*1.45f,.03f,199+row*5);g.transform.localRotation=Quaternion.Euler(0,i%2==0?6:-6,0);
        }
        foreach(float z in new[]{199f,204})Beam("Low_Bicycle_Parking_Rack",park,new Vector3(19.5f,.43f,z),new Vector3(31.5f,.43f,z),.055f,.055f,metal);
        TreePit(park,32.2f,209.3f,6.2f);
        GlobeLamp(p,-17.5f,185);GlobeLamp(park,17.2f,208.8f);
        CombineStaticBicycles(park);
        edits.Add("Left oversized planted plaza replaced with narrow ordinary sidewalk and a small corner apron; only three trees beside the north/right edge of the westbound left-turn road. Extra nearby approach trees disabled: "+removed);
        edits.Add("Parking reduced from 35 x 56 m to 19 x 32 m (about 69% less area), with four car bays, two static cars and 16 bicycles.");
    }
    static void TreePit(Transform p,float x,float z,float h){
        var g=Group("Small_Pedestrian_Tree_Pit",p);
        Box("Soil",g,new Vector3(x,.18f,z),new Vector3(1.75f,.12f,1.75f),soil);
        foreach(int side in new[]{-1,1}){Box("Closed_Stone_Tree_Pit_Edge",g,new Vector3(x+side*.93f,.23f,z),new Vector3(.12f,.2f,1.98f),pale);Box("Closed_Stone_Tree_Pit_Edge",g,new Vector3(x,.23f,z+side*.93f),new Vector3(1.75f,.2f,.12f),pale);}
        Cyl("Tree_Trunk",g,new Vector3(x,h*.36f,z),.28f,h*.72f,bark,true);
        Prim("Tree_Crown",g,PrimitiveType.Sphere,new Vector3(x,h*.86f,z),new Vector3(4.3f,h*.5f,4.3f),leaf);
        Prim("Tree_Crown_Lobe",g,PrimitiveType.Sphere,new Vector3(x+1.2f,h*.8f,z+.3f),new Vector3(3.2f,h*.4f,3.2f),leaf2);
    }
    static void GlobeLamp(Transform p,float x,float z){Cyl("Globe_Lamp_Post",p,new Vector3(x,1.9f,z),.085f,3.5f,metal);Prim("White_Globe_Lamp",p,PrimitiveType.Sphere,new Vector3(x,3.72f,z),Vector3.one*.6f,white);}
    static void CombineStaticBicycles(Transform p){
        var bikes=p.Cast<Transform>().Where(t=>t.name=="Compact_Parked_Bicycle").ToArray();
        foreach(var group in bikes.SelectMany(t=>t.GetComponentsInChildren<MeshFilter>()).GroupBy(mf=>mf.GetComponent<Renderer>().sharedMaterial)){
            var mesh=new Mesh{name="Compact_Bicycles_"+group.Key.name,indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};mesh.CombineMeshes(group.Select(mf=>new CombineInstance{mesh=mf.sharedMesh,transform=p.worldToLocalMatrix*mf.transform.localToWorldMatrix}).ToArray(),true,true);mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,F+"/Meshes/Compact_Bicycles_"+group.Key.name+".asset");var g=new GameObject("Combined_Parked_Bicycles_"+group.Key.name,typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(p,false);g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<Renderer>().sharedMaterial=group.Key;
        }
        foreach(var b in bikes)b.gameObject.SetActive(false);
    }
    static float RoadY(float z)=>z<218?.02f:z<252?Mathf.Lerp(.02f,1.02f,(z-218)/34):1.02f;
    static void HedgeLine(Transform p,Vector2 a,Vector2 b,float width=.95f,bool slope=false){
        float length=Vector2.Distance(a,b);int pieces=Mathf.CeilToInt(length/.85f);
        for(int i=0;i<pieces;i++){
            var aa=Vector2.Lerp(a,b,(float)i/pieces);var bb=Vector2.Lerp(a,b,(float)(i+1)/pieces);var mid=(aa+bb)/2;float ground=slope?RoadY(mid.y)+.15f:.16f;
            var g=Box("Protective_Hedge_Segment",p,new Vector3(mid.x,ground+.58f,mid.y),new Vector3(width,1.15f,Vector2.Distance(aa,bb)+.1f),i%3==0?leaf2:leaf,true);g.transform.forward=new Vector3(bb.x-aa.x,0,bb.y-aa.y).normalized;
            var top=Prim("Rounded_Hedge_Crown",p,PrimitiveType.Sphere,new Vector3(mid.x,ground+1.12f,mid.y),new Vector3(width,.36f,Vector2.Distance(aa,bb)+.2f),leaf);top.transform.rotation=g.transform.rotation;
            var baseBox=Box("Continuous_Hedge_Planter_Kerb",p,new Vector3(mid.x,ground-.04f,mid.y),new Vector3(width+.12f,.3f,Vector2.Distance(aa,bb)+.1f),stone,true);baseBox.transform.rotation=g.transform.rotation;
        }
    }
    static void ApproachHedges(){
        var p=Group("Continuous_PreBridge_Protective_Hedges",root);
        // Do not close the left-turn road or the right parking driveway.
        HedgeLine(p,new Vector2(-30,181),new Vector2(-30,148 + CampusAvenueBuilder.SideC - CampusAvenueBuilder.SideHw - .3f));
        HedgeLine(p,new Vector2(-31.5f,201.8f),new Vector2(-31.5f,209.2f));
        HedgeLine(p,new Vector2(-31.5f,209.2f),new Vector2(-15.4f,209.2f));
        HedgeLine(p,new Vector2(-15.4f,209.2f),new Vector2(-15.4f,217.9f));
        HedgeLine(p,new Vector2(34.5f,180),new Vector2(34.5f,213.8f));
        HedgeLine(p,new Vector2(34.5f,213.8f),new Vector2(15.4f,213.8f));
        HedgeLine(p,new Vector2(15.4f,213.8f),new Vector2(15.4f,217.9f));
        foreach(int side in new[]{-1,1})HedgeLine(p,new Vector2(side*15.35f,218),new Vector2(side*15.35f,251.4f),.92f,true);
        // Replace the old uneven approach hedge scatter with these continuous protective rows.
        var landscape=bridge.Find("Lakeside_Planting_And_Paths");foreach(Transform t in landscape)if(t.name=="Bank_Hedge"){
            var r=t.GetComponent<Renderer>();if(r!=null&&Mathf.Abs(r.bounds.center.x)<22&&r.bounds.center.z>211&&r.bounds.center.z<252)t.gameObject.SetActive(false);
        }
        edits.Add("Added continuous 1.15 m protective hedge rows around the compact areas and both approach edges up to the bridge; left-turn road and parking entry remain open.");
    }
    static void MatchingRightTower(){
        var p=Group("Matching_Raised_Right_Gatehouse",root);
        var old=gate.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="Stone_Gatehouse_52");foreach(Transform c in old)c.gameObject.SetActive(false);
        var covered=gate.GetComponentsInChildren<Transform>(true).First(t=>t.name=="Covered_Pedestrian_Exits");foreach(var r in covered.GetComponentsInChildren<Renderer>(true))if(r.bounds.center.x>0)r.gameObject.SetActive(false);
        var source=refit.Find("Left_Stone_Gatehouse_Tower_And_Colonnade");
        foreach(Transform c in source){var g=UnityEngine.Object.Instantiate(c.gameObject,p,false);g.name=c.name;var pos=c.position;pos.x=-pos.x;g.transform.position=pos;var q=c.rotation;g.transform.rotation=new Quaternion(q.x,-q.y,-q.z,q.w);g.transform.localScale=c.lossyScale;}
        edits.Add("Right gatehouse now mirrors the existing raised left gatehouse: matching 9.05 m cap height, upper open columns, arched lintel, windows and outward covered walkway.");
    }
    static float Outer(float z){if(z<144)return Mathf.Lerp(35,28,(z-124)/20);if(z<156)return Mathf.Lerp(28,26.5f,(z-144)/12);return Mathf.Lerp(26.5f,35,(z-156)/24);}
    static void RestoreEdgingAndFence(){
        var p=Group("Restored_Terracotta_Edges_And_Campus_Fences",root);var plaza=refit.Find("Continuous_Entrance_Stone_Paving");
        bool restored=false;foreach(int side in new[]{-1,1}){
            bool exists=plaza.GetComponentsInChildren<MeshFilter>(true).Any(m=>m.name=="Plaza_Terracotta_Edge"&&m.gameObject.activeInHierarchy&&Mathf.Sign(m.GetComponent<Renderer>().bounds.center.x)==side);
            if(!exists){
                var candidates=AssetDatabase.FindAssets("Plaza_Terracotta_Edge t:Mesh",new[]{Previous+"/Meshes"}).Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<Mesh>).Where(m=>m!=null&&Mathf.Sign(m.bounds.center.x)==side).ToArray();
                if(candidates.Length!=1)throw new Exception("Cannot uniquely recover missing terracotta edge for side "+side);
                var g=new GameObject("Plaza_Terracotta_Edge",typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(plaza,false);g.GetComponent<MeshFilter>().sharedMesh=candidates[0];g.GetComponent<Renderer>().sharedMaterial=brick;restored=true;
            }
            BuildFence(p,side);
        }
        edits.Add("Missing Plaza_Terracotta_Edge restored from its original mesh: "+restored+". Both edges now carry continuous dark metal railings, pickets and stone-footed posts.");
    }
    static void AppendBox(List<Vector3> v,List<int> t,Vector3 centre,Vector3 size,Quaternion rotation){
        Vector3[] offsets={new Vector3(-1,-1,-1),new Vector3(1,-1,-1),new Vector3(1,1,-1),new Vector3(-1,1,-1),new Vector3(-1,-1,1),new Vector3(1,-1,1),new Vector3(1,1,1),new Vector3(-1,1,1)};
        int[][] faces={new[]{0,3,2,1},new[]{4,5,6,7},new[]{0,4,7,3},new[]{1,2,6,5},new[]{3,7,6,2},new[]{0,1,5,4}};
        foreach(var f in faces){int n=v.Count;foreach(int i in f)v.Add(centre+rotation*Vector3.Scale(offsets[i],size/2));t.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});}
    }
    static void AppendBeam(List<Vector3> v,List<int> t,Vector3 a,Vector3 b,float w,float d)=>AppendBox(v,t,(a+b)/2,new Vector3(w,Vector3.Distance(a,b),d),Quaternion.FromToRotation(Vector3.up,(b-a).normalized));
    static void BuildFence(Transform parent,int side){
        var p=Group(side<0?"Left_Campus_Boundary_Fence":"Right_Campus_Boundary_Fence",parent);var vertices=new List<Vector3>();var triangles=new List<int>();
        Func<float,Vector3> point=z=>new Vector3(side*(Outer(z)-.375f),.17f,z);
        Vector3 last=point(128);float travelled=0,nextPost=0,nextPicket=0;
        for(float z=128;z<179;z+=.5f){var a=point(z);var b=point(Mathf.Min(179,z+.5f));float len=Vector3.Distance(a,b);
            foreach(float h in new[]{.35f,1.35f})AppendBeam(vertices,triangles,a+Vector3.up*h,b+Vector3.up*h,.065f,.065f);
            while(nextPicket<=travelled+len){var q=Vector3.Lerp(a,b,(nextPicket-travelled)/len);AppendBox(vertices,triangles,q+Vector3.up*.85f,new Vector3(.042f,1.16f,.042f),Quaternion.identity);nextPicket+=.24f;}
            while(nextPost<=travelled+len){var q=Vector3.Lerp(a,b,(nextPost-travelled)/len);AppendBox(vertices,triangles,q+Vector3.up*.82f,new Vector3(.12f,1.64f,.12f),Quaternion.identity);Box("Fence_Stone_Post_Base",p,q+Vector3.up*.11f,new Vector3(.27f,.22f,.27f),pale);nextPost+=2.8f;}
            var barrier=new GameObject("Fence_Collision_Segment",typeof(BoxCollider));barrier.transform.SetParent(p,false);barrier.transform.position=(a+b)/2+Vector3.up*.8f;barrier.transform.forward=(b-a).normalized;barrier.GetComponent<BoxCollider>().size=new Vector3(.13f,1.6f,len+.03f);
            travelled+=len;last=b;
        }
        AppendBox(vertices,triangles,last+Vector3.up*.82f,new Vector3(.12f,1.64f,.12f),Quaternion.identity);MeshObject("Continuous_Metal_Rails_And_Pickets",p,vertices,triangles,dark);
    }
    static List<string> Validate(){
        var result=new List<string>();var active=root.GetComponentsInChildren<Renderer>().Where(r=>r.gameObject.activeInHierarchy).ToArray();
        int missing=active.Count(r=>r.sharedMaterials.Any(m=>m==null||m.shader==null||m.shader.name=="Hidden/InternalErrorShader"));result.Add((missing==0?"PASS":"FAIL")+" missing/invalid new materials: "+missing);
        int scripts=SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).Where(t=>t.gameObject.activeInHierarchy).Sum(t=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));result.Add((scripts==0?"PASS":"FAIL")+" missing scripts: "+scripts);
        int blocked=0,holes=0;var failures=new List<string>();
        foreach(float x in new[]{-9.5f,-4.5f,4.5f,9.5f})for(float z=162;z<=251;z+=1.5f){
            var hits=Physics.RaycastAll(new Vector3(x,16,z),Vector3.down,30).Where(h=>h.collider.gameObject.activeInHierarchy).OrderByDescending(h=>h.point.y).ToArray();
            if(hits.Length==0){holes++;continue;}if(hits[0].point.y>RoadY(z)+.18f){blocked++;if(failures.Count<10)failures.Add(hits[0].collider.name+" at "+x+","+z);}
        }
        result.Add((blocked==0&&holes==0?"PASS":"FAIL")+" sampled road/cycle access: obstacles="+blocked+", holes="+holes);result.AddRange(failures);
        int leftEdges=refit.Find("Continuous_Entrance_Stone_Paving").GetComponentsInChildren<Renderer>().Count(r=>r.name=="Plaza_Terracotta_Edge"&&r.bounds.center.x<0);
        int rightEdges=refit.Find("Continuous_Entrance_Stone_Paving").GetComponentsInChildren<Renderer>().Count(r=>r.name=="Plaza_Terracotta_Edge"&&r.bounds.center.x>0);
        result.Add((leftEdges==1&&rightEdges==1?"PASS":"FAIL")+" active terracotta edges: left="+leftEdges+", right="+rightEdges);
        var lt=refit.Find("Left_Stone_Gatehouse_Tower_And_Colonnade").Find("Tower_Flat_Stone_Cap").GetComponent<Renderer>().bounds;
        var rt=root.Find("Matching_Raised_Right_Gatehouse").Find("Tower_Flat_Stone_Cap").GetComponent<Renderer>().bounds;
        result.Add((Mathf.Abs(lt.max.y-rt.max.y)<.001f?"PASS":"FAIL")+" matching gatehouse cap height: left="+lt.max.y+", right="+rt.max.y);
        return result;
    }
    [MenuItem("Tools/CCU/Views/Updated compact entrance")]
    public static void Overview(){Selection.activeObject=null;var v=SceneView.lastActiveSceneView;if(v==null)return;v.in2DMode=false;v.orthographic=false;v.LookAtDirect(new Vector3(0,0,174),Quaternion.Euler(39,0,0),57);v.Repaint();}
    static void CapturePreviews(){
        var folder=Path.GetFullPath("outputs/CCUPhotoCorrectionsPreview");Directory.CreateDirectory(folder);
        Capture(folder+"/entrance-overview.png",new Vector3(40,40,108),new Vector3(0,1,180),60);
        Capture(folder+"/exact-crest.png",new Vector3(0,23,132),new Vector3(0,.4f,148),54);
        Capture(folder+"/inside-compact-layout.png",new Vector3(24,25,171),new Vector3(0,0,216),66);
        Capture(folder+"/boundary-fences.png",new Vector3(30,3.5f,124),new Vector3(19,2,158),65);
        Capture(folder+"/left-restored-edge.png",new Vector3(-37,3.1f,129),new Vector3(-25,1.2f,152),64);
    }
    public static void Finish(){
        if(Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Stop Play mode first.");
        var scene=SceneManager.GetActiveScene();gate=scene.GetRootGameObjects().Single(g=>g.name=="CCU_Gate_Additions").transform;bridge=scene.GetRootGameObjects().Single(g=>g.name=="CCU_CampusBridge_Additions").transform;
        refit=gate.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="CCU_EntranceRefit_Additions");root=refit.Find("Photo_Based_Entrance_Corrections");
        var originals=scene.GetRootGameObjects().Where(g=>g.transform!=gate&&g.transform!=bridge).ToArray();var originalSnapshot=Snapshot(originals);
        brick=Mat("Terracotta_Pedestrian_Brick");
        var plaza=refit.Find("Continuous_Entrance_Stone_Paving");
        var mesh=AssetDatabase.FindAssets("Plaza_Terracotta_Edge t:Mesh",new[]{Previous+"/Meshes"}).Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<Mesh>).Single(m=>m!=null&&m.bounds.center.x<0);
        var left=plaza.GetComponentsInChildren<MeshFilter>(true).Where(m=>m.name=="Plaza_Terracotta_Edge").FirstOrDefault(m=>m.sharedMesh!=null&&m.sharedMesh.bounds.center.x<0);
        if(left==null){var g=new GameObject("Plaza_Terracotta_Edge",typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(plaza,false);left=g.GetComponent<MeshFilter>();}
        left.transform.localPosition=Vector3.zero;left.transform.localRotation=Quaternion.identity;left.transform.localScale=Vector3.one;left.sharedMesh=mesh;left.gameObject.SetActive(true);var renderer=left.GetComponent<Renderer>();renderer.sharedMaterial=brick;renderer.enabled=true;
        var duplicate=refit.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="Left_Entry_Outer_Walkway");if(duplicate!=null)duplicate.gameObject.SetActive(false);
        var hedges=root.Find("Continuous_PreBridge_Protective_Hedges");
        if(hedges.Find("Combined_Protective_Hedges_0")==null){
            var parts=hedges.GetComponentsInChildren<MeshFilter>().Where(mf=>mf.GetComponent<Renderer>()!=null&&mf.GetComponent<Renderer>().enabled).ToArray();int number=0;
            foreach(var matGroup in parts.GroupBy(mf=>mf.GetComponent<Renderer>().sharedMaterial)){
                var combined=new Mesh{name="Combined_Protective_Hedges_"+number,indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};combined.CombineMeshes(matGroup.Select(mf=>new CombineInstance{mesh=mf.sharedMesh,transform=hedges.worldToLocalMatrix*mf.transform.localToWorldMatrix}).ToArray(),true,true);combined.RecalculateBounds();AssetDatabase.CreateAsset(combined,F+"/Meshes/Combined_Protective_Hedges_"+number+".asset");
                var g=new GameObject("Combined_Protective_Hedges_"+number,typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(hedges,false);g.GetComponent<MeshFilter>().sharedMesh=combined;g.GetComponent<Renderer>().sharedMaterial=matGroup.Key;number++;
            }
            foreach(var mf in parts)mf.GetComponent<Renderer>().enabled=false;
        }
        if(Snapshot(originals)!=originalSnapshot)throw new Exception("Original objects unexpectedly changed.");
        Physics.SyncTransforms();var checks=Validate();if(checks.Any(s=>s.StartsWith("FAIL")))throw new Exception(string.Join("\n",checks));
        PrefabUtility.SaveAsPrefabAsset(root.gameObject,F+"/Prefabs/Photo_Based_Entrance_Corrections.prefab");PrefabUtility.SaveAsPrefabAsset(gate.gameObject,F+"/Prefabs/CCU_Gate_Current_Complete.prefab");
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        File.AppendAllText(Report,"\nFINAL CHECK COMPLETE\nLeft Plaza_Terracotta_Edge restored from original mesh with reset transform, correct material and enabled renderer.\nDuplicate old sidewalk surface disabled; hedge renderers combined while protective colliders retained.\n"+string.Join("\n",checks)+"\n");
        CapturePreviews();Overview();
    }
    static void Capture(string path,Vector3 position,Vector3 target,float fov){
        var g=new GameObject("CCU_Temporary_Preview_Camera"){hideFlags=HideFlags.HideAndDontSave};var c=g.AddComponent<Camera>();c.enabled=false;c.clearFlags=CameraClearFlags.Skybox;c.nearClipPlane=.1f;c.farClipPlane=1400;c.fieldOfView=fov;var data=g.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=false;data.renderShadows=true;g.transform.position=position;g.transform.LookAt(target);
        var rt=new RenderTexture(1600,900,24,RenderTextureFormat.ARGB32);rt.Create();c.targetTexture=rt;c.aspect=1600f/900;var prev=RenderTexture.active;Texture2D tex=null;
        try{c.Render();RenderTexture.active=rt;tex=new Texture2D(1600,900,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1600,900),0,0);tex.Apply();File.WriteAllBytes(path,tex.EncodeToPNG());}
        finally{RenderTexture.active=prev;c.targetTexture=null;rt.Release();UnityEngine.Object.DestroyImmediate(rt);if(tex!=null)UnityEngine.Object.DestroyImmediate(tex);UnityEngine.Object.DestroyImmediate(g);}
    }
}
