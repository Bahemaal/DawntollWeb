using Dawntoll.Core.World;
namespace Dawntoll.Core.Simulation;

public enum ItemKind { Part, Wrench, WireBat, WallSection, Candle, Meat, Bat }
public enum InteractionKind { None, Take, Repair, Store, Retrieve, Rebuild, Wash }

public readonly record struct Interaction(InteractionKind Kind, Supply? Item = null);

public static class WorldInventory
{
    public const int MaxDirt = 15;
    public const int PartCount = 10;
    public const int RackItemCount = PartCount + 2;
    public const int FirstCandle = RackItemCount + 10;
    public const int FirstMeat = FirstCandle + 10;
    public const int ItemCount = FirstMeat + ValleyLife.AnimalCount + 6;

    private static IEnumerable<Supply> MeatSlots() => Enumerable.Range(FirstMeat, ItemCount - FirstMeat)
        .Select(id => new Supply(id, default, false, ItemKind.Meat));

    internal static WorldFrame UpgradeMeat(WorldFrame frame)
    {
        if (frame.Supplies.Length != FirstMeat) return frame;
        var items = (Supply[])[..frame.Supplies, ..MeatSlots()];
        var players = frame.Players.ToArray();
        for (var index = 0; index < players.Length; index++)
        {
            var player = players[index];
            if (player.LegacyRations == 0) continue;
            var slot = FirstMeat + ValleyLife.AnimalCount + index;
            var carry = player.Health > 0 && Held(items, player.Id) == null;
            items[slot] = items[slot] with { Quantity = player.LegacyRations, Position = player.Position,
                Carrier = carry ? player.Id : 0, Available = !carry };
            players[index] = player with { LegacyRations = 0 };
        }
        return frame with { Supplies = items, Players = players };
    }

    internal static void CollectMeat(Supply[] items, PlayerState player, WildAnimal animal)
    {
        var slot = Array.FindIndex(items, s => s.Id == FirstMeat + animal.Id);
        items[slot] = items[slot] with { Quantity = ValleyLife.MeatFor(animal.Kind), Carrier = player.Id, Position = player.Position };
    }

    internal static void SpendMeat(Supply[] items, Supply meat) =>
        items[Array.IndexOf(items, meat)] = meat with { Quantity = meat.Quantity - 1, Carrier = meat.Quantity == 1 ? 0 : meat.Carrier };

    public static IEnumerable<Supply> Candles(ValleyMap map) =>
        map.Shelters.Where(s => !s.IsRailcar).Select((s,i) =>
            new Supply(FirstCandle+i,s.Center.Offset(85,65),true,ItemKind.Candle));

    public static Supply[] Stock(ValleyMap map, IEnumerable<Supply> parts)
    {
        var depot = map.Shelters.First(s => s.Kind == ShelterKind.Depot);
        return [..parts, new(10, new(260, 730), true, ItemKind.Wrench),
            new(11, depot.Center, true, ItemKind.Bat),
            ..map.Repairs.Select(r=>new Supply(r.Id,r.Fallen,true,ItemKind.WallSection)), ..Candles(map), ..MeatSlots()];
    }

    public static Supply? Held(Supply[] items, int player) =>
        Array.Find(items, s => s.Carrier == player);

    public static bool NearUnrepairedWall(ValleyMap map, GroundPoint player, Supply[] items)
    {
        foreach (var item in items)
        {
            if (item.Kind != ItemKind.WallSection || item.FittedAt != 0) continue;
            var socket = map.Repairs[item.Id-RackItemCount].Socket;
            if (Reachable(map,player,socket,200) ||
                item.Available && item.Flight==null && Reachable(map,player,item.Position,200)) return true;
        }
        return false;
    }

    public static Interaction Nearby(ValleyMap map, PlayerState player, Supply[] items, int repaired,
        PlayerState[]? players = null, Walker[]? walkers = null, WildAnimal[]? animals = null)
    {
        var held = Held(items, player.Id);
        if (held?.Kind == ItemKind.Part && repaired < RailwayGame.RepairCost && Reachable(map, player.Position, RailwayGame.Train, 200))
            return new(InteractionKind.Repair, held);

        if (held?.Kind == ItemKind.Wrench)
        {
            var section = items.Where(s=>s.Kind==ItemKind.WallSection && s.Available && s.Flight==null &&
                    CanFit(map.Repairs[s.Id-RackItemCount], s, player, players, walkers, animals) &&
                    Reachable(map,player.Position,s.Position,200))
                .MinBy(s=>player.Position.DistanceSquared(s.Position));
            if (section != null) return new(InteractionKind.Rebuild,section);
        }
        if (held is { Dirt: > 0 } && player.Lift == 0 && map.River.BankDistance(player.Position) <= 75)
            return new(InteractionKind.Wash, held);
        if (held != null && map.AtRack(player.Position) && RackPosition(map, items, held) != null) return new(InteractionKind.Store, held);
        if (held != null) return default;
        Supply? closest = null;
        var best = int.MaxValue;
        foreach (var item in items)
        {
            var distance = player.Position.DistanceSquared(item.Position);
            if (!item.Available || item.Flight != null || item.Stowed && !map.AtRack(player.Position) || distance >= best || !Reachable(map, player.Position, item.Position, 200)) continue;
            closest = item;
            best = distance;
        }
        return closest == null ? default : new(closest.Stowed ? InteractionKind.Retrieve : InteractionKind.Take, closest);
    }

    public static bool Reachable(ValleyMap map, GroundPoint from, GroundPoint to, int reach) =>
        from.DistanceSquared(to) <= reach * reach && map.Move(from, to.X - from.X, to.Z - from.Z) == to;

    private static bool CanFit(WallRepair repair, Supply section, PlayerState player, PlayerState[]? players, Walker[]? walkers, WildAnimal[]? animals) =>
        repair.Socket.DistanceSquared(section.Position) <= 500 * 500 && !repair.Bounds.Contains(player.Position, 22) &&
        players?.Any(p => repair.Bounds.Contains(p.Position, 22)) != true &&
        walkers?.Any(w => w.Health > 0 && repair.Bounds.Contains(w.Position, 22)) != true &&
        animals?.Any(a => a.Health > 0 && repair.Bounds.Contains(a.Position, 22)) != true;

    private static GroundPoint? RackPosition(ValleyMap map, Supply[] items, Supply held)
    {
        bool Free(GroundPoint point) => !items.Any(s => s.Stowed && s.Position == point);
        if (held.Id < RackItemCount && Free(map.RackSlot(held.Id))) return map.RackSlot(held.Id);
        for (var slot = 0; slot < RackItemCount; slot++)
        {
            var point = map.RackSlot(slot);
            if (Free(point)) return point;
        }
        return null;
    }

    public static Walker? WireSource(ValleyMap map, PlayerState player, WorldFrame frame) =>
        Held(frame.Supplies, player.Id)?.Kind == ItemKind.Bat
            ? NearbyWire(map, player.Position, frame.Walkers, frame.Bodies ?? [])
            : null;

    internal static bool TryWrapBat(ValleyMap map, PlayerState player, Supply[] items, Walker[] walkers, IReadOnlyList<FallenBody> bodies)
    {
        if (Held(items, player.Id) is not { Kind: ItemKind.Bat } bat ||
            NearbyWire(map, player.Position, walkers, bodies) is not { } source) return false;

        items[Array.IndexOf(items, bat)] = bat with { Kind = ItemKind.WireBat };
        walkers[Array.IndexOf(walkers, source)] = source with { BarbedWire = false };
        return true;
    }

    private static Walker? NearbyWire(ValleyMap map, GroundPoint player, Walker[] walkers, IReadOnlyList<FallenBody> bodies)
    {
        Walker? closest = null;
        var best = int.MaxValue;
        foreach (var walker in walkers)
        {
            if (walker.Health != 0 || !walker.BarbedWire) continue;

            var position = walker.Position;
            if (bodies.FirstOrDefault(b => b.Actor == ~walker.Id) is { } body)
            {
                var chest = body.Point(Joint.Chest);
                position = new((int)MathF.Round(chest.X * 100), (int)MathF.Round(chest.Z * 100));
            }
            var distance = player.DistanceSquared(position);
            if (distance >= best || !Reachable(map, player, position, 200)) continue;
            best = distance;
            closest = walker;
        }
        return closest;
    }

    public static void Handle(ValleyMap map, PlayerState player, Supply[] items, bool dropOnly = false)
    {
        if (Held(items,player.Id) is { } held)
        {
            var yaw = player.Heading*Math.PI/180;
            var flight = new ItemFlight((int)map.WalkingHeight(player.Position)+player.Lift+108,
                (int)Math.Round(42*Math.Sin(yaw)),(int)Math.Round(42*Math.Cos(yaw)),28);
            items[Array.IndexOf(items,held)] = held with { Position=player.Position, Available=true, Carrier=0, Flight=flight };
        }
        else if (!dropOnly && Nearby(map,player,items,0).Item is { } taken)
            items[Array.IndexOf(items,taken)] = taken with { Available=false, Carrier=player.Id, Stowed=false };
    }

    public static bool ApplyHeld(ValleyMap map, PlayerState player, Supply[] items, ref int repaired, int tick=1,
        PlayerState[]? players=null, Walker[]? walkers=null, WildAnimal[]? animals=null)
    {
        var action = Nearby(map,player,items,repaired,players,walkers,animals);
        if (action is { Kind: InteractionKind.Wash, Item: {} dirty })
        {
            items[Array.IndexOf(items,dirty)] = dirty with { Dirt = 0 };
            return true;
        }
        if (action is { Kind:InteractionKind.Rebuild, Item:{} section })
        {
            var repair = map.Repairs[section.Id-RackItemCount];
            items[Array.IndexOf(items,section)] = section with { Available=false,FittedAt=tick };
            repair.Site.SetRepair(repair.Bounds,true);
            return true;
        }
        if (action.Kind is not (InteractionKind.Repair or InteractionKind.Store) || action.Item is not { } held) return false;
        var store = action.Kind == InteractionKind.Store;
        items[Array.IndexOf(items,held)] = held with { Position=store ? RackPosition(map, items, held)!.Value : player.Position, Stowed=store, Available=store, Carrier=0 };
        if (!store) repaired++;
        return true;
    }

    public static void Advance(ValleyMap map, Supply[] items)
    {
        for (var i = 0; i < items.Length; i++)
        {
            var item = items[i];
            if (item.Flight is not { } f) continue;
            var next = map.Move(item.Position,f.SpeedX,f.SpeedZ);
            var rise = f.Rise-10;
            var elevation = f.Elevation+rise;
            var site = map.Shelters.FirstOrDefault(s => s.Bounds.Contains(next));
            if (site?.Ceiling(next) is int ceiling && elevation > site.FloorHeight+ceiling-15)
            {
                elevation = site.FloorHeight+ceiling-15;
                rise = Math.Min(0,rise);
            }
            var landing = map.ItemSupportHeight(next);
            var flight = elevation <= landing ? null : new ItemFlight(elevation,next.X-item.Position.X,next.Z-item.Position.Z,rise);
            items[i] = item with { Position=next, Flight=flight };
        }
    }

    public static PlayerState Swing(ValleyMap map, PlayerState player, Supply[] items, Walker[] walkers, int tick)
        => Swing(map,player,items,walkers,tick,out _);

    public static PlayerState Swing(ValleyMap map, PlayerState player, Supply[] items, Walker[] walkers, int tick,
        out Walker? killed, WildAnimal[]? animals = null)
    {
        killed=null;
        var held = Held(items, player.Id);
        var weapon = held?.Kind;
        if (weapon is not (ItemKind.Wrench or ItemKind.Bat or ItemKind.WireBat) || tick - player.LastSwingTick < 4 && player.LastSwingTick != 0) return player;
        var (target, animal) = MeleeTarget(map, player, weapon, walkers, animals);
        if (animal != null)
        {
            var damage = weapon == ItemKind.WireBat && animal.Kind != AnimalKind.Deer ? 2 : 1;
            animals![animal.Id] = animal with { Health = Math.Max(0, animal.Health - damage), LastHitTick = tick, Hunter = player.Id };
            items[Array.IndexOf(items, held!)] = held! with { Dirt = Math.Min(MaxDirt, held.Dirt + 1) };
            return player with { LastSwingTick = tick };
        }
        if (target != null)
        {
            var angle = player.Heading * Math.PI / 180;
            var offset = new System.Numerics.Vector2(target.Position.X-player.Position.X, target.Position.Z-player.Position.Z);
            var push = (offset.LengthSquared() > 0 ? System.Numerics.Vector2.Normalize(offset) :
                new((float)Math.Sin(angle), (float)Math.Cos(angle))) * (weapon == ItemKind.WireBat ? 42 : 27);
            items[Array.IndexOf(items,held!)] = held! with { Dirt = Math.Min(MaxDirt, held.Dirt + 1) };
            var hit=target with { HitTick=tick, PushX=(int)Math.Round(push.X), PushZ=(int)Math.Round(push.Y), Health = Math.Max(0, target.Health - (weapon == ItemKind.WireBat ? 2 : 1)) };
            walkers[Array.IndexOf(walkers,target)]=hit;
            if(hit.Health==0) killed=hit;
        }
        return player with { LastSwingTick = tick };
    }

    public static (Walker? Walker, WildAnimal? Animal) MeleeTarget(ValleyMap map, PlayerState player,
        ItemKind? weapon, Walker[] walkers, WildAnimal[]? animals)
    {
        if (weapon is not (ItemKind.Wrench or ItemKind.Bat or ItemKind.WireBat)) return default;
        bool InReach(GroundPoint point) => ValleyLife.Faces(player, point) &&
            Reachable(map, player.Position, point, weapon == ItemKind.Wrench ? 170 : 230);
        var walker = walkers.Where(w => w.Health > 0 && InReach(w.Position)).MinBy(w => w.Position.DistanceSquared(player.Position));
        var animal = player.Lift <= 85 ? animals?.Where(a => a.Owner == 0 && a.Health > 0 && InReach(a.Position))
            .MinBy(a => a.Position.DistanceSquared(player.Position)) : null;
        return animal != null && (walker == null || animal.Position.DistanceSquared(player.Position) < walker.Position.DistanceSquared(player.Position))
            ? (null, animal) : (walker, null);
    }

    public static WorldFrame Migrate(WorldFrame frame)
    {
        var items = Stock(new(frame.Seed,frame.Layout), frame.Supplies);
        var carried = new Queue<Supply>(items.Where(s => s.Kind == ItemKind.Part && !s.Available).Skip(frame.Repaired));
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
