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

internal static class WeaponsChecks
{
    public static void Register()
    {
        Check("river banks, impact and all fifteen grime stages survive replication", () =>
        {
            var initial = new RailwayGame([1], 304);
            var map = initial.Map;
            var start = new GroundPoint(350, 940);
            var supplies = initial.State.Supplies.ToArray();
            supplies[10] = supplies[10] with { Carrier = 1, Available = false };
            var host = new RailwayGame(initial.State with
            {
                Players = [new(1, start)],
                Supplies = supplies,
                Walkers = [new(0, start.Offset(0, 125), 3)]
            });
            var guest = new RailwayGame(host.State);
            host.Input(1, new(0, 0, 0, false, true));
            for (var i = 0; i < RailwayGame.SwingContactTicks; i++) Assert(guest.Apply(host.Step()));
            var beforeContact = host.State.Walkers[0];
            Assert(guest.Apply(host.Step()));
            var hit = host.State.Walkers[0];
            Assert(hit.Health == 2 && hit.Position.Z > beforeContact.Position.Z && hit.HitTick == 1 + RailwayGame.SwingContactTicks && hit.PushZ > 0);
            Assert(guest.State.Walkers[0] == hit && guest.State.Supplies[10].Dirt == 1);
            var resumed = new RailwayGame(JsonSerializer.Deserialize<WorldFrame>(JsonSerializer.Serialize(host.State))!);
            host.Step(); resumed.Step();
            Assert(host.State.Walkers[0] == resumed.State.Walkers[0] && resumed.State.Supplies[10].Dirt == 1);
            var player = new PlayerState(1, start);
            for (var n = 1; n <= 17; n++)
            {
                Walker[] targets = [new(0, start.Offset(0, 110), 2)];
                player = WorldInventory.Swing(map, player, supplies, targets, 4 * n);
                Assert(supplies[10].Dirt == Math.Min(n, WorldInventory.MaxDirt));
            }
            var repaired = 0;
            var bank = new GroundPoint((int)(map.River.Center(0) - map.River.Width(0) - 35), 0);
            Assert(!WorldInventory.ApplyHeld(map, player, supplies, ref repaired));
            Assert(!WorldInventory.ApplyHeld(map, player with { Position = bank, Lift = 30 }, supplies, ref repaired));
            Assert(WorldInventory.ApplyHeld(map, player with { Position = bank }, supplies, ref repaired));
            Assert(supplies[10] is { Dirt: 0, Carrier: 1 } && repaired == 0);
            WorldInventory.Swing(map, player, supplies, [], 90);
            Assert(supplies[10].Dirt == 0);
            foreach (var seed in new[] { -15429, 0, 991 })
            {
                var valley = new ValleyMap(seed);
                for (var z = -ValleyMap.Limit; z <= ValleyMap.Limit; z += 100)
                {
                    var center = new GroundPoint((int)valley.River.Center(z), z);
                    Assert(valley.GroundHeight(center) < RiverChannel.Level);
                    Assert(valley.Track.Clearance(center) > valley.River.Width(z) + 175);
                    Assert(!valley.Shelters.Any(site => site.Bounds.Contains(center, (int)valley.River.Width(z) + 80)));
                }
            }
        });

        Check("barbed walkers move slower and deal double damage", () =>
        {
            var game = new RailwayGame([1], 8);
            var spawn = game.State.Walkers;
            Assert(spawn.Any(w => w.BarbedWire) && spawn.Any(w => !w.BarbedWire));
            Assert(spawn.SequenceEqual(new RailwayGame([1], 8).State.Walkers));

            var player = new PlayerState(1, new(380, 920), Health: 3);
            var walker = new Walker(2, player.Position.Offset(0, RailwayGame.WalkerReach + 45), 2);
            var frame = game.State with { Tick = 20, Players = [player], Walkers = [walker] };
            var regular = new RailwayGame(frame);
            var wrapped = new RailwayGame(frame with { Walkers = [walker with { BarbedWire = true }] });
            regular.Step();
            wrapped.Step();
            Assert(walker.Position.DistanceSquared(regular.State.Walkers[0].Position) >
                walker.Position.DistanceSquared(wrapped.State.Walkers[0].Position));

            walker = walker with { Position = player.Position.Offset(0, 60), BarbedWire = true };
            wrapped = new RailwayGame(frame with { Walkers = [walker] });
            wrapped.Step();
            Assert(wrapped.State.Walkers[0].Attack is { TargetId: 1 } attack && attack.ImpactTick == wrapped.State.Tick + RailwayGame.BarbedWindupTicks);
            Assert(wrapped.State.Players[0].Health == 3);
            for (var i = 0; i < RailwayGame.BarbedWindupTicks; i++) wrapped.Step();
            Assert(wrapped.State.Players[0].Health == 1);
            wrapped = new RailwayGame(frame with { Players = [player with { Health = 1 }], Walkers = [walker] });
            wrapped.Step();
            for (var i = 0; i < RailwayGame.BarbedWindupTicks; i++) wrapped.Step();
            Assert(wrapped.State.Players[0].Health == 0 && wrapped.State.Bodies!.Single().Actor == player.Id);
        });

        Check("wire stays on the corpse until a plain bat is upgraded and the result replicates", () =>
        {
            var initial = new RailwayGame([1], 8);
            var depot = initial.Map.Shelters.First(s => s.Kind == ShelterKind.Depot);
            var bat = initial.State.Supplies.Single(s => s.Kind == ItemKind.Bat);
            Assert(bat.Position == depot.Center && bat.Available);

            var player = new PlayerState(1, new(380, 920));
            var walker = new Walker(2, player.Position.Offset(0, 100), 2, BarbedWire: true);
            var items = initial.State.Supplies.Select(s => s == bat ? s with { Carrier = 1, Available = false } : s).ToArray();
            var host = new RailwayGame(initial.State with { Players = [player], Walkers = [walker], Supplies = items });
            var guest = new RailwayGame(host.State);
            void Step()
            {
                Assert(guest.Apply(host.Step()));
                Assert(guest.State.Walkers.SequenceEqual(host.State.Walkers));
                Assert(guest.State.Supplies.SequenceEqual(host.State.Supplies));
            }

            Assert(WorldInventory.WireSource(host.Map, player, host.State) == null);
            host.Input(1, new(0, 0, 0, false, true));
            Step();
            for (var i = 0; i < RailwayGame.SwingContactTicks; i++) Step();
            Assert(host.State.Walkers[0].Health == 1);
            for (var i = RailwayGame.SwingContactTicks + 1; i < RailwayGame.SwingDurationTicks; i++) Step();
            host.Input(1, new(0, 0, 0, false, true));
            Step();
            for (var i = 0; i < RailwayGame.SwingContactTicks; i++) Step();
            Assert(host.State.Bodies!.Single().Actor == ~walker.Id);
            Assert(WorldInventory.WireSource(host.Map, player, host.State) is { Health: 0, BarbedWire: true });

            var defense = new RailwayGame(host.State with { Repaired = RailwayGame.RepairCost });
            var observer = new RailwayGame(defense.State);
            Assert(observer.Apply(defense.Step()) && defense.State.Walkers[0].Health > 0);
            Assert(defense.State.Bodies![0].Wire == true && observer.State.Bodies![0].Wire == true);
            defense.Input(1, new(0, 0, 0, true, false));
            Assert(observer.Apply(defense.Step()) && observer.State.Bodies![0].Wire == false);
            Assert(WorldInventory.Held(observer.State.Supplies, 1)?.Kind == ItemKind.WireBat);

            var saved = new CrewCheckpoint(SignalCodec.Version, Guid.NewGuid(), true, 1, 1, false, 1, true, [], host.State);
            Assert(CrewLobby.Load(saved.ToJson())?.World?.Walkers[0].BarbedWire == true);
            host.Input(1, new(0, 0, 0, true, false));
            Step();
            Assert(WorldInventory.Held(host.State.Supplies, player.Id) is { Kind: ItemKind.WireBat, Dirt: 2 } held && held.Id == bat.Id);
            Assert(host.State.Walkers[0] is { Health: 0, BarbedWire: false } && host.State.Bodies!.Length == 1);
            saved = saved with { World = host.State };
            var restored = CrewLobby.Load(saved.ToJson())?.World;
            Assert(restored?.Walkers[0].BarbedWire == false && restored.Supplies.Single(s => s.Id == bat.Id).Kind == ItemKind.WireBat);
        });
    }
}
