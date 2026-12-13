using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore;

/// <summary>
/// Tools → 寶物 → 建立表情符號圖集: turns Assets/UI/Emoji/DeliveryEmoji.png (two 128 px Noto emoji side by side, see the
/// README there) into Assets/Resources/DeliveryEmoji.asset, a TMP sprite asset that DeliveryHUD gives its texts. TMP draws
/// a character from it when the font has none, so 「🛐⚡」 in a treasure's texts shows as the colour pictures.
/// To add one: widen the sheet by 128 px, add its code point to Emoji below, run the menu.
/// </summary>
public static class DeliveryEmojiBuilder
{
    const string SheetPath = "Assets/UI/Emoji/DeliveryEmoji.png";
    const string AssetPath = "Assets/Resources/DeliveryEmoji.asset";
    const int Cell = 128;

    // left to right on the sheet
    static readonly (uint unicode, string name)[] Emoji = { (0x1F6D0, "place_of_worship"), (0x26A1, "high_voltage") };

    [MenuItem("Tools/寶物/建立表情符號圖集")]
    static void Menu() => Debug.Log(Build());

    public static string Build()
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(SheetPath);
        importer.textureType = TextureImporterType.Default;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = true;          // drawn at text size (about 25 px), so filter it down nicely
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.SaveAndReimport();
        var sheet = AssetDatabase.LoadAssetAtPath<Texture2D>(SheetPath);

        var asset = AssetDatabase.LoadAssetAtPath<TMP_SpriteAsset>(AssetPath);
        if (!asset)
        {
            asset = ScriptableObject.CreateInstance<TMP_SpriteAsset>();
            AssetDatabase.CreateAsset(asset, AssetPath);
        }
        // current format: without a version TMP would "upgrade" the asset and empty its tables
        var serialized = new SerializedObject(asset);
        serialized.FindProperty("m_Version").stringValue = "1.1.0";
        serialized.ApplyModifiedPropertiesWithoutUndo();
        asset.spriteSheet = sheet;
        asset.spriteGlyphTable.Clear();
        asset.spriteCharacterTable.Clear();
        for (int i = 0; i < Emoji.Length; i++)
        {
            // TMP sizes a sprite of an asset without a point size to the font's ascender; 1.15 times that matches the
            // Chinese glyphs around it (the pictures have a margin), and it sits a little below the baseline as they do
            var glyph = new TMP_SpriteGlyph((uint)i, new GlyphMetrics(Cell, Cell, 0, Cell * .86f, Cell),
                new GlyphRect(i * Cell, 0, Cell, Cell), 1.15f, 0);
            asset.spriteGlyphTable.Add(glyph);
            asset.spriteCharacterTable.Add(new TMP_SpriteCharacter(Emoji[i].unicode, glyph) { name = Emoji[i].name });
        }

        var material = asset.material;
        if (!material)
        {
            material = new Material(Shader.Find("TextMeshPro/Sprite")) { name = "DeliveryEmoji Material" };
            AssetDatabase.AddObjectToAsset(material, asset);
            asset.material = material;
        }
        material.SetTexture(ShaderUtilities.ID_MainTex, sheet);
        asset.UpdateLookupTables();
        EditorUtility.SetDirty(material);
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssets();
        return $"表情符號：{AssetPath}（{Emoji.Length} 個）已建立。";
    }
}
