using Dawntoll.Core.Simulation.Game;
using Dawntoll.Core.Simulation;

namespace Dawntoll.Web.Rendering;

internal readonly record struct RenderInterval(WorldFrame Start, WorldFrame End, float Blend)
{
    public float Tick => Start.Tick + (End.Tick - Start.Tick) * Blend;
}

internal sealed class ValleyPlayback
{
    private readonly List<WorldFrame> _samples = new(6);
    private double _tick;
    private double _last;

    public RenderInterval Sample(WorldFrame newest, double now)
    {
        const double delay = 1.25;
        if (_samples.Count == 0 || newest.Tick < _samples[^1].Tick || newest.Tick - _samples[^1].Tick > 5 || now - _last > 650)
        {
            _samples.Clear();
            _samples.Add(newest);
            _tick = newest.Tick - delay;
            _last = now;
        }
        else if (newest.Tick == _samples[^1].Tick) _samples[^1] = newest;
        else _samples.Add(newest);

        var speed = Math.Clamp(1 + .12 * (newest.Tick - _tick - delay), .88, 1.15);
        _tick = Math.Min(newest.Tick, _tick + Math.Max(0, now - _last) * .01 * speed);
        _last = now;
        while (_samples.Count > 1 && _samples[1].Tick <= _tick) _samples.RemoveAt(0);
        var start = _samples[0];
        if (_samples.Count == 1) return new(start, start, 1);
        var end = _samples[1];
        return new(start, end, (float)Math.Clamp((_tick - start.Tick) / (end.Tick - start.Tick), 0, 1));
    }
}
