namespace Dawntoll.Core;

public readonly record struct GroundPoint(int X, int Z)
{
    public int DistanceSquared(GroundPoint other) => (X - other.X) * (X - other.X) + (Z - other.Z) * (Z - other.Z);
    public GroundPoint Offset(double x, double z) => new(Math.Clamp(X + (int)Math.Round(x), -2900, 2900), Math.Clamp(Z + (int)Math.Round(z), -2900, 2900));
}

public sealed record PlayerState(int Id, GroundPoint Position, int Heading = 0, int Cargo = 0, int Health = 3);
public sealed record Walker(int Id, GroundPoint Position, int Health);
public sealed record Supply(int Id, GroundPoint Position, bool Available);
public sealed record PlayerOrder(int Forward, int Side, int Heading, bool Use, bool Attack);
public sealed record WorldFrame(int Tick, int Repaired, bool Departed, PlayerState[] Players, Walker[] Walkers, Supply[] Supplies);
public sealed record WorldDelta(int Tick, int Repaired, bool Departed, PlayerState[] Players, Walker[] Walkers, Supply[] Supplies, int[]? Checks);

public sealed class RailwayGame
{
    public const int RepairCost = 4;
    public const int SunriseTick = 1200;
    public static readonly GroundPoint Train = new(0, 0);
    private readonly Dictionary<int, PlayerOrder> _orders = [];
    public WorldFrame State { get; private set; }

    public RailwayGame(IEnumerable<int> players, int seed)
    {
        var random = new Random(seed);
        var supplies = Enumerable.Range(0, 10).Select(i =>
        {
            var angle = i * Math.Tau / 10;
            var radius = random.Next(650, 2000);
            return new Supply(i, new((int)(Math.Sin(angle) * radius), (int)(Math.Cos(angle) * radius)), true);
        }).ToArray();
        var walkers = supplies.Where(s => s.Id % 3 == 2).Select(s => new Walker(s.Id, s.Position.Offset(130, 130), 2)).ToArray();
        State = new(0, 0, false, players.Select((id, i) => new PlayerState(id, new(-140 + i * 60, 170), Heading: 180)).ToArray(), walkers, supplies);
    }

    public RailwayGame(WorldFrame frame) => State = frame;

    public void Input(int id, PlayerOrder order)
    {
        if (Math.Abs((long)order.Forward) > 100 || Math.Abs((long)order.Side) > 100 || order.Heading is < 0 or >= 360) return;
        _orders[id] = order;
    }

    public WorldDelta Step()
    {
        var previous = State;
        var players = previous.Players.ToArray();
        var walkers = previous.Walkers.ToArray();
        var supplies = previous.Supplies.ToArray();
        var repaired = previous.Repaired;
        var tick = previous.Tick + 1;
        for (var i = 0; i < players.Length; i++)
        {
            var player = players[i];
            if (!_orders.TryGetValue(player.Id, out var order)) continue;
            var angle = order.Heading * Math.PI / 180;
            var scale = 45 / Math.Max(100, Math.Sqrt(order.Forward * order.Forward + order.Side * order.Side));
            var position = player.Position.Offset((Math.Sin(angle) * order.Forward + Math.Cos(angle) * order.Side) * scale, (Math.Cos(angle) * order.Forward - Math.Sin(angle) * order.Side) * scale);
            var cargo = player.Cargo;
            if (order.Use && position.DistanceSquared(Train) <= 40000) { repaired = Math.Min(RepairCost, repaired + cargo); cargo = 0; }
            else if (order.Use && cargo < RepairCost)
            {
                var index = Array.FindIndex(supplies, s => s.Available && s.Position.DistanceSquared(position) < 40000);
                if (index >= 0) { supplies[index] = supplies[index] with { Available = false }; cargo++; }
            }
            if (order.Attack && tick % 4 == 0)
            {
                var target = Array.FindIndex(walkers, w => w.Health > 0 && w.Position.DistanceSquared(position) < 62500);
                if (target >= 0) walkers[target] = walkers[target] with { Health = walkers[target].Health - 1 };
            }
            players[i] = player with { Position = position, Heading = order.Heading, Cargo = cargo };
        }
        for (var i = 0; i < walkers.Length; i++)
        {
            var walker = walkers[i];
            if (walker.Health == 0) continue;
            var target = players.MinBy(p => p.Position.DistanceSquared(walker.Position));
            if (target == null) continue;
            var distance = Math.Sqrt(target.Position.DistanceSquared(walker.Position));
            if (distance > 950) continue;
            if (distance > 70)
                walkers[i] = walker with { Position = walker.Position.Offset(14 * (target.Position.X - walker.Position.X) / distance, 14 * (target.Position.Z - walker.Position.Z) / distance) };
            else if (tick % 20 == 0)
                players[Array.IndexOf(players, target)] = target.Health == 1 ? target with { Position = new(-140, 170), Health = 3 } : target with { Health = target.Health - 1 };
        }
        State = new(tick, repaired, repaired >= RepairCost && tick >= SunriseTick, players, walkers, supplies);
        var verify = tick % 30 == 0;
        return new(tick, repaired, State.Departed, verify ? players : players.Except(previous.Players).ToArray(),
            verify ? walkers : walkers.Except(previous.Walkers).ToArray(), supplies.Except(previous.Supplies).ToArray(),
            verify ? Checks(State) : null);
    }

    public static int[] Checks(WorldFrame frame) => frame.Supplies.GroupBy(s => s.Id / 4).OrderBy(g => g.Key)
        .Select(group => group.Sum(s => (1 + s.Id) * ((s.Available ? 1 : 0) + 3 * s.Position.X + 7 * s.Position.Z))).ToArray();

    public void RepairRegions(Supply[] supplies) =>
        State = State with { Supplies = Merge(State.Supplies, supplies, s => s.Id) };

    public bool Apply(WorldDelta delta)
    {
        if (delta.Tick != State.Tick + 1) return false;
        State = new(delta.Tick, delta.Repaired, delta.Departed, Merge(State.Players, delta.Players, p => p.Id),
            Merge(State.Walkers, delta.Walkers, w => w.Id), Merge(State.Supplies, delta.Supplies, s => s.Id));
        return delta.Checks == null || Checks(State).SequenceEqual(delta.Checks);
    }

    private static T[] Merge<T>(T[] current, T[] changed, Func<T, int> id) where T : class =>
        current.Select(item => changed.FirstOrDefault(next => id(next) == id(item)) ?? item).ToArray();
}
