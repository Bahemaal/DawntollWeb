using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.World;

namespace Dawntoll.Core.Simulation.Voyages;

internal static class VoyagePopulation
{
    public static bool Replenish(ValleyMap map, WorldFrame frame)
    {
        var changed = false;
        for (var index = 0; index < frame.Walkers.Length; index++)
        {
            var fallen = frame.Walkers[index];
            if (fallen.Health > 0) continue;
            var random = new Random(Voyage.RouteSeed(frame.Seed ^ frame.Tick, fallen.Id + 1));
            for (var attempt = 0; attempt < 96; attempt++)
            {
                var location = new GroundPoint(random.Next(-10000, 10000), random.Next(-10000, 10000));
                if (!map.OpenGround(location, 80) || !map.CanStand(location) || map.River.BankDistance(location) < 70 ||
                    frame.Players.Any(p => p.Position.DistanceSquared(location) < 1800 * 1800)) continue;
                frame.Walkers[index] = new(fallen.Id, location, 2 + fallen.Id % 2, random.Next(360), BarbedWire: random.Next(10) == 0);
                changed = true;
                break;
            }
        }
        return changed;
    }
}
