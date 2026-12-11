using Dawntoll.Tests;
using Dawntoll.Core.Multiplayer;
using Dawntoll.Core.Networking;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.Simulation.Voyages;
using Dawntoll.Core.World;
using Dawntoll.Core.World.Actors;
using Dawntoll.Core.World.Landscape;
using System.Text.Json;

var checks = new List<(string Name, Func<Task> Run)>();
void Check(string name, Action run) => checks.Add((name, () => { run(); return Task.CompletedTask; }));
void Assert(bool condition, string message = "Assertion failed") { if (!condition) throw new Exception(message); }
int HeadingToward(GroundPoint from, GroundPoint to) =>
    ((int)Math.Round(Math.Atan2(to.X-from.X, to.Z-from.Z)*180/Math.PI) + 360) % 360;
void Reject(string code, Action run)
{
    try { run(); }
    catch (ConnectionException error) { Assert(error.Code == code, $"Expected {code}, got {error.Code}"); return; }
    throw new Exception($"Expected {code}");
}
async Task RejectAsync(string code, Func<Task> run)
{
    try { await run(); }
    catch (ConnectionException error) { Assert(error.Code == code, $"Expected {code}, got {error.Code}"); return; }
    throw new Exception($"Expected {code}");
}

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

Check("a repair part fits from either side and both ends of the locomotive", () =>
{
    var map = new ValleyMap(7281);
    foreach (var point in new GroundPoint[] { new(-160,350),new(160,350),new(0,660),new(0,-249),new(-208,0),new(208,0) })
    {
        var player = new PlayerState(1,point);
        Supply[] parts = [new(0,point,false,Carrier:1)];
        var repaired = 0;
        Assert(WorldInventory.Nearby(map,player,parts,repaired).Kind == InteractionKind.Repair);
        Assert(WorldInventory.ApplyHeld(map,player,parts,ref repaired) && repaired == 1);
    }
    Assert(!map.AtLocomotive(map.FreightCar.Center) && !map.AtLocomotive(map.Shelters[1].Center));
    Assert(!map.AtLocomotive(new(550,350)));
});

Check("FPV crosses track bends and coach openings at their actual elevation", () =>
{
    var initial = new RailwayGame([1],7281);
    var map = initial.Map;
    var frame = initial.State;
    SurveyDrone Fly(GroundPoint from,int height,int heading,int ticks,int pitch=0)
    {
        var life = frame.Life! with { Drone = new(frame.Life.Drone.Pad,from,height,heading,1) };
        var host = new RailwayGame(frame with { Life=life,Walkers=[] });
        for (var i=0; i<ticks; i++)
        {
            host.Input(1,new(100,0,heading,false,false,Pitch:pitch));
            host.Step();
        }
        return host.State.Life!.Drone;
    }
    var coach = map.Shelters[1];
    var doorway = Fly(coach.Door.Offset(120,0),150,270,2);
    Assert(doorway.Position == coach.Door.Offset(-100,0) && doorway.Elevation == 150,"door");
    Assert(Fly(doorway.Position,150,90,2).Position == coach.Door.Offset(120,0),"exit");
    var window = map.Shelters.Where(s => s.Kind==ShelterKind.Coach).SelectMany(s => s.Shell.Panels)
        .First(p => p.Bounds.Right == -128 && p.Sill>0 && p.Crown>0);
    var z = (window.Bounds.Back+window.Bounds.Front)/2+5;
    var approach = new GroundPoint(-240,z);
    Assert(Fly(approach,180,90,2).Position.X == -20,"window");
    Assert(Fly(approach,65,90,2).Position.X < -140,"sill");
    Assert(Fly(approach with { Z=window.Bounds.Back+5 },180,90,2).Position.X < -140,"post");
    var roof = map.Shelters.Where(s => s.IsRailcar).SelectMany(s=>s.Shell.Roof.Select(r=>(Site:s, Panel:r))).First();
    var roofBay = roof.Panel.Bounds;
    var ceilingPoint = new GroundPoint((roofBay.Left+roofBay.Right)/2,(roofBay.Back+roofBay.Front)/2-22);
    var ceiling = roof.Site.FloorHeight+(int)roof.Site.RoofUnderside(roof.Panel,ceilingPoint.X);
    Assert(Fly(ceilingPoint,ceiling-48,0,1,60).Elevation < ceiling,"roof underside");
    Assert(Fly(ceilingPoint,ceiling+65,0,1,-60).Elevation > ceiling+15,"roof top");
    var zBend = Enumerable.Range(30,75).Select(i=>100*i+50).MaxBy(z=>Math.Abs(map.Track.Center(z)));
    var crossing = new GroundPoint((int)map.Track.Center(zBend),zBend);
    Assert(map.Track.SupportHeight(crossing) is >= 4 and <= 29,"rail height");
    var crossed = Fly(crossing.Offset(-210,0),70,90,4);
    Assert(crossed.Position == crossing.Offset(230,0) && crossed.Elevation == 70,"rail crossing");
});

Check("the drone has one pilot, supports FPV flight and releases on return", () =>
{
    var initial = new RailwayGame([1, 2], 7281);
    var frame = initial.State;
    var pad = frame.Life!.Drone.Pad;
    var host = new RailwayGame(frame with { Players = [new(1, pad), new(2, pad)],
        Walkers = frame.Walkers.Select(w => w with { Position = new(-7000, -7000) }).ToArray() });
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

Check("dogs hunt wounded game, kill walkers, take damage and can die", () =>
{
    var initial = new RailwayGame([1], 7281);
    var frame = initial.State;
    var origin = new GroundPoint(350, 790);
    var animals = frame.Life!.Animals.Select(a => a with { Health = 0, Harvested = true }).ToArray();
    var dog = animals[1] with { Owner = 1, Position = origin, Health = ValleyLife.DogHealth, Harvested = false };
    animals[dog.Id] = dog;
    var walker = frame.Walkers[0] with { Position = origin.Offset(55, 0), Health = 3 };
    var supplies = frame.Supplies.Select(s => s.Kind == ItemKind.Wrench ? s with { Carrier = 1, Available = false } : s).ToArray();
    var setup = frame with { Players = [new(1, origin.Offset(-100, 0), Heading: 90)], Walkers = [walker],
        Supplies = supplies, Life = frame.Life with { Animals = animals } };
    var idle = new RailwayGame(setup);
    for (var i = 0; i < 15; i++) idle.Step();
    Assert(idle.State.Walkers[0].Health == 3 && idle.State.Life!.Animals[dog.Id].LastAttackTick == 0);
    var combat = new RailwayGame(setup with {
        Players = [setup.Players[0] with { Position = origin.Offset(35, 0) }],
        Walkers = [walker with { Health = 2 }] });
    combat.Input(1, new(0, 0, 90, false, true));
    for (var i = 0; i <= RailwayGame.SwingContactTicks; i++) combat.Step();
    Assert(combat.State.Players[0].Quarry == new HuntTarget(walker.Id, true));
    var replica = new RailwayGame(combat.State);
    for (var i = 0; i < 30; i++) Assert(replica.Apply(combat.Step()));
    Assert(combat.State.Walkers[0].Health == 0 && combat.State.Bodies!.Any(body => body.Actor == ~walker.Id));
    Assert(replica.State.Life!.Animals.SequenceEqual(combat.State.Life!.Animals));

    var pursuit = new RailwayGame(setup);
    pursuit.Step();
    var wounded = pursuit.State.Life!.Animals[dog.Id];
    Assert(wounded.Health < ValleyLife.DogHealth && wounded.LastHitTick == 1);
    var flight = new RailwayGame(pursuit.State with {
        Players = [pursuit.State.Players[0] with { Quarry = new(walker.Id, true) }] });
    for (var i = 0; i < 15; i++) flight.Step();
    var fleeing = flight.State.Life!.Animals[dog.Id];
    Assert(fleeing.Position.DistanceSquared(flight.State.Walkers[0].Position) > 200 * 200);
    Assert(fleeing.LastAttackTick == 0 && fleeing.Health == wounded.Health && fleeing.SafeTicks == 0);

    var refuge = new RailwayGame(flight.State with { Walkers = [walker with { Health = 0 }] });
    for (var i = 0; i < 24; i++) refuge.Step();
    var resting = refuge.State.Life!.Animals[dog.Id];
    Assert(resting.Health == wounded.Health && resting.SafeTicks == 24);
    var saved = System.Text.Json.JsonSerializer.Serialize(refuge.State);
    var resumed = new RailwayGame(System.Text.Json.JsonSerializer.Deserialize<WorldFrame>(saved)!);
    var guest = new RailwayGame(resumed.State);
    for (var i = 0; i < 30; i++) Assert(guest.Apply(resumed.Step()));
    Assert(resumed.State.Life!.Animals[dog.Id] is { Health: ValleyLife.DogHealth, SafeTicks: 0 });
    Assert(guest.State.Life!.Animals[dog.Id] == resumed.State.Life.Animals[dog.Id]);

    animals[dog.Id] = dog with { Health = 1 };
    var danger = new RailwayGame(frame with { Players = [new(1, origin.Offset(-250, 0))], Walkers = [walker],
        Life = frame.Life with { Animals = animals } });
    danger.Step();
    Assert(danger.State.Life!.Animals[dog.Id] is { Health: 0, Owner: 1 });

    animals[dog.Id] = dog;
    var deer = animals.First(a => a.Kind == AnimalKind.Deer);
    animals[deer.Id] = deer with { Health = 2, Position = origin, Harvested = false };
    var hunt = new RailwayGame(frame with { Players = [new(1, origin)], Walkers = [],
        Supplies = frame.Supplies.Select(s => s.Kind == ItemKind.Wrench ? s with { Carrier = 1, Available = false } : s).ToArray(),
        Life = frame.Life with { Animals = animals } });
    hunt.Input(1, new(0, 0, 0, false, true));
    hunt.Step();
    for (var i = 0; i < RailwayGame.SwingContactTicks; i++)
    {
        hunt.Input(1, new(0, 0, HeadingToward(origin, hunt.State.Life!.Animals[deer.Id].Position), false, false));
        hunt.Step();
    }
    Assert(hunt.State.Life!.Animals[deer.Id].Health == 0 && hunt.State.Life.Animals[dog.Id].LastAttackTick == hunt.State.Tick);
});

checks.Add(("pack limit, healing and naming survive synchronization and saving", async () =>
{
    var frame = new RailwayGame([1], 7281).State;
    var origin = new GroundPoint(350, 790).Offset(275, 0);
    var animals = frame.Life!.Animals.ToArray();
    var wolves = animals.Where(a => a.Kind == AnimalKind.Wolf).ToArray();
    for (var i = 0; i < 3; i++)
        animals[wolves[i].Id] = wolves[i] with { Owner = 1, Position = origin.Offset(800, 0), Health = ValleyLife.DogHealth };
    animals[wolves[3].Id] = wolves[3] with { Position = origin };
    var supplies = frame.Supplies.Select(s => s with { Available = false }).ToArray();
    supplies[WorldInventory.FirstMeat] = supplies[WorldInventory.FirstMeat] with { Carrier = 1, Quantity = 2 };
    var setup = frame with { Players = [new(1, origin)],
        Walkers = frame.Walkers.Select(w => w with { Position = new(-7000, -7000) }).ToArray(),
        Supplies = supplies,
        Life = frame.Life with { Animals = animals } };
    var full = new RailwayGame(setup);
    full.Input(1, new(0, 0, 0, false, true));
    full.Step();
    Assert(full.State.Life!.Animals.Count(a => a.Owner == 1) == 3 && WorldInventory.Held(full.State.Supplies, 1)?.Quantity == 2);

    var injured = wolves[0].Id;
    animals[injured] = animals[injured] with { Position = origin, Health = 2 };
    animals[wolves[3].Id] = animals[wolves[3].Id] with { Position = origin.Offset(750, 0) };
    await using var lobby = new CrewLobby(() => new FakePeer());
    lobby.RestoreHost(new(SignalCodec.Version, Guid.NewGuid(), true, 1, 1, false, 1, true, [], setup));
    var game = lobby.Game!;
    var replica = new RailwayGame(game.State);
    game.Input(1, new(0, 0, 0, false, true));
    await lobby.NameDogAsync(new(injured, "  Гром  "));
    Assert(replica.Apply(game.Step()));
    Assert(replica.State.Life!.Animals[injured] is { Health: 4, Name: "Гром" } && WorldInventory.Held(replica.State.Supplies, 1)?.Quantity == 1);
    await lobby.NameDogAsync(new(wolves[3].Id, "Чужой"));
    game.Step();
    var saved = CrewLobby.Load(lobby.Save())!.World!;
    Assert(saved.Life!.Animals[injured].Name == "Гром" && saved.Life.Animals[wolves[3].Id].Name == null);
}));

Check("only current save versions and formats can resume", () =>
{
    var frame = new RailwayGame([1], 7281).State;
    var current = new CrewCheckpoint(SignalCodec.Version, Guid.NewGuid(), true, 1, 1, false, 1, true, [], frame);
    Assert(CrewLobby.Load(current.ToJson(), out var unsupported) is not null && !unsupported);
    foreach (var version in new[] { "0.1.3", "0.1.4", "0.1.5", "0.1.9", "0.1.10" })
        Assert(CrewLobby.Load((current with { Version = version }).ToJson(), out unsupported) == null && unsupported);
    var old = System.Text.Json.Nodes.JsonNode.Parse(current.ToJson())!.AsObject();
    old.Remove("format");
    Assert(CrewLobby.Load(old.ToJsonString(), out unsupported) == null && unsupported);
    Assert(CrewLobby.Load((current with { Format = 99 }).ToJson(), out unsupported) == null && unsupported);
    Assert(CrewLobby.Load("{", out unsupported) == null && !unsupported);
});

Check("deer withstand two weapon hits and bears attack both players and walkers", () =>
{
    var frame = new RailwayGame([1], 7281).State;
    var origin = new GroundPoint(350, 790);
    var animals = frame.Life!.Animals.Select(a => a with { Health = 0, Harvested = true }).ToArray();
    var deer = animals.First(a => a.Kind == AnimalKind.Deer);
    animals[deer.Id] = deer with { Position = origin, Health = 2, Harvested = false };
    var armed = frame with { Players = [new(1, origin)], Walkers = [],
        Supplies = frame.Supplies.Select(s => s.Kind == ItemKind.Bat ? s with { Kind = ItemKind.WireBat, Carrier = 1, Available = false } : s).ToArray(),
        Life = frame.Life with { Animals = animals } };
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
    var encounter = new RailwayGame(frame with { Tick = 30, Players = [new(1, origin.Offset(95, 0))], Walkers = [walker],
        Life = frame.Life with { Animals = animals } });
    encounter.Step();
    Assert(encounter.State.Walkers[0].Health == 0);
    for (var i = 0; i < 15; i++) encounter.Step();
    Assert(encounter.State.Players[0].Health == 2);
    Assert(ValleyLife.MeatFor(AnimalKind.Bear) > ValleyLife.MeatFor(AnimalKind.Deer));
});

Check("the moon sets as the sun rises through the playable dawn", () =>
{
    var sky = new DawnPass(212,ValleyMap.CurrentLayout);
    Assert(sky.Sun(0).Y < -.18f && sky.Moon(0).Y > .30f);
    for (var step=1;step<=100;step++)
    {
        var before=(step-1)/100f;
        var now=step/100f;
        Assert(sky.Sun(now).Y>sky.Sun(before).Y && sky.Moon(now).Y<sky.Moon(before).Y);
    }
    Assert(sky.Sun(.75f).Y > .15f && sky.Sun(1).Y > .30f && sky.Moon(1).Y < 0);
});

Check("train has clear sightlines to both lights across seeded station layouts", () =>
{
    var sectors = new HashSet<int>();
    for (var seed=0;seed<64;seed++)
    {
        var map = new ValleyMap(seed*7919-41);
        var sun = map.Sky.Sun(.69f);
        sectors.Add((int)Math.Floor(Math.Atan2(sun.X,sun.Z)*4/Math.PI));
        foreach (var light in new[]{sun,map.Sky.Sun(1),map.Sky.Moon(0),map.Sky.Moon(.18f)})
        foreach (var origin in new[]{new GroundPoint(350,940),new GroundPoint(650,940),new GroundPoint(0,310)})
        {
            var horizontal = Math.Sqrt(light.X*light.X+light.Z*light.Z);
            for (var d=100;d<28000;d+=100)
            {
                var p = new GroundPoint(origin.X+(int)(d*light.X/horizontal),origin.Z+(int)(d*light.Z/horizontal));
                if(Math.Abs(p.X)>ValleyMap.Limit || Math.Abs(p.Z)>ValleyMap.Limit) break;
                var bottom = 165+map.GroundHeight(origin)+d*(light.Y/horizontal-.024);
                Assert(map.GroundHeight(p)<bottom,$"Hill obstructs sky in {seed} at {p}");
                Assert(!map.Forest.Trees.Any(t=>t.Position.DistanceSquared(p)<120*120 && map.GroundHeight(t.Position)+t.Height>=bottom),$"Tree obstructs sky in {seed}");
                Assert(!map.Shelters.Any(s=>s.Bounds.Contains(p) && s.FloorHeight+s.WallHeight+s.RoofRise>=bottom),$"Building obstructs sky in {seed} from {origin} at {p}");
            }
        }
    }
    Assert(sectors.Count>=6);
});

Check("current saves retain the selected station layout", () =>
{
    var original = new RailwayGame([1],4321,0);
    var checkpoint = new CrewCheckpoint(SignalCodec.Version,Guid.NewGuid(),true,1,1,false,1,true,[],original.State);
    var json = System.Text.Json.Nodes.JsonNode.Parse(checkpoint.ToJson())!;
    var restored = new RailwayGame(CrewLobby.Load(json.ToJsonString())!.World!);
    Assert(restored.State.Layout==0);
    Assert(original.Map.Shelters.Select(s=>s.Bounds).SequenceEqual(restored.Map.Shelters.Select(s=>s.Bounds)));
    Assert(original.Map.Forest.Trees.SequenceEqual(restored.Map.Forest.Trees));
    var fresh = new RailwayGame([1],4321);
    Assert(fresh.Map.Shelters[3].Bounds!=restored.Map.Shelters[3].Bounds);
    var guest = new RailwayGame(fresh.State);
    Assert(guest.Apply(fresh.Step()) && guest.State.Layout==ValleyMap.CurrentLayout);
    Assert(guest.Map.Sky.Moon(.1f)==fresh.Map.Sky.Moon(.1f));
});

Check("crew appearance follows the nominative callsign across worlds", () =>
{
    var seeds = new HashSet<uint>();
    for (var id = 1; Callsign.IsValid(id); id++)
    {
        var sign = Callsign.Get(id);
        var seed = Dawntoll.Core.World.Actors.ActorAppearance.Seed(id,-7281);
        Assert(seed == new Callsign(id+100,sign.Name,"","").AppearanceSeed && seeds.Add(seed));
        Assert(seed == Dawntoll.Core.World.Actors.ActorAppearance.Seed(id,471029));
        Assert(Dawntoll.Core.World.Actors.ActorAppearance.Height(id,0) == Dawntoll.Core.World.Actors.ActorAppearance.Height(id,173));
    }
    Assert(Callsign.Get(1).AppearanceSeed == 0xFAB8684Bu);
});

Check("typed links round trip across project domains", () =>
{
    var id = Guid.NewGuid().ToString();
    var token = SignalCodec.Encode(new("offer", "v=0\r\na=ice-ufrag:пример🌅\r\n"), id);
    Assert(token.StartsWith("invite="));
    var link = SignalCodec.Link(token, "https://example.org/DawntollWeb/?ignored=1#old");
    var decoded = SignalCodec.Decode(link, "offer");
    Assert(decoded.SessionId == id && decoded.Sdp.Contains("пример🌅"));
    Assert(!link.Contains("ignored"));
});

Check("server invitations share only the public room and enforce secure endpoints", () =>
{
    var route = SignalRoute.Create("127.0.0.1:5182", false);
    Assert(route.Endpoint == "ws://127.0.0.1:5182/signal");
    Assert(SignalRoute.Address("signal.example", true).AbsoluteUri == "wss://signal.example/signal");
    Assert(SignalRoute.Address("https://signal.example/custom", true).AbsoluteUri == "wss://signal.example/custom");
    Assert(SignalRoute.Address("[::1]:5182", false).Port == 5182);
    Reject("SERVER_TLS", () => SignalRoute.Address("ws://signal.example", true));
    Reject("SERVER_ADDRESS", () => SignalRoute.Address("ftp://signal.example", false));
    var offer = SignalCodec.Decode(route.Invitation(Guid.NewGuid(), 2), "offer");
    var guestRoute = SignalRoute.From(offer, false);
    Assert(guestRoute == (route with { HostKey = null }) && !offer.Sdp.Contains(route.HostKey!));
});

Check("legacy invitations report an incompatible version", () =>
{
    var legacy = "JchNCoMwEAbQu3zrDCStvwMeoHfIJk0mQRCVxAoi3r2Ib_lO7GCjUKSUcZk_AQxtXu-qblrqevelygehLmpDz97pAxS2YxUwlhglQ6GEFYx90Dbb2Q2jF_rF7BJPkpw_7sX1Bw";
    Reject("SIGNAL_VERSION", () => SignalCodec.Decode(legacy));
});

Check("wrong types, changed labels and corrupt links are distinct", () =>
{
    var id = Guid.NewGuid().ToString();
    var offer = SignalCodec.Encode(new("offer", "offer"), id);
    var answer = SignalCodec.Encode(new("answer", "answer"), id);
    Assert(answer.StartsWith("answer="));
    Reject("SIGNAL_WRONG_TYPE", () => SignalCodec.Decode(offer, "answer"));
    Reject("SIGNAL_WRONG_TYPE", () => SignalCodec.Decode(answer, "offer"));
    Reject("SIGNAL_LABEL_MISMATCH", () => SignalCodec.Decode(offer.Replace("invite=", "answer=")));
    Reject("SIGNAL_CORRUPT", () => SignalCodec.Decode("bad-link"));
    Reject("SIGNAL_FORMAT_INVALID", () => SignalCodec.Decode("not a link"));
    Reject("SIGNAL_TOO_LARGE", () => SignalCodec.Decode(new string('a', 24001)));
    var large = SignalCodec.Encode(new("offer", new string('a', 30000)), id);
    Reject("SIGNAL_CORRUPT", () => SignalCodec.Decode(large));
    Assert(SignalCodec.Decode(offer[7..]).Type == "offer");
});

Check("chat accepts plain text within its size limit", () =>
{
    Assert(ChatProtocol.IsValid("<b>Привет</b>"));
    Assert(!ChatProtocol.IsValid(null) && !ChatProtocol.IsValid(" "));
    Assert(ChatProtocol.IsValid(new string('x', 1000)) && !ChatProtocol.IsValid(new string('x', 1001)));
});

foreach (var shared in new[] { false, true })
{
    checks.Add(($"six participants, {(shared ? "shared" : "personal")} invitations and authenticated return", async () =>
    {
        var peers = new List<FakePeer>();
        FakePeer Factory() { var peer = new FakePeer(); peers.Add(peer); return peer; }
        await using var host = new CrewLobby(Factory);
        host.Create(6, shared);
        var guests = new List<CrewLobby>();
        var exchanges = new List<(string Answer, FakePeer[] Candidates)>();
        var offers = new List<FakePeer>();
        string? link = null;
        for (var i = 0; i < 5; i++)
        {
            if (!shared || link == null)
            {
                peers.Clear();
                link = await host.InviteAsync();
                offers.AddRange(peers);
            }
            peers.Clear();
            var guest = new CrewLobby(Factory);
            guests.Add(guest);
            var answer = await guest.JoinAsync(link);
            exchanges.Add((answer, peers.ToArray()));
        }
        foreach (var exchange in exchanges.AsEnumerable().Reverse())
        {
            await host.AcceptAsync(exchange.Answer);
            var selected = offers.Single(peer => peer.Accepted > 0 && peer.Other == null);
            var index = shared ? offers.IndexOf(selected) : 0;
            selected.Connect(exchange.Candidates[index]);
        }
        Assert(host.Members.Count() == 6 && guests.All(g => g.Members.Count() == 6));
        await RejectAsync("ANSWER_ALREADY_ACCEPTED", () => host.AcceptAsync(exchanges[0].Answer));
        await host.ProbeAsync();
        Assert(host.Members.Single(m => m.Name == host.LocalName.Id).PingMs == 0);
        Assert(host.Members.All(m => m.PingMs >= 0));
        Assert(guests.All(g => g.Members.SequenceEqual(host.Members)));
        await guests[1].ReportInputAsync(true);
        Assert(guests.All(g => g.Members.Single(m => m.Name == guests[1].LocalName.Id).Gamepad));
        var messages = new List<ChatMessage>();
        guests[1].MessageReceived += messages.Add;
        await guests[0].SendAsync("Привет");
        Assert(messages.Single().Author == guests[0].LocalName.Name);
        await host.StartAsync();
        Assert(guests.All(g => g.Started));
        await RejectAsync("GAME_STARTED", () => host.AcceptAsync(exchanges[0].Answer));
        var saved = CrewLobby.Load(guests[0].Save())!;
        await host.TickAsync();
        var previousGuests = guests.Select(g => CrewLobby.Load(g.Save())!).ToArray();
        var originalHost = CrewLobby.Load(host.Save())!;
        Assert(CrewLobby.Load((originalHost with { Passes = originalHost.Passes.Skip(1).ToArray() }).ToJson()) == null);
        var damaged = System.Text.Json.Nodes.JsonNode.Parse(guests[0].Save()!)!;
        damaged["world"] = "broken";
        Assert(CrewLobby.Load(damaged.ToJsonString())?.Passes.Single().Secret == saved.Passes.Single().Secret);
        var wrongMode = CrewLobby.Read(SignalCodec.Decode(exchanges[0].Answer)) with { Shared = !shared };
        var malformed = SignalCodec.Encode(new("answer", JsonSerializer.Serialize(wrongMode, new JsonSerializerOptions(JsonSerializerDefaults.Web))), host.Id.ToString());
        try { await host.AcceptAsync(malformed); throw new Exception("Mixed invitation modes accepted"); }
        catch (ConnectionException failure) { Assert(failure.Code is "SIGNAL_DATA_INVALID" or "SESSION_MISMATCH"); }
        await host.ResetAsync();
        host.RestoreHost(originalHost);
        peers.Clear();
        var badInvite = await host.ReturnInviteAsync(saved.Name);
        var rejecting = peers.Single();
        await using var impostor = new CrewLobby(Factory);
        var wrongSecret = saved with { Passes = [new(saved.Name, new string('0',64))] };
        await host.AcceptAsync(await impostor.JoinAsync(badInvite, wrongSecret));
        rejecting.Connect(peers.Last());
        Assert(host.Members.Count() == 1 && !impostor.Started);
        peers.Clear();
        var invitation = await host.ReturnInviteAsync(saved.Name);
        var sender = peers.Single();
        await using var returned = new CrewLobby(Factory);
        await host.AcceptAsync(await returned.JoinAsync(invitation, saved));
        sender.Connect(peers.Last());
        Assert(!returned.Started && returned.LocalName.Id == saved.Name && !host.CanStart);
        await RejectAsync("CREW_INCOMPLETE", host.StartAsync);
        await RejectAsync("ORIGINAL_CREW_REQUIRED", () => host.InviteAsync());
        await host.TickAsync();
        Assert(host.Game!.State.Tick == originalHost.World!.Tick);
        var rejoined = new List<CrewLobby> { returned };
        foreach (var member in previousGuests.Skip(1))
        {
            peers.Clear();
            var invite = await host.ReturnInviteAsync(member.Name);
            var offerPeer = peers.Single();
            var guest = new CrewLobby(Factory);
            await host.AcceptAsync(await guest.JoinAsync(invite, member));
            offerPeer.Connect(peers.Last());
            rejoined.Add(guest);
        }
        Assert(host.CanStart && rejoined.All(g => !g.Started));
        await host.StartAsync();
        Assert(rejoined.All(g => g.Started && g.Id == originalHost.Crew && g.StartedAt == originalHost.StartedAt
            && g.Game!.State.Players.SequenceEqual(originalHost.World.Players) && g.Game.State.Tick == originalHost.World.Tick));
        foreach (var member in rejoined.Skip(1)) await member.DisposeAsync();
        foreach (var guest in guests) await guest.DisposeAsync();
    }));
}

checks.Add(("solo saves and restores a playable world without a transport", async () =>
{
    await using var solo = new CrewLobby(() => throw new Exception("Unexpected network transport"));
    await solo.StartSoloAsync();
    await solo.OrderAsync(new(100, 0, 90, false, false));
    await solo.TickAsync();
    var saved = CrewLobby.Load(solo.Save())!;
    await solo.ResetAsync();
    solo.RestoreHost(saved);
    Assert(solo.Game!.State.Seed == saved.World!.Seed);
    Assert(solo.Solo && solo.Started && solo.Id == saved.Crew && solo.StartedAt == saved.StartedAt);
    Assert(solo.Game!.State.Players.Single() == saved.World!.Players.Single());
    await solo.TickAsync();
    Assert(solo.Game.State.Tick == saved.World.Tick + 1);
    await solo.ResetAsync();
    await solo.StartSoloAsync();
    Assert(solo.Id != saved.Crew && solo.Game.State.Tick == 0);
}));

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
            Assert(host.Map.GroundHeight(new((int)host.Map.Track.Center(z),z)) == 0);
        var clearing = Enumerable.Range(0, 12).Select(z => host.Map.GroundHeight(new(1080,1800+z*79))).ToArray();
        Assert(clearing.Max() > clearing.Min());
        Assert(host.State.Supplies.Where(s => s.Kind == ItemKind.Part).All(s => host.Map.OpenGround(s.Position, 200)));
        Assert(host.Map.Shelters.Select(s => s.Bounds).SequenceEqual(replica.Map.Shelters.Select(s => s.Bounds)));
        foreach (var site in host.Map.Shelters)
        {
            var door = site.Door;
            var outside = site.IsRailcar ? door.Offset(180, 0) : door.Offset(0, 180);
            Assert(host.Map.Move(outside, site.Center.X - outside.X, site.Center.Z - outside.Z) == site.Center);
            Assert(host.Map.Move(site.Center, outside.X - site.Center.X, outside.Z - site.Center.Z) == outside);
            Assert(site.Walls.Length > 0 && site.Walls.All(w=>!host.Map.CanStand(new((w.Left+w.Right)/2,(w.Back+w.Front)/2))));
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
        var host = new RailwayGame([1],seed);
        var map = host.Map;
        var trees = map.Forest.Trees;
        Assert(trees.Count > 10 && map.CanStand(host.State.Players[0].Position));
        Assert(host.State.Walkers.All(w => map.CanStand(w.Position)));
        var crew = host.State.Players[0].Position;
        var approach = host.State.Walkers.Where(w =>
            w.Position.Z < crew.Z && Math.Abs(w.Position.X - crew.X) < (crew.Z - w.Position.Z) / 2 &&
            WorldInventory.Reachable(map, crew, w.Position, 2100)).ToArray();
        Assert(host.State.Walkers.Length == 32 && approach.Length >= 2);
        var tree = trees.First(t => Math.Abs(t.Position.X)<6100 && Math.Abs(t.Position.Z)<6100);
        Assert(!map.CanStand(tree.Position));
        var side = tree.Position.Offset(-70,0);
        var stopped = map.Move(side,150,0);
        Assert(stopped.X < tree.Position.X && map.CanStand(stopped));
        var old = host.State;
        var replica = new RailwayGame(old with {
            Players = [old.Players[0] with { Position=tree.Position }],
            Walkers = [old.Walkers[0] with { Position=tree.Position }]
        });
        Assert(trees.SequenceEqual(replica.Map.Forest.Trees));
        Assert(replica.Map.CanStand(replica.State.Players[0].Position) && replica.Map.CanStand(replica.State.Walkers[0].Position));
        Assert(replica.Map.Move(side,150,0)==stopped);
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
    game = new(game.State with { Tick = 18, Walkers = [new(2, start.Offset(-110, 0), 2)], Players = [new(1,start,Health:2)] });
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
    var host = new RailwayGame(initial with { Supplies = items, Players = [new(1,start),new(2,start)], Walkers = [new(2,start.Offset(0,90),2)] });
    var guest = new RailwayGame(host.State);
    void Step()
    {
        Assert(guest.Apply(host.Step()));
        Assert(guest.State.Supplies.SequenceEqual(host.State.Supplies) && guest.State.Players.SequenceEqual(host.State.Players));
    }
    host.Input(1,new(0,0,0,false,true)); Step();
    Assert(host.State.Walkers[0].Health == 2 && host.State.Players[0].LastSwingTick == 0);
    Assert(WorldInventory.Nearby(host.Map,host.State.Players[0],host.State.Supplies,0).Item?.Kind == ItemKind.Wrench);
    host.Input(1,new(0,0,0,true,false)); host.Input(1,new(0,0,0,false,false));
    host.Input(2,new(0,0,0,true,false)); Step();
    Assert(WorldInventory.Held(host.State.Supplies,1)?.Kind == ItemKind.Wrench && WorldInventory.Held(host.State.Supplies,2) == null);
    host.Input(1,new(0,0,0,false,true)); Step();
    Assert(host.State.Walkers[0].Health == 2);
    for (var i = 0; i < RailwayGame.SwingContactTicks; i++) Step();
    Assert(host.State.Walkers[0].Health == 1);
    host.Input(1,new(0,0,0,false,false,Drop:true)); Step();
    Assert(host.State.Supplies[10].Available && WorldInventory.Held(host.State.Supplies,1) == null);

    var repair = 0;
    var player = new PlayerState(1,start);
    items = host.State.Supplies.ToArray();
    items[11] = items[11] with { Position = start.Offset(0,60) };
    WorldInventory.Handle(host.Map,player,items);
    Assert(WorldInventory.Held(items,1)?.Kind == ItemKind.Bat && items[10].Available);
    var enemy = new[] { new Walker(2,start.Offset(0,140),2) };
    WorldInventory.Swing(host.Map,player,items,enemy,10);
    Assert(enemy[0].Health == 1);
    WorldInventory.Handle(host.Map,player,items);
    items[0] = items[0] with { Position = start };
    WorldInventory.Handle(host.Map,player,items);
    Assert(WorldInventory.Held(items,1)?.Kind == ItemKind.Part && items[11].Available);
    WorldInventory.ApplyHeld(host.Map,player with { Position = RailwayGame.Train },items,ref repair);
    Assert(repair == 1 && WorldInventory.Held(items,1) == null);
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
    var initial=new RailwayGame([1],8);
    var at=new GroundPoint(380,920);
    var host=new RailwayGame(initial.State with { Tick=100, Players=[new(1,at)], Walkers=[new(0,at.Offset(0,47),3)] });
    var guest=new RailwayGame(host.State);
    host.Input(1,new(100,0,0,false,false,Sprint:true));
    Assert(guest.Apply(host.Step()));
    Assert(host.State.Players[0].Position!=at && host.State.Players[0].Health==2);
    Assert(guest.State.Players.SequenceEqual(host.State.Players));
    Assert(RailwayGame.PlayerReach*5==RailwayGame.WalkerReach*6);
});

Check("the repaired locomotive calls distant walkers toward the nearest living crewmate", () =>
{
    var initial=new RailwayGame([1,2],8);
    var at=new GroundPoint(420,4200);
    var host=new RailwayGame(initial.State with { Tick=100, Repaired=4, Walkers=[new(0,at,3)],
        Players=[new(1,at.Offset(0,2800)),new(2,at.Offset(0,-3400))] });
    var guest=new RailwayGame(host.State);
    Assert(guest.Apply(host.Step()));
    Assert(host.State.Walkers[0].Position.Z>at.Z);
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
    host.Input(player.Id, new(-100, 0, 0, false, false, Sprint:true));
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

Check("river banks, impact and all fifteen grime stages survive replication", () =>
{
    var initial = new RailwayGame([1], 304);
    var map = initial.Map;
    var start = new GroundPoint(350,940);
    var supplies = initial.State.Supplies.ToArray();
    supplies[10] = supplies[10] with { Carrier=1, Available=false };
    var host = new RailwayGame(initial.State with { Players=[new(1,start)], Supplies=supplies,
        Walkers=[new(0,start.Offset(0,125),3)] });
    var guest = new RailwayGame(host.State);
    host.Input(1,new(0,0,0,false,true));
    for (var i = 0; i < RailwayGame.SwingContactTicks; i++) Assert(guest.Apply(host.Step()));
    var beforeContact = host.State.Walkers[0];
    Assert(guest.Apply(host.Step()));
    var hit = host.State.Walkers[0];
    Assert(hit.Health==2 && hit.Position.Z>beforeContact.Position.Z && hit.HitTick==1+RailwayGame.SwingContactTicks && hit.PushZ>0);
    Assert(guest.State.Walkers[0]==hit && guest.State.Supplies[10].Dirt==1);
    var resumed = new RailwayGame(JsonSerializer.Deserialize<WorldFrame>(JsonSerializer.Serialize(host.State))!);
    host.Step(); resumed.Step();
    Assert(host.State.Walkers[0]==resumed.State.Walkers[0] && resumed.State.Supplies[10].Dirt==1);
    var player = new PlayerState(1,start);
    for (var n=1; n<=17; n++)
    {
        Walker[] targets=[new(0,start.Offset(0,110),2)];
        player=WorldInventory.Swing(map,player,supplies,targets,4*n);
        Assert(supplies[10].Dirt==Math.Min(n,WorldInventory.MaxDirt));
    }
    var repaired=0;
    var bank = new GroundPoint((int)(map.River.Center(0)-map.River.Width(0)-35),0);
    Assert(!WorldInventory.ApplyHeld(map,player,supplies,ref repaired));
    Assert(!WorldInventory.ApplyHeld(map,player with { Position=bank,Lift=30 },supplies,ref repaired));
    Assert(WorldInventory.ApplyHeld(map,player with { Position=bank },supplies,ref repaired));
    Assert(supplies[10] is { Dirt:0, Carrier:1 } && repaired==0);
    WorldInventory.Swing(map,player,supplies,[],90);
    Assert(supplies[10].Dirt==0);
    foreach(var seed in new[]{-15429,0,991})
    {
        var valley=new ValleyMap(seed);
        for(var z=-ValleyMap.Limit;z<=ValleyMap.Limit;z+=100)
        {
            var center=new GroundPoint((int)valley.River.Center(z),z);
            Assert(valley.GroundHeight(center)<RiverChannel.Level);
            Assert(valley.Track.Clearance(center)>valley.River.Width(z)+175);
            Assert(!valley.Shelters.Any(site=>site.Bounds.Contains(center,(int)valley.River.Width(z)+80)));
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
    var walker = new Walker(2, player.Position.Offset(0, RailwayGame.WalkerReach+45), 2);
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
    defense.Input(1,new(0,0,0,true,false));
    Assert(observer.Apply(defense.Step()) && observer.State.Bodies![0].Wire == false);
    Assert(WorldInventory.Held(observer.State.Supplies,1)?.Kind == ItemKind.WireBat);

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

Check("throws rise, strike walls, land and resume identically on the host and guest", () =>
{
    var game=new RailwayGame([1],49);
    var depot=game.Map.Shelters.First(s=>s.Kind==ShelterKind.Depot);
    var side=depot.Walls.First(w=>w.Right-w.Left>w.Front-w.Back);
    var near=new GroundPoint((side.Left+side.Right)/2,side.Front+55);
    var player=game.State.Players[0] with { Position=near, Heading=180 };
    var stock=game.State.Supplies.ToArray();
    stock[0]=stock[0] with { Available=false,Carrier=player.Id };
    game=new(game.State with { Players=[player], Supplies=stock });
    var guest=new RailwayGame(game.State);
    game.Input(1,new(0,0,180,true,false));
    Assert(guest.Apply(game.Step()));
    var launch=game.State.Supplies[0].Flight!;
    Assert(launch.Rise>0 && launch.Elevation>100 && WorldInventory.Held(game.State.Supplies,1)==null);
    Assert(guest.Apply(game.Step()) && game.State.Supplies[0].Flight!.Elevation>launch.Elevation);
    var save=new CrewCheckpoint(SignalCodec.Version,Guid.NewGuid(),true,1,1,false,1,true,[],game.State);
    var resumed=new RailwayGame(CrewLobby.Load(save.ToJson())!.World!);
    for (var i=0;i<20;i++)
    {
        Assert(guest.Apply(game.Step()));
        resumed.Step();
        Assert(game.State.Supplies[0]==guest.State.Supplies[0] && game.State.Supplies[0]==resumed.State.Supplies[0]);
    }
    Assert(game.State.Supplies[0] is { Flight:null,Available:true } && game.State.Supplies[0].Position.Z>=side.Front);
});

Check("rail bends and damaged wall and roof bays reproduce from the world seed", () =>
{
    var a=new ValleyMap(11);
    var b=new ValleyMap(11);
    var c=new ValleyMap(172);
    Assert(a.Track.Center(0)==0 && a.Track.Center(9000)!=0 && a.Track.Center(9000)!=c.Track.Center(9000));
    Assert(a.Shelters.Zip(b.Shelters).All(pair=>pair.First.Shell.Panels.SequenceEqual(pair.Second.Shell.Panels) && pair.First.Shell.Roof.SequenceEqual(pair.Second.Shell.Roof)));
    Assert(a.Shelters.Any(s=>s.Shell.Panels.Any(p=>p.Sill==0)));
    Assert(!a.FreightCar.Shell.Panels.SequenceEqual(c.FreightCar.Shell.Panels));
    Assert(a.Shelters.Any(s=>Math.Abs(s.Center.Z)>6400));
    Assert(a.Defense!.Sockets.SequenceEqual(b.Defense!.Sockets));
    foreach (var site in a.Shelters.Where(s=>!s.IsRailcar))
    {
        var defense = a.Defense.Sites.FirstOrDefault(candidate => candidate.Shelter == site);
        if (defense == null) Assert(site.Walls.Length*2 < site.Shell.Panels.Length);
        else
        {
            var breaches = a.Defense.Sockets.Where(socket => socket.SiteId == defense.Id).ToArray();
            Assert(breaches.Length == 2 && breaches.All(socket => a.CanStand(socket.Position, 0)));
            Assert(a.CanStand(site.Door, 0));
        }
        foreach (var panel in site.Shell.Panels)
        foreach (var other in site.Shell.Panels.Where(p=>p!=panel))
            Assert(!panel.Bounds.Overlaps(other.Bounds));
        foreach (var roof in site.Shell.Roof)
        {
            Assert(site.RoofUnderside(roof,roof.Bounds.Left)>=site.WallHeight && site.RoofUnderside(roof,roof.Bounds.Right)>=site.WallHeight);
            Assert(site.Shell.Panels.Any(p=>(p.Crown>0 || p.Sill>=site.WallHeight) && p.Bounds.Overlaps(roof.Bounds)));
        }
    }
});

Check("each house has a portable candle which survives a throw and checkpoint reload", () =>
{
    var game = new RailwayGame([1],23);
    var frame = game.State;
    var houses = game.Map.Shelters.Where(s=>!s.IsRailcar).ToArray();
    var candles = frame.Supplies.Where(s=>s.Kind==ItemKind.Candle).ToArray();
    Assert(houses.All(h=>candles.Count(c=>h.Bounds.Contains(c.Position))==1));
    var save = new CrewCheckpoint(SignalCodec.Version,Guid.NewGuid(),true,1,1,false,1,true,[],frame);
    var prior = save with { World=frame with { Supplies=frame.Supplies.Take(WorldInventory.FirstCandle).ToArray() } };
    Assert(CrewLobby.Load(prior.ToJson()) == null);
    var candle = candles[0];
    var player = frame.Players[0] with { Position=candle.Position };
    WorldInventory.Handle(game.Map,player,frame.Supplies);
    Assert(WorldInventory.Held(frame.Supplies,player.Id)?.Id==candle.Id);
    WorldInventory.Handle(game.Map,player,frame.Supplies);
    Assert(frame.Supplies[candle.Id].Flight!=null);
    var restored = CrewLobby.Load(save.ToJson())!.World!;
    for (var i=0;i<30;i++) WorldInventory.Advance(game.Map,restored.Supplies);
    Assert(restored.Supplies[candle.Id] is { Available:true, Carrier:0, Flight:null, Kind:ItemKind.Candle });
});

Check("only a wrench installs local salvage once and replicas restore the same solid wall", () =>
{
    var game = new RailwayGame([1],23,layout:1);
    var repair = game.Map.Repairs[0];
    var player = game.State.Players[0] with { Position=repair.Fallen };
    var items = game.State.Supplies.ToArray();
    var count = 0;
    Assert(WorldInventory.NearUnrepairedWall(game.Map,repair.Fallen,items) && WorldInventory.NearUnrepairedWall(game.Map,repair.Socket,items));
    Assert(!WorldInventory.ApplyHeld(game.Map,player,items,ref count));
    WorldInventory.Handle(game.Map,player,items);
    Assert(WorldInventory.Held(items,1)?.Id==repair.Id);
    WorldInventory.Handle(game.Map,player,items);
    Assert(items[repair.Id].Flight!=null);
    items[repair.Id] = items[repair.Id] with { Position=repair.Fallen, Flight=null };
    items[10] = items[10] with { Available=false, Carrier=1 };
    Assert(WorldInventory.Nearby(game.Map,player,items,0).Kind==InteractionKind.Rebuild);
    game = new(game.State with { Players=[player],Supplies=items });
    var guest = new RailwayGame(game.State);
    game.Input(1,new(0,0,0,false,true));
    Assert(guest.Apply(game.Step()));
    Assert(game.State.Supplies[repair.Id] is { FittedAt:1,Available:false } && game.State.Repaired==0);
    var resumed = new RailwayGame(game.State);
    foreach (var world in new[]{game,guest,resumed})
    {
        Assert(!world.Map.CanStand(repair.Socket,0));
        Assert(!WorldInventory.NearUnrepairedWall(world.Map,repair.Fallen,world.State.Supplies));
        Assert(world.Map.Repairs.Count(r=>r.Site.Walls.Contains(r.Bounds))==1);
        Assert(WorldInventory.Nearby(world.Map,player,world.State.Supplies,0).Kind!=InteractionKind.Rebuild);
    }
    for (var i=0;i<WallRepair.Duration;i++) Assert(guest.Apply(game.Step()));
    Assert(game.State.Supplies.SequenceEqual(guest.State.Supplies));
});

Check("jump replicates and resumes midair without retriggering", () =>
{
    var host = new RailwayGame([1],219);
    var guest = new RailwayGame(host.State);
    host.Input(1,new(0,0,180,false,false,Jump:true));
    Assert(guest.Apply(host.Step()));
    var airborne = host.State.Players[0];
    Assert(airborne.Lift > 0 && airborne.LastSwingTick == 0 && guest.State.Players[0] == airborne);
    var restored = new RailwayGame(host.State);
    host.Input(1,new(0,0,180,false,false,Jump:true));
    var peak = airborne.Lift;
    for (var i=0;i<15;i++)
    {
        Assert(guest.Apply(host.Step()));
        restored.Step();
        var player = host.State.Players[0];
        peak = Math.Max(peak,player.Lift);
        Assert(player == guest.State.Players[0] && player.Lift == restored.State.Players[0].Lift);
    }
    Assert(peak > 100 && host.State.Players[0].Lift == 0 && host.State.Players[0].VerticalSpeed == 0);
});

Check("all twelve items fit in the shared railcar rack and can be retrieved after reopening", () =>
{
    var initial = new RailwayGame([1,2],786);
    var one = new PlayerState(1,initial.Map.Rack);
    var items = initial.State.Supplies.ToArray();
    var repair = 0;
    for (var i=0;i<WorldInventory.RackItemCount;i++)
    {
        var pickup = one with { Position = items[i].Position };
        WorldInventory.Handle(initial.Map,pickup,items);
        Assert(WorldInventory.Held(items,1)?.Id == items[i].Id);
        WorldInventory.ApplyHeld(initial.Map,one,items,ref repair);
        Assert(items[i].Stowed && items[i].Available && items[i].Carrier == 0);
    }
    var snapshot = initial.State with { Supplies = items };
    var checkpoint = new CrewCheckpoint(SignalCodec.Version,Guid.NewGuid(),true,1,1,false,2,true,
        [new(2,new string('x',64))],snapshot);
    var reloaded = CrewLobby.Load(checkpoint.ToJson())!.World!;
    Assert(reloaded.Supplies.Count(s => s.Stowed) == WorldInventory.RackItemCount);
    var host = new RailwayGame(reloaded with { Players = [one,new(2,initial.Map.RackSlot(11))] });
    var guest = new RailwayGame(host.State);
    host.Input(2,new(0,0,0,true,false));
    Assert(guest.Apply(host.Step()));
    Assert(WorldInventory.Held(guest.State.Supplies,2) is { Kind: ItemKind.Bat, Stowed: false });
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
    var world = new RailwayGame([],80);
    var before = world.State.Walkers.ToArray();
    for(var i=0;i<20;i++) world.Step();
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

Check("field dressings spawn in buildings, heal on completion and survive save and replication", () =>
{
    var game = new RailwayGame([1], 8);
    var stock = game.State.Supplies.Where(s => s.Kind == ItemKind.Dressing).ToArray();
    Assert(stock.Length == 5 && stock.All(s => s.Available && game.Map.CanStand(s.Position)));
    Assert(game.Map.Shelters.Count(s => !s.IsRailcar && stock.Any(item => s.Bounds.Contains(item.Position))) == 5);
    var old = new CrewCheckpoint(SignalCodec.Version, Guid.NewGuid(), true, 1, 1, false, 1, true, [],
        game.State with { Supplies = game.State.Supplies.Take(WorldInventory.FirstDressing).ToArray() });
    Assert(CrewLobby.Load(old.ToJson()) == null);

    var player = new PlayerState(1, new(380, 920), Health: 2);
    var supplies = game.State.Supplies.ToArray();
    var id = stock[0].Id;
    supplies[id] = supplies[id] with { Carrier = 1, Available = false };
    var frame = game.State with {
        Tick = 40, Players = [player], Supplies = supplies,
        Walkers = [new(0, new(3900, 900), 0)],
        Life = game.State.Life! with { Animals = game.State.Life!.Animals.Select(a => a with { Health = 0, Harvested = true }).ToArray() }
    };
    var host = new RailwayGame(frame);
    var guest = new RailwayGame(host.State);
    host.Input(1, new(0, 0, 0, false, true));
    Assert(guest.Apply(host.Step()));
    var start = host.State;
    var ready = start.Players[0].DressingReadyTick;
    Assert(ready == host.State.Tick + RailwayGame.DressingTicks && host.State.Players[0].Health == 2);
    var save = old with { World = start };
    var resumed = new RailwayGame(CrewLobby.Load(save.ToJson())!.World!);
    while (host.State.Tick < ready)
    {
        Assert(guest.Apply(host.Step()));
        resumed.Step();
        Assert(guest.State.Players.SequenceEqual(host.State.Players) && resumed.State.Players.SequenceEqual(host.State.Players));
    }
    Assert(host.State.Players[0] is { Health: 3, DressingReadyTick: 0 });
    Assert(host.State.Supplies[id] is { Available: false, Carrier: 0 } && guest.State.Supplies[id] == host.State.Supplies[id]);

    var interrupted = new RailwayGame(start with {
        Tick = ready - 1, Walkers = [new(0, player.Position.Offset(0, 55), 2, Attack: new(1, ready))]
    });
    interrupted.Step();
    Assert(interrupted.State.Players[0] is { Health: 1, DressingReadyTick: 0 });
    Assert(WorldInventory.Held(interrupted.State.Supplies, 1)?.Id == id);

    var thrown = new RailwayGame(start);
    thrown.Input(1, new(0, 0, 0, true, false));
    thrown.Step();
    Assert(thrown.State.Players[0] is { Health: 2, DressingReadyTick: 0 } && thrown.State.Supplies[id].Flight != null);

    var healthy = new RailwayGame(frame with { Players = [player with { Health = 3 }] });
    healthy.Input(1, new(0, 0, 0, false, true));
    healthy.Step();
    Assert(healthy.State.Players[0].DressingReadyTick == 0 && WorldInventory.Held(healthy.State.Supplies, 1)?.Id == id);

    var rack = new RailwayGame(frame with { Players = [player with { Position = game.Map.Rack }] });
    rack.Input(1, new(0, 0, 0, false, true));
    rack.Step();
    Assert(rack.State.Supplies[id] is { Stowed: true, Carrier: 0 } && rack.State.Players[0].DressingReadyTick == 0);

    var roof = Dawntoll.Core.Simulation.Defense.RoofDefense.Sites(game.Map).First();
    var deckPlayer = player with {
        Position = roof.Shelter.Center, Lift = roof.Height,
        Roof = new(roof.Id, Dawntoll.Core.Simulation.Defense.RoofTravel.Deck)
    };
    var deck = new RailwayGame(frame with { Players = [deckPlayer] });
    deck.Input(1, new(0, 0, 0, false, true));
    deck.Step();
    Assert(deck.State.Players[0].DressingReadyTick == deck.State.Tick + RailwayGame.DressingTicks);
    for (var tick = 0; tick < RailwayGame.DressingTicks; tick++) deck.Step();
    Assert(deck.State.Players[0] is { Health: 3, DressingReadyTick: 0 });

});

Check("landed scrap attracts nearby walkers, expires, and survives replication", () =>
{
    var game = new RailwayGame([1], 8);
    var initial = game.State;
    var legacy = new CrewCheckpoint(SignalCodec.Version, Guid.NewGuid(), true, 1, 1, false, 1, true, [],
        initial with { Supplies = initial.Supplies.Take(WorldInventory.FirstScrap).ToArray() });
    Assert(CrewLobby.Load(legacy.ToJson())==null);

    var player = new PlayerState(1, new(380, 920), LastHitTick: 20);
    var supplies = initial.Supplies.ToArray();
    var id = WorldInventory.FirstScrap;
    supplies[id] = supplies[id] with { Available = false, Carrier = player.Id };
    var animals = initial.Life!.Animals.Select(a => a with { Health = 0, Harvested = true }).ToArray();
    var setup = initial with {
        Tick = 20, Players = [player], Supplies = supplies,
        Walkers = [new(0, new(550, 1080), 2), new(1, new(3900, 900), 2)],
        Life = initial.Life with { Animals = animals }
    };
    var host = new RailwayGame(setup);
    var guest = new RailwayGame(host.State);
    host.Input(player.Id, new(0, 0, 0, true, false));
    Assert(guest.Apply(host.Step()));
    Assert(host.State.Supplies[id] is { Flight: not null, NoiseTick: 0, Carrier: 0 });
    for (var i = 0; i < 20 && host.State.Supplies[id].Flight != null; i++) Assert(guest.Apply(host.Step()));
    var landed = host.State.Supplies[id];
    Assert(landed.Flight == null && landed.NoiseTick == host.State.Tick && guest.State.Supplies[id] == landed);

    var quietItems = host.State.Supplies.ToArray();
    quietItems[id] = landed with { NoiseTick = 0 };
    var held = host.State with { Repaired = 4, Voyage = new(0, 0, VoyagePhase.Hold, 99) };
    var distracted = new RailwayGame(held);
    var quiet = new RailwayGame(held with { Supplies = quietItems });
    distracted.Step();
    quiet.Step();
    Assert(distracted.State.Walkers[0].Position.DistanceSquared(landed.Position) <
        quiet.State.Walkers[0].Position.DistanceSquared(landed.Position));
    Assert(distracted.State.Walkers[1] == quiet.State.Walkers[1]);

    var snapshot = legacy with { World = held };
    Assert(CrewLobby.Load(snapshot.ToJson())?.World?.Supplies[id] == landed);
    var expired = new RailwayGame(held with { Tick = landed.NoiseTick + 60 });
    quiet = new RailwayGame(expired.State with { Supplies = quietItems });
    expired.Step();
    quiet.Step();
    Assert(expired.State.Walkers.SequenceEqual(quiet.State.Walkers));

    var locked = new RailwayGame(held with {
        Tick = landed.NoiseTick + 20,
        Walkers = [new(0, player.Position.Offset(0, 55), 2, Attack: new(1, landed.NoiseTick + 21))]
    });
    locked.Step();
    Assert(locked.State.Players[0].Health == 2 && locked.State.Walkers[0].Attack == null);
});

Check("a lone crew member collects parts and starts the timed hold", () =>
{
    var game = new RailwayGame([1], 42);
    game=new(game.State with { Walkers=game.State.Walkers.Select(w=>w with { Health=0 }).ToArray() });
    void Walk(GroundPoint point)
    {
        for (var i = 0; i < 180; i++)
        {
            var position = game.State.Players[0].Position;
            if (point.DistanceSquared(position) < 4000) return;
            var degrees = (int)Math.Round(Math.Atan2(point.X - position.X, point.Z - position.Z) * 180 / Math.PI);
            game.Input(1, new(100, 0, (degrees + 360) % 360, false, true));
            game.Step();
        }
        throw new Exception("Destination unreachable");
    }
    foreach (var supply in game.State.Supplies.Take(RailwayGame.RepairCost))
    {
        Walk(supply.Position);
        game.Input(1, new(0, 0, 0, true, true));
        game.Step();
        Walk(RailwayGame.Train);
        game.Input(1, new(0, 0, 0, false, true));
        game.Step();
    }
    Assert(game.State.Repaired == RailwayGame.RepairCost && !game.State.Departed);
    Assert(game.State.Voyage.Phase == VoyagePhase.Hold && game.State.Voyage.HoldTicks == 600);
});

Check("the daytime panorama has its own duration and continuous shot boundaries", () =>
{
    for (var shot=0;shot<=Voyage.ArrivalShot;shot++)
    {
        var start=Voyage.ShotStart(shot);
        var duration=Voyage.ShotDuration(shot);
        Assert(Voyage.TravelShot(start)==shot);
        Assert(Voyage.TravelShot(start+duration-.001f)==shot);
        if (shot<Voyage.ArrivalShot) Assert(start+duration==Voyage.ShotStart(shot+1));
        else Assert(start+duration==Voyage.TravelTicks);
    }
    Assert(Voyage.ShotDuration(Voyage.DayShot)==160);
});

Check("a voyage enforces dawn, crew survival and a synchronized overnight arrival", () =>
{
    var initial = new RailwayGame([1, 2], 42).State;
    var earlierLayout = initial;
    var late = new RailwayGame(earlierLayout with { Tick = earlierLayout.Voyage.SunriseAt(earlierLayout.Layout) - 1 });
    late.Step();
    Assert(late.State.Voyage.Loss == Loss.Dawn);
    var ended = late.State.Tick;
    late.Step();
    Assert(late.State.Tick == ended);
    var at = initial.Players[0].Position;
    var fatal = initial with { Tick = 100, Players = [initial.Players[0] with { Health = 1 }, initial.Players[1]],
        Walkers = [new(0, at, 2, Attack: new(1,101))] };
    var alone = new RailwayGame(fatal with { Players = [fatal.Players[0]] });
    alone.Step();
    Assert(alone.State.Voyage.Loss == Loss.Crew);
    var hold = new RailwayGame(fatal with { Repaired = 4, Voyage = new(0,0,VoyagePhase.Hold,99) });
    hold.Step();
    Assert(hold.State.Voyage is { Loss: Loss.Casualty, Casualty: 1 });
    var frame = initial with { Repaired = 4, Tick = 2399,
        Walkers = initial.Walkers.Select(w => w with { Health = 0 }).ToArray() };
    var host = new RailwayGame(frame);
    var guest = new RailwayGame(host.State);
    Assert(guest.Apply(host.Step()));
    Assert(host.State.Walkers.All(w => w.Health > 0) && guest.State.Walkers.SequenceEqual(host.State.Walkers));
    var safe = host.State with { Tick = host.State.Voyage.Since + 599 };
    host = new RailwayGame(safe);
    guest = new RailwayGame(host.State);
    Assert(guest.Apply(host.Step()) && host.State.Voyage.Phase == VoyagePhase.Boarding);
    for (var i = 0; i < Voyage.BoardingTicks * 2 + Voyage.TravelTicks; i++) Assert(guest.Apply(host.Step()));
    Assert(host.State.Voyage.Phase == VoyagePhase.Victory && guest.State.Voyage == host.State.Voyage);
    guest = new RailwayGame(guest.State);
    for (var i = 1; i < Voyage.VictoryTicks; i++) Assert(guest.Apply(host.Step()));
    Assert(host.State.Seed == frame.Seed && !host.State.Voyage.Interactive);
    Assert(guest.Apply(host.Step()));
    Assert(host.State.Voyage is { Level: 2, Phase: VoyagePhase.Repair, HoldTicks: 1200 } && host.State.Seed != frame.Seed);
    Assert(host.State.Voyage.Arrival == host.State.Tick && host.State.Repaired == 0);
    Assert(guest.State.Seed == host.State.Seed && guest.State.Voyage == host.State.Voyage &&
        guest.State.Supplies.SequenceEqual(host.State.Supplies));
});

Check("seven levels scale repair deadlines and preserve travelling companions", VoyageProgressionChecks.Run);

Check("roof ladder, cannon, and awning replicate", RoofDefenseChecks.Run);
Check("building salvage, staging, fastening, and reinforcement persist", BuildingDefenseChecks.Run);

Check("fallen zombie joints settle, wake under another player's feet and replicate after a reload", () =>
{
    var game=new RailwayGame([1,2],55);
    var at=new GroundPoint(245,1650);
    var items=game.State.Supplies.ToArray();
    items[11]=items[11] with { Kind=ItemKind.WireBat,Carrier=1,Available=false };
    game=new(game.State with { Players=[new(1,at),new(2,at.Offset(300,0))],Supplies=items,Walkers=[new(0,at.Offset(0,110),2)] });
    var guest=new RailwayGame(game.State);
    void Step()
    {
        Assert(guest.Apply(game.Step()));
        Assert(guest.State.Bodies!.Single().Pose.SequenceEqual(game.State.Bodies!.Single().Pose));
    }
    game.Input(1,new(0,0,0,false,true));
    for (var i = 0; i < RailwayGame.SwingContactTicks; i++) Assert(guest.Apply(game.Step()));
    Step();
    var falling=game.State.Bodies!.Single();
    Assert(falling.Actor==~0 && game.State.Walkers[0].Health==0 && falling.Point(Joint.Head).Y>1.3f);
    var restored=new RailwayGame(game.State);
    restored.Step(); Step();
    Assert(restored.State.Bodies![0].Pose.SequenceEqual(game.State.Bodies![0].Pose));
    for(var i=0;i<140 && game.State.Bodies![0].Velocity!=null;i++) Step();
    var resting=game.State.Bodies![0];
    Assert(resting.Velocity==null && resting.Point(Joint.Head).Y<.45f,"body never settled flat");
    Assert(game.Step().Bodies==null);
    var hip=resting.Point(Joint.Pelvis);
    var foot=new GroundPoint((int)(hip.X*100)-90,(int)(hip.Z*100));
    game=new(game.State with {Players=[game.State.Players[0],new(2,foot,90)]});
    guest=new(game.State);
    game.Input(2,new(100,0,90,false,false));
    for(var i=0;i<5;i++) Step();
    Assert(!game.State.Bodies![0].Pose.SequenceEqual(resting.Pose),"another player's feet must move a sleeping body");
});

Check("player leaves a body, cannot act while dead and returns in a coach after thirty ticks", () =>
{
    var game=new RailwayGame([1],73);
    var at=game.State.Players[0].Position;
    game=new(game.State with { Tick=19,Players=[new(1,at,Health:1),new(2,at.Offset(1200,0))],Walkers=[new(0,at.Offset(0,35),2)] });
    var guest=new RailwayGame(game.State);
    Assert(guest.Apply(game.Step()));
    for (var i=0;i<RailwayGame.WalkerWindupTicks;i++) Assert(guest.Apply(game.Step()));
    Assert(game.State.Players[0].Health==0 && game.State.Bodies!.Single().Actor==1);
    var restored=new RailwayGame(game.State);
    for(var i=1;i<=30;i++)
    {
        game.Input(1,new(100,0,180,true,true,Jump:true));
        Assert(guest.Apply(game.Step()));
        restored.Step();
        Assert(guest.State.Players[0]==game.State.Players[0] && restored.State.Players[0]==game.State.Players[0]);
        if(i<30) Assert(game.State.Players[0].Health==0 && game.State.Players[0].Position==at);
    }
    var alive=game.State.Players[0];
    Assert(alive.Health==3 && game.Map.Shelters.Any(s=>s.Kind==ShelterKind.Coach && s.Bounds.Contains(alive.Position)));
    Assert(game.State.Bodies!.Length==1 && game.State.Bodies[0].Born==20+RailwayGame.WalkerWindupTicks && game.Map.CanStand(alive.Position));
});

var failures = 0;
foreach (var check in checks)
{
    try { await check.Run(); Console.WriteLine($"PASS {check.Name}"); }
    catch (Exception error) { failures++; Console.Error.WriteLine($"FAIL {check.Name}: {error}"); }
}
Console.WriteLine($"{checks.Count - failures}/{checks.Count} passed");
return failures == 0 ? 0 : 1;
