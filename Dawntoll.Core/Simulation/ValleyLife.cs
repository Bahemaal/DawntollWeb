using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.World;
using Dawntoll.Core.World.Flight;
using System.Text.Json.Serialization;

namespace Dawntoll.Core.Simulation;

public enum AnimalKind { Hare, Wolf, Deer, Bear }

public enum FieldAction { None, Collect, Tame, Heal, Launch, PackFull }

public sealed record WildAnimal(int Id, AnimalKind Kind, GroundPoint Home, GroundPoint Position,
    int Heading, int Health, int Owner = 0, bool Harvested = false, string? Name = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int LastAttackTick = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int LastHitTick = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Speed = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int AlertUntil = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int SafeTicks = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WateringStop? Watering = null);

public sealed record DogNaming(int AnimalId, string Name);

public sealed record SurveyDrone(GroundPoint Pad, GroundPoint Position, int Elevation = 0,
    int Heading = 0, int Pilot = 0);

public sealed record ValleyLife(WildAnimal[] Animals, SurveyDrone Drone)
{
    internal const int AnimalCount = 18;
    public const int DogLimit = 3;
    public const int DogHealth = 5;
    public const int DogNameLimit = 24;
    public const int DroneStride = 110;
    internal const int MaxRations = AnimalCount * 6;
    private const int Reach = 195;
    private const int FlightCeiling = 6500;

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
        var camp = new GroundPoint(350, 940);
        bool Clear(GroundPoint p) => map.OpenGround(p, 100) && map.CanStand(p, 65) &&
            map.Track.Clearance(p) > 250 && p.DistanceSquared(camp) >= 3500 * 3500 &&
            !map.Shelters.Any(site => site.IsRailcar && site.Bounds.Contains(p, 3500));

        GroundPoint Place(bool bear)
        {
            for (var attempt = 0; attempt < 160; attempt++)
            {
                var heading = random.NextDouble() * Math.Tau;
                var distance = random.Next(bear ? 6000 : 3600, 10000);
                var point = camp.Offset(Math.Sin(heading) * distance, Math.Cos(heading) * distance);
                if (Clear(point) && map.GroundHeight(point) < 950) return point;
            }
            for (var z = -ValleyMap.Limit + 400; z < ValleyMap.Limit; z += 230)
                for (var x = -ValleyMap.Limit + 400; x < ValleyMap.Limit; x += 230)
                    if (Clear(new(x, z))) return new(x, z);
            throw new InvalidOperationException("No open wildlife habitat in the valley.");
        }

        var animals = new WildAnimal[AnimalCount];
        for (var i = 0; i < animals.Length; i++)
        {
            var kind = i switch
            {
                >= 16 => AnimalKind.Bear,
                >= 12 => AnimalKind.Deer,
                _ => i % 3 == 1 ? AnimalKind.Wolf : AnimalKind.Hare
            };
            var home = Place(kind == AnimalKind.Bear);
            animals[i] = new(i, kind, home, home, random.Next(360), HealthFor(kind));
        }
        var pad = map.ClearTrunk(map.Track.CableHatch.Offset(110 * map.Track.FeederSide, 0));
        return new(animals, new(pad, pad));
    }

    internal static bool Valid(ValleyLife life, PlayerState[] players, int tick) =>
        life.Animals is { Length: AnimalCount } &&
        life.Animals.Select((animal, index) =>
            animal != null && animal.Id == index && Enum.IsDefined(animal.Kind) &&
            animal.Heading is >= 0 and < 360 && animal.Health >= 0 && animal.Health <= (animal.Owner == 0 ? HealthFor(animal.Kind) : DogHealth) &&
            animal.LastAttackTick >= 0 && animal.LastAttackTick <= tick && animal.LastHitTick >= 0 && animal.LastHitTick <= tick &&
            animal.Speed is >= 0 and <= 85 && animal.AlertUntil >= 0 &&
            animal.SafeTicks is >= 0 and < AnimalBehavior.RecoveryInterval &&
            (animal.Watering == null || InBounds(animal.Watering.Shore) && animal.Watering.Expires > tick &&
                animal.Watering.Expires <= tick + 420 && animal.Watering.DrinkingSince >= 0 && animal.Watering.DrinkingSince <= tick) &&
            (animal.SafeTicks == 0 || animal.Owner != 0 && animal.Health is > 0 and < DogHealth) &&
            (!animal.Harvested || animal.Health == 0 && animal.Owner == 0) && InBounds(animal.Home) && InBounds(animal.Position) &&
            (animal.Owner == 0 ? animal.Name == null : animal.Kind == AnimalKind.Wolf && players.Any(p => p.Id == animal.Owner) &&
                (animal.Name == null || ValidDogName(animal.Name)))).All(valid => valid)
        && (life.Animals.Where(a => a.Owner != 0 && a.Health > 0).GroupBy(a => a.Owner).All(pack => pack.Count() <= DogLimit))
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
        drone with { Pilot = pilot.Id, Heading = heading, Elevation = map.Airspace.GroundClearance(drone.Pad) + 62 };

    internal static SurveyDrone Dock(SurveyDrone drone) => new(drone.Pad, drone.Pad);

    internal static SurveyDrone Fly(ValleyMap map, SurveyDrone drone, PlayerOrder order)
    {
        var yaw = order.Heading * Math.PI / 180;
        var pitch = order.Pitch * Math.PI / 180;
        var stride = DroneStride / Math.Max(100, Math.Sqrt(order.Forward * order.Forward + order.Side * order.Side));
        var forward = order.Forward * Math.Cos(pitch);
        var dx = (Math.Sin(yaw) * forward + Math.Cos(yaw) * order.Side) * stride;
        var dz = (Math.Cos(yaw) * forward - Math.Sin(yaw) * order.Side) * stride;
        var climb = (int)Math.Round(order.Forward * Math.Sin(pitch) * stride);
        var position = drone.Position;
        var height = drone.Elevation;
        var rotors = DroneAirspace.Rotors.At(yaw);
        var steps = Math.Max(1, (int)Math.Ceiling(Math.Max(Math.Abs(climb), Math.Max(Math.Abs(dx), Math.Abs(dz))) / 9));
        for (var i = 1; i <= steps; i++)
        {
            var sx = Math.Round(dx * i / steps) - Math.Round(dx * (i - 1) / steps);
            var sz = Math.Round(dz * i / steps) - Math.Round(dz * (i - 1) / steps);
            var sy = climb * i / steps - climb * (i - 1) / steps;
            if (sy != 0) TryMove(position, height + sy);
            if (sx != 0 && sz != 0 && TryMove(position.Offset(sx, sz), height)) continue;
            if (sx != 0) TryMove(position.Offset(sx, 0), height);
            if (sz != 0) TryMove(position.Offset(0, sz), height);
        }
        return drone with { Position = position, Elevation = height, Heading = order.Heading };

        bool TryMove(GroundPoint next, int y)
        {
            var clearance = map.Airspace.GroundClearance(next);
            y = Math.Max(clearance, Math.Min(y, FlightCeiling));
            if (y > FlightCeiling || clearance > height + 30 || !map.Airspace.Clear(next, y, rotors)) return false;
            position = next;
            height = y;
            return true;
        }
    }

    public static Supply? Scan(SurveyDrone drone, Supply[] supplies) =>
        supplies.Where(s => s.Kind == ItemKind.Part && s.Available && !s.Stowed &&
            s.Position.DistanceSquared(drone.Position) <= 2400 * 2400)
            .MinBy(s => s.Position.DistanceSquared(drone.Position));
}
