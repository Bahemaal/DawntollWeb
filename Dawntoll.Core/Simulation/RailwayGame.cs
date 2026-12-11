using Dawntoll.Core.Simulation.Defense;
using Dawntoll.Core.World;
using Dawntoll.Core.Simulation.Voyages;
using System.Text.Json.Serialization;

namespace Dawntoll.Core.Simulation;

public readonly record struct GroundPoint(int X, int Z)
{
    public int DistanceSquared(GroundPoint other) => (X - other.X) * (X - other.X) + (Z - other.Z) * (Z - other.Z);
    public GroundPoint Offset(double x, double z) => new(Math.Clamp(X + (int)Math.Round(x), -ValleyMap.Limit, ValleyMap.Limit), Math.Clamp(Z + (int)Math.Round(z), -ValleyMap.Limit, ValleyMap.Limit));
}

public sealed record HuntTarget(int Id, bool IsWalker);
public sealed record PlayerState(int Id, GroundPoint Position, int Heading = 0, int Health = 3, int LastHitTick = 0, int LastSwingTick = 0, int Lift = 0, int VerticalSpeed = 0, HuntTarget? Quarry = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? SwingItem = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RoofRoute? Roof = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int DressingReadyTick = 0);
public sealed record WalkerAttack(int TargetId, int ImpactTick);
public sealed record Walker(int Id, GroundPoint Position, int Health, int Heading = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int HitTick = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int PushX = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int PushZ = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool BarbedWire = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WalkerAttack? Attack = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RoofRoute? Roof = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Lift = 0);
public sealed record ItemFlight(int Elevation, int SpeedX, int SpeedZ, int Rise);
public sealed record Supply(int Id, GroundPoint Position, bool Available, ItemKind Kind = ItemKind.Part, int Carrier = 0, bool Stowed = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ItemFlight? Flight = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int FittedAt = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Dirt = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Quantity = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int RoofSurface = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int NoiseTick = 0);
public sealed record PlayerOrder(int Forward, int Side, int Heading, bool Use, bool Attack, bool Sprint = false, bool Drop = false, bool Jump = false, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Pitch = 0);
public sealed record WorldFrame(int Tick, int Repaired, bool Departed, PlayerState[] Players, Walker[] Walkers, Supply[] Supplies, int Seed = 0, FallenBody[]? Bodies = null, int Layout = 0, ValleyLife? Life = null, DefenseState? Defense = null, RoofCannon[]? Cannons = null, Voyage Voyage = default);
public sealed record WorldDelta(int Tick, int Repaired, bool Departed, PlayerState[] Players, Walker[] Walkers, Supply[] Supplies, int[]? Checks, FallenBody[]? Bodies = null, ValleyLife? Life = null, DefenseState? Defense = null, RoofCannon[]? Cannons = null, Voyage? Voyage = null);

public sealed class RailwayGame
{
    public const int WalkerCount = WalkerPopulation.Count;
    public const int RepairCost = 4;
    public const int SunriseTick = 2400;
    public const int RespawnTicks = 30;
    public const int DressingTicks = 12;
    public const int SwingContactTicks = 2;
    public const int SwingDurationTicks = 4;
    public const int WalkerWindupTicks = 3;
    public const int WalkerReach = 150;
    public const int PlayerReach = WalkerReach * 6 / 5;
    public const int BarbedWindupTicks = 4;
    private const int HitProtectionTicks = 20;
    public static readonly GroundPoint Train = new(147, 352);
    private readonly Dictionary<int, PlayerOrder> _orders = [];
    private readonly Dictionary<int, string> _dogNames = [];
    public ValleyMap Map { get; private set; }
    public WorldFrame State { get; private set; }

    public RailwayGame(IEnumerable<int> players, int seed, int layout = ValleyMap.CurrentLayout) : this(players,seed,layout,new ValleyMap(seed,layout)) { }

    public RailwayGame(IEnumerable<int> players,int seed,int layout,ValleyMap map)
    {
        Map = map;
        var random = new Random(seed);
        var supplies = Enumerable.Range(0, 10).Select(i =>
        {
            GroundPoint point;
            do
            {
                var angle = (i + random.NextDouble()) * Math.Tau / 10;
                var radius = i<5 ? random.Next(900,4850) : random.Next(4100,9700);
                point = new((int)(Math.Sin(angle) * radius), (int)(Math.Cos(angle) * radius));
            } while (!Map.OpenGround(point, 220));
            return new Supply(i, Map.ClearTrunk(point), true);
        }).ToArray();
        var walkers = WalkerPopulation.Spawn(Map, supplies, seed);
        State = new(0, 0, false, players.Select((id, i) => new PlayerState(id, new(350 + i * 60, 940), Heading: 180)).ToArray(), walkers,
            WorldInventory.Stock(Map, supplies), seed, [], layout, ValleyLife.Spawn(Map, seed), DefenseState.Start(Map), RoofDefense.Spawn(Map));
    }

    public RailwayGame(WorldFrame frame)
    {
        Map = new(frame.Seed,frame.Layout);
        DefenseState.Sync(Map, frame.Defense);
        State = frame with {
            Voyage = frame.Departed && frame.Voyage == default ? new(0, 0, VoyagePhase.Victory, frame.Tick) : frame.Voyage,
            Players = frame.Players.Select(p => p.Roof == null ? p with { Position = Map.ClearTrunk(p.Position) } : p).ToArray(),
            Walkers = frame.Walkers.Select(w => w.Roof == null ? w with { Position = Map.ClearTrunk(w.Position) } : w).ToArray(),
            Supplies = frame.Supplies.Select(s => s.Available && !s.Stowed && s.RoofSurface == 0 ? s with { Position = Map.ClearTrunk(s.Position) } : s).ToArray()
        };
        SyncRepairs(State.Supplies);
    }

    public void Input(int id, PlayerOrder order)
    {
        if (!State.Voyage.Interactive || Math.Abs((long)order.Forward) > 100 || Math.Abs((long)order.Side) > 100 || order.Heading is < 0 or >= 360 || order.Pitch is < -60 or > 60 ||
            !State.Players.Any(p=>p.Id==id && p.Health>0)) return;
        if (_orders.TryGetValue(id, out var pending))
            order = order with { Use = pending.Use || order.Use, Attack = pending.Attack || order.Attack, Drop = pending.Drop || order.Drop, Jump = pending.Jump || order.Jump };
        _orders[id] = order;
    }

    internal void NameDog(int owner, DogNaming order)
    {
        var name = order.Name?.Trim();
        var animals = State.Life!.Animals;
        if (!ValleyLife.ValidDogName(name) || (uint)order.AnimalId >= (uint)animals.Length ||
            animals[order.AnimalId] is not { Health: > 0, Owner: not 0 } animal || animal.Owner != owner) return;
        _dogNames[animal.Id] = name!;
    }

    public WorldDelta Step()
    {
        var before = State;
        var voyage = before.Voyage;
        if (!voyage.Interactive)
        {
            var tick = before.Tick + (voyage.Phase == VoyagePhase.Lost ? 0 : 1);
            if (voyage.Phase == VoyagePhase.Boarding && tick - voyage.Since >= before.Players.Length * Voyage.BoardingTicks)
                voyage = voyage with { Phase = VoyagePhase.Travel, Since = tick };
            else if (voyage.Phase == VoyagePhase.Travel && tick - voyage.Since >= Voyage.TravelTicks)
                voyage = voyage with { Phase = VoyagePhase.Victory, Since = tick };
            else if (voyage.Phase == VoyagePhase.Victory && !voyage.FinalLevel && tick - voyage.Since >= Voyage.VictoryTicks)
            {
                voyage = new(voyage.Leg + 1, tick, VoyagePhase.Repair, tick);
                Arrive(voyage);
                return new(tick, 0, false, [], [], [], null, Voyage: voyage);
            }
            State = before with { Tick = tick, Voyage = voyage };
            return new(tick, before.Repaired, State.Departed, [], [], [], null, Voyage: voyage != before.Voyage ? voyage : null);
        }
        var delta = StepField();
        voyage = voyage.Evaluate(State);
        if (voyage.Phase == VoyagePhase.Hold && VoyagePopulation.Replenish(Map, State))
            delta = delta with { Walkers = State.Walkers.Except(before.Walkers).ToArray() };
        var departing = voyage.Cinematic;
        if (!voyage.Interactive)
        {
            if (State.Cannons is { } cannons)
            {
                var released = cannons.ToArray();
                RoofDefense.ReleaseOperators(released, State.Players, true);
                State = State with { Cannons = released };
                delta = delta with { Cannons = released };
            }
            if (State.Defense is { Jobs.Length: > 0 } defense)
            {
                var finished = defense with { Jobs = [] };
                State = State with { Defense = finished };
                delta = delta with { Defense = finished };
            }
            if (State.Life is { Drone.Pilot: not 0 } life)
            {
                var docked = life with { Drone = ValleyLife.Dock(life.Drone) };
                State = State with { Life = docked };
                delta = delta with { Life = docked };
            }
        }
        State = State with { Voyage = voyage, Departed = departing };
        return delta with { Departed = departing, Voyage = voyage != before.Voyage ? voyage : null };
    }

    private RailwayGame? _nextStation;
    private WalkerPursuit _pursuit=new();

    public void PrepareArrival(RailwayGame station)
    {
        if (station.State.Seed==Voyage.RouteSeed(State.Seed,4) && station.State.Layout==State.Layout &&
            State.Players.Select(p=>p.Id).SequenceEqual(station.State.Players.Select(p=>p.Id))) _nextStation=station;
    }

    private void Arrive(Voyage voyage)
    {
        var next = _nextStation ?? new RailwayGame(State.Players.Select(p => p.Id), Voyage.RouteSeed(State.Seed, 4), State.Layout);
        Map = next.Map;
        _nextStation=null;
        _pursuit=new();
        State = next.State with {
            Tick = voyage.Arrival, Voyage = voyage,
            Life = CompanionJourney.Arrive(Map, State.Life!, next.State.Life!)
        };
        _orders.Clear();
        _dogNames.Clear();
    }

    private WorldDelta StepField()
    {
        var previous = State;
        var players = previous.Players.ToArray();
        var walkers = previous.Walkers.ToArray();
        var supplies = previous.Supplies.ToArray();
        var animals = previous.Life!.Animals.ToArray();
        foreach (var (id, name) in _dogNames) animals[id] = animals[id] with { Name = name };
        _dogNames.Clear();
        var drone = previous.Life.Drone;
        var defense = previous.Defense;
        var cannons = previous.Cannons?.ToArray() ?? [];
        var repaired = previous.Repaired;
        var tick = previous.Tick + 1;
        var bodies = new List<FallenBody>(previous.Bodies ?? []);
        var steps = new List<FootSweep>();
        void Fall(int actor,GroundPoint p,int lift,int heading,GroundPoint striker)
        {
            var body=BodyDynamics.Create(bodies.Count,actor,tick,previous.Seed,p,((float)Map.WalkingHeight(p)+lift)*.01f,heading,new(p.X-striker.X,p.Z-striker.Z));
            bodies.Add(actor<0 ? body with { Wire=Array.Find(walkers,w=>w.Id==~actor)?.BarbedWire } : body);
        }
        void HitPlayer(PlayerState target, GroundPoint striker, int damage)
        {
            if (tick - target.LastHitTick < HitProtectionTicks) return;
            var health = Math.Max(0, target.Health - damage);
            players[Array.IndexOf(players, target)] = target with { Health = health, LastHitTick = tick, Quarry = health == 0 ? null : target.Quarry,
                SwingItem = health == 0 ? null : target.SwingItem, DressingReadyTick = 0 };
            if (health > 0) return;
            Fall(target.Id, target.Position, target.Lift, target.Heading, striker);
            _orders.Remove(target.Id);
            if (!RoofDefense.DropHeld(Map, target, supplies) && WorldInventory.Held(supplies, target.Id) is { } held)
                supplies[Array.IndexOf(supplies, held)] = held with { Position = target.Position, Carrier = 0, Available = true,
                    Flight = new((int)Map.WalkingHeight(target.Position) + target.Lift + 96, 0, 0, 0) };
        }
        void HitWalker(Walker target, int damage, GroundPoint striker)
        {
            var health = Math.Max(0, target.Health - damage);
            walkers[Array.IndexOf(walkers, target)] = target with { Health = health, HitTick = tick, Attack = null };
            if (health == 0) Fall(~target.Id, target.Position, target.Lift, target.Heading, striker);
        }
        WorldInventory.Advance(Map, supplies, tick);
        for (var i = 0; i < players.Length; i++)
        {
            var player = players[i];
            if (player.Health==0)
            {
                if (tick-player.LastHitTick>=RespawnTicks)
                {
                    var cars=Map.Shelters.Where(s=>s.Kind==ShelterKind.Coach).ToArray();
                    var random=new Random(unchecked(previous.Seed+tick*65537+player.Id));
                    var car=cars[random.Next(cars.Length)];
                    var spots=Enumerable.Range(-3,7).Select(row=>car.Center.Offset(25,row*50)).OrderBy(_=>random.Next());
                    var spot=spots.MaxBy(p=>Math.Min(6400,players.Where(other=>other.Health>0).Select(other=>other.Position.DistanceSquared(p)).DefaultIfEmpty(6400).Min()));
                    players[i]=player with { Health=3, Position=spot, LastHitTick=tick, Heading=90,Lift=0,VerticalSpeed=0,Roof=null };
                }
                continue;
            }
            if (!_orders.TryGetValue(player.Id, out var order))
            {
                if (player.Lift == 0 && player.SwingItem == null && player.Roof == null) continue;
                var operatorId = player.Id;
                var cannon = Array.Find(cannons, c => c.OperatorId == operatorId);
                order = new(0, 0, player.Heading, false, false, Pitch: cannon?.Pitch ?? 0);
            }
            if (drone.Pilot == player.Id)
            {
                drone = order.Use ? ValleyLife.Dock(drone) : ValleyLife.Fly(Map, drone, order);
                _orders[player.Id] = order.Use
                    ? new(0, 0, player.Heading, false, false)
                    : order with { Attack = false, Drop = false, Jump = false };
                continue;
            }
            var beforeRoofStep = player;
            if (RoofDefense.StepPlayer(Map, ref player, order, supplies, cannons, tick, walkers, HitWalker))
            {
                if (beforeRoofStep.Roof is { Travel: RoofTravel.Deck } && player.Roof == beforeRoofStep.Roof)
                    BodyDynamics.Feet(steps, Map, beforeRoofStep.Position, player.Position, player.Heading, tick, player.Id, player.Lift);
                players[i] = player;
                _orders[player.Id] = order with { Use = false, Drop = false, Attack = false, Jump = false };
                continue;
            }
            var angle = order.Heading * Math.PI / 180;
            var scale = (order.Sprint ? 78 : 45) / Math.Max(100, Math.Sqrt(order.Forward * order.Forward + order.Side * order.Side));
            var position = Map.Move(player.Position, (Math.Sin(angle) * order.Forward + Math.Cos(angle) * order.Side) * scale, (Math.Cos(angle) * order.Forward - Math.Sin(angle) * order.Side) * scale);
            BodyDynamics.Feet(steps,Map,player.Position,position,order.Heading,tick,player.Id,player.Lift);
            var verticalSpeed = order.Jump && player.Lift == 0 ? 46 : player.VerticalSpeed - 10;
            var lift = Math.Max(0, player.Lift + verticalSpeed);
            if (lift > 0 && Map.Shelters.FirstOrDefault(site => site.Bounds.Contains(position))?.Ceiling(position) is int ceiling && lift >= ceiling - 180)
            {
                lift = Math.Max(0,ceiling-180);
                verticalSpeed = 0;
            }
            player = player with { Position = position, Heading = order.Heading, Lift = lift, VerticalSpeed = lift == 0 ? 0 : verticalSpeed };
            if (order.Use && !order.Drop && WorldInventory.Held(supplies, player.Id) == null)
            {
                var item = WorldInventory.Nearby(Map, player, supplies, repaired).Item;
                var (action, animal) = new ValleyLife(animals, drone).Nearby(Map, player, item?.Position);
                switch (action)
                {
                    case FieldAction.Launch:
                        drone = ValleyLife.Launch(Map, drone, player, order.Heading);
                        _orders[player.Id] = new(0, 0, player.Heading, false, false);
                        break;
                    case FieldAction.Collect:
                        animals[animal!.Id] = animal with { Harvested = true };
                        WorldInventory.CollectMeat(supplies, player, animal);
                        break;
                    default:
                        WorldInventory.Handle(Map, player, supplies);
                        break;
                }
            }
            else if (order.Use || order.Drop)
            {
                if (order.Drop || !WorldInventory.TryWrapBat(Map, player, supplies, walkers, bodies))
                    WorldInventory.Handle(Map, player, supplies, order.Drop);
            }
            else if (order.Attack && player.SwingItem == null && player.DressingReadyTick == 0 &&
                !WorldInventory.ApplyHeld(Map, player, supplies, ref repaired, tick, players, walkers, animals, ref defense, previous.Voyage.RequiredParts))
            {
                if (WorldInventory.Held(supplies, player.Id) is { Kind: ItemKind.Dressing } && player.Health < 3)
                    player = player with { DressingReadyTick = tick + DressingTicks };
                else if (WorldInventory.Held(supplies, player.Id) is { Kind: ItemKind.Meat } meat)
                {
                    var (action, animal) = new ValleyLife(animals, drone).Nearby(Map, player, null, meat);
                    if (action == FieldAction.Tame)
                        animals[animal!.Id] = animal with { Owner = player.Id, Health = ValleyLife.DogHealth, LastHitTick = 0 };
                    else if (action == FieldAction.Heal)
                        animals[animal!.Id] = animal with { Health = Math.Min(ValleyLife.DogHealth, animal.Health + 2), SafeTicks = 0 };
                    if (action is FieldAction.Tame or FieldAction.Heal) WorldInventory.SpendMeat(supplies, meat);
                }
                else if (WorldInventory.SwingReady(player, tick) &&
                    WorldInventory.Held(supplies, player.Id) is { } held && WorldInventory.IsMeleeWeapon(held.Kind))
                    player = player with { LastSwingTick = tick, SwingItem = held.Id };
            }
            if (player.SwingItem is int swingItem)
            {
                if (drone.Pilot == player.Id || WorldInventory.Held(supplies, player.Id) is not { } weapon || weapon.Id != swingItem)
                    player = player with { SwingItem = null };
                else if (tick - player.LastSwingTick >= SwingContactTicks)
                {
                    player = WorldInventory.Hit(Map, player, weapon, supplies, walkers, tick, out var killed, animals) with { SwingItem = null };
                    if (killed != null) Fall(~killed.Id, killed.Position, killed.Lift, killed.Heading, player.Position);
                }
            }
            if ((order.Use || order.Drop || order.Attack || order.Jump) && drone.Pilot != player.Id)
                _orders[player.Id] = order with { Use = false, Drop = false, Attack = false, Jump = false };
            players[i] = player;
        }
        DefenseRules.Advance(Map, ref defense, supplies, players, walkers, animals, tick);
        AnimalBehavior.Advance(Map, animals, players, walkers, tick, HitWalker, (player, source) => HitPlayer(player, source, 1));
        var decoys = supplies.Where(s => s.NoiseTick > 0 && tick - s.NoiseTick < WorldInventory.ScrapNoiseTicks).ToArray();
        for (var i = 0; i < walkers.Length; i++)
        {
            var walker = walkers[i];
            if (walker.Health == 0) continue;
            if (RoofDefense.AdvanceWalker(Map, ref walker))
            {
                walkers[i] = walker;
                continue;
            }
            if (walker.PushX != 0 || walker.PushZ != 0)
            {
                walkers[i] = walker with { Position = Map.Move(walker.Position, walker.PushX, walker.PushZ),
                    PushX = walker.PushX / 2, PushZ = walker.PushZ / 2 };
                continue;
            }
            var target = players.Where(p=>p.Health>0).MinBy(p => p.Position.DistanceSquared(walker.Position));
            var alarm = repaired >= previous.Voyage.RequiredParts;
            var decoy = walker.Roof==null ? decoys.Where(s => s.Position.DistanceSquared(walker.Position) <= WorldInventory.ScrapNoiseRadius * WorldInventory.ScrapNoiseRadius)
                .MinBy(s => s.Position.DistanceSquared(walker.Position)) : null;
            if (decoy==null && target is { Roof: null, Lift: < 95 } && walker.Roof == null && tick-target.LastHitTick >= HitProtectionTicks &&
                CrossesWalker(walker.Position,previous.Players[Array.IndexOf(players,target)].Position,target.Position))
            {
                HitPlayer(target,walker.Position,walker.BarbedWire ? 2 : 1);
                walkers[i]=walker with { Heading=HeadingBetween(walker.Position,target.Position), Attack=null };
                continue;
            }
            if (DefenseRules.ResolveWalkerAttack(Map, ref defense, ref walker, tick))
            {
                walkers[i] = walker;
                continue;
            }
            if (walker.Attack is { } attack && (decoy != null || !alarm || attack.TargetId == target?.Id))
            {
                var victim = Array.Find(players, p => p.Id == attack.TargetId && p.Health > 0);
                if (victim is { Roof: null } && walker.Roof == null)
                {
                    var gap = Math.Sqrt(walker.Position.DistanceSquared(victim.Position));
                    var advance = Math.Clamp(gap-55,0,walker.BarbedWire ? 12 : 16)/Math.Max(1,gap);
                    walker=walker with { Heading=HeadingBetween(walker.Position,victim.Position), Position=Map.Move(walker.Position,
                        (victim.Position.X-walker.Position.X)*advance,(victim.Position.Z-walker.Position.Z)*advance) };
                }
                walkers[i] = walker with { Attack = tick < attack.ImpactTick ? attack : null };
                if (tick >= attack.ImpactTick && victim != null && WalkerCanReach(walker, victim))
                    HitPlayer(victim, walker.Position, walker.BarbedWire ? 2 : 1);
                continue;
            }
            if (walker.Attack != null) walkers[i]=walker=walker with { Attack=null };
            var distance = target == null ? double.PositiveInfinity : Math.Sqrt(target.Position.DistanceSquared(walker.Position));
            var animal = alarm || decoy != null ? null : animals.Where(a => a.Health > 0 && (a.Owner != 0 || a.Kind == AnimalKind.Bear))
                .MinBy(a => a.Position.DistanceSquared(walker.Position));
            var animalDistance = animal == null ? double.PositiveInfinity : Math.Sqrt(animal.Position.DistanceSquared(walker.Position));
            var huntAnimal = walker.Roof == null && animal != null && animalDistance <= 810 && animalDistance <= distance;
            if (huntAnimal && WorldInventory.Reachable(Map, walker.Position, animal!.Position, 95))
            {
                var hitCooldown = animal.Owner != 0 ? 35 : 14;
                if (animal.LastHitTick == 0 || tick - animal.LastHitTick >= hitCooldown)
                    animals[animal.Id] = animal with { Health = Math.Max(0, animal.Health - (walker.BarbedWire ? 2 : 1)), LastHitTick = tick, SafeTicks = 0 };
                continue;
            }
            if (decoy == null && !huntAnimal && target != null && WalkerCanReach(walker, target))
            {
                if (tick - target.LastHitTick >= HitProtectionTicks)
                {
                    var windup = walker.BarbedWire ? BarbedWindupTicks : WalkerWindupTicks;
                    walkers[i] = walker with { Heading = HeadingBetween(walker.Position, target.Position), Attack = new(target.Id, tick + windup) };
                    continue;
                }
                if (distance<=55) continue;
            }
            var beforeRoofPursuit = walker;
            if (decoy==null && RoofDefense.Pursue(Map, ref walker, target, walkers))
            {
                if (beforeRoofPursuit.Roof is { Travel: RoofTravel.Deck } && walker.Roof == beforeRoofPursuit.Roof)
                    BodyDynamics.Feet(steps, Map, beforeRoofPursuit.Position, walker.Position, walker.Heading, tick, ~walker.Id, walker.Lift);
                walkers[i] = walker;
                continue;
            }
            var destination = decoy?.Position ?? (huntAnimal ? animal!.Position : RoofDefense.PursuitPoint(Map, target, target?.Position ?? walker.Position));
            var speed = walker.BarbedWire ? 12 : 16;
            if (decoy == null && !alarm && !huntAnimal && distance > 2100)
            {
                var phase = (tick / 90 + walker.Id) * 1.91 + (previous.Seed % 97);
                destination = WalkerPopulation.Patrol(Map, supplies, walker.Id).Offset(240 * Math.Sin(phase), 240 * Math.Cos(phase));
                speed = walker.BarbedWire ? 4 : 5;
            }
            else if (!huntAnimal && target != null)
            {
                destination = DefenseRules.RouteWalker(Map, defense, walker, target with { Position = destination }, tick, out var barricadeAttack);
                if (barricadeAttack != null)
                {
                    walkers[i] = walker with { Attack = barricadeAttack, Heading = HeadingBetween(walker.Position, destination) };
                    continue;
                }
            }
            var dx = destination.X - walker.Position.X;
            var dz = destination.Z - walker.Position.Z;
            var stride = speed / Math.Max(speed, Math.Sqrt(dx * dx + dz * dz));
            var next = alarm || decoy != null ? _pursuit.Move(Map,walker,destination,speed,tick) : Map.Move(walker.Position, dx * stride, dz * stride);
            if (next != walker.Position)
            {
                walkers[i] = walker with { Position = next, Heading = HeadingBetween(walker.Position, next) };
                BodyDynamics.Feet(steps,Map,walker.Position,next,walkers[i].Heading,tick,~walker.Id,0);
            }
        }
        for (var i = 0; i < players.Length; i++)
        {
            var player = players[i];
            if (player.DressingReadyTick == 0) continue;
            if (player.Health == 0 || drone.Pilot == player.Id ||
                player.Roof is { Travel: not (RoofTravel.Deck or RoofTravel.Awning) } ||
                WorldInventory.Held(supplies, player.Id) is not { Kind: ItemKind.Dressing } dressing)
                players[i] = player with { DressingReadyTick = 0 };
            else if (tick >= player.DressingReadyTick)
            {
                supplies[Array.IndexOf(supplies, dressing)] = dressing with { Carrier = 0 };
                players[i] = player with { Health = Math.Min(3, player.Health + 1), DressingReadyTick = 0 };
            }
        }
        var changed=new List<FallenBody>();
        for(var i=0;i<bodies.Count;i++)
        {
            var body=bodies[i];
            bodies[i]=BodyDynamics.Step(body,Map,previous.Seed,steps);
            if(previous.Bodies==null || i>=previous.Bodies.Length || !ReferenceEquals(previous.Bodies[i],bodies[i])) changed.Add(bodies[i]);
        }
        if (drone.Pilot != 0 && players.Any(p => p.Id == drone.Pilot && p.Health == 0))
            drone = ValleyLife.Dock(drone);
        RoofDefense.ReleaseOperators(cannons, players, false);
        var life = new ValleyLife(animals, drone);
        State = new(tick, repaired, false, players, walkers, supplies, previous.Seed, bodies.ToArray(), previous.Layout, life, defense, cannons, previous.Voyage);
        var verify = tick % 30 == 0;
        return new(tick, repaired, State.Departed, verify ? players : players.Except(previous.Players).ToArray(),
            verify ? walkers : walkers.Except(previous.Walkers).ToArray(), supplies.Except(previous.Supplies).ToArray(),
            verify ? Checks(State) : null,changed.Count==0 ? null : changed.ToArray(),
            verify || drone != previous.Life.Drone || !animals.SequenceEqual(previous.Life.Animals) ? life : null,
            verify || defense != previous.Defense ? defense : null,
            cannons.Length > 0 && (verify || !cannons.SequenceEqual(previous.Cannons!)) ? cannons : null);
    }

    private bool WalkerCanReach(Walker walker, PlayerState player) =>
        RoofDefense.CanReach(Map, walker, player, WalkerReach);

    private bool CrossesWalker(GroundPoint walker, GroundPoint from, GroundPoint to)
    {
        if (from==to || from.DistanceSquared(to)>100*100 || from.DistanceSquared(walker)>WalkerReach*WalkerReach) return false;
        var dx=to.X-from.X;
        var dz=to.Z-from.Z;
        var fraction=Math.Clamp(((walker.X-from.X)*dx+(walker.Z-from.Z)*dz)/(double)from.DistanceSquared(to),0,1);
        return fraction>0 && WorldInventory.Reachable(Map,walker,from.Offset(fraction*dx,fraction*dz),42);
    }

    private static int HeadingBetween(GroundPoint from, GroundPoint to) =>
        ((int)Math.Round(Math.Atan2(to.X - from.X, to.Z - from.Z) * 180 / Math.PI) + 360) % 360;

    public static int[] Checks(WorldFrame frame) => frame.Supplies.GroupBy(s => s.Id / 4).OrderBy(g => g.Key)
        .Select(group => unchecked((int)group.Sum(s => (1L + s.Id) * ((s.Available ? 1 : 0) + 3 * s.Position.X + 7 * s.Position.Z + 13 * s.Carrier + 17 * (int)s.Kind + (s.Stowed ? 23 : 0) + 47L*s.Dirt + 43L*s.FittedAt + 53L*s.Quantity + 61L*s.RoofSurface + 59L*s.NoiseTick + (s.Flight is { } f ? 29*f.Elevation+31*f.SpeedX+37*f.SpeedZ+41*f.Rise : 0))))).ToArray();

    private void SyncRepairs(Supply[] supplies)
    {
        if (Map.Defense != null) return;
        foreach (var item in supplies.Where(s=>s.Kind==ItemKind.WallSection))
        {
            var repair = Map.Repairs[item.Id-WorldInventory.RackItemCount];
            repair.Site.SetRepair(repair.Bounds,item.FittedAt>0);
        }
    }

    public void RepairRegions(Supply[] supplies)
    {
        State = State with { Supplies = Merge(State.Supplies, supplies, s => s.Id) };
        SyncRepairs(supplies);
    }

    public bool Apply(WorldDelta delta)
    {
        if (delta.Tick != State.Tick + 1) return false;
        if (delta.Voyage is { } arrival && arrival.Leg == State.Voyage.Leg + 1 && arrival.Arrival == delta.Tick &&
            arrival.Phase == VoyagePhase.Repair && State.Voyage.Phase == VoyagePhase.Victory)
        {
            Arrive(arrival);
            return true;
        }
        var bodies=State.Bodies ?? [];
        if(delta.Bodies is { Length:>0 } changed)
        {
            var merged=new List<FallenBody>(bodies);
            foreach(var body in changed)
            {
                if(!ValidBody(body) || body.Id>merged.Count) return false;
                if(body.Id==merged.Count) merged.Add(body); else merged[body.Id]=body;
            }
            bodies=merged.ToArray();
        }
        var players = Merge(State.Players, delta.Players, p => p.Id);
        var walkers = Merge(State.Walkers, delta.Walkers, w => w.Id);
        var supplies = Merge(State.Supplies, delta.Supplies, s => s.Id);
        var defense = delta.Defense ?? State.Defense;
        var cannons = delta.Cannons ?? State.Cannons;
        if (delta.Life is { } life && !ValleyLife.Valid(life, players, delta.Tick)) return false;
        if (!DefenseState.Valid(defense, State.Layout, delta.Tick, players, supplies)) return false;
        if (!RoofDefense.Valid(Map, cannons, players, walkers, delta.Tick, supplies)) return false;
        State = new(delta.Tick, delta.Repaired, delta.Departed, players,
            walkers, supplies, State.Seed, bodies, State.Layout, delta.Life ?? State.Life, defense, cannons, delta.Voyage ?? State.Voyage);
        SyncRepairs(delta.Supplies);
        if (delta.Defense != null) DefenseState.Sync(Map, defense);
        return delta.Checks == null || Checks(State).SequenceEqual(delta.Checks);
    }

    internal static bool ValidBody(FallenBody? body) => body is {Id:>=0, Born:>=0, Pose.Length:FallenBody.JointCount*6}
        && (body.Velocity==null || body.Velocity.Length==FallenBody.JointCount*6);

    private static T[] Merge<T>(T[] current, T[] changed, Func<T, int> id) where T : class =>
        current.Select(item => changed.FirstOrDefault(next => id(next) == id(item)) ?? item).ToArray();
}
