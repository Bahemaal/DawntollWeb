using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.World.Defense;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Dawntoll.Core.World;

namespace Dawntoll.Core.Simulation.Defense;

public static partial class RoofDefense
{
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
        walker = walker with
        {
            Position = roof.OnDeck(walker.Position.Offset(walker.PushX, walker.PushZ)),
            PushX = walker.PushX / 2,
            PushZ = walker.PushZ / 2
        };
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
        return cannons.Select((state, index) => state is
        {
            Material: >= 0 and <= RepairCost,
            Shots: >= 0 and <= ShotCount, LastShot: >= 0
        } && state.Site == structures[index].Id &&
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
