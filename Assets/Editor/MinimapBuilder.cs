using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Tools → 小地圖 → 重新產生小地圖
///
/// 1. Draws a flat, map-style picture of the main scene from straight above into Assets/UI/Minimap/MinimapMap.png:
///    for the picture only, every surface is swapped for a flat colour by kind (road, sidewalk, green, water,
///    building), trees / poles / small props are left out, and buildings get an outline. Everything is put back
///    afterwards, so the scene is not changed. Re-run after the map changes.
/// 2. Draws the circle / ring / arrow pictures.
/// 3. Adds "MinimapHUD" (a screen overlay canvas with Assets/Scripts/Minimap.cs) to PlayerMotorcycle.prefab,
///    replacing an older one. Nothing in the scene file is changed.
/// </summary>
public static class MinimapBuilder
{
    const string ScenePath = "Assets/Scenes/FirstPerson_CCU_Gate.unity";
    const string PrefabPath = "Assets/Prefabs/PlayerMotorcycle.prefab";
    const string Dir = "Assets/UI/Minimap";
    const string MapPath = Dir + "/MinimapMap.png";
    const string CirclePath = Dir + "/MinimapCircle.png";
    const string RingPath = Dir + "/MinimapRing.png";
    const string ArrowPath = Dir + "/MinimapArrow.png";
    const string FontAssetPath = "Assets/Fonts/NotoSansTC-Bold-UI SDF.asset";

    // area of the picture (metres): the whole of Shennong Road plus the campus north of Daxue Road, out to the
    // engineering buildings (engBuilding, x 597 / z 903); as wide as the texture's proportions give, so pixels are square
    const int MapWidth = 1620, MapHeight = 2048, Supersample = 2;
    static readonly Rect WorldRect = new(-335f, -290f, 1200f * MapWidth / MapHeight, 1200f);

    const float Diameter = 300f, Margin = 36f;   // UI units at 1920 x 1080
    // the circle sits in the top-right corner (the treasure list, TreasureBuilder, is in the top-left one)
    static readonly Vector2 Corner = new(1f, 1f);
    static Vector2 FromCorner(float inX, float down) => new(inX * (1f - 2f * Corner.x), -down);

    // ── map palette (flat, muted, like a navigation map) ──
    static Color32 H(int hex) => new((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, 255);
    static readonly Color32 GroundColor = H(0x93A898);
    static readonly Color32 RoadColor = H(0xE2DBC8);
    static readonly Color32 WalkColor = H(0xC6C3B3);
    static readonly Color32 WaterColor = H(0x5F8E86);
    static readonly Color32 BuildingColor = H(0xBCCABD);
    static readonly Color32 OutlineColor = H(0x6C8274);
    const int OutlinePixels = 2; // at the supersampled size

    enum Kind { Ground, Road, Walk, Water, Building, Skip }

    // flat ID colours used for the render; read back and turned into the palette above
    static readonly Color32[] Ids =
    {
        new(0, 255, 0, 255),    // Ground
        new(255, 0, 0, 255),    // Road
        new(0, 0, 255, 255),    // Walk
        new(0, 255, 255, 255),  // Water
        new(255, 255, 0, 255),  // Building
    };

    // what each surface is, from its material name (checked in this order)
    static readonly (Regex match, Kind kind)[] MaterialKinds =
    {
        (new(@"water|ripple|lake_bed", RegexOptions.IgnoreCase), Kind.Water),
        (new(@"asphalt|^line|gutter|parkingpad|road", RegexOptions.IgnoreCase), Kind.Road),
        (new(@"sidewalk|slab|curb|kerb|paving|plaza_stone|pedestrian_brick|storefronttiles|bridge", RegexOptions.IgnoreCase), Kind.Walk),
        (new(@"grass|lawn|hedge|soil|verbena|lilac|flower|weedlot|weedbush|crop|pineapple|leaf|leaves|bank", RegexOptions.IgnoreCase), Kind.Ground),
        (new(@"bark|barrier|sdf|lamp|tire|scooter|reflector|seat|blinker|indicator|mirror|play", RegexOptions.IgnoreCase), Kind.Skip),
    };

    // the big flat ground planes ("Ground", "Ground_North" …) are the bottom layer of the map
    static bool IsGroundPlane(Renderer r) => r.name == "Ground" || r.name.StartsWith("Ground_");

    const float BuildingMinTop = 2.5f;     // anything else taller than this with a real footprint is a building
    const float BuildingMinSide = 1f;
    const float LowSurfaceMinSide = 1.5f;  // anything else low and wide is a hard surface (plaza, steps)

    // tree crowns are left out so they don't cover the roads
    static readonly Regex Tree = new(@"(?<!s)tree|canopy|crown|foliage|leaf|leaves|lobe|bush|shrub", RegexOptions.IgnoreCase); // (?<!s): not "Street"
    static readonly Regex NotTree = new(@"pit|roof|web|kerb|edge|slit", RegexOptions.IgnoreCase);

    [MenuItem("Tools/小地圖/重新產生小地圖")]
    static void Menu()
    {
        try { Debug.Log(Build()); }
        catch (Exception e) { EditorUtility.DisplayDialog("小地圖", e.Message, "OK"); throw; }
    }

    [MenuItem("Tools/小地圖/只重建小地圖外框")]
    static void MenuHudOnly()
    {
        try { Debug.Log(BuildHudOnly()); }
        catch (Exception e) { EditorUtility.DisplayDialog("小地圖", e.Message, "OK"); throw; }
    }

    public static string Build()
    {
        if (Application.isPlaying) throw new Exception("請先離開 Play 模式再執行（Play 模式中的修改都會消失）。");
        Directory.CreateDirectory(Dir);

        var counts = BakeMap();
        DrawCircle(CirclePath, 512, 0f);
        DrawCircle(RingPath, 512, 0.03f);
        DrawArrow(ArrowPath, 256);
        AddToPrefab();
        AssetDatabase.SaveAssets();
        return $"小地圖：已產生 {MapPath}（{MapWidth}x{MapHeight}；{counts}）並加入 {PrefabPath}。";
    }

    public static string BuildHudOnly()
    {
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new Exception("請先離開 Play 模式再執行（Play 模式中的修改都會消失）。");
        Directory.CreateDirectory(Dir);
        DrawArrow(ArrowPath, 256);
        AddToPrefab();
        AssetDatabase.SaveAssets();
        return $"小地圖：已更新 {ArrowPath} 與 {PrefabPath} 的外框。";
    }

    public static string BakeMapOnly()
    {
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new Exception("請先離開 Play 模式再執行。");
        return BakeMap();
    }

    // ───────────────────────── map picture ─────────────────────────

    static string BakeMap()
    {
        var scene = SceneManager.GetSceneByPath(ScenePath);
        bool opened = false;
        if (!scene.isLoaded)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            opened = true;
        }

        var flat = new Material[Ids.Length];
        for (int i = 0; i < Ids.Length; i++) flat[i] = FlatMaterial(Ids[i]);
        // the big ground planes are the bottom layer: drawn first and without depth, so everything else ends up on
        // top of them (ShennongRoad/Ground_North lies over the south half of the lake, which sits 7 m lower)
        var groundPlane = FlatMaterial(Ids[(int)Kind.Ground]);
        groundPlane.renderQueue = 1000;
        groundPlane.SetFloat("_ZWrite", 0f);

        var swapped = new List<(Renderer r, Material[] mats)>();
        var hidden = new List<Renderer>();
        var tally = new int[Enum.GetValues(typeof(Kind)).Length];
        bool fog = RenderSettings.fog;
        var camGo = new GameObject("MinimapBakeCamera") { hideFlags = HideFlags.HideAndDontSave };
        RenderTexture rt = null;
        int w = MapWidth * Supersample, h = MapHeight * Supersample;
        Color32[] ids;
        try
        {
            foreach (var root in scene.GetRootGameObjects())
                foreach (var r in root.GetComponentsInChildren<Renderer>())
                {
                    if (r.forceRenderingOff) continue;
                    var mats = r.sharedMaterials;
                    var kinds = new Kind[mats.Length];
                    bool any = false;
                    bool skipAll = root.GetComponent<MotorcycleController>() != null || r is ParticleSystemRenderer
                                   || r is LineRenderer || r is TrailRenderer || IsTree(r.transform, root.transform);
                    for (int i = 0; i < mats.Length; i++)
                    {
                        kinds[i] = skipAll ? Kind.Skip : KindOf(mats[i], r.bounds);
                        tally[(int)kinds[i]]++;
                        any |= kinds[i] != Kind.Skip;
                    }
                    if (!any)
                    {
                        r.forceRenderingOff = true; // not saved with the scene
                        hidden.Add(r);
                        continue;
                    }
                    var flatMats = new Material[mats.Length];
                    for (int i = 0; i < mats.Length; i++)
                        flatMats[i] = IsGroundPlane(r) ? groundPlane
                            : kinds[i] == Kind.Skip ? flat[(int)FirstKind(kinds)] : flat[(int)kinds[i]];
                    swapped.Add((r, mats));
                    r.sharedMaterials = flatMats;
                }

            RenderSettings.fog = false;
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = WorldRect.height * 0.5f;
            cam.aspect = WorldRect.width / WorldRect.height;
            cam.transform.SetPositionAndRotation(new Vector3(WorldRect.center.x, 300f, WorldRect.center.y), Quaternion.Euler(90f, 0f, 0f));
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 600f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = (Color)Ids[(int)Kind.Ground];
            cam.enabled = false;
            var data = camGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderShadows = false;
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;

            // no anti-aliasing here: every pixel must be exactly one of the ID colours
            rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
            cam.targetTexture = rt;
            var prev = RenderTexture.active;
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, request)) RenderPipeline.SubmitRenderRequest(cam, request);
            else cam.Render();

            RenderTexture.active = rt;
            var read = new Texture2D(w, h, TextureFormat.RGBA32, false);
            read.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            read.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            ids = read.GetPixels32();
            UnityEngine.Object.DestroyImmediate(read);
        }
        finally
        {
            foreach (var (r, mats) in swapped) if (r != null) r.sharedMaterials = mats;
            foreach (var r in hidden) if (r != null) r.forceRenderingOff = false;
            RenderSettings.fog = fog;
            if (rt != null) { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); }
            foreach (var m in flat) UnityEngine.Object.DestroyImmediate(m);
            UnityEngine.Object.DestroyImmediate(groundPlane);
            UnityEngine.Object.DestroyImmediate(camGo);
            if (opened) EditorSceneManager.CloseScene(scene, true);
        }

        var tex = new Texture2D(MapWidth, MapHeight, TextureFormat.RGB24, false);
        tex.SetPixels32(Compose(ids, w, h));
        tex.Apply();
        File.WriteAllBytes(MapPath, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        ImportSprite(MapPath, 2048, compressed: true);

        return $"道路 {tally[(int)Kind.Road]}、人行道 {tally[(int)Kind.Walk]}、綠地 {tally[(int)Kind.Ground]}、水 {tally[(int)Kind.Water]}、建築 {tally[(int)Kind.Building]}、略過 {tally[(int)Kind.Skip]} 個材質格";
    }

    static Kind KindOf(Material m, Bounds b)
    {
        if (m == null) return Kind.Skip;
        foreach (var (match, kind) in MaterialKinds)
            if (match.IsMatch(m.name)) return kind;
        float minSide = Mathf.Min(b.size.x, b.size.z);
        if (b.max.y > BuildingMinTop && minSide >= BuildingMinSide) return Kind.Building;
        if (b.max.y <= BuildingMinTop && minSide >= LowSurfaceMinSide) return Kind.Walk;
        return Kind.Skip; // poles, signs, benches, props
    }

    static Kind FirstKind(Kind[] kinds)
    {
        foreach (var k in kinds) if (k != Kind.Skip) return k;
        return Kind.Ground;
    }

    static bool IsTree(Transform t, Transform root)
    {
        if (NotTree.IsMatch(t.name)) return false;
        for (var p = t; p != null && p != root; p = p.parent)
            if (Tree.IsMatch(p.name) && !NotTree.IsMatch(p.name)) return true;
        return false;
    }

    static Material FlatMaterial(Color32 c)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { hideFlags = HideFlags.HideAndDontSave };
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Cull", 0f); // draw both sides: some ground pieces face down
        return m;
    }

    // ID picture (supersampled) → palette colours + building outlines → averaged down to the final size
    static Color32[] Compose(Color32[] ids, int w, int h)
    {
        var kind = new byte[ids.Length];
        for (int i = 0; i < ids.Length; i++) kind[i] = (byte)Nearest(ids[i]);

        var palette = new[] { GroundColor, RoadColor, WalkColor, WaterColor, BuildingColor };
        var full = new Color32[ids.Length];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            int i = y * w + x;
            var c = palette[kind[i]];
            if (kind[i] == (byte)Kind.Building && NearOther(kind, w, h, x, y, (byte)Kind.Building)) c = OutlineColor;
            full[i] = c;
        }

        var outPx = new Color32[MapWidth * MapHeight];
        int s = Supersample, n = s * s;
        for (int y = 0; y < MapHeight; y++)
        for (int x = 0; x < MapWidth; x++)
        {
            int r = 0, g = 0, b = 0;
            for (int dy = 0; dy < s; dy++)
            for (int dx = 0; dx < s; dx++)
            {
                var c = full[(y * s + dy) * w + x * s + dx];
                r += c.r; g += c.g; b += c.b;
            }
            outPx[y * MapWidth + x] = new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), 255);
        }
        return outPx;
    }

    static int Nearest(Color32 c)
    {
        int best = 0, bestD = int.MaxValue;
        for (int k = 0; k < Ids.Length; k++)
        {
            int dr = c.r - Ids[k].r, dg = c.g - Ids[k].g, db = c.b - Ids[k].b;
            int d = dr * dr + dg * dg + db * db;
            if (d < bestD) { bestD = d; best = k; }
        }
        return best;
    }

    static bool NearOther(byte[] kind, int w, int h, int x, int y, byte self)
    {
        for (int dy = -OutlinePixels; dy <= OutlinePixels; dy++)
        for (int dx = -OutlinePixels; dx <= OutlinePixels; dx++)
        {
            int xx = x + dx, yy = y + dy;
            if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
            if (kind[yy * w + xx] != self) return true;
        }
        return false;
    }

    // ───────────────────────── small pictures ─────────────────────────

    // white disc (inner = 0) or ring of the given relative thickness, anti-aliased
    static void DrawCircle(string path, int n, float thickness)
    {
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        float c = (n - 1) * 0.5f, outer = n * 0.5f - 1f, inner = thickness > 0f ? outer - thickness * n : -1f;
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
            float a = Mathf.Clamp01(outer - d + 0.5f);
            if (inner > 0f) a *= Mathf.Clamp01(d - inner + 0.5f);
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        Save(tex, path);
        ImportSprite(path, n, compressed: false);
    }

    // navigation arrow pointing up: orange fill, white outline
    static void DrawArrow(string path, int n)
    {
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        Vector2[] shape = { new(0.5f, 0.94f), new(0.86f, 0.1f), new(0.5f, 0.3f), new(0.14f, 0.1f) };
        var fillColor = UiKit.Orange;
        const int ss = 4;
        float outline = 0.07f;
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float fill = 0f, body = 0f;
            for (int sy = 0; sy < ss; sy++)
            for (int sx = 0; sx < ss; sx++)
            {
                var p = new Vector2((x + (sx + 0.5f) / ss) / n, (y + (sy + 0.5f) / ss) / n);
                float sd = SignedDistance(p, shape);
                if (sd < 0f) fill++;
                if (sd < outline) body++;
            }
            fill /= ss * ss;
            body /= ss * ss;
            var col = Color.Lerp(Color.white, fillColor, body > 0f ? fill / body : 0f);
            col.a = body;
            tex.SetPixel(x, y, col);
        }
        Save(tex, path);
        ImportSprite(path, n, compressed: false);
    }

    // negative inside the polygon
    static float SignedDistance(Vector2 p, Vector2[] poly)
    {
        float d = float.MaxValue;
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
        {
            Vector2 a = poly[j], b = poly[i], ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            d = Mathf.Min(d, (p - (a + ab * t)).magnitude);
            if ((a.y > p.y) != (b.y > p.y) && p.x < a.x + (p.y - a.y) / (b.y - a.y) * (b.x - a.x)) inside = !inside;
        }
        return inside ? -d : d;
    }

    static void Save(Texture2D tex, string path)
    {
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
    }

    static void ImportSprite(string path, int maxSize, bool compressed)
    {
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single; // the project started from the 2D template, whose default is Multiple
        ti.mipmapEnabled = false;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.alphaIsTransparency = !compressed;
        ti.maxTextureSize = maxSize;
        ti.textureCompression = compressed ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Uncompressed;
        if (maxSize >= 512)
        {
            var web = ti.GetPlatformTextureSettings("WebGL");
            web.name = "WebGL";
            web.overridden = true;
            web.maxTextureSize = maxSize >= 2048 ? 1024 : 256;
            web.textureCompression = compressed ? TextureImporterCompression.Compressed : TextureImporterCompression.Uncompressed;
            web.format = TextureImporterFormat.Automatic;
            ti.SetPlatformTextureSettings(web);
        }
        ti.SaveAndReimport();
    }

    // ───────────────────────── UI in the bike prefab ─────────────────────────

    static void AddToPrefab()
    {
        var mapSprite = AssetDatabase.LoadAssetAtPath<Sprite>(MapPath);
        var circle = AssetDatabase.LoadAssetAtPath<Sprite>(CirclePath);
        var ring = AssetDatabase.LoadAssetAtPath<Sprite>(RingPath);
        var arrow = AssetDatabase.LoadAssetAtPath<Sprite>(ArrowPath);
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);

        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            var old = root.transform.Find("MinimapHUD");
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);

            var go = new GameObject("MinimapHUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.layer = 5;
            go.transform.SetParent(root.transform, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10; // under the pause menu (100)
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // soft shadow behind the circle
            var shadow = Img(go.transform, "Shadow", circle, UiKit.Fade(UiKit.Asphalt, 0.20f));
            Place(shadow.rectTransform, Diameter + 24f, FromCorner(Margin + Diameter * 0.5f, Margin + Diameter * 0.5f + 4f) + new Vector2(2f, 0f));

            // round window: everything inside is cut to the circle
            var window = Img(go.transform, "Window", circle, Color.white);
            Place(window.rectTransform, Diameter, FromCorner(Margin + Diameter * 0.5f, Margin + Diameter * 0.5f));
            window.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            window.color = (Color)GroundColor;

            var rotator = Rect("Rotator", window.transform);
            rotator.anchorMin = rotator.anchorMax = new Vector2(0.5f, 0.5f);
            rotator.sizeDelta = Vector2.zero;

            var map = Img(rotator, "Map", mapSprite, Color.white);
            map.rectTransform.anchorMin = map.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);

            var ringImg = Img(go.transform, "Ring", ring, UiKit.Asphalt);
            Place(ringImg.rectTransform, Diameter + 10f, window.rectTransform.anchoredPosition);

            var player = Img(window.transform, "Player", arrow, Color.white);
            player.rectTransform.anchorMin = player.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            player.rectTransform.sizeDelta = new Vector2(34f, 34f);

            // N marker riding on the ring
            var north = Img(go.transform, "North", circle, UiKit.Orange);
            north.rectTransform.anchorMin = north.rectTransform.anchorMax = new Vector2(0f, 1f);
            north.rectTransform.sizeDelta = new Vector2(34f, 34f);
            var holder = Rect("NorthAnchor", go.transform); // centre of the circle, so the marker can move around it
            Place(holder, 0f, window.rectTransform.anchoredPosition);
            north.transform.SetParent(holder, false);
            north.rectTransform.anchorMin = north.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            var n = new GameObject("Label", typeof(RectTransform)) { layer = 5 }.AddComponent<TextMeshProUGUI>();
            n.transform.SetParent(north.transform, false);
            n.rectTransform.anchorMin = Vector2.zero;
            n.rectTransform.anchorMax = Vector2.one;
            n.rectTransform.offsetMin = n.rectTransform.offsetMax = Vector2.zero;
            n.font = font;
            n.text = "N";
            n.fontSize = 20;
            n.color = UiKit.Ink;
            n.alignment = TextAlignmentOptions.Center;
            n.raycastTarget = false;

            var mm = go.AddComponent<Minimap>();
            var so = new SerializedObject(mm);
            so.FindProperty("target").objectReferenceValue = root.transform;
            so.FindProperty("window").objectReferenceValue = window.rectTransform;
            so.FindProperty("rotator").objectReferenceValue = rotator;
            so.FindProperty("map").objectReferenceValue = map.rectTransform;
            so.FindProperty("north").objectReferenceValue = north.rectTransform;
            so.FindProperty("worldRect").rectValue = WorldRect;
            so.ApplyModifiedPropertiesWithoutUndo();

            foreach (var g in go.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    static void Place(RectTransform rt, float size, Vector2 pos)
    {
        rt.anchorMin = rt.anchorMax = Corner;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(size, size);
        rt.anchoredPosition = pos;
    }

    static Image Img(Transform parent, string name, Sprite sprite, Color color)
    {
        var img = Rect(name, parent).gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        return img;
    }

    static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform)) { layer = 5 };
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }
}
