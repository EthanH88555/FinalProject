using System;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static partial class CampusAvenueBuilder
{
    // The imported gate meshes are a few cm away from the rounded paint origin.
    static (float a, float b) GateOffset => Local(new Vector2(14.53587f,189.93690f));

    // Half widths, from the fixed Daxue mouth to the gate towers and bridge.
    // Keep both stone plinths intact. The taper opens up beyond the towers.
    static float GateKerb(float a)
    {
        if (a < -6f)
        {
            float t = Mathf.InverseLerp(-20.2f, -6f, a);
            return Mathf.Lerp(9.7f, 20.6f, 1f-(1f-t)*(1f-t));
        }
        if (a < 0) return Mathf.SmoothStep(20.6f, 21f, (a+6f)/6f);
        if (a < 18f) return Mathf.SmoothStep(21f, OriginalEdge, Mathf.InverseLerp(2f,18f,a));
        return Mathf.SmoothStep(OriginalEdge, BikeOuter, Mathf.InverseLerp(24f,33f,a));
    }

    static float GateDivider(float a) => Mathf.Lerp(6.9f, HalfRoad, Mathf.InverseLerp(24f,33f,a));
    internal static float GateTrackCentre(float a) => (GateKerb(a)+GateDivider(a))*.5f;

    static void GateRoundabout(Transform root, MB paint)
    {
        var road = new MB();
        var asphalt = LoadMaterial("Assets/Materials/Asphalt.mat");
        foreach (int s in new[]{-1,1})
        {
            // Add shoulders only outside the old loop. Its continuous collider and
            // the opening under the crest remain untouched.
            float Seam(float a)
            {
                float ellipse = 16.5f*Mathf.Sqrt(Mathf.Max(0,1-a*a/256f));
                return Mathf.Max(ellipse, a<0 ? 9.7f : OriginalEdge)-.08f;
            }
            Vector2 Edge(float a, float width) => new(a,GateOffset.b+s*width);
            for (float a=-20.25f; a<33; a+=.25f)
            {
                float b=a+.25f, x=GateKerb(a), y=GateKerb(b);
                if (a<18 || a>=24)
                    road.Flat(asphalt,new(){Edge(a,Seam(a)),Edge(b,Seam(b)),Edge(b,y+.03f),Edge(a,x+.03f)},.001f);
                paint.Flat(red,new(){Edge(a,x-.23f),Edge(b,y-.23f),Edge(b,y-.1f),Edge(a,x-.1f)});
            }
            // Match the original linear grades exactly, including both ends of the bridge.
            float[] stations={33,SideC-SideHw,SideC+SideHw,70,104,200,232,332};
            for (int i=1; i<stations.Length; i++)
            {
                if (s<0 && stations[i-1]==SideC-SideHw) continue; // side-road asphalt
                float a=i==1 ? 33f : stations[i-1]+GateOffset.a, b=stations[i]+GateOffset.a;
                road.Flat(asphalt,new(){Edge(a,OriginalEdge),Edge(b,OriginalEdge),Edge(b,BikeOuter),Edge(a,BikeOuter)},
                    p=>Surf(p.x-GateOffset.a)-Surf(p.x));
            }
        }
        SetMesh(root,"圓環及自行車道拓寬","CampusRoadShoulders",road,true);

        // Counter-clockwise, with a continuous yellow apron and 4 m / 6 m lane arcs.
        Vector2 Ring(float t, float radius) => new(Mathf.Sin(t)*(radius+.5f),Mathf.Cos(t)*radius);
        void Arc(Material material, Func<float,float,Vector2> point, float start, float end, int steps)
        {
            for (int i=0; i<steps; i++)
            {
                float a=Mathf.Lerp(start,end,i/(float)steps), b=Mathf.Lerp(start,end,(i+1f)/steps);
                paint.Flat(material,new(){point(a,-.075f),point(b,-.075f),point(b,.075f),point(a,.075f)});
            }
        }
        Arc(yellow,(t,offset)=>Ring(t,11.23f+offset),0,2*Mathf.PI,144);

        // Ten full 4 m / 6 m cycles. Offset the circle towards Daxue to clear
        // the gate bars and phase the gaps across both outbound rumble strips.
        const int dashCount=10;
        const float lane=dashCount*DashStep/(2*Mathf.PI);
        Vector2 Divider(float t,float offset) =>
            new(-1.15f+Mathf.Sin(t)*(lane+offset),Mathf.Cos(t)*(lane+offset));
        for (int i=0;i<dashCount;i++)
        {
            float start=.105f+i*DashStep/lane;
            Arc(white,Divider,start,start+DashLen/lane,16);
        }
        ArrowShape(paint,new(13.6f,2.05f),Vector2.down,true,false,false);
        foreach (float r in new[]{13.45f,18.15f})
        {
            ArrowShape(paint,new(-3.5f,r),Vector2.right,true,r<lane,false);
            ArrowShape(paint,new(6.3f,-r+.85f),new Vector2(-.96f,-.28f),true,r<lane,r>lane);
        }
        // Two outbound rumble strips, and a third across the entrance.
        foreach (float t in new[]{Mathf.PI,Mathf.PI-.68f})
        for (int i=-2;i<=2;i++)
        {
            var shift=new Vector2(Mathf.Cos(t),-Mathf.Sin(t))*(i*.45f);
            float outer=t==Mathf.PI ? 20.5f : 17.55f;
            SlantedLine(paint,Ring(t,11.45f)+shift,Ring(t,outer)+shift,.15f);
        }
        for (int i=0;i<5;i++) Rect(paint,white,15.25f+i*.29f,15.39f+i*.29f,-11.1f,11.1f);
        Rect(paint,white,-19.55f,-19.15f,-9.55f,-.25f);

        GateMedian(root,paint);

        // Painted hatching south of the bridge crosswalk. The yellow grid across the west side road's mouth was taken
        // out (2026/12/18, asked for).
        Hatch(paint,BridgeCw0-1.85f,BridgeCw0-.29f,-BikeOuter+.35f,BikeOuter-.35f,false);
    }

    static void GateMedian(Transform root, MB paint)
    {
        const float lo=31.95f, hi=GateMedianHi, radius=1.1f;
        var bed=new MB();
        var curb=LoadMaterial("Assets/Materials/Curb.mat");
        var soil=LoadMaterial("Assets/Materials/Campus/CampusBed_Soil.mat");
        List<Vector2> Outline(float width) => Stadium(lo,hi,0,width,out _,radius);
        var rim=Outline(radius);
        var inner=Outline(radius-.14f);
        var line=Outline(radius+.15f);
        var outer=Outline(radius+.28f);
        bed.Flat(soil,inner,.17f);
        bed.Wall(curb,rim,.17f);
        for (int i=0;i<rim.Count;i++)
        {
            int j=(i+1)%rim.Count;
            bed.Flat(curb,new(){rim[i],rim[j],inner[j],inner[i]},.17f);
            paint.Flat(yellow,new(){line[i],line[j],outer[j],outer[i]});
        }
        SetMesh(root,"警衛亭分隔島","GateMedian",bed,true);
        var shrubs=new Solid(4);
        var p=Point((lo+hi)/2,0,.17f);
        PlantBed(shrubs,new(p.x,p.z),new(Sin,Cos),(hi-lo)/2-.3f,.83f,p.y,ShrubBed,new System.Random(2612));
        SetMesh(root,"警衛亭綠籬","GateHedge",shrubs.ToMesh("GateHedge"),BedMaterials(),false);
        var tree=Child(root,"警衛亭行道樹");
        var model=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Tree_CampusShade.prefab");
        foreach (int i in new[]{0,1})
        {
            var item=tree.Find("樹_"+i);
            if (!item) item=((GameObject)PrefabUtility.InstantiatePrefab(model,tree)).transform;
            item.name="樹_"+i;
            item.SetPositionAndRotation(Point(34.2f+i*4.65f,0,.16f),Quaternion.Euler(0,i*143f,0));
            item.localScale=Vector3.one*.84f;
        }
        var marker=SetMesh(root,"警衛亭反光標記","GateReflector",MarkerMesh(),MarkerMaterials(),true);
        marker.transform.SetPositionAndRotation(Point(hi-.6f,0,.17f),Quaternion.Euler(0,20,0));
    }

    static void Hatch(MB paint, float a0,float a1,float b0,float b1,bool cross)
    {
        foreach (float a in new[]{a0,a1}) Rect(paint,yellow,a-.075f,a+.075f,b0,b1);
        foreach (float b in new[]{b0,b1}) Rect(paint,yellow,a0,a1,b-.075f,b+.075f);
        for (float k=b0-(a1-a0);k<b1;k+=cross?2.5f:.85f)
        {
            float lo=Mathf.Max(0,b0-k), hi=Mathf.Min(a1-a0,b1-k);
            if (hi-lo<.1f) continue;
            void Stripe(Vector2 p,Vector2 q) =>
                paint.Flat(yellow,OBox((p+q)/2,(q-p).normalized,(p-q).magnitude/2,.075f));
            Stripe(new(a0+lo,k+lo),new(a0+hi,k+hi));
            if (cross) Stripe(new(a1-lo,k+lo),new(a1-hi,k+hi));
        }
    }

    // The original pedestrian paving predates the markings prefab. Work only on
    // its inner edge, keeping the perimeter, railings and original mesh assets.
    [MenuItem("Tools/校園/更新圓環與自行車道路幅")]
    public static void UpdateCycleRoads()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path!=ScenePath || scene.isDirty || Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("請在已儲存的主場景編輯模式更新道路");
        var roots = scene.GetRootGameObjects().Where(g=>g.name is "CCU_Gate_Additions" or "CCU_CampusBridge_Additions").ToArray();
        var walks = roots.SelectMany(g=>g.GetComponentsInChildren<MeshFilter>()).Where(m=>m.name is
            "Left_Continuous_Plaza" or "Right_Continuous_Plaza" or "Left_Inner_Vertical_Kerb" or "Right_Inner_Vertical_Kerb"
            or "Right_Entry_Outer_Walkway" or "Small_Left_Front_Apron" or "Ordinary_Left_Sidewalk_After_Turn"
            or "South_Approach_Right_Walk" or "Bridge_Right_Tiled_Walkway" or "North_Exit_Right_Walk"
            or "Continuation_Right_Walk" or "Avenue_Sidewalk" || m.name.StartsWith("Left_Pedestrian_Walkway_")).ToArray();
        var skirts = GameObject.Find("CampusPavingSkirts").GetComponentsInChildren<MeshFilter>();
        var supports = roots.SelectMany(g=>g.GetComponentsInChildren<BoxCollider>()).Where(c=>c.name is
            "Left_Expanded_Bridge_Walk_Support" or "Right_Raised_Sidewalk_Support").ToArray();
        if (walks.Length!=17 || supports.Length!=2)
            throw new InvalidOperationException($"校園道路來源有變動，請檢查鋪面 {walks.Length} 與橋面支撐 {supports.Length}");

        UpdatePrefab();
        BuildRoutePlanting();
        foreach (var arrow in roots.SelectMany(g=>g.GetComponentsInChildren<MeshRenderer>()))
        {
            if (arrow.name is not ("Cycle_Direction_Arrow" or "Cycle_Direction_Stem")) continue;
            var p=arrow.bounds.center;
            var (a,b)=Local(new(p.x,p.z));
            if (a<33 || a>70 || Mathf.Abs(b)>BikeOuter) continue;
            Undo.RecordObject(arrow.gameObject,"停用錯位箭頭");
            arrow.gameObject.SetActive(false);
        }
        var legacy = GameObject.Find("ShennongRoad/DaxueRoad_Sec1/RoundaboutMarkings");
        if (legacy)
        {
            Undo.RecordObject(legacy,"停用舊圓環標線");
            legacy.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(legacy);
        }
        foreach (var support in supports)
        {
            var t=support.transform;
            Undo.RecordObject(t,"調整橋面支撐");
            float s=Mathf.Sign(Local(new(t.position.x,t.position.z)).b);
            var p=Point(152+GateOffset.a,GateOffset.b+s*(14.7f+BikeOuter)/2,0);
            t.position=new(p.x,t.position.y,p.z);
            t.localScale=new(14.7f-BikeOuter,t.localScale.y,t.localScale.z);
        }
        foreach (var walk in walks) WidenWalk(walk);
        Physics.SyncTransforms();
        foreach (var walk in walks)
        {
            if (walk.name.EndsWith("_Vertical_Kerb")) continue;
            string name="Skirt_"+walk.transform.parent.name+"_"+walk.name;
            var facing=skirts.Where(f=>f.name==name).OrderBy(f=>(f.GetComponent<Renderer>().bounds.center
                -walk.GetComponent<Renderer>().bounds.center).sqrMagnitude).First();
            Undo.RecordObject(facing,"更新自行車道路緣");
            facing.sharedMesh=StoreMesh(walk.sharedMesh.name+"_Skirt",CampusGroundingBuilder.Skirt(walk,out _));
        }
        UpdateWalkSheets();
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("儲存自行車道失敗");
    }

    static void WidenWalk(MeshFilter walk)
    {
        var t=walk.transform;
        var mesh=UnityEngine.Object.Instantiate(walk.sharedMesh);
        var v=mesh.vertices;
        bool plaza=walk.name.EndsWith("_Continuous_Plaza") || walk.name.EndsWith("_Vertical_Kerb");
        for (int i=0;i<v.Length;i++)
        {
            var p=t.TransformPoint(v[i]);
            var (a,b)=Local(new(p.x,p.z));
            float width=Mathf.Abs(b-GateOffset.b);
            if (plaza ? width>22 : Mathf.Abs(width-OriginalEdge)>.04f && Mathf.Abs(width-BikeOuter)>.04f) continue;
            float target=plaza ? GateKerb(a) : BikeOuter;
            var w=World(a,GateOffset.b+Mathf.Sign(b)*target);
            v[i]=t.InverseTransformPoint(new(w.x,p.y,w.y));
        }
        mesh.vertices=v;
        mesh.RecalculateBounds();
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        var center=walk.GetComponent<Renderer>().bounds.center;
        string key="Wide_"+walk.name+(Local(new(center.x,center.z)).b<0 ? "_W":"_E");
        Undo.RecordObject(walk,"拓寬校園自行車道");
        walk.sharedMesh=StoreMesh(key,mesh);
        if (walk.TryGetComponent<MeshCollider>(out var collider))
        {
            Undo.RecordObject(collider,"對齊路緣碰撞");
            collider.sharedMesh=walk.sharedMesh;
        }
    }
}
