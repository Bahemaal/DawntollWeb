using Dawntoll.Core.World;
using System.Text.Json.Serialization;

namespace Dawntoll.Core.Simulation;

public enum AnimalKind { Hare, Wolf, Deer, Bear }
public enum FieldAction { None, Collect, Tame, Heal, Launch, PackFull }

public sealed record WildAnimal(int Id, AnimalKind Kind, GroundPoint Home, GroundPoint Position,
    int Heading, int Health, int Owner = 0, bool Harvested = false, string? Name = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int LastAttackTick = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int LastHitTick = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Hunter = 0);

public sealed record DogNaming(int AnimalId, string Name);

public sealed record SurveyDrone(GroundPoint Pad, GroundPoint Position, int Elevation = 0,
    int Heading = 0, int Pilot = 0);

public sealed record ValleyLife(WildAnimal[] Animals, SurveyDrone Drone)
{
    private const int LegacyAnimalCount = 12;
    internal const int AnimalCount = 18;
    public const int DogLimit = 3;
    public const int DogHealth = 5;
    public const int DogNameLimit = 24;
    internal const int MaxRations = AnimalCount * 6;
    private const int Reach = 195;
    private const int FlightCeiling = 6500;
    public static readonly GroundPoint DronePad = new(350, 790);

    public static int HealthFor(AnimalKind kind) => kind switch
    {
        AnimalKind.Hare => 1,
        AnimalKind.Bear => 6,
        _ => 2
    };

    public static int MeatFor(AnimalKind kind) => kind switch
    {
        AnimalKind.Deer => 3,
        AnimalKind.Bear => 6,
        _ => 1
    };

    public static bool ValidDogName(string? name) =>
        name is { Length: > 0 and <= DogNameLimit } && !string.IsNullOrWhiteSpace(name) &&
        !name.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format);

    internal static ValleyLife Spawn(ValleyMap map, int seed)
    {
        var random = new Random(seed ^ 0x58CAD91);
        GroundPoint Place(GroundPoint center, int near, int far)
        {
            for (var attempt = 0; attempt < 160; attempt++)
            {
                var heading = random.NextDouble() * Math.Tau;
                var distance = random.Next(near, far);
                var point = center.Offset(Math.Sin(heading) * distance, Math.Cos(heading) * distance);
                if (Math.Abs(point.X) < ValleyMap.Limit - 250 && Math.Abs(point.Z) < ValleyMap.Limit - 250 &&
                    map.OpenGround(point, 100) && map.CanStand(point, 65) &&
                    map.Track.Clearance(point) > 160 && map.GroundHeight(point) < 850) return point;
            }
            return center;
        }

        var camp = new GroundPoint(350, 940);
        var animals = new WildAnimal[AnimalCount];
        for (var i = 0; i < animals.Length; i++)
        {
            var kind = i switch
            {
                >= 16 => AnimalKind.Bear,
                >= 12 => AnimalKind.Deer,
                _ => i % 3 == 1 ? AnimalKind.Wolf : AnimalKind.Hare
            };
            var (near, far) = i switch { < 4 => (700, 2600), 12 => (1200, 3600), >= 16 => (3800, 7200), _ => (2500, 9300) };
            var home = Place(camp, near, far);
            animals[i] = new(i, kind, home, home, random.Next(360), HealthFor(kind));
        }
        return new(animals, new(DronePad, DronePad));
    }

    internal static ValleyLife Restore(ValleyMap map, WorldFrame frame)
    {
        if (frame.Life is { Animals.Length: AnimalCount } current) return current;
        var fresh = Spawn(map, frame.Seed);
        if (frame.Life is not { Animals.Length: LegacyAnimalCount } prior) return fresh;
        var excess = prior.Animals.Where(a => a.Owner != 0 && a.Health > 0).GroupBy(a => a.Owner)
            .SelectMany(pack => pack.Skip(DogLimit)).Select(a => a.Id).ToHashSet();
        return fresh with { Animals = [..prior.Animals.Select(a => a.Owner == 0 || a.Health == 0 ? a :
            excess.Contains(a.Id) ? a with { Owner = 0, Name = null, Health = HealthFor(a.Kind) } : a with { Health = DogHealth }),
            ..fresh.Animals.Skip(LegacyAnimalCount)] };
    }

    internal static bool Valid(ValleyLife life, PlayerState[] players, int tick, bool legacy = false) =>
        (life.Animals is { Length: AnimalCount } || legacy && life.Animals is { Length: LegacyAnimalCount }) &&
        life.Animals.Select((animal, index) =>
            animal != null && animal.Id == index && Enum.IsDefined(animal.Kind) &&
            animal.Heading is >= 0 and < 360 && animal.Health >= 0 && animal.Health <= (animal.Owner == 0 ? HealthFor(animal.Kind) : DogHealth) &&
            animal.LastAttackTick >= 0 && animal.LastAttackTick <= tick && animal.LastHitTick >= 0 && animal.LastHitTick <= tick &&
            (animal.Hunter == 0 || players.Any(p => p.Id == animal.Hunter)) &&
            (!animal.Harvested || animal.Health == 0 && animal.Owner == 0) && InBounds(animal.Home) && InBounds(animal.Position) &&
            (animal.Owner == 0 ? animal.Name == null : animal.Kind == AnimalKind.Wolf && players.Any(p => p.Id == animal.Owner) &&
                (animal.Name == null || ValidDogName(animal.Name)))).All(valid => valid)
        && (legacy || life.Animals.Where(a => a.Owner != 0 && a.Health > 0).GroupBy(a => a.Owner).All(pack => pack.Count() <= DogLimit))
        && life.Drone is { Heading: >= 0 and < 360, Elevation: >= -1000 and <= FlightCeiling } drone &&
        InBounds(drone.Pad) && InBounds(drone.Position) &&
        (drone.Pilot == 0 ? drone.Position == drone.Pad : players.Any(p => p.Id == drone.Pilot && p.Health > 0));

    private static bool InBounds(GroundPoint p) => Math.Abs((long)p.X) <= ValleyMap.Limit && Math.Abs((long)p.Z) <= ValleyMap.Limit;

    public (FieldAction Action, WildAnimal? Animal) Nearby(ValleyMap map, PlayerState player, GroundPoint? item, Supply? held = null)
    {
        if (player.Lift > 60 || held is { Kind: not ItemKind.Meat }) return default;
        var distance = item?.DistanceSquared(player.Position) ?? int.MaxValue;
        var animal = Animals.Where(a => (held == null ? !a.Harvested && a.Health == 0 && a.Owner == 0 :
                a.Health > 0 && a.Kind == AnimalKind.Wolf && (a.Owner == 0 || a.Owner == player.Id && a.Health < DogHealth)) &&
                Faces(player, a.Position) && WorldInventory.Reachable(map, player.Position, a.Position, Reach))
            .MinBy(a => a.Position.DistanceSquared(player.Position));
        if (animal != null && animal.Position.DistanceSquared(player.Position) < distance)
            distance = animal.Position.DistanceSquared(player.Position);
        else animal = null;
        if (held == null && player.Lift == 0 && Drone.Pilot == 0 && Drone.Pad.DistanceSquared(player.Position) < distance &&
            WorldInventory.Reachable(map, player.Position, Drone.Pad, Reach))
            return (FieldAction.Launch, null);
        if (animal == null) return default;
        if (animal.Health == 0) return (FieldAction.Collect, animal);
        if (animal.Owner == player.Id) return (FieldAction.Heal, animal);
        return (Animals.Count(a => a.Owner == player.Id && a.Health > 0) < DogLimit ? FieldAction.Tame : FieldAction.PackFull, animal);
    }

    internal static bool Faces(PlayerState player, GroundPoint target)
    {
        var angle = player.Heading * Math.PI / 180;
        return (target.X - player.Position.X) * Math.Sin(angle) + (target.Z - player.Position.Z) * Math.Cos(angle) >= 0;
    }

    internal static SurveyDrone Launch(ValleyMap map, SurveyDrone drone, PlayerState pilot, int heading) =>
        drone with { Pilot = pilot.Id, Heading = heading, Elevation = Floor(map, drone.Pad) + 35 };

    internal static SurveyDrone Dock(SurveyDrone drone) => new(drone.Pad, drone.Pad);

    internal static SurveyDrone Fly(ValleyMap map, SurveyDrone drone, PlayerOrder order)
    {
        var yaw = order.Heading * Math.PI / 180;
        var pitch = order.Pitch * Math.PI / 180;
        var stride = 110 / Math.Max(100, Math.Sqrt(order.Forward * order.Forward + order.Side * order.Side));
        var forward = order.Forward * Math.Cos(pitch);
        var dx = (Math.Sin(yaw) * forward + Math.Cos(yaw) * order.Side) * stride;
        var dz = (Math.Cos(yaw) * forward - Math.Sin(yaw) * order.Side) * stride;
        var climb = (int)Math.Round(order.Forward * Math.Sin(pitch) * stride);
        var position = drone.Position;
        var height = drone.Elevation;
        var commanded = drone.Elevation + climb;
        const int steps = 7;
        for (var i = 1; i <= steps; i++)
        {
            var next = drone.Position.Offset(dx * i / steps, dz * i / steps);
            var floor = Floor(map, next);
            var elevation = Math.Max(floor, drone.Elevation + climb * i / steps);
            if (elevation > FlightCeiling || floor > height + 42) break;
            position = next;
            height = elevation;
        }
        return drone with { Position = position, Heading = order.Heading,
            Elevation = Math.Clamp(commanded, Floor(map, position), FlightCeiling) };
    }

    private static int Floor(ValleyMap map, GroundPoint point)
    {
        var height = Math.Max(map.GroundHeight(point), map.ItemSupportHeight(point)) + 35;
        foreach (var site in map.Shelters)
            if (site.Bounds.Contains(point, 25)) height = Math.Max(height, site.FloorHeight + site.WallHeight + 180);
        foreach (var tree in map.Forest.Trees)
            if (tree.Position.DistanceSquared(point) <= tree.Height * tree.Height / 12)
                height = Math.Max(height, map.GroundHeight(tree.Position) + tree.Height + 25);
        return (int)Math.Ceiling(height);
    }

    public static Supply? Scan(SurveyDrone drone, Supply[] supplies) =>
        supplies.Where(s => s.Kind == ItemKind.Part && s.Available && !s.Stowed &&
            s.Position.DistanceSquared(drone.Position) <= 2400 * 2400)
            .MinBy(s => s.Position.DistanceSquared(drone.Position));
}
