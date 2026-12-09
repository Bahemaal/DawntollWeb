using System.Numerics;
using System.Runtime.InteropServices;
using Dawntoll.Core;

namespace Dawntoll.Web.Rendering;

public sealed partial class ValleyRenderer
{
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
        var floor = site.FloorHeight * .01f;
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
        Floor(site,center,width,depth);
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
            var top = floor*(step+1)/4;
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

    private void Floor(Shelter site, Vector3 center, float width, float depth)
    {
        var timber = site.Kind == ShelterKind.Depot ? new Vector3(.43f,.35f,.26f) : new(.56f,.44f,.31f);
        Box(center-Vector3.UnitY*.12f,new(width,.08f,depth),Timber*.65f);
        var rows = (int)MathF.Ceiling(depth*2/.26f);
        var pitch = depth*2/rows;
        var random = new Random(site.Center.X ^ (site.Center.Z << 8));
        for (var row = 0; row < rows; row++)
        {
            var z = (row+.5f)*pitch-depth;
            var left = -width;
            while (left < width)
            {
                var end = left + 1.85f + random.NextSingle()*1.25f;
                if (end > width-.6f) end = width;
                var color = timber * (.91f+.16f*random.NextSingle());
                Box(center+new Vector3((left+end)*.5f,-.02f,z), new((end-left)*.5f-.003f,.02f,pitch*.5f-.003f),color);
                left = end;
            }
        }
    }

    private byte[] InstanceBytes() => MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(_instances)).ToArray();
}
