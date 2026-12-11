using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.World;

namespace Dawntoll.Core.Simulation;

public sealed record WateringStop(GroundPoint Shore, int Expires, int DrinkingSince = 0);

internal static partial class AnimalBehavior
{
    private const int WateringPeriod = 600;
    private const int DrinkingTicks = 55;

    private static WildAnimal? Watering(ValleyMap map, WildAnimal animal, GroundPoint anchor, int tick, bool companion)
    {
        if (animal.LastHitTick > 0 && tick - animal.LastHitTick < 60 ||
            companion && animal.Position.DistanceSquared(anchor) > 2200 * 2200) return null;

        var stop = animal.Watering;
        if (stop == null)
        {
            var clock = tick + animal.Id * 37;
            if (clock % WateringPeriod != 0) return null;
            var chance = unchecked((uint)(animal.Home.X * 7919 ^ animal.Home.Z * 104729 ^
                animal.Id * 3571 ^ clock / WateringPeriod * 15485863));
            chance = (chance ^ (chance >> 16)) * 2246822519u;
            if (chance % 100 >= 35 || Shore(map, animal, anchor, companion) is not { } shore) return null;
            stop = new(shore, tick + 420);
        }

        if (tick >= stop.Expires || stop.DrinkingSince > 0 && tick - stop.DrinkingSince >= DrinkingTicks) return null;
        if (stop.DrinkingSince > 0)
            return animal with { Watering = stop, Speed = 0 };

        var approaching = animal with { Watering = stop };
        if (animal.Position.DistanceSquared(stop.Shore) > 28 * 28)
            return Move(map, approaching, stop.Shore, companion ? 32 : 22);

        var water = new GroundPoint((int)map.River.Center(stop.Shore.Z), stop.Shore.Z);
        var goal = Heading(animal, water);
        var heading = Turn(animal.Heading, goal, 12);
        var stopped = animal.Speed <= 5 && Math.Abs((goal - heading + 540) % 360 - 180) <= 12;
        return approaching with
        {
            Heading = heading,
            Speed = Math.Max(0, animal.Speed - 8),
            Watering = stopped ? stop with { DrinkingSince = tick } : stop
        };
    }

    private static GroundPoint? Shore(ValleyMap map, WildAnimal animal, GroundPoint anchor, bool companion)
    {
        GroundPoint? nearest = null;
        var distance = 4200 * 4200;
        for (var offset = -700; offset <= 700; offset += 140)
        {
            var z = Math.Clamp(animal.Position.Z + offset, -ValleyMap.Limit + 100, ValleyMap.Limit - 100);
            var center = map.River.Center(z);
            var side = animal.Position.X < center ? -1 : 1;
            var point = new GroundPoint((int)Math.Round(center + side * (map.River.Width(z) + 60)), z);
            var candidate = animal.Position.DistanceSquared(point);
            if (candidate >= distance || !map.CanStand(point, 45) ||
                map.Shelters.Any(site => site.Bounds.Contains(point, 100)) ||
                companion && point.DistanceSquared(anchor) > 2200 * 2200) continue;
            nearest = point;
            distance = candidate;
        }
        return nearest;
    }
}
