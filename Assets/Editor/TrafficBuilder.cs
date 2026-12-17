using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using Turn = TrafficNetwork.Turn;

/// <summary>
/// Tools → 交通 → 建立車流與行人: NPC traffic and pedestrians.
/// Makes the vehicle and pedestrian prefabs (Assets/Prefabs/Traffic) from the Blender models in Assets/Models/Traffic
/// (made by Tools/Blender/traffic_models.py; the pedestrians' skinned bodies go into Assets/Traffic/TrafficMeshes.asset),
/// the materials (Assets/Materials/Traffic), the lane and sidewalk graph (Assets/Traffic/TrafficNetwork.asset) and the
/// scene object "Traffic" (TrafficSystem). Running it again replaces all of these (hand edits to them are lost:
/// change this script or the Blender script instead). The number of vehicles / people is on the Traffic object.
///
/// The road table (Roads) follows ShennongRoadBuilder / DistrictRoadsBuilder: centre lines, lane offsets and the stop
/// lines measured in the scene. Junctions are found where the centre lines meet. Roads that are added or moved there
/// must be changed here too, then run this again.
/// </summary>
public static partial class TrafficBuilder
{
    const string ScenePath = "Assets/Scenes/FirstPerson_CCU_Gate.unity";
    const string DataDir = "Assets/Traffic";
    const string NetworkPath = DataDir + "/TrafficNetwork.asset";
    const string MeshPath = DataDir + "/TrafficMeshes.asset";
    const string MatDir = "Assets/Materials/Traffic";
    const string PrefabDir = "Assets/Prefabs/Traffic";
    const string InstanceName = "Traffic";

    [MenuItem("Tools/交通/建立車流與行人")]
    static void Menu()
    {
        try { Debug.Log(Build()); }
        catch (Exception e) { EditorUtility.DisplayDialog("車流與行人", e.Message, "OK"); throw; }
    }

    [MenuItem("Tools/交通/只更新路網（不重做車輛與行人模型）")]
    static void MenuNetwork()
    {
        try { Debug.Log(BuildNetworkOnly()); }
        catch (Exception e) { EditorUtility.DisplayDialog("車流與行人", e.Message, "OK"); throw; }
    }

    [MenuItem("Tools/交通/只重做車輛與行人模型（不動場景）")]
    static void MenuModels()
    {
        try { Debug.Log(BuildModelsOnly()); }
        catch (Exception e) { EditorUtility.DisplayDialog("車流與行人", e.Message, "OK"); throw; }
    }

    // Remakes the vehicle and pedestrian prefabs, their meshes and materials in place (same files, so the scene's
    // Traffic object keeps pointing at them): the scene is not opened, changed or saved.
    public static string BuildModelsOnly()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        Folders();
        Materials();
        StartMeshes();
        var prefabs = BuildVehicles();
        BuildPedestrian();
        AssetDatabase.SaveAssets();
        int tris = usedMeshes.Sum(m => { int t = 0; for (int i = 0; i < m.subMeshCount; i++) t += (int)m.GetIndexCount(i) / 3; return t; });
        return $"車輛與行人模型完成：{prefabs.Count} 種車輛、行人模型（網格合計 {tris:N0} 個三角形）；場景沒有修改。";
    }

    static void CheckScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        if (EditorSceneManager.GetActiveScene().path != ScenePath) throw new Exception("請先打開 " + ScenePath + " 再執行。");
    }

    public static string Build()
    {
        CheckScene();
        Folders();
        Materials();
        StartMeshes();
        var prefabs = BuildVehicles();
        var ped = BuildPedestrian();
        AssetDatabase.SaveAssets();
        prefabs = prefabs.Select(p => (AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GetAssetPath(p.go)), p.weight)).ToList();
        var net = BuildNetwork(out string report);
        PlaceInScene(net, prefabs, AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GetAssetPath(ped)));
        return $"車流與行人完成：{prefabs.Count} 種車輛、行人模型、{net.segments.Count(s => !s.connection)} 條車道、" +
               $"{net.segments.Count(s => s.connection)} 條路口路徑、{net.nodes.Length} 個路口、{net.pedEdges.Length} 段人行路線、" +
               $"{net.crosswalks.Length} 條斑馬線；場景已存檔。{report}";
    }

    public static string BuildNetworkOnly()
    {
        CheckScene();
        Folders();
        var net = BuildNetwork(out string report);
        return $"路網更新完成：{net.segments.Count(s => !s.connection)} 條車道、{net.segments.Count(s => s.connection)} 條路口路徑、{net.pedEdges.Length} 段人行路線。{report}";
    }

    static void Folders()
    {
        if (!AssetDatabase.IsValidFolder(DataDir)) AssetDatabase.CreateFolder("Assets", "Traffic");
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Materials", "Traffic");
        if (!AssetDatabase.IsValidFolder(PrefabDir)) AssetDatabase.CreateFolder("Assets/Prefabs", "Traffic");
    }

    // ═════════════════════════ road table ═════════════════════════

    // Daxue Rd's frame (as ShennongRoadBuilder): x' along the road (east-south-east), z' across (0 = south kerb face)
    static readonly float Sin = Mathf.Sin(20f * Mathf.Deg2Rad), Cos = Mathf.Cos(20f * Mathf.Deg2Rad);
    static Vector2 DW(float xp, float zp) => new Vector2(xp * Cos + zp * Sin, 150f - xp * Sin + zp * Cos);
    static float XpOnCentre(float x) => (x - 11f * Sin) / Cos;   // x' where Daxue's centre line (z' 11) has world x

    enum End { Junction, Sink, UTurn }

    sealed class Road
    {
        public string Name;
        public Vector2 A, B;              // centre line
        public float[] Lanes;             // lane centres, right of the direction of travel, inner first
        public float Speed = 11.1f;       // m/s
        public int Rank = 1;              // the higher-ranked road at a junction without lights has right of way
        public float Hw;                  // half width kerb to kerb (for the default stop lines)
        public bool Crosswalks;           // as DistrictRoadsBuilder: crosswalks where two such roads meet
        public End EndA = End.Junction, EndB = End.Junction;
        public float Length => Vector2.Distance(A, B);
        public Vector2 Dir => (B - A).normalized;
        public Vector2 At(float u) => A + Dir * u;
    }

    static readonly float DaxueYunong = XpOnCentre(-173f), DaxueFunong = XpOnCentre(172.6f);

    static List<Road> Roads() => new List<Road>
    {
        new Road { Name = "神農路", A = new Vector2(0f, -240.5f), B = new Vector2(0f, DW(XpOnShennong, 11f).y), Lanes = new[] { 3.5f, 7f },
                   Rank = 4, Hw = 10.25f },
        new Road { Name = "大學路", A = DW(-327f, 11f), B = DW(DaxueFunong, 11f), Lanes = new[] { 2.125f, 8.625f }, Speed = 13.9f, Rank = 5,
                   Hw = 11f, EndA = End.Sink },
        new Road { Name = "升學路", A = DW(DistrictRoadsBuilder.ShengxueX, -70f), B = DW(DistrictRoadsBuilder.ShengxueX, 11f),
                   Lanes = new[] { 2f }, Rank = 2, Speed = 7f, Hw = 4f, EndA = End.Sink, Crosswalks = true },
        new Road { Name = "裕農路", A = new Vector2(-173f, -240.5f), B = DW(DaxueYunong, 11f), Lanes = new[] { 1.875f, 5.625f }, Rank = 3,
                   Hw = 7.5f, Crosswalks = true },
        new Road { Name = "富農路", A = new Vector2(172.6f, -240.5f), B = DW(DaxueFunong, 11f), Lanes = new[] { 1.95f, 5.95f }, Rank = 3,
                   Hw = 8f, Crosswalks = true },
        new Road { Name = "三興路", A = new Vector2(-173f, -240.5f), B = new Vector2(172.6f, -240.5f), Lanes = new[] { 2.5f }, Speed = 9.7f,
                   Rank = 2, Hw = 5f, Crosswalks = true },
        new Road { Name = "公園路北", A = new Vector2(-96.7f, -71f), B = new Vector2(96.7f, -71f), Lanes = new[] { 1.75f, 5.25f }, Speed = 9.7f,
                   Rank = 2, Hw = 7f },
        new Road { Name = "公園路南", A = new Vector2(-96.7f, -189.5f), B = new Vector2(96.7f, -189.5f), Lanes = new[] { 1.75f, 5.25f },
                   Speed = 9.7f, Rank = 2, Hw = 7f },
        new Road { Name = "公園路_西側", A = new Vector2(-96.7f, -189.5f), B = new Vector2(-96.7f, -71f), Lanes = new[] { 1.75f, 5.25f },
                   Speed = 9.7f, Rank = 2, Hw = 7f },
        new Road { Name = "公園路_東側", A = new Vector2(96.7f, -189.5f), B = new Vector2(96.7f, -71f), Lanes = new[] { 1.75f, 5.25f },
                   Speed = 9.7f, Rank = 2, Hw = 7f },
        new Road { Name = "瑞豐路", A = new Vector2(-173f, -129.1f), B = new Vector2(-96.7f, -129.1f), Lanes = new[] { 1.5f, 4.5f }, Speed = 9.7f,
                   Hw = 6f, Crosswalks = true },
        new Road { Name = "正義路", A = new Vector2(96.7f, -160.1f), B = new Vector2(172.6f, -160.1f), Lanes = new[] { 1.5f, 4.5f }, Speed = 9.7f,
                   Hw = 6f, Crosswalks = true },
        new Road { Name = "文學路", A = new Vector2(-300f, 77f), B = new Vector2(-173f, 77f), Lanes = new[] { 2f }, Speed = 8.3f, Hw = 4f,
                   Crosswalks = true, EndA = End.Sink },
        new Road { Name = "校門路口橫向道路", A = new Vector2(-92f, 81.5f), B = new Vector2(0f, 81.5f), Lanes = new[] { 2.8f }, Speed = 6f,
                   Hw = 7.6f, Crosswalks = true, EndA = End.UTurn },
        new Road { Name = "神農二街", A = new Vector2(-94f, 0f), B = new Vector2(0f, 0f), Lanes = new[] { 2f }, Speed = 6.9f, Hw = 4f, EndA = End.UTurn },
        new Road { Name = "神農一街", A = new Vector2(0f, 0f), B = new Vector2(94f, 0f), Lanes = new[] { 2f }, Speed = 6.9f, Hw = 4f, EndB = End.UTurn },
    };

    // where Shennong's centre line (x 0) meets Daxue's centre line
    static float XpOnShennong => -11f * Sin / Cos;

    // Distance from the junction centre to where a lane coming in on arm `side` of road r stops (the stop line + 0.3 m).
    // side -1: the arm towards r.A (traffic heading A → B), +1: towards r.B. Measured in the scene (stop lines) where the
    // generators place them; otherwise DistrictRoadsBuilder's rule.
    static float Stop(Road r, Node n, int side)
    {
        string j = n.Key;
        if (j == "Wenxue") return DistrictRoadsBuilder.WenxueCrossing(r.Name == "裕農路") + 5.9f;
        switch (r.Name)
        {
            case "神農路":
                if (j == "S") return 15.45f;   // 三興路 has no sidewalks since 2026/12/9: crosswalk and stop line 3.25 m further out
                if (j == "C") return 17.45f;
                if (j == "B") return 17.45f;
                if (j == "Gate") return 12.5f;
                if (j == "Origin") return 9f;
                if (j == "Daxue") return n.Pos.y - 134.8f;
                break;
            case "三興路": if (j == "S") return 16.7f; break;
            case "公園路北": if (j == "B") return 16.7f; break;
            case "公園路南": if (j == "C") return 16.7f; break;
            case "神農一街": case "神農二街": if (j == "Origin") return 16.7f; break;
            case "校門路口橫向道路": if (j == "Gate") return 16.5f; break;
            case "大學路":
                if (j == "Daxue") return side < 0 ? 20.2f + XpOnShennong : 20.2f - XpOnShennong;
                if (j == "Yunong" || j == "Shengxue") return DistrictRoadsBuilder.WestStop(j, side, true);
                if (j == "Funong") return 22.4f;
                break;
            case "裕農路": case "升學路":
                if (j == "Yunong" || j == "Shengxue") return DistrictRoadsBuilder.WestStop(j, side, false);
                break;
            case "富農路": if (j == "Funong") return 26.8f; break;
        }
        if (n.UTurn) return 4f;
        var other = n.Roads.Where(o => o.r != r).Select(o => o.r).OrderByDescending(o => o.Hw).First();
        return other.Hw + (r.Crosswalks && other.Crosswalks ? 6.45f : 4.45f);
    }

    static string NodeKey(Vector2 p)
    {
        if (Near(p, 0f, -240.5f)) return "S";
        if (Near(p, 0f, -189.5f)) return "C";
        if (Near(p, 0f, -71f)) return "B";
        if (Near(p, 0f, 0f)) return "Origin";
        if (Near(p, 0f, 81.5f)) return "Gate";
        if (Near(p, 0f, DW(XpOnShennong, 11f).y)) return "Daxue";
        var west = DW(DistrictRoadsBuilder.ShengxueX, 11f);
        if (Near(p, west.x, west.y)) return "Shengxue";
        if (Near(p, -173f, 77f)) return "Wenxue";
        if (Near(p, -173f, DW(DaxueYunong, 11f).y)) return "Yunong";
        if (Near(p, 172.6f, DW(DaxueFunong, 11f).y)) return "Funong";
        return $"({p.x:F0},{p.y:F0})";
    }

    static bool Near(Vector2 p, float x, float z) => Mathf.Abs(p.x - x) < 2f && Mathf.Abs(p.y - z) < 2f;
    static bool Signalled(string key) => key == "B" || key == "C" || key == "S" || key == "Daxue" || key == "Yunong" || key == "Shengxue" || key == "Wenxue";
    // the road on the controller's mainRoad phase at a signalled junction (the other roads are its crossStreet)
    static string MainRoadAt(string key) => key switch
    {
        "Daxue" or "Yunong" or "Shengxue" => "大學路",
        "Wenxue" => "裕農路",
        _ => "神農路"
    };

    // which turns lane `index` of `count` may take coming in on road r at junction n
    static bool Allowed(Node n, Road r, int index, int count, Turn t)
    {
        if (n.Key == "Origin")   // median closed: right in, right out
            return r.Name == "神農路" ? t == Turn.Straight || t == Turn.Right : t == Turn.Right;
        if (n.Key == "Daxue" && r.Name == "大學路" && index == 1) return t == Turn.Right;   // the side lanes: right only
        if (count < 2) return true;
        return index == 0 ? t != Turn.Right : t == Turn.Straight || t == Turn.Right;
    }

    // ═════════════════════════ materials ═════════════════════════

    static Material atlasMat, glowRed, glowAmber, taxiYellow;
    static Material[] carPaints, scooterPaints, outfits;
    static Texture2D atlasTex;

    // vehicle atlas cells (4 × 4)
    const int Glass = 0, Tire = 1, Rim = 2, Trim = 3, Headlight = 4, Taillight = 5, Plate = 6, BlackPlastic = 7,
        Bed = 8, Seat = 9, Amber = 10, TaxiSign = 12, Floor = 13;
    static readonly int[] AtlasColors =
    {
        0x1B242C, 0x1A1B1D, 0xC9CDD2, 0x3A3D42,
        0xE8EDF2, 0x8A0F12, 0xF2F2EE, 0x26282B,
        0x8B9097, 0x1E1E20, 0xD98A1C, 0x2C2E31,
        0xF6F6F2, 0x2F3236, 0xA8ADB3, 0x6B6F75,
    };
    // metallic, smoothness of each cell: glass, rubber, chrome, trim / lens, tail lens, plate, plastic /
    // bed, seat leather, amber lens, dark frame / taxi sign, floor mat, alloy, spare
    static readonly Vector2[] AtlasGloss =
    {
        new Vector2(.35f, .95f), new Vector2(0f, .12f), new Vector2(.9f, .9f), new Vector2(.3f, .5f),
        new Vector2(.5f, .95f), new Vector2(0f, .92f), new Vector2(0f, .3f), new Vector2(0f, .3f),
        new Vector2(.3f, .45f), new Vector2(0f, .35f), new Vector2(0f, .9f), new Vector2(.2f, .45f),
        new Vector2(0f, .5f), new Vector2(0f, .2f), new Vector2(.7f, .7f), new Vector2(0f, .45f),
    };
    // outfit cells (4 × 2): shirt, trousers, skin, hair / shoes, helmet, visor, bag
    const int Shirt = 0, Pants = 1, Skin = 2, Hair = 3, Shoes = 4, Helmet = 5, Visor = 6;

    static Color C(int hex) => new Color(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f);

    static Material Mat(string name, Color c, float smooth, Texture2D tex = null, Color? glow = null)
    {
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", 0f);
        m.SetTexture("_BaseMap", tex);
        if (glow.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", glow.Value);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        else m.DisableKeyword("_EMISSION");
        EditorUtility.SetDirty(m);
        return m;
    }

    static Texture2D Palette(string name, int w, int h, Color[] cells, bool linear = false)
    {
        string path = $"{DataDir}/{name}.asset";
        var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (!t || t.width != w || t.height != h || t.isDataSRGB == linear)
        {
            if (t) AssetDatabase.DeleteAsset(path);
            t = new Texture2D(w, h, TextureFormat.RGBA32, false, linear) { name = name };
            AssetDatabase.CreateAsset(t, path);
        }
        t.filterMode = FilterMode.Point;
        t.wrapMode = TextureWrapMode.Clamp;
        t.SetPixels(cells);
        t.Apply(false);
        EditorUtility.SetDirty(t);
        return t;
    }

    static void Materials()
    {
        atlasTex = Palette("TrafficAtlas", 4, 4, AtlasColors.Select(C).ToArray());
        atlasMat = Mat("Traffic_VehicleParts", Color.white, 1f, atlasTex);
        var gloss = Palette("TrafficAtlasGloss", 4, 4, AtlasGloss.Select(g => new Color(g.x, 0f, 0f, g.y)).ToArray(), true);
        atlasMat.SetTexture("_MetallicGlossMap", gloss);
        atlasMat.SetFloat("_Metallic", 1f);
        atlasMat.SetFloat("_SmoothnessTextureChannel", 0f);
        atlasMat.EnableKeyword("_METALLICSPECGLOSSMAP");
        glowRed = Mat("Traffic_BrakeLight", C(0xFF2A1A), .5f, null, C(0xFF2010) * 2.2f);
        glowAmber = Mat("Traffic_Blinker", C(0xFFA21C), .5f, null, C(0xFF9010) * 2.2f);
        taxiYellow = Mat("Traffic_Paint_TaxiYellow", C(0xF4C20D), .8f);
        var paints = new (string, int)[]
        {
            ("White", 0xEDEDEA), ("Pearl", 0xDAD7CE), ("Silver", 0xA9ADB2), ("Grey", 0x5D6167), ("Black", 0x16171A),
            ("NavyBlue", 0x1F2E4F), ("Red", 0x9C1B1E), ("DarkGreen", 0x2E4236), ("Champagne", 0xB9A887), ("SkyBlue", 0x6C8FB4),
        };
        carPaints = paints.Select(p => Mat("Traffic_Paint_" + p.Item1, C(p.Item2), .8f)).ToArray();   // clear coat
        // extra weight on white / silver / black, as on the road
        carPaints = carPaints.Concat(new[] { carPaints[0], carPaints[0], carPaints[2], carPaints[4] }).ToArray();
        var sc = new (string, int)[]
        {
            ("White", 0xEEEEEA), ("Black", 0x1B1C1F), ("Red", 0xB3242A), ("Blue", 0x2B5C9E), ("Mint", 0x9FD3C0),
            ("Grey", 0x7C8086), ("Yellow", 0xE6C23A), ("Cream", 0xE9DDBF),
        };
        scooterPaints = sc.Select(p => Mat("Traffic_Scooter_" + p.Item1, C(p.Item2), .72f)).ToArray();

        int[] shirts = { 0xF2F2F0, 0x1E1F24, 0x3A5F9A, 0xB23A3A, 0x5E8C5A, 0xE8C547, 0x8C6BB1, 0xE38B5A, 0x9BB7D4, 0x6E6E73, 0xD9A3B5, 0x2F4F4F, 0xC9B79C, 0x4F7FB0 };
        int[] trousers = { 0x22252B, 0x2F3E5C, 0x4A5A78, 0x7A6A55, 0x3B3B3E, 0xBFB29A, 0x5B4636 };
        int[] skin = { 0xF0C9A6, 0xE2B38E, 0xC9956E, 0xF5D5B8 };
        int[] hair = { 0x141212, 0x2B1F18, 0x4A3526, 0x1E1A1A, 0x6B5038 };
        int[] shoes = { 0xF0F0F0, 0x1C1C1C, 0x5A4632, 0x3D4C6B };
        int[] helmets = { 0xF2F2F2, 0x1C1C1E, 0xC0302C, 0x2F6DB5, 0xF0C419, 0x8FB8DE, 0xE57FA6 };
        var r = new System.Random(1207);
        outfits = new Material[28];
        for (int i = 0; i < outfits.Length; i++)
        {
            var cells = new Color[8];
            cells[Shirt] = C(shirts[r.Next(shirts.Length)]);
            cells[Pants] = C(trousers[r.Next(trousers.Length)]);
            cells[Skin] = C(skin[r.Next(skin.Length)]);
            cells[Hair] = C(hair[r.Next(hair.Length)]);
            cells[Shoes] = C(shoes[r.Next(shoes.Length)]);
            cells[Helmet] = C(helmets[r.Next(helmets.Length)]);
            cells[Visor] = C(0x22262C);
            cells[7] = C(0x3A3A3A);
            var tex = Palette($"TrafficOutfit_{i:00}", 4, 2, cells);
            outfits[i] = Mat($"Traffic_Outfit_{i:00}", Color.white, .25f, tex);
        }
        AssetDatabase.SaveAssets();
    }

    // ═════════════════════════ meshes ═════════════════════════

    // meshes made here (the pedestrians' skinned bodies) go into the traffic mesh asset; the rest are in the FBX files
    static readonly List<Mesh> meshes = new List<Mesh>();

    static void StartMeshes()
    {
        meshes.Clear();
        usedMeshes.Clear();
        if (AssetDatabase.LoadAssetAtPath<Object>(MeshPath)) AssetDatabase.DeleteAsset(MeshPath);
    }

    static void SaveMesh(Mesh m)
    {
        if (meshes.Count == 0) AssetDatabase.CreateAsset(m, MeshPath);
        else AssetDatabase.AddObjectToAsset(m, MeshPath);
        meshes.Add(m);
    }

    // ═════════════════════════ scene ═════════════════════════

    static void PlaceInScene(TrafficNetwork net, List<(GameObject go, float weight)> vehicles, GameObject ped)
    {
        var scene = EditorSceneManager.GetActiveScene();
        var old = scene.GetRootGameObjects().FirstOrDefault(g => g.name == InstanceName);
        int cars = 60, people = 50, campusBikes = 130;
        float campusOut = .65f;
        if (old)
        {
            var oldSys = old.GetComponent<TrafficSystem>();
            if (oldSys)
            {
                var so0 = new SerializedObject(oldSys);
                cars = so0.FindProperty("vehicleCount").intValue;
                people = so0.FindProperty("pedestrianCount").intValue;
                var cb = so0.FindProperty("campusBikeCount"); if (cb != null) campusBikes = cb.intValue;
                var co = so0.FindProperty("campusBikeOutShare"); if (co != null) campusOut = co.floatValue;
            }
            Undo.DestroyObjectImmediate(old);
        }
        var go = new GameObject(InstanceName);
        Undo.RegisterCreatedObjectUndo(go, "建立車流與行人");
        var sys = go.AddComponent<TrafficSystem>();
        var so = new SerializedObject(sys);
        so.FindProperty("network").objectReferenceValue = net;
        SetArray(so.FindProperty("vehiclePrefabs"), vehicles.Select(v => (Object)v.go.GetComponent<TrafficVehicle>()).ToArray());
        var w = so.FindProperty("vehicleWeights");
        w.arraySize = vehicles.Count;
        for (int i = 0; i < vehicles.Count; i++) w.GetArrayElementAtIndex(i).floatValue = vehicles[i].weight;
        so.FindProperty("vehicleCount").intValue = cars;
        so.FindProperty("pedestrianPrefab").objectReferenceValue = ped.GetComponent<Pedestrian>();
        so.FindProperty("pedestrianCount").intValue = people;
        so.FindProperty("campusBikeCount").intValue = campusBikes;
        so.FindProperty("campusBikeOutShare").floatValue = campusOut;
        SetArray(so.FindProperty("carPaints"), carPaints);
        SetArray(so.FindProperty("scooterPaints"), scooterPaints);
        SetArray(so.FindProperty("outfits"), outfits);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    static void SetArray(SerializedProperty p, Object[] items)
    {
        p.arraySize = items.Length;
        for (int i = 0; i < items.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
    }
}
