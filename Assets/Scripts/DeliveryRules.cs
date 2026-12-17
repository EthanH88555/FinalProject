using System.Collections.Generic;
using EventKind = DeliveryTrafficEvents.EventKind;

/// <summary>
/// Delivery-mode gameplay tuning in one place: each stage's time limit and finish circle, the meal rule on arrival,
/// what an NPC contact costs, and the scripted traffic encounters. Values follow the group decisions recorded in
/// docs/ai-reference/gameplay.md; change them here, not in the systems that read them.
/// </summary>
public static class DeliveryRules
{
    // ---------------------------------------------------------------- stages

    /// <summary>One delivery leg: its time limit and the half-width of its finish zone.</summary>
    public readonly struct StageRule
    {
        public readonly float Seconds;
        public readonly float FinishRadius;

        public StageRule(float seconds, float finishRadius)
        {
            Seconds = seconds;
            FinishRadius = finishRadius;
        }
    }

    // Dimensions used by the campus parking builder, independent of the story finish.
    public const float LoadingStart = 71f, LoadingEnd = 77f, LoadingWidth = 2.5f;
    // Stage 2 includes the ride beyond the bridge to the east turn. Stage 3 ends on the northbound lane
    // facing the CSIE portico, between the two planted strips.
    static readonly StageRule[] Stages =
    {
        new StageRule(40f, 2.6f),
        new StageRule(35f, 4.2f),
        new StageRule(55f, 2.15f),
    };

    /// <summary>Rules of stage 1..3; any other number gets the last stage's, as before.</summary>
    public static StageRule ForStage(int stage) => Stages[Index(stage, Stages.Length)];

    // ---------------------------------------------------------------- meals

    /// <summary>Meals the bike must still carry on arrival, from <see cref="FirstStageWithMealCheck"/> on.</summary>
    public const int MinMealsOnArrival = 6;

    /// <summary>The first delivery has no meal threshold.</summary>
    public const int FirstStageWithMealCheck = 2;

    public static bool HasEnoughMeals(int stage, int meals) =>
        stage < FirstStageWithMealCheck || meals >= MinMealsOnArrival;

    // All roads: first fine after 0.5 s continuously outside the allowed lane, then every 3 s.
    public const float LaneCorrectionSeconds = .5f;
    public const float LaneFineInterval = 3f;
    public const int LaneFineMeals = 1;

    // ---------------------------------------------------------------- collisions

    /// <summary>What an NPC contact costs when no treasure blocks it: meals lost, and the share of the current speed
    /// lost.</summary>
    public readonly struct ImpactRule
    {
        public readonly int MealsLost;
        public readonly float SlowFraction;

        public ImpactRule(int mealsLost, float slowFraction)
        {
            MealsLost = mealsLost;
            SlowFraction = slowFraction;
        }
    }

    /// <summary>Seconds after a contact (blocked or not) during which further contacts are ignored.</summary>
    public const float HitGraceSeconds = 2f;

    /// <summary>Penalty of one contact. Obstacles cost nothing (fixed objects only stop the bike physically).</summary>
    public static ImpactRule Impact(HitKind kind)
    {
        switch (kind)
        {
            case HitKind.Pedestrian: return new ImpactRule(1, .20f);
            case HitKind.Bicycle:    return new ImpactRule(1, .20f);
            case HitKind.EBike:      return new ImpactRule(1, .30f);
            case HitKind.Scooter:    return new ImpactRule(2, .40f);
            case HitKind.Car:        return new ImpactRule(2, .50f);
            case HitKind.Truck:      return new ImpactRule(3, .70f);
            case HitKind.Bus:        return new ImpactRule(3, .70f);
            default:                 return new ImpactRule(0, 0f);
        }
    }

    // ---------------------------------------------------------------- traffic encounters (DeliveryTrafficEvents)

    /// <summary>One scripted encounter slot, rolled once when a stage starts.</summary>
    internal readonly struct Encounter
    {
        public readonly EventKind Kind;
        /// <summary>Metres along the stage route; with <see cref="OnShennong"/>, the z of a Shennong junction centre,
        /// projected onto the route when the stage starts.</summary>
        public readonly float Position;
        public readonly bool OnShennong;
        public readonly float Chance;

        public Encounter(EventKind kind, float position, bool onShennong, float chance)
        {
            Kind = kind;
            Position = position;
            OnShennong = onShennong;
            Chance = chance;
        }
    }

    static Encounter ShennongZ(EventKind kind, float z, float chance) => new Encounter(kind, z, true, chance);
    static Encounter RouteMetres(EventKind kind, float metres, float chance) => new Encounter(kind, metres, false, chance);

    /// <summary>z of the junction whose signal the red-light runner reads (公園北).</summary>
    internal const float RedLightJunctionZ = -71f;

    // South crossing at the gate junction, by the 鍋序 sign.
    internal const float ParkedCrosswalkZ = 71.9f;
    internal const float RunnerChance = .60f;
    internal const float EncounterRearmMetres = 70f;
    internal const float EncounterRearmSeconds = 9f;

    static readonly Encounter[][] Encounters =
    {
        // stage 1 runs along Shennong: real junction centres for crossing traffic
        new[]
        {
            ShennongZ(EventKind.UnsignalledTurn, -189.5f, .50f),
            ShennongZ(EventKind.OncomingEBike, -135f, .60f),
            ShennongZ(EventKind.RedLightRunner, RedLightJunctionZ, .50f),
            ShennongZ(EventKind.SuddenRightVehicle, 0f, .50f),
            ShennongZ(EventKind.PedestrianFromParkedVehicle, ParkedCrosswalkZ, 1f),
            ShennongZ(EventKind.PedestrianFromMedian, 128f, .50f),
        },
        // stage 2: roundabout toward the campus right turn
        new[]
        {
            RouteMetres(EventKind.PedestrianGroup, 56f, .80f),
            RouteMetres(EventKind.HighSpeedEBike, 111f, .70f),
            RouteMetres(EventKind.PedestrianGroup, 168f, .80f),
            RouteMetres(EventKind.HighSpeedEBike, 222f, .70f),
        },
        // stage 3: two early packs and two on the long straight before the final turn
        new[]
        {
            RouteMetres(EventKind.SlowBicyclePack, 37f, .90f),
            RouteMetres(EventKind.SlowBicyclePack, 106f, .90f),
            RouteMetres(EventKind.SlowBicyclePack, 385f, .65f),
            RouteMetres(EventKind.SlowBicyclePack, 495f, .65f),
        },
    };

    /// <summary>Encounter slots of stage 1..3; any other number gets the last stage's, as before.</summary>
    internal static IReadOnlyList<Encounter> EncountersFor(int stage) => Encounters[Index(stage, Encounters.Length)];

    /// <summary>Encounters only trigger while the bike is at most this far (m) from the route.</summary>
    public const float EncounterMaxCrossTrack = 15f;

    /// <summary>Minimum gap between two encounters (s).</summary>
    public const float EncounterCooldownSeconds = 3f;

    /// <summary>A slot closer than max(metres, speed × seconds) is dropped: never a point-blank spawn.</summary>
    public const float EncounterMinLeadMetres = 12f;
    public const float EncounterMinLeadSeconds = 1.5f;

    /// <summary>A slot spawns once it is within max(<see cref="EncounterMinApproachMetres"/>,
    /// speed × <see cref="EncounterApproachSeconds"/>).</summary>
    public const float EncounterMinApproachMetres = 19f;

    internal static float EncounterApproachSeconds(EventKind kind)
    {
        switch (kind)
        {
            case EventKind.SlowBicyclePack:    return 4f;
            case EventKind.PedestrianGroup:    return 3.3f;
            case EventKind.RedLightRunner:     return 1.85f;
            case EventKind.SuddenRightVehicle: return 2.45f;
            default:                           return 2.2f;
        }
    }

    // ---------------------------------------------------------------- helpers

    // stage 1 -> 0, 2 -> 1, ..., anything else -> the last entry (the original `stage == 1 ? a : stage == 2 ? b : c`)
    static int Index(int stage, int count) => stage >= 1 && stage <= count ? stage - 1 : count - 1;
}
