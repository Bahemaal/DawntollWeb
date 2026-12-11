using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.World.Defense;
using Dawntoll.Core.Simulation;
namespace Dawntoll.Core.World;

public enum ShelterKind { Coach, Engine, Cottage, Depot, SignalBox }

public readonly record struct Footprint(int Left, int Back, int Right, int Front)
{
    public int DistanceSquared(GroundPoint point) =>
        point.DistanceSquared(new(Math.Clamp(point.X, Left, Right), Math.Clamp(point.Z, Back, Front)));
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
    public ShelterShell Shell { get; private set; } = new(seed ^ center.X ^ (center.Z << 8), new(center.X - halfWidth, center.Z - halfDepth, center.X + halfWidth, center.Z + halfDepth), MakeWalls(kind, center, halfWidth, halfDepth), kind is ShelterKind.Coach or ShelterKind.Engine);
    private Footprint[]? _rebuilt;
    public Footprint[] Walls => _rebuilt ?? Shell.Walls;
    internal Footprint? FittedPanel => _rebuilt?[^1];
    public bool HasLintel => Shell.Panels.Any(panel => panel.Crown > 0 && panel.Bounds.Contains(Door, 76));
    internal void SetRepair(Footprint panel, bool fitted)
    {
        if (fitted && _rebuilt == null) _rebuilt = [.. Shell.Walls, panel];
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

    public bool HasRoof(GroundPoint p) => Bounds.Contains(p) && Array.Exists(Shell.Roof, r => r.Bounds.Contains(p));
    public float RoofUnderside(RoofBay panel, float x)
    {
        var span = (Bounds.Right - Bounds.Left) * .5f + 18;
        return WallHeight + (1 - Math.Abs(x - Center.X) / span) * Math.Max(4, RoofRise - panel.Sag * 100);
    }

    public int? Ceiling(GroundPoint p)
    {
        if (!Bounds.Contains(p)) return null;
        foreach (var panel in Shell.Roof)
        {
            if (!panel.Bounds.Contains(p)) continue;
            return (int)MathF.Floor(RoofUnderside(panel, p.X));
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

