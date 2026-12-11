using Dawntoll.Core.Multiplayer;
using Dawntoll.Core.Networking;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.World;
using static Dawntoll.Tests.CheckSuite;

namespace Dawntoll.Tests.Checks.World;

internal static class WateringChecks
{
    public static void Register() => Check("animals visit riverbanks, drink, interrupt and resume identically", Run);

    private static void Run()
    {
        var initial = new RailwayGame([1], 97);
        var map = initial.Map;
        var animal = initial.State.Life!.Animals.First(a => a.Kind == AnimalKind.Deer);
        var shore = Enumerable.Range(-20, 40).Select(index =>
        {
            var z = index * 100;
            return new GroundPoint((int)Math.Round(map.River.Center(z) - map.River.Width(z) - 60), z);
        }).First(point => map.CanStand(point.Offset(-250, 0), 45) && map.CanStand(point, 45));
        var players = new[] { new PlayerState(1, new(-10000, -10000)) };
        var animals = initial.State.Life.Animals.Select(a => a.Id == animal.Id
            ? a with { Home = shore, Position = shore.Offset(-200, 0), Heading = 90, Watering = new(shore, 500) }
            : a with { Health = 0, Harvested = true }).ToArray();
        var frame = initial.State with
        {
            Tick = 100,
            Players = players,
            Walkers = initial.State.Walkers.Select(w => w with { Health = 0 }).ToArray(),
            Life = initial.State.Life with { Animals = animals }
        };
        var host = new RailwayGame(frame);
        var guest = new RailwayGame(frame);
        for (var tick = 0; tick < 100 && host.State.Life!.Animals[animal.Id].Watering?.DrinkingSince == 0; tick++)
            Assert(guest.Apply(host.Step()));
        var drinking = host.State.Life!.Animals[animal.Id];
        Assert(drinking.Watering is { DrinkingSince: > 0 } && drinking.Speed == 0, "Animal stops to drink on the bank");
        Assert(map.River.BankDistance(drinking.Position) is >= 30 and <= 100, "Animal stays at the water's edge");

        var save = new CrewCheckpoint(SignalCodec.Version, Guid.NewGuid(), true, 1, 1, false, 1, true, [], host.State);
        var restored = new RailwayGame(CrewLobby.Load(save.ToJson())!.World!);
        for (var tick = 0; tick < 60; tick++)
        {
            Assert(guest.Apply(host.Step()));
            restored.Step();
            Assert(restored.State.Life!.Animals.SequenceEqual(host.State.Life!.Animals));
        }
        Assert(host.State.Life!.Animals[animal.Id].Watering == null, "Drinking ends without permanent immobilization");

        var frightened = new RailwayGame(frame with
        {
            Players = [players[0] with { Position = drinking.Position.Offset(-150, 0) }],
            Life = frame.Life! with { Animals = frame.Life!.Animals.Select(a => a.Id == animal.Id ? drinking : a).ToArray() },
            Tick = guest.State.Tick
        });
        frightened.Step();
        Assert(frightened.State.Life!.Animals[animal.Id].Watering == null, "Threats interrupt a visit to the river");

        var visits = 0;
        for (var period = 1; period <= 16; period++)
        {
            var tick = period * 600 - animal.Id * 37;
            var candidate = animal with { Home = shore, Position = shore.Offset(-200, 0), Heading = 90 };
            var trial = new RailwayGame(frame with
            {
                Tick = tick - 1,
                Voyage = new(0, tick - 1, Core.Simulation.Voyages.VoyagePhase.Repair, tick - 1),
                Life = frame.Life! with { Animals = frame.Life!.Animals.Select(a => a.Id == animal.Id ? candidate : a).ToArray() }
            });
            trial.Step();
            if (trial.State.Life!.Animals[animal.Id].Watering != null) visits++;
        }
        Assert(visits is > 0 and < 16, "River visits happen by a deterministic chance, not on every attempt");
    }
}
