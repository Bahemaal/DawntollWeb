using Dawntoll.Core.Simulation.Defense;
using Dawntoll.Core.World;
using Dawntoll.Core.Simulation.Voyages;
using System.Text.Json.Serialization;

using Dawntoll.Core.Simulation;

namespace Dawntoll.Core.Simulation.Game;

public sealed partial class RailwayGame
{
    public static int[] Checks(WorldFrame frame) => frame.Supplies.GroupBy(s => s.Id / 4).OrderBy(g => g.Key)
        .Select(group => unchecked((int)group.Sum(s => (1L + s.Id) * ((s.Available ? 1 : 0) + 3 * s.Position.X + 7 * s.Position.Z + 13 * s.Carrier + 17 * (int)s.Kind + (s.Stowed ? 23 : 0) + 47L * s.Dirt + 43L * s.FittedAt + 53L * s.Quantity + 61L * s.RoofSurface + 59L * s.NoiseTick + (s.Flight is { } f ? 29 * f.Elevation + 31 * f.SpeedX + 37 * f.SpeedZ + 41 * f.Rise : 0))))).ToArray();

    private void SyncRepairs(Supply[] supplies)
    {
        if (Map.Defense != null) return;
        foreach (var item in supplies.Where(s => s.Kind == ItemKind.WallSection))
        {
            var repair = Map.Repairs[item.Id - WorldInventory.RackItemCount];
            repair.Site.SetRepair(repair.Bounds, item.FittedAt > 0);
        }
    }

    public void RepairRegions(Supply[] supplies)
    {
        State = State with { Supplies = Merge(State.Supplies, supplies, s => s.Id) };
        SyncRepairs(supplies);
    }

    public bool Apply(WorldDelta delta)
    {
        if (delta.Tick != State.Tick + 1) return false;
        if (delta.Voyage is { } arrival && arrival.Leg == State.Voyage.Leg + 1 && arrival.Arrival == delta.Tick &&
            arrival.Phase == VoyagePhase.Repair && State.Voyage.Phase == VoyagePhase.Victory)
        {
            Arrive(arrival);
            return true;
        }
        var bodies = State.Bodies ?? [];
        if (delta.Bodies is { Length: > 0 } changed)
        {
            var merged = new List<FallenBody>(bodies);
            foreach (var body in changed)
            {
                if (!ValidBody(body) || body.Id > merged.Count) return false;
                if (body.Id == merged.Count) merged.Add(body); else merged[body.Id] = body;
            }
            bodies = merged.ToArray();
        }
        var players = Merge(State.Players, delta.Players, p => p.Id);
        var walkers = Merge(State.Walkers, delta.Walkers, w => w.Id);
        var supplies = Merge(State.Supplies, delta.Supplies, s => s.Id);
        var defense = delta.Defense ?? State.Defense;
        var cannons = delta.Cannons ?? State.Cannons;
        if (delta.Life is { } life && !ValleyLife.Valid(life, players, delta.Tick)) return false;
        if (!DefenseState.Valid(defense, State.Layout, delta.Tick, players, supplies)) return false;
        if (!RoofDefense.Valid(Map, cannons, players, walkers, delta.Tick, supplies)) return false;
        State = new(delta.Tick, delta.Repaired, delta.Departed, players,
            walkers, supplies, State.Seed, bodies, State.Layout, delta.Life ?? State.Life, defense, cannons, delta.Voyage ?? State.Voyage);
        SyncRepairs(delta.Supplies);
        if (delta.Defense != null) DefenseState.Sync(Map, defense);
        return delta.Checks == null || Checks(State).SequenceEqual(delta.Checks);
    }

    internal static bool ValidBody(FallenBody? body) => body is { Id: >= 0, Born: >= 0, Pose.Length: FallenBody.JointCount * 6 }
        && (body.Velocity == null || body.Velocity.Length == FallenBody.JointCount * 6);

    private static T[] Merge<T>(T[] current, T[] changed, Func<T, int> id) where T : class =>
        current.Select(item => changed.FirstOrDefault(next => id(next) == id(item)) ?? item).ToArray();
}
