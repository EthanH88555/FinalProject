using System;
using UnityEngine;

public enum DeliveryRunState { Ready, Riding, Won, Lost }
public enum DeliveryImpact { PedestrianOrBicycle, Scooter, Car, FixedObstacle }

/// <summary>Deterministic first-level state; kept separate from physics and presentation for verification.</summary>
public sealed class DeliveryRun
{
    public DeliveryRunState State { get; private set; } = DeliveryRunState.Ready;
    public int Meals { get; private set; }
    public float Seconds { get; private set; }
    public float InvulnerableUntil { get; private set; }
    public bool CarGuardUsed { get; private set; }
    public int Shields { get; private set; }
    public void Start(int meals, float seconds, int shields = 0)
    {
        Meals = Math.Max(1, meals); Seconds = Math.Max(1, seconds); Shields = shields;
        InvulnerableUntil = 0; CarGuardUsed = false; State = DeliveryRunState.Riding;
    }
    public void Tick(float dt)
    {
        if (State != DeliveryRunState.Riding) return;
        Seconds = Math.Max(0, Seconds - Math.Max(0, dt));
        if (Seconds <= 0) State = DeliveryRunState.Lost;
    }
    public bool Hit(DeliveryImpact kind, float now, bool dodge, bool carGuard, bool lockHealth = false)
    {
        if (State != DeliveryRunState.Riding || now < InvulnerableUntil || lockHealth) return false;
        InvulnerableUntil = now + 1.25f;
        if (dodge) return false;
        if (Shields > 0) { Shields--; return false; }
        int damage = Damage(kind);
        if (kind == DeliveryImpact.Car && Meals <= damage && carGuard && !CarGuardUsed)
        { CarGuardUsed = true; InvulnerableUntil = now + 3; return false; }
        Meals = Math.Max(0, Meals - damage);
        if (Meals == 0) State = DeliveryRunState.Lost;
        return true;
    }
    public bool Win()
    {
        if (State != DeliveryRunState.Riding || Seconds <= 0 || Meals <= 0) return false;
        State = DeliveryRunState.Won; return true;
    }
    public bool Fine(int meals)
    {
        if(State!=DeliveryRunState.Riding||meals<=0)return false;
        Meals=Math.Max(0,Meals-meals);if(Meals==0)State=DeliveryRunState.Lost;return true;
    }
    public static int Damage(DeliveryImpact kind) => kind == DeliveryImpact.Car ? 3 : kind == DeliveryImpact.Scooter ? 2 : 1;
    public static float SpeedRetained(DeliveryImpact kind) => kind == DeliveryImpact.Car ? 0 : kind == DeliveryImpact.Scooter ? .4f : .7f;
    public static float Stagger(DeliveryImpact kind) => kind == DeliveryImpact.Car ? 1 : kind == DeliveryImpact.Scooter ? .5f : .2f;
}
