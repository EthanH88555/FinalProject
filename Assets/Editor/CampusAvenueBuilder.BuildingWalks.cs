using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static partial class CampusAvenueBuilder
{
    // Rebuild just the infill. The existing scene instance inherits the prefab changes.
    [MenuItem("Tools/校園/只重建建築銜接步道")]
    public static void UpdateBuildingWalks()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode ||
            scene.name != "FirstPerson_CCU_Gate" || !EngRoot(scene))
            throw new InvalidOperationException("請在主場景的編輯模式下重建建築步道。");

        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            BuildingWalks(root.transform, EngRoot(scene));
            AssetDatabase.SaveAssetIfDirty(AssetDatabase.LoadMainAssetAtPath(MeshPath));
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool saved);
            if (!saved) throw new InvalidOperationException("無法儲存 " + PrefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    // Positions and UV projections are measured on the inner edges of engBuilding's FBX slabs.
    // The prefab has an identity transform. Keep UVs in building space even if the campus rotates.
    sealed class WalkSurface
    {
        readonly Transform eng;
        readonly Solid mesh = new(1);
        readonly float scale, height;
        readonly Vector2 offset;

        public WalkSurface(Transform eng, float scale, Vector2 offset, float height = WalkTop)
        {
            this.eng = eng;
            this.scale = scale;
            this.offset = offset;
            this.height = height;
        }

        Vector3 World(Vector2 p, float y) => eng.TransformPoint(p.x, y, p.y);

        // Convex paving panel. Fan triangles share the same planar mapping at corners.
        public void Panel(params Vector2[] points)
        {
            int start = mesh.v.Count;
            foreach (var p in points) mesh.Add(World(p, height), Vector3.up, offset + p * scale);
            for (int i = 2; i < points.Length; i++)
                mesh.Tri(0, start, start + i - 1, start + i, Vector3.up);
        }

        public void Rect(float x0, float z0, float x1, float z1) =>
            Panel(new(x0,z0), new(x1,z0), new(x1,z1), new(x0,z1));

        // Only close exposed edges over grass. No vertical collision faces across a path.
        public void Edge(Vector2 a, Vector2 b)
        {
            var normal = Vector3.Cross(World(b,0) - World(a,0), Vector3.up).normalized;
            int V(Vector2 p, float y) => mesh.Add(World(p,y), normal, offset + new Vector2(Vector2.Distance(a,p),y)*scale);
            int i = V(a,height), j = V(b,height), k = V(b,0), l = V(a,0);
            mesh.Tri(0,i,j,k,normal);
            mesh.Tri(0,i,k,l,normal);
        }

        public void Save(Transform parent, string label, string name, string material, bool collider = true)
        {
            var go = SetMesh(parent, label, name, mesh.ToMesh(name), new[] { LoadMaterial(material) }, collider);
            go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    const string Slabs = "Assets/EngineeringBuilding/Gray_Stone_Slabs ";
    // 平面.007/.008 are already solid at WalkTop. Use their original collider and lift only the finish.
    const float LawnFinish = WalkTop + .006f;

    static void BuildingWalks(Transform root, Transform eng)
    {
        var group = Child(root, "建築銜接步道");
        var csie = new WalkSurface(eng, -.002207595f, new(.569798f,.959615f));
        const float south = 305.4815f;
        // 平面.009, including the curved return outside the pink trumpet tree.
        csie.Rect(8.6f,south,102.1f,312.05f);
        csie.Panel(new(102.1f,south), new(106.3982f,south), new(107.3968f,305.8438f),
            new(108.0937f,306.68f), new(108.5384f,308.4456f), new(108.5384f,312.05f), new(102.1f,312.05f));
        csie.Rect(102.1f,312.05f,108.5384f,378.5f);
        csie.Edge(new(102.1f,378.5f),new(108.5384f,378.5f));
        // Continue around to the rear stairs and the existing car park, between the trees.
        csie.Rect(8.6f,312.05f,12.1f,331);
        csie.Rect(8.6f,331,84.1f,334.5f);
        csie.Rect(8.6f,334.5f,12.1f,LotZ0);
        csie.Rect(37,334.5f,39.5f,LotZ0);
        csie.Rect(LotX1,334.5f,84.1f,LotZ1);
        csie.Edge(new(8.6f,south),new(8.6f,LotZ0));
        csie.Edge(new(12.1f,LotZ0),new(12.1f,334.5f));
        csie.Edge(new(12.1f,334.5f),new(37,334.5f));
        csie.Edge(new(39.5f,334.5f),new(LotX1,334.5f));
        csie.Edge(new(37,334.5f),new(37,LotZ0));
        csie.Edge(new(39.5f,LotZ0),new(39.5f,334.5f));
        csie.Edge(new(LotX1,334.5f),new(LotX1,LotZ0));
        csie.Edge(new(LotX1,LotZ1),new(84.1f,LotZ1));
        csie.Save(Child(root,"資工館人行道"),"入口步道","CsieEntrancePaths",Slabs+"1.mat");

        var second = new WalkSurface(eng, -.00625f, new(1.380317f,2.62682f));
        second.Panel(new(133.5385f,309.06f),new(133.5385f,308.4456f),new(133.9832f,306.68f),
            new(134.6801f,305.8438f),new(135.6787f,south),new(187.81f,south),new(187.81f,309.06f));
        second.Rect(133.5385f,309.06f,137.83f,459.04f);
        // The two staircases project into the recesses between the three wings.
        foreach (float z in new[] { 324.04f, 399.04f })
        {
            // Fill the side gaps too, ending at the courtyard stone. Leave the stairs themselves intact.
            second.Rect(137.83f,z,138.42f,z+30);
            second.Rect(138.42f,z,151.811f,z+2.5f);
            second.Rect(138.42f,z+28,151.811f,z+30);
        }
        second.Edge(new(133.5385f,459.04f),new(137.83f,459.04f));
        second.Edge(new(187.81f,309.06f),new(187.81f,south));
        second.Save(group,"工學院二館","Engineering2Walk",Slabs+"3.mat");

        // The management building has a broad lawn on the diagonal approach. Widen the path at the doors.
        var management = new WalkSurface(eng,-.00613158f,new(.80938f,1.13761f),LawnFinish);
        management.Panel(new(11,88),new(108.543f,88),new(108.5454f,96),new(11,96));
        management.Rect(11,96,18,161);
        management.Panel(new(101.3f,96),new(108.5454f,96),new(108.5638f,161),new(101.3f,161));
        management.Panel(new(11,161),new(108.5638f,161),new(108.5651f,165.4659f),
            new(108.1668f,167.2958f),new(107.4457f,168.2139f),new(106.3618f,168.5343f),
            new(102.0384f,168.4815f),new(17.5f,168.4815f),new(14.4246f,168.5343f),
            new(12.7281f,167.9917f),new(11.5568f,166.5333f),new(10.9734f,163.9684f),new(11,161.9815f));
        float Diagonal(float x) => 14.5088f + (x-19.656f) * (64.3667f-14.5088f)/(106.0159f-19.656f);
        management.Panel(new(61,Diagonal(61)),new(64.6f,Diagonal(64.6f)),new(64.6f,64),new(61,64));
        management.Panel(new(61,64),new(64.6f,64),new(65.5f,88),new(55.5f,88));
        management.Save(group,"管理學院","ManagementWalk",Slabs+"5.mat",false);

        var hall = new WalkSurface(eng,-.01f,new(1.139053f,2.802038f),LawnFinish);
        hall.Panel(new(21,208),new(21,192.9176f),new(21.4001f,191.5942f),new(22.1127f,190.8815f),
            new(23.4361f,190.4815f),new(106.3657f,190.4815f),new(107.3802f,190.8495f),
            new(108.0888f,191.6998f),new(108.5384f,193.4846f),new(108.5384f,208));
        hall.Rect(21,208,28.6f,266);
        hall.Rect(101.8f,208,108.5384f,266);
        hall.Panel(new(21,266),new(108.5384f,266),new(108.5384f,280.5174f),new(108.0937f,282.283f),
            new(107.3968f,283.1192f),new(106.3982f,283.4815f),new(24.0607f,283.4815f),
            new(22.4308f,282.9887f),new(21.4927f,282.0507f),new(21,280.4208f));
        hall.Save(group,"大禮堂","AuditoriumWalk",Slabs+"4.mat",false);

        const string AvenueSlabs = "Assets/CCU_Gate_Additions/EntranceRefit/Materials/Gray_Stone_Slabs.mat";
        var wings = new WalkSurface(eng,1,new(137.5f,489));
        // The west rear placeholder block was replaced by CCU_Liberal_Building; keep only the east rear block walk.
        {
            const int side = 1;
            float X(float d) => -137.5f + side*d;
            wings.Rect(X(16.5f),134.5f,X(37),138.5f);
            wings.Rect(X(37),132.5f,X(85),136.5f);
            wings.Rect(X(33),138.5f,X(37),159.5f);
            wings.Rect(X(33),132.5f,X(37),134.5f);
            void Edge(float a,float b,float c,float d) => wings.Edge(new(X(a),b),new(X(c),d));
            Edge(33,134.5f,16.5f,134.5f);
            Edge(16.5f,138.5f,33,138.5f);
            Edge(33,138.5f,33,159.5f);
            Edge(33,159.5f,37,159.5f);
            Edge(33,132.5f,33,134.5f);
            Edge(85,132.5f,33,132.5f);
            Edge(85,136.5f,85,132.5f);
        }
        wings.Save(group,"大道兩側後棟","CampusWingWalk",AvenueSlabs);

        // Social Science Building: connect to Campus Avenue (west), east crossroad (south),
        // engBuilding east road 平面.009 (east, matching its rounded SE corner), and wrap the north edge.
        var socSci = new WalkSurface(eng,1,new(137.5f,489));
        socSci.Rect(-121f,12.5f,-17f,24.45f);
        socSci.Panel(new(-17f,12.5f),new(-12.49f,12.5f),new(-11.81f,12.746f),
            new(-11.348f,13.301f),new(-11f,14.683f),new(-11f,24.45f),new(-17f,24.45f));
        socSci.Rect(-17f,24.45f,-11f,94.17f);
        socSci.Rect(-121f,24.45f,-108.29f,94.17f);
        socSci.Rect(-72.6f,92.93f,-36.08f,94.17f);
        socSci.Rect(-121f,94.17f,-11f,100.5f);
        socSci.Edge(new(-121f,100.5f),new(-11f,100.5f));
        socSci.Save(group,"社科院","SocSciWalk",AvenueSlabs);

        // Liberal Arts Building: connect to Campus Avenue (east) and west crossroad (south),
        // plus a 4 m perimeter sidewalk around the west and north sides.
        var liberal = new WalkSurface(eng,1,new(137.5f,489));
        liberal.Rect(-243f,12.5f,-154f,25.54f);
        liberal.Rect(-168.25f,25.54f,-154f,87.54f);
        liberal.Rect(-169.05f,87.54f,-154f,144.04f);
        liberal.Rect(-243f,25.54f,-239.05f,45.2f);
        liberal.Rect(-239.05f,41.74f,-229.75f,45.2f);
        liberal.Rect(-233.75f,45.2f,-229.75f,144.04f);
        liberal.Rect(-209.25f,142.04f,-181.25f,144.04f);
        liberal.Rect(-233.75f,144.04f,-154f,148f);
        liberal.Edge(new(-243f,12.5f),new(-243f,45.2f));
        liberal.Edge(new(-243f,45.2f),new(-233.75f,45.2f));
        liberal.Edge(new(-233.75f,45.2f),new(-233.75f,148f));
        liberal.Edge(new(-233.75f,148f),new(-154f,148f));
        liberal.Save(group,"文學院","LiberalWalk",AvenueSlabs);

        WalkPlanters(group,eng);
        NorthAvenueIslands(group);
        new ActivityCourt(group,eng).Build();
    }

    static void WalkPlanters(Transform group, Transform eng)
    {
        var beds = new PM();
        var soil = LoadMaterial("Assets/Materials/Campus/CampusTreePit_Soil.mat");
        var rim = LoadMaterial("Assets/Materials/Curb.mat");
        void Bed(float x0, float z0, float x1, float z1, float top)
        {
            const float lip = .07f;
            void Panel(Material mat, float a, float b, float c, float d) =>
                beds.Poly(mat, new[] { eng.TransformPoint(a,top,b), eng.TransformPoint(a,top,d),
                    eng.TransformPoint(c,top,d), eng.TransformPoint(c,top,b) });
            Panel(soil,x0,z0,x1,z1);
            Panel(rim,x0-lip,z0-lip,x1+lip,z0);
            Panel(rim,x0-lip,z1,x1+lip,z1+lip);
            Panel(rim,x0-lip,z0,x0,z1);
            Panel(rim,x1,z0,x1+lip,z1);
        }
        // Match the trees and hedge runs in RouteGarden.BendEdge and CsieAndEng2.
        void Pit(float x, float z, float top) => Bed(x-.6f,z-.6f,x+.6f,z+.6f,top+.009f);
        foreach (float z in new[]{310f,317.5f,325f,357f,365f,373f}) Pit(106.7f,z,WalkTop);
        Bed(134.9f,308.7f,136.1f,330.7f,WalkTop+.009f);
        Bed(134.9f,360.2f,136.1f,383.8f,WalkTop+.009f);
        for (int i=0; i<8; i++) Pit(30+i*64f/7,282,LawnFinish);
        foreach (float z in new[]{196f,203.33f,210.67f,218f,258f,267f,276f}) Pit(106,z,LawnFinish);
        Bed(106.45f,88.1f,107.55f,99.5f,LawnFinish+.009f);
        Bed(105.4f,140.4f,107.55f,150.6f,LawnFinish+.009f);
        Bed(106.45f,150.75f,107.55f,162.5f,LawnFinish+.009f);

        // Tree pits and hedge beds along Social Science and Liberal Arts sidewalks.
        for (float x = -109.5f; x <= -25.4f; x += 12f) Pit(x, 17f, WalkTop);
        for (float z = 22f; z <= 99.1f; z += 11f) Pit(-116.5f, z, WalkTop);
        Bed(-113.25f, 26f, -111.75f, 34f, WalkTop + .009f);
        Bed(-113.25f, 70f, -111.75f, 78f, WalkTop + .009f);

        for (float x = -237.5f; x <= -165.4f; x += 12f) Pit(x, 17f, WalkTop);
        for (float z = 22f; z <= 143.1f; z += 11f) Pit(-158.5f, z, WalkTop);
        Bed(-163.25f, 26f, -161.75f, 34f, WalkTop + .009f);
        Bed(-163.25f, 70f, -161.75f, 78f, WalkTop + .009f);
        Bed(-163.25f, 114f, -161.75f, 122f, WalkTop + .009f);

        var mesh = beds.ToMesh("CampusWalkPlanters",out var materials);
        SetMesh(group,"植栽框","CampusWalkPlanters",mesh,materials,false)
            .GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
    }
}
