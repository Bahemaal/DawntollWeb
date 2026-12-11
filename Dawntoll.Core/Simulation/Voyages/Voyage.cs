using Dawntoll.Core.Simulation.Game;
using System.Text.Json.Serialization;
using Dawntoll.Core.World;

namespace Dawntoll.Core.Simulation.Voyages;

public enum VoyagePhase { Repair, Hold, Boarding, Travel, Lost, Victory }

public enum Loss { None, Dawn, Crew, Casualty }

public readonly record struct Voyage(int Leg, int Arrival, VoyagePhase Phase, int Since, Loss Loss = Loss.None, int Casualty = 0)
{
    public const int MaximumLevel = WorldInventory.PartCount - RailwayGame.RepairCost + 1;
    public const int ExtraRepairTicks = 50;
    public const int BoardingTicks = 48;
    public const int ShotTicks = 76;
    public const int DayShot = 3;
    public const int ArrivalShot = 4;
    public const int DayShotTicks = 160;
    public const int VictoryTicks = 50;
    public const int TravelTicks = 4 * ShotTicks + DayShotTicks;

    public static int ShotStart(int shot) => shot * ShotTicks + (shot > DayShot ? DayShotTicks - ShotTicks : 0);
    public static int ShotDuration(int shot) => shot == DayShot ? DayShotTicks : ShotTicks;
    public static int TravelShot(float elapsed) => elapsed < ShotStart(DayShot)
        ? Math.Clamp((int)(elapsed / ShotTicks), 0, DayShot - 1)
        : elapsed < ShotStart(ArrivalShot) ? DayShot : ArrivalShot;
    [JsonIgnore] public int Level => Leg + 1;
    [JsonIgnore] public int RequiredParts => RailwayGame.RepairCost + Leg;
    [JsonIgnore] public bool FinalLevel => Level == MaximumLevel;
    [JsonIgnore] public bool Completed => FinalLevel && Phase == VoyagePhase.Victory;
    [JsonIgnore] public int HoldTicks => Level * 600;
    [JsonIgnore] public bool Cinematic => Phase is VoyagePhase.Boarding or VoyagePhase.Travel or VoyagePhase.Victory;
    [JsonIgnore] public bool Interactive => Phase is VoyagePhase.Repair or VoyagePhase.Hold;

    public int SunriseAt(int layout) => Arrival + RailwayGame.SunriseTick + Leg * ExtraRepairTicks;

    public int DepartureAt(int layout) => Since + HoldTicks;

    public float Light(float tick, int layout)
    {
        var time = Math.Max(0, tick - Arrival) / (SunriseAt(layout) - Arrival) % 2;
        return time <= 1 ? time : 2 - time;
    }

    public static int RouteSeed(int seed, int stop) => unchecked((int)((uint)(seed ^ stop * 7919) * 747796405u + 2891336453u));

    public Voyage Evaluate(WorldFrame frame)
    {
        if (frame.Players.Length == 0) return this;
        var tick = frame.Tick;
        if (Phase == VoyagePhase.Hold)
        {
            var fallen = frame.Players.FirstOrDefault(p => p.Health == 0 && p.LastHitTick == tick);
            if (fallen != null) return this with { Phase = VoyagePhase.Lost, Since = tick, Loss = Loss.Casualty, Casualty = fallen.Id };
            if (tick >= DepartureAt(frame.Layout)) return this with { Phase = VoyagePhase.Boarding, Since = tick };
            return this;
        }
        if (frame.Players.All(p => p.Health == 0))
            return this with { Phase = VoyagePhase.Lost, Since = tick, Loss = Loss.Crew };
        if (frame.Repaired >= RequiredParts)
        {
            var casualty = frame.Players.FirstOrDefault(p => p.Health == 0 && p.LastHitTick == tick);
            return casualty == null ? this with { Phase = VoyagePhase.Hold, Since = tick }
                : this with { Phase = VoyagePhase.Lost, Since = tick, Loss = Loss.Casualty, Casualty = casualty.Id };
        }
        return tick >= SunriseAt(frame.Layout)
            ? this with { Phase = VoyagePhase.Lost, Since = tick, Loss = Loss.Dawn } : this;
    }
}
