using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.World;

namespace Dawntoll.Core.Simulation.Defense;

public static partial class DefenseRules
{
    private const int WalkerStrikeReach = 79;
    private const int WalkerStrikeInterval = 7;

    internal static GroundPoint RouteWalker(ValleyMap map, DefenseState? state, Walker walker, PlayerState player, int tick,
        out WalkerAttack? attack)
    {
        attack = null;
        if (state == null || map.Defense is not { } layout || walker.Roof != null || walker.Position.DistanceSquared(player.Position) > 2100 * 2100)
            return player.Position;

        var targetSite = layout.Sites.FirstOrDefault(site => site.Shelter.Bounds.Contains(player.Position));
        var currentSite = layout.Sites.FirstOrDefault(site => site.Shelter.Bounds.Contains(walker.Position));
        if (targetSite == currentSite) return player.Position;
        var site = currentSite ?? targetSite!;
        var leaving = currentSite != null;
        var bounds = site.Shelter.Bounds;
        var exit = new Portal(-1, site.Exit, site.Exit.Offset(0, -64), site.Exit.Offset(0, 64));
        var entrances = layout.Sockets.Where(socket => socket.SiteId == site.Id)
            .Select(socket => new Portal(socket.Id, socket.Position, socket.Inside, socket.Outside)).Append(exit).ToArray();
        bool Open(Portal portal) => portal.Id < 0 || state.Barricades[portal.Id].Wood == 0;
        if (entrances.FirstOrDefault(portal => Open(portal) && Math.Abs(portal.Center.X - walker.Position.X) <= 32 &&
                Math.Abs(portal.Center.Z - walker.Position.Z) <= 46) is { } crossing)
            return leaving ? crossing.Outside : crossing.Inside;

        if (!leaving && bounds.Contains(walker.Position, 30)) return ClearWall(bounds, walker.Position);
        var direct = entrances.Where(portal => leaving || VisibleOutside(bounds, walker.Position, portal.Outside)).ToArray();
        double Cost(Portal portal) => Math.Sqrt(walker.Position.DistanceSquared(leaving ? portal.Inside : portal.Outside)) +
            Math.Sqrt(player.Position.DistanceSquared(leaving ? portal.Outside : portal.Inside));

        if (direct.Where(Open).MinBy(Cost) is { } open) return ApproachPortal(walker.Position, open, leaving);
        if (direct.MinBy(Cost) is { } defended)
        {
            if (walker.Position.DistanceSquared(defended.Center) <= WalkerStrikeReach * WalkerStrikeReach && tick % WalkerStrikeInterval == walker.Id % WalkerStrikeInterval)
                attack = new(~defended.Id, tick + (walker.BarbedWire ? RailwayGame.BarbedWindupTicks : RailwayGame.WalkerWindupTicks));
            return attack == null ? defended.Outside : defended.Center;
        }

        return Around(bounds, walker.Position, entrances.Where(Open).Select(portal => portal.Outside).ToArray());
    }

    internal static bool ResolveWalkerAttack(ValleyMap map, ref DefenseState? state, ref Walker walker, int tick)
    {
        if (walker.Attack is not { TargetId: < 0 } attack) return false;
        if (tick < attack.ImpactTick) return true;
        walker = walker with { Attack = null };
        var id = ~attack.TargetId;
        if (state == null || map.Defense is not { } layout || (uint)id >= (uint)layout.Sockets.Length) return true;
        var socket = layout.Sockets[id];
        var barricade = state.Barricades[id];
        if (barricade.Wood == 0 || walker.Position.DistanceSquared(socket.Position) > WalkerStrikeReach * WalkerStrikeReach ||
            WorldInventory.Aim(walker.Position, walker.Heading, socket.Position) < 0) return true;

        var damaged = barricade.Metal > 0 ? barricade with { Metal = barricade.Metal - 1 } : barricade with { Wood = barricade.Wood - 1 };
        state = state.Set(id, damaged);
        if (damaged.Wood == 0) DefenseState.Sync(map, state);
        return true;
    }

    private static GroundPoint ApproachPortal(GroundPoint from, Portal portal, bool leaving)
    {
        var start = leaving ? portal.Inside : portal.Outside;
        var end = leaving ? portal.Outside : portal.Inside;
        var side = Math.Sign(end.Z - start.Z);
        return Math.Abs(start.X - from.X) <= 32 && (from.Z - start.Z) * side >= -28 ? end : start;
    }

    private static GroundPoint ClearWall(Footprint bounds, GroundPoint from)
    {
        if (from.X < bounds.Left) return new(bounds.Left - 56, from.Z);
        if (from.X > bounds.Right) return new(bounds.Right + 56, from.Z);
        return new(from.X, from.Z < bounds.Back ? bounds.Back - 56 : bounds.Front + 56);
    }

    private static GroundPoint Around(Footprint bounds, GroundPoint from, GroundPoint[] portals)
    {
        const int offset = 56;
        GroundPoint[] corners = [new(bounds.Left - offset, bounds.Back - offset), new(bounds.Right + offset, bounds.Back - offset),
            new(bounds.Right + offset, bounds.Front + offset), new(bounds.Left - offset, bounds.Front + offset)];
        var best = double.PositiveInfinity;
        var next = from;
        for (var start = 0; start < corners.Length; start++)
        {
            if (!VisibleOutside(bounds, from, corners[start])) continue;
            var first = Math.Sqrt(from.DistanceSquared(corners[start]));
            for (var turn = -1; turn <= 1; turn += 2)
            {
                var distance = first;
                var corner = start;
                for (var step = 0; step < 3; step++)
                {
                    foreach (var portal in portals)
                    {
                        if (!VisibleOutside(bounds, corners[corner], portal)) continue;
                        var total = distance + Math.Sqrt(corners[corner].DistanceSquared(portal));
                        if (total >= best) continue;
                        best = total;
                        next = first > 24 ? corners[start] : step > 0 ? corners[(start + turn + corners.Length) % corners.Length] : portal;
                    }
                    var following = (corner + turn + corners.Length) % corners.Length;
                    distance += Math.Sqrt(corners[corner].DistanceSquared(corners[following]));
                    corner = following;
                }
            }
        }
        return next;
    }

    private static bool VisibleOutside(Footprint bounds, GroundPoint from, GroundPoint to)
    {
        var start = 0d;
        var end = 1d;
        const int margin = 30;
        return !Clip(from.X, to.X, bounds.Left - margin, bounds.Right + margin, ref start, ref end) ||
            !Clip(from.Z, to.Z, bounds.Back - margin, bounds.Front + margin, ref start, ref end);
    }

    private static bool Clip(int from, int to, int min, int max, ref double start, ref double end)
    {
        var delta = to - from;
        if (delta == 0) return from >= min && from <= max;
        var a = (min - from) / (double)delta;
        var b = (max - from) / (double)delta;
        start = Math.Max(start, Math.Min(a, b));
        end = Math.Min(end, Math.Max(a, b));
        return start <= end;
    }

    private sealed record Portal(int Id, GroundPoint Center, GroundPoint Inside, GroundPoint Outside);
}
