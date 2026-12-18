using UnityEngine;

public partial class TrafficSystem
{
    // Cutscenes stage their own actors on the real map while the world is paused, so the traffic would stand frozen in
    // their way and the actors walk through it (人物穿模交通工具, 2026/12/18, asked for). The cutscene takes every vehicle and
    // person of the traffic (all spawned under this object, the delivery encounters too) off the map until it ends;
    // nothing moves meanwhile anyway (Update skips a paused frame).
    bool hiddenForCutscene;

    public void HideForCutscene()
    {
        if (hiddenForCutscene || !gameObject.activeSelf) return;
        hiddenForCutscene = true;
        gameObject.SetActive(false);
    }

    /// <summary>Brings the traffic back. Whatever stood within <paramref name="clearRadius"/> of
    /// <paramref name="clearAt"/> (where the cutscene leaves the player) goes elsewhere: Update spawns it again out of
    /// sight once time runs, so the ride does not resume inside a car that was hidden there.</summary>
    public void ShowAfterCutscene(Vector3 clearAt, float clearRadius)
    {
        if (!hiddenForCutscene) return;
        hiddenForCutscene = false;
        gameObject.SetActive(true);
        if (cars == null) return;
        foreach (var c in cars)
            if (c.view.gameObject.activeSelf && !c.view.Fallen && FlatDist(c.tr.position, clearAt) < clearRadius)
                Despawn(c);
        foreach (var p in peds)
            if (p.active && !p.view.Reacting && FlatDist(p.tr.position, clearAt) < clearRadius)
            {
                p.active = false;
                p.view.gameObject.SetActive(false);
            }
    }
}
