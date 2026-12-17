using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Tools → 校園 → 只重建建築館名 Prefab / 放上建築館名（不存場景）
///
/// Names on the campus buildings of Ting's engBuilding.fbx, in the same gold regular-script lettering with a dark shadow
/// as 資工館's entrance (CsieFacadeBuilder.FrontLetters, kaiu.ttf), asked for on 2026/12/18:
///  - 工學院二館 (engBuilding/CCU_Engineering_Bldg2): 化工館 over the south courtyard porch, 機械館 over the north one;
///  - 大禮堂 (engBuilding/CCU_Auditorium): 禮堂, one character on each of the two plaques the model has over its porch
///    (its material is called Mat_Aud_Sign_Gold but imports pale grey).
/// The letters use kaiu-CampusSigns SDF (the same kaiu.ttf as kaiu SDF, whose atlas holds 資工館 only and stays as it
/// is); characters the atlas lacks are added and it is set back to Static.
///
/// One prefab per building (each name is a TextMeshPro with a shadow TextMeshPro behind it), placed as a child of the
/// building (local transform zero, so it follows the model). The models are not changed.
/// </summary>
public static class CampusHallNamesBuilder
{
    const string ScenePath = "Assets/Scenes/FirstPerson_CCU_Gate.unity";
    const string BuildingRoot = "engBuilding";
    const string FontPath = "Assets/Fonts/kaiu-CampusSigns SDF.asset";
    const float FrontSize = 11.5f;    // 資工館's lettering

    /// <summary>A name on a face of the building's model frame that looks along −x (dir −1: read from x &lt; face) or +x
    /// (dir +1). fit: centre the strokes themselves on (y, z) instead of the line box, for a name filling a band or plaque.
    /// latin: an English line, in bold LiberationSans (kaiu's own Latin letters are monospaced).</summary>
    internal readonly struct Name
    {
        public readonly string Text;
        public readonly float Face, Y, Z, Size, Spacing;
        public readonly bool Fit, Latin;
        public readonly int Dir;
        public readonly Color Color;
        public Name(string text, float face, float y, float z, float size = FrontSize, bool fit = false, int dir = -1,
                    float spacing = 45, Color? color = null, bool latin = false)
        {
            Text = text; Face = face; Y = y; Z = z; Size = size; Fit = fit; Dir = dir; Spacing = spacing;
            Color = color ?? Gold; Latin = latin;
        }
    }

    const string LatinFontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

    internal static readonly Color Gold = new Color(1f, .89f, .56f), Shadow = new Color(.2f, .13f, .08f);

    readonly struct Sign
    {
        public readonly string Building, Prefab, Instance;
        public readonly Name[] Names;
        public Sign(string building, string instance, params Name[] names)
        { Building = building; Instance = instance; Prefab = $"Assets/Prefabs/{instance}.prefab"; Names = names; }
    }

    // Positions measured on the 2026/12/18 models; a new version of a model needs them measured again.
    static readonly Sign[] Signs =
    {
        // 工學院二館: the road face is x 0 (towards 資工館), the wing runs along −z. Each courtyard opens to the road under a
        // porch whose plain fascia is at x 9.30, 8.3–10.15 m up, z −135…−105 (south) and −60…−30 (north).
        new Sign("CCU_Engineering_Bldg2", "Eng2HallNames",
                 new Name("化工館", 9.30f, 9.22f, -120f),
                 new Name("機械館", 9.30f, 9.22f, -45f)),
        // 大禮堂: the front is the −x side, the porch is centred on z 0. Over its four columns the entablature (x 4.73,
        // 10.85–12.15 m up) carries two plaques 0.11 m proud: x 4.62, 11.12–11.98 m up, z 1.30…2.23 and −2.22…−1.29.
        // Read from the front, +z is on the left.
        new Sign("CCU_Auditorium", "AuditoriumName",
                 new Name("禮", 4.62f, 11.55f, 1.765f, 8f, true),
                 new Name("堂", 4.62f, 11.55f, -1.755f, 8f, true)),
    };

    [MenuItem("Tools/校園/只重建建築館名 Prefab")]
    static void PrefabMenu()
    {
        try { Debug.Log(BuildPrefabOnly()); }
        catch (Exception e) { EditorUtility.DisplayDialog("建築館名", e.Message, "OK"); throw; }
    }

    [MenuItem("Tools/校園/放上建築館名（不存場景）")]
    static void PlaceMenu()
    {
        try { Debug.Log(Place()); }
        catch (Exception e) { EditorUtility.DisplayDialog("建築館名", e.Message, "OK"); throw; }
    }

    public static string BuildPrefabOnly()
    {
        var font = Font(string.Concat(Signs.SelectMany(s => s.Names).Select(n => n.Text)));
        foreach (var sign in Signs)
        {
            var root = new GameObject(sign.Instance);
            try
            {
                foreach (var name in sign.Names)
                    foreach (bool shadow in new[] { true, false })
                        Letters(root.transform, font, name, shadow);
                PrefabUtility.SaveAsPrefabAsset(root, sign.Prefab, out bool saved);
                if (!saved) throw new Exception("存不了 " + sign.Prefab);
            }
            finally { Object.DestroyImmediate(root); }
        }
        return "建築館名：" + string.Join("；", Signs.Select(s => $"{s.Building} {string.Concat(s.Names.Select(n => n.Text))}（{s.Prefab}）")) +
               $"，字型 {FontPath}。";
    }

    internal static void Letters(Transform root, TMP_FontAsset font, Name name, bool shadow)
    {
        var go = new GameObject(shadow ? name.Text + "_陰影" : name.Text, typeof(RectTransform));
        go.transform.SetParent(root, false);
        var text = go.AddComponent<TextMeshPro>();
        if (name.Latin)
        {
            text.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(LatinFontPath) ?? throw new Exception("找不到 " + LatinFontPath);
            text.fontStyle = FontStyles.Bold;
        }
        else text.font = font;
        text.fontSize = name.Size;
        text.text = name.Text;
        text.characterSpacing = name.Spacing;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.color = shadow ? Shadow : name.Color;
        float k = name.Size / FrontSize;
        text.rectTransform.sizeDelta = new Vector2(6.4f, 1.6f) * k;
        // read looking along −dir·x; the shadow sits nearer the face, down and to the reader's right (−z when reading
        // along +x, +z when reading along −x)
        var rotation = Quaternion.Euler(0, -90 * name.Dir, 0);
        text.rectTransform.localRotation = rotation;
        text.ForceMeshUpdate(true);
        var centre = name.Fit ? rotation * (Vector3)InkCentre(text) : Vector3.zero;
        text.rectTransform.localPosition = (shadow
            ? new Vector3(name.Face + name.Dir * .02f, name.Y - .06f * k, name.Z + name.Dir * .04f * k)
            : new Vector3(name.Face + name.Dir * .07f, name.Y, name.Z)) - centre;
        text.ForceMeshUpdate(true);
    }

    /// <summary>The centre of the strokes themselves in the text's own frame. textBounds counts the character spacing
    /// and kaiu's glyph boxes are wider than the strokes (化: 76.75 wide on an advance of 64), so the strokes are found
    /// in the atlas (the SDF's 0.5 edge) inside each character's quad and mapped back onto it. An atlas that cannot be
    /// read (LiberationSans) gives the middle of the quads, which pad every glyph alike.</summary>
    static Vector2 InkCentre(TextMeshPro text)
    {
        var atlas = text.font.atlasTexture;
        Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
        var info = text.textInfo;
        if (!atlas.isReadable)
        {
            for (int i = 0; i < info.characterCount; i++)
                if (info.characterInfo[i].isVisible)
                {
                    min = Vector2.Min(min, info.characterInfo[i].vertex_BL.position);
                    max = Vector2.Max(max, info.characterInfo[i].vertex_TR.position);
                }
            return (min + max) / 2f;
        }
        var pixels = atlas.GetPixels32();
        for (int i = 0; i < info.characterCount; i++)
        {
            var c = info.characterInfo[i];
            if (!c.isVisible) continue;
            Vector2 p0 = c.vertex_BL.position, p1 = c.vertex_TR.position, uv0 = c.vertex_BL.uv, uv1 = c.vertex_TR.uv;
            int x0 = Mathf.FloorToInt(uv0.x * atlas.width), x1 = Mathf.CeilToInt(uv1.x * atlas.width);
            int y0 = Mathf.FloorToInt(uv0.y * atlas.height), y1 = Mathf.CeilToInt(uv1.y * atlas.height);
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    if (pixels[y * atlas.width + x].a < 128) continue;
                    var p = new Vector2(Mathf.Lerp(p0.x, p1.x, ((x + .5f) / atlas.width - uv0.x) / (uv1.x - uv0.x)),
                                        Mathf.Lerp(p0.y, p1.y, ((y + .5f) / atlas.height - uv0.y) / (uv1.y - uv0.y)));
                    min = Vector2.Min(min, p);
                    max = Vector2.Max(max, p);
                }
        }
        if (min.x > max.x) throw new Exception($"「{text.text}」在圖集裡找不到筆畫。");
        return (min + max) / 2f;
    }

    /// <summary>Rebuilds the prefabs and puts each under its building in the scene if it is not there yet. Marks the
    /// scene dirty and does not save it: saving the main scene is for whoever has told the group.</summary>
    public static string Place()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先退出播放模式。");
        string report = BuildPrefabOnly();
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath) throw new Exception("請先開啟主場景 FirstPerson_CCU_Gate。");
        var root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == BuildingRoot)
                   ?? throw new Exception($"場景裡找不到 {BuildingRoot}。");
        foreach (var sign in Signs)
        {
            var building = root.transform.Find(sign.Building) ?? throw new Exception($"場景裡找不到 {BuildingRoot}/{sign.Building}。");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(sign.Prefab);
            var old = building.Find(sign.Instance);
            string where = $"{BuildingRoot}/{sign.Building}/{sign.Instance}";
            if (old && PrefabUtility.GetCorrespondingObjectFromSource(old.gameObject) == prefab)
            {
                report += $" 沿用 {where}。";
                continue;
            }
            if (old) Undo.DestroyObjectImmediate(old.gameObject);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, building);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
            GameObjectUtility.SetStaticEditorFlags(inst, GameObjectUtility.GetStaticEditorFlags(building.gameObject));
            Undo.RegisterCreatedObjectUndo(inst, "建築館名");
            EditorSceneManager.MarkSceneDirty(scene);
            report += $" 放上 {where}（場景未存檔）。";
        }
        return report;
    }

    internal static TMP_FontAsset Font(string chars)
    {
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath)
                   ?? throw new Exception("找不到 " + FontPath + "（由「只重建資工館外牆 Prefab」建立）。");
        if (chars.All(c => font.HasCharacter(c))) return font;
        font.atlasPopulationMode = AtlasPopulationMode.Dynamic;
        try
        {
            if (!font.TryAddCharacters(chars, out string missing)) throw new Exception("館名缺字 " + missing);
        }
        finally { font.atlasPopulationMode = AtlasPopulationMode.Static; }
        EditorUtility.SetDirty(font.atlasTextures[0]);
        EditorUtility.SetDirty(font);
        AssetDatabase.SaveAssetIfDirty(font);
        return font;
    }
}
