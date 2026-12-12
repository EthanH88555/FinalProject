using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Box colliders for the street furniture the rider could ride straight through (小組 2026/12/12: 騎機車會直接穿過物件):
/// street-light poles, parked bicycles, shrubs, road barriers, standing signs, lamp posts, flag poles... Many builders and
/// prefabs (ours and the campus ones) made these as meshes only. "Tools → 地圖 → 更新街道物件碰撞" (StreetCollidersBuilder)
/// finds them in the scene and stores the boxes here (in edit mode: in play mode and in builds the static meshes are
/// batched and their shapes can't be read). As the scene loads, the boxes are made under one root, so neither the main
/// scene nor any prefab is edited. Run the tool again after adding or moving things along the streets.
/// </summary>
public class StreetColliders : ScriptableObject
{
    [System.Serializable]
    public struct Box
    {
        public string name;
        public Vector3 center;
        public Quaternion rotation;
        public Vector3 size;
    }

    public string scenePath;
    public Box[] boxes = new Box[0];

    const string RootName = "街道物件碰撞（自動）";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        SceneManager.sceneLoaded -= OnLoaded;
        SceneManager.sceneLoaded += OnLoaded;
        Make(SceneManager.GetActiveScene());   // the first scene was loaded before we were listening
    }

    static void OnLoaded(Scene scene, LoadSceneMode mode) => Make(scene);

    static void Make(Scene scene)
    {
        var data = Resources.Load<StreetColliders>("StreetColliders");
        if (data == null || data.boxes == null || data.scenePath != scene.path) return;
        foreach (var go in scene.GetRootGameObjects()) if (go.name == RootName) return;
        var root = new GameObject(RootName);
        SceneManager.MoveGameObjectToScene(root, scene);
        foreach (var b in data.boxes)
        {
            var go = new GameObject(b.name);
            go.transform.SetParent(root.transform, false);
            go.transform.SetPositionAndRotation(b.center, b.rotation);
            go.AddComponent<BoxCollider>().size = b.size;
        }
    }
}
