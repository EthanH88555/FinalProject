using System.Collections.Generic;
using UnityEngine;

/// <summary>Reads the existing main-road parking pads. No parked scooter or map object is moved.</summary>
public class DeliveryParking : MonoBehaviour
{
    public struct Space { public Vector3 position; public float yaw; }
    public readonly List<Space> spaces=new();
    readonly Collider[] overlaps=new Collider[40];
    DeliveryLevel level;GameObject markers;
    public void Initialise(DeliveryLevel owner)
    {
        level=owner;markers=new GameObject("Available_MainRoad_Parking");markers.transform.SetParent(transform,false);
        foreach(var r in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude,FindObjectsSortMode.None)){
            if(r.name!="ParkingPad")continue;var b=r.bounds;
            if(Mathf.Abs(b.center.x)<9.5f||Mathf.Abs(b.center.x)>12.8f||b.center.z< -268||b.center.z>138||b.size.z<1.5f)continue;
            int count=Mathf.RoundToInt(b.size.z);float step=b.size.z/count;
            for(int i=0;i<count;i++)spaces.Add(new Space{position=new Vector3(b.center.x,b.max.y+.025f,b.min.z+step*(i+.5f)),yaw=b.center.x>0?90:270});
        }
        foreach(var s in spaces){
            // Show only nearby empty spaces; original white parking lines remain untouched.
            if(Vector3.Distance(s.position,owner.Target.pickupPoint)>48||!IsFree(s))continue;
            var go=new GameObject("Empty_Parking_Outline",typeof(LineRenderer));go.transform.SetParent(markers.transform,false);
            var line=go.GetComponent<LineRenderer>();line.sharedMaterial=owner.config.markerMaterial;line.useWorldSpace=true;line.loop=true;line.widthMultiplier=.045f;line.positionCount=4;
            var p=s.position+Vector3.up*.02f;
            line.SetPositions(new[]{p+new Vector3(-.96f,0,-.40f),p+new Vector3(.96f,0,-.40f),p+new Vector3(.96f,0,.40f),p+new Vector3(-.96f,0,.40f)});
            line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;line.receiveShadows=false;
        }
    }
    public bool IsFree(Space s)
    {
        int n=Physics.OverlapBoxNonAlloc(s.position+Vector3.up*.65f,new Vector3(.96f,.43f,.40f),overlaps,Quaternion.identity,~0,QueryTriggerInteraction.Ignore);
        if(n==overlaps.Length)return false;
        for(int i=0;i<n;i++){
            var c=overlaps[i];if(c.transform.IsChildOf(level.Bike.transform))continue;
            if(level.Traversal&&level.Traversal.Walker&&c.transform.IsChildOf(level.Traversal.Walker))continue;
            return false;
        }
        return true;
    }
    public bool Nearest(Vector3 position,float radius,out Space result)
    {
        result=default;float best=radius*radius;bool found=false;
        foreach(var s in spaces){float d=(new Vector2(s.position.x-position.x,s.position.z-position.z)).sqrMagnitude;
            if(d>=best||!IsFree(s))continue;best=d;result=s;found=true;}
        return found;
    }
    public void SetGuides(bool visible){if(markers)markers.SetActive(visible);}
}
