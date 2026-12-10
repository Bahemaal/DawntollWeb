using System.Numerics;

namespace Dawntoll.Web.Rendering.Audio;

internal sealed class WalkerFootsteps
{
    public const float Radius = 8;
    private const double StepTailMilliseconds = 650;
    private readonly Step[] _nearest = new Step[2];
    private readonly Voice[] _voices = new Voice[2];
    private int _count;

    internal readonly record struct Step(int Actor, Vector3 Position, float Distance, bool Contact, bool Drag);
    private readonly record struct Voice(int Actor, double Expires);

    public void Observe(int actor, Vector3 position, float distance, bool contact, bool drag)
    {
        if (distance >= Radius) return;
        var index = 0;
        while (index < _count && _nearest[index].Distance <= distance) index++;
        if (index == _nearest.Length) return;
        if (index == 0 && _count > 0) _nearest[1] = _nearest[0];
        _nearest[index] = new(actor, position, distance, contact, drag);
        _count = Math.Min(_count + 1, _nearest.Length);
    }

    public ReadOnlySpan<Step> FinishFrame(double now)
    {
        var audible = 0;
        for (var i = 0; i < _count; i++)
        {
            var step = _nearest[i];
            if (!step.Contact) continue;
            var slot = -1;
            for (var j = 0; j < _voices.Length; j++)
            {
                if (_voices[j].Actor == step.Actor) { slot = j; break; }
                if (slot < 0 && _voices[j].Expires <= now) slot = j;
            }
            if (slot < 0) continue;
            _voices[slot] = new(step.Actor, now + StepTailMilliseconds);
            _nearest[audible++] = step;
        }
        _count = 0;
        return _nearest.AsSpan(0, audible);
    }
}
