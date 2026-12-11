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

internal static class MovementChecks
{
    public static void Register()
    {
        Check("seeded terrain, structures and walkable entrances agree for host and replica", () =>
        {
            var landscapes = new HashSet<int>();
            for (var seed = 0; seed < 16; seed++)
            {
                var host = new RailwayGame([1], seed);
                var replica = new RailwayGame(host.State);
                var highest = 0;
                for (var z = 0; z <= ValleyMap.Cells; z++)
                    for (var x = 0; x <= ValleyMap.Cells; x++)
                    {
                        var height = host.Map.Corner(x, z);
                        Assert(height == replica.Map.Corner(x, z));
                        highest = Math.Max(highest, height);
                    }
                landscapes.Add(highest);
                Assert(highest > 900 && host.Map.GroundHeight(RailwayGame.Train) == 0);
                for (var z = -ValleyMap.Limit; z <= ValleyMap.Limit; z += ValleyMap.Cell)
                    Assert(host.Map.GroundHeight(new((int)host.Map.Track.Center(z), z)) == 0);
                var clearing = Enumerable.Range(0, 12).Select(z => host.Map.GroundHeight(new(1080, 1800 + z * 79))).ToArray();
                Assert(clearing.Max() > clearing.Min());
                Assert(host.State.Supplies.Where(s => s.Kind == ItemKind.Part).All(s => host.Map.OpenGround(s.Position, 200)));
                Assert(host.Map.Shelters.Select(s => s.Bounds).SequenceEqual(replica.Map.Shelters.Select(s => s.Bounds)));
                foreach (var site in host.Map.Shelters)
                {
                    var door = site.Door;
                    var outside = site.IsRailcar ? door.Offset(180, 0) : door.Offset(0, 180);
                    Assert(host.Map.Move(outside, site.Center.X - outside.X, site.Center.Z - outside.Z) == site.Center);
                    Assert(host.Map.Move(site.Center, outside.X - site.Center.X, outside.Z - site.Center.Z) == outside);
                    Assert(site.Walls.Length > 0 && site.Walls.All(w => !host.Map.CanStand(new((w.Left + w.Right) / 2, (w.Back + w.Front) / 2))));
                    Assert(host.Map.WalkingHeight(site.Center) == site.FloorHeight);
                    Assert(host.Map.WalkingHeight(door) == site.FloorHeight);
                    Assert(site.FloorHeight - host.Map.GroundHeight(site.Center) >= 16);
                    Assert(host.Map.WalkingHeight(outside) == host.Map.GroundHeight(outside));
                }
            }
            Assert(landscapes.Count > 10);
        });

        Check("seeded pine trunks stop movement and restored occupants can walk clear", () =>
        {
            for (var seed = 0; seed < 8; seed++)
            {
                var host = new RailwayGame([1], seed);
                var map = host.Map;
                var trees = map.Forest.Trees;
                Assert(trees.Count > 10 && map.CanStand(host.State.Players[0].Position));
                Assert(host.State.Walkers.All(w => map.CanStand(w.Position)));
                var crew = host.State.Players[0].Position;
                var approach = host.State.Walkers.Where(w =>
                    w.Position.Z < crew.Z && Math.Abs(w.Position.X - crew.X) < (crew.Z - w.Position.Z) / 2 &&
                    WorldInventory.Reachable(map, crew, w.Position, 2100)).ToArray();
                Assert(host.State.Walkers.Length == 32 && approach.Length >= 2);
                var tree = trees.First(t => Math.Abs(t.Position.X) < 6100 && Math.Abs(t.Position.Z) < 6100);
                Assert(!map.CanStand(tree.Position));
                var side = tree.Position.Offset(-70, 0);
                var stopped = map.Move(side, 150, 0);
                Assert(stopped.X < tree.Position.X && map.CanStand(stopped));
                var old = host.State;
                var replica = new RailwayGame(old with
                {
                    Players = [old.Players[0] with { Position = tree.Position }],
                    Walkers = [old.Walkers[0] with { Position = tree.Position }]
                });
                Assert(trees.SequenceEqual(replica.Map.Forest.Trees));
                Assert(replica.Map.CanStand(replica.State.Players[0].Position) && replica.Map.CanStand(replica.State.Walkers[0].Position));
                Assert(replica.Map.Move(side, 150, 0) == stopped);
            }
        });

        Check("held sprint, walker facing and damage survive deltas", () =>
        {
            var game = new RailwayGame([1], 17);
            var start = game.State.Players[0].Position;
            int Move(bool sprint)
            {
                var previous = game.State.Players[0].Position.X;
                game.Input(1, new(100, 0, 90, false, false, sprint));
                game.Step();
                return game.State.Players[0].Position.X - previous;
            }
            Assert(Move(false) == 45 && Move(true) == 78 && Move(true) == 78 && Move(false) == 45);
            game = new(game.State with { Tick = 18, Walkers = [new(2, start.Offset(-110, 0), 2)], Players = [new(1, start, Health: 2)] });
            var guest = new RailwayGame(game.State);
            for (var i = 0; i < 3; i++) Assert(guest.Apply(game.Step()));
            Assert(game.State.Walkers[0].Heading == 90 && guest.State.Walkers[0].Heading == 90);
            for (var i = 0; i < 5; i++) Assert(guest.Apply(game.Step()));
            Assert(game.State.Players[0].Health == 1 && game.State.Players[0].LastHitTick >= 20 && guest.State.Players[0] == game.State.Players[0]);
            Assert(guest.State.Seed == 17);
        });

        Check("single-slot interactions, weapon hits and ownership replicate", () =>
        {
            var initial = new RailwayGame([1, 2], 8).State;
            var start = new GroundPoint(380, 920);
            var items = initial.Supplies.Select(s => s with { Position = new(-2300, 900) }).ToArray();
            items[10] = items[10] with { Position = start };
            var host = new RailwayGame(initial with { Supplies = items, Players = [new(1, start), new(2, start)], Walkers = [new(2, start.Offset(0, 90), 2)] });
            var guest = new RailwayGame(host.State);
            void Step()
            {
                Assert(guest.Apply(host.Step()));
                Assert(guest.State.Supplies.SequenceEqual(host.State.Supplies) && guest.State.Players.SequenceEqual(host.State.Players));
            }
            host.Input(1, new(0, 0, 0, false, true)); Step();
            Assert(host.State.Walkers[0].Health == 2 && host.State.Players[0].LastSwingTick == 0);
            Assert(WorldInventory.Nearby(host.Map, host.State.Players[0], host.State.Supplies, 0).Item?.Kind == ItemKind.Wrench);
            host.Input(1, new(0, 0, 0, true, false)); host.Input(1, new(0, 0, 0, false, false));
            host.Input(2, new(0, 0, 0, true, false)); Step();
            Assert(WorldInventory.Held(host.State.Supplies, 1)?.Kind == ItemKind.Wrench && WorldInventory.Held(host.State.Supplies, 2) == null);
            host.Input(1, new(0, 0, 0, false, true)); Step();
            Assert(host.State.Walkers[0].Health == 2);
            for (var i = 0; i < RailwayGame.SwingContactTicks; i++) Step();
            Assert(host.State.Walkers[0].Health == 1);
            host.Input(1, new(0, 0, 0, false, false, Drop: true)); Step();
            Assert(host.State.Supplies[10].Available && WorldInventory.Held(host.State.Supplies, 1) == null);

            var repair = 0;
            var player = new PlayerState(1, start);
            items = host.State.Supplies.ToArray();
            items[11] = items[11] with { Position = start.Offset(0, 60) };
            WorldInventory.Handle(host.Map, player, items);
            Assert(WorldInventory.Held(items, 1)?.Kind == ItemKind.Bat && items[10].Available);
            var enemy = new[] { new Walker(2, start.Offset(0, 140), 2) };
            WorldInventory.Swing(host.Map, player, items, enemy, 10);
            Assert(enemy[0].Health == 1);
            WorldInventory.Handle(host.Map, player, items);
            items[0] = items[0] with { Position = start };
            WorldInventory.Handle(host.Map, player, items);
            Assert(WorldInventory.Held(items, 1)?.Kind == ItemKind.Part && items[11].Available);
            WorldInventory.ApplyHeld(host.Map, player with { Position = RailwayGame.Train }, items, ref repair);
            Assert(repair == 1 && WorldInventory.Held(items, 1) == null);
        });

        Check("a swing takes priority at the rack and reaches the aimed target on its contact tick", () =>
        {
            var initial = new RailwayGame([1], 8);
            var player = new PlayerState(1, initial.Map.Rack);
            var items = initial.State.Supplies.ToArray();
            items[11] = items[11] with { Carrier = player.Id, Available = false };
            var side = new Walker(0, player.Position.Offset(70, 80), 2);
            var aimed = new Walker(1, player.Position.Offset(0, 170), 2);
            var frame = initial.State with { Players = [player], Supplies = items, Walkers = [side, aimed] };
            var host = new RailwayGame(frame);
            var guest = new RailwayGame(host.State);

            Assert(WorldInventory.Nearby(host.Map, player, items, 0).Kind == InteractionKind.Store);
            Assert(WorldInventory.Nearby(host.Map, player, items, 0, walkers: host.State.Walkers).Kind == InteractionKind.Attack);
            host.Input(player.Id, new(0, 0, 0, false, true));
            Assert(guest.Apply(host.Step()));
            Assert(host.State.Players[0].SwingItem == items[11].Id);
            Assert(host.State.Walkers.All(w => w.Health == 2));
            Assert(WorldInventory.Held(host.State.Supplies, player.Id) is { Stowed: false });

            var save = new CrewCheckpoint(SignalCodec.Version, Guid.NewGuid(), true, 1, 1, false, 1, true, [], host.State);
            var resumed = new RailwayGame(CrewLobby.Load(save.ToJson())!.World!);
            for (var i = 1; i <= RailwayGame.SwingContactTicks; i++)
            {
                Assert(guest.Apply(host.Step()));
                resumed.Step();
                Assert(host.State.Walkers.SequenceEqual(guest.State.Walkers) && host.State.Walkers.SequenceEqual(resumed.State.Walkers));
                if (i < RailwayGame.SwingContactTicks) Assert(host.State.Walkers.All(w => w.Health == 2));
            }
            Assert(host.State.Walkers.Single(w => w.Id == aimed.Id).Health == 1);
            Assert(host.State.Walkers.Single(w => w.Id == side.Id).Health == 2);
            Assert(host.State.Players[0].SwingItem == null && WorldInventory.Held(host.State.Supplies, player.Id)?.Dirt == 1);

            var atRest = new RailwayGame(frame with { Walkers = [aimed with { Position = player.Position.Offset(0, -170) }] });
            atRest.Input(player.Id, new(0, 0, 0, false, true));
            atRest.Step();
            Assert(atRest.State.Supplies.Single(item => item.Id == items[11].Id) is { Stowed: true, Carrier: 0 });

            var dropping = new RailwayGame(frame);
            dropping.Input(player.Id, new(0, 0, 0, false, true));
            dropping.Step();
            dropping.Input(player.Id, new(0, 0, 0, false, false, Drop: true));
            for (var i = 0; i < RailwayGame.SwingContactTicks; i++) dropping.Step();
            Assert(dropping.State.Walkers.All(w => w.Health == 2));
            Assert(dropping.State.Players[0].SwingItem == null && WorldInventory.Held(dropping.State.Supplies, player.Id) == null);
        });

        Check("running through an infected causes contact damage on host and guest", () =>
        {
            var initial = new RailwayGame([1], 8);
            var at = new GroundPoint(380, 920);
            var host = new RailwayGame(initial.State with { Tick = 100, Players = [new(1, at)], Walkers = [new(0, at.Offset(0, 47), 3)] });
            var guest = new RailwayGame(host.State);
            host.Input(1, new(100, 0, 0, false, false, Sprint: true));
            Assert(guest.Apply(host.Step()));
            Assert(host.State.Players[0].Position != at && host.State.Players[0].Health == 2);
            Assert(guest.State.Players.SequenceEqual(host.State.Players));
            Assert(RailwayGame.PlayerReach * 5 == RailwayGame.WalkerReach * 6);
        });

        Check("the repaired locomotive calls distant walkers toward the nearest living crewmate", () =>
        {
            var initial = new RailwayGame([1, 2], 8);
            var at = new GroundPoint(420, 4200);
            var host = new RailwayGame(initial.State with
            {
                Tick = 100,
                Repaired = 4,
                Walkers = [new(0, at, 3)],
                Players = [new(1, at.Offset(0, 2800)), new(2, at.Offset(0, -3400))]
            });
            var guest = new RailwayGame(host.State);
            Assert(guest.Apply(host.Step()));
            Assert(host.State.Walkers[0].Position.Z > at.Z);
            Assert(guest.State.Walkers.SequenceEqual(host.State.Walkers));
        });

        Check("a walker windup keeps its target and can be dodged or interrupted", () =>
        {
            var initial = new RailwayGame([1, 2], 8);
            var player = new PlayerState(1, new(380, 920));
            var teammate = new PlayerState(2, player.Position.Offset(24, 0));
            var walker = new Walker(0, player.Position.Offset(0, 60), 3);
            var frame = initial.State with { Tick = 20, Players = [player, teammate], Walkers = [walker] };
            var host = new RailwayGame(frame);
            var guest = new RailwayGame(host.State);

            Assert(guest.Apply(host.Step()));
            var attack = host.State.Walkers[0].Attack;
            Assert(attack is { TargetId: 1 } && attack.ImpactTick == host.State.Tick + RailwayGame.WalkerWindupTicks);
            Assert(guest.State.Walkers[0].Attack == attack && host.State.Players.All(p => p.Health == 3));
            host.Input(player.Id, new(-100, 0, 0, false, false, Sprint: true));
            Assert(guest.Apply(host.Step()));
            for (var i = 1; i < RailwayGame.WalkerWindupTicks; i++) Assert(guest.Apply(host.Step()));
            Assert(host.State.Walkers[0].Attack == null && guest.State.Walkers[0] == host.State.Walkers[0]);
            Assert(host.State.Players.All(p => p.Health == 3) && guest.State.Players.SequenceEqual(host.State.Players));

            var items = initial.State.Supplies.ToArray();
            items[10] = items[10] with { Carrier = player.Id, Available = false };
            host = new RailwayGame(frame with { Supplies = items });
            host.Step();
            Assert(host.State.Walkers[0].Attack != null);
            host.Input(player.Id, new(0, 0, 0, false, true));
            host.Step();
            for (var i = 0; i < RailwayGame.SwingContactTicks; i++) host.Step();
            Assert(host.State.Walkers[0] is { Attack: null, Health: 2 });
            Assert(host.State.Players.All(p => p.Health == 3));
        });
    }
}
