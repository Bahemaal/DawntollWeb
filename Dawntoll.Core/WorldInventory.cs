namespace Dawntoll.Core;

public enum ItemKind { Part, Wrench, WireBat }
public enum InteractionKind { None, Take, Swap, Repair, Store, Retrieve }

public readonly record struct Interaction(InteractionKind Kind, Supply? Item = null);

public static class WorldInventory
{
    public const int PartCount = 10;
    public const int ItemCount = PartCount + 2;

    public static Supply[] Stock(ValleyMap map, IEnumerable<Supply> parts)
    {
        var depot = map.Shelters.First(s => s.Kind == ShelterKind.Depot);
        return [..parts, new(10, new(260, 730), true, ItemKind.Wrench),
            new(11, depot.Center, true, ItemKind.WireBat)];
    }

    public static Supply? Held(Supply[] items, int player) =>
        Array.Find(items, s => s.Carrier == player);

    public static Interaction Nearby(ValleyMap map, PlayerState player, Supply[] items, int repaired)
    {
        var held = Held(items, player.Id);
        if (held?.Kind == ItemKind.Part && repaired < RailwayGame.RepairCost && Reachable(map, player.Position, RailwayGame.Train, 200))
            return new(InteractionKind.Repair, held);

        if (held != null && map.AtRack(player.Position)) return new(InteractionKind.Store, held);
        Supply? closest = null;
        var best = int.MaxValue;
        foreach (var item in items)
        {
            var distance = player.Position.DistanceSquared(item.Position);
            if (!item.Available || item.Stowed && !map.AtRack(player.Position) || distance >= best || !Reachable(map, player.Position, item.Position, 200)) continue;
            closest = item;
            best = distance;
        }
        return closest == null ? default : new(closest.Stowed ? InteractionKind.Retrieve : held == null ? InteractionKind.Take : InteractionKind.Swap, closest);
    }

    public static bool Reachable(ValleyMap map, GroundPoint from, GroundPoint to, int reach) =>
        from.DistanceSquared(to) <= reach * reach && map.Move(from, to.X - from.X, to.Z - from.Z) == to;

    public static void Act(ValleyMap map, PlayerState player, Supply[] items, ref int repaired, bool drop)
    {
        var held = Held(items, player.Id);
        var action = drop ? default : Nearby(map, player, items, repaired);
        if (held != null && (drop || action.Kind != InteractionKind.None))
        {
            var deposit = action.Kind == InteractionKind.Repair;
            var stow = action.Kind == InteractionKind.Store;
            var index = Array.IndexOf(items, held);
            items[index] = held with { Carrier = 0, Available = !deposit, Stowed = stow, Position = stow ? map.RackSlot(held.Id) : action.Item?.Position ?? player.Position };
            if (deposit) repaired++;
        }
        if (action.Kind is InteractionKind.Take or InteractionKind.Swap or InteractionKind.Retrieve && action.Item is { } taken)
            items[Array.IndexOf(items, taken)] = taken with { Available = false, Carrier = player.Id, Stowed = false };
    }

    public static PlayerState Swing(ValleyMap map, PlayerState player, Supply[] items, Walker[] walkers, int tick)
    {
        var weapon = Held(items, player.Id)?.Kind;
        if (weapon is not (ItemKind.Wrench or ItemKind.WireBat) || tick - player.LastSwingTick < 4 && player.LastSwingTick != 0) return player;
        var angle = player.Heading * Math.PI / 180;
        var target = walkers.Where(w => w.Health > 0 &&
            Reachable(map, player.Position, w.Position, weapon == ItemKind.WireBat ? 230 : 170) &&
            (w.Position.X - player.Position.X) * Math.Sin(angle) + (w.Position.Z - player.Position.Z) * Math.Cos(angle) >= 0)
            .MinBy(w => w.Position.DistanceSquared(player.Position));
        if (target != null)
            walkers[Array.IndexOf(walkers, target)] = target with { Health = Math.Max(0, target.Health - (weapon == ItemKind.WireBat ? 2 : 1)) };
        return player with { LastSwingTick = tick };
    }

    public static WorldFrame Migrate(WorldFrame frame)
    {
        var items = Stock(new(frame.Seed), frame.Supplies);
        var carried = new Queue<Supply>(items.Where(s => !s.Available).Skip(frame.Repaired));
        var players = frame.Players.ToArray();
        for (var i = 0; i < players.Length; i++)
        {
            var player = players[i];
            for (var n = 0; n < player.LegacyCargo && carried.TryDequeue(out var part); n++)
                items[Array.IndexOf(items, part)] = part with { Carrier = n == 0 ? player.Id : 0, Available = n != 0, Position = player.Position };
            players[i] = player with { LegacyCargo = 0 };
        }
        return frame with { Supplies = items, Players = players };
    }
}
