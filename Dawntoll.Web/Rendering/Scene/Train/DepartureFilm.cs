using System.Numerics;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.Simulation.Voyages;
using Dawntoll.Core.World;

namespace Dawntoll.Web.Rendering.Scene.Train;

internal sealed class DepartureFilm(ValleyMap map)
{
    private readonly Dictionary<int,BoardingRun> _runs=[];
    public static int Shot(WorldFrame frame) =>
        Math.Clamp((frame.Tick-frame.Voyage.Since)/Voyage.ShotTicks,0,3);

    public static int Landscape(WorldFrame frame) => Shot(frame) switch
    {
        0 => frame.Seed,
        3 => Voyage.RouteSeed(frame.Seed,4),
        var index => Voyage.RouteSeed(frame.Seed,index)
    };

    public static float Distance(WorldFrame frame, float tick)
    {
        var elapsed = Math.Max(0,tick-frame.Voyage.Since);
        if (frame.Voyage.Phase == VoyagePhase.Boarding) return elapsed*.018f;
        if (frame.Voyage.Phase != VoyagePhase.Travel) return 0;
        var shot=Shot(frame);
        var local=Math.Clamp(elapsed-shot*Voyage.ShotTicks,0,Voyage.ShotTicks);
        if (shot==0)
            return frame.Players.Length*Voyage.BoardingTicks*.018f+local*(.018f+.0035f*local);
        if (shot==3)
        {
            var remaining=1-local/Voyage.ShotTicks;
            return -10*remaining*remaining;
        }
        return -10+local*.33f;
    }

    public Vector3 Actor(WorldFrame frame, int index, float tick)
    {
        var player=frame.Players[index];
        var origin=new Vector3(player.Position.X*.01f,(float)map.WalkingHeight(player.Position)*.01f,player.Position.Z*.01f);
        var elapsed=tick-frame.Voyage.Since-index*Voyage.BoardingTicks;
        if (elapsed<0) return origin;
        var t=Math.Clamp(elapsed/Voyage.BoardingTicks,0,1);
        var door=new Vector3(1.34f,.45f,-5.1f+Distance(frame,tick)+index*.17f);
        var approach=door+new Vector3(2.6f,0,-1.7f);
        if (t<.77f)
        {
            if (!_runs.TryGetValue(index,out var run))
            {
                var endTick=frame.Voyage.Since+(index+.77f)*Voyage.BoardingTicks;
                var endpoint=approach with { Z=approach.Z-Distance(frame,tick)+Distance(frame,endTick) };
                _runs[index]=run=new(map,player.Position,endpoint);
            }
            var ground=run.Sample(t/.77f);
            var at=new Vector3(ground.X,0,ground.Y);
            at.Y=(float)map.WalkingHeight(new((int)(at.X*100),(int)(at.Z*100)))*.01f;
            return at;
        }
        var leap=(t-.77f)/.23f;
        approach.Y=(float)map.WalkingHeight(new((int)(approach.X*100),(int)(approach.Z*100)))*.01f;
        door.X=.3f;
        return Vector3.Lerp(approach,door,leap)+Vector3.UnitY*(4*leap*(1-leap)*1.48f);
    }

    public (Vector3 Eye, Vector3 Focus) Camera(WorldFrame frame, float tick)
    {
        Vector3 eye, focus;
        if (frame.Voyage.Phase==VoyagePhase.Boarding)
        {
            var time=Math.Max(0,tick-frame.Voyage.Since)/Voyage.BoardingTicks;
            var index=Math.Min((int)time,frame.Players.Length-1);
            var t=Math.Clamp(time-index,0,1);
            focus=Actor(frame,index,tick)+Vector3.UnitY*1.1f;
            var heading=Vector3.Subtract(focus,new Vector3(1,focus.Y,-5));
            if (heading.LengthSquared()<.1f) heading=Vector3.UnitZ;
            heading=Vector3.Normalize(heading);
            var side=new Vector3(heading.Z,0,-heading.X);
            eye=focus+heading*(3.4f-5.8f*t)+side*(3.1f+2.2f*t)+Vector3.UnitY*(1.15f+t*1.65f);
        }
        else
        {
            var shot=Shot(frame);
            var t=Math.Clamp((tick-frame.Voyage.Since-shot*Voyage.ShotTicks)/Voyage.ShotTicks,0,1);
            focus=new(0,1.35f,Distance(frame,tick)+1.4f);
            eye=focus+(shot switch {
                0 => new Vector3(4+5*t,1+3*t,7-10*t),
                1 => new Vector3(-16+4*t,9+4*t,-11+20*t),
                2 => new Vector3(12+7*t,3+6*t,12-18*t),
                _ => new Vector3(-9-4*t,4+4*t,11-4*t)
            });
        }
        eye.Y=Math.Max(eye.Y,(float)map.GroundHeight(new((int)(eye.X*100),(int)(eye.Z*100)))*.01f+1.1f);
        return (eye,focus);
    }
}
