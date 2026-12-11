using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.World.Defense;
using Dawntoll.Core.Simulation.Defense;
using Dawntoll.Core.Multiplayer;
using Dawntoll.Core.Networking;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.World;

namespace Dawntoll.Tests;

internal static class RoofDefenseChecks
{
    public static void Run()
    {
        var starting = new RailwayGame([1], 97);
        var roof = RoofDefense.Sites(starting.Map).First();
        var player = starting.State.Players[0] with { Position = roof.Ladder, Heading = RoofSite.Facing };
        var start = starting.State with
        {
            Players = [player],
            Walkers = starting.State.Walkers.Select(walker => walker with { Health = 0 }).ToArray()
        };
        var game = new RailwayGame(start);
        Require(Nearby(game) == RoofAction.Climb, "Ladder is reachable on the ground");
        Click(game, use: true);
        Until(game, RoofTravel.Deck);
        Require(game.State.Players[0].Lift == roof.Height, "Ladder reaches cannon platform");

        var scrap = game.State.Supplies.Where(item => item.Kind == ItemKind.ScrapMetal).Take(RoofDefense.RepairCost).ToArray();
        Require(scrap.Length == RoofDefense.RepairCost, "Layout stocks enough metal");
        var seat = game.State.Players[0] with { Position = roof.Seat };
        game = new RailwayGame(game.State with { Players = [seat] });
        foreach (var item in scrap)
        {
            game = Equip(game, item.Id);
            Require(Nearby(game) == RoofAction.StageScrap, "Cannon accepts a carried metal portion before repair");
            Click(game, attack: true);
            Require(WorldInventory.Held(game.State.Supplies, player.Id) == null, "Staging frees the item slot");
        }

        game = Equip(game, game.State.Supplies.First(item => item.Kind == ItemKind.Wrench).Id);
        Require(Nearby(game) == RoofAction.Repair, "Wrench completes the prepared repair");
        Click(game, attack: true);
        Require(Cannon(game, roof).Shots == RoofDefense.ShotCount, "Repaired cannon starts with three shots");
        Click(game, use: true);
        Require(Cannon(game, roof).OperatorId == player.Id, "Right click mans the cannon");

        var impact = RoofDefense.AimPoint(game.Map, roof, RoofSite.Facing, -20);
        var walkers = game.State.Walkers.ToArray();
        walkers[0] = walkers[0] with { Position = impact.Offset(-35, 0), Health = 1 };
        walkers[1] = walkers[1] with { Position = impact.Offset(35, 0), Health = 1 };
        walkers[2] = walkers[2] with { Position = impact.Offset(500, 0), Health = 1 };
        game = new RailwayGame(game.State with { Walkers = walkers });
        var replica = new RailwayGame(game.State);
        var delta = Click(game, attack: true);
        Require(game.State.Walkers[0].Health == 0 && game.State.Walkers[1].Health == 0 && game.State.Walkers[2].Health > 0,
            "The same shot hits multiple infected in the area");
        Require(replica.Apply(delta) && Cannon(replica, roof) == Cannon(game, roof), "Replica receives ammunition and impact");
        Click(game, attack: true);
        Require(Cannon(game, roof).Shots == RoofDefense.ShotCount - 1, "Cooldown preserves the next shot");
        for (var shot = 1; shot < RoofDefense.ShotCount; shot++)
        {
            for (var wait = 0; wait < RoofDefense.FireInterval; wait++) game.Step();
            Click(game, attack: true);
        }
        Require(Nearby(game) == RoofAction.Dismount && Cannon(game, roof).Shots == 0, "Cannon cannot fire again after three shots");

        var checkpoint = new CrewCheckpoint(SignalCodec.Version, Guid.NewGuid(), true, 1, 1, false, 1, true, [], game.State);
        var saved = CrewLobby.Load(checkpoint.ToJson())?.World;
        Require(saved != null && saved.Cannons!.SequenceEqual(game.State.Cannons!) && saved.Players[0].Roof?.Travel == RoofTravel.Deck,
            "Checkpoint retains deck placement and cannon state");
        Click(game, use: true);
        Require(Cannon(game, roof).OperatorId == 0, "Right click releases the mount");

        var deck = game.State.Players[0] with { Position = roof.Shelter.Center.Offset(120, 25), Heading = 0 };
        game = new RailwayGame(game.State with { Players = [deck] });
        Require(Nearby(game) == RoofAction.DropItem, "Held tool can be put on the roof");
        Click(game, use: true, heading: 0);
        var dropped = game.State.Supplies.First(item => item.Kind == ItemKind.Wrench);
        Require(dropped.RoofSurface == roof.Id && RoofDefense.ItemElevation(game.Map, dropped) != null,
            "Roof drop remains on the same level");
        Require(Nearby(game) == RoofAction.TakeItem, "Loose rooftop tool can be picked up again");
        Click(game, use: true, heading: 0);
        Require(WorldInventory.Held(game.State.Supplies, player.Id)?.Id == dropped.Id, "Right click recovers the same tool");

        walkers = game.State.Walkers.ToArray();
        walkers[0] = walkers[0] with { Position = roof.Ladder, Health = 1 };
        walkers[1] = walkers[1] with { Position = roof.Ladder.Offset(15, 0), Health = 1 };
        game = new RailwayGame(game.State with { Walkers = walkers });
        game.Step();
        Require(game.State.Walkers.Count(walker => walker.Roof?.Travel == RoofTravel.Up) == 1, "Only one infected climbs the ladder at a time");

        var edge = game.State.Players[0] with { Position = roof.RoofEdge };
        game = new RailwayGame(game.State with { Players = [edge] });
        Require(Nearby(game) == RoofAction.DropToAwning, "Roof edge offers an escape via awning");
        Click(game, use: true);
        Until(game, RoofTravel.Awning);
        Require(Nearby(game) == RoofAction.DropToGround, "Awning offers a descent to ground");
        Click(game, use: true);
        Until(game, null);
        Require(game.State.Players[0] is { Lift: 0, Health: 3 } &&
            !roof.Shelter.Bounds.Contains(game.State.Players[0].Position), "Escape reaches safe ground outside the structure");
    }

    private static RailwayGame Equip(RailwayGame game, int itemId) => new(game.State with
    {
        Supplies = game.State.Supplies.Select(item => item.Id == itemId
            ? item with { Carrier = 1, Available = false }
            : item).ToArray()
    });

    private static RoofCannon Cannon(RailwayGame game, RoofSite roof) =>
        game.State.Cannons!.Single(cannon => cannon.Site == roof.Id);

    private static RoofAction Nearby(RailwayGame game) =>
        RoofDefense.Nearby(game.Map, game.State.Players[0], game.State.Supplies, game.State.Cannons);

    private static WorldDelta Click(RailwayGame game, bool use = false, bool attack = false, int heading = RoofSite.Facing)
    {
        game.Input(1, new(0, 0, heading, use, attack, Pitch: -20));
        return game.Step();
    }

    private static void Until(RailwayGame game, RoofTravel? travel)
    {
        for (var i = 0; i < 80 && game.State.Players[0].Roof?.Travel != travel; i++) game.Step();
        Require(game.State.Players[0].Roof?.Travel == travel, $"Player reaches {travel?.ToString() ?? "ground"}");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
