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

internal static class BodiesChecks
{
    public static void Register()
    {
        Check("fallen zombie joints settle, wake under another player's feet and replicate after a reload", () =>
        {
            var game = new RailwayGame([1, 2], 55);
            var at = new GroundPoint(245, 1650);
            var items = game.State.Supplies.ToArray();
            items[11] = items[11] with { Kind = ItemKind.WireBat, Carrier = 1, Available = false };
            game = new(game.State with { Players = [new(1, at), new(2, at.Offset(300, 0))], Supplies = items, Walkers = [new(0, at.Offset(0, 110), 2)] });
            var guest = new RailwayGame(game.State);
            void Step()
            {
                Assert(guest.Apply(game.Step()));
                Assert(guest.State.Bodies!.Single().Pose.SequenceEqual(game.State.Bodies!.Single().Pose));
            }
            game.Input(1, new(0, 0, 0, false, true));
            for (var i = 0; i < RailwayGame.SwingContactTicks; i++) Assert(guest.Apply(game.Step()));
            Step();
            var falling = game.State.Bodies!.Single();
            Assert(falling.Actor == ~0 && game.State.Walkers[0].Health == 0 && falling.Point(Joint.Head).Y > 1.3f);
            var restored = new RailwayGame(game.State);
            restored.Step(); Step();
            Assert(restored.State.Bodies![0].Pose.SequenceEqual(game.State.Bodies![0].Pose));
            for (var i = 0; i < 140 && game.State.Bodies![0].Velocity != null; i++) Step();
            var resting = game.State.Bodies![0];
            Assert(resting.Velocity == null && resting.Point(Joint.Head).Y < .45f, "body never settled flat");
            Assert(game.Step().Bodies == null);
            var hip = resting.Point(Joint.Pelvis);
            var foot = new GroundPoint((int)(hip.X * 100) - 90, (int)(hip.Z * 100));
            game = new(game.State with { Players = [game.State.Players[0], new(2, foot, 90)] });
            guest = new(game.State);
            game.Input(2, new(100, 0, 90, false, false));
            for (var i = 0; i < 5; i++) Step();
            Assert(!game.State.Bodies![0].Pose.SequenceEqual(resting.Pose), "another player's feet must move a sleeping body");
        });

        Check("player leaves a body, cannot act while dead and returns in a coach after thirty ticks", () =>
        {
            var game = new RailwayGame([1], 73);
            var at = game.State.Players[0].Position;
            game = new(game.State with { Tick = 19, Players = [new(1, at, Health: 1), new(2, at.Offset(1200, 0))], Walkers = [new(0, at.Offset(0, 35), 2)] });
            var guest = new RailwayGame(game.State);
            Assert(guest.Apply(game.Step()));
            for (var i = 0; i < RailwayGame.WalkerWindupTicks; i++) Assert(guest.Apply(game.Step()));
            Assert(game.State.Players[0].Health == 0 && game.State.Bodies!.Single().Actor == 1);
            var restored = new RailwayGame(game.State);
            for (var i = 1; i <= 30; i++)
            {
                game.Input(1, new(100, 0, 180, true, true, Jump: true));
                Assert(guest.Apply(game.Step()));
                restored.Step();
                Assert(guest.State.Players[0] == game.State.Players[0] && restored.State.Players[0] == game.State.Players[0]);
                if (i < 30) Assert(game.State.Players[0].Health == 0 && game.State.Players[0].Position == at);
            }
            var alive = game.State.Players[0];
            Assert(alive.Health == 3 && game.Map.Shelters.Any(s => s.Kind == ShelterKind.Coach && s.Bounds.Contains(alive.Position)));
            Assert(game.State.Bodies!.Length == 1 && game.State.Bodies[0].Born == 20 + RailwayGame.WalkerWindupTicks && game.Map.CanStand(alive.Position));
        });
    }
}
