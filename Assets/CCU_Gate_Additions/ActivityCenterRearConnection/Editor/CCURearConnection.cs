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
public static class CCURearConnection
{
    const string F="Assets/CCU_Gate_Additions/ActivityCenterRearConnection";
    const string ScenePath="Assets/Scenes/FirstPerson_CCU_Gate.unity";
    const string Report=F+"/RearConnectionAndBusStopReport.txt";
    static Transform gate,frame,rear,bus,root,link,entrance;
    static Material brick,pale,stone,dark,metal,glass,paving,grass;
    static int meshId;static double next;
    static CCURearConnection(){EditorApplication.update+=Check;EditorApplication.update+=CheckCornerFinish;}
    static void CheckCornerFinish(){
        if(File.Exists(F+"/CornerFinishReport.txt")){EditorApplication.update-=CheckCornerFinish;return;}
        if(!File.Exists(Report)||!File.ReadAllText(Report).StartsWith("COMPLETE")||EditorApplication.isCompiling||EditorApplication.isUpdating||Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode||SceneManager.GetActiveScene().path!=ScenePath)return;
        EditorApplication.update-=CheckCornerFinish;try{FinishCorner();}catch(Exception e){File.WriteAllText(F+"/CornerFinishReport.txt","FAILED\n"+e);Debug.LogException(e);}
    }
    static void FinishCorner(){
        var scene=SceneManager.GetActiveScene();gate=scene.GetRootGameObjects().Single(g=>g.name=="CCU_Gate_Additions").transform;var all=gate.GetComponentsInChildren<Transform>(true);root=all.Single(t=>t.name=="CCU_ActivityCenter_Rear_Link_And_Lakeside_Stop");frame=all.Single(t=>t.name=="Flat_Lake_Facade_Building_Frame");entrance=all.Single(t=>t.name=="Existing_Entrance_Position_And_Direction_Locked");
        var originals=scene.GetRootGameObjects().Where(g=>!g.name.StartsWith("CCU_")).ToArray();string snapshot=Snapshot(originals),firstHash=Hash("Assets/Scenes/FirstPerson.unity");meshId=800;
        brick=AssetDatabase.LoadAssetAtPath<Material>(F+"/Materials/Rear_Connecting_Wing_Brick.mat");pale=Mat("Assets/CCU_Gate_Additions/EntranceRefit","Pale_Granite_Columns");
        var p=Group("Main_Block_Chamfer_Transition_Infill",root);p.SetPositionAndRotation(frame.position,frame.rotation);
        Vector2[] poly={new Vector2(-34,28.65f),new Vector2(-26.7f,34.12f),new Vector2(-34,34.12f)};
        var vertices=poly.Select(q=>new Vector3(q.x,11.5f,q.y)).ToList();var triangles=new List<int>{0,2,1};var uv=poly.ToList();
        for(int i=0;i<3;i++){var a=poly[i];var b=poly[(i+1)%3];int n=vertices.Count;vertices.AddRange(new[]{new Vector3(a.x,.18f,a.y),new Vector3(b.x,.18f,b.y),new Vector3(b.x,11.5f,b.y),new Vector3(a.x,11.5f,a.y)});triangles.AddRange(new[]{n,n+2,n+1,n,n+3,n+2});float len=Vector2.Distance(a,b);uv.AddRange(new[]{new Vector2(0,.18f),new Vector2(len,.18f),new Vector2(len,11.5f),new Vector2(0,11.5f)});}
        MeshObject("Solid_Chamfer_Connecting_Infill",p,vertices,triangles,uv,brick,true);
        MeshObject("Matching_Chamfer_Roof_Finish",p,poly.Select(q=>new Vector3(q.x,11.56f,q.y)).ToList(),new List<int>{0,2,1},poly.ToList(),pale,true);
        Box("Completed_West_Parapet_Return",p,new Vector3(-34.08f,11.9f,31.36f),new Vector3(.22f,.7f,5.55f),pale,true);
        foreach(float y in new[]{.55f,4.1f,7.75f,11.4f})Box("Corner_Floor_Band_Return",p,new Vector3(-34.06f,y,31.36f),new Vector3(.18f,.3f,5.55f),pale);
        Combine(p,p,"Finished_Chamfer_Baked");Physics.SyncTransforms();int gaps=0;foreach(float x in new[]{-33f,-31,-29})for(float z=28.79f+(x+34)*.75f+.12f;z<34;z+=.5f)if(!Physics.RaycastAll(frame.TransformPoint(new Vector3(x,22,z)),Vector3.down,25).Any(h=>h.point.y>11))gaps++;
        if(gaps!=0)throw new Exception("Open chamfer seam probes: "+gaps);if(Snapshot(originals)!=snapshot)throw new Exception("Original roots changed");
        PrefabUtility.SaveAsPrefabAsset(root.gameObject,F+"/Prefabs/Rear_Connection_And_Lakeside_Bus_Stop.prefab");PrefabUtility.SaveAsPrefabAsset(gate.gameObject,F+"/Prefabs/CCU_Current_Gate_And_Campus.prefab");EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        File.WriteAllText(F+"/CornerFinishReport.txt","COMPLETE\nMain-building chamfer joined with a matching solid brick infill and continuous flat roof/parapet.\nOpen roof seam probes: "+gaps+"\nOriginal roots/components unchanged: True\nOriginal FirstPerson.unity unchanged: "+(Hash("Assets/Scenes/FirstPerson.unity")==firstHash)+"\n");Debug.Log("CCU_REAR_CORNER_FINISH_COMPLETE");CapturePreviews();Overview();
    }
    static void Check(){if(EditorApplication.timeSinceStartup<next)return;next=EditorApplication.timeSinceStartup+1;if(File.Exists(Report)){EditorApplication.update-=Check;return;}if(EditorApplication.isCompiling||EditorApplication.isUpdating||Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode||SceneManager.GetActiveScene().path!=ScenePath)return;EditorApplication.update-=Check;try{Build();}catch(Exception e){Directory.CreateDirectory(F);File.WriteAllText(Report,"FAILED\n"+e);Debug.LogException(e);}}
    static string Hash(string p){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(p))).Replace("-","");}
    static string Snapshot(IEnumerable<GameObject> gs)=>string.Join("\n",gs.SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).SelectMany(t=>new[]{EditorJsonUtility.ToJson(t.gameObject)}.Concat(t.GetComponents<Component>().Where(c=>c!=null).Select(c=>EditorJsonUtility.ToJson(c)))));
    static Transform Group(string n,Transform p){var t=new GameObject(n).transform;t.SetParent(p,false);return t;}
    static Material Mat(string folder,string name)=>AssetDatabase.LoadAssetAtPath<Material>(folder+"/Materials/"+name+".mat");
    static void Build(){
        if(Application.isPlaying)throw new Exception("Stop Play mode first");var scene=SceneManager.GetActiveScene();gate=scene.GetRootGameObjects().Single(g=>g.name=="CCU_Gate_Additions").transform;
        var all=gate.GetComponentsInChildren<Transform>(true);frame=all.Single(t=>t.name=="Flat_Lake_Facade_Building_Frame");rear=all.Single(t=>t.name=="Rear_Campus_Building_From_Aerial_Reference");bus=all.Single(t=>t.name=="Bus_Stop_At_North_Plaza_Access"&&t.gameObject.activeInHierarchy);entrance=all.Single(t=>t.name=="Existing_Entrance_Position_And_Direction_Locked");
        foreach(string d in new[]{"Meshes","Materials","Prefabs","Backups"})Directory.CreateDirectory(F+"/"+d);
        if(!EditorSceneManager.SaveScene(scene,F+"/Backups/Before_Rear_Connection_And_Bus_Move.unity",true))throw new Exception("Backup failed");
        string firstHash=Hash("Assets/Scenes/FirstPerson.unity");var originals=scene.GetRootGameObjects().Where(g=>!g.name.StartsWith("CCU_")).ToArray();string before=Snapshot(originals);var entranceBefore=Snapshot(new[]{entrance.gameObject,all.Single(t=>t.name=="CCU_ActivityCenter_Symmetric_Entrance").gameObject});var rearPose=rear.localToWorldMatrix;
        var hashes=Directory.GetFiles("Assets","*",SearchOption.AllDirectories).Concat(Directory.GetFiles("ProjectSettings","*",SearchOption.AllDirectories)).Concat(Directory.GetFiles("Packages","*",SearchOption.TopDirectoryOnly)).Where(p=>!p.Replace('\\','/').StartsWith(F+"/")&&p.Replace('\\','/')!=ScenePath&&p.Replace('\\','/')!=ScenePath+".meta").ToDictionary(p=>p,Hash);
        string E="Assets/CCU_Gate_Additions/EntranceRefit",A="Assets/CCU_Gate_Additions/ActivityCenter";
        pale=Mat(E,"Pale_Granite_Columns");stone=Mat(E,"Granite_Gate_Gray");dark=Mat(E,"Dark_Gate_Metal");metal=Mat(E,"Lamp_Silver");glass=Mat(A,"Atrium_Blue_Glass");paving=Mat(E,"Gray_Stone_Slabs");grass=Mat(E,"Garden_Lawn");
        brick=new Material(Mat(A,"Activity_Center_Warm_Brick")){name="Rear_Connecting_Wing_Brick"};brick.SetTextureScale("_BaseMap",new Vector2(.14f,.14f));AssetDatabase.CreateAsset(brick,F+"/Materials/Rear_Connecting_Wing_Brick.mat");
        root=Group("CCU_ActivityCenter_Rear_Link_And_Lakeside_Stop",gate);root.position=Vector3.zero;
        link=Group("Integrated_Stepped_Rear_Connecting_Wing",root);link.SetPositionAndRotation(frame.position,frame.rotation);
        BuildConnectingWing();BuildTowerCourt();HideCoveredRearWindows();MoveBusStop();
        Physics.SyncTransforms();
        if(Snapshot(originals)!=before)throw new Exception("Original objects changed");if(entranceBefore!=Snapshot(new[]{entrance.gameObject,all.Single(t=>t.name=="CCU_ActivityCenter_Symmetric_Entrance").gameObject}))throw new Exception("Main entrance changed");if(rear.localToWorldMatrix!=rearPose)throw new Exception("Rear block moved");
        var checks=Validate();if(checks.Any(s=>s.StartsWith("FAIL")))throw new Exception(string.Join("\n",checks));
        PrefabUtility.SaveAsPrefabAsset(root.gameObject,F+"/Prefabs/Rear_Connection_And_Lakeside_Bus_Stop.prefab");PrefabUtility.SaveAsPrefabAsset(gate.gameObject,F+"/Prefabs/CCU_Current_Gate_And_Campus.prefab");EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        var changed=hashes.Where(k=>!File.Exists(k.Key)||Hash(k.Key)!=k.Value).Select(k=>k.Key).ToArray();
        File.WriteAllText(Report,"COMPLETE\nScene: "+ScenePath+"\nBackup: "+F+"/Backups/Before_Rear_Connection_And_Bus_Move.unity\nOriginal roots/components unchanged: True\nOriginal FirstPerson.unity unchanged: "+(Hash("Assets/Scenes/FirstPerson.unity")==firstHash)+"\nMain entrance and symmetric facade unchanged: True\nRear building world pose unchanged: True\nExisting asset/settings/package files modified: "+changed.Length+"\n"+string.Join("\n",changed)+"\n"+string.Join("\n",checks)+"\n\nConnected the marked gap with a lower three-storey brick wing, aligned floor bands, windows, a flat roof and parapet. Replaced the temporary narrow connector with paved tower-side circulation and colonnades. Covered rear windows removed from visible geometry at the junction.\nBus shelter moved toward the bridge/lake side to world "+bus.position+", retaining its heading. Added a paved waiting area, sloping sidewalk connection and plaza path. Existing road, bicycle lanes, lake hedge barriers, gameplay and cameras preserved. No external downloads.\n");
        Debug.Log("CCU_REAR_CONNECTION_AND_BUS_MOVE_COMPLETE");CapturePreviews();Overview();
    }
    static GameObject Prim(string n,Transform p,PrimitiveType type,Vector3 pos,Vector3 size,Material m,bool collide=false){var g=GameObject.CreatePrimitive(type);g.name=n;g.transform.SetParent(p,false);g.transform.localPosition=pos;g.transform.localScale=size;g.GetComponent<Renderer>().sharedMaterial=m;if(!collide)UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());return g;}
    static GameObject Box(string n,Transform p,Vector3 pos,Vector3 size,Material m,bool c=false)=>Prim(n,p,PrimitiveType.Cube,pos,size,m,c);
    static void Cyl(string n,Transform p,Vector3 pos,float d,float h,Material m,bool c=false)=>Prim(n,p,PrimitiveType.Cylinder,pos,new Vector3(d,h/2,d),m,c);
    static void Beam(string n,Transform p,Vector3 a,Vector3 b,float w,float d,Material m){var g=Box(n,p,(a+b)/2,new Vector3(w,Vector3.Distance(a,b),d),m);g.transform.localRotation=Quaternion.FromToRotation(Vector3.up,(b-a).normalized);}
    static void AddQuad(List<Vector3> v,List<int> t,List<Vector2> uv,Vector3 a,Vector3 b,Vector3 c,Vector3 d,bool up=true){int n=v.Count;v.AddRange(new[]{a,b,c,d});if(!up||Vector3.Cross(b-a,c-a).y>=0)t.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});else t.AddRange(new[]{n,n+2,n+1,n,n+3,n+2});float w=Vector3.Distance(a,b),h=Vector3.Distance(b,c);uv.AddRange(new[]{Vector2.zero,new Vector2(w,0),new Vector2(w,h),new Vector2(0,h)});}
    static void MeshObject(string n,Transform p,List<Vector3> v,List<int> t,List<Vector2> uv,Material m,bool c=false){var mesh=new Mesh{name=n,indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};mesh.SetVertices(v);mesh.SetTriangles(t,0);mesh.SetUVs(0,uv);mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,F+"/Meshes/"+(meshId++).ToString("D3")+"_"+n+".asset");var go=new GameObject(n,typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(p,false);go.GetComponent<MeshFilter>().sharedMesh=mesh;go.GetComponent<Renderer>().sharedMaterial=m;if(c)go.AddComponent<MeshCollider>().sharedMesh=mesh;}
    static void Surface(string n,Transform p,float xl,float xr,float za,float zb,float y,Material m,bool c=true){var v=new List<Vector3>();var t=new List<int>();var uv=new List<Vector2>();AddQuad(v,t,uv,new Vector3(xl,y,za),new Vector3(xl,y,zb),new Vector3(xr,y,zb),new Vector3(xr,y,za));MeshObject(n,p,v,t,uv,m,c);}
    static void BrickBox(string n,Transform p,float xl,float xr,float za,float zb,float low,float high){var v=new List<Vector3>();var t=new List<int>();var uv=new List<Vector2>();
        AddQuad(v,t,uv,new Vector3(xl,low,za),new Vector3(xl,high,za),new Vector3(xr,high,za),new Vector3(xr,low,za),false);
        AddQuad(v,t,uv,new Vector3(xr,low,zb),new Vector3(xr,high,zb),new Vector3(xl,high,zb),new Vector3(xl,low,zb),false);
        AddQuad(v,t,uv,new Vector3(xl,low,zb),new Vector3(xl,high,zb),new Vector3(xl,high,za),new Vector3(xl,low,za),false);
        AddQuad(v,t,uv,new Vector3(xr,low,za),new Vector3(xr,high,za),new Vector3(xr,high,zb),new Vector3(xr,low,zb),false);
        AddQuad(v,t,uv,new Vector3(xl,high,za),new Vector3(xl,high,zb),new Vector3(xr,high,zb),new Vector3(xr,high,za));MeshObject(n,p,v,t,uv,brick,true);
    }
    static void BuildConnectingWing(){
        var obsolete=frame.Find("Rebuilt_Rear_Covered_Connection");if(obsolete!=null)obsolete.gameObject.SetActive(false);
        // Main back wall ends at z=34.04 and rear building starts at z=54, in the same frame.
        BrickBox("Solid_Three_Storey_Connecting_Volume",link,-34,-6,33.92f,54.12f,.18f,11.5f);
        foreach(float y in new[]{.55f,4.1f,7.75f,11.4f}){
            Box("East_Continuous_Floor_Band",link,new Vector3(-5.94f,y,44.02f),new Vector3(.18f,.3f,20.2f),pale);
            Box("West_Continuous_Floor_Band",link,new Vector3(-34.06f,y,44.02f),new Vector3(.18f,.3f,20.2f),pale);
        }
        foreach(float x in new[]{-34.08f,-5.92f})foreach(float z in new[]{37.3f,41.4f,45.5f,49.6f})foreach(float y in new[]{2.25f,5.9f,9.55f}){
            if(x> -10&&y<3&&z<43&&z>40)continue;
            Box("Connecting_Wing_Window_Frame",link,new Vector3(x,y,z),new Vector3(.14f,1.65f,2.8f),dark);
            Box("Connecting_Wing_Window_Glass",link,new Vector3(x+(x< -20?-.09f:.09f),y,z),new Vector3(.035f,1.43f,2.57f),glass);
        }
        Box("Tower_Court_Connection_Door",link,new Vector3(-5.85f,1.75f,41.4f),new Vector3(.08f,3.1f,2.8f),glass,true);
        foreach(float z in new[]{40f,41.4f,42.8f})Box("Connecting_Door_Stone_Jamb",link,new Vector3(-5.79f,1.75f,z),new Vector3(.13f,3.2f,.08f),metal);
        Surface("Stepped_Flat_Connector_Roof",link,-34.15f,-5.85f,33.9f,54.15f,11.56f,pale);
        foreach(float x in new[]{-34.08f,-5.92f})Box("Connecting_Roof_Parapet",link,new Vector3(x,11.9f,44),new Vector3(.22f,.7f,20.3f),pale,true);
        Box("Front_Roof_Transition_Coping",link,new Vector3(-20,11.65f,34),new Vector3(28.3f,.18f,.25f),stone);
        Box("Rear_Roof_Abutment_Flashing",link,new Vector3(-20,11.65f,53.97f),new Vector3(28.3f,.18f,.25f),stone);
        Combine(link,link,"Integrated_Rear_Wing_Baked");
    }
    static void BuildTowerCourt(){
        var p=Group("Continuous_Tower_Court_And_Colonnade",root);p.SetPositionAndRotation(frame.position,frame.rotation);
        Surface("Tower_Court_Paving",p,-6.1f,8.4f,34,54.2f,.18f,paving);
        Surface("Rear_Block_Side_Entry_Apron",p,-1,8.4f,54.2f,60,.18f,paving);
        // Keep a circulation strip clear of the tower's rotated footprint (about x=-1.44,z=47.23).
        Box("Tower_Court_Stone_Portico_Roof",p,new Vector3(-4.8f,3.75f,44),new Vector3(2.45f,.24f,20.1f),pale);
        foreach(float z in new[]{35.2f,39.2f,43.2f,51.5f,53.3f})Cyl("Tower_Court_Portico_Column",p,new Vector3(-3.8f,1.95f,z),.28f,3.5f,stone,true);
        Box("Front_Connection_Cross_Canopy",p,new Vector3(.8f,3.75f,36.4f),new Vector3(10.8f,.24f,3),pale);
        foreach(float x in new[]{0f,5.4f})Cyl("Front_Connection_Canopy_Column",p,new Vector3(x,1.95f,35.2f),.3f,3.5f,stone,true);
        Box("Rear_Block_Entry_Cross_Canopy",p,new Vector3(-1,3.75f,52.5f),new Vector3(9.7f,.24f,3),pale);
        foreach(float x in new[]{0f,3.7f})Cyl("Rear_Connection_Canopy_Column",p,new Vector3(x,1.95f,51.3f),.3f,3.5f,stone,true);
        // Low edging closes the transition to grass without creating a wall across the access path.
        Box("Court_Outer_Stone_Edge",p,new Vector3(8.45f,.22f,51),new Vector3(.14f,.26f,18),stone,true);
        Combine(p,p,"Tower_Court_Baked");
    }
    static void HideCoveredRearWindows(){
        foreach(Transform t in rear){
            if(t.name.StartsWith("Rear_Block_Combined")){t.gameObject.SetActive(false);continue;}
            var q=frame.InverseTransformPoint(t.position);
            bool covered=q.x> -35.5f&&q.x< -4.5f&&q.z<54.3f&&q.y<11.55f;
            if(covered&&(t.name=="Rear_Block_Window_Frame"||t.name=="Rear_Block_Blue_Window"||t.name=="Rear_Building_Entry_Door"||t.name=="Rear_Building_Entrance_Canopy")){t.gameObject.SetActive(false);continue;}
            foreach(var r in t.GetComponentsInChildren<Renderer>())r.enabled=true;
        }
        var p=Group("Rear_Block_Visible_Surfaces_At_Integrated_Join",root);p.SetPositionAndRotation(rear.position,rear.rotation);Combine(rear,p,"Rear_Block_Join_Cleaned");
    }
    static void MoveBusStop(){
        bus.SetParent(root,true);bus.position=new Vector3(-19.8f,bus.position.y,381);
        var p=Group("Lakeside_Bus_Waiting_Area_And_Sidewalk_Link",root);
        // Shelter slab already covers x=-22.3..-17.3,z=375.5..386.5; paving surrounds it, not over it.
        Surface("Bus_Pad_Back_Strip",p,-23,-22.3f,374.5f,387.5f,.22f,paving);
        Surface("Bus_Pad_South_Strip",p,-22.3f,-17.3f,374.5f,375.5f,.22f,paving);
        Surface("Bus_Pad_North_Strip",p,-22.3f,-17.3f,386.5f,387.5f,.22f,paving);
        var v=new List<Vector3>();var t=new List<int>();var uv=new List<Vector2>();AddQuad(v,t,uv,new Vector3(-17.3f,.22f,374.5f),new Vector3(-17.3f,.22f,387.5f),new Vector3(-14.7f,.17f,387.5f),new Vector3(-14.7f,.17f,374.5f));MeshObject("Flush_Shelter_To_Existing_Sidewalk_Ramp",p,v,t,uv,paving,true);
        Surface("Bus_To_Plaza_Pedestrian_Path",p,-17.25f,-14.7f,387.5f,416,.17f,paving);
        Box("Bus_Pad_Back_Curb",p,new Vector3(-23.05f,.2f,381),new Vector3(.1f,.26f,13.1f),stone,true);
        Combine(p,p,"Lakeside_Bus_Access_Baked");
    }
    static void Combine(Transform source,Transform target,string prefix){var filters=source.GetComponentsInChildren<MeshFilter>().Where(m=>m.gameObject.activeInHierarchy&&m.sharedMesh!=null&&m.GetComponent<Renderer>()!=null&&m.GetComponent<Renderer>().enabled).ToArray();int i=0;foreach(var group in filters.GroupBy(m=>m.GetComponent<Renderer>().sharedMaterial)){var mesh=new Mesh{name=prefix+"_"+i,indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};mesh.CombineMeshes(group.Select(m=>new CombineInstance{mesh=m.sharedMesh,transform=target.worldToLocalMatrix*m.transform.localToWorldMatrix}).ToArray(),true,true);mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,F+"/Meshes/"+(meshId++).ToString("D3")+"_"+prefix+"_"+i+".asset");var g=new GameObject(prefix+"_"+i,typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(target,false);g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<Renderer>().sharedMaterial=group.Key;i++;}foreach(var m in filters)m.GetComponent<Renderer>().enabled=false;}
    static List<string> Validate(){var r=new List<string>();int missing=root.GetComponentsInChildren<Renderer>().Count(x=>x.enabled&&x.sharedMaterials.Any(m=>m==null||m.shader==null||m.shader.name=="Hidden/InternalErrorShader"));r.Add((missing==0?"PASS":"FAIL")+" missing materials: "+missing);
        int blocked=0,holes=0;foreach(float x in new[]{-9.5f,-4.5f,4.5f,9.5f})for(float z=369;z<=451;z+=2){float road=z<380?Mathf.Lerp(1.02f,.02f,(z-348)/32):.02f;var hits=Physics.RaycastAll(new Vector3(x,30,z),Vector3.down,45).OrderByDescending(h=>h.point.y).ToArray();if(hits.Length==0)holes++;else if(hits[0].point.y>road+.19f)blocked++;}r.Add((blocked==0&&holes==0?"PASS":"FAIL")+" road/cycle probes: obstacles="+blocked+", holes="+holes);
        int pavingGaps=0;for(float z=376;z<=415;z+=2)if(!Physics.RaycastAll(new Vector3(-16,2,z),Vector3.down,3).Any(h=>h.point.y>=.1f&&h.point.y<=.25f))pavingGaps++;r.Add((pavingGaps==0?"PASS":"FAIL")+" pedestrian route floor gaps: "+pavingGaps);
        int jointGaps=0;foreach(float z in new[]{34.0f,34.15f,53.9f,54.02f})foreach(float x in new[]{-30f,-20,-10})if(!Physics.RaycastAll(frame.TransformPoint(new Vector3(x,25,z)),Vector3.down,30).Any(h=>h.point.y>11))jointGaps++;r.Add((jointGaps==0?"PASS":"FAIL")+" main/connector/rear roof seam probe gaps: "+jointGaps);
        var rr=bus.GetComponentsInChildren<Renderer>().Where(x=>x.enabled).ToArray();var b=rr[0].bounds;foreach(var x in rr)b.Encapsulate(x.bounds);r.Add((b.max.x< -14.7f&&b.min.z>371&&b.max.z<390?"PASS":"FAIL")+" bus shelter within marked lakeside area, clear of avenue and lake: "+b);
        int scripts=SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).Where(t=>t.gameObject.activeInHierarchy).Sum(t=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));r.Add((scripts==0?"PASS":"FAIL")+" missing scripts: "+scripts);return r;}
    static void CapturePreviews(){var folder=Path.GetFullPath("outputs/CCURearConnectionPreview");Directory.CreateDirectory(folder);Capture(folder+"/integrated-rear-building-overhead.png",frame.TransformPoint(new Vector3(64,65,80)),frame.TransformPoint(new Vector3(-10,5,44)),58);Capture(folder+"/tower-court-and-rear-link.png",frame.TransformPoint(new Vector3(34,19,52)),frame.TransformPoint(new Vector3(-10,6,43)),64);Capture(folder+"/bus-stop-moved-toward-lake.png",new Vector3(28,32,403),new Vector3(-32,1,391),63);Capture(folder+"/bus-stop-sidewalk-connection.png",new Vector3(1,5,370),new Vector3(-20,1.7f,381),62);}
    public static void Overview(){Selection.activeObject=null;var v=SceneView.lastActiveSceneView;if(v==null)return;var target=frame.TransformPoint(new Vector3(-8,5,43));var pos=frame.TransformPoint(new Vector3(60,52,75));v.in2DMode=false;v.orthographic=false;v.LookAtDirect(target,Quaternion.LookRotation(target-pos),50);v.Repaint();}
    static void Capture(string path,Vector3 position,Vector3 target,float fov){var g=new GameObject("CCU_Rear_Link_Temporary_Preview_Camera"){hideFlags=HideFlags.HideAndDontSave};var c=g.AddComponent<Camera>();c.enabled=false;c.clearFlags=CameraClearFlags.Skybox;c.nearClipPlane=.15f;c.farClipPlane=1600;c.fieldOfView=fov;var data=g.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=false;data.renderShadows=true;g.transform.position=position;g.transform.LookAt(target);var rt=new RenderTexture(1600,1000,24);rt.Create();c.targetTexture=rt;c.aspect=1.6f;var old=RenderTexture.active;Texture2D tex=null;try{c.Render();RenderTexture.active=rt;tex=new Texture2D(1600,1000,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1600,1000),0,0);tex.Apply();File.WriteAllBytes(path,tex.EncodeToPNG());}finally{RenderTexture.active=old;c.targetTexture=null;rt.Release();UnityEngine.Object.DestroyImmediate(rt);if(tex!=null)UnityEngine.Object.DestroyImmediate(tex);UnityEngine.Object.DestroyImmediate(g);}}
}
