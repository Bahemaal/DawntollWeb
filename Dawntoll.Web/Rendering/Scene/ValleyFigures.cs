using Dawntoll.Core.Simulation.Defense;
using Dawntoll.Web.Rendering.Scene.Animation;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.World;
using Dawntoll.Core.World.Actors;
using Dawntoll.Web.Rendering.Graphics;
using System.Numerics;
using Microsoft.JSInterop;

namespace Dawntoll.Web.Rendering.Scene;

public sealed partial class ValleyRenderer
{
    private sealed class Stride(Vector3 root,float phase)
    {
        public Vector3 Previous = root;
        public float Phase = phase;
        public float Weight;
        public Vector3 Direction = Vector3.UnitZ;
        public float Windup;
        public float Strike;
    }

    private readonly Dictionary<int,Stride> _strides = [];
    private readonly Dictionary<int,(FallenBody Body,bool BarbedWire,Instance[] Mesh)> _sleeping = [];
    private double _poseTime;
    private int _costumeSeed;
    private static readonly Vector3[] Jackets = [new(.29f,.34f,.23f),new(.39f,.24f,.20f),new(.24f,.31f,.37f),new(.49f,.42f,.26f),new(.25f,.28f,.29f)];

    private readonly List<Instance> _distantFigures = [];
    private byte[] _nearPose = [], _farPose = [], _localPose = [];

    private void Animate(IJSInProcessObjectReference gpu,RenderInterval interval,double now,Vector3 eye)
    {
        var dt=(float)Math.Clamp((now-_poseTime)*.001,0,.12);
        _poseTime=now;
        _costumeSeed=interval.End.Seed;
        _instances.Clear();
        _distantFigures.Clear();
        bool Distant(Vector3 point) => Vector3.DistanceSquared(eye,point)>24*24;
        _film.AdvanceBoarding(interval.End,interval.Tick);
        foreach(var body in interval.End.Bodies ?? [])
        {
            if(body.Actor<0 && body.Born>interval.Tick) continue;
            var barbedWire=body.Actor<0 && (body.Wire ?? (Array.Find(interval.End.Walkers,w=>w.Id==~body.Actor)?.BarbedWire==true));
            if(body.Velocity==null && _sleeping.TryGetValue(body.Id,out var saved) &&
                ReferenceEquals(saved.Body,body) && saved.BarbedWire==barbedWire)
            {
                (Distant(body.Point(Joint.Chest)) ? _distantFigures : _instances).AddRange(saved.Mesh);
                continue;
            }
            var old=interval.Start.Bodies is {} prior && body.Id<prior.Length ? prior[body.Id] : body;
            var target=Distant(body.Point(Joint.Chest)) ? _distantFigures : _instances;
            var begin=target.Count;
            Figure(body.Actor,Vector3.Zero,Vector3.Zero,0,0,1,0,false,rig:new(old,body,interval.Blend),hit:body.Actor<0 ? HitStrength(interval.Tick,body.Born) : 0,output:target,barbedWire:barbedWire);
            if(body.Velocity==null && interval.Tick-body.Born>=4 && (ReferenceEquals(old,body) || interval.Blend>=1))
                _sleeping[body.Id]=(body,barbedWire,target.GetRange(begin,target.Count-begin).ToArray());
        }
        foreach(var w in interval.End.Walkers)
        {
            var prior=interval.Start.Walkers;
            var old=(uint)w.Id<(uint)prior.Length && prior[w.Id].Id==w.Id ? prior[w.Id] : Array.Find(prior,x=>x.Id==w.Id) ?? w;
            if (w.Health>0 && (old.Health==0 || old.Position.DistanceSquared(w.Position)>300*300)) old=w;
            if((interval.Tick<interval.End.Tick ? old.Health : w.Health)==0) continue;
            var at=WalkerPosition(w);
            if (_film.Fall(w.Id,interval.Tick) is {} fall)
            {
                Figure(~w.Id,Vector3.Zero,Vector3.Zero,0,0,1,0,false,rig:fall,
                    output:Distant(at) ? _distantFigures : _instances,barbedWire:w.BarbedWire);
                continue;
            }
            var impact=interval.Tick>=w.HitTick ? w : old;
            Figure(~w.Id,WalkerPosition(old),at,old.Heading,w.Heading,interval.Blend,dt,false,
                hit:HitStrength(interval.Tick,impact.HitTick),push:new(impact.PushX,0,impact.PushZ),
                output:Distant(at) ? _distantFigures : _instances,barbedWire:w.BarbedWire,
                attack:AttackPose(interval,old,w),roof:w.Roof);
        }
        void Player(PlayerState p)
        {
            if(p.Health==0) return;
            if (interval.End.Voyage.Cinematic)
            {
                if (interval.End.Voyage.Phase != Dawntoll.Core.Simulation.Voyages.VoyagePhase.Boarding) return;
                var index=Array.IndexOf(interval.End.Players,p);
                var at=_film.Actor(interval.End,index,interval.Tick);
                var previous=_film.Actor(interval.End,index,interval.Tick-.1f);
                var bearing=at==previous ? p.Heading : (int)(MathF.Atan2(at.X-previous.X,at.Z-previous.Z)*180/MathF.PI);
                var elapsed=(interval.Tick-interval.End.Voyage.Since)/Dawntoll.Core.Simulation.Voyages.Voyage.BoardingTicks-index;
                var held=WorldInventory.Held(interval.End.Supplies,p.Id);
                Figure(p.Id,previous,at,bearing,bearing,1,dt,elapsed is >=.77f and <1,carrying:held!=null,
                    sprinting:elapsed is >=0 and <.77f,sweep:_film.Sweep(p.Id,interval.Tick),held:held);
                return;
            }
            var old=Array.Find(interval.Start.Players,x=>x.Id==p.Id) ?? p;
            if(old.Health==0) old=p;
            var tool = WorldInventory.Held(interval.End.Supplies,p.Id);
            var job = Work(interval,p.Id);
            var stroke = job == null ? 0 : WorkStroke(job,interval.Tick);
            var output=p.Id!=localId && Distant(PlayerPosition(p)) ? _distantFigures : _instances;
            Figure(p.Id,PlayerPosition(old),PlayerPosition(p),old.Heading,p.Heading,interval.Blend,dt,
                p.Lift>0 && p.Roof==null,tool!=null,output:output,roof:p.Roof,working:job!=null,stroke:stroke);
            if (job==null || tool==null || p.Id==localId) return;
            var yaw = old.Heading*MathF.PI/180+MathF.IEEERemainder((p.Heading-old.Heading)*MathF.PI/180,MathF.Tau)*interval.Blend;
            var hand = Vector3.Lerp(PlayerPosition(old),PlayerPosition(p),interval.Blend)+
                Rotate(WorkHand(stroke)*ActorAppearance.CrewHeight(p.Id),yaw);
            var first=_instances.Count;
            Item(tool.Kind,hand,yaw,.12f,1,variant:tool.Id,pitch:-.42f+.99f*stroke,dirt:tool.Dirt);
            if (output==_distantFigures)
            {
                output.AddRange(_instances.GetRange(first,_instances.Count-first));
                _instances.RemoveRange(first,_instances.Count-first);
            }
        }
        foreach(var p in interval.End.Players) if(p.Id!=localId) Player(p);
        WildlifePose(interval, eye, dt);
        Rotors(interval, dt);
        var distance=Train.DepartureFilm.Distance(interval.End,interval.Tick,FilmShot);
        Train.SteamEngine.Motion(_instances,distance,Train.DepartureFilm.WheelDistance(interval.End,interval.Tick),
            interval.End.Voyage.Cinematic ? interval.Tick*.1f : -1);
        CopyPose(_instances,ref _nearPose);
        _instances.Clear();
        if(Array.Find(interval.End.Players,p=>p.Id==localId) is { } self) Player(self);
        CopyPose(_instances,ref _localPose);
        CopyPose(_distantFigures,ref _farPose);
        gpu.InvokeVoid("poses",_nearPose,_localPose,_farPose);
    }

    private static float HitStrength(float tick, int hit) =>
        hit > 0 ? Math.Clamp(1 - Math.Max(0,tick-hit)/3.2f,0,1) : 0;
    private static Vector3 WorkHand(float stroke) => new(.30f,1.42f-.38f*stroke,.31f+.23f*stroke);

    private static (float Windup,float Strike) AttackPose(RenderInterval interval,Walker old,Walker walker)
    {
        if((walker.Attack ?? old.Attack) is not { } attack) return default;

        var duration=walker.BarbedWire ? RailwayGame.BarbedWindupTicks : RailwayGame.WalkerWindupTicks;
        var canceled=walker.Attack==null && (attack.ImpactTick>interval.End.Tick || walker.HitTick==attack.ImpactTick);
        var tick=canceled ? interval.Start.Tick : interval.Tick;
        var start=attack.ImpactTick-duration;
        const float extension=.85f;
        var charge=SurfaceNoise.Fade(Math.Clamp((tick-start)/(duration-extension),0,1));
        var strike=SurfaceNoise.Fade(Math.Clamp((tick-attack.ImpactTick+extension)/extension,0,1));
        var blend=canceled ? 1-interval.Blend : 1;
        return (charge*(1-strike)*blend,strike*blend);
    }

    private void Figure(int key,Vector3 from,Vector3 to,int before,int after,float blend,float dt,bool airborne,
        bool carrying=false,FallenRig? rig=null,float hit=0,Vector3 push=default,List<Instance>? output=null,bool barbedWire=false,
        (float Windup,float Strike) attack=default,RoofRoute? roof=null,bool working=false,float stroke=0,
        bool sprinting=false,float sweep=0,Supply? held=null)
    {
        var infected=key<0;
        var variant=ActorAppearance.Seed(key,_costumeSeed);
        var style=(int)(variant%5);
        var root=Vector3.Lerp(from,to,blend);
        var yaw=before*MathF.PI/180+MathF.IEEERemainder((after-before)*MathF.PI/180,MathF.Tau)*blend;
        var climbing=roof?.Travel is RoofTravel.Up or RoofTravel.Down;
        if (climbing) yaw=MathF.PI;
        Stride? gait;
        if(rig!=null) gait=new(root,0);
        else if(!_strides.TryGetValue(key,out gait)) _strides[key]=gait=new(root,variant%13*.073f);
        var advance=root-gait.Previous;
        advance.Y=0;
        var distance=advance.Length();
        gait.Previous=root;
        var moving=sprinting || distance>.0001f && distance<2 && !airborne;
        var cycle=infected ? 1.03f+style*.055f : 1.8f;
        if(moving)
        {
            var nextPhase=gait.Phase+(sprinting ? dt*2.7f : distance/cycle);
            var contact=(int)(nextPhase*2)!=(int)(gait.Phase*2);
            _sound?.Foot(key,root,contact,infected && nextPhase%1<.5f);
            gait.Phase=nextPhase%1;
            if(distance>.0001f) gait.Direction=advance/distance;
        }
        gait.Weight=float.Lerp(gait.Weight,moving ? 1f : 0f,1-MathF.Exp(-dt*12));
        var weight=gait.Weight;
        var wave=MathF.Sin(gait.Phase*MathF.Tau);
        var badSide=(variant&8)==0 ? -1 : 1;
        var limp=infected ? Math.Max(0,wave*badSide)*weight : 0;
        var height=ActorAppearance.Height(key,_costumeSeed);
        var hips=new Vector3(wave*weight*.045f,.84f-Math.Abs(wave)*weight*.036f-limp*.068f,0);
        var shoulder=hips+new Vector3(infected ? badSide*.061f : 0,.52f,infected ? .185f : sprinting ? .14f : .012f);
        if(infected && rig==null)
        {
            var relax=1-MathF.Exp(-dt*17);
            gait.Windup=Math.Max(attack.Windup,float.Lerp(gait.Windup,0,relax));
            gait.Strike=Math.Max(attack.Strike,float.Lerp(gait.Strike,0,relax));
            shoulder+=new Vector3(0,.07f*gait.Windup-.10f*gait.Strike,-.17f*gait.Windup+.22f*gait.Strike);
        }
        if (push.LengthSquared()>0) shoulder+=Rotate(Vector3.Normalize(push),-yaw)*(.14f*hit);
        var head=shoulder+new Vector3(infected ? badSide*.035f : 0,infected ? .214f : .24f,infected ? .135f : .018f);
        var coat=Jackets[style] * (infected ? 1 : .84f + ((variant>>8)&31)*.014f);
        var pants=Vector3.Lerp(Iron,infected ? coat : Jackets[(variant>>12)%5],infected ? .24f : .45f);
        var skin=infected ? Vector3.Lerp(new(.42f,.44f,.38f),new(.61f,.54f,.49f),(variant%7)/6f) : Vector3.Lerp(new(.46f,.30f,.22f),new(.84f,.67f,.54f),((variant>>16)&63)/63f);
        var leather=new Vector3(.20f,.17f,.14f);
        var frameWidth=infected ? .177f+style*.018f : .21f + ((variant>>4)&15)*.003f;
        var complexion = infected ? Surface.WalkerSkin : Surface.Skin;
        var features = infected ? Surface.WalkerDetail : Surface.FaceDetail;
        var outerwear = infected ? Surface.WornWorkwear : Surface.Workwear;
        void Bind(Vector3 a,Vector3 b,Joint start,Joint end) => rig?.Bind(a*height,b*height,start,end);
        void Torso() => Bind(hips,shoulder,Joint.Pelvis,Joint.Chest);
        void Skull() => Bind(shoulder,head,Joint.Chest,Joint.Head);
        void Form(Vector3 p,Vector3 size,Vector3 color,Surface material,float pitch=0,float roll=0,float taper=1)
        {
            var angles=rig?.Angles(pitch,roll) ?? new(yaw,pitch,roll);
            Box(rig?.Position(p*height) ?? root+Rotate(p*height,yaw),size*height,color,angles.X,taper,roll:angles.Z,pitch:angles.Y,material:material,coating:hit>0 ? .5f+hit*.48f : 0,output:output);
        }
        void Bone(Vector3 a,Vector3 b,float width,float depth,Vector3 color,Surface material,float taper=1)
        {
            var axis=b-a;
            var length=axis.Length();
            if(length<.001f) return;
            Form((a+b)*.5f,new(width,length*.57f,depth),color,material,
                MathF.Atan2(axis.Z,axis.Y),-MathF.Asin(Math.Clamp(axis.X/length,-1,1)),taper);
        }
        Torso();
        Form(hips,new(.176f,.15f,.127f),pants,Surface.Cloth);
        var jacket=style is 1 or 3 ? coat*.82f : coat;
        Bone(hips-new Vector3(0,.02f,0),shoulder+new Vector3(0,.048f,0),frameWidth,.14f,jacket,outerwear,1.18f);
        Form(hips+new Vector3(.012f,.064f,.028f),new(.183f,.10f,.13f),coat*.86f,outerwear,.17f,-.08f);
        Form(hips+new Vector3(0,.09f,.005f),new(.18f,.035f,.138f),leather,Surface.Leather);
        Skull();
        Bone(shoulder,head,.065f,.069f,skin,complexion);
        Form(head,new(infected ? .116f : .11f + ((variant>>9)&7)*.002f,.152f,.111f),skin,infected ? Surface.WalkerFace : Surface.Face,infected ? .19f : .03f,infected ? badSide*.10f : 0);
        Form(head+new Vector3(.008f,-.096f,.044f),new(.083f,.073f,.072f),skin*.88f,features,.16f,badSide*.08f);
        Form(head+new Vector3(.004f,-.070f,.113f),new(.047f,infected ? .016f : .006f,.009f),skin*.29f,features,roll:badSide*.11f);
        Form(head+new Vector3(0,-.003f,.113f),new(.023f,.046f,.031f),skin*.92f,features);
        var headwear = infected ? style : (int)((variant>>21)%5);
        if(headwear is 0 or 3)
            Form(head+new Vector3(0,.096f,-.01f),new(.122f,.082f,.113f),coat*.66f,Surface.Cloth);
        else if(headwear!=2)
            Form(head+new Vector3(0,.08f,-.037f),new(.113f,.087f,.099f),leather,Surface.Leather);
        Torso();
        if(infected)
        {
            var bib=hips+new Vector3(.006f,.27f,.207f);
            if(style==0 || style==4)
            {
                var tail=hips-new Vector3(0,.15f,.061f);
                Form(tail,new(frameWidth,.194f,.134f),coat*.82f,Surface.Cloth,.19f,badSide*.12f,.85f);
                Form(hips+new Vector3(-.119f,-.095f,.075f),new(.074f,.154f,.056f),coat,outerwear,.14f,.13f);
                Form(hips+new Vector3(.11f,-.041f,.097f),new(.078f,.12f,.05f),coat*.94f,Surface.Cloth,.08f,-.13f);
                if(style==4)
                {
                    Skull();
                    Form(head+new Vector3(0,.04f,-.062f),new(.147f,.177f,.109f),coat*.75f,Surface.Cloth,.30f,badSide*.07f);
                }
                else
                    Form(shoulder+new Vector3(0,.075f,.058f),new(.129f,.06f,.112f),new(.34f,.23f,.18f),Surface.Cloth,.22f);
            }
            else if(style==2)
            {
                Form(bib,new(.124f,.13f,.017f),pants*.77f,Surface.Cloth,.29f);
                for(var side=-1;side<=1;side+=2)
                    Bone(bib+new Vector3(side*.088f,.10f,.012f),shoulder+new Vector3(side*.13f,.015f,.075f),.027f,.017f,pants,Surface.Cloth);
            }
            else
            {
                Bone(bib-new Vector3(0,.18f,.064f),shoulder+new Vector3(-.018f,-.04f,.099f),.017f,.012f,coat*.54f,Surface.Cloth);
                Form(bib+new Vector3(.103f,.071f,-.011f),new(.056f,.049f,.018f),coat*.77f,Surface.Cloth,.28f,.10f);
                if(style==3)
                {
                    var canvas=new Vector3(.54f,.41f,.23f);
                    for(var side=-1;side<=1;side+=2)
                        Bone(hips+new Vector3(side*.119f,.10f,.108f),shoulder+new Vector3(side*.148f,-.05f,.093f),.05f,.032f,canvas,Surface.Cloth);
                }
            }
            Skull();
            Form(head+new Vector3(badSide*.077f,-.035f,.090f),new(.033f,.042f,.012f),skin*new Vector3(.66f,.49f,.50f),features,.1f,.27f);
        }
        if(!infected)
        {
            Torso();
            if ((variant & 1) != 0)
                Bone(hips+new Vector3(.14f,.08f,.13f),shoulder+new Vector3(-.14f,.025f,.12f),.026f,.014f,leather,Surface.Leather);
            else
                Form(shoulder+new Vector3(.10f,-.15f,.14f),new(.064f,.056f,.015f),coat*.73f,outerwear);
            if ((variant & 2) != 0)
                Form(shoulder+new Vector3(0,.045f,.055f),new(.10f,.048f,.09f),Jackets[(variant>>10)%5],Surface.Cloth,.1f);
        }
        if(barbedWire)
        {
            Torso();
            const int segments=28;
            var steel=new Vector3(.66f,.62f,.53f);
            Vector3 WirePoint(int step)
            {
                var angle=.3f+step*MathF.Tau/12;
                var progress=step/(float)segments;
                var center=Vector3.Lerp(hips,shoulder,.30f+progress*.56f);
                return center+new Vector3(MathF.Cos(angle)*(frameWidth+.031f),
                    MathF.Sin(angle*1.5f)*.026f,MathF.Sin(angle)*(.177f+progress*.024f));
            }
            var previous=WirePoint(0);
            for(var i=1;i<=segments;i++)
            {
                var point=WirePoint(i);
                Bone(previous,point,.009f,.009f,steel,Surface.Metal);
                if(i%4==0)
                {
                    var angle=.3f+i*MathF.Tau/12;
                    var tip=new Vector3(MathF.Cos(angle)*.032f,.037f,MathF.Sin(angle)*.032f);
                    Bone(point-tip*.45f,point+tip,.008f,.008f,steel,Surface.Metal,.72f);
                }
                previous=point;
            }
        }
        var travel=Rotate(gait.Direction,-yaw);
        for(var side=-1;side<=1;side+=2)
        {
            var phase=(gait.Phase+(side>0 ? .5f : 0))%1;
            const float contact=.58f;
            var swing=Math.Clamp((phase-contact)/(1-contact),0,1);
            var stride=phase<contact ? contact*.5f-phase : contact*(SurfaceNoise.Fade(swing)-.5f);
            var drag=infected && side==badSide;
            var ankle=new Vector3(side*.108f,.084f,0)+travel*(stride*cycle*weight*(drag ? .72f : 1));
            var worldFoot=root+Rotate(ankle*height,yaw);
            var floor=rig==null && roof==null ? (float)map.WalkingHeight(new((int)(worldFoot.X*100),(int)(worldFoot.Z*100)))*.01f : root.Y;
            ankle.Y+=airborne ? .12f : Math.Clamp((floor-root.Y)/height,-.23f,.23f);
            ankle.Y+=MathF.Sin(swing*MathF.PI)*weight*(drag ? .043f : .16f);
            var rung = climbing ? MathF.Sin(root.Y*MathF.PI/.275f) * side : 0;
            if (climbing) ankle+=new Vector3(0,.12f+.145f*rung,.11f);
            var hip=hips+new Vector3(side*.103f,0,0);
            var axis=Vector3.Normalize(ankle-hip);
            var forward=Vector3.Normalize(Vector3.UnitZ-axis*axis.Z);
            var bend=MathF.Sqrt(Math.Max(.001f,.42f*.42f-Vector3.DistanceSquared(ankle,hip)*.25f));
            var knee=(ankle+hip)*.5f+forward*bend;
            var left=side<0;
            Bind(hip,knee,left ? Joint.LeftHip : Joint.RightHip,left ? Joint.LeftKnee : Joint.RightKnee);
            Bone(hip,knee,.093f,.105f,pants,Surface.Cloth,.85f);
            Bind(knee,ankle,left ? Joint.LeftKnee : Joint.RightKnee,left ? Joint.LeftFoot : Joint.RightFoot);
            Bone(knee,ankle,.067f,.077f,pants*.87f,Surface.Cloth,.75f);
            Form(ankle+new Vector3(0,-.030f,.061f),new(.078f,.054f,.151f),leather,Surface.Leather);
            var lift=wave*side*weight;
            var arm=shoulder+new Vector3(side*frameWidth*.87f,-.044f,0);
            var elbow=arm+new Vector3(side*.047f,infected ? -.17f+lift*.046f : -.25f,infected ? .17f : lift*.13f);
            var wrist=elbow+new Vector3(-side*.033f,infected ? (side==badSide ? -.07f : .075f)+lift*.06f : -.18f,infected ? .238f : .09f+lift*.095f);
            if(sprinting)
            {
                elbow+=Vector3.UnitZ*lift*.10f;
                wrist=elbow+new Vector3(-side*.04f,.04f+lift*.09f,.19f);
            }
            if(infected && rig==null)
            {
                var raisedElbow=arm+new Vector3(side*.225f,.095f,-.13f);
                var raisedHand=arm+new Vector3(side*.20f,.30f,.045f);
                elbow=Vector3.Lerp(elbow,raisedElbow,gait.Windup);
                wrist=Vector3.Lerp(wrist,raisedHand,gait.Windup);
                elbow=Vector3.Lerp(elbow,arm+new Vector3(side*.09f,-.10f,.285f),gait.Strike);
                wrist=Vector3.Lerp(wrist,arm+new Vector3(side*.034f,-.125f,.58f),gait.Strike);
            }
            if(carrying && side>0)
            {
                elbow=arm+new Vector3(.055f,-.265f,.091f);
                wrist=new(.28f,.99f,.38f);
            }
            if (climbing)
            {
                elbow=arm+new Vector3(side*.07f,.025f,.17f);
                wrist=arm+new Vector3(side*.055f,.24f-.16f*rung,.30f);
            }
            if (working && side>0)
            {
                elbow=arm+new Vector3(.095f,.04f-.19f*stroke,.12f+.08f*stroke);
                wrist=WorkHand(stroke);
            }
            if(side>0 && sweep>0)
            {
                elbow=Vector3.Lerp(elbow,arm+new Vector3(.14f,-.08f,.24f),sweep);
                wrist=Vector3.Lerp(wrist,arm+new Vector3(-.25f,.025f,.46f),sweep);
            }
            if(side>0 && held!=null)
                Item(held.Kind,root+Rotate(wrist*height,yaw),yaw-sweep*1.15f,-.2f+sweep,1,variant:held.Id,dirt:held.Dirt);
            Bind(arm,elbow,left ? Joint.LeftShoulder : Joint.RightShoulder,left ? Joint.LeftElbow : Joint.RightElbow);
            Bone(arm,elbow,.083f,.085f,coat,outerwear);
            Bind(elbow,wrist,left ? Joint.LeftElbow : Joint.RightElbow,left ? Joint.LeftHand : Joint.RightHand);
            var bareArm = infected && (side==badSide || style==2);
            Bone(elbow,wrist,.055f,.057f,bareArm ? skin : coat,bareArm ? complexion : outerwear);
            Form(wrist,new(.052f,.040f,.073f),skin,complexion);
            if(infected && (rig!=null || output!=_distantFigures))
                for(var digit=0;digit<3;digit++)
                    Bone(wrist+new Vector3((digit-1)*.025f,0,.035f),wrist+new Vector3((digit-1)*.034f,-.032f,.104f-digit*.008f),.012f,.012f,skin,complexion);
            if(rig==null && output==_distantFigures) continue;
            Skull();
            Form(head+new Vector3(side*.041f,.022f,.101f),new(.022f,.010f,.008f),skin*.52f,features);
            Form(head+new Vector3(side*.041f,.022f,.108f),new(.012f,.0048f,.003f),new(.52f,.49f,.43f),features);
            Form(head+new Vector3(side*.040f,.022f,.111f),new(.004f,.0043f,.002f),Iron,features);
            Form(head+new Vector3(side*.044f,.036f,.105f),new(.027f,.006f,.009f),skin*.69f,features,roll:side*.12f);
            Form(head+new Vector3(side*.11f,.004f,-.002f),new(.023f,.04f,.021f),skin,complexion);
        }
    }
}
