using Dawntoll.Core.World.Defense;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Dawntoll.Core.World;

namespace Dawntoll.Core.Simulation.Defense;

public enum RoofTravel { Up, Deck, Down, ToAwning, Awning, ToGround }
public enum RoofAction { None, Climb, Descend, DropToAwning, DropToGround, StageScrap, Repair, Mount, Dismount, Fire, DropItem, TakeItem }

public sealed record RoofRoute(int Site, RoofTravel Travel);

public sealed record RoofCannon(int Site, int Material = 0, bool Repaired = false, int Shots = 0,
    int OperatorId = 0, int Heading = RoofSite.Facing, int Pitch = -20, int LastShot = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] GroundPoint Impact = default);

public static class RoofDefense
{
    public const int RepairCost = 3;
    public const int ShotCount = 3;
    public const int FireInterval = 7;
    public const int BlastRadius = 175;
    private const int MountReach = 140;
    private const int LadderReach = 100;
    private const int PlayerClimb = 36;
    private const int WalkerClimb = 15;
    private static readonly ConditionalWeakTable<ValleyMap, RoofSite[]> Structures = new();

    public static RoofSite[] Sites(ValleyMap map) => Structures.GetValue(map, valley =>
        valley.Defense?.Sites.Take(2).Select(site => new RoofSite(site.Id, site.Shelter)).ToArray() ?? []);

    public static RoofCannon[] Spawn(ValleyMap map) => Sites(map).Select(site => new RoofCannon(site.Id)).ToArray();

    public static RoofAction Nearby(ValleyMap map, PlayerState player, Supply[] supplies, RoofCannon[]? cannons)
    {
        if (player.Health == 0 || cannons == null || cannons.Length == 0) return RoofAction.None;
        if (player.Roof == null)
            return player.Lift == 0 && Sites(map).Any(site => AtLadder(map, site, player.Position))
                ? RoofAction.Climb : RoofAction.None;

        var index = Array.FindIndex(cannons, cannon => cannon.Site == player.Roof.Site);
        if (index < 0 || SiteById(map, player.Roof.Site) is not { } roof) return RoofAction.None;
        var state = cannons[index];
        var held = WorldInventory.Held(supplies, player.Id);
        if (player.Roof.Travel == RoofTravel.Awning)
            return Near(player.Position, roof.Escape, LadderReach) ? RoofAction.DropToGround : ItemAction(player, supplies, held);
        if (player.Roof.Travel != RoofTravel.Deck) return RoofAction.None;
        if (state.OperatorId == player.Id)
            return state.Shots > 0 ? RoofAction.Fire : RoofAction.Dismount;

        if (Near(player.Position, roof.Ladder, LadderReach)) return RoofAction.Descend;
        if (Near(player.Position, roof.RoofEdge, LadderReach)) return RoofAction.DropToAwning;
        if (Near(player.Position, roof.Seat, MountReach) && WorldInventory.Aim(player.Position, player.Heading, roof.Cannon) >= 0)
        {
            if (!state.Repaired && state.Material < RepairCost && held?.Kind == ItemKind.ScrapMetal)
                return RoofAction.StageScrap;
            if (!state.Repaired && state.Material == RepairCost && held?.Kind == ItemKind.Wrench)
                return RoofAction.Repair;
            if (state.Repaired && state.Shots > 0 && state.OperatorId == 0)
                return RoofAction.Mount;
        }
        return ItemAction(player, supplies, held);
    }

    internal static bool StepPlayer(ValleyMap map, ref PlayerState player, PlayerOrder order, Supply[] supplies,
        RoofCannon[] cannons, int tick, Walker[] walkers, Action<Walker, int, GroundPoint> hitWalker)
    {
        var action = Nearby(map, player with { Heading = order.Heading }, supplies, cannons);
        if (player.Roof == null)
        {
            if (!order.Use || order.Drop || action != RoofAction.Climb) return false;
            var position = player.Position;
            var ladder = Sites(map).First(site => AtLadder(map, site, position));
            player = player with { Position = ladder.Ladder, Roof = new(ladder.Id, RoofTravel.Up), SwingItem = null };
            return true;
        }

        var roof = SiteById(map, player.Roof.Site)!;
        var index = Array.FindIndex(cannons, cannon => cannon.Site == roof.Id);
        var state = cannons[index];
        if (state.OperatorId == player.Id)
        {
            if (order.Use || order.Drop)
            {
                cannons[index] = state with { OperatorId = 0 };
                return true;
            }
            var heading = AimHeading(order.Heading);
            var pitch = AimPitch(order.Pitch);
            state = state with { Heading = heading, Pitch = pitch };
            player = player with { Heading = heading };
            if (order.Attack && state.Shots > 0 && (state.LastShot == 0 || tick - state.LastShot >= FireInterval))
            {
                var impact = AimPoint(map, roof, heading, pitch);
                foreach (var walker in walkers)
                    if (walker.Health > 0 && walker.Roof == null && Near(walker.Position, impact, BlastRadius))
                        hitWalker(walker, 3, impact);
                state = state with { Shots = state.Shots - 1, LastShot = tick, Impact = impact };
            }
            cannons[index] = state;
            return true;
        }

        player = player with { Heading = order.Heading };
        if (player.Roof!.Travel is not (RoofTravel.Deck or RoofTravel.Awning))
        {
            player = Traverse(map, player, roof);
            return true;
        }

        if (order.Use && !order.Drop)
        {
            switch (action)
            {
                case RoofAction.Descend:
                    player = player with { Position = roof.Ladder, Roof = new(roof.Id, RoofTravel.Down), SwingItem = null };
                    return true;
                case RoofAction.DropToAwning:
                    player = player with { Position = roof.RoofEdge, Roof = new(roof.Id, RoofTravel.ToAwning), SwingItem = null };
                    return true;
                case RoofAction.DropToGround:
                    player = player with { Position = roof.Escape, Roof = new(roof.Id, RoofTravel.ToGround), SwingItem = null };
                    return true;
                case RoofAction.Mount:
                    player = player with { Position = roof.Seat, Heading = RoofSite.Facing, SwingItem = null };
                    cannons[index] = state with { OperatorId = player.Id, Heading = RoofSite.Facing, Pitch = -20 };
                    return true;
                case RoofAction.TakeItem:
                    var item = NearbyItem(player, supplies)!;
                    supplies[Array.IndexOf(supplies, item)] = item with { Available = false, Carrier = player.Id, RoofSurface = 0 };
                    break;
                default:
                    DropHeld(map, player, supplies);
                    break;
            }
        }
        else if (order.Drop)
            DropHeld(map, player, supplies);
        else if (order.Attack && player.SwingItem == null && action == RoofAction.StageScrap)
        {
            var held = WorldInventory.Held(supplies, player.Id)!;
            supplies[Array.IndexOf(supplies, held)] = held with { Available = false, Carrier = 0, Position = roof.Cannon };
            cannons[index] = state with { Material = state.Material + 1 };
        }
        else if (order.Attack && player.SwingItem == null && action == RoofAction.Repair)
            cannons[index] = state with { Repaired = true, Shots = ShotCount };
        else if (order.Attack && player.SwingItem == null && player.DressingReadyTick == 0 && player.Health < 3 &&
            WorldInventory.Held(supplies, player.Id)?.Kind == ItemKind.Dressing)
            player = player with { DressingReadyTick = tick + RailwayGame.DressingTicks };
        else if (order.Attack && player.SwingItem == null && WorldInventory.SwingReady(player, tick) &&
            WorldInventory.Held(supplies, player.Id) is { } held && WorldInventory.IsMeleeWeapon(held.Kind))
            player = player with { LastSwingTick = tick, SwingItem = held.Id };

        if (player.SwingItem is int swing)
        {
            if (WorldInventory.Held(supplies, player.Id) is not { } weapon || weapon.Id != swing)
                player = player with { SwingItem = null };
            else if (tick - player.LastSwingTick >= RailwayGame.SwingContactTicks)
            {
                var targets = walkers.Where(walker => walker.Roof?.Site == roof.Id &&
                    Math.Abs(walker.Lift - roof.Height) < 70).ToArray();
                var original = targets.ToArray();
                player = WorldInventory.Hit(map, player, weapon, supplies, targets, tick, out var killed, animals: null) with { SwingItem = null };
                for (var i = 0; i < targets.Length; i++)
                {
                    if (targets[i] == original[i]) continue;
                    if (targets[i] == killed) hitWalker(original[i], original[i].Health, player.Position);
                    else walkers[Array.IndexOf(walkers, original[i])] = targets[i];
                }
            }
        }

        var angle = order.Heading * Math.PI / 180;
        var scale = (order.Sprint ? 78 : 45) / Math.Max(100, Math.Sqrt(order.Forward * order.Forward + order.Side * order.Side));
        var next = player.Position.Offset((Math.Sin(angle) * order.Forward + Math.Cos(angle) * order.Side) * scale,
            (Math.Cos(angle) * order.Forward - Math.Sin(angle) * order.Side) * scale);
        player = player.Roof!.Travel == RoofTravel.Deck
            ? player with { Position = roof.OnDeck(next), Lift = roof.Height }
            : OnSurface(map, player, roof.OnAwning(next), roof.Shelter.FloorHeight + roof.AwningHeight, RoofTravel.Awning);
        return true;
    }

    private static RoofAction ItemAction(PlayerState player, Supply[] supplies, Supply? held) =>
        held != null ? RoofAction.DropItem : NearbyItem(player, supplies) != null ? RoofAction.TakeItem : RoofAction.None;

    public static Supply? NearbyItem(PlayerState player, Supply[] supplies)
    {
        var surface = Surface(player.Roof);
        return surface == 0 ? null : supplies.Where(item => item.Available && item.RoofSurface == surface &&
            Near(player.Position, item.Position, 200)).MinBy(item => player.Position.DistanceSquared(item.Position));
    }

    internal static bool DropHeld(ValleyMap map, PlayerState player, Supply[] supplies)
    {
        var surface = Surface(player.Roof);
        if (surface == 0 || WorldInventory.Held(supplies, player.Id) is not { } held ||
            SiteById(map, Math.Abs(surface)) is not { } roof) return false;
        var position = player.Position.Offset(25 * Math.Sin(player.Heading * Math.PI / 180),
            25 * Math.Cos(player.Heading * Math.PI / 180));
        supplies[Array.IndexOf(supplies, held)] = held with
        {
            Carrier = 0,
            Available = true,
            RoofSurface = surface,
            Position = surface > 0 ? roof.OnDeck(position) : roof.OnAwning(position)
        };
        return true;
    }

    public static int? ItemElevation(ValleyMap map, Supply item)
    {
        var surface = item.RoofSurface;
        if (surface == 0 || surface == int.MinValue || SiteById(map, Math.Abs(surface)) is not { } roof) return null;
        return roof.Shelter.FloorHeight + (surface > 0 ? roof.Height : roof.AwningHeight);
    }

    internal static int? BodySupport(RoofSite[] structures, GroundPoint point, float previousCm)
    {
        foreach (var roof in structures)
        {
            var deck = roof.Shelter.FloorHeight + roof.Height;
            if (previousCm >= deck - 5 && roof.Deck.Contains(point)) return deck;
            var awning = roof.Shelter.FloorHeight + roof.AwningHeight;
            if (previousCm >= awning - 5 && roof.Awning.Contains(point)) return awning;
        }
        return null;
    }

    private static int Surface(RoofRoute? route) => route?.Travel switch
    {
        RoofTravel.Deck => route.Site,
        RoofTravel.Awning => -route.Site,
        _ => 0
    };

    private static PlayerState Traverse(ValleyMap map, PlayerState player, RoofSite roof)
    {
        switch (player.Roof!.Travel)
        {
            case RoofTravel.Up:
                var height = Math.Min(roof.Height, player.Lift + PlayerClimb);
                return player with { Lift = height, Roof = height == roof.Height ? new(roof.Id, RoofTravel.Deck) : player.Roof };
            case RoofTravel.Down:
                var lower = Math.Max(0, player.Lift - PlayerClimb);
                return player with { Lift = lower, VerticalSpeed = 0, Roof = lower == 0 ? null : player.Roof };
            case RoofTravel.ToAwning:
                var landing = roof.Shelter.FloorHeight + roof.AwningHeight;
                var step = StepDown(map, player, roof.AwningLanding, landing);
                return OnSurface(map, player, step.Position, step.Height,
                    step.Done ? RoofTravel.Awning : RoofTravel.ToAwning);
            default:
                var ground = map.ClearTrunk(roof.GroundLanding);
                var outStep = StepDown(map, player, ground, (int)map.WalkingHeight(ground));
                if (outStep.Done) return player with { Position = ground, Lift = 0, VerticalSpeed = 0, Roof = null };
                return OnSurface(map, player, outStep.Position, outStep.Height, RoofTravel.ToGround);
        }
    }

    private static (GroundPoint Position, int Height, bool Done) StepDown(ValleyMap map, PlayerState player,
        GroundPoint target, int targetHeight)
    {
        var position = StepToward(player.Position, target, 24);
        var height = Math.Max(targetHeight, (int)map.WalkingHeight(player.Position) + player.Lift - 25);
        return (position, height, position == target && height == targetHeight);
    }

    private static PlayerState OnSurface(ValleyMap map, PlayerState player, GroundPoint point, int height, RoofTravel travel) =>
        player with { Position = point, Lift = Math.Max(0, height - (int)map.WalkingHeight(point)), VerticalSpeed = 0,
            Roof = new(player.Roof!.Site, travel) };

    internal static bool AdvanceWalker(ValleyMap map, ref Walker walker)
    {
        if (walker.Roof is not { } route || SiteById(map, route.Site) is not { } roof) return false;
        if (route.Travel == RoofTravel.Up)
        {
            var height = Math.Min(roof.Height, walker.Lift + WalkerClimb);
            walker = walker with { Lift = height, Roof = height == roof.Height ? new(route.Site, RoofTravel.Deck) : route };
            return true;
        }
        if (route.Travel == RoofTravel.Down)
        {
            var height = Math.Max(0, walker.Lift - WalkerClimb);
            walker = walker with { Lift = height, Roof = height == 0 ? null : route };
            return true;
        }
        if (walker.PushX == 0 && walker.PushZ == 0) return false;
        walker = walker with { Position = roof.OnDeck(walker.Position.Offset(walker.PushX, walker.PushZ)),
            PushX = walker.PushX / 2, PushZ = walker.PushZ / 2 };
        return true;
    }

    internal static bool Pursue(ValleyMap map, ref Walker walker, PlayerState? target, Walker[] walkers)
    {
        if (walker.Roof is { } route && SiteById(map, route.Site) is { } roof)
        {
            var staysAbove = target?.Roof is { Travel: RoofTravel.Deck or RoofTravel.Up } upper && upper.Site == roof.Id;
            var goal = staysAbove ? target!.Position : roof.Ladder;
            if (!staysAbove && walker.Position == roof.Ladder && !ClimberOn(walkers, roof.Id))
            {
                walker = walker with { Roof = new(roof.Id, RoofTravel.Down), Attack = null };
                return true;
            }
            var next = StepToward(walker.Position, goal, walker.BarbedWire ? 12 : 16);
            if (next != walker.Position)
                walker = walker with { Position = roof.OnDeck(next), Heading = HeadingBetween(walker.Position, next) };
            return true;
        }

        if (target?.Roof is not { Travel: RoofTravel.Up or RoofTravel.Deck } elevated ||
            SiteById(map, elevated.Site) is not { } site || !AtLadder(map, site, walker.Position))
            return false;
        if (!ClimberOn(walkers, site.Id))
            walker = walker with { Position = site.Ladder, Roof = new(site.Id, RoofTravel.Up), Attack = null };
        return true;
    }

    internal static GroundPoint PursuitPoint(ValleyMap map, PlayerState? target, GroundPoint destination) =>
        target?.Roof is { Travel: RoofTravel.Up or RoofTravel.Deck } route && SiteById(map, route.Site) is { } roof
            ? roof.Ladder : destination;

    internal static bool CanReach(ValleyMap map, Walker walker, PlayerState player, int reach) =>
        walker.Roof == null && player.Roof == null
            ? player.Lift < 95 && WorldInventory.Reachable(map, walker.Position, player.Position, reach)
            : walker.Roof is { Travel: RoofTravel.Deck } route && player.Roof == route &&
                Near(walker.Position, player.Position, reach);

    internal static void ReleaseOperators(RoofCannon[] cannons, PlayerState[] players, bool ended)
    {
        for (var i = 0; i < cannons.Length; i++)
        {
            var cannon = cannons[i];
            if (cannon.OperatorId != 0 && (ended || !players.Any(player => player.Id == cannon.OperatorId &&
                player.Health > 0 && player.Roof == new RoofRoute(cannon.Site, RoofTravel.Deck))))
                cannons[i] = cannon with { OperatorId = 0 };
        }
    }

    internal static bool Valid(ValleyMap map, RoofCannon[]? cannons, PlayerState[] players, Walker[] walkers, int tick,
        Supply[]? supplies = null)
    {
        var structures = Sites(map);
        if (cannons == null)
            return structures.Length == 0 && players.All(player => player.Roof == null) &&
                walkers.All(walker => walker.Roof == null && walker.Lift == 0) &&
                (supplies == null || supplies.All(item => item.RoofSurface == 0));
        if (cannons.Length != structures.Length) return false;
        return cannons.Select((state, index) => state is { Material: >= 0 and <= RepairCost,
                Shots: >= 0 and <= ShotCount, LastShot: >= 0 } && state.Site == structures[index].Id &&
                state.LastShot <= tick && state.Heading == AimHeading(state.Heading) && state.Pitch == AimPitch(state.Pitch) &&
                (!state.Repaired ? state.Shots == 0 && state.LastShot == 0 && state.OperatorId == 0 : state.Material == RepairCost) &&
                (state.OperatorId == 0 || players.Any(player => player.Id == state.OperatorId && player.Health > 0 &&
                    player.Roof == new RoofRoute(state.Site, RoofTravel.Deck) && player.Position == structures[index].Seat))).All(valid => valid)
            && players.All(player => ValidRoute(structures, player.Position, player.Lift, player.Roof, false))
            && walkers.All(walker => (walker.Roof != null || walker.Lift == 0) &&
                ValidRoute(structures, walker.Position, walker.Lift, walker.Roof, true))
            && (supplies == null || supplies.All(item => ValidItemSurface(structures, item)));
    }

    private static bool ValidItemSurface(RoofSite[] structures, Supply item)
    {
        if (item.RoofSurface == 0) return true;
        if (!item.Available || item.Carrier != 0 || item.Stowed || item.Flight != null || item.RoofSurface == int.MinValue)
            return false;
        var roof = structures.FirstOrDefault(site => site.Id == Math.Abs(item.RoofSurface));
        return roof != null && (item.RoofSurface > 0 ? roof.Deck : roof.Awning).Contains(item.Position);
    }

    private static bool ValidRoute(RoofSite[] structures, GroundPoint position, int lift, RoofRoute? route, bool walker)
    {
        if (route == null) return true;
        if (structures.FirstOrDefault(site => site.Id == route.Site) is not { } roof || lift < 0 || lift > roof.Height + 50)
            return false;
        return route.Travel switch
        {
            RoofTravel.Up or RoofTravel.Down => position == roof.Ladder && lift <= roof.Height,
            RoofTravel.Deck => roof.Deck.Contains(position) && lift == roof.Height,
            RoofTravel.ToAwning => !walker && Near(position, roof.RoofEdge, 150),
            RoofTravel.Awning => !walker && roof.Awning.Contains(position),
            RoofTravel.ToGround => !walker && Near(position, roof.Escape, 190),
            _ => false
        };
    }

    public static int AimHeading(int heading)
    {
        var delta = ((heading - RoofSite.Facing + 540) % 360 + 360) % 360 - 180;
        return (RoofSite.Facing + Math.Clamp(delta, -65, 65) + 360) % 360;
    }

    public static int AimPitch(int pitch) => Math.Clamp(pitch, -60, -8);

    public static GroundPoint AimPoint(ValleyMap map, RoofSite roof, int heading, int pitch)
    {
        var yaw = AimHeading(heading) * Math.PI / 180;
        var descent = Math.Tan(-AimPitch(pitch) * Math.PI / 180);
        var elevation = roof.Shelter.FloorHeight + roof.Height + 165;
        var point = roof.Seat;
        for (var distance = 40; distance <= 4200; distance += 40)
        {
            point = roof.Seat.Offset(Math.Sin(yaw) * distance, Math.Cos(yaw) * distance);
            if (elevation - descent * distance <= map.WalkingHeight(point)) break;
        }
        return point;
    }

    private static RoofSite? SiteById(ValleyMap map, int id) => Array.Find(Sites(map), site => site.Id == id);
    private static bool AtLadder(ValleyMap map, RoofSite site, GroundPoint position) =>
        site.Shelter.Bounds.Contains(position) && WorldInventory.Reachable(map, position, site.Ladder, LadderReach);
    private static bool ClimberOn(Walker[] walkers, int site) => walkers.Any(walker => walker.Health > 0 &&
        walker.Roof is { Travel: RoofTravel.Up or RoofTravel.Down } route && route.Site == site);
    private static bool Near(GroundPoint first, GroundPoint second, int reach) => first.DistanceSquared(second) <= reach * reach;
    private static int HeadingBetween(GroundPoint from, GroundPoint to) =>
        ((int)Math.Round(Math.Atan2(to.X - from.X, to.Z - from.Z) * 180 / Math.PI) + 360) % 360;

    private static GroundPoint StepToward(GroundPoint from, GroundPoint to, int speed)
    {
        var distance = Math.Sqrt(from.DistanceSquared(to));
        return distance <= speed ? to : from.Offset((to.X - from.X) * speed / distance, (to.Z - from.Z) * speed / distance);
    }
}
