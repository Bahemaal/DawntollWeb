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

internal static class InventoryChecks
{
    public static void Register()
    {
        Check("throws rise, strike walls, land and resume identically on the host and guest", () =>
        {
            var game = new RailwayGame([1], 49);
            var depot = game.Map.Shelters.First(s => s.Kind == ShelterKind.Depot);
            var side = depot.Walls.First(w => w.Right - w.Left > w.Front - w.Back);
            var near = new GroundPoint((side.Left + side.Right) / 2, side.Front + 55);
            var player = game.State.Players[0] with { Position = near, Heading = 180 };
            var stock = game.State.Supplies.ToArray();
            stock[0] = stock[0] with { Available = false, Carrier = player.Id };
            game = new(game.State with { Players = [player], Supplies = stock });
            var guest = new RailwayGame(game.State);
            game.Input(1, new(0, 0, 180, true, false));
            Assert(guest.Apply(game.Step()));
            var launch = game.State.Supplies[0].Flight!;
            Assert(launch.Rise > 0 && launch.Elevation > 100 && WorldInventory.Held(game.State.Supplies, 1) == null);
            Assert(guest.Apply(game.Step()) && game.State.Supplies[0].Flight!.Elevation > launch.Elevation);
            var save = new CrewCheckpoint(SignalCodec.Version, Guid.NewGuid(), true, 1, 1, false, 1, true, [], game.State);
            var resumed = new RailwayGame(CrewLobby.Load(save.ToJson())!.World!);
            for (var i = 0; i < 20; i++)
            {
                Assert(guest.Apply(game.Step()));
                resumed.Step();
                Assert(game.State.Supplies[0] == guest.State.Supplies[0] && game.State.Supplies[0] == resumed.State.Supplies[0]);
            }
            Assert(game.State.Supplies[0] is { Flight: null, Available: true } && game.State.Supplies[0].Position.Z >= side.Front);
        });

        Check("rail bends and damaged wall and roof bays reproduce from the world seed", () =>
        {
            var a = new ValleyMap(11);
            var b = new ValleyMap(11);
            var c = new ValleyMap(172);
            Assert(a.Track.Center(0) == 0 && a.Track.Center(9000) != 0 && a.Track.Center(9000) != c.Track.Center(9000));
            Assert(a.Shelters.Zip(b.Shelters).All(pair => pair.First.Shell.Panels.SequenceEqual(pair.Second.Shell.Panels) && pair.First.Shell.Roof.SequenceEqual(pair.Second.Shell.Roof)));
            Assert(a.Shelters.Any(s => s.Shell.Panels.Any(p => p.Sill == 0)));
            Assert(!a.FreightCar.Shell.Panels.SequenceEqual(c.FreightCar.Shell.Panels));
            Assert(a.Shelters.Any(s => Math.Abs(s.Center.Z) > 6400));
            Assert(a.Defense!.Sockets.SequenceEqual(b.Defense!.Sockets));
            foreach (var site in a.Shelters.Where(s => !s.IsRailcar))
            {
                var defense = a.Defense.Sites.FirstOrDefault(candidate => candidate.Shelter == site);
                if (defense == null) Assert(site.Walls.Length * 2 < site.Shell.Panels.Length);
                else
                {
                    var breaches = a.Defense.Sockets.Where(socket => socket.SiteId == defense.Id).ToArray();
                    Assert(breaches.Length == 2 && breaches.All(socket => a.CanStand(socket.Position, 0)));
                    Assert(a.CanStand(site.Door, 0));
                }
                foreach (var panel in site.Shell.Panels)
                    foreach (var other in site.Shell.Panels.Where(p => p != panel))
                        Assert(!panel.Bounds.Overlaps(other.Bounds));
                foreach (var roof in site.Shell.Roof)
                {
                    Assert(site.RoofUnderside(roof, roof.Bounds.Left) >= site.WallHeight && site.RoofUnderside(roof, roof.Bounds.Right) >= site.WallHeight);
                    Assert(site.Shell.Panels.Any(p => (p.Crown > 0 || p.Sill >= site.WallHeight) && p.Bounds.Overlaps(roof.Bounds)));
                }
            }
        });

        Check("each house has a portable candle which survives a throw and checkpoint reload", () =>
        {
            var game = new RailwayGame([1], 23);
            var frame = game.State;
            var houses = game.Map.Shelters.Where(s => !s.IsRailcar).ToArray();
            var candles = frame.Supplies.Where(s => s.Kind == ItemKind.Candle).ToArray();
            Assert(houses.All(h => candles.Count(c => h.Bounds.Contains(c.Position)) == 1));
            var save = new CrewCheckpoint(SignalCodec.Version, Guid.NewGuid(), true, 1, 1, false, 1, true, [], frame);
            var prior = save with { World = frame with { Supplies = frame.Supplies.Take(WorldInventory.FirstCandle).ToArray() } };
            Assert(CrewLobby.Load(prior.ToJson()) == null);
            var candle = candles[0];
            var player = frame.Players[0] with { Position = candle.Position };
            WorldInventory.Handle(game.Map, player, frame.Supplies);
            Assert(WorldInventory.Held(frame.Supplies, player.Id)?.Id == candle.Id);
            WorldInventory.Handle(game.Map, player, frame.Supplies);
            Assert(frame.Supplies[candle.Id].Flight != null);
            var restored = CrewLobby.Load(save.ToJson())!.World!;
            for (var i = 0; i < 30; i++) WorldInventory.Advance(game.Map, restored.Supplies);
            Assert(restored.Supplies[candle.Id] is { Available: true, Carrier: 0, Flight: null, Kind: ItemKind.Candle });
        });

        Check("only a wrench installs local salvage once and replicas restore the same solid wall", () =>
        {
            var game = new RailwayGame([1], 23, layout: 1);
            var repair = game.Map.Repairs[0];
            var player = game.State.Players[0] with { Position = repair.Fallen };
            var items = game.State.Supplies.ToArray();
            var count = 0;
            Assert(WorldInventory.NearUnrepairedWall(game.Map, repair.Fallen, items) && WorldInventory.NearUnrepairedWall(game.Map, repair.Socket, items));
            Assert(!WorldInventory.ApplyHeld(game.Map, player, items, ref count));
            WorldInventory.Handle(game.Map, player, items);
            Assert(WorldInventory.Held(items, 1)?.Id == repair.Id);
            WorldInventory.Handle(game.Map, player, items);
            Assert(items[repair.Id].Flight != null);
            items[repair.Id] = items[repair.Id] with { Position = repair.Fallen, Flight = null };
            items[10] = items[10] with { Available = false, Carrier = 1 };
            Assert(WorldInventory.Nearby(game.Map, player, items, 0).Kind == InteractionKind.Rebuild);
            game = new(game.State with { Players = [player], Supplies = items });
            var guest = new RailwayGame(game.State);
            game.Input(1, new(0, 0, 0, false, true));
            Assert(guest.Apply(game.Step()));
            Assert(game.State.Supplies[repair.Id] is { FittedAt: 1, Available: false } && game.State.Repaired == 0);
            var resumed = new RailwayGame(game.State);
            foreach (var world in new[] { game, guest, resumed })
            {
                Assert(!world.Map.CanStand(repair.Socket, 0));
                Assert(!WorldInventory.NearUnrepairedWall(world.Map, repair.Fallen, world.State.Supplies));
                Assert(world.Map.Repairs.Count(r => r.Site.Walls.Contains(r.Bounds)) == 1);
                Assert(WorldInventory.Nearby(world.Map, player, world.State.Supplies, 0).Kind != InteractionKind.Rebuild);
            }
            for (var i = 0; i < WallRepair.Duration; i++) Assert(guest.Apply(game.Step()));
            Assert(game.State.Supplies.SequenceEqual(guest.State.Supplies));
        });

        Check("jump replicates and resumes midair without retriggering", () =>
        {
            var host = new RailwayGame([1], 219);
            var guest = new RailwayGame(host.State);
            host.Input(1, new(0, 0, 180, false, false, Jump: true));
            Assert(guest.Apply(host.Step()));
            var airborne = host.State.Players[0];
            Assert(airborne.Lift > 0 && airborne.LastSwingTick == 0 && guest.State.Players[0] == airborne);
            var restored = new RailwayGame(host.State);
            host.Input(1, new(0, 0, 180, false, false, Jump: true));
            var peak = airborne.Lift;
            for (var i = 0; i < 15; i++)
            {
                Assert(guest.Apply(host.Step()));
                restored.Step();
                var player = host.State.Players[0];
                peak = Math.Max(peak, player.Lift);
                Assert(player == guest.State.Players[0] && player.Lift == restored.State.Players[0].Lift);
            }
            Assert(peak > 100 && host.State.Players[0].Lift == 0 && host.State.Players[0].VerticalSpeed == 0);
        });

        Check("all twelve items fit in the shared railcar rack and can be retrieved after reopening", () =>
        {
            var initial = new RailwayGame([1, 2], 786);
            var one = new PlayerState(1, initial.Map.Rack);
            var items = initial.State.Supplies.ToArray();
            var repair = 0;
            for (var i = 0; i < WorldInventory.RackItemCount; i++)
            {
                var pickup = one with { Position = items[i].Position };
                WorldInventory.Handle(initial.Map, pickup, items);
                Assert(WorldInventory.Held(items, 1)?.Id == items[i].Id);
                WorldInventory.ApplyHeld(initial.Map, one, items, ref repair);
                Assert(items[i].Stowed && items[i].Available && items[i].Carrier == 0);
            }
            var snapshot = initial.State with { Supplies = items };
            var checkpoint = new CrewCheckpoint(SignalCodec.Version, Guid.NewGuid(), true, 1, 1, false, 2, true,
                [new(2, new string('x', 64))], snapshot);
            var reloaded = CrewLobby.Load(checkpoint.ToJson())!.World!;
            Assert(reloaded.Supplies.Count(s => s.Stowed) == WorldInventory.RackItemCount);
            var host = new RailwayGame(reloaded with { Players = [one, new(2, initial.Map.RackSlot(11))] });
            var guest = new RailwayGame(host.State);
            host.Input(2, new(0, 0, 0, true, false));
            Assert(guest.Apply(host.Step()));
            Assert(WorldInventory.Held(guest.State.Supplies, 2) is { Kind: ItemKind.Bat, Stowed: false });
            Assert(guest.State.Supplies.Count(s => s.Stowed) == 11);
        });

        Check("crew can share carried meat from the rack after reopening a save", () =>
        {
            var game = new RailwayGame([1, 2], 786);
            var frame = game.State;
            var players = new[] { new PlayerState(1, game.Map.Rack), new PlayerState(2, game.Map.Rack) };
            var supplies = frame.Supplies.ToArray();
            supplies[10] = supplies[10] with { Carrier = 2, Available = false };
            var slot = WorldInventory.FirstMeat;
            supplies[slot] = supplies[slot] with { Carrier = 1, Quantity = 3 };
            var save = new CrewCheckpoint(SignalCodec.Version, Guid.NewGuid(), true, 1, 1, false, 2, true,
                [new(2, new string('x', 64))], frame with { Players = players, Supplies = supplies });
            var restored = CrewLobby.Load(save.ToJson())!.World!;
            var meat = WorldInventory.Held(restored.Supplies, 1)!;
            Assert(meat is { Kind: ItemKind.Meat, Quantity: 3 });

            var repair = 0;
            Assert(WorldInventory.ApplyHeld(game.Map, players[0], restored.Supplies, ref repair));
            var stored = restored.Supplies.Single(s => s.Id == meat.Id);
            Assert(stored is { Stowed: true, Available: true, Carrier: 0, Quantity: 3 });
            Assert(WorldInventory.ApplyHeld(game.Map, players[1], restored.Supplies, ref repair));
            Assert(restored.Supplies.Where(s => s.Stowed).Select(s => s.Position).Distinct().Count() == 2);
            WorldInventory.Handle(game.Map, players[1] with { Position = stored.Position }, restored.Supplies);
            Assert(WorldInventory.Held(restored.Supplies, 2) is { Kind: ItemKind.Meat, Quantity: 3, Stowed: false });
        });

        Check("unoccupied preview world has moving walkers", () =>
        {
            var world = new RailwayGame([], 80);
            var before = world.State.Walkers.ToArray();
            for (var i = 0; i < 20; i++) world.Step();
            Assert(!world.State.Walkers.SequenceEqual(before) && world.State.Players.Length == 0);
        });

        Check("replicas apply ordered deltas and identify damaged supplies", () =>
        {
            var host = new RailwayGame([1, 2], 17);
            var guest = new RailwayGame(host.State);
            host.Input(1, new(100, 0, 90, false, false));
            for (var i = 0; i < 30; i++) Assert(guest.Apply(host.Step()));
            Assert(guest.State.Players.SequenceEqual(host.State.Players));
            var sum = RailwayGame.Checks(host.State);
            var supplies = host.State.Supplies.Reverse().ToArray();
            Assert(sum.SequenceEqual(RailwayGame.Checks(host.State with { Supplies = supplies })));
            var changed = Array.FindIndex(supplies, s => s.Kind == ItemKind.Part && s.Available);
            supplies[changed] = supplies[changed] with { Available = false };
            var damaged = new RailwayGame(host.State with { Supplies = supplies });
            Assert(!sum.SequenceEqual(RailwayGame.Checks(damaged.State)));
            damaged.RepairRegions(host.State.Supplies.Where(s => s.Id / 4 == supplies[changed].Id / 4).ToArray());
            Assert(sum.SequenceEqual(RailwayGame.Checks(damaged.State)));
            host.Step();
            Assert(!guest.Apply(host.Step()));
        });
    }
}
