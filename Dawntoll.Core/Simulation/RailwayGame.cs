using Dawntoll.Core.World;
using System.Numerics;
using System.Text.Json.Serialization;

namespace Dawntoll.Core.Simulation;

public readonly record struct GroundPoint(int X, int Z)
{
    public int DistanceSquared(GroundPoint other) => (X - other.X) * (X - other.X) + (Z - other.Z) * (Z - other.Z);
    public GroundPoint Offset(double x, double z) => new(Math.Clamp(X + (int)Math.Round(x), -ValleyMap.Limit, ValleyMap.Limit), Math.Clamp(Z + (int)Math.Round(z), -ValleyMap.Limit, ValleyMap.Limit));
}

public sealed record PlayerState(int Id, GroundPoint Position, int Heading = 0, [property: JsonPropertyName("cargo"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int LegacyCargo = 0, int Health = 3, int LastHitTick = 0, int LastSwingTick = 0, int Lift = 0, int VerticalSpeed = 0);
public sealed record Walker(int Id, GroundPoint Position, int Health, int Heading = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int HitTick = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int PushX = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int PushZ = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool BarbedWire = false);
public sealed record ItemFlight(int Elevation, int SpeedX, int SpeedZ, int Rise);
public sealed record Supply(int Id, GroundPoint Position, bool Available, ItemKind Kind = ItemKind.Part, int Carrier = 0, bool Stowed = false, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ItemFlight? Flight = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int FittedAt = 0, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Dirt = 0);
public sealed record PlayerOrder(int Forward, int Side, int Heading, bool Use, bool Attack, bool Sprint = false, bool Drop = false, bool Jump = false);
public sealed record WorldFrame(int Tick, int Repaired, bool Departed, PlayerState[] Players, Walker[] Walkers, Supply[] Supplies, int Seed = 0, FallenBody[]? Bodies = null, int Layout = 0);
public sealed record WorldDelta(int Tick, int Repaired, bool Departed, PlayerState[] Players, Walker[] Walkers, Supply[] Supplies, int[]? Checks, FallenBody[]? Bodies = null);

public sealed class RailwayGame
{
    public const int WalkerCount = WalkerPopulation.Count;
    public const int RepairCost = 4;
    public const int SunriseTick = 1200;
    public const int RespawnTicks = 30;
    public static readonly GroundPoint Train = new(0, 310);
    private readonly Dictionary<int, PlayerOrder> _orders = [];
    public ValleyMap Map { get; }
    public WorldFrame State { get; private set; }

    public RailwayGame(IEnumerable<int> players, int seed, int layout = ValleyMap.CurrentLayout)
    {
        Map = new(seed,layout);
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
        State = new(0, 0, false, players.Select((id, i) => new PlayerState(id, new(350 + i * 60, 940), Heading: 180)).ToArray(), walkers, WorldInventory.Stock(Map, supplies), seed, [], layout);
    }

    public RailwayGame(WorldFrame frame)
    {
        Map = new(frame.Seed,frame.Layout);
        State = frame with {
            Players = frame.Players.Select(p => p with { Position = Map.ClearTrunk(p.Position) }).ToArray(),
            Walkers = frame.Walkers.Select(w => w with { Position = Map.ClearTrunk(w.Position) }).ToArray(),
            Supplies = frame.Supplies.Select(s => s.Available && !s.Stowed ? s with { Position = Map.ClearTrunk(s.Position) } : s).ToArray()
        };
        SyncRepairs(State.Supplies);
        if (State.Bodies==null)
            State=State with { Bodies=State.Walkers.Where(w=>w.Health==0).Select((w,i)=>BodyDynamics.Create(i,~w.Id,State.Tick,State.Seed,
                w.Position,(float)Map.WalkingHeight(w.Position)*.01f,w.Heading,Vector2.Zero)).ToArray() };
    }

    public void Input(int id, PlayerOrder order)
    {
        if (Math.Abs((long)order.Forward) > 100 || Math.Abs((long)order.Side) > 100 || order.Heading is < 0 or >= 360 ||
            !State.Players.Any(p=>p.Id==id && p.Health>0)) return;
        if (_orders.TryGetValue(id, out var pending))
            order = order with { Use = pending.Use || order.Use, Attack = pending.Attack || order.Attack, Drop = pending.Drop || order.Drop, Jump = pending.Jump || order.Jump };
        _orders[id] = order;
    }

    public WorldDelta Step()
    {
        var previous = State;
        var players = previous.Players.ToArray();
        var walkers = previous.Walkers.ToArray();
        var supplies = previous.Supplies.ToArray();
        var repaired = previous.Repaired;
        var tick = previous.Tick + 1;
        var bodies = new List<FallenBody>(previous.Bodies ?? []);
        var steps = new List<FootSweep>();
        void Fall(int actor,GroundPoint p,int lift,int heading,GroundPoint striker)
        {
            bodies.Add(BodyDynamics.Create(bodies.Count,actor,tick,previous.Seed,p,((float)Map.WalkingHeight(p)+lift)*.01f,heading,new(p.X-striker.X,p.Z-striker.Z)));
        }
        WorldInventory.Advance(Map,supplies);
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
                    players[i]=player with { Health=3, Position=spot, LastHitTick=tick, Heading=90,Lift=0,VerticalSpeed=0 };
                }
                continue;
            }
            if (!_orders.TryGetValue(player.Id, out var order))
            {
                if (player.Lift == 0) continue;
                order = new(0,0,player.Heading,false,false);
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
            if (order.Use || order.Drop)
            {
                if (order.Drop || !WorldInventory.TryWrapBat(Map, player, supplies, walkers, bodies))
                    WorldInventory.Handle(Map, player, supplies, order.Drop);
            }
            else if (order.Attack && !WorldInventory.ApplyHeld(Map,player,supplies,ref repaired,tick,players,walkers))
            {
                player = WorldInventory.Swing(Map,player,supplies,walkers,tick,out var killed);
                if(killed!=null) Fall(~killed.Id,killed.Position,0,killed.Heading,player.Position);
            }
            if (order.Use || order.Drop || order.Attack || order.Jump)
                _orders[player.Id] = order with { Use = false, Drop = false, Attack = false, Jump = false };
            players[i] = player;
        }
        for (var i = 0; i < walkers.Length; i++)
        {
            var walker = walkers[i];
            if (walker.Health == 0) continue;
            if (walker.PushX != 0 || walker.PushZ != 0)
            {
                walkers[i] = walker with { Position = Map.Move(walker.Position, walker.PushX, walker.PushZ),
                    PushX = walker.PushX / 2, PushZ = walker.PushZ / 2 };
                continue;
            }
            var target = players.Where(p=>p.Health>0).MinBy(p => p.Position.DistanceSquared(walker.Position));
            var distance = target == null ? double.PositiveInfinity : Math.Sqrt(target.Position.DistanceSquared(walker.Position));
            if (target is { Lift: < 95 } && distance <= 70 && Map.Move(walker.Position, target.Position.X - walker.Position.X, target.Position.Z - walker.Position.Z) == target.Position)
            {
                if (tick - target.LastHitTick >= 20)
                {
                    var damage = walker.BarbedWire ? 2 : 1;
                    var health = Math.Max(0, target.Health - damage);
                    players[Array.IndexOf(players,target)]=target with { Health=health,LastHitTick=tick };
                    if (health == 0)
                    {
                        Fall(target.Id,target.Position,target.Lift,target.Heading,walker.Position);
                        _orders.Remove(target.Id);
                        if(WorldInventory.Held(supplies,target.Id) is {} held)
                            supplies[Array.IndexOf(supplies,held)]=held with { Position=target.Position,Carrier=0,Available=true,
                                Flight=new((int)Map.WalkingHeight(target.Position)+target.Lift+96,0,0,0) };
                    }
                }
                continue;
            }
            var destination = target?.Position ?? walker.Position;
            var speed = walker.BarbedWire ? 12 : 16;
            if (distance > 2100)
            {
                var phase = (tick / 90 + walker.Id) * 1.91 + (previous.Seed % 97);
                destination = WalkerPopulation.Patrol(Map, supplies, walker.Id).Offset(240 * Math.Sin(phase), 240 * Math.Cos(phase));
                speed = walker.BarbedWire ? 4 : 5;
            }
            var dx = destination.X - walker.Position.X;
            var dz = destination.Z - walker.Position.Z;
            var stride = speed / Math.Max(speed, Math.Sqrt(dx * dx + dz * dz));
            var next = Map.Move(walker.Position, dx * stride, dz * stride);
            if (next != walker.Position)
            {
                var heading = (int)Math.Round(Math.Atan2(next.X - walker.Position.X, next.Z - walker.Position.Z) * 180 / Math.PI);
                walkers[i] = walker with { Position = next, Heading = (heading + 360) % 360 };
                BodyDynamics.Feet(steps,Map,walker.Position,next,walkers[i].Heading,tick,~walker.Id,0);
            }
        }
        var changed=new List<FallenBody>();
        for(var i=0;i<bodies.Count;i++)
        {
            var body=bodies[i];
            bodies[i]=BodyDynamics.Step(body,Map,previous.Seed,steps);
            if(body.Born==tick || !ReferenceEquals(body,bodies[i])) changed.Add(bodies[i]);
        }
        State = new(tick, repaired, repaired >= RepairCost && tick >= SunriseTick && players.All(p=>p.Health>0), players, walkers, supplies, previous.Seed, bodies.ToArray(), previous.Layout);
        var verify = tick % 30 == 0;
        return new(tick, repaired, State.Departed, verify ? players : players.Except(previous.Players).ToArray(),
            verify ? walkers : walkers.Except(previous.Walkers).ToArray(), supplies.Except(previous.Supplies).ToArray(),
            verify ? Checks(State) : null,changed.Count==0 ? null : changed.ToArray());
    }

    public static int[] Checks(WorldFrame frame) => frame.Supplies.GroupBy(s => s.Id / 4).OrderBy(g => g.Key)
        .Select(group => unchecked((int)group.Sum(s => (1L + s.Id) * ((s.Available ? 1 : 0) + 3 * s.Position.X + 7 * s.Position.Z + 13 * s.Carrier + 17 * (int)s.Kind + (s.Stowed ? 23 : 0) + 47L*s.Dirt + 43L*s.FittedAt + (s.Flight is { } f ? 29*f.Elevation+31*f.SpeedX+37*f.SpeedZ+41*f.Rise : 0))))).ToArray();

    private void SyncRepairs(Supply[] supplies)
    {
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
        State = new(delta.Tick, delta.Repaired, delta.Departed, Merge(State.Players, delta.Players, p => p.Id),
            Merge(State.Walkers, delta.Walkers, w => w.Id), Merge(State.Supplies, delta.Supplies, s => s.Id), State.Seed,bodies,State.Layout);
        SyncRepairs(delta.Supplies);
        return delta.Checks == null || Checks(State).SequenceEqual(delta.Checks);
    }

    internal static bool ValidBody(FallenBody? body) => body is {Id:>=0, Born:>=0, Pose.Length:FallenBody.JointCount*6}
        && (body.Velocity==null || body.Velocity.Length==FallenBody.JointCount*6);

    private static T[] Merge<T>(T[] current, T[] changed, Func<T, int> id) where T : class =>
        current.Select(item => changed.FirstOrDefault(next => id(next) == id(item)) ?? item).ToArray();
}
