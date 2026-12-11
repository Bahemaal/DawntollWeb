using Dawntoll.Core.Simulation.Game;
using System.Numerics;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.Simulation.Voyages;
using Dawntoll.Web.Rendering.Scene.Animation;

namespace Dawntoll.Web.Rendering.Scene.Train;

internal sealed partial class DepartureFilm
{
    private readonly Dictionary<int, (FallenBody From, FallenBody To)> _falls = [];
    private readonly Dictionary<int, int> _swings = [];
    private int? _contactTick;

    public void AdvanceBoarding(WorldFrame frame, float renderTick)
    {
        if (frame.Voyage.Phase != VoyagePhase.Boarding) return;
        var end = (int)MathF.Ceiling(renderTick);
        for (var tick = (_contactTick ?? frame.Voyage.Since) + 1; tick <= end; tick++)
        {
            foreach (var id in _falls.Keys)
            {
                var body = _falls[id].To;
                _falls[id] = (body, BodyDynamics.Step(body, map, frame.Seed));
            }
            var elapsed = tick - frame.Voyage.Since - 1;
            var index = elapsed / Voyage.BoardingTicks;
            if (index >= frame.Players.Length || elapsed % Voyage.BoardingTicks >= Voyage.BoardingTicks * .77f) continue;
            var from = Actor(frame, index, tick - 1);
            var to = Actor(frame, index, tick);
            var path = to - from;
            if (path.LengthSquared() < .0001f) continue;
            var player = frame.Players[index];
            var armed = WorldInventory.Held(frame.Supplies, player.Id) != null;
            var reach = armed ? 1.5f : .91f;
            foreach (var walker in frame.Walkers)
            {
                if (walker.Health <= 0 || _falls.ContainsKey(walker.Id)) continue;
                var at = new Vector3(walker.Position.X * .01f, (float)map.WalkingHeight(walker.Position) * .01f, walker.Position.Z * .01f);
                var nearest = from + path * Math.Clamp(Vector3.Dot(at - from, path) / path.LengthSquared(), 0, 1);
                if (Vector3.DistanceSquared(at, nearest) > reach * reach) continue;
                var shove = Vector3.Normalize(path) + (at - nearest) * .9f;
                var body = BodyDynamics.Create(walker.Id, ~walker.Id, tick, frame.Seed, walker.Position, at.Y, walker.Heading,
                    new(shove.X, shove.Z), armed ? 4.4f : 3.2f);
                _falls[walker.Id] = (body, body);
                _swings[player.Id] = tick;
            }
        }
        _contactTick = end;
    }

    public FallenRig? Fall(int walker, float tick) => _falls.TryGetValue(walker, out var fall)
        ? new(fall.From, fall.To, 1 - (MathF.Ceiling(tick) - tick)) : null;

    public float Sweep(int player, float tick) => _swings.TryGetValue(player, out var start)
        ? MathF.Sin(Math.Clamp((tick - start + 1) / 4, 0, 1) * MathF.PI) : 0;
}
