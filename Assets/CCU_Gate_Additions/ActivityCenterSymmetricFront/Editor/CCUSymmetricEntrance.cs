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
public static class CCUSymmetricEntrance
{
    const string F="Assets/CCU_Gate_Additions/ActivityCenterSymmetricFront";
    const string ScenePath="Assets/Scenes/FirstPerson_CCU_Gate.unity";
    const string Report=F+"/SymmetricEntranceReport.txt";
    const string A="Assets/CCU_Gate_Additions/ActivityCenter/Materials/";
    const string E="Assets/CCU_Gate_Additions/EntranceRefit/Materials/";
    static Transform gate,entrance,oldCanopy,root,facade,canopy,frame;
    static Material brick,stone,pale,steel,glass,roof,paving;
    static int meshId;
    static double next;
    static CCUSymmetricEntrance(){EditorApplication.update+=Check;EditorApplication.update+=CheckFrontFinish;}
    static void CheckFrontFinish(){
        const string finishReport=F+"/FrontSeamFinishReport.txt";
        if(File.Exists(finishReport)){EditorApplication.update-=CheckFrontFinish;return;}
        if(!File.Exists(Report)||!File.ReadAllText(Report).StartsWith("COMPLETE")||EditorApplication.isCompiling||EditorApplication.isUpdating||Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode||SceneManager.GetActiveScene().path!=ScenePath)return;
        EditorApplication.update-=CheckFrontFinish;
        try{FinishFrontSeams();}catch(Exception e){File.WriteAllText(finishReport,"FAILED\n"+e);Debug.LogException(e);}
    }
    static void FinishFrontSeams(){
        var scene=SceneManager.GetActiveScene();gate=scene.GetRootGameObjects().Single(g=>g.name=="CCU_Gate_Additions").transform;
        root=gate.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="CCU_ActivityCenter_Symmetric_Entrance");
        facade=root.Find("Symmetric_Brick_Entrance_And_Side_Colonnades");entrance=gate.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="Existing_Entrance_Position_And_Direction_Locked");frame=gate.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="Flat_Lake_Facade_Building_Frame");
        var originals=scene.GetRootGameObjects().Where(g=>!g.name.StartsWith("CCU_")).ToArray();string before=Snapshot(originals),firstHash=Hash("Assets/Scenes/FirstPerson.unity");
        var doorPose=entrance.GetComponentsInChildren<Transform>().Where(t=>t.name=="Main_Entry_Door").Select(t=>t.localToWorldMatrix).ToArray();
        meshId=500;
        foreach(Transform t in facade){
            if(t.name.StartsWith("Symmetric_Brick_Front_Baked")){t.gameObject.SetActive(false);continue;}
            var filter=t.GetComponent<MeshFilter>();
            if(filter!=null&&(t.name.StartsWith("Symmetric_Upper_Brick_Wing_")||t.name.StartsWith("Recessed_Ground_Wing_"))){
                // Move the actual source face clear of the previous diagonal wall, on both sides equally.
                float offset=t.name.StartsWith("Symmetric_Upper")?-.9f:-3.6f;var mesh=filter.sharedMesh;var vertices=mesh.vertices;for(int i=0;i<vertices.Length;i++)vertices[i].z+=offset;mesh.vertices=vertices;mesh.RecalculateBounds();EditorUtility.SetDirty(mesh);AssetDatabase.SaveAssetIfDirty(mesh);
                var collider=t.GetComponent<MeshCollider>();if(collider!=null){collider.sharedMesh=null;collider.sharedMesh=mesh;}
            }
            foreach(var r in t.GetComponentsInChildren<Renderer>())r.enabled=true;
        }
        Combine(facade,"Finished_Symmetric_Brick_Front");
        // Remove only windows on the obsolete stair-side face; the flat lake face keeps its windows.
        var oldWings=frame.Find("Straight_Lake_Front_Left_And_Right_Wings");int removedWindows=0;
        foreach(Transform t in oldWings){
            if(t.name.StartsWith("Flat_Wings_Baked")){t.gameObject.SetActive(false);continue;}
            if((t.name=="Window_Stone_Frame"||t.name=="Blue_Window_Pane")&&t.localPosition.x>35&&t.localPosition.z>0&&t.localPosition.z<20){t.gameObject.SetActive(false);removedWindows++;continue;}
            foreach(var r in t.GetComponentsInChildren<Renderer>())r.enabled=true;
        }
        var replacement=Group("Existing_Wings_With_Obsolete_Front_Windows_Removed",root);replacement.SetPositionAndRotation(oldWings.position,oldWings.rotation);CombineSources(oldWings,replacement,"Clean_Existing_Wings");
        Physics.SyncTransforms();
        if(Snapshot(originals)!=before)throw new Exception("Original roots changed during seam correction");
        var doorsAfter=entrance.GetComponentsInChildren<Transform>().Where(t=>t.name=="Main_Entry_Door").Select(t=>t.localToWorldMatrix).ToArray();
        if(!doorPose.SequenceEqual(doorsAfter))throw new Exception("Door positions changed");
        float maxDifference=0;int absent=0;
        for(float x=10;x<=25;x+=3)foreach(float y in new[]{2.3f,6f,10f}){
            float[] distance=new float[2];for(int s=0;s<2;s++){var from=facade.TransformPoint(new Vector3((s==0?-1:1)*x,y,-30));var hits=Physics.RaycastAll(from,facade.forward,38).Where(h=>h.collider.transform.IsChildOf(facade)).OrderBy(h=>h.distance).ToArray();if(hits.Length==0){absent++;continue;}distance[s]=hits[0].distance;}maxDifference=Mathf.Max(maxDifference,Mathf.Abs(distance[0]-distance[1]));
        }
        if(absent!=0||maxDifference>.03f)throw new Exception("Front symmetry collision probe failed: missing="+absent+", difference="+maxDifference);
        PrefabUtility.SaveAsPrefabAsset(root.gameObject,F+"/Prefabs/Symmetric_Activity_Center_Entrance.prefab");PrefabUtility.SaveAsPrefabAsset(gate.gameObject,F+"/Prefabs/CCU_Current_Gate_And_Campus.prefab");EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        File.WriteAllText(F+"/FrontSeamFinishReport.txt","COMPLETE\nRemoved protruding obsolete window/frame pieces: "+removedWindows+"\nMirrored front wall raycast maximum difference: "+maxDifference+" m\nMissing mirrored wall probes: "+absent+"\nOriginal roots/components unchanged: True\nEntrance door world poses unchanged: True\nOriginal FirstPerson.unity unchanged: "+(Hash("Assets/Scenes/FirstPerson.unity")==firstHash)+"\nOld staircase render meshes and colliders remain inactive.\n");
        Debug.Log("CCU_SYMMETRIC_FRONT_FINISH_COMPLETE");CapturePreviews();Overview();
    }
    static void Check(){
        if(EditorApplication.timeSinceStartup<next)return;next=EditorApplication.timeSinceStartup+1;
        if(File.Exists(Report)){EditorApplication.update-=Check;return;}
        if(EditorApplication.isCompiling||EditorApplication.isUpdating||Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode||SceneManager.GetActiveScene().path!=ScenePath)return;
        EditorApplication.update-=Check;try{Build();}catch(Exception e){Directory.CreateDirectory(F);File.WriteAllText(Report,"FAILED\n"+e);Debug.LogException(e);}
    }
    static string Hash(string p){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(p))).Replace("-","");}
    static string Snapshot(IEnumerable<GameObject> gs)=>string.Join("\n",gs.SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).SelectMany(t=>new[]{EditorJsonUtility.ToJson(t.gameObject)}.Concat(t.GetComponents<Component>().Where(c=>c!=null).Select(c=>EditorJsonUtility.ToJson(c)))));
    static Transform Group(string n,Transform p){var t=new GameObject(n).transform;t.SetParent(p,false);return t;}
    static Material Old(string p)=>AssetDatabase.LoadAssetAtPath<Material>(p+".mat");
    static void Build(){
        if(Application.isPlaying)throw new Exception("Stop Play mode first.");
        var scene=SceneManager.GetActiveScene();gate=scene.GetRootGameObjects().Single(g=>g.name=="CCU_Gate_Additions").transform;
        entrance=gate.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="Existing_Entrance_Position_And_Direction_Locked");
        oldCanopy=gate.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="Independent_Entrance_Sunshade"&&t.gameObject.activeInHierarchy);
        frame=gate.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="Flat_Lake_Facade_Building_Frame");
        foreach(string d in new[]{"Materials","Meshes","Prefabs","Backups"})Directory.CreateDirectory(F+"/"+d);
        if(!EditorSceneManager.SaveScene(scene,F+"/Backups/Before_Symmetric_Entrance.unity",true))throw new Exception("Backup failed");
        var originals=scene.GetRootGameObjects().Where(g=>!g.name.StartsWith("CCU_")).ToArray();var originalSnapshot=Snapshot(originals);
        string originalHash=Hash("Assets/Scenes/FirstPerson.unity");
        var hashes=Directory.GetFiles("Assets","*",SearchOption.AllDirectories).Concat(Directory.GetFiles("ProjectSettings","*",SearchOption.AllDirectories)).Concat(Directory.GetFiles("Packages","*",SearchOption.TopDirectoryOnly)).Where(p=>!p.Replace('\\','/').StartsWith(F+"/")&&p.Replace('\\','/')!=ScenePath&&p.Replace('\\','/')!=ScenePath+".meta").ToDictionary(p=>p,Hash);
        var doors=entrance.GetComponentsInChildren<Transform>().Where(t=>t.name=="Main_Entry_Door").ToArray();var doorPose=doors.Select(t=>t.localToWorldMatrix).ToArray();
        var lakeParts=new[]{frame.Find("Flat_Open_Lake_Facade_And_Courtyard").gameObject,frame.Find("Large_Pale_Glass_Roof_With_Sheared_Plan").gameObject};string lakeSnapshot=Snapshot(lakeParts);
        SetupMaterials();root=Group("CCU_ActivityCenter_Symmetric_Entrance",gate);root.position=Vector3.zero;
        facade=Group("Symmetric_Brick_Entrance_And_Side_Colonnades",root);facade.SetPositionAndRotation(entrance.position,entrance.rotation);
        BuildFacade();BuildSunshade();RemoveStairAndKeepBicycles();
        Physics.SyncTransforms();
        if(Snapshot(originals)!=originalSnapshot)throw new Exception("Original scene objects changed");
        if(Snapshot(lakeParts)!=lakeSnapshot)throw new Exception("Lake facade or main roof changed");
        bool doorsSame=doors.Length==4&&doors.Where((d,i)=>d.localToWorldMatrix!=doorPose[i]).Count()==0;
        if(!doorsSame)throw new Exception("Entrance door transforms changed");
        int missing=root.GetComponentsInChildren<Renderer>().Count(r=>r.enabled&&r.sharedMaterials.Any(m=>m==null||m.shader==null||m.shader.name=="Hidden/InternalErrorShader"));
        if(missing>0)throw new Exception("Missing material");
        var sceneTransforms=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).ToArray();
        int activeSteps=sceneTransforms.Count(t=>t.gameObject.activeInHierarchy&&(t.name=="External_Stair_Tread"||t.name=="Stair_Upper_Landing"||t.name=="Stair_Continuous_Handrail"));
        if(activeSteps!=0)throw new Exception("Stair source objects remain active");
        int missingScripts=sceneTransforms.Where(t=>t.gameObject.activeInHierarchy).Sum(t=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));
        if(missingScripts!=0)throw new Exception("Missing script");
        int blockers=0;foreach(float x in new[]{-9.5f,-4.5f,4.5f,9.5f})for(float z=380;z<452;z+=2)if(Physics.RaycastAll(new Vector3(x,30,z),Vector3.down,40).Any(h=>h.point.y>.21f))blockers++;
        if(blockers!=0)throw new Exception("Road/cycle obstruction");
        PrefabUtility.SaveAsPrefabAsset(root.gameObject,F+"/Prefabs/Symmetric_Activity_Center_Entrance.prefab");
        PrefabUtility.SaveAsPrefabAsset(gate.gameObject,F+"/Prefabs/CCU_Current_Gate_And_Campus.prefab");
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        var changed=hashes.Where(k=>!File.Exists(k.Key)||Hash(k.Key)!=k.Value).Select(k=>k.Key).ToArray();
        File.WriteAllText(Report,"COMPLETE\nScene: "+ScenePath+"\nBackup: "+F+"/Backups/Before_Symmetric_Entrance.unity\nOriginal roots and components unchanged: True\nOriginal FirstPerson.unity unchanged: "+(Hash("Assets/Scenes/FirstPerson.unity")==originalHash)+"\nExisting asset/settings/package files changed: "+changed.Length+"\n"+string.Join("\n",changed)+"\nEntrance doors at identical positions and headings: "+doorsSame+"\nLake facade and main roof unchanged: True\nMissing materials: "+missing+"\nMissing scripts: "+missingScripts+"\nRoad/cycle obstructions: "+blockers+"\nActive exterior stair treads/landing/handrails: "+activeSteps+"\n\nChanges: symmetric splayed brick wings with matching colonnades; solid brick above and beside a limited central window; existing entry doors and entrance name retained; smaller centered information screen; independently supported 4-column canopy with green triangulated steel structure; exterior stair removed from rendered mesh and colliders, bicycle parking retained.\nNo external downloads or runtime scripts.\n");
        Debug.Log("CCU_SYMMETRIC_ENTRANCE_COMPLETE");CapturePreviews();Overview();
    }
    static void SetupMaterials(){
        brick=new Material(Old(A+"Activity_Center_Warm_Brick")){name="Entrance_Warm_Pink_Brick"};brick.SetColor("_BaseColor",new Color(1.14f,1.02f,.99f));brick.SetTextureScale("_BaseMap",new Vector2(.14f,.14f));AssetDatabase.CreateAsset(brick,F+"/Materials/Entrance_Warm_Pink_Brick.mat");
        steel=new Material(Old(E+"Dark_Gate_Metal")){name="Canopy_Green_Steel"};steel.SetColor("_BaseColor",new Color(.16f,.24f,.20f));AssetDatabase.CreateAsset(steel,F+"/Materials/Canopy_Green_Steel.mat");
        stone=Old(E+"Granite_Gate_Gray");pale=Old(E+"Pale_Granite_Columns");glass=Old(A+"Atrium_Blue_Glass");roof=Old(A+"Pale_Green_Canopy_Glass");paving=Old(E+"Gray_Stone_Slabs");
    }
    static GameObject Prim(string n,Transform p,PrimitiveType type,Vector3 pos,Vector3 size,Material m,bool collision=false){var g=GameObject.CreatePrimitive(type);g.name=n;g.transform.SetParent(p,false);g.transform.localPosition=pos;g.transform.localScale=size;g.GetComponent<Renderer>().sharedMaterial=m;if(!collision)UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());return g;}
    static GameObject Box(string n,Transform p,Vector3 pos,Vector3 size,Material m,bool c=false)=>Prim(n,p,PrimitiveType.Cube,pos,size,m,c);
    static void Cyl(string n,Transform p,Vector3 pos,float d,float h,Material m,bool c=false)=>Prim(n,p,PrimitiveType.Cylinder,pos,new Vector3(d,h/2,d),m,c);
    static void Beam(string n,Transform p,Vector3 a,Vector3 b,float w,float d,Material m){var g=Box(n,p,(a+b)/2,new Vector3(w,Vector3.Distance(a,b),d),m);g.transform.localRotation=Quaternion.FromToRotation(Vector3.up,(b-a).normalized);}
    static GameObject MeshObject(string name,Transform p,List<Vector3> vertices,List<int> triangles,List<Vector2> uvs,Material material,bool collide=false){var mesh=new Mesh{name=name,indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.SetUVs(0,uvs);mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,F+"/Meshes/"+(meshId++).ToString("D3")+"_"+name+".asset");var g=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(p,false);g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<Renderer>().sharedMaterial=material;if(collide)g.AddComponent<MeshCollider>().sharedMesh=mesh;return g;}
    static void Quad(string name,Transform p,Vector3 a,Vector3 b,Vector3 c,Vector3 d,Material material){var v=new List<Vector3>{a,b,c,d};var t=Vector3.Cross(b-a,c-a).y>=0?new List<int>{0,1,2,0,2,3}:new List<int>{0,2,1,0,3,2};MeshObject(name,p,v,t,v.Select(q=>new Vector2(q.x,q.z)).ToList(),material);}
    static void BrickBlock(string name,Transform p,Vector2[] poly,float bottom,float top){
        float area=0;for(int i=0;i<poly.Length;i++){var a=poly[i];var b=poly[(i+1)%poly.Length];area+=a.x*b.y-b.x*a.y;}if(area<0)Array.Reverse(poly);
        var v=poly.Select(q=>new Vector3(q.x,top,q.y)).ToList();var uv=poly.ToList();var tri=new List<int>();for(int i=1;i<poly.Length-1;i++)tri.AddRange(new[]{0,i+1,i});
        for(int i=0;i<poly.Length;i++){var a=poly[i];var b=poly[(i+1)%poly.Length];int n=v.Count;v.AddRange(new[]{new Vector3(a.x,bottom,a.y),new Vector3(b.x,bottom,b.y),new Vector3(b.x,top,b.y),new Vector3(a.x,top,a.y)});tri.AddRange(new[]{n,n+2,n+1,n,n+3,n+2});float l=Vector2.Distance(a,b);uv.AddRange(new[]{new Vector2(0,bottom),new Vector2(l,bottom),new Vector2(l,top),new Vector2(0,top)});}
        MeshObject(name,p,v,tri,uv,brick,true);
    }
    static void BrickRect(string name,float xl,float xr,float za,float zb,float bottom,float top)=>BrickBlock(name,facade,new[]{new Vector2(xl,za),new Vector2(xr,za),new Vector2(xr,zb),new Vector2(xl,zb)},bottom,top);
    static void BuildFacade(){
        foreach(Transform t in entrance)if(t.name=="Recessed_Entry_Glass_Facade"||t.name=="Front_Atrium_Steel_Post"||t.name=="Front_Atrium_Crossbar")t.gameObject.SetActive(false);
        // Door leaves, handles and entrance fascia remain at their existing world poses.
        foreach(Transform t in entrance){if(t.name=="Entrance_Screen_Frame"){t.localPosition=new Vector3(0,6.2f,-12.28f);t.localScale=new Vector3(4.6f,2.8f,.3f);}if(t.name=="Entrance_Information_Screen"){t.localPosition=new Vector3(0,6.2f,-12.45f);t.localScale=new Vector3(4.3f,2.5f,1);}}
        BrickRect("Solid_Brick_Above_Central_Window",-8,8,-11.98f,-7.2f,9.3f,13.3f);
        foreach(int s in new[]{-1,1}){
            float xa=s<0?-8:6,xb=s<0?-6:8;BrickRect("Symmetric_Central_Brick_Jamb",xa,xb,-12,-7.2f,4.5f,9.3f);
            xa=s<0?-8:5.55f;xb=s<0?-5.55f:8;BrickRect("Entry_Ground_Stone_Recess_Sides",xa,xb,-11.9f,-8,.2f,3.45f);
            var a=new Vector2(s*8,-12.15f);var b=new Vector2(s*27,-2.15f);
            BrickBlock("Symmetric_Upper_Brick_Wing_"+s,facade,new[]{a,b,b+new Vector2(0,6),a+new Vector2(0,6)},4.65f,13.3f);
            BrickBlock("Recessed_Ground_Wing_"+s,facade,new[]{a+new Vector2(0,2.7f),b+new Vector2(0,2.7f),b+new Vector2(0,6),a+new Vector2(0,6)},.2f,4.6f);
            var p=Group("Matching_Side_Colonnade_"+s,facade);Vector3 start=new Vector3(s*8,4.5f,-13.15f),end=new Vector3(s*27,4.5f,-3.15f);
            var slab=Box("Side_Portico_Stone_Roof",p,(start+end)/2,new Vector3(2.7f,.45f,Vector3.Distance(start,end)+1.5f),stone,true);slab.transform.localRotation=Quaternion.LookRotation(end-start);
            for(int i=0;i<=5;i++){var q=Vector3.Lerp(start,end,i/5f);Cyl("Matched_Round_Portico_Column",p,new Vector3(q.x,2.35f,q.z),.65f,4.25f,pale,true);Cyl("Portico_Column_Base",p,new Vector3(q.x,.32f,q.z),.86f,.3f,stone);}
            var q0=new Vector3(s*7.6f,.18f,-14.3f);var q1=new Vector3(s*28,.18f,-3.6f);Quad("Portico_Floor",p,q0,q1,q1+Vector3.forward*4.4f,q0+Vector3.forward*4.4f,paving);
        }
        Box("Limited_Central_Upper_Window",facade,new Vector3(0,6.9f,-12.04f),new Vector3(11.95f,4.8f,.10f),glass);
        foreach(float x in new[]{-6f,-3,0,3,6})Beam("Central_Window_Mullion",facade,new Vector3(x,4.5f,-12.12f),new Vector3(x,9.3f,-12.12f),.075f,.07f,steel);
        foreach(float y in new[]{4.5f,5.5f,8.4f,9.3f})Beam("Central_Window_Horizontal_Frame",facade,new Vector3(-6,y,-12.12f),new Vector3(6,y,-12.12f),.075f,.07f,steel);
        Box("Solid_Concrete_Entry_Lintel",facade,new Vector3(0,4.0f,-11.96f),new Vector3(16,.95f,.45f),stone);
        foreach(int s in new[]{-1,1})Cyl("Symmetric_Entry_Recess_Stone_Column",facade,new Vector3(s*7.7f,2.1f,-12.45f),.72f,3.85f,pale,true);
        Combine(facade,"Symmetric_Brick_Front_Baked");
    }
    static float CanopyY(float z)=>Mathf.Lerp(8.9f,10.8f,(-z-15.5f)/9.5f);
    static void BuildSunshade(){
        canopy=Group("Independent_Four_Column_Green_Truss_Sunshade",root);canopy.SetPositionAndRotation(oldCanopy.position,oldCanopy.rotation);
        oldCanopy.gameObject.SetActive(false);
        for(int i=0;i<8;i++){float x=-16+i*4;Quad("Pale_Sunshade_Panel",canopy,new Vector3(x,8.9f,-15.5f),new Vector3(x,10.8f,-25),new Vector3(x+4,10.8f,-25),new Vector3(x+4,8.9f,-15.5f),roof);}
        for(float x=-16;x<=16;x+=4){Beam("Sunshade_Long_Top_Chord",canopy,new Vector3(x,8.87f,-15.5f),new Vector3(x,10.77f,-25),.16f,.16f,steel);Beam("Sunshade_Long_Lower_Chord",canopy,new Vector3(x,7.95f,-15.5f),new Vector3(x,9.85f,-25),.10f,.10f,steel);
            for(int i=0;i<4;i++){float za=-15.5f-i*9.5f/4,zb=za-9.5f/4;Beam("Canopy_Long_Triangulated_Web",canopy,new Vector3(x,CanopyY(za)-.05f,za),new Vector3(x,CanopyY(zb)-.95f,zb),.065f,.065f,steel);Beam("Canopy_Reverse_Triangulated_Web",canopy,new Vector3(x,CanopyY(za)-.95f,za),new Vector3(x,CanopyY(zb)-.05f,zb),.065f,.065f,steel);}}
        for(int row=0;row<=6;row++){float z=-15.5f-row*9.5f/6,y=CanopyY(z);Beam("Sunshade_Transverse_Top_Chord",canopy,new Vector3(-16,y-.05f,z),new Vector3(16,y-.05f,z),.14f,.14f,steel);if(row%2==0){Beam("Sunshade_Transverse_Lower_Chord",canopy,new Vector3(-16,y-1,z),new Vector3(16,y-1,z),.1f,.1f,steel);for(float x=-16;x<16;x+=4){Beam("Transverse_Truss_V_Left",canopy,new Vector3(x,y-.05f,z),new Vector3(x+2,y-1,z),.07f,.07f,steel);Beam("Transverse_Truss_V_Right",canopy,new Vector3(x+2,y-1,z),new Vector3(x+4,y-.05f,z),.07f,.07f,steel);}}}
        foreach(int side in new[]{-1,1})foreach(bool front in new[]{true,false}){float x=side*(front?13:10.3f),z=front?-23.2f:-16.2f,h=CanopyY(z)-1.02f;Cyl(front?"Tall_Front_Canopy_Column":"Rear_Canopy_Column",canopy,new Vector3(x,.18f+h/2,z),front?1.25f:1.05f,h,pale,true);Cyl("Sunshade_Column_Foot",canopy,new Vector3(x,.32f,z),front?1.48f:1.28f,.32f,stone,true);}
        Combine(canopy,"Green_Sunshade_Baked");
    }
    static void RemoveStairAndKeepBicycles(){
        var old=frame.Find("Long_Side_Stair_And_Bicycle_Parking");if(old==null)throw new Exception("Side stair group missing");
        foreach(Transform t in old){if(t.name.StartsWith("Side_Stair_And_Bicycle_Area_Baked")||t.name.StartsWith("Stair_")||t.name=="External_Stair_Tread")t.gameObject.SetActive(false);else foreach(var r in t.GetComponentsInChildren<Renderer>(true))r.enabled=true;}
        var kept=Group("Side_Bicycle_Parking_Without_Exterior_Stair",root);kept.SetPositionAndRotation(old.position,old.rotation);
        CombineSources(old,kept,"Retained_Bicycles_And_Paving");
    }
    static void Combine(Transform p,string prefix)=>CombineSources(p,p,prefix);
    static void CombineSources(Transform source,Transform target,string prefix){var meshes=source.GetComponentsInChildren<MeshFilter>().Where(m=>m.gameObject.activeInHierarchy&&m.sharedMesh!=null&&m.GetComponent<Renderer>()!=null&&m.GetComponent<Renderer>().enabled).ToArray();int i=0;foreach(var group in meshes.GroupBy(m=>m.GetComponent<Renderer>().sharedMaterial)){var mesh=new Mesh{name=prefix+"_"+i,indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};mesh.CombineMeshes(group.Select(m=>new CombineInstance{mesh=m.sharedMesh,transform=target.worldToLocalMatrix*m.transform.localToWorldMatrix}).ToArray(),true,true);mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,F+"/Meshes/"+(meshId++).ToString("D3")+"_"+prefix+"_"+i+".asset");var go=new GameObject(prefix+"_"+i,typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(target,false);go.GetComponent<MeshFilter>().sharedMesh=mesh;go.GetComponent<Renderer>().sharedMaterial=group.Key;i++;}foreach(var m in meshes)m.GetComponent<Renderer>().enabled=false;}
    static void CapturePreviews(){var output=Path.GetFullPath("outputs/CCUSymmetricEntrancePreview");Directory.CreateDirectory(output);Capture(output+"/symmetric-brick-entrance.png",entrance.TransformPoint(new Vector3(0,5,-58)),entrance.TransformPoint(new Vector3(0,6,-12)),58);Capture(output+"/canopy-truss-and-central-window.png",entrance.TransformPoint(new Vector3(0,2.8f,-33)),entrance.TransformPoint(new Vector3(0,6,-12)),69);Capture(output+"/side-with-stair-removed.png",entrance.TransformPoint(new Vector3(-47,20,-22)),entrance.TransformPoint(new Vector3(-6,5,2)),63);Capture(output+"/lake-facade-retained.png",frame.TransformPoint(new Vector3(0,20,-83)),frame.TransformPoint(new Vector3(0,7,7)),58);}
    [MenuItem("Tools/CCU/Views/Symmetric activity center entrance")]
    public static void Overview(){var ent=GameObject.Find("CCU_ActivityCenter_Symmetric_Entrance")?.transform.Find("Symmetric_Brick_Entrance_And_Side_Colonnades");if(ent==null)return;var v=SceneView.lastActiveSceneView;if(v==null)return;Selection.activeObject=null;v.in2DMode=false;v.orthographic=false;var target=ent.TransformPoint(new Vector3(0,6,-12));var pos=ent.TransformPoint(new Vector3(0,6,-57));v.LookAtDirect(target,Quaternion.LookRotation(target-pos),38);v.Repaint();}
    static void Capture(string path,Vector3 pos,Vector3 target,float fov){var go=new GameObject("CCU_Front_Preview_Camera"){hideFlags=HideFlags.HideAndDontSave};var c=go.AddComponent<Camera>();c.enabled=false;c.clearFlags=CameraClearFlags.Skybox;c.fieldOfView=fov;c.nearClipPlane=.15f;c.farClipPlane=1500;var data=go.AddComponent<UniversalAdditionalCameraData>();data.renderShadows=true;data.renderPostProcessing=false;go.transform.position=pos;go.transform.LookAt(target);var rt=new RenderTexture(1600,1000,24);rt.Create();c.targetTexture=rt;c.aspect=1.6f;var previous=RenderTexture.active;Texture2D tex=null;try{c.Render();RenderTexture.active=rt;tex=new Texture2D(1600,1000,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1600,1000),0,0);tex.Apply();File.WriteAllBytes(path,tex.EncodeToPNG());}finally{RenderTexture.active=previous;c.targetTexture=null;rt.Release();UnityEngine.Object.DestroyImmediate(rt);if(tex!=null)UnityEngine.Object.DestroyImmediate(tex);UnityEngine.Object.DestroyImmediate(go);}}
}
