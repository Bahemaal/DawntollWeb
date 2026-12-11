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

internal static class CompanionsChecks
{
    public static void Register()
    {
        Check("dogs hunt wounded game, kill walkers, take damage and can die", () =>
        {
            var initial = new RailwayGame([1], 7281);
            var frame = initial.State;
            var origin = new GroundPoint(350, 790);
            var animals = frame.Life!.Animals.Select(a => a with { Health = 0, Harvested = true }).ToArray();
            var dog = animals[1] with { Owner = 1, Position = origin, Health = ValleyLife.DogHealth, Harvested = false };
            animals[dog.Id] = dog;
            var walker = frame.Walkers[0] with { Position = origin.Offset(55, 0), Health = 3 };
            var supplies = frame.Supplies.Select(s => s.Kind == ItemKind.Wrench ? s with { Carrier = 1, Available = false } : s).ToArray();
            var setup = frame with
            {
                Players = [new(1, origin.Offset(-100, 0), Heading: 90)],
                Walkers = [walker],
                Supplies = supplies,
                Life = frame.Life with { Animals = animals }
            };
            var idle = new RailwayGame(setup);
            for (var i = 0; i < 15; i++) idle.Step();
            Assert(idle.State.Walkers[0].Health == 3 && idle.State.Life!.Animals[dog.Id].LastAttackTick == 0);
            var combat = new RailwayGame(setup with
            {
                Players = [setup.Players[0] with { Position = origin.Offset(35, 0) }],
                Walkers = [walker with { Health = 2 }]
            });
            combat.Input(1, new(0, 0, 90, false, true));
            for (var i = 0; i <= RailwayGame.SwingContactTicks; i++) combat.Step();
            Assert(combat.State.Players[0].Quarry == new HuntTarget(walker.Id, true));
            var replica = new RailwayGame(combat.State);
            for (var i = 0; i < 30; i++) Assert(replica.Apply(combat.Step()));
            Assert(combat.State.Walkers[0].Health == 0 && combat.State.Bodies!.Any(body => body.Actor == ~walker.Id));
            Assert(replica.State.Life!.Animals.SequenceEqual(combat.State.Life!.Animals));

            var pursuit = new RailwayGame(setup);
            pursuit.Step();
            var wounded = pursuit.State.Life!.Animals[dog.Id];
            Assert(wounded.Health < ValleyLife.DogHealth && wounded.LastHitTick == 1);
            var flight = new RailwayGame(pursuit.State with
            {
                Players = [pursuit.State.Players[0] with { Quarry = new(walker.Id, true) }]
            });
            for (var i = 0; i < 15; i++) flight.Step();
            var fleeing = flight.State.Life!.Animals[dog.Id];
            Assert(fleeing.Position.DistanceSquared(flight.State.Walkers[0].Position) > 200 * 200);
            Assert(fleeing.LastAttackTick == 0 && fleeing.Health == wounded.Health && fleeing.SafeTicks == 0);

            var refuge = new RailwayGame(flight.State with { Walkers = [walker with { Health = 0 }] });
            for (var i = 0; i < 24; i++) refuge.Step();
            var resting = refuge.State.Life!.Animals[dog.Id];
            Assert(resting.Health == wounded.Health && resting.SafeTicks == 24);
            var saved = System.Text.Json.JsonSerializer.Serialize(refuge.State);
            var resumed = new RailwayGame(System.Text.Json.JsonSerializer.Deserialize<WorldFrame>(saved)!);
            var guest = new RailwayGame(resumed.State);
            for (var i = 0; i < 30; i++) Assert(guest.Apply(resumed.Step()));
            Assert(resumed.State.Life!.Animals[dog.Id] is { Health: ValleyLife.DogHealth, SafeTicks: 0 });
            Assert(guest.State.Life!.Animals[dog.Id] == resumed.State.Life.Animals[dog.Id]);

            animals[dog.Id] = dog with { Health = 1 };
            var danger = new RailwayGame(frame with
            {
                Players = [new(1, origin.Offset(-250, 0))],
                Walkers = [walker],
                Life = frame.Life with { Animals = animals }
            });
            danger.Step();
            Assert(danger.State.Life!.Animals[dog.Id] is { Health: 0, Owner: 1 });

            animals[dog.Id] = dog;
            var deer = animals.First(a => a.Kind == AnimalKind.Deer);
            animals[deer.Id] = deer with { Health = 2, Position = origin, Harvested = false };
            var hunt = new RailwayGame(frame with
            {
                Players = [new(1, origin)],
                Walkers = [],
                Supplies = frame.Supplies.Select(s => s.Kind == ItemKind.Wrench ? s with { Carrier = 1, Available = false } : s).ToArray(),
                Life = frame.Life with { Animals = animals }
            });
            hunt.Input(1, new(0, 0, 0, false, true));
            hunt.Step();
            for (var i = 0; i < RailwayGame.SwingContactTicks; i++)
            {
                hunt.Input(1, new(0, 0, HeadingToward(origin, hunt.State.Life!.Animals[deer.Id].Position), false, false));
                hunt.Step();
            }
            Assert(hunt.State.Life!.Animals[deer.Id].Health == 0 && hunt.State.Life.Animals[dog.Id].LastAttackTick == hunt.State.Tick);
        });

        CheckSuite.Checks.Add(("pack limit, healing and naming survive synchronization and saving", async () =>
        {
            var frame = new RailwayGame([1], 7281).State;
            var origin = new GroundPoint(350, 790).Offset(275, 0);
            var animals = frame.Life!.Animals.ToArray();
            var wolves = animals.Where(a => a.Kind == AnimalKind.Wolf).ToArray();
            for (var i = 0; i < 3; i++)
                animals[wolves[i].Id] = wolves[i] with { Owner = 1, Position = origin.Offset(800, 0), Health = ValleyLife.DogHealth };
            animals[wolves[3].Id] = wolves[3] with { Position = origin };
            var supplies = frame.Supplies.Select(s => s with { Available = false }).ToArray();
            supplies[WorldInventory.FirstMeat] = supplies[WorldInventory.FirstMeat] with { Carrier = 1, Quantity = 2 };
            var setup = frame with
            {
                Players = [new(1, origin)],
                Walkers = frame.Walkers.Select(w => w with { Position = new(-7000, -7000) }).ToArray(),
                Supplies = supplies,
                Life = frame.Life with { Animals = animals }
            };
            var full = new RailwayGame(setup);
            full.Input(1, new(0, 0, 0, false, true));
            full.Step();
            Assert(full.State.Life!.Animals.Count(a => a.Owner == 1) == 3 && WorldInventory.Held(full.State.Supplies, 1)?.Quantity == 2);

            var injured = wolves[0].Id;
            animals[injured] = animals[injured] with { Position = origin, Health = 2 };
            animals[wolves[3].Id] = animals[wolves[3].Id] with { Position = origin.Offset(750, 0) };
            await using var lobby = new CrewLobby(() => new FakePeer());
            lobby.RestoreHost(new(SignalCodec.Version, Guid.NewGuid(), true, 1, 1, false, 1, true, [], setup));
            var game = lobby.Game!;
            var replica = new RailwayGame(game.State);
            game.Input(1, new(0, 0, 0, false, true));
            await lobby.NameDogAsync(new(injured, "  Гром  "));
            Assert(replica.Apply(game.Step()));
            Assert(replica.State.Life!.Animals[injured] is { Health: 4, Name: "Гром" } && WorldInventory.Held(replica.State.Supplies, 1)?.Quantity == 1);
            await lobby.NameDogAsync(new(wolves[3].Id, "Чужой"));
            game.Step();
            var saved = CrewLobby.Load(lobby.Save())!.World!;
            Assert(saved.Life!.Animals[injured].Name == "Гром" && saved.Life.Animals[wolves[3].Id].Name == null);
        }
        ));

        Check("only current save versions and formats can resume", () =>
        {
            var frame = new RailwayGame([1], 7281).State;
            var current = new CrewCheckpoint(SignalCodec.Version, Guid.NewGuid(), true, 1, 1, false, 1, true, [], frame);
            Assert(CrewLobby.Load(current.ToJson(), out var unsupported) is not null && !unsupported);
            foreach (var version in new[] { "0.1.3", "0.1.4", "0.1.5", "0.1.9", "0.1.10" })
                Assert(CrewLobby.Load((current with { Version = version }).ToJson(), out unsupported) == null && unsupported);
            var old = System.Text.Json.Nodes.JsonNode.Parse(current.ToJson())!.AsObject();
            old.Remove("format");
            Assert(CrewLobby.Load(old.ToJsonString(), out unsupported) == null && unsupported);
            Assert(CrewLobby.Load((current with { Format = 99 }).ToJson(), out unsupported) == null && unsupported);
            Assert(CrewLobby.Load("{", out unsupported) == null && !unsupported);
        });
    }
}
