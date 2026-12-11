using System.Numerics;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.World;
using Microsoft.JSInterop;

namespace Dawntoll.Web.Rendering.Audio;

internal sealed class ValleySound(ValleyMap map,int localId)
{
    private readonly WalkerFootsteps _walkers = new();
    private WorldFrame? _previous;
    public Vector3 Listener { private get; set; }
    public bool Riding { private get; set; }
    private readonly List<string> _sounds=[];
    private readonly List<float> _positions=[];

    private void Cue(string sound,GroundPoint p,float gain=1,float height=.12f)
    {
        var at=new Vector3(p.X*.01f,(float)map.WalkingHeight(p)*.01f+height,p.Z*.01f);
        _sounds.Add(sound);
        _positions.AddRange([at.X,at.Y,at.Z,gain]);
    }

    private string Surface(GroundPoint p)
    {
        foreach(var site in map.Shelters)
        {
            if(site.Bounds.Contains(p)) return "board";
            if(site.IsRailcar && p.X>=site.Bounds.Right && p.X<site.Bounds.Right+95 && Math.Abs(p.Z-site.Center.Z)<=75) return "board";
        }
        if(map.River.BankDistance(p)<0) return "splash";
        var rail=map.Track.SupportHeight(p);
        if(rail>13) return "steel";
        if(rail>10) return "board";
        return double.IsFinite(rail) ? "gravel" : "grass";
    }

    public void Foot(int actor,Vector3 at,bool contact,bool drag)
    {
        if(Riding) return;
        if(actor<0)
            _walkers.Observe(actor,at,Vector3.Distance(at,Listener),contact,drag);
        else if(actor==localId && contact)
            PlayFoot(at,false,.31f);
    }

    private void PlayFoot(Vector3 at,bool drag,float gain)
    {
        var p=new GroundPoint((int)(at.X*100),(int)(at.Z*100));
        Cue(drag ? "scuff" : Surface(p),p,gain);
    }

    private void PlayWalkerFoot(WalkerFootsteps.Step step)
    {
        var fade=Math.Clamp((WalkerFootsteps.Radius-step.Distance)/(WalkerFootsteps.Radius-2),0,1);
        PlayFoot(step.Position,step.Drag,.34f*fade*fade*(3-2*fade));
    }

    private void Swing(PlayerState player,WorldFrame frame)
    {
        var bat=WorldInventory.Held(frame.Supplies,player.Id)?.Kind is ItemKind.Bat or ItemKind.WireBat;
        Cue(bat ? "batSwing" : "swing",player.Position,1,1);
    }

    private void SwingContact(PlayerState player,WorldFrame frame,int itemId,int tick)
    {
        var weapon=WorldInventory.Held(frame.Supplies,player.Id);
        if(weapon?.Id!=itemId || player.Health==0) return;
        const int reach=RailwayGame.PlayerReach;
        if(frame.Walkers.Any(w=>w.HitTick==tick && player.Position.DistanceSquared(w.Position)<(reach+60)*(reach+60))) return;
        var yaw=player.Heading*Math.PI/180;
        var dx=Math.Sin(yaw);
        var dz=Math.Cos(yaw);
        for(var distance=12;distance<=reach;distance+=12)
        {
            var point=player.Position.Offset(dx*distance,dz*distance);
            if(map.CanStand(point,4)) continue;
            var railcar=Array.Exists(map.Shelters,s=>s.IsRailcar && s.Bounds.Contains(point,4));
            Cue(railcar ? "metalHit" : "woodHit",point,.83f,1);
            return;
        }
    }

    private GroundPoint WaterNear(GroundPoint p)
    {
        if(map.River.BankDistance(p)<=0) return p;
        var best=new GroundPoint((int)map.River.Center(p.Z),p.Z);
        var distance=p.DistanceSquared(best);
        for(var z=Math.Max(-ValleyMap.Limit,p.Z-2000);z<=Math.Min(ValleyMap.Limit,p.Z+2000);z+=100)
        {
            var center=map.River.Center(z);
            var width=map.River.Width(z);
            var sample=new GroundPoint((int)Math.Clamp((double)p.X,center-width,center+width),z);
            var d=p.DistanceSquared(sample);
            if(d<distance) { best=sample; distance=d; }
        }
        return best;
    }

    public void Update(IJSInProcessObjectReference device,WorldFrame frame,double now)
    {
        foreach(var step in _walkers.FinishFrame(now)) PlayWalkerFoot(step);
        var old=_previous;
        if(old?.Tick!=frame.Tick)
        {
            var p=new GroundPoint((int)(Listener.X*100),(int)(Listener.Z*100));
            var water=WaterNear(p);
            var sheltered=map.Shelters.Any(s=>s.HasRoof(p));
            var drone = frame.Life!.Drone;
            double travel = 0, climb = 0;
            if (drone.Pilot != 0 && old?.Life?.Drone is { } prior && prior.Pilot == drone.Pilot &&
                frame.Tick - old.Tick is > 0 and <= 6)
            {
                var span = (frame.Tick - old.Tick) * ValleyLife.DroneStride;
                travel = Math.Min(1, Math.Sqrt(drone.Position.DistanceSquared(prior.Position)) / span);
                climb = Math.Clamp((double)(drone.Elevation - prior.Elevation) / span, -1, 1);
            }
            device.InvokeVoid("ambience",water.X*.01f,water.Z*.01f,sheltered,frame.Departed,frame.Tick,frame.Seed,
                drone.Position.X*.01f,drone.Elevation*.01f,drone.Position.Z*.01f,drone.Pilot != 0,drone.Pilot == localId,
                travel,climb);
            if(old!=null && frame.Seed==old.Seed && frame.Repaired>old.Repaired)
                Cue("signalHorn",RailwayGame.Train,1,2.4f);
            if(old!=null && frame.Departed && !old.Departed)
            {
                Cue("steamValve",RailwayGame.Train,.85f,3.2f);
                Cue("signalHorn",RailwayGame.Train,1,2.4f);
            }
            if(old!=null && frame.Tick>old.Tick && frame.Tick-old.Tick<=6)
                Changes(old,frame);
            _previous=frame;
        }
        if(_sounds.Count==0) return;
        device.InvokeVoid("playSounds",_sounds.ToArray(),_positions.ToArray(),frame.Tick);
        _sounds.Clear();
        _positions.Clear();
    }

    private void Changes(WorldFrame old,WorldFrame frame)
    {
        if (frame.Voyage.Cinematic && old.Voyage.Cinematic) return;
        foreach(var p in frame.Players)
        {
            var prior=Array.Find(old.Players,a=>a.Id==p.Id);
            if(prior==null) continue;
            if(p.LastSwingTick>old.Tick) Swing(p,frame);
            var contactTick=p.LastSwingTick+RailwayGame.SwingContactTicks;
            if(prior.SwingItem is int itemId && prior.LastSwingTick==p.LastSwingTick &&
                contactTick>old.Tick && contactTick<=frame.Tick)
                SwingContact(p,frame,itemId,contactTick);
            if(p.Health<prior.Health) Cue("hurt",p.Position,1,1.3f);
            if(p.Health==0 && prior.Health>0) Cue("fall",p.Position);
            if(p.Health>0 && prior.Health==0) Cue("breath",p.Position,.9f,1.4f);
            if(p.Id!=localId) continue;
            if(prior.Lift>0 && p.Lift==0 && p.Health>0) Cue(Surface(p.Position),p.Position,.85f);
            if(prior.Lift==0 && p.Lift>0) Cue("scuff",p.Position,.38f);
        }
        foreach(var w in frame.Walkers)
        {
            var windup=w.BarbedWire ? RailwayGame.BarbedWindupTicks : RailwayGame.WalkerWindupTicks;
            if(w.Attack is { } attack && attack.ImpactTick-windup>old.Tick)
                Cue(w.BarbedWire ? "wireWindup" : "walkerWindup",w.Position,.93f,1.38f);
            if(w.HitTick>old.Tick)
            {
                Cue("impact",w.Position,1,1.1f);
                Cue(w.Health==0 ? "fall" : "growl",w.Position,.85f);
            }
            if(w.Health>0 && frame.Tick%83==(w.Id*31+(uint)frame.Seed%83)%83 &&
                Vector2.DistanceSquared(new(w.Position.X*.01f,w.Position.Z*.01f),new(Listener.X,Listener.Z))<6*6)
                Cue("breath",w.Position,.3f,1.45f);
        }
        foreach(var item in frame.Supplies)
        {
            var prior=(uint)item.Id<(uint)old.Supplies.Length && old.Supplies[item.Id].Id==item.Id
                ? old.Supplies[item.Id] : Array.Find(old.Supplies,s=>s.Id==item.Id);
            if(prior==null || prior==item) continue;
            if(item.Carrier!=0 && prior.Carrier!=item.Carrier) Cue("take",prior.Position,.75f);
            if(item.Flight!=null && prior.Flight==null) Cue("toss",item.Position,.8f,1);
            if(item.NoiseTick>old.Tick) Cue("scrapClatter",item.Position,1.15f);
            else if(item.Flight==null && prior.Flight!=null && item.Available && item.Kind!=ItemKind.Scrap)
                Cue(map.River.BankDistance(item.Position)<0 ? "splash" : item.Kind switch {
                    ItemKind.WallSection or ItemKind.Bat or ItemKind.WireBat => "woodHit",ItemKind.Candle => "clink",_ => "metalHit" },item.Position);
            if(item.Stowed && !prior.Stowed) Cue("clink",item.Position);
            if(item.FittedAt>old.Tick) Cue("woodHit",map.Repairs[item.Id-WorldInventory.RackItemCount].Socket);
            if(item.Dirt<prior.Dirt && item.Carrier!=0 && Array.Find(frame.Players,p=>p.Id==item.Carrier) is {} owner)
                Cue("wash",owner.Position);
        }
        if(frame.Repaired>old.Repaired) Cue("repair",RailwayGame.Train,1,1);
    }
}
