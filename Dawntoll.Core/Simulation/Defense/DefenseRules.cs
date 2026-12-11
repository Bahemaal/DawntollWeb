using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.World.Defense;
using Dawntoll.Core.World;

namespace Dawntoll.Core.Simulation.Defense;

public static partial class DefenseRules
{
    public const int WoodHealth = 6;
    public const int MetalHealth = 4;
    private const int WorkReach = 170;

    public static int Duration(DefenseWork work) => work switch
    {
        DefenseWork.HarvestBoards => 7,
        DefenseWork.SalvageMetal => 6,
        _ => 4
    };

    internal static bool SupportsDuration(DefenseWork work, int duration) =>
        duration == Duration(work) || duration == (work switch
        {
            DefenseWork.HarvestBoards => 10,
            DefenseWork.SalvageMetal => 8,
            _ => 6
        });

    internal static Interaction Nearby(ValleyMap map, DefenseState? state, PlayerState player, Supply? held,
        PlayerState[]? players, Walker[]? walkers, WildAnimal[]? animals)
    {
        if (state == null || map.Defense is not { } layout || held == null || !CanWork(player) ||
            state.Jobs.Any(job => job.PlayerId == player.Id)) return default;

        switch (held.Kind)
        {
            case ItemKind.Axe:
                return NearbyResource(map, player, held, state, DefenseWork.HarvestBoards, layout.Logs, state.Harvested, InteractionKind.HarvestBoards);
            case ItemKind.Wrench:
                return NearbyResource(map, player, held, state, DefenseWork.SalvageMetal, layout.Machines, state.Salvaged, InteractionKind.SalvageMetal);
            case ItemKind.Board:
            case ItemKind.ScrapMetal:
            case ItemKind.Hammer:
                break;
            default:
                return default;
        }

        var best = int.MaxValue;
        var result = default(Interaction);
        foreach (var socket in layout.Sockets)
        {
            var barricade = state.Barricades[socket.Id];
            var approach = Approach(socket, player.Position);
            var distance = player.Position.DistanceSquared(approach);
            if (distance >= best || !WorldInventory.Reachable(map, player.Position, approach, WorkReach)) continue;
            var kind = held.Kind switch
            {
                ItemKind.Board when barricade.BoardId == 0 && barricade.Wood < WoodHealth => InteractionKind.StageBoard,
                ItemKind.ScrapMetal when barricade.ScrapId == 0 && barricade.Wood > 0 && barricade.Metal < MetalHealth => InteractionKind.StageMetal,
                ItemKind.Hammer when CanFasten(state, socket, player, players, walkers, animals) => InteractionKind.FastenBoard,
                ItemKind.Hammer when CanReinforce(state, socket) => InteractionKind.Reinforce,
                _ => InteractionKind.None
            };
            if (kind == InteractionKind.None) continue;
            best = distance;
            result = new(kind, held, socket.Id);
        }
        return result;
    }

    private static Interaction NearbyResource(ValleyMap map, PlayerState player, Supply held, DefenseState state,
        DefenseWork work, GroundPoint[] points, bool[] exhausted, InteractionKind interaction)
    {
        var best = int.MaxValue;
        var target = -1;
        for (var i = 0; i < points.Length; i++)
        {
            var distance = player.Position.DistanceSquared(points[i]);
            if (distance >= best || exhausted[i] || Busy(state, work, i) || !WorldInventory.Reachable(map, player.Position, points[i], WorkReach)) continue;
            best = distance;
            target = i;
        }
        return target == -1 ? default : new(interaction, held, target);
    }

    internal static bool Apply(ValleyMap map, PlayerState player, Supply[] supplies, Interaction action, ref DefenseState? state, int tick)
    {
        if (state == null || map.Defense is not { } layout) return false;
        if (action.Kind is InteractionKind.StageBoard or InteractionKind.StageMetal && action.Item is { } held)
        {
            var barricade = state.Barricades[action.Target];
            var board = action.Kind == InteractionKind.StageBoard;
            var socket = layout.Sockets[action.Target];
            UpdateSupply(supplies, held.Id, supply => supply with { Carrier = 0, Available = false, Position = Approach(socket, player.Position) });
            state = state.Set(action.Target, board ? barricade with { BoardId = held.Id } : barricade with { ScrapId = held.Id });
            return true;
        }

        var work = action.Kind switch
        {
            InteractionKind.FastenBoard => DefenseWork.FastenBoard,
            InteractionKind.Reinforce => DefenseWork.Reinforce,
            InteractionKind.HarvestBoards => DefenseWork.HarvestBoards,
            InteractionKind.SalvageMetal => DefenseWork.SalvageMetal,
            _ => (DefenseWork?)null
        };
        if (work == null) return false;
        state = state with { Jobs = [.. state.Jobs, new(player.Id, work.Value, action.Target, tick, tick + Duration(work.Value))] };
        return true;
    }

    internal static void Advance(ValleyMap map, ref DefenseState? state, Supply[] supplies, PlayerState[] players, Walker[] walkers,
        WildAnimal[] animals, int tick)
    {
        if (state == null || state.Jobs.Length == 0 || map.Defense is not { } layout) return;
        var pending = new List<DefenseJob>(state.Jobs.Length);
        var wallsChanged = false;
        foreach (var job in state.Jobs)
        {
            var player = Array.Find(players, p => p.Id == job.PlayerId);
            if (player == null || !CanWork(player) || player.SwingItem != null ||
                !CanContinue(map, layout, state, job, player, supplies, players, walkers, animals)) continue;
            if (tick < job.Ends)
            {
                pending.Add(job);
                continue;
            }

            switch (job.Work)
            {
                case DefenseWork.HarvestBoards:
                    var harvested = (bool[])state.Harvested.Clone();
                    harvested[job.Target] = true;
                    state = state with { Harvested = harvested };
                    var log = layout.Logs[job.Target];
                    var boardId = WorldInventory.FirstHarvestBoard + job.Target * 2;
                    Release(map, supplies, boardId, log, -46);
                    Release(map, supplies, boardId + 1, log, 46);
                    break;
                case DefenseWork.SalvageMetal:
                    var salvaged = (bool[])state.Salvaged.Clone();
                    salvaged[job.Target] = true;
                    state = state with { Salvaged = salvaged };
                    Release(map, supplies, WorldInventory.FirstScrapMetal + job.Target, layout.Machines[job.Target], 52);
                    break;
                case DefenseWork.FastenBoard:
                    var wood = state.Barricades[job.Target];
                    wallsChanged |= wood.Wood == 0;
                    state = state.Set(job.Target, wood with { Wood = WoodHealth, BoardId = 0 });
                    break;
                case DefenseWork.Reinforce:
                    var metal = state.Barricades[job.Target];
                    state = state.Set(job.Target, metal with { Metal = MetalHealth, ScrapId = 0 });
                    break;
            }
        }

        if (pending.Count != state.Jobs.Length) state = state with { Jobs = [.. pending] };
        if (wallsChanged) DefenseState.Sync(map, state);
    }

    private static bool CanContinue(ValleyMap map, DefenseLayout layout, DefenseState state, DefenseJob job, PlayerState player,
        Supply[] supplies, PlayerState[] players, Walker[] walkers, WildAnimal[] animals)
    {
        var tool = WorldInventory.Held(supplies, player.Id)?.Kind;
        switch (job.Work)
        {
            case DefenseWork.HarvestBoards:
                return tool == ItemKind.Axe && !state.Harvested[job.Target] && WorldInventory.Reachable(map, player.Position, layout.Logs[job.Target], WorkReach);
            case DefenseWork.SalvageMetal:
                return tool == ItemKind.Wrench && !state.Salvaged[job.Target] && WorldInventory.Reachable(map, player.Position, layout.Machines[job.Target], WorkReach);
            default:
                var socket = layout.Sockets[job.Target];
                var barricade = state.Barricades[job.Target];
                return tool == ItemKind.Hammer && WorldInventory.Reachable(map, player.Position, Approach(socket, player.Position), WorkReach) &&
                    (job.Work == DefenseWork.FastenBoard
                        ? barricade.BoardId != 0 && barricade.Wood < WoodHealth && (barricade.Wood > 0 || Clear(socket, player, players, walkers, animals))
                        : barricade.ScrapId != 0 && barricade.Wood > 0 && barricade.Metal < MetalHealth);
        }
    }

    private static bool CanFasten(DefenseState state, DefenseSocket socket, PlayerState player,
        PlayerState[]? players, Walker[]? walkers, WildAnimal[]? animals)
    {
        var barricade = state.Barricades[socket.Id];
        return barricade.BoardId != 0 && barricade.Wood < WoodHealth && !Busy(state, DefenseWork.FastenBoard, socket.Id) &&
            (barricade.Wood > 0 || Clear(socket, player, players, walkers, animals));
    }

    private static bool CanReinforce(DefenseState state, DefenseSocket socket)
    {
        var barricade = state.Barricades[socket.Id];
        return barricade.ScrapId != 0 && barricade.Wood > 0 && barricade.Metal < MetalHealth && !Busy(state, DefenseWork.Reinforce, socket.Id);
    }

    private static bool Clear(DefenseSocket socket, PlayerState player, PlayerState[]? players, Walker[]? walkers, WildAnimal[]? animals)
    {
        bool Blocks(GroundPoint point) => socket.Bounds.Contains(point, 22);
        return !Blocks(player.Position) && players?.Any(p => p.Health > 0 && p.Roof == null && Blocks(p.Position)) != true &&
            walkers?.Any(w => w.Health > 0 && w.Roof == null && Blocks(w.Position)) != true && animals?.Any(a => a.Health > 0 && Blocks(a.Position)) != true;
    }

    private static GroundPoint Approach(DefenseSocket socket, GroundPoint player) => player.Z < socket.Position.Z ? socket.Outside : socket.Inside;
    private static bool CanWork(PlayerState player) => player.Health > 0 && player.Roof == null && player.Lift == 0;
    private static bool Busy(DefenseState state, DefenseWork work, int target) => state.Jobs.Any(job => job.Work == work && job.Target == target);

    private static void Release(ValleyMap map, Supply[] supplies, int id, GroundPoint point, int offset)
    {
        var side = point.Offset(offset, 0);
        UpdateSupply(supplies, id, supply => supply with { Available = true, Position = map.CanStand(side) ? side : point });
    }

    private static void UpdateSupply(Supply[] supplies, int id, Func<Supply, Supply> apply)
    {
        var index = Array.FindIndex(supplies, item => item.Id == id);
        supplies[index] = apply(supplies[index]);
    }
}
