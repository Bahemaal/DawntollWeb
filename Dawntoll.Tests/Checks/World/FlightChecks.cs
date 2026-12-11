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

internal static class FlightChecks
{
    public static void Register()
    {
        Check("a repair part fits from either side and both ends of the locomotive", () =>
        {
            var map = new ValleyMap(7281);
            foreach (var point in new GroundPoint[] { new(-160, 350), new(160, 350), new(0, 660), new(0, -249), new(-208, 0), new(208, 0) })
            {
                var player = new PlayerState(1, point);
                Supply[] parts = [new(0, point, false, Carrier: 1)];
                var repaired = 0;
                Assert(WorldInventory.Nearby(map, player, parts, repaired).Kind == InteractionKind.Repair);
                Assert(WorldInventory.ApplyHeld(map, player, parts, ref repaired) && repaired == 1);
            }
            Assert(!map.AtLocomotive(map.FreightCar.Center) && !map.AtLocomotive(map.Shelters[1].Center));
            Assert(!map.AtLocomotive(new(550, 350)));
        });

        Check("FPV crosses track bends and coach openings at their actual elevation", () =>
        {
            var initial = new RailwayGame([1], 7281);
            var map = initial.Map;
            var frame = initial.State;
            SurveyDrone Fly(GroundPoint from, int height, int heading, int ticks, int pitch = 0)
            {
                var life = frame.Life! with { Drone = new(frame.Life.Drone.Pad, from, height, heading, 1) };
                var host = new RailwayGame(frame with { Life = life, Walkers = [] });
                for (var i = 0; i < ticks; i++)
                {
                    host.Input(1, new(100, 0, heading, false, false, Pitch: pitch));
                    host.Step();
                }
                return host.State.Life!.Drone;
            }
            var coach = map.Shelters[1];
            var doorway = Fly(coach.Door.Offset(120, 0), 150, 270, 2);
            Assert(doorway.Position == coach.Door.Offset(-100, 0) && doorway.Elevation == 150, "door");
            Assert(Fly(doorway.Position, 150, 90, 2).Position == coach.Door.Offset(120, 0), "exit");
            var window = map.Shelters.Where(s => s.Kind == ShelterKind.Coach).SelectMany(s => s.Shell.Panels)
                .First(p => p.Bounds.Right == -128 && p.Sill > 0 && p.Crown > 0);
            var z = (window.Bounds.Back + window.Bounds.Front) / 2 + 5;
            var approach = new GroundPoint(-240, z);
            Assert(Fly(approach, 180, 90, 2).Position.X == -20, "window");
            Assert(Fly(approach, 65, 90, 2).Position.X < -140, "sill");
            Assert(Fly(approach with { Z = window.Bounds.Back + 5 }, 180, 90, 2).Position.X < -140, "post");
            var roof = map.Shelters.Where(s => s.IsRailcar).SelectMany(s => s.Shell.Roof.Select(r => (Site: s, Panel: r))).First();
            var roofBay = roof.Panel.Bounds;
            var ceilingPoint = new GroundPoint((roofBay.Left + roofBay.Right) / 2, (roofBay.Back + roofBay.Front) / 2 - 22);
            var ceiling = roof.Site.FloorHeight + (int)roof.Site.RoofUnderside(roof.Panel, ceilingPoint.X);
            Assert(Fly(ceilingPoint, ceiling - 48, 0, 1, 60).Elevation < ceiling, "roof underside");
            Assert(Fly(ceilingPoint, ceiling + 65, 0, 1, -60).Elevation > ceiling + 15, "roof top");
            var zBend = Enumerable.Range(30, 75).Select(i => 100 * i + 50).MaxBy(z => Math.Abs(map.Track.Center(z)));
            var crossing = new GroundPoint((int)map.Track.Center(zBend), zBend);
            Assert(map.Track.SupportHeight(crossing) is >= 4 and <= 29, "rail height");
            var crossed = Fly(crossing.Offset(-210, 0), 70, 90, 4);
            Assert(crossed.Position == crossing.Offset(230, 0) && crossed.Elevation == 70, "rail crossing");
        });

        Check("the drone has one pilot, supports FPV flight and releases on return", () =>
        {
            var initial = new RailwayGame([1, 2], 7281);
            var frame = initial.State;
            var pad = frame.Life!.Drone.Pad;
            var host = new RailwayGame(frame with
            {
                Players = [new(1, pad), new(2, pad)],
                Walkers = frame.Walkers.Select(w => w with { Position = new(-7000, -7000) }).ToArray()
            });
            var guest = new RailwayGame(host.State);
            void Step()
            {
                Assert(guest.Apply(host.Step()));
                Assert(guest.State.Life!.Drone == host.State.Life!.Drone);
            }

            host.Input(1, new(0, 0, 0, true, false));
            host.Input(2, new(0, 0, 0, true, false));
            Step();
            var launch = host.State.Life!.Drone;
            Assert(launch.Pilot == 1);
            host.Input(1, new(100, 0, 0, false, false, Pitch: 55));
            for (var i = 0; i < 10; i++) Step();
            var flown = host.State.Life!.Drone;
            Assert(flown.Elevation > launch.Elevation && flown.Position != pad);
            Assert(host.State.Players[0].Position == pad);
            Assert(ValleyLife.Scan(flown, [new(0, flown.Position, true), new(1, flown.Position.Offset(3000, 0), true)])?.Id == 0);
            host.Input(1, new(0, 0, 0, true, false));
            Step();
            Assert(host.State.Life!.Drone == new SurveyDrone(pad, pad));
        });
    }
}
