using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Tools → 畫面 → 重新產生天空
///
/// Bakes the clouds (SkyCloudBake.shader, ray-marched once on the GPU) into Assets/Sky/SkyClouds.png and shows them with
/// Assets/Sky/Sky.mat (FinalProject/Sky). Only the main scene's skybox material is set; light, fog and everything else in
/// the scene stay as they are. Colours and drift are on the material and survive a rebuild.
/// </summary>
public static class SkyBuilder
{
    const string ScenePath = "Assets/Scenes/FirstPerson_CCU_Gate.unity";
    const string TexturePath = "Assets/Sky/SkyClouds.png", MaterialPath = "Assets/Sky/Sky.mat";
    const string BakeShader = "Assets/Editor/SkyCloudBake.shader", SkyShader = "Assets/Sky/Sky.shader";

    const int Size = 2048, WebSize = 1024, Tile = 128;      // baked in tiles, so no single GPU job runs long
    const float DomeScale = .94f;           // the horizon's circle in the texture; the rest is a margin
    const float Coverage = .43f;            // more = more cumulus
    const float Seed = 41.7f;               // another number = another sky

    [MenuItem("Tools/畫面/重新產生天空")]
    static void Menu()
    {
        try { EditorUtility.DisplayDialog("天空", Build(), "OK"); }
        catch (Exception e) { EditorUtility.DisplayDialog("天空", e.Message, "OK"); throw; }
    }

    public static string Build()
    {
        if (Application.isPlaying) throw new Exception("請先離開 Play 模式再執行。");
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            if (scene.isDirty) throw new Exception("目前場景有未儲存的修改，請先儲存。");
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }
        if (scene.isDirty) throw new Exception("主場景有未儲存的修改，請先儲存。");
        Vector3 toSun = RenderSettings.sun ? -RenderSettings.sun.transform.forward : new Vector3(.3f, .8f, -.5f).normalized;
        var material = BuildAssets(toSun);
        if (RenderSettings.skybox != material)
        {
            RenderSettings.skybox = material;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        return "天空：已產生雲層貼圖（" + TexturePath + "）並套用到主場景。";
    }

    /// <summary>The texture and material only; the scene is not touched.</summary>
    public static Material BuildAssets(Vector3 toSun)
    {
        Bake(toSun);
        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (!material)
        {
            material = new Material(AssetDatabase.LoadAssetAtPath<Shader>(SkyShader));
            AssetDatabase.CreateAsset(material, MaterialPath);
        }
        material.SetTexture("_Clouds", AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath));
        material.SetVector("_SunDir", toSun);
        material.SetFloat("_DomeScale", DomeScale);
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssets();
        return material;
    }

    static void Bake(Vector3 toSun)
    {
        var bake = new Material(AssetDatabase.LoadAssetAtPath<Shader>(BakeShader));
        var target = RenderTexture.GetTemporary(Tile, Tile, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
        var image = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true);
        var active = RenderTexture.active;
        try
        {
            bake.SetVector("_SunDir", toSun);
            bake.SetFloat("_DomeScale", DomeScale);
            bake.SetFloat("_Coverage", Coverage);
            bake.SetFloat("_Seed", Seed);
            float share = (float)Tile / Size;
            for (int y = 0; y < Size; y += Tile)
                for (int x = 0; x < Size; x += Tile)
                {
                    bake.SetVector("_Tile", new Vector4((float)x / Size, (float)y / Size, share, share));
                    Graphics.Blit(null, target, bake);
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, Tile, Tile), x, y, false);
                }
            image.Apply(false);
            File.WriteAllBytes(TexturePath, image.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(image);
            Object.DestroyImmediate(bake);
        }
        AssetDatabase.ImportAsset(TexturePath, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(TexturePath);
        importer.sRGBTexture = false;
        importer.alphaIsTransparency = false;
        importer.mipmapEnabled = false;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Bilinear;
        importer.maxTextureSize = Size;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        // the web build downloads and holds a quarter of the pixels
        importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings
        {
            name = "WebGL", overridden = true, maxTextureSize = WebSize,
            format = TextureImporterFormat.Automatic, textureCompression = TextureImporterCompression.CompressedHQ
        });
        importer.SaveAndReimport();
    }
}
