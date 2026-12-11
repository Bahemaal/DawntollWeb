using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.Simulation;

namespace Dawntoll.Core.World.Defense;

public sealed class RoofSite(int id, Shelter shelter)
{
    public const int Facing = 180;
    public int Id { get; } = id;
    public Shelter Shelter { get; } = shelter;
    public int Height { get; } = shelter.WallHeight + shelter.RoofRise + 12;
    public int AwningHeight { get; } = (shelter.WallHeight + shelter.RoofRise) / 2;
    public Footprint Deck { get; } = new(shelter.Bounds.Left + 26, shelter.Bounds.Back + 26,
        shelter.Bounds.Right - 26, shelter.Bounds.Front - 26);
    public Footprint Awning => new(EscapeLane - 95, Shelter.Bounds.Front - 8,
        EscapeLane + 95, Shelter.Bounds.Front + 152);
    public GroundPoint Ladder { get; } = shelter.Center.Offset(-95, 55);
    public GroundPoint Cannon { get; } = new(shelter.Center.X, shelter.Bounds.Back + 80);
    public GroundPoint Seat => Cannon.Offset(0, 62);
    private int EscapeLane => (Shelter.Center.X + Shelter.Bounds.Right) / 2;
    public GroundPoint RoofEdge => new(EscapeLane, Shelter.Bounds.Front - 34);
    public GroundPoint AwningLanding => new(EscapeLane, Shelter.Bounds.Front + 68);
    public GroundPoint Escape => new(EscapeLane, Shelter.Bounds.Front + 114);
    public GroundPoint GroundLanding => new(EscapeLane, Shelter.Bounds.Front + 214);

    internal GroundPoint OnDeck(GroundPoint point) => new(Math.Clamp(point.X, Deck.Left, Deck.Right),
        Math.Clamp(point.Z, Deck.Back, Deck.Front));

    internal GroundPoint OnAwning(GroundPoint point) => new(Math.Clamp(point.X, Awning.Left + 20, Awning.Right - 20),
        Math.Clamp(point.Z, Awning.Back + 42, Awning.Front - 20));
}
