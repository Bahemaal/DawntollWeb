using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.World;

namespace Dawntoll.Core.Simulation;

internal static partial class AnimalBehavior
{
    private const int DogLeash = 3600;
    internal const int RecoveryInterval = 25;
    private const int BearDetection = 850;

    public static void Advance(ValleyMap map, WildAnimal[] animals, PlayerState[] players, Walker[] walkers,
        int tick, Action<Walker, int, GroundPoint> hitWalker, Action<PlayerState, GroundPoint> hitPlayer)
    {
        foreach (var animal in animals)
        {
            if (animal.Health == 0) { animals[animal.Id] = animal with { Watering = null }; continue; }
            if (animal.Owner != 0)
            {
                if (animal.Health < ValleyLife.DogHealth)
                {
                    animals[animal.Id] = Recover(map, animal with { Watering = null }, walkers);
                    continue;
                }
                var owner = Array.Find(players, p => p.Id == animal.Owner && p.Health > 0);
                if (owner == null) { animals[animal.Id] = animal with { Watering = null, Speed = 0 }; continue; }
                var quarry = owner.Quarry;
                var walker = quarry is { IsWalker: true } ? Array.Find(walkers, w => w.Id == quarry.Id && w.Health > 0 && w.Roof == null) : null;
                var prey = quarry is { IsWalker: false } ? Array.Find(animals, a => a.Id == quarry.Id && a.Health > 0 && a.Owner == 0) : null;
                var destination = walker?.Position ?? prey?.Position;
                if (destination is { } target && target.DistanceSquared(owner.Position) <= DogLeash * DogLeash &&
                    animal.Position.DistanceSquared(owner.Position) <= DogLeash * DogLeash)
                    Engage(map, animals, animal, target, 80, 95, 10, tick, () =>
                    {
                        if (walker != null) hitWalker(walker, 1, animal.Position);
                        else if (prey != null) animals[prey.Id] = prey with { Health = prey.Health - 1, LastHitTick = tick };
                    });
                else
                    animals[animal.Id] = Wander(map, animal, owner.Position, tick, companion: true);
                continue;
            }

            var nearest = players.Where(p => p.Health > 0 && p.Lift < 125 && p.Roof == null).MinBy(p => p.Position.DistanceSquared(animal.Position));
            if (animal.Kind == AnimalKind.Bear)
            {
                var walker = TargetWalker(walkers, animal.Position, BearDetection, animal.Home, 1800);
                var playerDistance = nearest?.Position.DistanceSquared(animal.Position) ?? int.MaxValue;
                if (animal.Position.DistanceSquared(animal.Home) <= 1800 * 1800)
                {
                    if (walker != null && walker.Position.DistanceSquared(animal.Position) < playerDistance)
                    {
                        Engage(map, animals, animal, walker.Position, 48, 120, 14, tick, () => hitWalker(walker, 2, animal.Position));
                        continue;
                    }
                    if (nearest != null && playerDistance <= BearDetection * BearDetection)
                    {
                        Engage(map, animals, animal, nearest.Position, 48, 120, 14, tick, () => hitPlayer(nearest, animal.Position));
                        continue;
                    }
                }
            }

            var alert = animal.AlertUntil;
            var shy = animal.Kind == AnimalKind.Deer ? 850 : animal.Kind == AnimalKind.Hare ? 520 : 115;
            if (animal.Kind != AnimalKind.Bear && nearest != null && nearest.Position.DistanceSquared(animal.Position) < shy * shy)
                alert = tick + 18;
            if (alert > tick && nearest != null)
            {
                var dx = animal.Position.X - nearest.Position.X;
                var dz = animal.Position.Z - nearest.Position.Z;
                var angle = dx == 0 && dz == 0 ? animal.Heading * Math.PI / 180 : Math.Atan2(dx, dz);
                var escape = animal.Position.Offset(800 * Math.Sin(angle), 800 * Math.Cos(angle));
                animals[animal.Id] = Move(map, animal with { AlertUntil = alert, Watering = null }, escape, animal.Kind == AnimalKind.Deer ? 68 : 46);
            }
            else
                animals[animal.Id] = Wander(map, animal, animal.Home, tick, companion: false);
        }
    }

    private static WildAnimal Recover(ValleyMap map, WildAnimal dog, Walker[] walkers)
    {
        const int clearance = 1200;
        double x = 0, z = 0;
        Walker? closest = null;
        var shortest = clearance * clearance;
        foreach (var walker in walkers)
        {
            if (walker.Health == 0 || walker.Roof != null) continue;
            var distance = dog.Position.DistanceSquared(walker.Position);
            if (distance >= clearance * clearance) continue;
            if (distance < shortest)
            {
                shortest = distance;
                closest = walker;
            }
            var weight = 1.0 / Math.Max(1, distance);
            x += (dog.Position.X - walker.Position.X) * weight;
            z += (dog.Position.Z - walker.Position.Z) * weight;
        }
        if (closest != null)
        {
            if (x * x + z * z < 1e-8)
            {
                x = dog.Position.X - closest.Position.X;
                z = dog.Position.Z - closest.Position.Z;
            }
            var angle = x == 0 && z == 0 ? dog.Heading * Math.PI / 180 : Math.Atan2(x, z);
            var escape = dog.Position.Offset(clearance * Math.Sin(angle), clearance * Math.Cos(angle));
            return Move(map, dog with { SafeTicks = 0 }, escape, 85);
        }
        var rest = Move(map, dog, dog.Position, 0);
        var elapsed = dog.SafeTicks + 1;
        return elapsed >= RecoveryInterval
            ? rest with { Health = dog.Health + 1, SafeTicks = 0 }
            : rest with { SafeTicks = elapsed };
    }

    private static Walker? TargetWalker(Walker[] walkers, GroundPoint from, int reach, GroundPoint anchor, int leash) =>
        walkers.Where(w => w.Health > 0 && w.Roof == null && w.Position.DistanceSquared(from) <= reach * reach &&
            w.Position.DistanceSquared(anchor) <= leash * leash).MinBy(w => w.Position.DistanceSquared(from));

    private static void Engage(ValleyMap map, WildAnimal[] animals, WildAnimal animal, GroundPoint target,
        int speed, int reach, int cooldown, int tick, Action attack)
    {
        animal = animal with { Watering = null };
        if (!WorldInventory.Reachable(map, animal.Position, target, reach))
        {
            animals[animal.Id] = Move(map, animal, target, speed);
            return;
        }
        var facing = Turn(animal.Heading, Heading(animal, target), 24);
        animals[animal.Id] = animal with { Heading = facing, Speed = 0 };
        if (animal.LastAttackTick != 0 && tick - animal.LastAttackTick < cooldown) return;
        attack();
        animals[animal.Id] = animals[animal.Id] with { LastAttackTick = tick };
    }

    private static WildAnimal Wander(ValleyMap map, WildAnimal animal, GroundPoint anchor, int tick, bool companion)
    {
        if (Watering(map, animal, anchor, tick, companion) is { } drinking) return drinking;
        animal = animal with { Watering = null };

        var clock = tick + animal.Id * 47;
        var period = companion ? 115 : 170;
        var excursion = clock / period;
        var phase = excursion * 2.39996 + animal.Id * 1.734 + animal.Home.Z * .004;
        var radius = companion ? 1100 + 850 * Math.Sin(phase * 1.7) : 480 + 260 * Math.Sin(phase * 1.3);
        var target = anchor.Offset(Math.Sin(phase) * radius, Math.Cos(phase) * radius);
        var beyond = companion && animal.Position.DistanceSquared(anchor) > 2400 * 2400;
        var resting = clock % period >= period - 28 && !beyond;
        var speed = resting ? 0 : beyond ? 76 : companion ? 37 : animal.Kind == AnimalKind.Bear ? 11 : 17;
        return Move(map, animal, target, speed);
    }

    private static int Turn(int heading, int goal, int limit) =>
        (heading + Math.Clamp((goal - heading + 540) % 360 - 180, -limit, limit) + 360) % 360;

    private static WildAnimal Move(ValleyMap map, WildAnimal animal, GroundPoint target, int speed)
    {
        var distance = Math.Sqrt(target.DistanceSquared(animal.Position));
        var desired = Math.Min(speed, (int)(distance * .4));
        var stride = animal.Speed + Math.Clamp(desired - animal.Speed, -10, 7);
        if (stride <= 0) return animal.Speed == 0 ? animal : animal with { Speed = 0 };
        var heading = Turn(animal.Heading, Heading(animal, target), 20);
        var side = animal.Id % 2 == 0 ? 1 : -1;
        var bank = Math.Min(30, map.River.BankDistance(animal.Position));
        ReadOnlySpan<int> detours = [0, 28, -28, 62, -62, 95, -95];
        foreach (var detour in detours)
        {
            var bearing = (heading + detour * side + 360) % 360;
            var angle = bearing * Math.PI / 180;
            var dx = Math.Sin(angle);
            var dz = Math.Cos(angle);
            var look = Math.Max(55, stride * 2);
            var probe = animal.Position.Offset(dx * look, dz * look);
            if (map.Move(animal.Position, dx * look, dz * look) != probe || map.River.BankDistance(probe) < bank) continue;
            var nextHeading = Turn(animal.Heading, bearing, 24);
            var step = nextHeading == bearing ? stride : Math.Min(stride, 8);
            var direction = nextHeading * Math.PI / 180;
            var next = map.Move(animal.Position, Math.Sin(direction) * step, Math.Cos(direction) * step);
            if (map.River.BankDistance(next) < bank) next = animal.Position;
            return animal with { Position = next, Heading = nextHeading, Speed = next == animal.Position ? 0 : step };
        }
        return animal with { Heading = (animal.Heading + 18 * side + 360) % 360, Speed = 0 };
    }

    private static int Heading(WildAnimal animal, GroundPoint target) => target == animal.Position ? animal.Heading :
        ((int)Math.Round(Math.Atan2(target.X - animal.Position.X, target.Z - animal.Position.Z) * 180 / Math.PI) + 360) % 360;
}
