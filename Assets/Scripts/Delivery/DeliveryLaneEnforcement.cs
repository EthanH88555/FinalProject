using UnityEngine;

/// <summary>First-level game rule: use the northbound curb lane, not the inner or opposite lanes.</summary>
public sealed class DeliveryLaneRule
{
    public float WrongSeconds {get;private set;}
    float cooldown;
    public static bool IsWrongLane(Vector3 point,Vector3 forward)
    {
        if(point.z< -269||point.z>137||point.x< -9.75f||point.x>9.75f)return false;
        // Starting from Hi-Life or crossing a real junction is allowed. Riding along its inner lane is not.
        bool cross=Mathf.Abs(point.z+240.5f)<9||Mathf.Abs(point.z+189.5f)<9||Mathf.Abs(point.z+71)<11||Mathf.Abs(point.z)<5||Mathf.Abs(point.z-81.5f)<8;
        if(cross&&Mathf.Abs(forward.x)>.7f)return false;
        return point.x<5.05f;
    }
    public bool Tick(bool wrong,float dt)
    {
        if(dt<=0)return false;cooldown=Mathf.Max(0,cooldown-dt);WrongSeconds=wrong?WrongSeconds+dt:0;
        if(wrong&&WrongSeconds>=.65f&&cooldown<=0){cooldown=3;return true;}return false;
    }
}

public class DeliveryLaneEnforcement : MonoBehaviour
{
    public DeliveryLevel level;
    public bool IsWrong {get;private set;}
    public int Penalties {get;private set;}
    public DeliveryLaneRule Rule {get;}=new();
    void Update()
    {
        if(level.Run.State!=DeliveryRunState.Riding||PauseMenu.IsPaused||DeliveryInventoryUI.IsOpen||PickupInteraction.IsOpen||Time.deltaTime<=0)return;
        IsWrong=!level.Traversal.OnFoot&&DeliveryLaneRule.IsWrongLane(level.Bike.transform.position,level.Bike.transform.forward);
        if(Rule.Tick(IsWrong,Time.deltaTime)){Penalties++;level.PenalizeLane();}
    }
}
