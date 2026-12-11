using Dawntoll.Core.World.Defense;
using Dawntoll.Core.Simulation;
namespace Dawntoll.Core.World;

public enum ShelterKind { Coach, Engine, Cottage, Depot, SignalBox }

public readonly record struct Footprint(int Left, int Back, int Right, int Front)
{
    public int DistanceSquared(GroundPoint point) =>
        point.DistanceSquared(new(Math.Clamp(point.X,Left,Right), Math.Clamp(point.Z,Back,Front)));
    public bool Overlaps(Footprint other) => Left < other.Right && Right > other.Left && Back < other.Front && Front > other.Back;
    public bool Contains(GroundPoint point, int margin = 0) =>
        point.X >= Left - margin && point.X <= Right + margin && point.Z >= Back - margin && point.Z <= Front + margin;
}

public sealed class Shelter(ShelterKind kind, GroundPoint center, int halfWidth, int halfDepth, int seed = 0)
{
    public ShelterKind Kind { get; } = kind;
    public GroundPoint Center { get; } = center;
    public bool IsRailcar => Kind is ShelterKind.Coach or ShelterKind.Engine;
    public int FloorHeight => IsRailcar ? 42 : 16;
    public int WallHeight => Kind switch { ShelterKind.Depot => 390, ShelterKind.SignalBox => 345, _ => 275 };
    public int RoofRise => Kind switch { ShelterKind.Cottage => 95, ShelterKind.Depot => 45, _ => 21 };
    public Footprint Bounds { get; } = new(center.X - halfWidth, center.Z - halfDepth, center.X + halfWidth, center.Z + halfDepth);
    public GroundPoint Door => IsRailcar ? new(Bounds.Right, Center.Z) : new(Center.X, Bounds.Front);
    public ShelterShell Shell { get; private set; } = new(seed ^ center.X ^ (center.Z << 8),new(center.X-halfWidth,center.Z-halfDepth,center.X+halfWidth,center.Z+halfDepth),MakeWalls(kind, center, halfWidth, halfDepth),kind is ShelterKind.Coach or ShelterKind.Engine);
    private Footprint[]? _rebuilt;
    public Footprint[] Walls => _rebuilt ?? Shell.Walls;
    internal Footprint? FittedPanel => _rebuilt?[^1];
    public bool HasLintel => Shell.Panels.Any(panel => panel.Crown > 0 && panel.Bounds.Contains(Door,76));
    internal void SetRepair(Footprint panel, bool fitted)
    {
        if (fitted && _rebuilt == null) _rebuilt = [..Shell.Walls,panel];
        else if (!fitted) _rebuilt = null;
    }

    internal void SetBarricades(Footprint[] closed)
    {
        _rebuilt = closed.Length == 0 ? null : [.. Shell.Walls, .. closed];
    }

    internal Footprint[] MakeDefensible()
    {
        const int halfGap = 63;
        const int wall = 12;
        var (left, back, right, front) = Bounds;
        var a = Center.X - halfWidth / 2;
        var b = Center.X + halfWidth / 2;
        Footprint[] breaches = [new(a - halfGap, back, a + halfGap, back + wall), new(b - halfGap, back, b + halfGap, back + wall)];
        var panels = MakeWalls(Kind, Center, halfWidth, halfDepth).Where(panel => panel.Back != back || panel.Front != back + wall)
            .Concat([new(left + wall, back, breaches[0].Left, back + wall), new(breaches[0].Right, back, breaches[1].Left, back + wall),
                new(breaches[1].Right, back, right - wall, back + wall)])
            .Select(panel => new WallBay(panel, WallHeight, 0, .16f));
        var openings = breaches.Select(panel => new WallBay(panel, 0, 0, 1));
        Shell = new([.. panels, .. openings], Shell.Roof);
        return breaches;
    }
    public bool HasRoof(GroundPoint p) => Bounds.Contains(p) && Array.Exists(Shell.Roof,r=>r.Bounds.Contains(p));
    public float RoofUnderside(RoofBay panel, float x)
    {
        var span = (Bounds.Right-Bounds.Left)*.5f + 18;
        return WallHeight + (1 - Math.Abs(x-Center.X)/span) * Math.Max(4,RoofRise-panel.Sag*100);
    }

    public int? Ceiling(GroundPoint p)
    {
        if (!Bounds.Contains(p)) return null;
        foreach (var panel in Shell.Roof)
        {
            if (!panel.Bounds.Contains(p)) continue;
            return (int)MathF.Floor(RoofUnderside(panel,p.X));
        }
        return null;
    }

    private static Footprint[] MakeWalls(ShelterKind kind, GroundPoint p, int x, int z)
    {
        const int halfDoor = 75;
        const int wall = 12;
        var left = p.X - x;
        var right = p.X + x;
        var back = p.Z - z;
        var front = p.Z + z;
        var walls = new List<Footprint>
        {
            new(left, back, left + wall, front),
            new(left + wall, back, right - wall, back + wall)
        };
        if (kind is ShelterKind.Coach or ShelterKind.Engine)
        {
            walls.Add(new(left + wall, front - wall, right - wall, front));
            walls.Add(new(right - wall, back, right, p.Z - halfDoor));
            walls.Add(new(right - wall, p.Z + halfDoor, right, front));
        }
        else
        {
            walls.Add(new(right - wall, back, right, front));
            walls.Add(new(left + wall, front - wall, p.X - halfDoor, front));
            walls.Add(new(p.X + halfDoor, front - wall, right - wall, front));
        }
        return walls.ToArray();
    }
}

public sealed class ValleyMap
{
    public const int Limit = 11200;
    public const int Cell = 100;
    public const int Cells = 2 * Limit / Cell;
    private readonly int[,] _heights = new int[Cells + 1, Cells + 1];
    public Shelter[] Shelters { get; }
    public ValleyForest Forest { get; private set; } = null!;
    public Landscape.RiverChannel River { get; }
    public const int DefenseLayoutVersion = 2;
    public const int CurrentLayout = DefenseLayoutVersion;
    public Landscape.DawnPass Sky { get; }
    public RailLine Track { get; }
    internal Flight.DroneAirspace Airspace { get; private set; } = null!;
    public WallRepair[] Repairs { get; }
    public DefenseLayout? Defense { get; private set; }

    public Shelter FreightCar => Shelters[2];
    public GroundPoint Rack => FreightCar.Center.Offset(-77,0);
    public GroundPoint RackSlot(int id) => Rack.Offset(id % 2 * 28 - 14, (id / 2) * 55 - 137);
    public bool AtRack(GroundPoint point) => FreightCar.Bounds.Contains(point) && Math.Abs(point.X - Rack.X) <= 135 && Math.Abs(point.Z - Rack.Z) <= 200;

    public ValleyMap(int seed, int layout = CurrentLayout) : this(seed,layout,out var rows)
    {
        foreach (var row in rows) { }
    }

    public static async Task<ValleyMap> PrepareAsync(int seed,int layout,CancellationToken cancel)
    {
        var map=new ValleyMap(seed,layout,out var rows);
        await Landscape.GenerationBudget.RunAsync(rows,cancel);
        return map;
    }

    private ValleyMap(int seed,int layout,out IEnumerable<int> rows)
    {
        var random = new Random(seed);
        Sky = new(seed, layout);
        Track = new(seed, layout);
        var sites = new List<Shelter>
        {
            new(ShelterKind.Engine, new(0, 0), 140, 225,seed),
            new(ShelterKind.Coach, new(0, -510), 140, 245,seed),
            new(ShelterKind.Coach, new(0, -1060), 140, 245,seed)
        };
        var kinds = new[] { ShelterKind.Cottage, ShelterKind.Depot, ShelterKind.SignalBox };
        random.Shuffle(kinds);
        var outskirts = new Random(seed ^ 0x7ab5);
        if (layout != 0) Landscape.StationLayout.Place(seed, sites, kinds, Sky, Track);
        else
        {
            for (var i = 0; i < 6; i++)
            {
                var kind = kinds[i % kinds.Length];
                var point = new GroundPoint((i % 2 == 0 ? -1 : 1) * random.Next(1200, 3800), (i / 2 - 1) * 2950 + random.Next(-450, 450));
                var width = kind == ShelterKind.Depot ? 570 : random.Next(280, 390);
                var depth = kind == ShelterKind.SignalBox ? 235 : random.Next(300, 410);
                sites.Add(new(kind, point, width, depth,seed));
            }
            for (var i=0;i<4;i++)
                sites.Add(new(kinds[i%3],new((i%2==0?-1:1)*outskirts.Next(3200,5800),(i<2?-1:1)*outskirts.Next(6600,8700)),
                    outskirts.Next(300,480),outskirts.Next(260,380),seed));
        }
        Shelters = sites.ToArray();
        River = new(seed, Shelters, layout, Track);
        Repairs = Shelters.Where(s=>!s.IsRailcar).Select((s,i)=>new WallRepair(s,WorldInventory.RackItemCount+i)).ToArray();
        rows = Generate();
        IEnumerable<int> Generate()
        {
            var ranges = new Random(seed ^ 0x641d2);
            var innerCount = layout == 0 ? 14 : ranges.Next(8,19);
            var basinAngle = ranges.NextDouble()*Math.Tau;
            var basinX = Math.Cos(basinAngle);
            var basinZ = Math.Sin(basinAngle);
            var offset = ranges.Next(-1450,1451);
            var stretch = ranges.NextDouble()*.65 + 1.15;
            var peaks = Enumerable.Range(0, innerCount).Select(i =>
            {
                var angle = (i + random.NextDouble() * .65) * Math.Tau / innerCount;
                var radius = layout == 0 ? random.Next(4050, 6650) : random.Next(2150, 8400);
                return (X: (int)(Math.Sin(angle) * radius), Z: (int)(Math.Cos(angle) * radius),
                    Radius: random.Next(1800, 3350), Height: random.Next(850, 2750));
            }).Concat(Enumerable.Range(0,12).Select(i =>
            {
                var angle = (i+outskirts.NextDouble()*.5)*Math.Tau/12;
                var radius = outskirts.Next(9000,12000);
                return (X:(int)(Math.Sin(angle)*radius),Z:(int)(Math.Cos(angle)*radius),Radius:outskirts.Next(2200,4000),Height:outskirts.Next(700,2100));
            })).ToArray();
            for (var iz = 0; iz <= Cells; iz++)
            {
                yield return iz;
                for (var ix = 0; ix <= Cells; ix++)
                {
                    var x = ix * Cell - Limit;
                    var z = iz * Cell - Limit;
                    var height = 0d;
                    var across = layout == 0 ? x : (x*basinX+z*basinZ-offset)*stretch;
                    var along = layout == 0 ? z : (z*basinX-x*basinZ)/stretch;
                    foreach (var peak in peaks)
                    {
                        var dx = across - peak.X;
                        var dz = along - peak.Z;
                        var weight = Math.Max(0, 1d - (dx * dx + dz * dz) / (double)(peak.Radius * peak.Radius));
                        height += peak.Height * weight * weight;
                    }
                    var relief = SurfaceNoise.Sample(seed, x / 690f, z / 690f) * 26
                        + SurfaceNoise.Sample(~seed, x / 260f, z / 260f) * 10;
                    height += relief * (1 + Math.Min(height / 1600, 1));
                    height *= SurfaceNoise.Fade(Math.Clamp(((float)Track.Clearance(new(x,z)) - 280) / 850f, 0, 1));
                    foreach (var site in sites)
                    {
                        if (site.IsRailcar) continue;
                        var b = site.Bounds;
                        var distance = Math.Max(Math.Max(b.Left - x, x - b.Right), Math.Max(b.Back - z, z - b.Front));
                        height *= SurfaceNoise.Fade(Math.Clamp((distance - 180) / 700f, 0, 1));
                    }
                    _heights[ix, iz] = River.Bed(x, z, Sky.Height(x * .01f, z * .01f, (float)height * .01f) * 100);
                }
            }
            Forest = new(this,seed);
            if (layout >= DefenseLayoutVersion) Defense = new(this, seed);
            Airspace = new(this);
        }
    }

    public int Corner(int x, int z) => _heights[x, z];

    public double GroundHeight(GroundPoint point)
    {
        var x = Math.Clamp(point.X + Limit, 0, Limit * 2);
        var z = Math.Clamp(point.Z + Limit, 0, Limit * 2);
        var ix = Math.Min(x / Cell, Cells - 1);
        var iz = Math.Min(z / Cell, Cells - 1);
        var u = x / (double)Cell - ix;
        var v = z / (double)Cell - iz;
        var a = Corner(ix, iz);
        var b = Corner(ix + 1, iz);
        var c = Corner(ix, iz + 1);
        var d = Corner(ix + 1, iz + 1);
        return u + v <= 1 ? a + u * (b - a) + v * (c - a) : d + (1 - u) * (c - d) + (1 - v) * (b - d);
    }

    public double WalkingHeight(GroundPoint point)
    {
        foreach (var site in Shelters)
        {
            if (site.Bounds.Contains(point)) return site.FloorHeight;
            if (!site.IsRailcar) continue;
            var dx = point.X - site.Bounds.Right;
            if (dx is >= 0 and < 95 && Math.Abs(point.Z - site.Center.Z) <= 75) return site.FloorHeight * (1 - dx / 95d);
        }
        return GroundHeight(point);
    }

    public double ItemSupportHeight(GroundPoint point)
    {
        foreach (var site in Shelters)
        {
            if (site.Bounds.Contains(point)) return site.FloorHeight;
            var dx = point.X - site.Bounds.Right;
            if (site.IsRailcar && dx is > 0 and <= 95 && Math.Abs(point.Z - site.Center.Z) <= 75)
                return site.FloorHeight * (5 - Math.Ceiling(dx * 4 / 95d)) / 4;
        }
        return Math.Max(GroundHeight(point), Track.SupportHeight(point));
    }

    public bool OpenGround(GroundPoint point, int margin) => River.BankDistance(point) > margin && !Shelters.Any(s => s.Bounds.Contains(point, margin));

    internal static readonly Footprint Boiler = new(-98, 225, 98, 580);

    public bool AtLocomotive(GroundPoint point)
    {
        const int reach = 140;
        return (Boiler.DistanceSquared(point) <= reach * reach || Shelters[0].Bounds.DistanceSquared(point) <= reach * reach)
            && !Shelters[1].Bounds.Contains(point);
    }

    public bool CanStand(GroundPoint point, int margin = 22)
    {
        if (Boiler.Contains(point, margin)) return false;
        foreach (var site in Shelters)
            if (site.Bounds.Contains(point, margin) && site.Walls.Any(w => w.Contains(point, margin))) return false;
        return !Forest.Blocks(point,margin);
    }

    public GroundPoint ClearTrunk(GroundPoint point)
    {
        if (Boiler.Contains(point,22))
            point=point with { X=point.X<0 ? Boiler.Left-23 : Boiler.Right+23 };
        if (!Forest.Blocks(point,22)) return point;
        for (var radius = 24; radius <= 120; radius += 12)
        for (var i = 0; i < 8; i++)
        {
            var angle = i*Math.Tau/8;
            var candidate = point.Offset(radius*Math.Cos(angle),radius*Math.Sin(angle));
            if (CanStand(candidate)) return candidate;
        }
        return point;
    }

    public GroundPoint Move(GroundPoint from, double dx, double dz)
    {
        var steps = Math.Max(1, (int)Math.Ceiling(Math.Max(Math.Abs(dx), Math.Abs(dz)) / 18));
        var point = from;
        for (var i = 1; i <= steps; i++)
        {
            var stepX = Math.Round(dx * i / steps) - Math.Round(dx * (i - 1) / steps);
            var stepZ = Math.Round(dz * i / steps) - Math.Round(dz * (i - 1) / steps);
            var next = point.Offset(stepX, stepZ);
            var x = new GroundPoint(next.X, point.Z);
            if (CanStand(x)) point = x;
            var z = new GroundPoint(point.X, next.Z);
            if (CanStand(z)) point = z;
        }
        return point;
    }
}
