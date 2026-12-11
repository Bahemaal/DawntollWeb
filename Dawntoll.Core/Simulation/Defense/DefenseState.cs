using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.World.Defense;
using Dawntoll.Core.World;

namespace Dawntoll.Core.Simulation.Defense;

public sealed record BarricadeState(int Wood = 0, int Metal = 0, int BoardId = 0, int ScrapId = 0);

public enum DefenseWork { FastenBoard, Reinforce, HarvestBoards, SalvageMetal }

public sealed record DefenseJob(int PlayerId, DefenseWork Work, int Target, int Started, int Ends);

public sealed record DefenseState(BarricadeState[] Barricades, bool[] Harvested, bool[] Salvaged, DefenseJob[] Jobs)
{
    public static DefenseState? Start(ValleyMap map) => map.Defense == null ? null : new(
        Enumerable.Range(0, DefenseLayout.SocketCount).Select(_ => new BarricadeState()).ToArray(),
        new bool[DefenseLayout.LogCount], new bool[DefenseLayout.MachineCount], []);

    public static void Sync(ValleyMap map, DefenseState? state)
    {
        if (map.Defense is not { } layout || state == null) return;
        foreach (var site in layout.Sites)
        {
            var closed = layout.Sockets.Where(socket => socket.SiteId == site.Id && state.Barricades[socket.Id].Wood > 0)
                .Select(socket => socket.Bounds).ToArray();
            site.Shelter.SetBarricades(closed);
        }
    }

    internal DefenseState Set(int index, BarricadeState barricade)
    {
        var changed = (BarricadeState[])Barricades.Clone();
        changed[index] = barricade;
        return this with { Barricades = changed };
    }

    public static bool Valid(DefenseState? state, int layout, int tick, PlayerState[] players, Supply[] supplies)
    {
        if (layout < ValleyMap.DefenseLayoutVersion) return state == null;
        if (state is not
            {
                Barricades.Length: DefenseLayout.SocketCount, Harvested.Length: DefenseLayout.LogCount,
                Salvaged.Length: DefenseLayout.MachineCount, Jobs: not null
            } || state.Jobs.Length > players.Length) return false;

        var ids = new HashSet<int>();
        bool Staged(int id, ItemKind kind) => id == 0 || ids.Add(id) && supplies.Any(item => item is
        { Available: false, Carrier: 0, Stowed: false, Flight: null, RoofSurface: 0 } && item.Id == id && item.Kind == kind);
        foreach (var barricade in state.Barricades)
            if (barricade == null || barricade.Wood is < 0 or > DefenseRules.WoodHealth || barricade.Metal is < 0 or > DefenseRules.MetalHealth ||
                barricade.Wood == 0 && barricade.Metal != 0 || !Staged(barricade.BoardId, ItemKind.Board) ||
                !Staged(barricade.ScrapId, ItemKind.ScrapMetal)) return false;

        var holders = new HashSet<int>();
        var targets = new HashSet<(DefenseWork, int)>();
        foreach (var job in state.Jobs)
        {
            if (job == null || !Enum.IsDefined(job.Work) || job.Started <= 0 || job.Started > tick || job.Ends <= tick ||
                !DefenseRules.SupportsDuration(job.Work, job.Ends - job.Started) || !holders.Add(job.PlayerId) || !targets.Add((job.Work, job.Target)) ||
                !players.Any(player => player.Id == job.PlayerId) || (uint)job.Target >= (uint)(job.Work switch
                {
                    DefenseWork.HarvestBoards => DefenseLayout.LogCount,
                    DefenseWork.SalvageMetal => DefenseLayout.MachineCount,
                    _ => DefenseLayout.SocketCount
                })) return false;
        }
        return true;
    }
}
