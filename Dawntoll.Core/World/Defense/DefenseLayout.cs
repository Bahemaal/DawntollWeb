using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.Simulation;

namespace Dawntoll.Core.World.Defense;

public sealed record DefenseSite(int Id, Shelter Shelter, GroundPoint Exit);

public sealed record DefenseSocket(int Id, int SiteId, Footprint Bounds)
{
    public GroundPoint Position => new((Bounds.Left + Bounds.Right) / 2, (Bounds.Back + Bounds.Front) / 2);
    public GroundPoint Inside => Position.Offset(0, 64);
    public GroundPoint Outside => Position.Offset(0, -64);
}

public sealed class DefenseLayout
{
    public const int SiteCount = 3;
    public const int SocketCount = SiteCount * 2;
    public const int LogCount = 8;
    public const int MachineCount = 9;
    public const int LooseBoardCount = 12;
    public DefenseSite[] Sites { get; }
    public DefenseSocket[] Sockets { get; }
    public GroundPoint Hammer { get; }
    public GroundPoint Axe { get; }
    public GroundPoint[] LooseBoards { get; }
    public GroundPoint[] Logs { get; }
    public GroundPoint[] Machines { get; }

    internal DefenseLayout(ValleyMap map, int seed)
    {
        var nearest = map.Shelters.Select((site, id) => new DefenseSite(id, site, site.Door))
            .Where(site => !site.Shelter.IsRailcar)
            .OrderBy(site => RailwayGame.Train.DistanceSquared(site.Shelter.Center)).ToArray();
        var random = new Random(seed ^ 0x2d7925);
        Sites = [nearest[0], nearest[2], nearest[4]];
        var sockets = new List<DefenseSocket>(SocketCount);
        foreach (var site in Sites)
            foreach (var bounds in site.Shelter.MakeDefensible())
                sockets.Add(new(sockets.Count, site.Id, bounds));
        Sockets = sockets.ToArray();

        GroundPoint Interior(Shelter shelter, int depth)
        {
            var spot = shelter.Center.Offset(0, depth);
            return map.CanStand(spot) ? spot : map.ClearTrunk(shelter.Center);
        }

        Hammer = Interior(nearest[random.Next(3)].Shelter, 40);
        var axeSite = nearest[random.Next(4, 6)].Shelter;
        Axe = Interior(axeSite, 110);
        var used = new List<GroundPoint>();

        GroundPoint Outside(GroundPoint anchor, int start)
        {
            var rotation = random.NextDouble() * Math.Tau;
            for (var radius = start; radius <= 1600; radius += 60)
                for (var i = 0; i < 16; i++)
                {
                    var angle = rotation + Math.Tau / 16 * i;
                    var spot = anchor.Offset(Math.Sin(angle) * radius, Math.Cos(angle) * radius);
                    if (!map.OpenGround(spot, 75) || !map.CanStand(spot, 50) || used.Any(p => p.DistanceSquared(spot) < 120 * 120)) continue;
                    used.Add(spot);
                    return spot;
                }
            throw new InvalidOperationException("Unable to place building supplies.");
        }

        LooseBoards = Sockets.Select(socket => Outside(socket.Outside, 95))
            .Concat(nearest.Take(LooseBoardCount - SocketCount).Select(site => Outside(site.Exit, 150))).ToArray();
        Logs = nearest.Take(LogCount).Select(site => Outside(site.Exit, 290)).ToArray();
        Machines = nearest.Skip(1).Take(MachineCount).Select(site => Outside(site.Exit, 100)).ToArray();
    }
}
