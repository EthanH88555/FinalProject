using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

/// <summary>
/// Tools → 畫面 → 套用寫實光影設定
///
/// Makes the picture look less like a flat-shaded model and more like a sunny afternoon in Chiayi, with settings that
/// still run in WebGL (no screen-space effects that need an extra depth pass):
///  • URP asset (Assets/Settings/UniversalRP.asset): soft sun shadows out to 120 m in two cascades (was hard, 50 m),
///    4× MSAA (smooth edges), and a post-processing profile for every camera, Assets/Settings/WorldVolumeProfile.asset:
///    tone mapping (bright sky and sunlit concrete roll off instead of clipping), a little contrast and warmth, soft bloom
///    on the brightest highlights, a slight vignette.
///  • The rider camera in Assets/Prefabs/PlayerMotorcycle.prefab and the walking camera (Player) render post-processing.
///  • The main scene's haze: exponential fog the colour of the horizon, so the far end of the map fades into the sky.
/// Values are at the top so they can be tuned; run the menu again after changing them. The minimap bake turns the fog
/// off by itself, so the minimap is not affected.
/// </summary>
public static class LookBuilder
{
    const string ProfilePath = "Assets/Settings/WorldVolumeProfile.asset";
    const string ScenePath = "Assets/Scenes/FirstPerson_CCU_Gate.unity";
    const string MotorcyclePrefab = "Assets/Prefabs/PlayerMotorcycle.prefab";

    // shadows / anti-aliasing
    const float ShadowDistance = 120f;
    const int ShadowCascades = 2;
    const float Cascade2Split = .25f;      // first cascade: the nearest 30 m, sharp
    const int Msaa = 4;

    // haze
    static readonly Color FogColour = new(.74f, .81f, .87f);
    const float FogDensity = .0021f;       // exponential squared: ~9 % at 150 m, ~50 % at 400 m

    // post-processing
    const TonemappingMode ToneCurve = TonemappingMode.ACES;   // film-like; Neutral is the gentler option
    const float PostExposure = .4f;       // ACES darkens mid-tones a little: brought back up here
    const float Contrast = 6f;
    const float Saturation = -4f;         // ACES already adds colour; keeps the lawns from glowing
    const float Temperature = 6f;
    const float BloomThreshold = 1.05f, BloomIntensity = 0f, BloomScatter = .6f; // prevent riding headlights from washing out the road
    const float VignetteIntensity = .16f;

    [MenuItem("Tools/畫面/套用寫實光影設定")]
    static void Menu()
    {
        try
        {
            var msg = Apply();
            Debug.Log(msg);
            EditorUtility.DisplayDialog("畫面", msg, "OK");
        }
        catch (Exception e) { EditorUtility.DisplayDialog("畫面", e.Message, "OK"); throw; }
    }

    public static string Apply()
    {
        if (Application.isPlaying) throw new Exception("請先離開 Play 模式再執行（Play 模式中的修改都會消失）。");
        var profile = Profile();
        Pipeline(profile);
        Cameras();
        Fog();
        AssetDatabase.SaveAssets();
        return "畫面：已套用柔和陰影（120 m）、4× 反鋸齒、後處理（" + ProfilePath + "）與遠景薄霧；場景已存檔。";
    }

    static VolumeProfile Profile()
    {
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, ProfilePath);
        }

        var tone = Get<Tonemapping>(profile);
        tone.mode.Override(ToneCurve);

        var colour = Get<ColorAdjustments>(profile);
        colour.postExposure.Override(PostExposure);
        colour.contrast.Override(Contrast);
        colour.saturation.Override(Saturation);

        var wb = Get<WhiteBalance>(profile);
        wb.temperature.Override(Temperature);

        var bloom = Get<Bloom>(profile);
        bloom.threshold.Override(BloomThreshold);
        bloom.intensity.Override(BloomIntensity);
        bloom.scatter.Override(BloomScatter);
        bloom.highQualityFiltering.Override(false);

        var vignette = Get<Vignette>(profile);
        vignette.intensity.Override(VignetteIntensity);
        vignette.smoothness.Override(.45f);

        EditorUtility.SetDirty(profile);
        return profile;
    }

    static T Get<T>(VolumeProfile profile) where T : VolumeComponent
    {
        if (profile.TryGet(out T c)) return c;
        c = profile.Add<T>(true);
        c.name = typeof(T).Name;
        AssetDatabase.AddObjectToAsset(c, profile);
        return c;
    }

    // every URP asset in use (Graphics default + each quality level; today they're all Assets/Settings/UniversalRP.asset)
    static void Pipeline(VolumeProfile profile)
    {
        var assets = new System.Collections.Generic.HashSet<UniversalRenderPipelineAsset>();
        if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset d) assets.Add(d);
        for (int i = 0; i < QualitySettings.names.Length; i++)
            if (QualitySettings.GetRenderPipelineAssetAt(i) is UniversalRenderPipelineAsset q) assets.Add(q);
        if (assets.Count == 0) throw new Exception("找不到 URP 設定檔（Project Settings → Graphics／Quality）。");
        foreach (var asset in assets) Pipeline(asset, profile);
    }

    static void Pipeline(UniversalRenderPipelineAsset asset, VolumeProfile profile)
    {
        var so = new SerializedObject(asset);
        void Set(string name, Action<SerializedProperty> set)
        {
            var p = so.FindProperty(name) ?? throw new Exception($"URP 設定檔裡找不到 {name}（URP 版本不同？）");
            set(p);
        }
        // WebGL 專用 URP 資產（UniversalRP_Web）保留自己的陰影與反鋸齒設定，只同步 VolumeProfile 與 PostProcessData。
        bool isWeb = asset.name.EndsWith("_Web", StringComparison.OrdinalIgnoreCase);
        if (!isWeb)
        {
            Set("m_ShadowDistance", p => p.floatValue = ShadowDistance);
            Set("m_ShadowCascadeCount", p => p.intValue = ShadowCascades);
            Set("m_Cascade2Split", p => p.floatValue = Cascade2Split);
            Set("m_SoftShadowsSupported", p => p.boolValue = true);
            Set("m_SoftShadowQuality", p => p.intValue = (int)SoftShadowQuality.Medium);
            Set("m_MSAA", p => p.intValue = Msaa);
        }
        Set("m_VolumeProfile", p => p.objectReferenceValue = profile);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(asset);

        // the renderer's own "Post-processing" switch (off in the 2D template this project started from)
        var list = so.FindProperty("m_RendererDataList");
        for (int i = 0; i < list.arraySize; i++)
            if (list.GetArrayElementAtIndex(i).objectReferenceValue is UniversalRendererData rd && rd.postProcessData == null)
            {
                rd.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(PostProcessDataPath)
                                     ?? throw new Exception("找不到 URP 內建的 PostProcessData（" + PostProcessDataPath + "）。");
                EditorUtility.SetDirty(rd);
                rd.SetDirty();   // rebuild the renderer now, not only after the Editor restarts
            }
    }

    const string PostProcessDataPath = "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset";

    static void Cameras()
    {
        // the rider's camera lives in the motorcycle prefab
        var root = PrefabUtility.LoadPrefabContents(MotorcyclePrefab);
        try
        {
            foreach (var cam in root.GetComponentsInChildren<Camera>(true)) PostOn(cam);
            PrefabUtility.SaveAsPrefabAsset(root, MotorcyclePrefab);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    static void PostOn(Camera cam)
    {
        var data = cam.GetUniversalAdditionalCameraData();
        data.renderPostProcessing = true;
        data.antialiasing = AntialiasingMode.None;   // MSAA does it
        cam.allowMSAA = true;
        cam.allowHDR = true;
        EditorUtility.SetDirty(data);
        EditorUtility.SetDirty(cam);
    }

    static void Fog()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = FogColour;
        RenderSettings.fogDensity = FogDensity;
        // the walking camera (Player, off for now) and any other camera in the scene
        foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
        {
            if (PrefabUtility.IsPartOfPrefabInstance(cam)) continue;   // the rider camera: done in the prefab
            Undo.RecordObject(cam, "post");
            PostOn(cam);
        }
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }
}
