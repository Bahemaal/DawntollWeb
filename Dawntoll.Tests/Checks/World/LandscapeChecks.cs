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

internal static class LandscapeChecks
{
    public static void Register()
    {
        Check("the moon sets as the sun rises through the playable dawn", () =>
        {
            var sky = new DawnPass(212, ValleyMap.CurrentLayout);
            Assert(sky.Sun(0).Y < -.18f && sky.Moon(0).Y > .30f);
            for (var step = 1; step <= 100; step++)
            {
                var before = (step - 1) / 100f;
                var now = step / 100f;
                Assert(sky.Sun(now).Y > sky.Sun(before).Y && sky.Moon(now).Y < sky.Moon(before).Y);
            }
            Assert(sky.Sun(.75f).Y > .15f && sky.Sun(1).Y > .30f && sky.Moon(1).Y < 0);
        });

        Check("train has clear sightlines to both lights across seeded station layouts", () =>
        {
            var sectors = new HashSet<int>();
            for (var seed = 0; seed < 64; seed++)
            {
                var map = new ValleyMap(seed * 7919 - 41);
                var sun = map.Sky.Sun(.69f);
                sectors.Add((int)Math.Floor(Math.Atan2(sun.X, sun.Z) * 4 / Math.PI));
                foreach (var light in new[] { sun, map.Sky.Sun(1), map.Sky.Moon(0), map.Sky.Moon(.18f) })
                    foreach (var origin in new[] { new GroundPoint(350, 940), new GroundPoint(650, 940), new GroundPoint(0, 310) })
                    {
                        var horizontal = Math.Sqrt(light.X * light.X + light.Z * light.Z);
                        for (var d = 100; d < 28000; d += 100)
                        {
                            var p = new GroundPoint(origin.X + (int)(d * light.X / horizontal), origin.Z + (int)(d * light.Z / horizontal));
                            if (Math.Abs(p.X) > ValleyMap.Limit || Math.Abs(p.Z) > ValleyMap.Limit) break;
                            var bottom = 165 + map.GroundHeight(origin) + d * (light.Y / horizontal - .024);
                            Assert(map.GroundHeight(p) < bottom, $"Hill obstructs sky in {seed} at {p}");
                            Assert(!map.Forest.Trees.Any(t => t.Position.DistanceSquared(p) < 120 * 120 && map.GroundHeight(t.Position) + t.Height >= bottom), $"Tree obstructs sky in {seed}");
                            Assert(!map.Shelters.Any(s => s.Bounds.Contains(p) && s.FloorHeight + s.WallHeight + s.RoofRise >= bottom), $"Building obstructs sky in {seed} from {origin} at {p}");
                        }
                    }
            }
            Assert(sectors.Count >= 6);
        });

        Check("current saves retain the selected station layout", () =>
        {
            var original = new RailwayGame([1], 4321, 0);
            var checkpoint = new CrewCheckpoint(SignalCodec.Version, Guid.NewGuid(), true, 1, 1, false, 1, true, [], original.State);
            var json = System.Text.Json.Nodes.JsonNode.Parse(checkpoint.ToJson())!;
            var restored = new RailwayGame(CrewLobby.Load(json.ToJsonString())!.World!);
            Assert(restored.State.Layout == 0);
            Assert(original.Map.Shelters.Select(s => s.Bounds).SequenceEqual(restored.Map.Shelters.Select(s => s.Bounds)));
            Assert(original.Map.Forest.Trees.SequenceEqual(restored.Map.Forest.Trees));
            var fresh = new RailwayGame([1], 4321);
            Assert(fresh.Map.Shelters[3].Bounds != restored.Map.Shelters[3].Bounds);
            var guest = new RailwayGame(fresh.State);
            Assert(guest.Apply(fresh.Step()) && guest.State.Layout == ValleyMap.CurrentLayout);
            Assert(guest.Map.Sky.Moon(.1f) == fresh.Map.Sky.Moon(.1f));
        });

        Check("crew appearance follows the nominative callsign across worlds", () =>
        {
            var seeds = new HashSet<uint>();
            for (var id = 1; Callsign.IsValid(id); id++)
            {
                var sign = Callsign.Get(id);
                var seed = Dawntoll.Core.World.Actors.ActorAppearance.Seed(id, -7281);
                Assert(seed == new Callsign(id + 100, sign.Name, "", "").AppearanceSeed && seeds.Add(seed));
                Assert(seed == Dawntoll.Core.World.Actors.ActorAppearance.Seed(id, 471029));
                Assert(Dawntoll.Core.World.Actors.ActorAppearance.Height(id, 0) == Dawntoll.Core.World.Actors.ActorAppearance.Height(id, 173));
            }
            Assert(Callsign.Get(1).AppearanceSeed == 0xFAB8684Bu);
        });
    }
}
