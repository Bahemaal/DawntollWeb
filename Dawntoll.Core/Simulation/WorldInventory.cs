using Dawntoll.Core.World.Defense;
using Dawntoll.Core.Simulation.Defense;
using Dawntoll.Core.World;
using System.Numerics;
namespace Dawntoll.Core.Simulation;

public enum ItemKind { Part, Wrench, WireBat, WallSection, Candle, Meat, Bat, Hammer, Axe, Board, ScrapMetal, Dressing }
public enum InteractionKind { None, Take, Repair, Store, Retrieve, Rebuild, Wash, Attack, StageBoard, FastenBoard, StageMetal, Reinforce, HarvestBoards, SalvageMetal, Dress }

public readonly record struct Interaction(InteractionKind Kind, Supply? Item = null, int Target = -1);

public static class WorldInventory
{
    public const int MaxDirt = 15;
    public const int PartCount = 10;
    public const int RackItemCount = PartCount + 2;
    public const int FirstCandle = RackItemCount + 10;
    public const int FirstMeat = FirstCandle + 10;
    public const int ItemCount = FirstMeat + ValleyLife.AnimalCount;
    public const int HammerId = ItemCount;
    public const int AxeId = HammerId + 1;
    public const int FirstBoard = AxeId + 1;
    internal const int FirstHarvestBoard = FirstBoard + DefenseLayout.LooseBoardCount;
    internal const int FirstScrapMetal = FirstHarvestBoard + DefenseLayout.LogCount * 2;

    public const int FirstScrap = FirstScrapMetal + DefenseLayout.MachineCount;
    public const int FirstDressing = FirstScrap + 3;
    public const int DressingCount = 5;
    internal const int ScrapNoiseTicks = 60;
    internal const int ScrapNoiseRadius = 1600;

    public static int ExpectedItemCount(int layout) => layout >= ValleyMap.DefenseLayoutVersion ? FirstDressing + DressingCount : ItemCount;

    public static ItemKind? NewItemKind(int id) => id switch
    {
        HammerId => ItemKind.Hammer,
        AxeId => ItemKind.Axe,
        >= FirstBoard and < FirstScrapMetal => ItemKind.Board,
        >= FirstScrapMetal and < FirstScrap + 3 => ItemKind.ScrapMetal,
        >= FirstDressing and < FirstDressing + DressingCount => ItemKind.Dressing,
        _ => null
    };

    private static IEnumerable<Supply> MeatSlots() => Enumerable.Range(FirstMeat, ValleyLife.AnimalCount)
        .Select(id => new Supply(id, default, false, ItemKind.Meat));

    internal static IEnumerable<Supply> ScrapStock(ValleyMap map)
    {
        var depot = map.Shelters.First(s => s.Kind == ShelterKind.Depot);
        GroundPoint[] spots = [depot.Center.Offset(-110, 45), depot.Center.Offset(110, 45), new(420, 825)];
        return spots.Select((spot, index) => new Supply(FirstScrap + index, map.ClearTrunk(spot), true, ItemKind.ScrapMetal));
    }

    internal static IEnumerable<Supply> Dressings(ValleyMap map) =>
        map.Shelters.Where(s => !s.IsRailcar).Where((_, index) => index % 2 == 0)
            .Select((s, index) => new Supply(FirstDressing + index, s.Center.Offset(-80, -55), true, ItemKind.Dressing));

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
            ..map.Repairs.Select(r=>new Supply(r.Id,r.Fallen,map.Defense == null,ItemKind.WallSection)), ..Candles(map), ..MeatSlots(), ..BuildingStock(map.Defense), ..map.Defense != null ? ScrapStock(map).Concat(Dressings(map)) : []];
    }

    private static IEnumerable<Supply> BuildingStock(DefenseLayout? layout)
    {
        if (layout == null) yield break;
        yield return new(HammerId, layout.Hammer, true, ItemKind.Hammer);
        yield return new(AxeId, layout.Axe, true, ItemKind.Axe);
        for (var id = FirstBoard; id < FirstScrapMetal + DefenseLayout.MachineCount; id++)
        {
            var looseBoard = id < FirstHarvestBoard;
            yield return new(id, looseBoard ? layout.LooseBoards[id - FirstBoard] : default, looseBoard, NewItemKind(id)!.Value);
        }
    }

    public static Supply? Held(Supply[] items, int player) =>
        Array.Find(items, s => s.Carrier == player);

    public static bool NearUnrepairedWall(ValleyMap map, GroundPoint player, Supply[] items)
    {
        if (map.Defense != null) return false;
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
        PlayerState[]? players = null, Walker[]? walkers = null, WildAnimal[]? animals = null, DefenseState? defense = null, int requiredParts = RailwayGame.RepairCost)
    {
        var held = Held(items, player.Id);
        if (held != null && IsMeleeWeapon(held.Kind) && walkers != null && MeleeTarget(map, player, held.Kind, walkers, animals).Walker != null)
            return new(InteractionKind.Attack, held);

        if (held?.Kind == ItemKind.Part && repaired < requiredParts && map.AtLocomotive(player.Position))
            return new(InteractionKind.Repair, held);

        var building = DefenseRules.Nearby(map, defense, player, held, players, walkers, animals);
        if (building.Kind != InteractionKind.None) return building;

        if (map.Defense == null && held?.Kind == ItemKind.Wrench)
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
        if (held?.Kind == ItemKind.Dressing && player.Health is > 0 and < 3 && player.DressingReadyTick == 0)
            return new(InteractionKind.Dress, held);
        if (held != null) return default;
        Supply? closest = null;
        var best = int.MaxValue;
        foreach (var item in items)
        {
            var distance = player.Position.DistanceSquared(item.Position);
            if (!item.Available || item.Flight != null || item.RoofSurface != 0 || item.Stowed && !map.AtRack(player.Position) || distance >= best || !Reachable(map, player.Position, item.Position, 200)) continue;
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
            ? NearbyWire(map, player.Position, frame.Walkers, frame.Bodies ?? [])?.Walker
            : null;

    internal static bool TryWrapBat(ValleyMap map, PlayerState player, Supply[] items, Walker[] walkers, List<FallenBody> bodies)
    {
        if (Held(items, player.Id) is not { Kind: ItemKind.Bat } bat ||
            NearbyWire(map, player.Position, walkers, bodies) is not { } source) return false;

        items[Array.IndexOf(items, bat)] = bat with { Kind = ItemKind.WireBat };
        if (source.Body is { } body) bodies[body.Id] = body with { Wire = false };
        if (source.Walker.Health == 0 && (source.Body == null || bodies.Last(b => b.Actor == ~source.Walker.Id).Id == source.Body.Id))
            walkers[Array.IndexOf(walkers, source.Walker)] = source.Walker with { BarbedWire = false };
        return true;
    }

    private static (Walker Walker,FallenBody? Body)? NearbyWire(ValleyMap map, GroundPoint player, Walker[] walkers, IReadOnlyList<FallenBody> bodies)
    {
        (Walker Walker,FallenBody? Body)? closest = null;
        var best = int.MaxValue;
        void Consider(Walker walker,FallenBody? body,GroundPoint position)
        {
            var distance = player.DistanceSquared(position);
            if (distance >= best || !Reachable(map, player, position, 200)) return;
            best = distance;
            closest = (walker,body);
        }
        foreach (var body in bodies)
        {
            if (body.Actor >= 0 || body.Wire == false) continue;
            var walker=Array.Find(walkers,w=>w.Id==~body.Actor);
            if (walker==null || body.Wire==null && (!walker.BarbedWire || walker.Health!=0)) continue;
            var chest=body.Point(Joint.Chest);
            Consider(walker,body,new((int)MathF.Round(chest.X*100),(int)MathF.Round(chest.Z*100)));
        }
        foreach (var walker in walkers)
            if (walker.Health==0 && walker.BarbedWire && !bodies.Any(b=>b.Actor==~walker.Id))
                Consider(walker,null,walker.Position);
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
            items[Array.IndexOf(items,taken)] = taken with { Available=false, Carrier=player.Id, Stowed=false, NoiseTick=0 };
    }

    public static bool ApplyHeld(ValleyMap map, PlayerState player, Supply[] items, ref int repaired, int tick=1,
        PlayerState[]? players=null, Walker[]? walkers=null, WildAnimal[]? animals=null)
    {
        DefenseState? defense = null;
        return ApplyHeld(map, player, items, ref repaired, tick, players, walkers, animals, ref defense);
    }

    public static bool ApplyHeld(ValleyMap map, PlayerState player, Supply[] items, ref int repaired, int tick,
        PlayerState[]? players, Walker[]? walkers, WildAnimal[]? animals, ref DefenseState? defense, int requiredParts = RailwayGame.RepairCost)
    {
        var action = Nearby(map,player,items,repaired,players,walkers,animals,defense,requiredParts);
        if (DefenseRules.Apply(map, player, items, action, ref defense, tick)) return true;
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

    public static void Advance(ValleyMap map, Supply[] items, int tick = 0)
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
            items[i] = item with { Position=next, Flight=flight,
                NoiseTick=flight == null && item.Kind == ItemKind.ScrapMetal ? tick : 0 };
        }
    }

    public static PlayerState Swing(ValleyMap map, PlayerState player, Supply[] items, Walker[] walkers, int tick)
        => Swing(map,player,items,walkers,tick,out _);

    public static PlayerState Swing(ValleyMap map, PlayerState player, Supply[] items, Walker[] walkers, int tick,
        out Walker? killed, WildAnimal[]? animals = null)
    {
        killed = null;
        if (!SwingReady(player, tick) || Held(items, player.Id) is not { } weapon || !IsMeleeWeapon(weapon.Kind)) return player;
        return Hit(map, player, weapon, items, walkers, tick, out killed, animals) with { LastSwingTick = tick };
    }

    internal static bool IsMeleeWeapon(ItemKind kind) => kind is ItemKind.Wrench or ItemKind.Bat or ItemKind.WireBat;

    internal static bool SwingReady(PlayerState player, int tick) =>
        player.LastSwingTick == 0 || tick - player.LastSwingTick >= RailwayGame.SwingDurationTicks;

    internal static double Aim(GroundPoint from, int heading, GroundPoint to)
    {
        var length = Math.Sqrt(from.DistanceSquared(to));
        if (length == 0) return 1;
        var angle = heading * Math.PI / 180;
        return ((to.X - from.X) * Math.Sin(angle) + (to.Z - from.Z) * Math.Cos(angle)) / length;
    }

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
            HitTick = tick, PushX = (int)Math.Round(push.X), PushZ = (int)Math.Round(push.Y),
            Health = Math.Max(0, target.Health - (wired ? 2 : 1)), Attack = null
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
}
