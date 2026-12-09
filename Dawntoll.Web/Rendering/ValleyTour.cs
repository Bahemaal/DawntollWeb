using System.Numerics;
using Dawntoll.Core;
using Microsoft.JSInterop;

namespace Dawntoll.Web.Rendering;

public sealed class ValleyTour
{
    private readonly RailwayGame _game;
    private readonly ValleyRenderer _renderer;
    private readonly int _walker;
    private double _last;
    private double _elapsed;
    private double _pending;
    private Vector3 _focus;
    private Vector3 _eye;

    public ValleyTour(int seed)
    {
        _game = new([],seed);
        _renderer = new(0,0,_game.Map);
        _walker = _game.State.Walkers.MinBy(w => w.Position.DistanceSquared(RailwayGame.Train))!.Id;
    }

    private Vector3 Surface(GroundPoint p) => new(p.X*.01f,(float)_game.Map.WalkingHeight(p)*.01f,p.Z*.01f);

    public void Render(IJSInProcessObjectReference gpu, double now)
    {
        var dt = _last == 0 ? 0 : Math.Clamp((now-_last)/1000,0,.2);
        _last = now;
        _elapsed += dt;
        _pending += dt;
        while (_pending >= .1)
        {
            _game.Step();
            _pending -= .1;
        }
        var walker = _game.State.Walkers.First(w=>w.Id==_walker);
        var t = (float)_elapsed;
        var along = .5f-.5f*MathF.Cos(t*.075f);
        var focus = Vector3.Lerp(Surface(walker.Position)+Vector3.UnitY, new(0,2.4f,-4), along);
        var eye = focus+new Vector3(3.5f+6*MathF.Sin(t*.047f),3.7f+along*2.8f,10+along*3.5f);
        var under = new GroundPoint((int)(eye.X*100),(int)(eye.Z*100));
        var surface = Surface(under).Y;
        var roof = _game.Map.Shelters.FirstOrDefault(s=>s.Bounds.Contains(under,65));
        eye.Y = Math.Max(eye.Y,surface+(roof?.WallHeight??0)*.01f+1.5f);
        var follow = _elapsed==0 ? 1 : 1-MathF.Exp(-2*(float)dt);
        _focus = Vector3.Lerp(_focus,focus,follow);
        _eye = Vector3.Lerp(_eye,eye,follow);
        _renderer.Flyover(gpu,_game.State,now,_eye,_focus);
    }
}
