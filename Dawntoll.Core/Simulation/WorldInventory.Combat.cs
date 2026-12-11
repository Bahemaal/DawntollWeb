using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.World.Defense;
using Dawntoll.Core.Simulation.Defense;
using Dawntoll.Core.World;
using System.Numerics;
namespace Dawntoll.Core.Simulation;

public static partial class WorldInventory
{
    private static Walker? AimAtWalker(ValleyMap map, PlayerState player, ItemKind weapon, Walker[] walkers)
    {
        const int reach = RailwayGame.PlayerReach;
        var bestAim = Math.Sqrt(.5);
        var bestDistance = int.MaxValue;
        Walker? best = null;
        foreach (var walker in walkers)
        {
            if (walker.Health == 0 || (walker.Roof != null) != (player.Roof != null) ||
                walker.Roof != null && Math.Abs(walker.Lift - player.Lift) > 95) continue;
            var distance = player.Position.DistanceSquared(walker.Position);
            if (distance > reach * reach) continue;
            var aim = Aim(player.Position, player.Heading, walker.Position);
            if (aim < bestAim || aim == bestAim &&
                (distance > bestDistance || distance == bestDistance && best != null && walker.Id >= best.Id)) continue;
            if (!Reachable(map, player.Position, walker.Position, reach)) continue;
            best = walker;
            bestAim = aim;
            bestDistance = distance;
        }
        return best;
    }

    internal static PlayerState Hit(ValleyMap map, PlayerState player, Supply weapon, Supply[] items, Walker[] walkers,
        int tick, out Walker? killed, WildAnimal[]? animals)
    {
        killed = null;
        var (target, animal) = MeleeTarget(map, player, weapon.Kind, walkers, animals);
        if (animal != null)
        {
            var damage = weapon.Kind == ItemKind.WireBat && animal.Kind != AnimalKind.Deer ? 2 : 1;
            animals![animal.Id] = animal with { Health = Math.Max(0, animal.Health - damage), LastHitTick = tick };
            items[Array.IndexOf(items, weapon)] = weapon with { Dirt = Math.Min(MaxDirt, weapon.Dirt + 1) };
            return player with { Quarry = animal.Health > damage ? new(animal.Id, false) : null };
        }
        if (target == null) return player;

        var angle = player.Heading * Math.PI / 180;
        var offset = new Vector2(target.Position.X - player.Position.X, target.Position.Z - player.Position.Z);
        var direction = offset.LengthSquared() > 0 ? Vector2.Normalize(offset) : new((float)Math.Sin(angle), (float)Math.Cos(angle));
        var wired = weapon.Kind == ItemKind.WireBat;
        var push = direction * (wired ? 42 : 27);
        items[Array.IndexOf(items, weapon)] = weapon with { Dirt = Math.Min(MaxDirt, weapon.Dirt + 1) };
        var hit = target with
        {
            HitTick = tick,
            PushX = (int)Math.Round(push.X),
            PushZ = (int)Math.Round(push.Y),
            Health = Math.Max(0, target.Health - (wired ? 2 : 1)),
            Attack = null
        };
        walkers[Array.IndexOf(walkers, target)] = hit;
        if (hit.Health == 0) killed = hit;
        return player with { Quarry = hit.Health > 0 ? new(target.Id, true) : null };
    }

    public static (Walker? Walker, WildAnimal? Animal) MeleeTarget(ValleyMap map, PlayerState player,
        ItemKind? weapon, Walker[] walkers, WildAnimal[]? animals)
    {
        if (weapon is not (ItemKind.Wrench or ItemKind.Bat or ItemKind.WireBat)) return default;
        bool InReach(GroundPoint point) => ValleyLife.Faces(player, point) &&
            Reachable(map, player.Position, point, RailwayGame.PlayerReach);
        var walker = AimAtWalker(map, player, weapon.Value, walkers);
        var animal = player.Lift <= 85 ? animals?.Where(a => a.Owner == 0 && a.Health > 0 && InReach(a.Position))
            .MinBy(a => a.Position.DistanceSquared(player.Position)) : null;
        return animal != null && (walker == null || animal.Position.DistanceSquared(player.Position) < walker.Position.DistanceSquared(player.Position))
            ? (null, animal) : (walker, null);
    }

    internal static double Aim(GroundPoint from, int heading, GroundPoint to)
    {
        var length = Math.Sqrt(from.DistanceSquared(to));
        if (length == 0) return 1;
        var angle = heading * Math.PI / 180;
        return ((to.X - from.X) * Math.Sin(angle) + (to.Z - from.Z) * Math.Cos(angle)) / length;
    }
}
