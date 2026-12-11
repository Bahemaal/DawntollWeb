using Dawntoll.Core.Simulation;
using System.Numerics;

namespace Dawntoll.Web.Rendering.Scene.Animation;

internal sealed class FallenRig(FallenBody from, FallenBody to, float blend)
{
    private readonly Vector3[] _points = Enum.GetValues<Joint>()
        .Select(j => Vector3.Lerp(from.Point(j), to.Point(j), blend)).ToArray();
    private Quaternion _rotation;
    private Vector3 _offset;

    public void Bind(Vector3 a, Vector3 b, Joint start, Joint end)
    {
        var origin = _points[(int)start];
        var delta = _points[(int)end] - origin;
        var across = _points[(int)Joint.RightShoulder] - _points[(int)Joint.LeftShoulder];
        _rotation = Basis(across, delta) * Quaternion.Conjugate(Basis(Vector3.UnitX, b - a));
        _offset = origin - Vector3.Transform(a, _rotation);
    }

    public Vector3 Position(Vector3 p) => _offset + Vector3.Transform(p, _rotation);
    public Vector3 Angles(float pitch, float roll)
    {
        var q = Quaternion.Normalize(_rotation * Quaternion.CreateFromYawPitchRoll(0, pitch, roll));
        return new(MathF.Atan2(2 * (q.W * q.Y + q.X * q.Z), 1 - 2 * (q.Y * q.Y + q.X * q.X)),
            MathF.Asin(Math.Clamp(2 * (q.W * q.X - q.Y * q.Z), -1, 1)),
            MathF.Atan2(2 * (q.W * q.Z + q.Y * q.X), 1 - 2 * (q.X * q.X + q.Z * q.Z)));
    }

    private static Quaternion Basis(Vector3 across, Vector3 along)
    {
        var up = along.LengthSquared() > .00001f ? Vector3.Normalize(along) : Vector3.UnitY;
        var front = Vector3.Cross(across, up);
        if (front.LengthSquared() < .00001f)
            front = Vector3.Cross(Math.Abs(up.Z) < .8f ? Vector3.UnitZ : Vector3.UnitY, up);
        front = Vector3.Normalize(front);
        var right = Vector3.Cross(up, front);
        return Quaternion.CreateFromRotationMatrix(new(right.X, right.Y, right.Z, 0, up.X, up.Y, up.Z, 0, front.X, front.Y, front.Z, 0, 0, 0, 0, 1));
    }
}
