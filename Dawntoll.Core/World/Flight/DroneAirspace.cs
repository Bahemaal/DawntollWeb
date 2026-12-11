using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.Simulation;

namespace Dawntoll.Core.World.Flight;

internal sealed class DroneAirspace
{
    private readonly ValleyMap _map;
    private readonly (Shelter Site, Solid[] Parts)[] _buildings;
    private readonly (Pine Tree, double Ground)[] _trees;

    public DroneAirspace(ValleyMap map)
    {
        _map = map;
        _buildings = map.Shelters.Select(s => (s, Parts(s, s == map.FreightCar).ToArray())).ToArray();
        _trees = map.Forest.Trees.Select(t => (t, map.GroundHeight(t.Position))).ToArray();
    }

    private readonly record struct Solid(Footprint Bounds, float Bottom, float Top);

    private static IEnumerable<Solid> Parts(Shelter s, bool freight)
    {
        var b = s.Bounds;
        var floor = s.FloorHeight;
        var top = floor + s.WallHeight;
        yield return new(b, floor - 20, floor);
        foreach (var panel in s.Shell.Panels)
        {
            if (panel.Sill > 0) yield return new(panel.Bounds, floor, floor + panel.Sill);
            if (panel.Crown == 0) continue;
            var baseHeight = floor + panel.CrownBase(s.WallHeight);
            yield return new(panel.Post, floor + panel.Sill, baseHeight);
            yield return new(panel.Bounds, baseHeight, top);
        }
        var door = s.Door;
        if (s.HasLintel)
        {
            var lintel = s.IsRailcar ? new Footprint(door.X - 12, door.Z - 75, door.X, door.Z + 75)
                : new(door.X - 75, door.Z - 12, door.X + 75, door.Z);
            yield return new(lintel, floor + 218, top);
        }
        if (!s.IsRailcar) yield break;
        for (var i = 0; i < 4; i++)
        {
            var step = new Footprint(b.Right + 95 * i / 4, door.Z - 75, b.Right + 95 * (i + 1) / 4, door.Z + 75);
            yield return new(step, 0, floor * (4 - i) / 4f);
        }
        if (freight)
        {
            yield return new(new(-122, s.Center.Z - 177, -33, s.Center.Z + 177), floor + 72, floor + 84);
            foreach (var z in new[] { s.Center.Z - 165, s.Center.Z + 165 })
                yield return new(new(-112, z - 5, -42, z + 5), floor, floor + 78);
        }
        if (s.Kind != ShelterKind.Engine) yield break;
        yield return new(ValleyMap.Boiler, 77, 111);
        yield return new(new(-80, 210, 80, 546), 104, 262);
        yield return new(new(-32, 459, 32, 523), 260, 351);
        yield return new(new(-123, -210, -17, -110), 50, 142);
    }

    internal readonly record struct Rotors(GroundPoint First, GroundPoint Second)
    {
        public static Rotors At(double yaw)
        {
            var x = (int)Math.Round(26 * (Math.Cos(yaw) + Math.Sin(yaw)));
            var z = (int)Math.Round(26 * (Math.Cos(yaw) - Math.Sin(yaw)));
            return new(new(x, z), new(-z, x));
        }

        public bool Touches(Footprint b, GroundPoint p) => b.DistanceSquared(p) <= 23 * 23 ||
            b.DistanceSquared(p.Offset(First.X, First.Z)) <= 17 * 17 || b.DistanceSquared(p.Offset(-First.X, -First.Z)) <= 17 * 17 ||
            b.DistanceSquared(p.Offset(Second.X, Second.Z)) <= 17 * 17 || b.DistanceSquared(p.Offset(-Second.X, -Second.Z)) <= 17 * 17;
    }

    public int GroundClearance(GroundPoint p) =>
        (int)Math.Ceiling(Math.Max(_map.GroundHeight(p), _map.Track.SupportHeight(p))) + 8;

    public bool Clear(GroundPoint p, int elevation, Rotors rotors)
    {
        var bottom = elevation - 7;
        var top = elevation + 11;
        foreach (var (site, parts) in _buildings)
        {
            if (!site.Bounds.Contains(p, site.Kind == ShelterKind.Engine ? 420 : 150)) continue;
            foreach (var part in parts)
                if (bottom < part.Top && top > part.Bottom && rotors.Touches(part.Bounds, p)) return false;
            if (site.FittedPanel is { } fitted && bottom < site.FloorHeight + WallRepair.Height &&
                top > site.FloorHeight && rotors.Touches(fitted, p)) return false;
            foreach (var roof in site.Shell.Roof)
            {
                if (!rotors.Touches(roof.Bounds, p)) continue;
                var left = Math.Clamp(p.X - 54, roof.Bounds.Left, roof.Bounds.Right);
                var right = Math.Clamp(p.X + 54, roof.Bounds.Left, roof.Bounds.Right);
                var a = site.FloorHeight + site.RoofUnderside(roof, left);
                var b = site.FloorHeight + site.RoofUnderside(roof, right);
                if (top > Math.Min(a, b) && bottom < Math.Max(a, b) + 15) return false;
            }
        }
        foreach (var (tree, ground) in _trees)
        {
            var above = bottom - ground;
            if (above >= tree.Height) continue;
            var radius = Math.Max(tree.Radius, (tree.Height - Math.Max(0, above)) * .29) + 43;
            if (p.DistanceSquared(tree.Position) < radius * radius) return false;
        }
        return true;
    }
}
