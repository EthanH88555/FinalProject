using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Random = System.Random;

public static partial class CampusAvenueBuilder
{
    const string RouteName = "CampusRoutePlanting";
    const string RoutePath = "Assets/Prefabs/" + RouteName + ".prefab";

    [MenuItem("Tools/校園/只重建橋頭至資工館植栽")]
    static void PlantingMenu() => Debug.Log(BuildRoutePlanting());

    // Independent of the road rebuild. Only mount the nested prefab once, so future
    // planting passes don't serialize the existing roads, parking, signs or bus stop.
    public static string BuildRoutePlanting()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode || scene.path != ScenePath)
            throw new InvalidOperationException("請先離開播放模式，開啟 FirstPerson_CCU_Gate。");
        var eng = EngRoot(scene);
        if (!eng || !GameObject.Find(InstanceName)) throw new InvalidOperationException("需要工學院模型與校園大道。");
        Physics.SyncTransforms();
        var plan = new RouteGarden(eng);
        var preview = EditorSceneManager.NewPreviewScene();
        try
        {
            var root = EditorUtility.CreateGameObjectWithHideFlags(RouteName, HideFlags.None);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, preview);
            plan.Grow(root.transform);
            PrefabUtility.SaveAsPrefabAsset(root, RoutePath, out var saved);
            if (!saved) throw new Exception("無法儲存 " + RoutePath);
        }
        finally { EditorSceneManager.ClosePreviewScene(preview); }

        var host = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            if (AttachRoutePlanting(host.transform))
            {
                PrefabUtility.SaveAsPrefabAsset(host, PrefabPath, out var saved);
                if (!saved) throw new Exception("無法儲存 " + PrefabPath);
            }
        }
        finally { PrefabUtility.UnloadPrefabContents(host); }
        return plan.Report();
    }

    static bool AttachRoutePlanting(Transform host)
    {
        if (host.Find(RouteName)) return false;
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(RoutePath);
        if (!source) return false;
        PrefabUtility.InstantiatePrefab(source, host);
        return true;
    }

    // Reference screenshots, 2026-12-14. All coordinates are in the engBuilding frame.
    // The east arm begins at x=-137.5, z=0. Surface selection is deliberately strict:
    // never plant on a building, tarmac, crossing, parking bay, wall or in the lake.
    sealed class RouteGarden
    {
        // Seed and per-area offsets reproduce the original 2026-12-14 layout.
        const int Seed = 121401;
        readonly Transform eng;
        readonly GameObject street, shade, bloom, sapling, understory;
        readonly List<Vector2> trunks = new();
        readonly List<string> totals = new();
        Random rng;
        Transform group;
        Solid beds, pits;
        int count, first, planted, shrubs;
        enum Site { Lawn, Walk, Island }
        enum Form { Street, Shade, Bloom, Column, Understory }

        public RouteGarden(Transform eng)
        {
            this.eng = eng;
            street = AssetDatabase.LoadAssetAtPath<GameObject>(TreePrefabPath);
            shade = TreeBuilder.RouteTree(TreeBuilder.RouteForm.Shade);
            bloom = TreeBuilder.RouteTree(TreeBuilder.RouteForm.Bloom);
            sapling = TreeBuilder.RouteTree(TreeBuilder.RouteForm.Sapling);
            understory = TreeBuilder.RouteTree(TreeBuilder.RouteForm.Understory);
            var previous = GameObject.Find(InstanceName).transform.Find(RouteName);
            foreach (var c in Object.FindObjectsByType<CapsuleCollider>())
                if (c.name == "Trunk_Collider" && c.gameObject.scene == eng.gameObject.scene &&
                    (!previous || !c.transform.IsChildOf(previous)))
                {
                    var p = eng.InverseTransformPoint(c.transform.position);
                    trunks.Add(new(p.x,p.z));
                }
        }

        float Range(float lo, float hi) => R(rng, lo, hi);

        bool Surface(Vector2 p, Site site, out float y)
        {
            y = 0;
            var from = eng.TransformPoint(p.x, 40, p.y);
            var hit = Physics.RaycastAll(from, Vector3.down, 41, ~0, QueryTriggerInteraction.Ignore)
                // Sample the original soil under the new paving so existing rows survive a planting rebuild.
                .Where(h => h.collider.name != "Trunk_Collider" &&
                    !(h.collider is MeshCollider m && m.sharedMesh &&
                      m.sharedMesh.name is "CsieEntrancePaths" or "Engineering2Walk" or "CampusWingWalk" or "ActivityWalk")).OrderBy(h => h.distance).FirstOrDefault();
            if (!hit.collider) return false;
            string name = hit.collider.name;
            y = hit.point.y - eng.position.y;
            if (site == Site.Island) return y > .18f && y < .24f && name.Contains("分隔島");
            if (site == Site.Walk)
                return Mathf.Abs(y-.17f) < .015f && (name is "平面.001" or "平面.003" or "平面.004" or "平面.006"
                    or "平面.009" or "Crossroad_North_Sidewalk" or "Crossroad_South_Sidewalk");
            return y < .2f && y >= -.04f && (name.Contains("Ground") || name is "圓形.001" or "平面.007" or "平面.008");
        }

        static Random StreamAt(int drawsBefore)
        {
            var stream = new Random(Seed);
            for (int i = 0; i < drawsBefore; i++) stream.NextDouble();
            return stream;
        }

        void Begin(Transform parent, string name, int drawsBefore, int treesBefore)
        {
            group = Child(parent, name);
            rng = StreamAt(drawsBefore);
            first = treesBefore;
            planted = 0;
            beds = new Solid(4);
            pits = new Solid(2);
        }

        void End()
        {
            totals.Add($"{group.name} {planted}");
            if (beds.v.Count > 0) Detail("Shrubs", beds, BedMaterials());
            if (pits.v.Count > 0) Detail("TreePits", pits, new[] {
                LoadMaterial("Assets/Materials/Campus/CampusTreePit_Soil.mat"), LoadMaterial("Assets/Materials/Curb.mat") });
        }

        void Detail(string label, Solid data, Material[] materials)
        {
            var name = RouteName + "_" + group.name + "_" + label;
            string path = "Assets/Road/Meshes/" + name + ".asset";
            var mesh = data.ToMesh(name);
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!old) AssetDatabase.CreateAsset(mesh, path);
            else
            {
                EditorUtility.CopySerialized(mesh, old);
                Object.DestroyImmediate(mesh);
                mesh = old;
                AssetDatabase.SaveAssetIfDirty(mesh);
            }
            var go = Child(group, label).gameObject;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            var lod = go.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(Mathf.Clamp(mesh.bounds.size.magnitude / 260f, .08f, .42f), new Renderer[]{renderer}) });
            lod.RecalculateBounds();
        }

        // Square soil cutout with a narrow stone lip, all pieces batched by street section.
        void Pit(Vector2 p, float y)
        {
            void Quad(int mat, float a, float b, float c, float d)
            {
                int V(float x, float z) => pits.Add(new Vector3(p.x+x, y+.007f, p.y+z), Vector3.up);
                int i=V(a,c), j=V(a,d), k=V(b,d), l=V(b,c);
                pits.Tri(mat,i,j,k,Vector3.up);
                pits.Tri(mat,i,k,l,Vector3.up);
            }
            Quad(0,-.56f,.56f,-.56f,.56f);
            foreach (int side in new[]{-1,1})
            {
                Quad(1,side*.56f,side*.64f,-.64f,.64f);
                Quad(1,-.56f,.56f,side*.56f,side*.64f);
            }
        }

        bool Tree(float x, float z, Form form, float size, Site site=Site.Lawn, float spacing=4.5f)
        {
            var p = new Vector2(x,z);
            if (trunks.Any(t => (p-t).sqrMagnitude < spacing*spacing) || !Surface(p,site,out float y)) return false;
            if (site==Site.Walk)
            {
                foreach (var delta in new[]{Vector2.left, Vector2.right, Vector2.up, Vector2.down})
                    if (!Surface(p + delta*.66f,site,out _)) return false;
                Pit(p,y);
            }
            // Every third street tree on the lawn is a sapling, counted within the area from its first number.
            var model = form switch
            {
                Form.Shade => shade,
                Form.Bloom => bloom,
                Form.Understory => understory,
                Form.Street when site != Site.Lawn || (first+planted) % 3 == 0 => sapling,
                _ => street
            };
            var tree = (GameObject)PrefabUtility.InstantiatePrefab(model,group);
            planted++;
            count++;
            tree.name = $"Tree_{group.name}_{first+planted:D3}";
            tree.transform.localPosition = new Vector3(x,y-.018f,z);
            tree.transform.localRotation = Quaternion.Euler(0,Range(0,360),0);
            float w = form==Form.Column ? .63f : Range(.93f,1.08f);
            tree.transform.localScale = new Vector3(w,form==Form.Column ? 1.38f : Range(.94f,1.06f),w)*size;
            trunks.Add(p);
            return true;
        }

        // A row of evenly spaced trunks with a few centimetres of planting variation.
        void Row(Vector2 a, Vector2 b, int n, Form form, float size, Site site=Site.Lawn)
        {
            for (int i=0;i<n;i++)
            {
                var p = Vector2.Lerp(a,b,i/(n-1f)) + new Vector2(Range(-.09f,.09f), Range(-.09f,.09f));
                Tree(p.x,p.y,form,size*Range(.88f,1.09f),site,3.65f);
            }
        }

        // Irregular groups, not a grid. Leave the lawn clear at the sides of each path.
        void Grove(float x0,float z0,float x1,float z1,int n,float spacing,float size)
        {
            for (int tries=0, left=n; tries<n*14 && left>0; tries++)
            {
                float x=Range(x0,x1), z=Range(z0,z1);
                var species = rng.Next(10) switch { < 5 => Form.Shade, < 8 => Form.Street, _ => Form.Column };
                if (Tree(x,z,species,size*Range(.78f,1.15f),Site.Lawn,spacing)) left--;
            }
        }

        void Hedge(Vector2 start, Vector2 end, float radius, float height)
        {
            var d = (end-start).normalized;
            var normal = new Vector2(-d.y,d.x);
            var centre = (start+end)*.5f;
            if (!Surface(centre,Site.Lawn,out float y)) return;
            for (int i=0;i<=6;i++)
            {
                var p = Vector2.Lerp(start,end,i/6f);
                for (int j=-1;j<=1;j++)
                    if (!Surface(p + normal*(j*radius),Site.Lawn,out float h) || Mathf.Abs(h-y)>.03f) return;
            }
            var style = new BedStyle { height=height, lumps=.48f, cardSize=.54f, cards=12, flowers=0 };
            PlantBed(beds,centre,d,(end-start).magnitude*.5f,radius,y-.02f,style,rng);
            shrubs++;
        }

        // Flower tufts use the same leaf-card surface as the team's planted islands.
        // Read only the upper leaves of the existing shrubs, never the surrounding road.
        void Daisies(Transform frame)
        {
            var islands = GameObject.Find(InstanceName).transform.Find("工學院分隔島");
            if (!islands) return;
            var sections = new Solid[] { new(1), new(1), new(1), new(1) };
            var flowers = new Random(125);
            foreach (var filter in islands.GetComponentsInChildren<MeshFilter>())
            {
                var m = filter.sharedMesh;
                if (!m || !m.name.StartsWith("EngineeringShrubs_")) continue;
                var verts = m.vertices;
                var normals = m.normals;
                var toLocal = eng.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                foreach (int sub in new[] {BedLeafA, BedLeafB})
                {
                    var indices = m.GetTriangles(sub);
                    for (int i=0; i+5<indices.Length; i+=6)
                    {
                        int a = indices[i];
                        var p = toLocal.MultiplyPoint3x4((verts[a]+verts[a+2])*.5f);
                        if (p.z>367 || p.y<.44f) continue;
                        float patch = Mathf.PerlinNoise(100+p.x*.52f,100+p.z*.52f);
                        if (flowers.NextDouble() > Mathf.Clamp01((patch-.26f)*1.22f)) continue;
                        var n = toLocal.MultiplyVector(normals[a]).normalized;
                        int section = p.z<70 ? 0 : p.z<180 ? 1 : p.z<295 ? 2 : 3;
                        var facing = (Vector3.up*.6f+n*.45f+Random3(flowers)*.38f).normalized;
                        Card(sections[section],0,p+n*.15f,facing,R(flowers,.081f,.124f),flowers,facing);
                    }
                }
            }
            group = Child(frame,"分隔島小黃花");
            for (int i=0;i<sections.Length;i++)
                if (sections[i].v.Count>0)
                    Detail("Flowers"+i,sections[i],new[]{BedMaterials()[BedFlower]});
        }

        // Stagger the low crowns to screen the exposed horizon on the outside of the bend.
        void Thicket(Vector2 a, Vector2 b, int drawsBefore)
        {
            // Each strip crosses a different stand. A rejected trunk must not reshuffle distant strips.
            rng = StreamAt(drawsBefore);
            int n = Mathf.CeilToInt(Vector2.Distance(a,b)/4.6f);
            for (int i=0; i<n; i++)
            {
                var p = Vector2.Lerp(a,b,i/(float)n);
                for (int attempt=0;attempt<5;attempt++)
                    if (Tree(p.x+Range(-2,2),p.y+Range(-2,2),Form.Understory,Range(.92f,1.56f),Site.Lawn,2.35f)) break;
            }
        }

        public string Report() => $"植栽共 {count} 棵、{shrubs} 叢。"+string.Join("，",totals);

        public void Grow(Transform root)
        {
            var frame = Child(root,"橋頭至資工館");
            frame.SetPositionAndRotation(eng.position,eng.rotation);

            // The two offsets are fixed per area. Only physical spacing depends on earlier areas.
            void Area(string name, int drawsBefore, int treesBefore, Action plant)
            {
                Begin(frame, name, drawsBefore, treesBefore);
                plant();
                End();
            }

            Area("湖畔林地", 0, 0, Lakeside);
            Area("校內東支線", 33213, 104, EastArm);
            Area("管理學院南彎", 42185, 148, ManagementBend);
            Area("管理學院東南", 64478, 305, () => EastBelt(69,108));
            Area("管理學院東北", 96925, 346, () => EastBelt(123,165));
            Area("大禮堂東南", 131476, 387, () => EastBelt(194,229));
            Area("大禮堂東北", 161035, 428, () => EastBelt(245,281));
            Area("彎道林緣", 186488, 469, BendEdge);
            Area("資工館與工二館", 187087, 519, CsieAndEng2);
            Area("林下植被", 0, 576, Understory);   // Each strip sets its own offset.
            Area("校內西支線", 0, 0, WestArm);
            Daisies(frame);
        }

        // Aerial 01:32:34. The largest crown mass is behind the east bridge landing.
        // Leave an open lawn at the water, and the existing west bus stop and plaza alone.
        void Lakeside()
        {
            Row(new(-118,-83),new(-118,-32),7,Form.Shade,1.21f);
            Row(new(-153.8f,-57),new(-156,-30),4,Form.Street,1.28f);
            Grove(-110,-111,-37,-40,87,6.35f,1.45f);
            Grove(-97,-39,-40,-25,12,6.7f,1.24f);
            for (int i=0;i<6;i++)
            {
                float z = -111+i*12;
                Hedge(new(-114,z),new(-112,z+Range(6,11)),Range(.8f,1.6f),Range(.62f,1.15f));
                Hedge(new(-98+i*10,-34),new(-91+i*10,-32),1.4f,.86f);
            }
        }

        // Match the east arm's spacing on the longer west islands, leaving the tips clear.
        void IslandRows(int arm, int side)
        {
            const float inset = 3.8f, spacing = 10f;
            Vector2 Centre(float u) => new(arm*u - 137.5f, side*(ArmIsle0 + ArmIsle1)*.5f);
            foreach (var (lo,hi) in IsleRuns(arm))
            {
                int trees = 1 + Mathf.RoundToInt((hi - lo - 2*inset)/spacing);
                Row(Centre(lo + inset), Centre(hi - inset), trees, Form.Street, 1.02f, Site.Island);
            }
        }

        void WestArm()
        {
            foreach (int side in new[]{-1,1}) IslandRows(-1, side);
        }

        // Street views 01:25–01:26. Existing yellow flowers stay underneath small
        // island trees. Keep the central zebra crossing and all warning posts clear.
        void EastArm()
        {
            foreach (int side in new[]{-1,1})
            {
                IslandRows(1, side);
                Row(new(-114,side*10.15f),new(-81,side*10.15f),5,Form.Street,1.18f,Site.Walk);
                Row(new(-66,side*10.15f),new(-26,side*10.15f),6,Form.Street,1.16f,Site.Walk);
            }
            Row(new(-110,-24),new(-84,-24),4,Form.Bloom,1.4f);
            Row(new(-61,-24),new(-34,-24),4,Form.Shade,1.28f);
            Hedge(new(-112,-20),new(-86,-20),1.05f,.73f);
            Hedge(new(-65,-20),new(-33,-20),1.15f,.91f);
        }

        // 01:26–01:28, curving around the management building. The trees on
        // the outside of the bend have a dense evergreen backdrop.
        void ManagementBend()
        {
            var along = new Vector2(Mathf.Cos(Mathf.PI/6),.5f);
            var across = new Vector2(-along.y,along.x);
            Vector2 Bend(float u,float v) => new Vector2(19.5f,0) + along*u + across*v;
            foreach (int side in new[]{-1,1})
            {
                Row(Bend(13,10.2f*side),Bend(44,10.2f*side),5,Form.Street,1.2f,Site.Walk);
                Row(Bend(59,10.2f*side),Bend(99,10.2f*side),6,Form.Street,1.24f,Site.Walk);
            }
            Row(new(5,-10.2f),new(19,-10.2f),3,Form.Street,1.2f,Site.Walk);
            Row(Bend(8,16),Bend(90,16),10,Form.Shade,1.17f);
            Row(Bend(7,25),Bend(83,25),8,Form.Shade,1.32f);
            Row(Bend(9,34),Bend(64,34),7,Form.Street,1.4f);
            Row(Bend(5,46),Bend(58,46),6,Form.Shade,1.15f);
            Row(new(14,20),new(14,75),7,Form.Street,1.22f);
            for (int i=0;i<16;i++)
            {
                float u=6+i*7.3f;
                var p=Bend(u,-Range(15,19));
                Tree(p.x,p.y,i%4==1 ? Form.Column : Form.Shade,Range(1.17f,1.68f));
                if (i%3!=2) Hedge(Bend(u,-14),Bend(u+6,-14),1.2f,Range(.7f,1.4f));
            }
            Grove(2,-39,52,-17,25,5.5f,1.4f);
            Grove(52,-23,92,1,24,5.6f,1.43f);
            Grove(92,1,139,22,26,5.4f,1.47f);
            Grove(118,22,149,43,15,5.4f,1.44f);
        }

        // 01:28–01:30. A continuous belt along the eastern campus boundary,
        // with openings opposite the paths. Layer low shrubs in front of the taller
        // irregular edge instead of raising or replacing the playable ground.
        void EastBelt(int lo, int hi)
        {
            foreach (float x in new[]{111f,131.15f})
                Row(new(x,lo),new(x,hi),6,Form.Street,1.16f,Site.Walk);
            for (int i=0;i<4;i++)
            {
                float z = lo-3+(hi-lo+5)*i/4f;
                float length = (hi-lo+5)/4f;
                Hedge(new(137,z),new(137,z+length),1.1f,Range(.65f,1.08f));
                Hedge(new(139.4f,z-1),new(140,z+length+.5f),1.85f,Range(1.32f,2.08f));
                Tree(Range(140,143),z+1, i%3==2 ? Form.Column : Form.Shade,Range(1.1f,1.45f));
            }
            Grove(145,lo-5,161,hi+3,14,5.3f,1.44f);
            Grove(163,lo-4,181,hi+4,11,6.2f,1.4f);
        }

        void BendEdge()
        {
            Grove(135,39,174,62,20,5.2f,1.41f);
            Grove(144,168,162,188,7,5.3f,1.31f);
            Row(new(136,167),new(136,183.5f),3,Form.Bloom,1.19f);
            Row(new(135,238),new(135,270),5,Form.Bloom,1.14f);
            Row(new(135,79),new(135,103),4,Form.Street,1.12f);
            // Keep lawn and views of doors open across the management and auditorium stairs.
            Row(new(106,79),new(106,103),4,Form.Street,1.02f);
            Row(new(106,141),new(106,163),4,Form.Street,1.05f);
            Row(new(106,196),new(106,218),4,Form.Street,1.03f);
            Row(new(106,258),new(106,276),3,Form.Street,1.03f);
            Hedge(new(107,81),new(107,99),.73f,.55f);
            Hedge(new(107,145),new(107,162),.72f,.62f);
        }

        // 01:31, CSIE and Engineering 2. Keep the existing 21 west-side tree
        // pits, 15 parallel bays, parking gap, car park and north grove untouched.
        void CsieAndEng2()
        {
            Row(new(131.3f,311),new(131.3f,363),8,Form.Street,1.11f,Site.Walk);
            Row(new(135.5f,310),new(135.5f,330),4,Form.Shade,.98f);
            Row(new(135.5f,361),new(135.5f,383),4,Form.Shade,1.04f);
            Row(new(106.7f,310),new(106.7f,325),3,Form.Bloom,1.02f);
            Row(new(106.7f,357),new(106.7f,373),3,Form.Street,1.03f);
            Hedge(new(135.5f,309),new(135.5f,328),.77f,.64f);
            Hedge(new(135.5f,364),new(135.5f,381),.84f,.57f);
            Row(new(141,304),new(180,304),6,Form.Shade,1.02f,Site.Walk);
            Row(new(30,282),new(94,282),8,Form.Shade,1.17f);
            Row(new(34,285),new(99,285),9,Form.Street,1.04f,Site.Walk);
            Row(new(36,169.8f),new(95,169.8f),8,Form.Street,1.16f,Site.Walk);
            Row(new(36,189),new(95,189),8,Form.Street,1.16f,Site.Walk);
        }

        void Understory()
        {
            Thicket(new(-105,-105),new(-99,-37), 194245);
            Thicket(new(-109,-53),new(-39,-48), 194353);
            Thicket(new(-84,-91),new(-39,-86), 194476);
            Thicket(new(-79,-36),new(-41,-34), 194539);
            Thicket(new(-14,-28),new(42,-25), 194617);
            Thicket(new(20,-21),new(118,21), 194725);
            Thicket(new(34,-34),new(133,17), 194908);
            Thicket(new(126,13),new(152,63), 195112);
            Thicket(new(151,59),new(148,181), 195223);
            Thicket(new(147,186),new(154,278), 195448);
            Thicket(new(171,42),new(165,282), 195610);
        }
    }
}
