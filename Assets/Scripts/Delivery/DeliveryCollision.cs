using UnityEngine;

public class DeliveryCollision : MonoBehaviour
{
    public DeliveryLevel level;
    void OnCollisionEnter(Collision hit)=>Check(hit);
    void OnCollisionStay(Collision hit)=>Check(hit);
    void Check(Collision hit)
    {
        if(!level||PauseMenu.IsPaused||DeliveryLevel.IsResult||level.Traversal&&level.Traversal.OnFoot||hit.contactCount==0)return;
        bool side=false;for(int i=0;i<hit.contactCount;i++)if(Mathf.Abs(hit.GetContact(i).normal.y)<.55f)side=true;
        if(!side)return; // road, ramps and curb tops are not obstacles
        var vehicle=hit.collider.GetComponentInParent<TrafficVehicle>();
        float speed=Mathf.Max(hit.relativeVelocity.magnitude,Mathf.Abs(level.Bike.SpeedKmh)/3.6f);
        if(vehicle&&TrafficSystem.Instance)speed=Mathf.Max(speed,TrafficSystem.Instance.VehicleSpeed(vehicle));
        if(speed<1.4f)return; // resting contact cannot repeatedly consume meals
        var pedestrian=hit.collider.GetComponentInParent<Pedestrian>();
        var kind=pedestrian||vehicle&&vehicle.bicycle&&!vehicle.electric?DeliveryImpact.PedestrianOrBicycle:
            vehicle?(vehicle.scooter||vehicle.electric?DeliveryImpact.Scooter:DeliveryImpact.Car):DeliveryImpact.FixedObstacle;
        level.Impact(kind,vehicle);
    }
}

public class DeliveryPickupZone : MonoBehaviour
{
    public DeliveryLevel level;
    void OnTriggerEnter(Collider other)
    {
        if(level&&other.GetComponentInParent<MotorcycleController>())level.Announce("在主幹道旁找空停車格，煞停後按 E 下車");
    }
}
