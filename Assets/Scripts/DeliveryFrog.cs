using System;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>The imported frog, its props and the two Blender clips for the frozen delivery cutscene.</summary>
internal sealed class DeliveryFrog : IDisposable
{
    const string ModelPath = "FrogEnding/FrogPerformer";
    const float HeightScale = .44f;
    readonly GameObject actor;
    readonly GameObject meal, cutlet;
    readonly Material palette;
    readonly AnimationClip eat, laugh;

    public GameObject Root { get; }
    public float EatDuration => eat ? eat.length : 2.07f;
    public float LaughDuration => laugh ? laugh.length : 3.5f;

    public DeliveryFrog(Vector3 floor,Quaternion outward)
    {
        Root = new GameObject("奶蛙｜資工某");
        Root.transform.SetPositionAndRotation(floor,outward);
        var prefab = Resources.Load<GameObject>(ModelPath);
        var texture = Resources.Load<Texture2D>("FrogEnding/FrogPalette");
        if (!prefab || !texture)
        {
            Debug.LogError("The frog finale needs its imported FBX and color palette.");
            return;
        }

        actor = Object.Instantiate(prefab,Root.transform,false);
        actor.transform.localScale *= HeightScale;
        var facing = Find("Facing");
        if (facing)
        {
            Vector3 direction = Vector3.ProjectOnPlane(facing.position-Root.transform.position,Vector3.up);
            if (direction.sqrMagnitude > .001f)
                actor.transform.rotation = Quaternion.FromToRotation(direction,Root.transform.forward) * actor.transform.rotation;
        }

        var rendererList = actor.GetComponentsInChildren<Renderer>(true);
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        palette = new Material(shader) {name = "Frog color palette",mainTexture = texture};
        palette.SetFloat("_Smoothness",.28f);
        foreach (var renderer in rendererList)
        {
            var slots = renderer.sharedMaterials;
            for (int i = 0; i < slots.Length; i++) slots[i] = palette;
            renderer.sharedMaterials = slots;
            if (renderer is SkinnedMeshRenderer skin) skin.updateWhenOffscreen = true;
        }

        foreach (var clip in Resources.LoadAll<AnimationClip>(ModelPath))
        {
            if (clip.name == "EatPork") eat = clip;
            else if (clip.name == "LaughAndFall") laugh = clip;
        }
        var autoplay = actor.GetComponent<Animation>();
        if (autoplay) { autoplay.Stop(); autoplay.enabled = false; }
        if (!eat || !laugh) Debug.LogError("The frog finale needs the EatPork and LaughAndFall clips.");
        meal = Find("MealTray")?.gameObject;
        cutlet = Find("PorkCutlet")?.gameObject;
        Taste(0);
        if (meal) meal.SetActive(false);
        if (cutlet) cutlet.SetActive(false);
    }

    Transform Find(string objectName)
    {
        foreach (var item in actor.GetComponentsInChildren<Transform>(true))
            if (item.name == objectName) return item;
        return null;
    }

    public void ShowMeal()
    {
        if (meal) meal.SetActive(true);
        if (cutlet) cutlet.SetActive(true);
    }

    public void Taste(float seconds)
    {
        if (eat) eat.SampleAnimation(actor,Mathf.Min(seconds,EatDuration));
    }

    public void Laugh(float seconds)
    {
        if (cutlet && cutlet.activeSelf) cutlet.SetActive(false);
        if (laugh) laugh.SampleAnimation(actor,Mathf.Min(seconds,LaughDuration));
    }

    public void Dispose()
    {
        if (Root) { Root.SetActive(false); Object.Destroy(Root); }
        if (palette) Object.Destroy(palette);
    }
}
