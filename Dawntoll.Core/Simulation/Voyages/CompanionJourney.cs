using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.Multiplayer;
using Dawntoll.Core.World;

namespace Dawntoll.Core.Simulation.Voyages;

public static class CompanionJourney
{
    public static string Label(WildAnimal animal) =>
        $"{animal.Name ?? "Собака"} {Callsign.Get(animal.Owner).Genitive}";

    public static ValleyLife Cast(ValleyLife source, ValleyLife destination)
    {
        var animals = destination.Animals.ToArray();
        foreach (var dog in source.Animals.Where(animal => animal.Owner != 0 && animal.Health > 0))
            animals[dog.Id] = dog;
        return destination with { Animals = animals };
    }

    public static ValleyLife Arrive(ValleyMap map, ValleyLife source, ValleyLife destination)
    {
        var life = Cast(source, destination);
        var occupied = new List<GroundPoint>();
        foreach (var dog in life.Animals.Where(animal => animal.Owner != 0 && animal.Health > 0))
        {
            var home = Landing(map, dog.Id, occupied);
            occupied.Add(home);
            life.Animals[dog.Id] = dog with
            {
                Home = home,
                Position = home,
                Speed = 0,
                Heading = 180,
                LastAttackTick = 0,
                LastHitTick = 0,
                AlertUntil = 0,
                SafeTicks = 0,
                Watering = null
            };
        }
        return life;
    }

    private static GroundPoint Landing(ValleyMap map, int id, List<GroundPoint> occupied)
    {
        for (var radius = 350; radius <= 3000; radius += 150)
        {
            for (var step = 0; step < 24; step++)
            {
                var angle = (step + id) * Math.Tau / 24;
                var point = RailwayGame.Train.Offset(Math.Sin(angle) * radius, Math.Cos(angle) * radius);
                if (map.OpenGround(point, 70) && map.CanStand(point, 45) &&
                    occupied.All(other => other.DistanceSquared(point) >= 100 * 100)) return point;
            }
        }
        return map.ClearTrunk(new(350 + id * 60, 940));
    }
}
