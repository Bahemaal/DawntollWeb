using Dawntoll.Core.Simulation.Game;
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

public static partial class RoofDefense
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
        player with
        {
            Position = point,
            Lift = Math.Max(0, height - (int)map.WalkingHeight(point)),
            VerticalSpeed = 0,
            Roof = new(player.Roof!.Site, travel)
        };
}
