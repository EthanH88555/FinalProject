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
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void InstallSpawner()
    {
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
        if (bike != null) bike.gameObject.AddComponent<FreeRide>();
    }

    void Start()
    {
        // The challenge's delivery HUD hides the old on-screen speedometer too: the scooter's dashboard shows the speed.
        var old = FindAnyObjectByType<MotorcycleHUD>();
        if (old && old.transform.Find("Speedometer") is Transform dial) dial.gameObject.SetActive(false);
        // on its own object: a second AudioSource on the bike would clash with EngineAudio's filter callback
        if (!GetComponentInChildren<DeliveryHorn>())
        {
            var horn = new GameObject("Horn");
            horn.transform.SetParent(transform, false);
            horn.AddComponent<DeliveryHorn>();
        }
    }
}
