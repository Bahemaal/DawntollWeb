using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.Simulation;

namespace Dawntoll.Core.World.Landscape;

internal static class StationLayout
{
    public static void Place(int seed, List<Shelter> sites, ShelterKind[] kinds, DawnPass sky, RailLine track)
    {
        var random = new Random(seed ^ 0x25481);
        var villageSide = random.Next(2) == 0 ? -1 : 1;
        var villageZ = random.Next(-2800, 2801);
        for (var i = 0; i < 10; i++)
        {
            var kind = kinds[i % kinds.Length];
            var width = kind == ShelterKind.Depot ? random.Next(420, 620) : random.Next(245, 410);
            var depth = kind == ShelterKind.Depot ? random.Next(245, 365) : random.Next(240, 430);
            GroundPoint Pick(int attempt)
            {
                if (i < 4 && attempt < 40)
                    return new(villageSide * random.Next(950, 3700), villageZ + random.Next(-2000, 2001));
                var radius = i < 6 && attempt < 100 ? 4600 : 9300;
                return new(random.Next(-radius, radius + 1), random.Next(-radius, radius + 1));
            }
            for (var attempt = 0; ; attempt++)
            {
                var p = Pick(attempt);
                var margin = MathF.Sqrt(width * width + depth * depth);
                if (track.Clearance(p) < margin + 640 || sky.KeepClear(p.X * .01f, p.Z * .01f, margin * .01f)) continue;
                var bounds = new Footprint(p.X - width - 220, p.Z - depth - 220, p.X + width + 220, p.Z + depth + 220);
                if (sites.Any(s => s.Bounds.Overlaps(bounds))) continue;
                sites.Add(new(kind, p, width, depth, seed));
                break;
            }
        }
    }
}
