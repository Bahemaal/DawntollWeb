using Dawntoll.Core.Simulation.Defense;
using Dawntoll.Core.World;
using Dawntoll.Core.Simulation.Voyages;
using System.Text.Json.Serialization;

using Dawntoll.Core.Simulation;

namespace Dawntoll.Core.Simulation.Game;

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
