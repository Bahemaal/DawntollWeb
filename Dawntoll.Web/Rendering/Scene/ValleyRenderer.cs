using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.Simulation.Voyages;
using Dawntoll.Web.Rendering.Scene.Train;
using Dawntoll.Core.World;
using Dawntoll.Core.World.Actors;
using Dawntoll.Web.Rendering.Graphics;
using Dawntoll.Web.Rendering.Scene.Lighting;
using Dawntoll.Web.Rendering.Audio;
using System.Numerics;
using Microsoft.JSInterop;

namespace Dawntoll.Web.Rendering.Scene;

public sealed partial class ValleyRenderer(int localId, int heading, ValleyMap map)
{
    public static float[] Cube()
    {
        Vector3[] corners = [new(-1, -1, -1), new(1, -1, -1), new(1, 1, -1), new(-1, 1, -1), new(-1, -1, 1), new(1, -1, 1), new(1, 1, 1), new(-1, 1, 1)];
        int[][] faces = [[0, 1, 2, 3], [5, 4, 7, 6], [4, 0, 3, 7], [1, 5, 6, 2], [3, 2, 6, 7], [4, 5, 1, 0]];
        float[] lights = [.75f, .8f, .68f, .84f, 1, .6f];
        var vertices = new List<float>(144);
        for (var face = 0; face < faces.Length; face++)
            foreach (var index in new[] { 0, 1, 2, 0, 2, 3 })
            {
                var point = corners[faces[face][index]];
                vertices.AddRange([point.X, point.Y, point.Z, lights[face]]);
            }
        return vertices.ToArray();
    }

    internal readonly record struct Instance(Vector3 Origin, Vector3 Travel, Vector3 Scale, Vector3 Pigment, Vector4 Shape, Vector2 Finish);
    private Lantern[] _lanterns = [];
    private readonly List<Instance> _instances = new(4096);
    private WorldFrame? _frame;
    private bool _prepared;
    public int FilmShot { get; set; }

    public async Task StageAsync(IJSInProcessObjectReference gpu, int seed, CancellationToken cancel)
    {
        _lanterns = ValleyLanterns.Place(map, seed);
        var terrain = await new ValleyTerrain(map, seed).BuildAsync(new(seed ^ 0x7d13), cancel);
        cancel.ThrowIfCancellationRequested();
        if (FilmShot == Voyage.DayShot) _film.PrepareDaylight();
        await gpu.InvokeVoidAsync("stageLandscape", seed, terrain.Vertices, terrain.Indices, Scenery(), RollingStock(), Foundation());
        _prepared = true;
    }

    private WorldFrame? _start;
    private readonly ValleyPlayback _playback = new();
    private readonly DepartureFilm _film = new(map);
    private readonly ValleySound? _sound = localId == 0 ? null : new(map, localId);
    private (int? Id, ItemKind? Kind, int Dirt) _held;
    private double _clock;
    private float _yaw = heading * MathF.PI / 180;
    private float _pitch = -.035f;
    private Vector3 _eye;
    private Vector3 _travel;
    private bool _watchingBody;
    private bool _flying;
    private bool _atCannon;
    private static readonly Vector3 Iron = new(.16f, .22f, .21f);
    private static readonly Vector3 Timber = new(.46f, .30f, .19f);
    public int Heading => ((int)Math.Round(_yaw * 180 / Math.PI) % 360 + 360) % 360;
    public int Pitch => (int)Math.Round(_pitch * 180 / Math.PI);

    private void Box(Vector3 center, Vector3 size, Vector3 color, float angle = 0, float taper = 1, Vector3 travel = default, float roll = 0,
        Surface material = Surface.Plain, float turn = 0, float pitch = 0, float coating = 0, List<Instance>? output = null)
    {
        (output ?? _instances).Add(new(center, travel, size, color, new(angle, taper, pitch, roll), new((float)material + coating, turn)));
    }

    private Vector3 Position(GroundPoint p) => new(p.X * .01f, (float)map.WalkingHeight(p) * .01f, p.Z * .01f);

    private static Vector3 Rotate(Vector3 offset, float angle) =>
        new(offset.X * MathF.Cos(angle) + offset.Z * MathF.Sin(angle), offset.Y, offset.Z * MathF.Cos(angle) - offset.X * MathF.Sin(angle));

    private byte[] Scene(WorldFrame frame, WorldFrame start)
    {
        _instances.Clear();
        GroundDefense(frame);
        RoofCannons(frame, start);
        foreach (var item in frame.Supplies.Where(s => s.FittedAt > 0))
            Rebuilding(item, start.Tick, frame.Tick);
        foreach (var s in frame.Supplies.Where(s => s.Available && !s.Stowed && s.Kind != ItemKind.Candle))
        {
            var previous = start.Supplies.FirstOrDefault(p => p.Id == s.Id) ?? s;
            LooseItem(s, previous);
        }
        foreach (var player in frame.Players)
        {
            var previous = start.Players.FirstOrDefault(p => p.Id == player.Id) ?? player;
            if (previous.Health == 0 && player.Health > 0) previous = player;
            if (player.Id == localId)
            {
                _eye = PlayerPosition(previous) + new Vector3(0, 1.65f, 0);
                _travel = PlayerPosition(player) - PlayerPosition(previous);
            }
            else if (!frame.Voyage.Cinematic && frame.Defense?.Jobs.Any(job => job.PlayerId == player.Id) != true &&
                start.Defense?.Jobs.Any(job => job.PlayerId == player.Id) != true) Carried(player, previous, frame.Supplies);
        }
        if (frame.Life is { } life) DroneHull(life, start.Life ?? life);
        return InstanceBytes();
    }

    private Vector3 PlayerPosition(PlayerState player) => Position(player.Position) + Vector3.UnitY * (player.Lift * .01f);
    private Vector3 WalkerPosition(Walker walker) => Position(walker.Position) + Vector3.UnitY * (walker.Lift * .01f);

    private void Carried(PlayerState player, PlayerState previous, Supply[] items)
    {
        var yaw = player.Heading * MathF.PI / 180;
        var before = previous.Heading * MathF.PI / 180;
        if (WorldInventory.Held(items, player.Id) is { } held)
        {
            var hand = new Vector3(.28f, .99f, .38f) * ActorAppearance.CrewHeight(player.Id);
            var from = PlayerPosition(previous) + Rotate(hand, before);
            Item(held.Kind, from, before, -.20f, 1, PlayerPosition(player) + Rotate(hand, yaw) - from, MathF.IEEERemainder(yaw - before, MathF.Tau), held.Id, dirt: held.Dirt);
        }
    }

    private RenderInterval Prepare(IJSInProcessObjectReference gpu, WorldFrame newest, double now)
    {
        var interval = _playback.Sample(newest, now);
        var frame = interval.End;
        if (_frame == null && !_prepared)
        {
            _lanterns = ValleyLanterns.Place(map, frame.Seed);
            var random = new Random(frame.Seed ^ 0x7d13);
            var terrain = new ValleyTerrain(map, frame.Seed).Build(random);
            gpu.InvokeVoid("landscape", terrain.Vertices, terrain.Indices, Scenery(), RollingStock(), Foundation());
        }
        if (!ReferenceEquals(frame, _frame) || !ReferenceEquals(interval.Start, _start))
        {
            if (localId != 0)
            {
                var anchors = new List<float>();
                foreach (var mate in frame.Players.Where(p => p.Id != localId && p.Health > 0))
                {
                    var previous = interval.Start.Players.FirstOrDefault(p => p.Id == mate.Id && p.Health > 0) ?? mate;
                    var from = PlayerPosition(previous) + Vector3.UnitY * (1.87f * ActorAppearance.CrewHeight(mate.Id));
                    var travel = PlayerPosition(mate) - PlayerPosition(previous);
                    anchors.AddRange([mate.Id, from.X, from.Y, from.Z, travel.X, travel.Y, travel.Z]);
                }
                foreach (var dog in frame.Life?.Animals.Where(animal => animal.Owner != 0 && animal.Health > 0) ?? [])
                {
                    var previous = interval.Start.Life?.Animals[dog.Id] ?? dog;
                    var before = frame.Voyage.Cinematic ? _film.Companion(frame, dog, interval.Start.Tick, FilmShot) : Position(previous.Position);
                    var after = frame.Voyage.Cinematic ? _film.Companion(frame, dog, frame.Tick, FilmShot) : Position(dog.Position);
                    var from = before + Vector3.UnitY * .91f;
                    var travel = after - before;
                    anchors.AddRange([-1 - dog.Id, from.X, from.Y, from.Z, travel.X, travel.Y, travel.Z]);
                }
                gpu.InvokeVoid("markers", (object)anchors.ToArray());
            }
            var actors = Scene(frame, interval.Start);
            _instances.Clear();
            if (!frame.Voyage.Cinematic && frame.Players.FirstOrDefault(p => p.Id == localId) is { } local)
                Carried(local, interval.Start.Players.FirstOrDefault(p => p.Id == localId) ?? local, frame.Supplies);
            var body = InstanceBytes();
            _instances.Clear();
            foreach (var item in frame.Supplies.Where(s => s.Stowed))
                _instances.AddRange(ItemPose(item));
            gpu.InvokeVoid("upload", actors, body, InstanceBytes());
            CandleScene.Upload(gpu, map, _lanterns, localId, interval.Start, frame);
            var held = localId == 0 || frame.Cannons?.Any(cannon => cannon.OperatorId == localId) == true
                ? null : WorldInventory.Held(frame.Supplies, localId);
            var appearance = (held?.Id, held?.Kind, held?.Dirt ?? 0);
            if (_frame == null || appearance != _held) { gpu.InvokeVoid("equip", HeldModel(held)); _held = appearance; }
            _frame = frame;
            _start = interval.Start;
        }
        return interval;
    }

    private void Draw(IJSInProcessObjectReference gpu, RenderInterval interval, double now, Vector3 eye, float yaw, float pitch, float departure, float swing, bool fpv = false)
    {
        if (_sound != null) { _sound.Listener = eye; _sound.Riding = interval.End.Voyage.Phase is VoyagePhase.Travel or VoyagePhase.Victory; }
        Animate(gpu, interval, now, eye);
        _sound?.Update(gpu, interval.Start, now);
        var dawn = interval.End.Voyage.Light(interval.Tick, interval.End.Layout);
        if (interval.End.Voyage.Phase is VoyagePhase.Travel or VoyagePhase.Victory)
            dawn = FilmShot switch { 1 => .05f, 2 => .62f, Voyage.DayShot => 1, Voyage.ArrivalShot => 0, _ => dawn };
        var light = ValleyLight.At(map.Sky, dawn);
        var shadowDirection = light.ShadowDirection;
        var right = Vector3.Normalize(new Vector3(shadowDirection.Z, 0, -shadowDirection.X));
        var focus = eye + new Vector3(MathF.Sin(yaw), 0, MathF.Cos(yaw)) * 12;
        const float radius = 20;
        const float texel = 2 * radius / 1024;
        var shadowX = MathF.Round(Vector3.Dot(focus, right) / texel) * texel;
        var shadowY = MathF.Round(Vector3.Dot(focus, Vector3.Cross(shadowDirection, right)) / texel) * texel;
        gpu.InvokeVoid("draw", eye.X, eye.Y, eye.Z, MathF.Sin(yaw), MathF.Cos(yaw), MathF.Cos(pitch), MathF.Sin(pitch), interval.Blend, dawn,
            interval.Tick * .1f, (interval.End.Seed % 8191) * .031f, -yaw, departure, shadowDirection.X, shadowDirection.Y, shadowDirection.Z, swing, shadowX, shadowY, radius,
            light.Sun.X, light.Sun.Y, light.Sun.Z, light.Moon.X, light.Moon.Y, light.Moon.Z, light.Daylight, light.Gold, light.SunPower, light.MoonPower, fpv,
            DepartureFilm.WheelDistance(interval.End, interval.Tick), 10 * (DepartureFilm.WheelDistance(interval.End, interval.Tick + 1) - DepartureFilm.WheelDistance(interval.End, interval.Tick)));
    }

    public void Flyover(IJSInProcessObjectReference gpu, WorldFrame frame, double now, Vector3 eye, Vector3 focus)
    {
        var direction = Vector3.Normalize(focus - eye);
        Draw(gpu, Prepare(gpu, frame, now), now, eye, MathF.Atan2(direction.X, direction.Z), MathF.Asin(direction.Y), 0, 0);
    }

    public void Render(IJSInProcessObjectReference gpu, WorldFrame frame, double now, float mouseX, float mouseY, float stickX, float stickY)
    {
        var seconds = (float)Math.Clamp((now - _clock) / 1000, 0, .05);
        _clock = now;
        var interval = Prepare(gpu, frame, now);
        if (interval.End.Voyage.Cinematic)
        {
            var shot = _film.Camera(interval.End, interval.Tick, FilmShot);
            var direction = Vector3.Normalize(shot.Focus - shot.Eye);
            Draw(gpu, interval, now, shot.Eye, MathF.Atan2(direction.X, direction.Z), MathF.Asin(direction.Y),
                DepartureFilm.Distance(interval.End, interval.Tick, FilmShot), 0, fpv: true);
            return;
        }
        var player = interval.End.Players.First(p => p.Id == localId);
        if (player.Health == 0 && interval.End.Bodies?.LastOrDefault(b => b.Actor == localId) is { } body)
        {
            _watchingBody = true;
            var old = interval.Start.Bodies is { } prior && body.Id < prior.Length ? prior[body.Id] : body;
            var focus = Vector3.Lerp(old.Point(Joint.Chest), body.Point(Joint.Chest), interval.Blend);
            var camera = DeathCamera(focus, body.Heading);
            var look = Vector3.Normalize(focus - camera);
            Draw(gpu, interval, now, camera, MathF.Atan2(look.X, look.Z), MathF.Asin(look.Y), 0, 0);
            return;
        }
        var drone = frame.Life?.Drone;
        var flying = !frame.Departed && drone?.Pilot == localId;
        var cannon = frame.Departed ? null : frame.Cannons?.FirstOrDefault(c => c.OperatorId == localId);
        var atCannon = cannon != null;
        if (_watchingBody || _flying != flying || _atCannon != atCannon)
        {
            _watchingBody = false;
            _flying = flying;
            _atCannon = atCannon;
            _yaw = (flying ? drone!.Heading : cannon?.Heading ?? player.Heading) * MathF.PI / 180;
            _pitch = cannon == null ? -.035f : cannon.Pitch * MathF.PI / 180;
        }
        _yaw += mouseX * .003f + stickX * seconds * 2.7f;
        _pitch = Math.Clamp(_pitch - mouseY * .003f - stickY * seconds * 2, -1, .8f);
        if (cannon != null)
        {
            var offset = MathF.IEEERemainder(_yaw - MathF.PI, MathF.Tau);
            _yaw = MathF.PI + Math.Clamp(offset, -65 * MathF.PI / 180, 65 * MathF.PI / 180);
            _pitch = Math.Clamp(_pitch, -60 * MathF.PI / 180, -8 * MathF.PI / 180);
            Draw(gpu, interval, now, PlayerPosition(frame.Players.First(p => p.Id == localId)) + Vector3.UnitY * 1.65f, _yaw, _pitch, 0, 0);
            return;
        }
        if (flying)
        {
            var current = interval.End.Life?.Drone;
            var previous = interval.Start.Life?.Drone;
            var from = previous?.Pilot == localId ? previous : drone!;
            var to = current?.Pilot == localId ? current : drone!;
            var camera = Vector3.Lerp(DronePosition(from), DronePosition(to), interval.Blend);
            Draw(gpu, interval, now, camera, _yaw, _pitch, 0, 0, fpv: true);
            return;
        }
        var eye = _eye + _travel * interval.Blend;
        var lastSwing = player.LastSwingTick;
        var swing = lastSwing == 0 ? 0 : MathF.Sin(MathF.PI * Math.Clamp((interval.Tick - lastSwing) / RailwayGame.SwingDurationTicks, 0, 1));
        if (Work(interval, localId) is { } job) swing = WorkStroke(job, interval.Tick);
        Draw(gpu, interval, now, eye, _yaw, _pitch, 0, swing);
    }

    private Vector3 DeathCamera(Vector3 focus, int heading)
    {
        var offset = Rotate(new(.32f, 1.30f, -2.35f), heading * MathF.PI / 180);
        var eye = focus + Vector3.UnitY * .23f;
        for (var i = 1; i <= 24; i++)
        {
            var sample = focus + offset * (i / 24f);
            var p = new GroundPoint((int)(sample.X * 100), (int)(sample.Z * 100));
            var site = map.Shelters.FirstOrDefault(s => s.Bounds.Contains(p));
            var above = site != null && focus.Y > (site.FloorHeight + site.WallHeight + site.RoofRise) * .01f;
            if ((!above && !map.CanStand(p, 9)) || sample.Y < (float)map.WalkingHeight(p) * .01f + .12f) break;
            if (!above && site?.Ceiling(p) is int ceiling && sample.Y > (site.FloorHeight + ceiling - 10) * .01f) break;
            eye = sample;
        }
        return eye;
    }
}
