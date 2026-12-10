using Dawntoll.Core.World;

namespace Dawntoll.Core.Simulation;

internal static class AnimalBehavior
{
    private const int DogLeash = 900;
    private const int DogDetection = 620;
    private const int BearDetection = 850;

    public static void Advance(ValleyMap map, WildAnimal[] animals, PlayerState[] players, Walker[] walkers,
        int tick, Action<Walker, int, GroundPoint> hitWalker, Action<PlayerState, GroundPoint> hitPlayer)
    {
        foreach (var animal in animals)
        {
            if (animal.Health == 0) continue;
            if (animal.Owner != 0)
            {
                var owner = Array.Find(players, p => p.Id == animal.Owner && p.Health > 0);
                if (owner == null) continue;
                var walker = TargetWalker(walkers, animal.Position, DogDetection, owner.Position, DogLeash);
                var prey = animals.Where(a => a.Health > 0 && a.Owner == 0 && a.Hunter == owner.Id &&
                        tick - a.LastHitTick <= 65 && a.Position.DistanceSquared(owner.Position) <= DogLeash * DogLeash &&
                        a.Position.DistanceSquared(animal.Position) <= DogDetection * DogDetection)
                    .MinBy(a => a.Position.DistanceSquared(animal.Position));
                if (walker != null)
                    Engage(map, animals, animal, walker.Position, 80, 95, 10, tick, () => hitWalker(walker, 1, animal.Position));
                else if (prey != null)
                    Engage(map, animals, animal, prey.Position, 80, 95, 10, tick, () =>
                        animals[prey.Id] = prey with { Health = prey.Health - 1, LastHitTick = tick });
                else if (animal.Position.DistanceSquared(owner.Position) > 160 * 160)
                    animals[animal.Id] = Move(map, animal, owner.Position, 85);
                continue;
            }

            var nearest = players.Where(p => p.Health > 0 && p.Lift < 125).MinBy(p => p.Position.DistanceSquared(animal.Position));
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

            var phase = (tick / 65 + animal.Id) * 2.399963;
            var target = animal.Home.Offset(Math.Sin(phase) * 400, Math.Cos(phase) * 400);
            var speed = 5;
            if (animal.Kind != AnimalKind.Bear && nearest != null &&
                animal.Position.DistanceSquared(nearest.Position) < (animal.Kind == AnimalKind.Deer ? 185 * 185 : 115 * 115))
            {
                target = animal.Position.Offset(animal.Position.X - nearest.Position.X, animal.Position.Z - nearest.Position.Z);
                speed = animal.Kind == AnimalKind.Deer ? 63 : 46;
            }
            else if (animal.Kind == AnimalKind.Bear && animal.Position.DistanceSquared(animal.Home) > 600 * 600) speed = 36;
            var moved = Move(map, animal, target, speed);
            if (map.River.BankDistance(moved.Position) >= Math.Min(30, map.River.BankDistance(animal.Position)))
                animals[animal.Id] = moved;
        }
    }

    private static Walker? TargetWalker(Walker[] walkers, GroundPoint from, int reach, GroundPoint anchor, int leash) =>
        walkers.Where(w => w.Health > 0 && w.Position.DistanceSquared(from) <= reach * reach &&
            w.Position.DistanceSquared(anchor) <= leash * leash).MinBy(w => w.Position.DistanceSquared(from));

    private static void Engage(ValleyMap map, WildAnimal[] animals, WildAnimal animal, GroundPoint target,
        int speed, int reach, int cooldown, int tick, Action attack)
    {
        if (!WorldInventory.Reachable(map, animal.Position, target, reach))
        {
            animals[animal.Id] = Move(map, animal, target, speed);
            return;
        }
        if (animal.LastAttackTick != 0 && tick - animal.LastAttackTick < cooldown) return;
        attack();
        animals[animal.Id] = animal with { Heading = Heading(animal, target), LastAttackTick = tick };
    }

    private static WildAnimal Move(ValleyMap map, WildAnimal animal, GroundPoint target, int speed)
    {
        var dx = target.X - animal.Position.X;
        var dz = target.Z - animal.Position.Z;
        var stride = speed / Math.Max(speed, Math.Sqrt(dx * dx + dz * dz));
        var next = map.Move(animal.Position, dx * stride, dz * stride);
        return next == animal.Position ? animal : animal with { Position = next, Heading = Heading(animal, next) };
    }

    private static int Heading(WildAnimal animal, GroundPoint target) => target == animal.Position ? animal.Heading :
        ((int)Math.Round(Math.Atan2(target.X - animal.Position.X, target.Z - animal.Position.Z) * 180 / Math.PI) + 360) % 360;
}
