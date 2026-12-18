using UnityEditor;

/// <summary>Keeps the Blender timeline and Unity's sampleable cutscene clips in sync.</summary>
sealed class FrogFinaleImport : AssetPostprocessor
{
    const string Folder = "Assets/Resources/FrogEnding/";

    void OnPreprocessModel()
    {
        if (assetPath != Folder + "FrogPerformer.fbx") return;
        var importer = (ModelImporter)assetImporter;
        importer.animationType = ModelImporterAnimationType.Legacy;
        importer.importAnimation = true;
        importer.importCameras = false;
        importer.importLights = false;
        importer.addCollider = false;
        importer.bakeAxisConversion = true;
        importer.materialImportMode = ModelImporterMaterialImportMode.None;
    }

    void OnPreprocessAnimation()
    {
        if (assetPath != Folder + "FrogPerformer.fbx") return;
        var importer = (ModelImporter)assetImporter;
        var takes = importer.defaultClipAnimations;
        if (takes.Length != 1) return;
        var take = takes[0];
        // Blender's take starts at frame 1. Unity's trim positions are relative to the imported take.
        importer.clipAnimations = new[]
        {
            MakeClip("EatPork",take.takeName,take.firstFrame,take.firstFrame+62),
            MakeClip("LaughAndFall",take.takeName,take.firstFrame+69,take.lastFrame)
        };
    }

    static ModelImporterClipAnimation MakeClip(string name,string take,float first,float last) => new()
    {
        name = name, takeName = take, firstFrame = first, lastFrame = last, loopTime = false
    };

    void OnPreprocessTexture()
    {
        if (assetPath != Folder + "FrogPalette.png") return;
        var importer = (TextureImporter)assetImporter;
        importer.mipmapEnabled = false;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.wrapMode = UnityEngine.TextureWrapMode.Clamp;
    }
}
