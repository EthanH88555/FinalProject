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
public static class CCUGateGardenJunction
{
    const string F="Assets/CCU_Gate_Additions", S="Assets/Scenes/FirstPerson_CCU_Gate.unity";
    static Material road, tile, white, yellow, curb;
    static CCUGateGardenJunction(){EditorApplication.delayCall+=Run;}
    static void Run(){
        if(File.Exists(F+"/GardenJunctionReport.txt"))return;
        if(EditorApplication.isCompiling||EditorApplication.isUpdating){EditorApplication.delayCall+=Run;return;}
        if(Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode||SceneManager.GetActiveScene().path!=S)return;
        try{Build();}catch(Exception e){File.WriteAllText(F+"/GardenJunctionReport.txt","FAILED: "+e);Debug.LogException(e);}
    }
    static string Hash(string p){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(p)));}
    static string Snapshot(GameObject[] gs)=>string.Join("\n",gs.SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).SelectMany(t=>new[]{EditorJsonUtility.ToJson(t.gameObject)}.Concat(t.GetComponents<Component>().Where(c=>c!=null).Select(c=>EditorJsonUtility.ToJson(c)))));
    static Material M(string n)=>AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/"+n+".mat");
    static Transform Group(string n,Transform p){var t=new GameObject(n).transform;t.SetParent(p,false);return t;}
    static GameObject Box(Transform p,string n,Vector3 pos,Vector3 scale,Material m,bool solid=true){var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name=n;g.transform.SetParent(p,false);g.transform.localPosition=pos;g.transform.localScale=scale;g.GetComponent<Renderer>().sharedMaterial=m;if(!solid)UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());return g;}
    static void Build(){
        var scene=SceneManager.GetActiveScene();var root=scene.GetRootGameObjects().Single(g=>g.name=="CCU_Gate_Additions").transform;
        var orig=scene.GetRootGameObjects().Where(g=>g!=root.gameObject).ToArray();var before=Snapshot(orig);
        var files=Directory.GetFiles("Assets","*",SearchOption.AllDirectories).Where(p=>!p.Replace('\\','/').StartsWith(F)&&p.Replace('\\','/')!=S&&p.Replace('\\','/')!=S+".meta").ToDictionary(p=>p,Hash);
        var newArea=new Bounds(new Vector3(0,7,117),new Vector3(132,14,33));
        var overlap=orig.Where(g=>g.name!="Ground"&&g.name!="HUD").SelectMany(g=>g.GetComponentsInChildren<Renderer>(true)).Where(r=>r.enabled&&r.gameObject.activeInHierarchy&&r.bounds.Intersects(newArea)).Select(r=>r.name).ToArray();
        if(overlap.Length>0)throw new Exception("Original map geometry in new intersection: "+string.Join(",",overlap));
        EditorSceneManager.SaveScene(scene,F+"/Backups/Before_Garden_Junction.unity",true);
        road=M("Asphalt");tile=M("Sidewalk");white=M("LineWhite");yellow=M("LineYellow");curb=M("Curb");
        var campus=root.Find("Campus_Entrance_Layout");
        // Advance the newly built campus only, making space beyond the old road end.
        root.position+=Vector3.forward*32;
        foreach(var r in root.GetComponentsInChildren<Renderer>(true))if(r.sharedMaterials.Any(m=>m!=null&&m.name=="Campus_Asphalt"))r.sharedMaterial=road;
        int removed=0;
        foreach(var t in root.GetComponentsInChildren<TextMesh>(true)){var board=root.GetComponentsInChildren<Transform>(true).FirstOrDefault(b=>b.name=="Signboard"&&Vector3.Distance(b.position,t.transform.position+Vector3.forward*.04f)<.1f);if(board!=null)UnityEngine.Object.DestroyImmediate(board.gameObject);UnityEngine.Object.DestroyImmediate(t.gameObject);removed++;}
        var detail=Group("Garden_Paving_And_New_Signal_Junction",root);detail.position=Vector3.zero;
        Box(detail,"Campus_Ground_Extension_Beyond_Old_Map",new Vector3(0,-.1f,220),new Vector3(130,.2f,40),M("Grass"));
        // A 14 m wide cross street connects the old main road to the garden approach.
        Box(detail,"Main_Road_Extension",new Vector3(0,.01f,116),new Vector3(19.5f,.02f,32),road);
        Box(detail,"New_Left_Right_Cross_Street",new Vector3(0,.012f,116),new Vector3(130,.02f,14),road);
        for(int side=-1;side<=1;side+=2){
            Box(detail,"Cross_Street_Sidewalk",new Vector3(side*39,.075f,125.8f),new Vector3(52,.15f,4),tile);
            Box(detail,"Cross_Street_Sidewalk",new Vector3(side*39,.075f,106.2f),new Vector3(52,.15f,4),tile);
            Box(detail,"Cross_Street_Kerb",new Vector3(side*39,.08f,123.7f),new Vector3(52,.16f,.2f),curb);
            Box(detail,"Cross_Street_Kerb",new Vector3(side*39,.08f,108.3f),new Vector3(52,.16f,.2f),curb);
            for(int i=0;i<7;i++){
                Box(detail,"Crosswalk_Main",new Vector3(-8.5f+i*2.8f,.04f,116+side*9.5f),new Vector3(1.2f,.012f,3),white,false);
                Box(detail,"Crosswalk_Side",new Vector3(side*13,.04f,110+i*1.8f),new Vector3(3,.012f,.9f),white,false);
            }
            Box(detail,"Main_Stop_Line",new Vector3(side>0?-5:5,.04f,116+side*12),new Vector3(8,.012f,.3f),white,false);
            Box(detail,"Cross_Stop_Line",new Vector3(side*16,.04f,116+(side>0?3.5f:-3.5f)),new Vector3(.3f,.012f,6),white,false);
            // The west approach is painted by ShennongShopsBuilder.W4TrafficPaint.
            if(side>0)
                for(float x=20.5f;x+2f<=63.5f;x+=10)Box(detail,"Cross_Centre_Dash",new Vector3(x,.04f,116),new Vector3(4,.012f,.12f),yellow,false); // 4 m dash, 6 m gap
        }
        // Tile surfaces follow the circular garden and connect to both covered exits.
        Ring(detail,"Garden_Inner_Pedestrian_Ring",0,148,9.5f,10,11,11.5f,.15f,tile,true);
        Ring(detail,"Garden_Outer_Pedestrian_Ring",0,148,16.5f,16,20.5f,20,.15f,tile,true);
        foreach(int side in new[]{-1,1}){
            Box(detail,"Paving_To_Guardhouse",new Vector3(side*23,.075f,159),new Vector3(7,.15f,20),tile);
            Box(detail,"Approach_Pedestrian_Link",new Vector3(side*12,.075f,131),new Vector3(4,.15f,7),tile);
        }
        // Update only generated pedestrian slabs to matching tile material.
        foreach(var r in campus.GetComponentsInChildren<Renderer>(true))if(r.name.Contains("Pavement")||r.name.Contains("Sidewalk"))r.sharedMaterial=tile;
        var signalsSource=orig.SelectMany(g=>g.GetComponentsInChildren<TrafficLightController>(true)).FirstOrDefault();
        if(signalsSource==null)throw new Exception("No original signal controller found.");
        var signals=UnityEngine.Object.Instantiate(signalsSource.gameObject,detail);signals.name="New_Junction_Operating_TrafficLights";signals.transform.position=new Vector3(0,0,116);
        foreach(Transform signal in signals.transform){var p=signal.localPosition;if(signal.name.Contains("Eastbound"))p.z=-8.3f;if(signal.name.Contains("Westbound"))p.z=8.3f;if(signal.name.Contains("Northbound"))p.z=12.5f;if(signal.name.Contains("Southbound"))p.z=-12.5f;signal.localPosition=p;}
        // Ensure copied signals do not control any renderer from the old intersection.
        var so=new SerializedObject(signals.GetComponent<TrafficLightController>());var prop=so.GetIterator();while(prop.NextVisible(true)){if(prop.propertyType==SerializedPropertyType.ObjectReference&&prop.objectReferenceValue is Renderer rr&&!rr.transform.IsChildOf(signals.transform))throw new Exception("Copied signal references original map.");}
        Flowers(detail);
        if(Snapshot(orig)!=before)throw new Exception("Original component snapshot changed.");
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        var changed=files.Where(f=>Hash(f.Key)!=f.Value).Select(f=>f.Key).ToArray();
        File.WriteAllText(F+"/GardenJunctionReport.txt","COMPLETE\nOriginal map objects/components unchanged\nExisting asset file changes: "+changed.Length+"\n"+string.Join("\n",changed)+"\nFloating text removed: "+removed+"\nRoad material: Assets/Materials/Asphalt.mat\nNew intersection centre: (0,0,116); campus additions moved +32 north\nNew signals use copied original TrafficLightController with internal-only renderer references.\nFlower heads: 1380 combined in four meshes.\n");
        Selection.activeGameObject=detail.gameObject;var view=SceneView.lastActiveSceneView;if(view!=null){view.in2DMode=false;view.LookAt(new Vector3(0,1,142),Quaternion.Euler(48,0,0),68,false,true);}Debug.Log("CCU_GARDEN_JUNCTION_COMPLETE");
    }
    static void Ring(Transform p,string n,float x,float z,float ix,float iz,float ox,float oz,float y,Material m,bool collision){
        const int N=96;var v=new Vector3[(N+1)*2];var uv=new Vector2[v.Length];var tri=new int[N*6];
        for(int i=0;i<=N;i++){float a=i*Mathf.PI*2/N;v[i*2]=new Vector3(x+Mathf.Cos(a)*ix,y,z+Mathf.Sin(a)*iz);v[i*2+1]=new Vector3(x+Mathf.Cos(a)*ox,y,z+Mathf.Sin(a)*oz);for(int j=0;j<2;j++)uv[i*2+j]=new Vector2(v[i*2+j].x,v[i*2+j].z);if(i<N){if(n.Contains("Outer")&&Mathf.Abs(Mathf.Cos(a+Mathf.PI/N))<.62f)continue;int b=i*2,k=i*6;tri[k]=b;tri[k+1]=b+2;tri[k+2]=b+1;tri[k+3]=b+1;tri[k+4]=b+2;tri[k+5]=b+3;}}
        var mesh=new Mesh{name=n,vertices=v,triangles=tri,uv=uv};mesh.RecalculateNormals();AssetDatabase.CreateAsset(mesh,F+"/Meshes/"+n+".asset");var g=new GameObject(n,typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(p,false);g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<Renderer>().sharedMaterial=m;if(collision)g.AddComponent<MeshCollider>().sharedMesh=mesh;
    }
    // Low-poly UV sphere (radius 0.5, 10 longitude segments x 6 latitude rings, 66 verts) replacing the 515-vert built-in sphere.
    public static Mesh LowPolySphere(int lon=10,int rings=6){
        int cols=lon+1;var v=new Vector3[rings*cols];var n=new Vector3[v.Length];var uv=new Vector2[v.Length];var tri=new List<int>((rings-1)*lon*6);
        for(int i=0;i<rings;i++){float th=Mathf.PI*i/(rings-1),st=Mathf.Sin(th),ct=Mathf.Cos(th);for(int j=0;j<=lon;j++){float ph=Mathf.PI*2f*j/lon;int k=i*cols+j;var dir=new Vector3(st*Mathf.Cos(ph),ct,st*Mathf.Sin(ph));n[k]=dir;v[k]=dir*.5f;uv[k]=new Vector2((float)j/lon,1f-(float)i/(rings-1));}}
        for(int i=0;i<rings-1;i++)for(int j=0;j<lon;j++){int a=i*cols+j,b=a+cols,c=a+1,d=b+1;if(i>0){tri.Add(a);tri.Add(c);tri.Add(b);}if(i<rings-2){tri.Add(c);tri.Add(d);tri.Add(b);}}
        var m=new Mesh{name="LowPolySphere",vertices=v,normals=n,uv=uv,triangles=tri.ToArray()};m.RecalculateBounds();return m;
    }
    static List<CombineInstance> FlowerPieces(Mesh sphere,System.Random rand){
        var pieces=new List<CombineInstance>(345);
        for(int i=0;i<115;i++){
            double a=rand.NextDouble()*Math.PI*2;float radius=6.4f+(float)rand.NextDouble()*1.5f;float x=Mathf.Cos((float)a)*radius;float z=148+Mathf.Sin((float)a)*(radius+.5f);
            for(int petal=0;petal<3;petal++){float pa=petal*Mathf.PI*2/3;var pos=new Vector3(x+Mathf.Cos(pa)*.13f,.52f+(float)rand.NextDouble()*.18f,z+Mathf.Sin(pa)*.13f);pieces.Add(new CombineInstance{mesh=sphere,transform=Matrix4x4.TRS(pos,Quaternion.identity,new Vector3(.22f,.16f,.22f))});}
        }
        return pieces;
    }
    static void Flowers(Transform p){
        var garden=Group("Abundant_Garden_Flowers",p);var sphere=LowPolySphere();
        try{
            string[] colors={"#D83D45","#FFBB38","#F185AF","#E9E2BC"};var rand=new System.Random(76);
            for(int c=0;c<4;c++){
                var pieces=FlowerPieces(sphere,rand);
                var mesh=new Mesh{name="Flower_Bed_"+c,indexFormat=pieces.Count*sphere.vertexCount<65535?UnityEngine.Rendering.IndexFormat.UInt16:UnityEngine.Rendering.IndexFormat.UInt32};mesh.CombineMeshes(pieces.ToArray(),true,true);AssetDatabase.CreateAsset(mesh,F+"/Meshes/Flower_Bed_"+c+".asset");ColorUtility.TryParseHtmlString(colors[c],out var color);var mat=new Material(Shader.Find("Universal Render Pipeline/Lit"));mat.SetColor("_BaseColor",color);AssetDatabase.CreateAsset(mat,F+"/Materials/Flower_Colour_"+c+".mat");
                var go=new GameObject("Flower_Clusters_"+c,typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(garden,false);go.GetComponent<MeshFilter>().sharedMesh=mesh;go.GetComponent<Renderer>().sharedMaterial=mat;
            }
        }finally{UnityEngine.Object.DestroyImmediate(sphere);}
    }
    [MenuItem("Tools/效能/重建花圃網格（低面數）")]
    public static void RebuildFlowerMeshesOnly(){
        if(Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode){Debug.LogWarning("Cannot rebuild flower meshes while playing.");return;}
        var sphere=LowPolySphere();
        try{
            var rand=new System.Random(76);
            for(int c=0;c<4;c++){
                var pieces=FlowerPieces(sphere,rand);var path=F+"/Meshes/Flower_Bed_"+c+".asset";var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if(mesh==null){Debug.LogWarning("Missing flower mesh asset: "+path);continue;}
                mesh.Clear();mesh.indexFormat=pieces.Count*sphere.vertexCount<65535?UnityEngine.Rendering.IndexFormat.UInt16:UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.CombineMeshes(pieces.ToArray(),true,true);EditorUtility.SetDirty(mesh);
                Debug.Log("Flower_Bed_"+c+": "+mesh.vertexCount+" vertices ("+mesh.indexFormat+")");
            }
            AssetDatabase.SaveAssets();
        }finally{UnityEngine.Object.DestroyImmediate(sphere);}
    }
}
