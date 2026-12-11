using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

// Editor-only, one-time scene addition. Never rewrites the source scene or existing assets.
[InitializeOnLoad]
public static class CCUGateBuilder
{
    const string Folder = "Assets/CCU_Gate_Additions";
    const string Source = "Assets/Scenes/FirstPerson.unity";
    const string Destination = "Assets/Scenes/FirstPerson_CCU_Gate.unity";
    static Material stone, darkStone, rose, baseRed, cream, metal, iron, paving, grass, leaf, leafLight, bark, white, amber;
    static CCUGateBuilder() { EditorApplication.delayCall += AutoBuild; }
    static void AutoBuild()
    {
        if (File.Exists(Folder + "/BuildReport.txt") || File.Exists(Destination)) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += AutoBuild; return; }
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (SceneManager.GetActiveScene().path != Source) return;
        Build();
    }
    [MenuItem("Tools/CCU/Build isolated gate scene")]
    public static void Build()
    {
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Exit Play mode first.");
        if (File.Exists(Destination)) { Debug.Log("CCU scene already exists; nothing changed."); return; }
        var scene = SceneManager.GetActiveScene();
        if (scene.path != Source) throw new Exception("Source scene is not active.");
        var originalRoots = scene.GetRootGameObjects();
        var sourceHash = Hash(Source);
        var assetHashes = Directory.GetFiles("Assets", "*", SearchOption.AllDirectories)
            .Concat(Directory.GetFiles("ProjectSettings", "*", SearchOption.AllDirectories))
            .Concat(Directory.GetFiles("Packages", "*", SearchOption.TopDirectoryOnly))
            .Where(p => !p.Replace('\\','/').StartsWith(Folder) && !p.EndsWith("CCU_Gate_Additions.meta"))
            .ToDictionary(p => p, Hash);
        // Check the proposed building envelope against the current in-memory scene,
        // including any user changes not saved to disk.
        var envelope = new Bounds(new Vector3(42, 8, 29), new Vector3(40, 16, 36));
        var collisions = originalRoots.Where(r => r.name != "Ground" && r.name != "HUD")
            .SelectMany(r => r.GetComponentsInChildren<Renderer>(true))
            .Where(r => r.enabled && r.gameObject.activeInHierarchy && r.bounds.Intersects(envelope))
            .Select(r => r.name).ToArray();
        if (collisions.Length != 0) { File.WriteAllText(Folder + "/BuildReport.txt", "BLOCKED: existing geometry in candidate area: " + string.Join(", ", collisions)); return; }
        if (!EditorSceneManager.SaveScene(scene, Destination)) throw new Exception("Save As failed.");
        var originalState = Snapshot(originalRoots);
        try
        {
            CreateMaterials();
            var root = Group("CCU_Gate_Additions", null);
            SceneManager.MoveGameObjectToScene(root.gameObject, scene);
            var gate = Group("Gate_Main", root);
            var walls = Group("Gate_Walls", root);
            var landscape = Group("Landscaping", root);
            var details = Group("Street_Details", root);
            // Plaza is entirely outside the original streets and sidewalks.
            Box("Entrance_Plaza", details, new Vector3(42,.065f,28),new Vector3(36,.13f,28),paving);
            // Paving joints, clear entrance passage and separate pedestrian paths.
            for(int x=24;x<=60;x+=3) Box("Paving_Joint",details,new Vector3(x,.133f,28),new Vector3(.025f,.004f,28),stone,false);
            for(int z=14;z<=42;z+=3) Box("Paving_Joint",details,new Vector3(42,.133f,z),new Vector3(36,.004f,.025f),stone,false);
            Tower(gate,30,25); Tower(gate,52,25);
            Pillar(gate,55,17);
            Wall(walls,24,28,25); Wall(walls,54,60,25);
            // Back perimeter with a repetitive stone/iron rhythm.
            Wall(walls,24,60,39);
            Box("Name_Stone_Base",walls,new Vector3(29,.45f,17),new Vector3(8,.6f,2.4f),stone);
            Box("Name_Stone",walls,new Vector3(29,1.45f,17),new Vector3(7.5f,1.6f,.95f),baseRed);
            Sign("Horizontal_University_Name",walls,new Vector3(29,1.5f,16.51f),new Vector2(6.9f,1.15f),"UniversityHorizontal.png");
            // Planting is set back from the central access corridor.
            Planter(landscape,28,33,7,6);
            Planter(landscape,56,33,7,6);
            Planter(landscape,42,42,35,3);
            foreach(float x in new[]{26f,33f,40f,47f,55f,59f}) Tree(landscape,x,43, x==40?8.5f:7f);
            Tree(landscape,26,33,6.5f); Tree(landscape,57,33,7.5f);
            foreach(float x in new[]{25f,59f}) foreach(float z in new[]{19f,30f,37f}) GlobeLamp(details,x,z);
            TwinLamp(details,42,36);
            // Markings apply only to the newly added entrance plaza.
            for(int i=0;i<5;i++) Box("Entrance_Crosswalk",details,new Vector3(36+i*2.5f,.14f,19),new Vector3(1.2f,.012f,3),white,false);
            for(int i=0;i<3;i++) Box("Entrance_Centre_Dash",details,new Vector3(41,.14f,25+i*4),new Vector3(.12f,.012f,2),white,false);
            Arrow(details,37,32); Arrow(details,45,23);
            BusStop(details,59,15);
            Bench(details,25,20); Bench(details,59,28);
            var allNew = root.GetComponentsInChildren<Transform>(true);
            if (originalState != Snapshot(originalRoots)) throw new Exception("Original component comparison failed; scene not saved.");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            var changed = assetHashes.Where(kv => !File.Exists(kv.Key) || Hash(kv.Key)!=kv.Value).Select(kv=>kv.Key).ToArray();
            var nullMaterials = root.GetComponentsInChildren<Renderer>(true).Count(r=>r.sharedMaterials.Any(m=>m==null));
            var missingScripts = allNew.Sum(t=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));
            var report = "Completed CCU gate scene\nScene: " + Destination + "\nSource hash before: " + sourceHash
                + "\nSource hash after: " + Hash(Source) + "\nOriginal component comparison: PASS"
                + "\nExisting asset changes: " + changed.Length + "\n" + string.Join("\n",changed)
                + "\nAdded objects: " + allNew.Length + "\nMissing materials: " + nullMaterials + "\nMissing scripts: " + missingScripts
                + "\nExisting geometry envelope check: PASS (Ground excluded as supporting surface)"
                + "\nPlaying: " + Application.isPlaying + "\nDimensions are stylized estimates from supplied photos, not a survey.";
            File.WriteAllText(Folder + "/BuildReport.txt",report);
            Selection.activeGameObject=root.gameObject;
            if(SceneView.lastActiveSceneView != null) {
                var view=SceneView.lastActiveSceneView;
                view.in2DMode=false;
                view.LookAt(new Vector3(42,4,26),Quaternion.Euler(18,0,0),34,false,true);
            }
            Debug.Log("CCU_GATE_COMPLETE: " + report);
        }
        catch(Exception e) { File.WriteAllText(Folder+"/BuildReport.txt","FAILED: "+e); Debug.LogException(e); }
    }
    static string Hash(string p) { using(var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(p))).Replace("-",""); }
    static string Snapshot(GameObject[] roots) {
        return string.Join("\n",roots.SelectMany(r=>r.GetComponentsInChildren<Transform>(true)).SelectMany(t=>
            new[]{EditorJsonUtility.ToJson(t.gameObject)}.Concat(t.GetComponents<Component>().Where(c=>c!=null).Select(EditorJsonUtility.ToJson))));
    }
    static Transform Group(string name, Transform parent) { var g=new GameObject(name); if(parent!=null)g.transform.SetParent(parent,false);return g.transform; }
    static Material Mat(string name, Color color, float metallic=0) {
        var m=new Material(Shader.Find("Universal Render Pipeline/Lit"));m.name=name;m.color=color;m.SetColor("_BaseColor",color);m.SetFloat("_Metallic",metallic);m.SetFloat("_Smoothness",.25f);
        AssetDatabase.CreateAsset(m,Folder+"/Materials/"+name+".mat");return m;
    }
    static Color Hex(string s) { ColorUtility.TryParseHtmlString(s,out var c);return c; }
    static void CreateMaterials() {
        Directory.CreateDirectory(Folder+"/Materials");AssetDatabase.Refresh();
        stone=Mat("Grey_Granite",Hex("#777D79"));darkStone=Mat("Dark_Granite",Hex("#535D59"));
        rose=Mat("Rose_Granite",Hex("#BDA89E"));baseRed=Mat("Red_Granite",Hex("#683E3A"));cream=Mat("Ivory_Stone",Hex("#E1DFCF"));
        metal=Mat("Silver_Band",Hex("#B7C7C7"),.65f);iron=Mat("Gate_Iron",Hex("#273633"),.4f);
        paving=Mat("Plaza_Paving",Hex("#B2B0A1"));grass=Mat("Grass",Hex("#657D38"));leaf=Mat("Foliage_Dark",Hex("#355D34"));leafLight=Mat("Foliage_Light",Hex("#69834B"));bark=Mat("Tree_Bark",Hex("#645345"));
        white=Mat("Warm_White",Hex("#EEEAD6"));amber=Mat("Warm_Gold",Hex("#D6AF56"),.35f);
    }
    static GameObject Shape(string name,Transform parent,PrimitiveType type,Vector3 p,Vector3 s,Material m,bool collision=true) {
        var g=GameObject.CreatePrimitive(type);g.name=name;g.transform.SetParent(parent,false);g.transform.localPosition=p;g.transform.localScale=s;g.GetComponent<Renderer>().sharedMaterial=m;
        if(!collision)UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());return g;
    }
    static GameObject Box(string name,Transform parent,Vector3 p,Vector3 s,Material m,bool collision=true)=>Shape(name,parent,PrimitiveType.Cube,p,s,m,collision);
    static GameObject Cylinder(string name,Transform parent,Vector3 p,float diameter,float height,Material m,bool collision=true)=>Shape(name,parent,PrimitiveType.Cylinder,p,new Vector3(diameter,height/2,diameter),m,collision);
    static void Sign(string name,Transform parent,Vector3 p,Vector2 size,string texture) {
        var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(Folder+"/Textures/"+texture);
        if(tex==null)throw new Exception("Missing generated sign: "+texture);
        var material=new Material(Shader.Find("Universal Render Pipeline/Unlit")); material.name=name; material.SetTexture("_BaseMap",tex);material.SetColor("_BaseColor",Color.white);
        AssetDatabase.CreateAsset(material,Folder+"/Materials/"+name+".mat");
        Shape(name,parent,PrimitiveType.Quad,p,new Vector3(size.x,size.y,1),material,false);
    }
    static void Pillar(Transform parent,float x,float z) {
        var p=Group("University_Name_Pillar",parent);
        Box("Black_Stepped_Base",p,new Vector3(x,.24f,z),new Vector3(3.5f,.22f,3.1f),iron);
        Box("Red_Stone_Plinth",p,new Vector3(x,1.3f,z),new Vector3(2.8f,1.9f,2.3f),baseRed);
        Box("Rose_Stone_Shaft",p,new Vector3(x,6.7f,z),new Vector3(2.65f,9,2.1f),rose);
        Box("Ivory_Name_Panel",p,new Vector3(x,6.35f,z-1.065f),new Vector3(1.75f,7.7f,.07f),cream);
        Sign("Vertical_University_Name",p,new Vector3(x,6.35f,z-1.106f),new Vector2(1.5f,7.5f),"UniversityVertical.png");
        // Broad silver circular crown with raised trim and a small abstract crest.
        Cylinder("Silver_Crown",p,new Vector3(x,10.2f,z),3.5f,.9f,metal);
        Cylinder("Crown_Lower_Rim",p,new Vector3(x,9.74f,z),3.62f,.12f,darkStone);
        Cylinder("Crown_Upper_Rim",p,new Vector3(x,10.68f,z),3.62f,.1f,metal);
        var crest=Box("Geometric_Crest",p,new Vector3(x,10.22f,z-1.78f),new Vector3(.5f,.5f,.07f),darkStone,false);crest.transform.localRotation=Quaternion.Euler(0,0,45);
        Cylinder("Mast",p,new Vector3(x,11.9f,z),.065f,1.7f,metal,false);
        for(int i=0;i<7;i++) Box("Stone_Joint",p,new Vector3(x,2.5f+i*1.25f,z+1.054f),new Vector3(2.65f,.018f,.01f),darkStone,false);
    }
    static void Tower(Transform parent,float x,float z) {
        var p=Group("Stone_Gatehouse_"+x,parent);
        Box("Base",p,new Vector3(x,.3f,z),new Vector3(4.8f,.35f,4.5f),stone);
        Box("Gatehouse",p,new Vector3(x,1.9f,z),new Vector3(4.1f,3.1f,3.8f),darkStone);
        Box("Front_Window",p,new Vector3(x,2.05f,z-1.92f),new Vector3(1.2f,1.3f,.06f),iron);
        Box("Window_Sill",p,new Vector3(x,1.36f,z-2),new Vector3(1.4f,.12f,.25f),stone);
        Box("Mid_Cornice",p,new Vector3(x,3.52f,z),new Vector3(4.4f,.3f,4.1f),stone);
        foreach(float dx in new[]{-1.65f,1.65f})foreach(float dz in new[]{-1.5f,1.5f})Box("Upper_Open_Column",p,new Vector3(x+dx,4.7f,z+dz),new Vector3(.55f,2.1f,.55f),stone);
        Box("Top_Lintel",p,new Vector3(x,5.92f,z),new Vector3(4.6f,.6f,4.3f),darkStone);
        for(int j=0;j<5;j++)Box("Stone_Course",p,new Vector3(x,.65f+j*.54f,z-1.905f),new Vector3(4.1f,.015f,.012f),stone,false);
    }
    static void Wall(Transform parent,float start,float end,float z) {
        var p=Group("Stone_And_Iron_Fence_"+start+"_"+z,parent);
        Box("Low_Stone_Wall",p,new Vector3((start+end)/2,.7f,z),new Vector3(end-start,1.1f,.45f),stone);
        for(float x=start;x<=end+.01f;x+=4) {
            Box("Pier_Base",p,new Vector3(x,.42f,z),new Vector3(.9f,.58f,.9f),darkStone);
            Box("Tall_Stone_Pier",p,new Vector3(x,2.5f,z),new Vector3(.48f,4.4f,.48f),stone);
            Box("Pier_Cap",p,new Vector3(x,4.77f,z),new Vector3(.75f,.45f,.75f),darkStone);
            Box("Pier_Lantern_Inset",p,new Vector3(x,4.78f,z-.39f),new Vector3(.35f,.28f,.025f),cream,false);
        }
        for(float x=start+.6f;x<end;x+=.38f)Box("Iron_Railing",p,new Vector3(x,2.1f,z),new Vector3(.045f,1.7f,.045f),iron,false);
        Box("Iron_Top_Rail",p,new Vector3((start+end)/2,2.95f,z),new Vector3(end-start,.07f,.09f),iron,false);
    }
    static void Planter(Transform p,float x,float z,float width,float depth) {
        Box("Garden_Edge",p,new Vector3(x,.26f,z),new Vector3(width,.25f,depth),stone);
        Box("Grass_Bed",p,new Vector3(x,.4f,z),new Vector3(width-.28f,.08f,depth-.28f),grass);
        for(float dx=-width/2+.7f;dx<width/2;dx+=1.2f)Shape("Low_Hedge",p,PrimitiveType.Sphere,new Vector3(x+dx,.7f,z-depth/2+.65f),new Vector3(1.2f,.75f,1),leaf,false);
    }
    static void Tree(Transform p,float x,float z,float height) {
        var t=Group("Broadleaf_Tree",p);Cylinder("Trunk",t,new Vector3(x,height*.35f,z),.45f,height*.7f,bark);
        Shape("Canopy",t,PrimitiveType.Sphere,new Vector3(x,height*.8f,z),new Vector3(4.3f,height*.5f,4.1f),leaf,false);
        Shape("Canopy_Lobe",t,PrimitiveType.Sphere,new Vector3(x-1.2f,height*.73f,z-.6f),new Vector3(3.5f,height*.38f,3.4f),leafLight,false);
        Shape("Canopy_Lobe",t,PrimitiveType.Sphere,new Vector3(x+1.15f,height*.8f,z+.5f),new Vector3(3.3f,height*.4f,3.6f),leaf,false);
    }
    static void GlobeLamp(Transform p,float x,float z) {
        Cylinder("Globe_Lamp_Base",p,new Vector3(x,.32f,z),.42f,.36f,stone);
        Cylinder("Globe_Lamp_Post",p,new Vector3(x,1.65f,z),.1f,2.65f,metal);
        Shape("Frosted_Globe",p,PrimitiveType.Sphere,new Vector3(x,3.05f,z),Vector3.one*.5f,white,false);
    }
    static void Beam(Transform p,Vector3 a,Vector3 b,float thickness,Material m) {var g=Box("Lamp_Arm",p,(a+b)/2,new Vector3(thickness,Vector3.Distance(a,b),thickness),m,false);g.transform.up=(b-a).normalized;}
    static void TwinLamp(Transform p,float x,float z) {
        Cylinder("Y_Lamp_Post",p,new Vector3(x,3.7f,z),.16f,7.1f,metal);
        foreach(float direction in new[]{-1f,1f}) {Beam(p,new Vector3(x,6.8f,z),new Vector3(x+direction*1.2f,7.8f,z),.1f,metal);Beam(p,new Vector3(x+direction*1.2f,7.8f,z),new Vector3(x+direction*2.8f,8.2f,z),.1f,metal);Box("Lamp_Head",p,new Vector3(x+direction*2.8f,8.2f,z),new Vector3(.8f,.12f,.3f),white,false);}
    }
    static void Arrow(Transform p,float x,float z) {
        Box("Entry_Arrow_Stem",p,new Vector3(x,.143f,z),new Vector3(.25f,.012f,2),white,false);
        foreach(float d in new[]{-1f,1f}) {var g=Box("Entry_Arrow_Head",p,new Vector3(x+d*.3f,.143f,z+.8f),new Vector3(.2f,.012f,1),white,false);g.transform.localRotation=Quaternion.Euler(0,d*40,0);}
    }
    static void BusStop(Transform p,float x,float z) {
        Cylinder("Bus_Stop_Post",p,new Vector3(x,1.6f,z),.1f,3,metal);
        Box("Bus_Stop_Board",p,new Vector3(x,2.65f,z),new Vector3(2.1f,.7f,.12f),iron);
        Sign("Bus_Stop_Name",p,new Vector3(x,2.65f,z-.065f),new Vector2(2,.5f),"BusStop.png");
        Box("Timetable",p,new Vector3(x,1.5f,z),new Vector3(.55f,1,.1f),cream);
        for(int i=0;i<6;i++)Box("Timetable_Line",p,new Vector3(x,1.8f-i*.12f,z-.06f),new Vector3(.4f,.025f,.01f),darkStone,false);
    }
    static void Bench(Transform p,float x,float z) {
        foreach(float dx in new[]{-.7f,.7f})Box("Bench_Support",p,new Vector3(x+dx,.38f,z),new Vector3(.25f,.5f,.55f),stone);
        Box("Bench_Seat",p,new Vector3(x,.69f,z),new Vector3(2,.15f,.7f),darkStone);
    }
}
