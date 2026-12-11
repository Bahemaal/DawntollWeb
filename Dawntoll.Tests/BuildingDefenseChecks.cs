using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.World.Defense;
using Dawntoll.Core.Simulation.Defense;
using Dawntoll.Core.Multiplayer;
using Dawntoll.Core.Networking;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.World;

namespace Dawntoll.Tests;

internal static class BuildingDefenseChecks
{
    public static void Run()
    {
        var starting = new RailwayGame([1], 97);
        var layout = starting.Map.Defense!;
        var player = starting.State.Players[0] with { Heading = 0 };
        var world = starting.State with
        {
            Players = [player],
            Walkers = starting.State.Walkers.Select(walker => walker with { Health = 0 }).ToArray()
        };
        var game = Prepare(world, layout.Logs[0], WorldInventory.AxeId);
        var initialBoards = Available(game, ItemKind.Board);
        Require(Nearby(game) == InteractionKind.HarvestBoards, "Axe offers harvest at a fallen log");
        Click(game);
        for (var i = 0; i < 20; i++) game.Step();
        Require(Available(game, ItemKind.Board) == initialBoards + 2, "A fallen log gives two boards");
        Require(WorldInventory.Held(game.State.Supplies, player.Id)?.Kind == ItemKind.Axe, "Harvest keeps the tool in the one item slot");
        Require(Nearby(game) != InteractionKind.HarvestBoards, "The same log cannot be harvested twice");

        var wrench = game.State.Supplies.Single(item => item.Kind == ItemKind.Wrench);
        game = Prepare(game.State, layout.Machines[0], wrench.Id);
        Require(Nearby(game) == InteractionKind.SalvageMetal, "Wrench offers disassembly at a mechanism");
        Click(game);
        for (var i = 0; i < 20; i++) game.Step();
        var metal = game.State.Supplies.Single(item => item.Kind == ItemKind.ScrapMetal && item.Available && item.Id < WorldInventory.FirstScrap);
        Require(Nearby(game) != InteractionKind.SalvageMetal, "The same mechanism cannot be salvaged twice");

        var socket = layout.Sockets[0];
        var board = game.State.Supplies.First(item => item.Kind == ItemKind.Board && item.Available);
        game = Prepare(game.State, socket.Outside, board.Id);
        Require(Nearby(game) == InteractionKind.StageBoard, "A board offers staging next to the breach");
        Click(game);
        Require(WorldInventory.Held(game.State.Supplies, player.Id) == null, "Staging frees the item slot");
        Require(game.Map.CanStand(socket.Position, 0), "An unfastened board leaves the breach open");

        game = Prepare(game.State, socket.Outside, WorldInventory.HammerId);
        var replica = new RailwayGame(game.State);
        Require(Nearby(game) == InteractionKind.FastenBoard, "Hammer offers fastening next to the staged board");
        Require(replica.Apply(Click(game)) && game.Map.CanStand(socket.Position, 0), "The fastening animation starts before collision changes");
        var work = game.State.Defense!.Jobs.Single();
        var previousPace = game.State with
        {
            Defense = game.State.Defense with { Jobs = [work with { Ends = work.Started + 6 }] }
        };
        var previousSave = new CrewCheckpoint(SignalCodec.Version, Guid.NewGuid(), true, 1, 1, false, 1, true, [], previousPace);
        Require(CrewLobby.Load(previousSave.ToJson())?.World?.Defense?.Jobs.Length == 1, "The previous fastening duration remains loadable");
        for (var i = 0; i < 20 && game.Map.CanStand(socket.Position, 0); i++)
            Require(replica.Apply(game.Step()), "Fastening updates replicate in order");
        Require(!game.Map.CanStand(socket.Position, 0) && !replica.Map.CanStand(socket.Position, 0), "The finished board blocks the same breach on host and replica");

        game = Prepare(game.State, socket.Outside, metal.Id);
        Require(Nearby(game) == InteractionKind.StageMetal, "An installed board accepts metal");
        Click(game);
        game = Prepare(game.State, socket.Outside, WorldInventory.HammerId);
        Require(Nearby(game) == InteractionKind.Reinforce, "Hammer offers to reinforce the finished board");
        Click(game);
        for (var i = 0; i < 20; i++) game.Step();
        var save = new CrewCheckpoint(SignalCodec.Version, Guid.NewGuid(), true, 1, 1, false, 1, true, [], game.State);
        var saved = CrewLobby.Load(save.ToJson())?.World;
        Require(saved != null, "The repaired world can be loaded");
        var resumed = new RailwayGame(saved!);
        Require(!resumed.Map.CanStand(socket.Position, 0) && Nearby(resumed) != InteractionKind.Reinforce,
            "The completed reinforcement and collision survive a checkpoint");
        CheckAttack(resumed, socket);
    }

    private static void CheckAttack(RailwayGame game, DefenseSocket socket)
    {
        var state = game.State.Defense!;
        var barriers = state.Barricades.ToArray();
        foreach (var other in game.Map.Defense!.Sockets.Where(candidate => candidate.SiteId == socket.SiteId && candidate.Id != socket.Id))
            barriers[other.Id] = new(DefenseRules.WoodHealth);
        var walkers = game.State.Walkers.ToArray();
        walkers[0] = walkers[0] with { Position = socket.Outside, Heading = 0, Health = 3 };
        var frame = game.State with
        {
            Players = [game.State.Players[0] with { Position = socket.Inside.Offset(0, 60) }],
            Walkers = walkers,
            Defense = state with { Barricades = barriers }
        };
        var host = new RailwayGame(frame);
        var replica = new RailwayGame(frame);
        var firstDamage = false;
        var ticks = 0;
        while (!host.Map.CanStand(socket.Position, 0) && ticks++ < 80)
        {
            Require(replica.Apply(host.Step()), "Barricade attacks replicate");
            var barrier = host.State.Defense!.Barricades[socket.Id];
            if (!firstDamage && barrier.Metal < DefenseRules.MetalHealth)
            {
                Require(barrier.Wood == DefenseRules.WoodHealth, "Metal takes damage before the wood");
                firstDamage = true;
            }
        }
        Require(firstDamage && ticks >= 60 && host.Map.CanStand(socket.Position, 0) && replica.Map.CanStand(socket.Position, 0),
            "One walker breaks a reinforced opening in around seven seconds");
    }

    private static RailwayGame Prepare(WorldFrame frame, GroundPoint position, int itemId) => new(frame with
    {
        Players = [frame.Players[0] with { Position = position }],
        Supplies = frame.Supplies.Select(item => item.Id == itemId
            ? item with { Available = false, Carrier = 1 }
            : item.Carrier == 1 ? item with { Available = true, Carrier = 0, Position = position } : item).ToArray()
    });

    private static int Available(RailwayGame game, ItemKind kind) =>
        game.State.Supplies.Count(item => item.Kind == kind && item.Available);

    private static InteractionKind Nearby(RailwayGame game) => WorldInventory.Nearby(game.Map, game.State.Players[0], game.State.Supplies,
        game.State.Repaired, game.State.Players, game.State.Walkers, game.State.Life?.Animals, game.State.Defense).Kind;

    private static WorldDelta Click(RailwayGame game)
    {
        var player = game.State.Players[0];
        game.Input(player.Id, new(0, 0, player.Heading, false, true));
        return game.Step();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
