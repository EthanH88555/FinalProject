using UnityEditor;

/// <summary>
/// Import settings for the NPC traffic models made in Blender (Tools/Blender/traffic_models.py → Assets/Models/Traffic):
/// readable meshes (TrafficSystem copies the bicycles' bodies without their riders), the normals as exported, no
/// animation / cameras / lights, and the FBX's own material names kept (TrafficBuilder swaps them for the traffic
/// materials by name: Paint, Parts, Outfit, BrakeGlow, BlinkGlow).
/// </summary>
class TrafficModelImport : AssetPostprocessor
{
    public const string Folder = "Assets/Models/Traffic/";

    void OnPreprocessModel()
    {
        if (!assetPath.StartsWith(Folder)) return;
        var mi = (ModelImporter)assetImporter;
        mi.globalScale = 1f;
        mi.useFileScale = true;
        mi.bakeAxisConversion = true;
        mi.isReadable = true;
        mi.meshCompression = ModelImporterMeshCompression.Off;
        mi.importNormals = ModelImporterNormals.Import;
        mi.importTangents = ModelImporterTangents.None;
        mi.importBlendShapes = false;
        mi.importVisibility = false;
        mi.importCameras = false;
        mi.importLights = false;
        mi.addCollider = false;
        mi.importAnimation = false;
        mi.animationType = ModelImporterAnimationType.None;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
    }
}
