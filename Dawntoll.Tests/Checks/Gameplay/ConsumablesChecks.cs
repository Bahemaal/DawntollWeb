using Dawntoll.Core.Simulation.Game;
using Dawntoll.Tests;
using Dawntoll.Core.Multiplayer;
using Dawntoll.Core.Networking;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.Simulation.Voyages;
using Dawntoll.Core.World;
using Dawntoll.Core.World.Actors;
using Dawntoll.Core.World.Landscape;
using System.Text.Json;

using static Dawntoll.Tests.CheckSuite;

namespace Dawntoll.Tests.Checks.Gameplay;

internal static class ConsumablesChecks
{
    public static void Register()
    {
        Check("field dressings spawn in buildings, heal on completion and survive save and replication", () =>
        {
            var game = new RailwayGame([1], 8);
            var stock = game.State.Supplies.Where(s => s.Kind == ItemKind.Dressing).ToArray();
            Assert(stock.Length == 5 && stock.All(s => s.Available && game.Map.CanStand(s.Position)));
            Assert(game.Map.Shelters.Count(s => !s.IsRailcar && stock.Any(item => s.Bounds.Contains(item.Position))) == 5);
            var old = new CrewCheckpoint(SignalCodec.Version, Guid.NewGuid(), true, 1, 1, false, 1, true, [],
                game.State with { Supplies = game.State.Supplies.Take(WorldInventory.FirstDressing).ToArray() });
            Assert(CrewLobby.Load(old.ToJson()) == null);

            var player = new PlayerState(1, new(380, 920), Health: 2);
            var supplies = game.State.Supplies.ToArray();
            var id = stock[0].Id;
            supplies[id] = supplies[id] with { Carrier = 1, Available = false };
            var frame = game.State with
            {
                Tick = 40,
                Players = [player],
                Supplies = supplies,
                Walkers = [new(0, new(3900, 900), 0)],
                Life = game.State.Life! with { Animals = game.State.Life!.Animals.Select(a => a with { Health = 0, Harvested = true }).ToArray() }
            };
            var host = new RailwayGame(frame);
            var guest = new RailwayGame(host.State);
            host.Input(1, new(0, 0, 0, false, true));
            Assert(guest.Apply(host.Step()));
            var start = host.State;
            var ready = start.Players[0].DressingReadyTick;
            Assert(ready == host.State.Tick + RailwayGame.DressingTicks && host.State.Players[0].Health == 2);
            var save = old with { World = start };
            var resumed = new RailwayGame(CrewLobby.Load(save.ToJson())!.World!);
            while (host.State.Tick < ready)
            {
                Assert(guest.Apply(host.Step()));
                resumed.Step();
                Assert(guest.State.Players.SequenceEqual(host.State.Players) && resumed.State.Players.SequenceEqual(host.State.Players));
            }
            Assert(host.State.Players[0] is { Health: 3, DressingReadyTick: 0 });
            Assert(host.State.Supplies[id] is { Available: false, Carrier: 0 } && guest.State.Supplies[id] == host.State.Supplies[id]);

            var interrupted = new RailwayGame(start with
            {
                Tick = ready - 1,
                Walkers = [new(0, player.Position.Offset(0, 55), 2, Attack: new(1, ready))]
            });
            interrupted.Step();
            Assert(interrupted.State.Players[0] is { Health: 1, DressingReadyTick: 0 });
            Assert(WorldInventory.Held(interrupted.State.Supplies, 1)?.Id == id);

            var thrown = new RailwayGame(start);
            thrown.Input(1, new(0, 0, 0, true, false));
            thrown.Step();
            Assert(thrown.State.Players[0] is { Health: 2, DressingReadyTick: 0 } && thrown.State.Supplies[id].Flight != null);

            var healthy = new RailwayGame(frame with { Players = [player with { Health = 3 }] });
            healthy.Input(1, new(0, 0, 0, false, true));
            healthy.Step();
            Assert(healthy.State.Players[0].DressingReadyTick == 0 && WorldInventory.Held(healthy.State.Supplies, 1)?.Id == id);

            var rack = new RailwayGame(frame with { Players = [player with { Position = game.Map.Rack }] });
            rack.Input(1, new(0, 0, 0, false, true));
            rack.Step();
            Assert(rack.State.Supplies[id] is { Stowed: true, Carrier: 0 } && rack.State.Players[0].DressingReadyTick == 0);

            var roof = Dawntoll.Core.Simulation.Defense.RoofDefense.Sites(game.Map).First();
            var deckPlayer = player with
            {
                Position = roof.Shelter.Center,
                Lift = roof.Height,
                Roof = new(roof.Id, Dawntoll.Core.Simulation.Defense.RoofTravel.Deck)
            };
            var deck = new RailwayGame(frame with { Players = [deckPlayer] });
            deck.Input(1, new(0, 0, 0, false, true));
            deck.Step();
            Assert(deck.State.Players[0].DressingReadyTick == deck.State.Tick + RailwayGame.DressingTicks);
            for (var tick = 0; tick < RailwayGame.DressingTicks; tick++) deck.Step();
            Assert(deck.State.Players[0] is { Health: 3, DressingReadyTick: 0 });

        });

        Check("landed scrap attracts nearby walkers, expires, and survives replication", () =>
        {
            var game = new RailwayGame([1], 8);
            var initial = game.State;
            var legacy = new CrewCheckpoint(SignalCodec.Version, Guid.NewGuid(), true, 1, 1, false, 1, true, [],
                initial with { Supplies = initial.Supplies.Take(WorldInventory.FirstScrap).ToArray() });
            Assert(CrewLobby.Load(legacy.ToJson()) == null);

            var player = new PlayerState(1, new(380, 920), LastHitTick: 20);
            var supplies = initial.Supplies.ToArray();
            var id = WorldInventory.FirstScrap;
            supplies[id] = supplies[id] with { Available = false, Carrier = player.Id };
            var animals = initial.Life!.Animals.Select(a => a with { Health = 0, Harvested = true }).ToArray();
            var setup = initial with
            {
                Tick = 20,
                Players = [player],
                Supplies = supplies,
                Walkers = [new(0, new(550, 1080), 2), new(1, new(3900, 900), 2)],
                Life = initial.Life with { Animals = animals }
            };
            var host = new RailwayGame(setup);
            var guest = new RailwayGame(host.State);
            host.Input(player.Id, new(0, 0, 0, true, false));
            Assert(guest.Apply(host.Step()));
            Assert(host.State.Supplies[id] is { Flight: not null, NoiseTick: 0, Carrier: 0 });
            for (var i = 0; i < 20 && host.State.Supplies[id].Flight != null; i++) Assert(guest.Apply(host.Step()));
            var landed = host.State.Supplies[id];
            Assert(landed.Flight == null && landed.NoiseTick == host.State.Tick && guest.State.Supplies[id] == landed);

            var quietItems = host.State.Supplies.ToArray();
            quietItems[id] = landed with { NoiseTick = 0 };
            var held = host.State with { Repaired = 4, Voyage = new(0, 0, VoyagePhase.Hold, 99) };
            var distracted = new RailwayGame(held);
            var quiet = new RailwayGame(held with { Supplies = quietItems });
            distracted.Step();
            quiet.Step();
            Assert(distracted.State.Walkers[0].Position.DistanceSquared(landed.Position) <
                quiet.State.Walkers[0].Position.DistanceSquared(landed.Position));
            Assert(distracted.State.Walkers[1] == quiet.State.Walkers[1]);

            var snapshot = legacy with { World = held };
            Assert(CrewLobby.Load(snapshot.ToJson())?.World?.Supplies[id] == landed);
            var expired = new RailwayGame(held with { Tick = landed.NoiseTick + 60 });
            quiet = new RailwayGame(expired.State with { Supplies = quietItems });
            expired.Step();
            quiet.Step();
            Assert(expired.State.Walkers.SequenceEqual(quiet.State.Walkers));

            var locked = new RailwayGame(held with
            {
                Tick = landed.NoiseTick + 20,
                Walkers = [new(0, player.Position.Offset(0, 55), 2, Attack: new(1, landed.NoiseTick + 21))]
            });
            locked.Step();
            Assert(locked.State.Players[0].Health == 2 && locked.State.Walkers[0].Attack == null);
        });
    }
}
