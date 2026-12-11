using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.Multiplayer;
using Dawntoll.Core.Networking;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.Simulation.Voyages;

namespace Dawntoll.Tests;

internal static class VoyageProgressionChecks
{
    public static void Run()
    {
        var original = new RailwayGame([27, 31, 33], 97);
        var dog = original.State.Life!.Animals.First(animal => animal.Kind == AnimalKind.Wolf) with
        {
            Owner = 27,
            Name = "Бублик",
            Health = 4
        };
        Require(CompanionJourney.Label(dog) == "Бублик Занозы", "Custom dog label includes owner's genitive");
        Require(CompanionJourney.Label(dog with { Name = null, Owner = 31 }) == "Собака Зёмы", "Default dog label includes owner's genitive");
        Require(CompanionJourney.Label(dog with { Name = null, Owner = 33 }) == "Собака Альфредо", "Indeclinable name stays intact");

        for (var leg = 0; leg < Voyage.MaximumLevel; leg++)
        {
            var voyage = new Voyage(leg, 10000, VoyagePhase.Repair, 10000);
            Require(voyage.RequiredParts == 4 + leg, "Each level needs one additional part");
            Require(voyage.SunriseAt(original.State.Layout) == 12400 + leg * 50, "Each level grants five extra repair seconds");
            Require(voyage.HoldTicks == (leg + 1) * 600, "Survival remains one minute per level");

            var frame = original.State with
            {
                Tick = voyage.Arrival + 1,
                Voyage = voyage,
                Walkers = original.State.Walkers.Select(walker => walker with { Health = 0 }).ToArray()
            };
            for (var part = 0; part < voyage.RequiredParts; part++)
            {
                var supplies = frame.Supplies.ToArray();
                supplies[part] = supplies[part] with { Carrier = 27, Available = false };
                var players = frame.Players.ToArray();
                players[0] = players[0] with { Position = RailwayGame.Train };
                var host = new RailwayGame(frame with { Supplies = supplies, Players = players });
                var guest = new RailwayGame(host.State);
                host.Input(27, new(0, 0, 0, false, true));
                Require(guest.Apply(host.Step()), "Installation delta applies on a guest");
                frame = host.State;
                Require(frame.Repaired == part + 1, "Additional part fits the locomotive");
                Require(frame.Voyage.Phase == (part + 1 == voyage.RequiredParts ? VoyagePhase.Hold : VoyagePhase.Repair),
                    "Only the final required part starts the hold");
                Require(guest.State.Voyage == frame.Voyage, "Host and guest share the objective phase");
            }

            var deadline = voyage.SunriseAt(frame.Layout);
            Require(voyage.Evaluate(frame with { Repaired = voyage.RequiredParts - 1, Tick = deadline - 1 }).Phase == VoyagePhase.Repair,
                "Repair is possible until the per-level deadline");
            Require(voyage.Evaluate(frame with { Repaired = voyage.RequiredParts - 1, Tick = deadline }).Loss == Loss.Dawn,
                "Missing a part at sunrise ends the voyage");

            var life = frame.Life! with { Animals = frame.Life!.Animals.Select(animal => animal.Id == dog.Id ? dog : animal).ToArray() };
            var since = frame.Tick + 10;
            var victory = frame with
            {
                Tick = since + Voyage.VictoryTicks - 1,
                Departed = true,
                Life = life,
                Voyage = frame.Voyage with { Phase = VoyagePhase.Victory, Since = since }
            };
            var departing = new RailwayGame(victory);
            var replica = new RailwayGame(victory);
            Require(replica.Apply(departing.Step()), "Arrival or final victory replicates");
            Require(replica.State.Life!.Animals.SequenceEqual(departing.State.Life!.Animals), "Companion transfer is deterministic");

            ReturnPass[] passes = [new(31, new('a', 64)), new(33, new('b', 64))];
            var checkpoint = new CrewCheckpoint(SignalCodec.Version, Guid.NewGuid(), true, 27, 27, false, 3, true, passes, departing.State);
            Require(CrewLobby.Load(checkpoint.ToJson())?.World is not null, "Each level and arrival is saveable");
            if (voyage.FinalLevel)
            {
                Require(departing.State.Voyage.Completed && departing.State.Voyage.Level == 7, "The seventh level ends the campaign");
                for (var tick = 0; tick < 60; tick++) departing.Step();
                Require(departing.State.Voyage.Completed, "Final victory never generates an eighth level");
            }
            else
            {
                var survivor = departing.State.Life!.Animals[dog.Id];
                Require(survivor.Owner == dog.Owner && survivor.Name == dog.Name && survivor.Health == dog.Health,
                    "Companion identity and health survive the journey");
                Require(departing.Map.CanStand(survivor.Position, 45), "Companion arrives on clear ground");
                Require(departing.State.Voyage.Leg == leg + 1 && departing.State.Repaired == 0, "The next station starts a fresh repair");
            }
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
