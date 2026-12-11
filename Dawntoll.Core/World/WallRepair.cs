using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.Simulation;
namespace Dawntoll.Core.World;

public sealed class WallRepair
{
    public const int Duration = 10;
    public const int Height = 68;
    public int Id { get; }
    public Shelter Site { get; }
    public Footprint Bounds { get; }
    public GroundPoint Socket { get; }
    public GroundPoint Fallen { get; }
    public bool Across => Bounds.Right - Bounds.Left > Bounds.Front - Bounds.Back;

    public WallRepair(Shelter site, int id)
    {
        Site = site;
        Id = id;
        var lost = site.Shell.Panels.Where(p => p.Sill == 0).ToArray();
        var panel = lost.OrderBy(p => p.Wear).ElementAt((int)((uint)(site.Center.X ^ site.Center.Z) % (uint)lost.Length));
        Bounds = panel.Bounds;
        Socket = new((Bounds.Left + Bounds.Right) / 2, (Bounds.Back + Bounds.Front) / 2);
        Fallen = Across ? Socket.Offset(0, Math.Sign(Socket.Z - site.Center.Z) * 160)
            : Socket.Offset(Math.Sign(Socket.X - site.Center.X) * 160, 0);
    }
}
