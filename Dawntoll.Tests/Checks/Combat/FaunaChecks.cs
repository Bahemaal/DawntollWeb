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

namespace Dawntoll.Tests.Checks.Combat;

internal static class FaunaChecks
{
    public static void Register()
    {
        Check("deer withstand two weapon hits and bears attack both players and walkers", () =>
        {
            var frame = new RailwayGame([1], 7281).State;
            var origin = new GroundPoint(350, 790);
            var animals = frame.Life!.Animals.Select(a => a with { Health = 0, Harvested = true }).ToArray();
            var deer = animals.First(a => a.Kind == AnimalKind.Deer);
            animals[deer.Id] = deer with { Position = origin, Health = 2, Harvested = false };
            var armed = frame with
            {
                Players = [new(1, origin)],
                Walkers = [],
                Supplies = frame.Supplies.Select(s => s.Kind == ItemKind.Bat ? s with { Kind = ItemKind.WireBat, Carrier = 1, Available = false } : s).ToArray(),
                Life = frame.Life with { Animals = animals }
            };
            var hunt = new RailwayGame(armed);
            void SwingAtDeer()
            {
                for (var i = 0; i <= RailwayGame.SwingContactTicks; i++)
                {
                    var position = hunt.State.Players[0].Position;
                    var target = hunt.State.Life!.Animals[deer.Id].Position;
                    var move = position.DistanceSquared(target) > 120 * 120 ? 100 : 0;
                    hunt.Input(1, new(move, 0, HeadingToward(position, target), false, i == 0, Sprint: true));
                    hunt.Step();
                }
            }
            SwingAtDeer();
            Assert(hunt.State.Life!.Animals[deer.Id].Health == 1);
            hunt.Input(1, new(0, 0, 0, false, false));
            for (var i = RailwayGame.SwingContactTicks + 1; i < RailwayGame.SwingDurationTicks; i++) hunt.Step();
            SwingAtDeer();
            Assert(hunt.State.Life!.Animals[deer.Id].Health == 0);
            var carcass = hunt.State.Life.Animals[deer.Id].Position;
            for (var i = 0; i < 10 && hunt.State.Players[0].Position.DistanceSquared(carcass) > 55 * 55; i++)
            {
                hunt.Input(1, new(100, 0, HeadingToward(hunt.State.Players[0].Position, carcass), false, false));
                hunt.Step();
            }
            var heading = HeadingToward(hunt.State.Players[0].Position, carcass);
            hunt.Input(1, new(0, 0, heading, false, false, Drop: true));
            hunt.Step();
            for (var i = 0; i < 8 && WorldInventory.Held(hunt.State.Supplies, 1) == null; i++)
            {
                var position = hunt.State.Players[0].Position;
                var move = position.DistanceSquared(carcass) > 160 * 160 ? 100 : 0;
                hunt.Input(1, new(move, 0, HeadingToward(position, carcass), true, false));
                hunt.Step();
            }
            Assert(WorldInventory.Held(hunt.State.Supplies, 1) is { Kind: ItemKind.Meat, Quantity: 3 });

            var bear = animals.First(a => a.Kind == AnimalKind.Bear);
            animals[bear.Id] = bear with { Position = origin, Home = origin, Health = ValleyLife.HealthFor(AnimalKind.Bear), Harvested = false };
            animals[deer.Id] = animals[deer.Id] with { Health = 0, Harvested = true };
            var walker = frame.Walkers[0] with { Health = 2, Position = origin.Offset(45, 0) };
            var encounter = new RailwayGame(frame with
            {
                Tick = 30,
                Players = [new(1, origin.Offset(95, 0))],
                Walkers = [walker],
                Life = frame.Life with { Animals = animals }
            });
            encounter.Step();
            Assert(encounter.State.Walkers[0].Health == 0);
            for (var i = 0; i < 15; i++) encounter.Step();
            Assert(encounter.State.Players[0].Health == 2);
            Assert(ValleyLife.MeatFor(AnimalKind.Bear) > ValleyLife.MeatFor(AnimalKind.Deer));
        });
    }
}
