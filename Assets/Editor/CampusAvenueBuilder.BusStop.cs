using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TextCore.LowLevel;
using Object = UnityEngine.Object;

public static partial class CampusAvenueBuilder
{
    const string BusStopFontPath = "Assets/Fonts/NotoSansTC-Bold-BusStop SDF.asset";
    const string BusStopCharacters = "日統客運乘車處嘉義縣公";
    const float ShelterFront = BusPlatformNear - .32f, ShelterBack = BusPlatformFar + .28f, RoofY = 3.16f;

    static void BusShelter(Transform root)
    {
        const string entrance = "Assets/CCU_Gate_Additions/EntranceRefit/Materials/";
        var shelter = Child(root, "校園公車候車亭");
        shelter.gameObject.SetActive(true);
        // The longer shelter retains all original spans. Reuse named children, including
        // the two TMP signs, so rebuilding does not invalidate their instance references.
        var ivory = LoadMaterial(entrance + "Warm_White.mat");
        var metal = LoadMaterial(entrance + "Lamp_Silver.mat");
        var wood = LoadMaterial("Assets/CCU_Gate_Additions/ActivityCenter/Materials/Bus_Stop_Bench_Wood.mat");
        var orange = ShelterMaterial("BusStop_Orange", new Color(.98f, .48f, .10f));
        var green = ShelterMaterial("BusStop_Mint", new Color(.59f, .78f, .63f));
        var glass = ShelterMaterial("BusStop_Glass", new Color(.73f, .83f, .79f, .29f));
        var signFont = BusStopFont();

        // Repeat the existing roof and bench modules along the island. The cycle lane stays behind the glass.
        const int spans = 9;
        var posts = Enumerable.Range(0,spans+1).Select(i => Mathf.Lerp(BusA0+3f,BusA1-3f,i/(float)spans)).ToArray();
        float length = posts[^1] - posts[0] + .72f;
        float middle = (posts[0] + posts[^1]) / 2f;
        float roofDepth = ShelterFront - ShelterBack + .55f;
        float roofCenter = (ShelterFront + ShelterBack) / 2f;
        ShelterBox(shelter, "米白雨棚", middle, roofCenter, RoofY, new Vector3(roofDepth, .30f, length), ivory, followGrade: true);
        var fascia = Cylinder(shelter, "圓弧前簷", Point(middle, roofCenter + roofDepth / 2f, RoofY - .02f), .15f, length, ivory, false);
        fascia.rotation = ShelterGrade(middle) * Quaternion.Euler(90f, 0f, 0f);

        for (int i = 0; i < posts.Length; i++)
        {
            float a = posts[i];
            foreach (var (edge, name) in new[] { (ShelterFront, "前"), (ShelterBack, "後") })
            {
                ShelterBox(shelter, $"立柱_{name}_{i}", a, edge, 1.58f, new Vector3(.30f, 2.86f, .30f), ivory, true);
                ShelterBox(shelter, $"柱腳_{name}_{i}", a, edge, .21f, new Vector3(.34f, .12f, .34f), metal);
            }
            if (i == posts.Length - 1) continue;
            float span = (a + posts[i + 1]) / 2f;
            float opening = posts[i + 1] - a - .30f;
            ShelterBox(shelter, $"玻璃背板_{i}", span, ShelterBack, 1.57f, new Vector3(.04f, 1.92f, opening), glass, true, followGrade: true);
            ShelterBox(shelter, $"玻璃下框_{i}", span, ShelterBack, .60f, new Vector3(.12f, .10f, opening), metal, followGrade: true);
            ShelterBox(shelter, $"玻璃上框_{i}", span, ShelterBack, 2.54f, new Vector3(.12f, .10f, opening), metal, followGrade: true);
            ShelterBox(shelter, $"木椅面_{i}", span, ShelterBack + .32f, .68f, new Vector3(.40f, .12f, opening - .40f), wood, true, followGrade: true);
            foreach (int side in new[] { -1, 1 })
                ShelterBox(shelter, $"座椅支架_{i}_{side}", span + side * .93f, ShelterBack + .32f, .40f, new Vector3(.31f, .44f, .14f), metal);
            ShelterBox(shelter, $"雨棚分縫_{i}", span, roofCenter, RoofY - .156f, new Vector3(roofDepth - .14f, .014f, .025f), metal, followGrade: true);
        }

        BusOperatorSign(shelter, posts[0], "日統客運", ivory, orange, "#994139", signFont);
        BusOperatorSign(shelter, posts[^1], "嘉義縣公車", green, orange, "#18392B", signFont);
    }

    static void BusOperatorSign(Transform shelter, float a, string label, Material face, Material trim, string textColor, TMP_FontAsset typeface)
    {
        var panel = Child(shelter, label);
        const float b = ShelterFront, centerY = 2.16f;
        ShelterBox(panel, "包柱站牌", a, b, centerY, new Vector3(.59f, 1.53f, .59f), face);
        ShelterBox(panel, "橘色下段", a, b, centerY - .62f, new Vector3(.62f, .33f, .62f), trim);
        ShelterBox(panel, "橘色頂沿", a, b, centerY + .77f, new Vector3(.62f, .055f, .62f), trim);

        foreach (var (name, signA, signB, angle) in new[] { ("朝車道", a, b + .312f, 290f), ("朝橋", a - .312f, b, 20f) })
        {
            var lettering = Child(panel, name).gameObject;
            if (!lettering.TryGetComponent<TextMeshPro>(out var text)) text = lettering.AddComponent<TextMeshPro>();
            text.transform.SetPositionAndRotation(Point(signA, signB, centerY + .01f - .02f), Quaternion.Euler(0f, angle, 0f));
            text.font = typeface;
            text.text = $"<color={textColor}>" + string.Join("\n", label.ToCharArray()) + "</color>\n<color=#264D4F>乘\n車\n處</color>";
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.enableAutoSizing = true;
            text.fontSizeMin = .5f;
            text.fontSizeMax = 8f;
            text.rectTransform.sizeDelta = new Vector2(.49f, 1.40f);
            text.ForceMeshUpdate();
            lettering.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    static Quaternion ShelterGrade(float a)
    {
        float drop = Surf(a - .5f) - Surf(a + .5f);
        return Quaternion.Euler(Mathf.Atan(drop) * Mathf.Rad2Deg, 20f, 0f);
    }

    static void ShelterBox(Transform parent, string name, float a, float b, float y, Vector3 size, Material material,
                           bool collider = false, bool followGrade = false)
    {
        var piece = parent.Find(name);
        if (!piece)
        {
            piece = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
            piece.name = name;
            piece.SetParent(parent, false);
            if (!collider) Object.DestroyImmediate(piece.GetComponent<Collider>());
        }
        piece.SetPositionAndRotation(Point(a, b, y - .02f), followGrade ? ShelterGrade(a) : Quaternion.Euler(0f, 20f, 0f));
        piece.localScale = size;
        piece.GetComponent<MeshRenderer>().sharedMaterial = material;
        piece.gameObject.isStatic = true;
    }

    static Material ShelterMaterial(string name, Color color)
    {
        var material = AssetDatabase.LoadAllAssetsAtPath(MeshPath).OfType<Material>().FirstOrDefault(asset => asset.name == name);
        if (material) return material;
        material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Smoothness", color.a < 1f ? .62f : .25f);
        if (color.a < 1f)
        {
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetShaderPassEnabled("ShadowCaster", false);
        }
        AssetDatabase.AddObjectToAsset(material, MeshPath);
        return material;
    }

    static TMP_FontAsset BusStopFont()
    {
        var fontAsset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BusStopFontPath);
        if (fontAsset) return fontAsset;
        var source = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/NotoSansTC-Bold-BusStop.otf");
        if (!source) throw new Exception("找不到候車亭站牌字型。");
        fontAsset = TMP_FontAsset.CreateFontAsset(source, 64, 8, GlyphRenderMode.SDFAA, 512, 512, AtlasPopulationMode.Dynamic, false);
        if (!fontAsset.TryAddCharacters(BusStopCharacters, out string missing))
        {
            Object.DestroyImmediate(fontAsset);
            throw new Exception("站牌字型缺字：" + missing);
        }
        fontAsset.name = "NotoSansTC-Bold-BusStop SDF";
        fontAsset.atlasPopulationMode = AtlasPopulationMode.Static;
        AssetDatabase.CreateAsset(fontAsset, BusStopFontPath);
        fontAsset.atlasTextures[0].name = fontAsset.name + " Atlas";
        fontAsset.material.name = fontAsset.name + " Material";
        AssetDatabase.AddObjectToAsset(fontAsset.atlasTextures[0], fontAsset);
        AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
        AssetDatabase.SaveAssetIfDirty(fontAsset);
        return fontAsset;
    }
}
