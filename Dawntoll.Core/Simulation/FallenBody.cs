using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.Simulation.Defense;
using Dawntoll.Core.World;
using Dawntoll.Core.World.Actors;
using System.Buffers.Binary;
using System.Numerics;

namespace Dawntoll.Core.Simulation;

public enum Joint { Pelvis, Chest, Head, LeftHip, RightHip, LeftShoulder, RightShoulder, LeftElbow, RightElbow, LeftHand, RightHand, LeftKnee, RightKnee, LeftFoot, RightFoot }

public sealed record FallenBody(int Id, int Actor, int Born, int Heading, byte[] Pose, byte[]? Velocity, int Quiet = 0,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] bool? Wire = null)
{
    public const int JointCount = 15;
    public Vector3 Point(Joint joint) => Read(Pose, (int)joint);
    internal static Vector3 Read(byte[] data, int index)
    {
        var span = data.AsSpan(index * 6, 6);
        return new Vector3(BinaryPrimitives.ReadInt16LittleEndian(span), BinaryPrimitives.ReadInt16LittleEndian(span[2..]),
            BinaryPrimitives.ReadInt16LittleEndian(span[4..])) * .01f;
    }

    internal static byte[] Pack(ReadOnlySpan<Vector3> points)
    {
        var data = new byte[JointCount * 6];
        static short Cm(float value) => (short)Math.Clamp(MathF.Round(value * 100), short.MinValue, short.MaxValue);
        for (var i = 0; i < points.Length; i++)
        {
            var span = data.AsSpan(i * 6, 6);
            BinaryPrimitives.WriteInt16LittleEndian(span, Cm(points[i].X));
            BinaryPrimitives.WriteInt16LittleEndian(span[2..], Cm(points[i].Y));
            BinaryPrimitives.WriteInt16LittleEndian(span[4..], Cm(points[i].Z));
        }
        return data;
    }
}

internal readonly record struct FootSweep(Vector3 From, Vector3 To);

public static class BodyDynamics
{
    private static readonly Vector3[] Rest = [
        new(0,.84f,0),new(0,1.34f,.04f),new(0,1.60f,.07f),
        new(-.106f,.84f,0),new(.106f,.84f,0),new(-.20f,1.34f,.04f),new(.20f,1.34f,.04f),
        new(-.25f,1.10f,.13f),new(.25f,1.10f,.13f),new(-.22f,.94f,.31f),new(.22f,.94f,.31f),
        new(-.11f,.46f,.11f),new(.11f,.46f,.11f),new(-.11f,.085f,0),new(.11f,.085f,0)];
    private static readonly float[] Radii = [.14f, .16f, .14f, .095f, .095f, .10f, .10f, .075f, .075f, .056f, .056f, .09f, .09f, .075f, .075f];
    private static readonly float[] Mobility = [.38f, .34f, .68f, .52f, .52f, .52f, .52f, 1, 1, 1.3f, 1.3f, .85f, .85f, 1, 1];
    private readonly record struct Link(int A, int B, float Min, float Max);
    private static readonly Link[] Links = MakeLinks();

    private static Link[] MakeLinks()
    {
        var links = new List<Link>();
        void Link(int a, int b, float min = 1, float max = 1)
        {
            var length = Vector3.Distance(Rest[a], Rest[b]);
            links.Add(new(a, b, min * length, max * length));
        }
        foreach (var a in new[] { 0, 1, 3, 4, 5, 6 })
            foreach (var b in new[] { 0, 1, 3, 4, 5, 6 }) if (b > a) Link(a, b);
        Link(1, 2); Link(5, 2, .86f, 1.12f); Link(6, 2, .86f, 1.12f); Link(0, 2, .9f, 1.04f);
        for (var side = 0; side < 2; side++)
        {
            Link(3 + side, 11 + side); Link(11 + side, 13 + side); Link(3 + side, 13 + side, .44f, 1.03f);
            Link(5 + side, 7 + side); Link(7 + side, 9 + side); Link(5 + side, 9 + side, .42f, 1.08f);
        }
        return links.ToArray();
    }

    public static FallenBody Create(int id, int actor, int tick, int seed, GroundPoint p, float elevation, int heading, Vector2 impact, float impulse = 1)
    {
        var yaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, heading * MathF.PI / 180);
        var origin = new Vector3(p.X * .01f, elevation, p.Z * .01f);
        var scale = ActorAppearance.Height(actor, seed);
        var points = new Vector3[Rest.Length];
        var speeds = new Vector3[Rest.Length];
        var direction = impact.LengthSquared() > .001f ? Vector2.Normalize(impact) : new Vector2(.48f, .88f);
        var side = new Vector3(direction.Y, 0, -direction.X) * (((id + tick) & 1) == 0 ? .28f : -.28f);
        var push = new Vector3(direction.X, 0, direction.Y);
        for (var i = 0; i < Rest.Length; i++)
        {
            var offset = Rest[i];
            if (actor < 0 && offset.Y > .88f) offset.Z += .14f * (offset.Y - .84f) * 2;
            points[i] = origin + Vector3.Transform(offset * scale, yaw);
            speeds[i] = ((push * 1.65f + side) * offset.Y + Vector3.UnitY * (.16f * offset.Y)) * impulse;
            if (i is 7 or 8 or 9 or 10) speeds[i] += side * (i % 2 == 0 ? 1 : -1);
        }
        return new(id, actor, tick, heading, FallenBody.Pack(points), FallenBody.Pack(speeds));
    }

    internal static void Feet(List<FootSweep> feet, ValleyMap map, GroundPoint from, GroundPoint to, int heading, int tick, int id, int lift)
    {
        if (from == to || from.DistanceSquared(to) > 10000) return;
        var angle = heading * MathF.PI / 180;
        var right = new Vector3(MathF.Cos(angle), 0, -MathF.Sin(angle));
        var move = new Vector3(to.X - from.X, 0, to.Z - from.Z) * .01f;
        var forward = Vector3.Normalize(move);
        var start = new Vector3(from.X * .01f, (float)map.WalkingHeight(from) * .01f, from.Z * .01f);
        var end = new Vector3(to.X * .01f, (float)map.WalkingHeight(to) * .01f, to.Z * .01f);
        for (var side = -1; side <= 1; side += 2)
        {
            Vector3 Offset(int t)
            {
                var phase = t * .88f + id * 1.7f + (side < 0 ? MathF.PI : 0);
                return right * (side * .115f) + forward * (.20f * MathF.Sin(phase)) + Vector3.UnitY * (.09f + lift * .01f + .075f * Math.Max(0, MathF.Cos(phase)));
            }
            feet.Add(new(start + Offset(tick - 1), end + Offset(tick)));
        }
    }

    private static readonly List<FootSweep> NoFeet = [];
    public static FallenBody Step(FallenBody body, ValleyMap map, int seed) => Step(body, map, seed, NoFeet);

    internal static FallenBody Step(FallenBody body, ValleyMap map, int seed, List<FootSweep> feet)
    {
        var root = body.Point(Joint.Pelvis);
        if (body.Velocity == null && !feet.Any(f => Vector3.DistanceSquared(root, f.To) < 6.25f)) return body;
        Span<Vector3> p = stackalloc Vector3[FallenBody.JointCount];
        Span<Vector3> v = stackalloc Vector3[p.Length];
        for (var i = 0; i < p.Length; i++)
        {
            p[i] = FallenBody.Read(body.Pose, i);
            v[i] = body.Velocity == null ? Vector3.Zero : FallenBody.Read(body.Velocity, i);
        }
        var kicked = false;
        foreach (var foot in feet)
        {
            if (Vector3.DistanceSquared(root, foot.To) > 6.25f) continue;
            var path = foot.To - foot.From;
            for (var i = 0; i < p.Length; i++)
            {
                var t = Math.Clamp(Vector3.Dot(p[i] - foot.From, path) / Math.Max(.0001f, path.LengthSquared()), 0, 1);
                var separation = p[i] - Vector3.Lerp(foot.From, foot.To, t);
                var reach = Radii[i] + .13f;
                if (separation.LengthSquared() >= reach * reach) continue;
                var contact = 1 - separation.Length() / reach;
                v[i] += Vector3.Clamp(path * 4, -Vector3.One * 2, Vector3.One * 2) * (.35f + contact) + Vector3.UnitY * (.25f + contact * .45f);
                kicked = true;
            }
        }
        if (body.Velocity == null && !kicked) return body;
        var scale = ActorAppearance.Height(body.Actor, seed);
        Span<Vector3> prior = stackalloc Vector3[p.Length];
        const float dt = .025f;
        var contacts = 0;
        var roofs = RoofDefense.Sites(map);
        for (var step = 0; step < 4; step++)
        {
            p.CopyTo(prior);
            for (var i = 0; i < p.Length; i++)
            {
                v[i].Y -= 9.81f * dt;
                p[i] += v[i] * dt;
            }
            for (var pass = 0; pass < 5; pass++)
            {
                foreach (var link in Links)
                {
                    var delta = p[link.B] - p[link.A];
                    var length = delta.Length();
                    if (length < .0001f) continue;
                    var excess = length - Math.Clamp(length, link.Min * scale, link.Max * scale);
                    var correction = delta * (excess / (length * (Mobility[link.A] + Mobility[link.B])));
                    p[link.A] += correction * Mobility[link.A];
                    p[link.B] -= correction * Mobility[link.B];
                }
                for (var i = 0; i < p.Length; i++)
                {
                    var ground = Ground(p[i]);
                    var platform = RoofDefense.BodySupport(roofs, ground, prior[i].Y * 100);
                    if (platform == null && !map.CanStand(ground, 5))
                    {
                        p[i].X = prior[i].X;
                        p[i].Z = prior[i].Z;
                        ground = Ground(p[i]);
                        platform = RoofDefense.BodySupport(roofs, ground, prior[i].Y * 100);
                    }
                    var floor = (float)(platform ?? map.ItemSupportHeight(ground)) * .01f + Radii[i] * scale;
                    if (p[i].Y <= floor + .002f)
                    {
                        p[i].Y = floor;
                        if (pass == 4)
                        {
                            p[i].X = float.Lerp(prior[i].X, p[i].X, .61f);
                            p[i].Z = float.Lerp(prior[i].Z, p[i].Z, .61f);
                            contacts++;
                        }
                    }
                }
            }
            for (var i = 0; i < p.Length; i++) v[i] = (p[i] - prior[i]) * (.982f / dt);
        }
        var fastest = 0f;
        foreach (var speed in v) fastest = Math.Max(fastest, speed.LengthSquared());
        var quiet = !kicked && contacts >= 8 && fastest < .08f ? body.Quiet + 1 : 0;
        return body with { Pose = FallenBody.Pack(p), Velocity = quiet >= 6 ? null : FallenBody.Pack(v), Quiet = quiet };
    }

    private static GroundPoint Ground(Vector3 p) => new((int)MathF.Round(p.X * 100), (int)MathF.Round(p.Z * 100));
}
