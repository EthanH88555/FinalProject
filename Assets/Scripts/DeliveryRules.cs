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

    // The yellow loading box by the CSIE side door (engBuilding frame, north road kerb). The campus parking builder
    // paints it from these values; stage 3's handoff is inside it.
    public const float LoadingStart = 71f, LoadingEnd = 77f, LoadingWidth = 2.5f;
    // Stage 1's circle sits on the roundabout's lane divider and spans both lanes (ring b 11.3–20.7). Stage 2's spans
    // the avenue's northbound carriageway (7.5 m) by the 活動中心. At 資工館 the radius is the short half-extent of the
    // loading box (DeliveryRoute.HandoffZone).
    // Stage 1 (a咖 → roundabout, 220 m) and stage 2 (→ 活動中心, 262 m) get 25 s each. A full
    // throttle run in a straight line takes about 15.8 s and 18.3 s.
    static readonly StageRule[] Stages =
    {
        new StageRule(25f, 4.7f),
        new StageRule(25f, 3.75f),
        new StageRule(55f, LoadingWidth * .5f),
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

    /// <summary>z of the junction whose signal the red-light runner reads (大學路口, the only signal on stage 1's route).</summary>
    internal const float RedLightJunctionZ = 161.7f;

    // South crossing at the gate junction, by the 鍋序 sign.
    internal const float ParkedCrosswalkZ = 71.9f;
    internal const float GateCrossroadZ = 81.5f;
    internal const float RunnerChance = .90f;
    internal const float EncounterRearmMetres = 55f;
    internal const float EncounterRearmSeconds = 7f;

    // Stage 1 dynamic encounter pool along Shennong Rd (a咖 → 大學路口): rolled at random, non-fixed z positions
    // with replacement each run (and on rearm) so encounters can repeat unpredictably (2026/12/19, asked for).
    internal const float Stage1DynamicStartZ = 20f, Stage1DynamicEndZ = 134f;
    internal const float Stage1StepMin = 24f, Stage1StepMax = 35f;
    internal const float Stage1DynamicChance = .90f;
    internal static readonly EventKind[] Stage1DynamicKinds =
    {
        EventKind.OncomingEBike,
        EventKind.SuddenRightVehicle,
        EventKind.PedestrianFromParkedVehicle,
        EventKind.PedestrianFromMedian,
    };
    internal static readonly EventKind[] Stage1CrossroadKinds =
    {
        EventKind.OncomingEBike,
        EventKind.SuddenRightVehicle,
        EventKind.UnsignalledTurn,
    };

    // Stage 2 (圓環 → 活動中心): includes repeatable oncoming motorcycle NPCs alongside pedestrian groups and e-bikes
    // (2026/12/19, asked for).
    internal const float Stage2StartMetres = 44f, Stage2EndMetres = 236f;
    internal const float Stage2StepMin = 30f, Stage2StepMax = 42f;
    internal const float Stage2DynamicChance = .85f;
    internal static readonly EventKind[] Stage2DynamicKinds =
    {
        EventKind.OncomingScooter,
        EventKind.OncomingScooter,
        EventKind.PedestrianGroup,
        EventKind.HighSpeedEBike,
    };

    static readonly Encounter[][] Encounters =
    {
        // stage 1 fixed anchor: 大學路口 red-light runner; the rest of Shennong Rd is rolled dynamically in BuildSchedule.
        new[]
        {
            ShennongZ(EventKind.RedLightRunner, RedLightJunctionZ, .90f),
        },
        // stage 2 is rolled dynamically in BuildSchedule (including repeatable OncomingScooter).
        System.Array.Empty<Encounter>(),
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
    public const float EncounterCooldownSeconds = 1.8f;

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
            case EventKind.OncomingScooter:    return 2.6f;
            case EventKind.RedLightRunner:     return 1.85f;
            case EventKind.SuddenRightVehicle: return 2.45f;
            default:                           return 2.2f;
        }
    }

    // ---------------------------------------------------------------- helpers

    // stage 1 -> 0, 2 -> 1, ..., anything else -> the last entry (the original `stage == 1 ? a : stage == 2 ? b : c`)
    static int Index(int stage, int count) => stage >= 1 && stage <= count ? stage - 1 : count - 1;
}
