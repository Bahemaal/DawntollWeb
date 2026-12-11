using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.World;
namespace Dawntoll.Core.Simulation;

internal static class WalkerPopulation
{
    private const int ResourceGuards = WorldInventory.PartCount * 2;
    private const int ShelterPatrols = 10;
    public const int Count = ResourceGuards + ShelterPatrols + 2;

    public static GroundPoint Patrol(ValleyMap map, Supply[] supplies, int id)
    {
        if (id < ResourceGuards)
            return Array.Find(supplies, s => s.Id == id % WorldInventory.PartCount)!.Position;
        if (id < ResourceGuards + ShelterPatrols)
            return map.Shelters[3 + id - ResourceGuards].Door.Offset(0, 360);
        return id == Count - 2 ? new(405, -470) : new(620, -950);
    }

    public static Walker[] Spawn(ValleyMap map, Supply[] supplies, int seed, int first = 0)
    {
        var walkers = new Walker[Count - first];
        for (var id = first; id < Count; id++)
        {
            var random = new Random(unchecked(seed + 65537 * id));
            var anchor = Patrol(map, supplies, id);
            var spread = id >= Count - 2 ? 80 : 270;
            var point = anchor;
            for (var attempt = 0; attempt < 48; attempt++)
            {
                var candidate = anchor.Offset(random.Next(-spread, spread + 1), random.Next(-spread, spread + 1));
                if (!map.OpenGround(candidate, 45) || !map.CanStand(candidate)) continue;
                point = candidate;
                break;
            }
            walkers[id - first] = new(id, map.ClearTrunk(point), 2 + id % 2, random.Next(360), BarbedWire: random.Next(10) == 0);
        }
        return walkers;
    }
}
