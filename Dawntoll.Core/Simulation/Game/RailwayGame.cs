using Dawntoll.Core.Simulation.Defense;
using Dawntoll.Core.World;
using Dawntoll.Core.Simulation.Voyages;
using System.Text.Json.Serialization;

using Dawntoll.Core.Simulation;

namespace Dawntoll.Core.Simulation.Game;

public sealed partial class RailwayGame
{
    public const int WalkerCount = WalkerPopulation.Count;
    public const int RepairCost = 4;
    public const int SunriseTick = 2400;
    public const int RespawnTicks = 30;
    public const int DressingTicks = 12;
    public const int SwingContactTicks = 2;
    public const int SwingDurationTicks = 4;
    public const int WalkerWindupTicks = 3;
    public const int WalkerReach = 150;
    public const int PlayerReach = WalkerReach * 6 / 5;
    public const int BarbedWindupTicks = 4;
    private const int HitProtectionTicks = 20;
    public static readonly GroundPoint Train = new(147, 352);
    private readonly Dictionary<int, PlayerOrder> _orders = [];
    private readonly Dictionary<int, string> _dogNames = [];
    public ValleyMap Map { get; private set; }
    public WorldFrame State { get; private set; }

    public RailwayGame(IEnumerable<int> players, int seed, int layout = ValleyMap.CurrentLayout) : this(players, seed, layout, new ValleyMap(seed, layout)) { }

    public RailwayGame(IEnumerable<int> players, int seed, int layout, ValleyMap map)
    {
        Map = map;
        var random = new Random(seed);
        var supplies = Enumerable.Range(0, 10).Select(i =>
        {
            GroundPoint point;
            do
            {
                var angle = (i + random.NextDouble()) * Math.Tau / 10;
                var radius = i < 5 ? random.Next(900, 4850) : random.Next(4100, 9700);
                point = new((int)(Math.Sin(angle) * radius), (int)(Math.Cos(angle) * radius));
            } while (!Map.OpenGround(point, 220));
            return new Supply(i, Map.ClearTrunk(point), true);
        }).ToArray();
        var walkers = WalkerPopulation.Spawn(Map, supplies, seed);
        State = new(0, 0, false, players.Select((id, i) => new PlayerState(id, new(350 + i * 60, 940), Heading: 180)).ToArray(), walkers,
            WorldInventory.Stock(Map, supplies), seed, [], layout, ValleyLife.Spawn(Map, seed), DefenseState.Start(Map), RoofDefense.Spawn(Map));
    }

    public RailwayGame(WorldFrame frame)
    {
        Map = new(frame.Seed, frame.Layout);
        DefenseState.Sync(Map, frame.Defense);
        State = frame with
        {
            Voyage = frame.Departed && frame.Voyage == default ? new(0, 0, VoyagePhase.Victory, frame.Tick) : frame.Voyage,
            Players = frame.Players.Select(p => p.Roof == null ? p with { Position = Map.ClearTrunk(p.Position) } : p).ToArray(),
            Walkers = frame.Walkers.Select(w => w.Roof == null ? w with { Position = Map.ClearTrunk(w.Position) } : w).ToArray(),
            Supplies = frame.Supplies.Select(s => s.Available && !s.Stowed && s.RoofSurface == 0 ? s with { Position = Map.ClearTrunk(s.Position) } : s).ToArray()
        };
        SyncRepairs(State.Supplies);
    }

    public void Input(int id, PlayerOrder order)
    {
        if (!State.Voyage.Interactive || Math.Abs((long)order.Forward) > 100 || Math.Abs((long)order.Side) > 100 || order.Heading is < 0 or >= 360 || order.Pitch is < -60 or > 60 ||
            !State.Players.Any(p => p.Id == id && p.Health > 0)) return;
        if (_orders.TryGetValue(id, out var pending))
            order = order with { Use = pending.Use || order.Use, Attack = pending.Attack || order.Attack, Drop = pending.Drop || order.Drop, Jump = pending.Jump || order.Jump };
        _orders[id] = order;
    }

    internal void NameDog(int owner, DogNaming order)
    {
        var name = order.Name?.Trim();
        var animals = State.Life!.Animals;
        if (!ValleyLife.ValidDogName(name) || (uint)order.AnimalId >= (uint)animals.Length ||
            animals[order.AnimalId] is not { Health: > 0, Owner: not 0 } animal || animal.Owner != owner) return;
        _dogNames[animal.Id] = name!;
    }
}
