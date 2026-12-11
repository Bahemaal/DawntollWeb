using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.World;

namespace Dawntoll.Core.Simulation.Voyages;

internal sealed class WalkerPursuit
{
    private sealed record Route(GroundPoint Goal, Queue<GroundPoint> Steps, int Retry);
    private readonly Dictionary<int, Route> _routes = [];
    private static readonly (int X, int Z)[] Directions = [(1, 0), (0, 1), (-1, 0), (0, -1), (1, 1), (-1, 1), (-1, -1), (1, -1)];

    public GroundPoint Move(ValleyMap map, Walker walker, GroundPoint goal, int speed, int tick)
    {
        var from = walker.Position;
        GroundPoint Toward(GroundPoint p)
        {
            var scale = speed / Math.Max(speed, Math.Sqrt(from.DistanceSquared(p)));
            return map.Move(from, (p.X - from.X) * scale, (p.Z - from.Z) * scale);
        }
        if (_routes.TryGetValue(walker.Id, out var route) && route.Goal.DistanceSquared(goal) <= 300 * 300)
        {
            while (route.Steps.TryPeek(out var step))
            {
                if (from.DistanceSquared(step) <= speed * speed) { route.Steps.Dequeue(); continue; }
                var next = Toward(step);
                if (next != from) return next;
                break;
            }
            if (tick < route.Retry) return Toward(goal);
        }
        var direct = Toward(goal);
        if (from.DistanceSquared(direct) >= speed * speed * .6 || from.DistanceSquared(goal) < speed * speed) return direct;
        var steps = Detour(map, from, goal);
        _routes[walker.Id] = new(goal, steps, tick + 15);
        return steps.TryPeek(out var first) ? Toward(first) : direct;
    }

    private static Queue<GroundPoint> Detour(ValleyMap map, GroundPoint from, GroundPoint goal)
    {
        const int cell = 50;
        var open = new PriorityQueue<GroundPoint, double>();
        var parent = new Dictionary<GroundPoint, GroundPoint>();
        var costs = new Dictionary<GroundPoint, double> { [from] = 0 };
        open.Enqueue(from, 0);
        var best = from;
        for (var visit = 0; visit < 420 && open.TryDequeue(out var p, out _); visit++)
        {
            if (p.DistanceSquared(goal) < best.DistanceSquared(goal)) best = p;
            if (p.DistanceSquared(goal) < cell * cell || p != from && p.DistanceSquared(from) > 180 * 180 &&
                WorldInventory.Reachable(map, p, goal, 1200)) { best = p; break; }
            foreach (var (x, z) in Directions)
            {
                var next = p.Offset(cell * x, cell * z);
                var cost = costs[p] + (x * z == 0 ? cell : cell * 1.414);
                if (costs.TryGetValue(next, out var known) && cost >= known || map.Move(p, x * cell, z * cell) != next) continue;
                parent[next] = p;
                costs[next] = cost;
                open.Enqueue(next, cost + Math.Sqrt(next.DistanceSquared(goal)));
            }
        }
        var path = new Stack<GroundPoint>();
        for (var p = best; p != from; p = parent[p]) path.Push(p);
        return new(path);
    }
}
