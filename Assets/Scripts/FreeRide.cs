using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 自由模式: riding around the whole map with no order, timer, stop, failure, meal loss, treasures or scripted traffic
/// events; hitting something is only the bike's own physical reaction. NPC traffic, pedestrians, traffic lights, the
/// minimap, the horn and the pause menu (退出 goes back to the title screen) work as in the challenge.
/// In this mode DeliveryRun, TreasureSystem (which carries the delivery HUD) and DeliveryTrafficEvents are not created.
/// </summary>
public sealed class FreeRide : MonoBehaviour
{
    static Pose? resumePose;

    // Reload so traffic, colliders and HUD all start in free mode. Carry over only the bike's pose.
    public static void ContinueFrom(Rigidbody bike)
    {
        resumePose = new Pose(bike.position, bike.rotation);
        GameMode.Set(GameMode.Kind.Free);
        GameProgress.NewGame();
        SceneManager.LoadScene(bike.gameObject.scene.name);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void InstallSpawner()
    {
        resumePose = null;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        SpawnIfNeeded();
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single) SpawnIfNeeded();
    }

    static void SpawnIfNeeded()
    {
        if (!GameMode.IsFree || FindAnyObjectByType<MainMenu>() != null || FindAnyObjectByType<FreeRide>() != null) return;
        var bike = FindAnyObjectByType<MotorcycleController>();
        if (!bike) return;
        if (resumePose is Pose pose)
        {
            resumePose = null;
            var body = bike.GetComponent<Rigidbody>();
            body.position = pose.position;
            body.rotation = pose.rotation;
        }
        bike.gameObject.AddComponent<FreeRide>();
    }

    void Start()
    {
        // The same overlay as the challenge, with only the riding dial enabled.
        new GameObject("FreeRideHUD", typeof(RectTransform), typeof(DeliveryHUD));
        // on its own object: a second AudioSource on the bike would clash with EngineAudio's filter callback
        if (!GetComponentInChildren<DeliveryHorn>())
        {
            var horn = new GameObject("Horn");
            horn.transform.SetParent(transform, false);
            horn.AddComponent<DeliveryHorn>();
        }
    }
}
