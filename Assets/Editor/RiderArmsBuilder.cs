using UnityEditor;
using UnityEngine;

public static class RiderArmsBuilder
{
    [MenuItem("Tools/機車/建立騎士手臂")]
    static void Menu() => Debug.Log(Build());

    public static string Build()
    {
        PlayerScooterBuilder.Apply(true);
        return "已套用 Blender 騎士手臂與手套。";
    }

    internal static void Fit(Transform model, Transform lean, Transform steering)
    {
        var arms = lean.Find("RiderArms");
        foreach (string side in new[]{"L","R"})
        {
            PlayerScooterBuilder.Bind(model,"UpperSleeve",arms.Find("UpperArm"+side),"Sleeve");
            PlayerScooterBuilder.Bind(model,"ForeSleeve",arms.Find("Forearm"+side),"Sleeve");
            PlayerScooterBuilder.Bind(model,"Glove"+side,steering.Find("Hand"+side),"Glove");
        }
        arms.GetComponent<RiderArms>().Pose();
    }
}
