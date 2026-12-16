using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>Builds independent runtime resources only; never modifies or saves the map scene.</summary>
[InitializeOnLoad]
public static class GateEntranceBuilder
{
    public const string Work = "Library/GateEntranceWork";
    const string Resource = "Assets/Resources/GateEntranceCast.prefab";

    static GateEntranceBuilder() => EditorApplication.update += Check;

    static void Check()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!File.Exists(Work + "/Build.request") || File.Exists(Work + "/BuildResult.txt")) return;
        try { Build(); File.WriteAllText(Work + "/BuildResult.txt", "PASS: cast prefab built; no scene saved."); }
        catch (Exception e) { File.WriteAllText(Work + "/BuildResult.txt", "FAIL: " + e); Debug.LogException(e); }
    }

    [MenuItem("Tools/校門過場/建立過場資源（不修改場景）")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("請先退出 Play 模式。");
        var carPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Traffic/Car_Sedan.prefab");
        var personPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Traffic/Pedestrian.prefab");
        if (!carPrefab || !personPrefab) throw new InvalidOperationException("找不到現有車流模型。");
        var root = new GameObject("GateEntranceCast");
        try
        {
            var data = root.AddComponent<GateEntranceCast>();
            var car = UnityEngine.Object.Instantiate(carPrefab, root.transform);
            car.name = "EntranceCar";
            data.car = car.GetComponent<TrafficVehicle>();
            var left = UnityEngine.Object.Instantiate(personPrefab, root.transform);
            left.name = "Pedestrian_LeftDodge";
            data.left = left.GetComponent<Pedestrian>();
            var right = UnityEngine.Object.Instantiate(personPrefab, root.transform);
            right.name = "Pedestrian_RightDodge";
            data.right = right.GetComponent<Pedestrian>();
            right.transform.localScale *= .96f;
            if (data.right.hairLong) data.right.hairLong.SetActive(true);
            foreach (var c in root.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            foreach (var b in root.GetComponentsInChildren<Rigidbody>(true)) UnityEngine.Object.DestroyImmediate(b);
            foreach (var b in root.GetComponentsInChildren<MonoBehaviour>(true)) if (b != data) b.enabled = false;
            foreach (var a in root.GetComponentsInChildren<AudioSource>(true)) { a.playOnAwake = false; a.enabled = false; }
            if (!data.car || !data.left || !data.right) throw new InvalidOperationException("模型缺少動畫控制元件。");
            PrefabUtility.SaveAsPrefabAsset(root, Resource);
            Debug.Log("校門過場資源完成：" + Resource + "（沒有修改場景）");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    [MenuItem("Tools/校門過場/Play 中預覽第二關開場")]
    public static void Preview()
    {
        if (!Application.isPlaying || !DeliveryRun.Instance || GameMode.IsFree)
        { Debug.LogWarning("請在主場景以闖關模式按 Play 後再預覽。"); return; }
        var run = DeliveryRun.Instance;
        run.Restart();
        // Existing arrival path, including first-stage reward and the real next-stage button path.
        var phase = typeof(DeliveryRun).GetMethod("SetPhase", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        phase.Invoke(run, new object[] { DeliveryPhase.Playing });
        run.TestArrival();
        run.Advance();
    }
}
