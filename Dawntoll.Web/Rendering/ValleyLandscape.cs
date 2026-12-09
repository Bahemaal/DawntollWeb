using System.Numerics;
using System.Runtime.InteropServices;
using Dawntoll.Core;

namespace Dawntoll.Web.Rendering;

public sealed partial class ValleyRenderer
{
    private byte[] Terrain(Random random)
    {
        var terrain = new List<float>(ValleyMap.Cells * ValleyMap.Cells * 42);
        Vector3 Corner(int x, int z) => new((x * ValleyMap.Cell - ValleyMap.Limit) * .01f,
            map.Corner(x, z) * .01f, (z * ValleyMap.Cell - ValleyMap.Limit) * .01f);
        void Triangle(Vector3 a, Vector3 b, Vector3 c, int x, int z, Vector3? tint = null)
        {
            var normal = Vector3.Normalize(Vector3.Cross(c - a, b - a));
            var height = (a.Y + b.Y + c.Y) / 3;
            var grass = Vector3.Lerp(new(.33f,.43f,.31f), new(.54f,.56f,.36f), .5f + .5f * MathF.Sin(x * .48f + z * .15f));
            var rock = Vector3.Lerp(grass, new(.48f,.49f,.45f), Math.Clamp(height / 16 + (1 - normal.Y) * 1.9f, 0, 1));
            var color = tint ?? Vector3.Lerp(rock, new(.86f,.86f,.78f), Math.Clamp((height - 15) / 6, 0, 1));
            foreach (var vertex in new[] {a,b,c})
                terrain.AddRange([vertex.X,vertex.Y,vertex.Z,1,color.X,color.Y,color.Z]);
        }
        for (var z = 0; z < ValleyMap.Cells; z++)
        for (var x = 0; x < ValleyMap.Cells; x++)
        {
            var a = Corner(x,z);
            var b = Corner(x+1,z);
            var c = Corner(x,z+1);
            var d = Corner(x+1,z+1);
            Triangle(a,b,c,x,z);
            Triangle(b,d,c,x,z);
        }
        const int steps = 48;
        var crests = new Vector3[steps];
        for (var i = 0; i < steps; i++)
        {
            var angle = i * MathF.Tau / steps;
            var radius = random.Next(105,135);
            var saddle = Math.Clamp((MathF.Abs(MathF.Sin(angle))-.05f)*2.8f,0,1);
            crests[i] = new Vector3(radius*MathF.Sin(angle),3+saddle*random.Next(13,38),radius*MathF.Cos(angle));
        }
        for (var layer=0;layer<2;layer++)
        {
            Vector3 Ridge(int i)
            {
                var point = crests[i%steps];
                var before = crests[(i+steps-1)%steps];
                return new(point.X*(1+layer*.4f),point.Y*.7f+before.Y*.3f+layer*5,point.Z*(1+layer*.4f));
            }
            var tint = layer==0 ? new Vector3(.43f,.43f,.51f) : new(.56f,.48f,.54f);
            for (var i=0;i<steps;i++)
            {
                var a=Ridge(i);
                var b=Ridge(i+1);
                var lowA=new Vector3(a.X*.84f,-1,a.Z*.84f);
                var lowB=new Vector3(b.X*.84f,-1,b.Z*.84f);
                Triangle(lowA,a,b,i,0,tint);
                Triangle(lowA,b,lowB,i,0,tint);
            }
        }
        return MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(terrain)).ToArray();
    }

    private byte[] Scenery(Random random)
    {
        _instances.Clear();
        Box(new(0,-.55f,0), new(190,.5f,190), new(.35f,.4f,.35f));
        Box(new(0,.01f,0),new(1.42f,.035f,64),new(.40f,.38f,.34f));
        for (var z = -64; z <= 64; z++) Box(new(0,.075f,z),new(1.14f,.055f,.14f),Timber);
        foreach (var x in new[] {-.73f,.73f}) Box(new(x,.16f,0),new(.055f,.05f,64),Iron);
        foreach (var site in map.Shelters.Where(s => !s.IsRailcar)) Structure(site);
        for (var i = 0; i < 34; i++)
        {
            var grove = new GroundPoint(random.Next(-6150,6151),random.Next(-6150,6151));
            for (var j = 0; j < 5; j++)
            {
                var point = grove.Offset(random.Next(-440,441),random.Next(-440,441));
                var basePoint = Position(point);
                if ((Math.Abs(point.X) < 800 && point.Z is > -1600 and < 1500) || Math.Abs(point.X) < 460 || !map.OpenGround(point,125) || basePoint.Y > 16) continue;
                var h = 2.4f + (float)random.NextDouble()*3.5f;
                var angle = (float)random.NextDouble()*MathF.PI;
                Box(basePoint+Vector3.UnitY*h*.22f,new(.09f,h*.23f,.09f),Timber);
                Box(basePoint+Vector3.UnitY*h*.49f,new(h*.23f,h*.32f,h*.23f),new(.18f,.31f,.24f),angle,.05f);
                Box(basePoint+Vector3.UnitY*h*.73f,new(h*.16f,h*.28f,h*.16f),new(.23f,.36f,.26f),angle,.02f);
            }
        }
        return InstanceBytes();
    }

    private byte[] RollingStock()
    {
        _instances.Clear();
        foreach (var car in map.Shelters.Where(s => s.IsRailcar)) Structure(car);
        return InstanceBytes();
    }

    private void Structure(Shelter site)
    {
        var floor = site.IsRailcar ? .42f : 0f;
        var height = site.WallHeight * .01f;
        var body = site.Kind switch
        {
            ShelterKind.Engine => new Vector3(.20f,.30f,.29f), ShelterKind.Coach => new(.45f,.29f,.19f),
            ShelterKind.Depot => new(.51f,.39f,.30f), ShelterKind.SignalBox => new(.64f,.60f,.44f), _ => new(.56f,.36f,.23f)
        };
        var trim = new Vector3(.72f,.60f,.42f);
        var b = site.Bounds;
        var width = (b.Right-b.Left)*.005f;
        var depth = (b.Front-b.Back)*.005f;
        var center = new Vector3(site.Center.X*.01f, floor, site.Center.Z*.01f);
        Box(center-new Vector3(0,.08f,0),new(width,.08f,depth),site.IsRailcar ? Timber : new(.43f,.41f,.34f));
        foreach (var wall in site.Walls)
        {
            var middle = new Vector3((wall.Right+wall.Left)*.005f, floor, (wall.Front+wall.Back)*.005f);
            var half = new Vector3((wall.Right-wall.Left)*.005f,0,(wall.Front-wall.Back)*.005f);
            var horizontal = half.X > half.Z;
            var axis = horizontal ? Vector3.UnitX : Vector3.UnitZ;
            var length = Math.Max(half.X,half.Z);
            var bays = Math.Max(1,(int)MathF.Round(length/1.05f));
            Box(middle+Vector3.UnitY*.50f,half+Vector3.UnitY*.50f,body);
            Box(middle+Vector3.UnitY*((height+1.93f)*.5f),half+Vector3.UnitY*((height-1.93f)*.5f),body);
            if (site.IsRailcar)
            {
                var stripe = half + new Vector3(.012f,.04f,.012f);
                Box(middle+Vector3.UnitY*.91f,stripe,trim);
            }
            for (var i=0;i<=bays;i++)
            {
                var post = horizontal ? new Vector3(.075f,.47f,half.Z) : new Vector3(half.X,.47f,.075f);
                Box(middle+axis*(length*(2f*i/bays-1))+Vector3.UnitY*1.46f,post,trim);
            }
        }
        var door = new Vector3(site.Door.X*.01f,floor+(height+2.18f)*.5f,site.Door.Z*.01f);
        var lintel = site.IsRailcar ? new Vector3(.065f,(height-2.18f)*.5f,.77f) : new(.77f,(height-2.18f)*.5f,.065f);
        Box(door,lintel,body);
        var rise = site.Kind switch { ShelterKind.Cottage => .95f, ShelterKind.Depot => .45f, _ => .21f };
        Box(center+Vector3.UnitY*(height+rise*.5f),new(width+.2f,rise*.5f,depth+.2f),Iron,taper:.63f);
        if (site.Kind == ShelterKind.Cottage)
            Box(center+new Vector3(width*.54f,height+.85f,depth*.34f),new(.24f,.72f,.27f),Timber);
        if (site.Kind == ShelterKind.SignalBox)
        {
            Box(center+Vector3.UnitY*(height+1.6f),new(.065f,1.6f,.065f),Iron);
            Box(center+Vector3.UnitY*(height+2.75f),new(.85f,.045f,.055f),Iron);
        }
        if (site == map.FreightCar)
        {
            var shelf = center + new Vector3(-.77f,.78f,0);
            Box(shelf,new(.44f,.055f,1.77f),Timber);
            Box(shelf+new Vector3(.43f,0,0),new(.025f,.055f,1.77f),new(.86f,.57f,.23f));
            foreach (var end in new[] {-1.65f,1.65f})
                Box(shelf+new Vector3(0,-.39f,end),new(.35f,.39f,.045f),Iron);
        }
        if (!site.IsRailcar) return;
        for (var step=0;step<4;step++)
        {
            var top = .42f*(step+1)/4;
            Box(center+new Vector3(width+.95f-(step+.5f)*.2375f,top*.5f-floor,0),new(.119f,top*.5f,.75f),Timber);
        }
        foreach (var end in new[] {-depth*.65f,depth*.65f})
            Box(center+new Vector3(0,-.19f,end),new(width*.86f,.17f,.27f),Iron);
        if (site.Kind == ShelterKind.Engine)
        {
            Box(center+new Vector3(0,height+.63f,.86f),new(.23f,.48f,.23f),Iron);
            var front = center+Vector3.UnitZ*depth;
            Box(front+new Vector3(0,-.02f,.13f),new(width*.94f,.105f,.17f),new(.53f,.25f,.16f));
            foreach (var side in new[] {-1,1})
            {
                Box(front+new Vector3(side*.92f,.72f,.08f),new(.16f,.16f,.105f),Iron);
                Box(front+new Vector3(side*.92f,.72f,.2f),new(.11f,.11f,.035f),new(1,.83f,.48f));
            }
        }
    }

    private byte[] InstanceBytes() => MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(_instances)).ToArray();
}
