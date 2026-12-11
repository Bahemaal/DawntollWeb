using Dawntoll.Core.Simulation.Game;
using System.Numerics;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.World;

namespace Dawntoll.Web.Rendering.Scene.Train;

internal sealed class BoardingRun
{
    private readonly Vector2[] _points;
    private readonly float[] _lengths;

    public BoardingRun(ValleyMap map, GroundPoint from, Vector3 landing)
    {
        var start = new Vector2(from.X * .01f, from.Z * .01f);
        var goal = new Vector2(landing.X, landing.Z);
        var nodes = new List<Vector2> { start, goal };
        var obstacles = map.Shelters.Select(s => s.Bounds).Append(new(-99, 225, 99, 581)).ToArray();
        foreach (var b in obstacles)
            foreach (var x in new[] { b.Left - 42, b.Right + 42 })
                foreach (var z in new[] { b.Back - 42, b.Front + 42 })
                    nodes.Add(new(x * .01f, z * .01f));

        bool Clear(Vector2 a, Vector2 b)
        {
            foreach (var box in obstacles)
            {
                var min = new Vector2(box.Left - 18, box.Back - 18) * .01f;
                var max = new Vector2(box.Right + 18, box.Front + 18) * .01f;
                if (a == start && a.X >= min.X && a.X <= max.X && a.Y >= min.Y && a.Y <= max.Y) continue;
                var delta = b - a;
                var enter = 0f;
                var leave = 1f;
                bool Slab(float p, float d, float low, float high)
                {
                    if (Math.Abs(d) < .0001f) return p >= low && p <= high;
                    var first = (low - p) / d;
                    var last = (high - p) / d;
                    enter = Math.Max(enter, Math.Min(first, last));
                    leave = Math.Min(leave, Math.Max(first, last));
                    return enter <= leave;
                }
                if (Slab(a.X, delta.X, min.X, max.X) && Slab(a.Y, delta.Y, min.Y, max.Y)) return false;
            }
            return true;
        }
        var previous = new int[nodes.Count];
        var cost = Enumerable.Repeat(float.PositiveInfinity, nodes.Count).ToArray();
        cost[0] = 0;
        var open = new PriorityQueue<int, float>();
        open.Enqueue(0, 0);
        while (open.TryDequeue(out var i, out var estimate))
        {
            if (i == 1) break;
            if (estimate > cost[i] + Vector2.Distance(nodes[i], goal) + .001f) continue;
            for (var j = 1; j < nodes.Count; j++)
            {
                var next = cost[i] + Vector2.Distance(nodes[i], nodes[j]);
                if (next >= cost[j] || !Clear(nodes[i], nodes[j])) continue;
                cost[j] = next;
                previous[j] = i;
                open.Enqueue(j, next + Vector2.Distance(nodes[j], goal));
            }
        }
        var path = new List<Vector2> { goal };
        for (var i = previous[1]; i != 0; i = previous[i]) path.Add(nodes[i]);
        path.Add(start);
        path.Reverse();
        _points = path.ToArray();
        _lengths = new float[_points.Length];
        for (var i = 1; i < _points.Length; i++) _lengths[i] = _lengths[i - 1] + Vector2.Distance(_points[i - 1], _points[i]);
    }

    public Vector2 Sample(float progress)
    {
        var length = progress * _lengths[^1];
        for (var i = 1; i < _points.Length; i++)
            if (length <= _lengths[i])
                return Vector2.Lerp(_points[i - 1], _points[i], (length - _lengths[i - 1]) / Math.Max(.001f, _lengths[i] - _lengths[i - 1]));
        return _points[^1];
    }
}
