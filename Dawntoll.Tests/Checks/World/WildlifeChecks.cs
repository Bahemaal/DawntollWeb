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

namespace Dawntoll.Tests.Checks.World;

internal static class WildlifeChecks
{
    public static void Register()
    {
        Check("seeded wildlife and drone match on independent clients", () =>
        {
            var original = new RailwayGame([1], 7281);
            var life = original.State.Life!;
            var restored = new RailwayGame([1], 7281).State.Life!;
            Assert(life.Drone == restored.Drone && life.Animals.SequenceEqual(restored.Animals));
            var other = new RailwayGame([1], 7282).State.Life!;
            Assert(life.Drone.Pad.DistanceSquared(original.Map.Track.CableHatch) <= 195 * 195);
            Assert(!life.Animals.SequenceEqual(other.Animals) && Enum.GetValues<AnimalKind>().All(kind => life.Animals.Any(a => a.Kind == kind)));
            Assert(life.Animals.All(animal => original.Map.OpenGround(animal.Position, 80)));
            Assert(life.Nearby(original.Map, original.State.Players[0], null).Action != FieldAction.Launch);
            var looks = DeerAppearance.Herd(7281, life.Animals);
            Assert(looks.SequenceEqual(DeerAppearance.Herd(7281, restored.Animals)));
            var herd = life.Animals.Where(a => a.Kind == AnimalKind.Deer).Select(a => a.Id).ToArray();
            Assert(herd.Any(id => looks[id].Tines == 0) && herd.Any(id => looks[id].Tines > 0));
            Assert(herd.Any(id => life.Animals[id].Home != other.Animals[id].Home));
            Assert(!looks.SequenceEqual(DeerAppearance.Herd(7282, other.Animals)));
        });

        Check("hunting and taming update the same animals for guests and saved runs", () =>
        {
            var initial = new RailwayGame([1], 7281);
            var frame = initial.State;
            var life = frame.Life!;
            var origin = new GroundPoint(350, 790);
            var prey = origin;
            var wolf = Enumerable.Range(0, 8).Select(i => origin.Offset(150 * Math.Sin(i * Math.Tau / 8), 150 * Math.Cos(i * Math.Tau / 8)))
                .First(point => WorldInventory.Reachable(initial.Map, origin, point, 150));
            var animals = life.Animals.ToArray();
            animals[0] = animals[0] with { Home = prey, Position = prey };
            animals[1] = animals[1] with { Home = wolf, Position = wolf };
            var supplies = frame.Supplies.Select(s => s with { Carrier = s.Kind == ItemKind.Wrench ? 1 : 0, Available = false }).ToArray();
            var host = new RailwayGame(frame with
            {
                Players = [new(1, origin, Heading: 0)],
                Walkers = frame.Walkers.Select(w => w with { Position = new(-7000, -7000) }).ToArray(),
                Supplies = supplies,
                Life = new(animals, new(origin.Offset(-1000, 0), origin.Offset(-1000, 0)))
            });
            var guest = new RailwayGame(host.State);
            void Step(PlayerOrder order)
            {
                host.Input(1, order);
                Assert(guest.Apply(host.Step()));
                Assert(guest.State.Life!.Animals.SequenceEqual(host.State.Life!.Animals));
                Assert(guest.State.Players.SequenceEqual(host.State.Players));
            }

            Step(new(0, 0, 0, false, true));
            for (var i = 0; i < RailwayGame.SwingContactTicks; i++) Step(new(0, 0, 0, false, false));
            Assert(host.State.Life!.Animals[0].Health == 0);
            Step(new(0, 0, 0, true, false));
            Assert(!host.State.Life!.Animals[0].Harvested && WorldInventory.Held(host.State.Supplies, 1) == null);
            Step(new(0, 0, 0, true, false));
            Assert(host.State.Life!.Animals[0].Harvested && WorldInventory.Held(host.State.Supplies, 1) is { Kind: ItemKind.Meat, Quantity: 1 });
            for (var i = 0; i < 12 && host.State.Life!.Animals[1].Owner == 0; i++)
            {
                var position = host.State.Players[0].Position;
                var target = host.State.Life!.Animals[1].Position;
                var move = position.DistanceSquared(target) > 125 * 125 ? 100 : 0;
                Step(new(move, 0, HeadingToward(position, target), false, true));
            }
            Assert(host.State.Life!.Animals[1].Owner == 1 && WorldInventory.Held(host.State.Supplies, 1) == null);

            var saved = new CrewCheckpoint(SignalCodec.Version, Guid.NewGuid(), true, 1, 1, false, 1, true, [], host.State);
            var resumed = new RailwayGame(CrewLobby.Load(saved.ToJson())!.World!);
            Assert(resumed.State.Life!.Animals.SequenceEqual(host.State.Life!.Animals));
        });

        Check("wildlife starts away from every carriage and companions roam with bounded turns", () =>
        {
            foreach (var seed in new[] { 0, 1, -3, 7281, 84, 3215, 477 })
            {
                var world = new RailwayGame([1], seed);
                Assert(world.State.Life!.Animals.All(a => world.Map.Shelters.Where(s => s.IsRailcar).All(s => !s.Bounds.Contains(a.Home, 3500))));
            }
            var frame = new RailwayGame([1], 7281).State;
            var start = frame.Players[0].Position;
            var animals = frame.Life!.Animals.Select(a => a.Id == 1
                ? a with { Position = start, Owner = 1, Health = ValleyLife.DogHealth }
                : a with { Health = 0, Harvested = true }).ToArray();
            var roam = new RailwayGame(frame with { Walkers = [], Life = frame.Life with { Animals = animals } });
            var farthest = 0;
            for (var tick = 0; tick < 360; tick++)
            {
                var before = roam.State.Life!.Animals[1];
                roam.Step();
                var after = roam.State.Life!.Animals[1];
                Assert(Math.Abs((after.Heading - before.Heading + 540) % 360 - 180) <= 24);
                farthest = Math.Max(farthest, after.Position.DistanceSquared(start));
            }
            Assert(farthest > 600 * 600 && farthest < 2600 * 2600);
        });
    }
}
