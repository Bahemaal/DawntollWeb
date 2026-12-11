namespace Dawntoll.Core.World;

public readonly record struct WallBay(Footprint Bounds, int Sill, int Crown, float Wear)
{
    public float CrownBase(int wallHeight) => wallHeight - Crown * .01f * (wallHeight - 193);
    public Footprint Post => Bounds.Right - Bounds.Left > Bounds.Front - Bounds.Back
        ? Bounds with { Right = Bounds.Left + 10 } : Bounds with { Front = Bounds.Back + 10 };
}

public readonly record struct RoofBay(Footprint Bounds, float Sag);

public sealed class ShelterShell
{
    public WallBay[] Panels { get; }
    public Footprint[] Walls { get; }
    public RoofBay[] Roof { get; }

    internal ShelterShell(WallBay[] panels, RoofBay[] roof)
    {
        Panels = panels;
        Walls = panels.Where(panel => panel.Sill > 0).Select(panel => panel.Bounds).ToArray();
        Roof = roof;
    }

    public ShelterShell(int seed, Footprint bounds, IEnumerable<Footprint> sides, bool railcar)
    {
        var random = new Random(seed);
        var scarX = random.Next(bounds.Left, bounds.Right);
        var scarZ = random.Next(bounds.Back, bounds.Front);
        var radius = Math.Max(bounds.Right - bounds.Left, bounds.Front - bounds.Back);
        float Wear(int x, int z)
        {
            var distance = Math.Sqrt((x - scarX) * (x - scarX) + (z - scarZ) * (z - scarZ));
            return (float)Math.Clamp(1 - distance / radius + random.NextDouble() * .35, 0, 1);
        }
        var panels = new List<WallBay>();
        foreach (var side in sides)
        {
            var across = side.Right - side.Left > side.Front - side.Back;
            var begin = across ? side.Left : side.Back;
            var end = across ? side.Right : side.Front;
            var divisions = Math.Max(1, (end - begin) / 84);
            for (var i = 0; i < divisions; i++)
            {
                var a = begin + (end - begin) * i / divisions;
                var b = begin + (end - begin) * (i + 1) / divisions;
                var panel = across ? side with { Left = a, Right = b } : side with { Back = a, Front = b };
                var wear = Wear((panel.Left + panel.Right) / 2, (panel.Front + panel.Back) / 2);
                var sill = wear > .83f ? 0 : (int)(100 - 70 * wear * wear);
                var crown = wear > .77f ? 0 : (int)(100 - 88 * wear * wear);
                panels.Add(new(panel, sill, crown, wear));
            }
        }
        var surviving = railcar ? .68 : .24 + random.NextDouble() * .22;
        var lost = panels.OrderBy(p => p.Wear).Skip(Math.Max(2, (int)(panels.Count * surviving))).Select(p => p.Bounds).ToHashSet();
        Panels = panels.Select(p => lost.Contains(p.Bounds) ? p with { Sill = 0, Crown = 0 } : p).ToArray();
        Walls = Panels.Where(p => p.Sill > 0).Select(p => p.Bounds).ToArray();
        var roof = new List<RoofBay>();
        var rows = Math.Max(2, (bounds.Front - bounds.Back) / 79);
        var middle = (bounds.Left + bounds.Right) / 2;
        for (var i = 0; i < rows; i++)
            for (var half = 0; half < 2; half++)
            {
                var back = bounds.Back + i * (bounds.Front - bounds.Back) / rows;
                var front = bounds.Back + (i + 1) * (bounds.Front - bounds.Back) / rows;
                var left = half == 0 ? bounds.Left - 18 : middle;
                var right = half == 0 ? middle : bounds.Right + 18;
                var wear = Wear((left + right) / 2, (back + front) / 2);
                if (wear > .89f) continue;
                var loss = (int)(Math.Max(0, wear - .43f) * (right - left));
                if (half == 0) left += loss; else right -= loss;
                roof.Add(new(new(left, back - (i == 0 ? 18 : 0), right, front + (i == rows - 1 ? 18 : 0)), wear * wear * .34f));
            }
        Roof = roof.Where(r => Panels.Any(p => p.Crown > 0 && p.Bounds.Overlaps(r.Bounds)))
            .OrderBy(r => r.Sag).Take(Math.Max(1, (int)(rows * 2 * surviving))).ToArray();
    }
}
