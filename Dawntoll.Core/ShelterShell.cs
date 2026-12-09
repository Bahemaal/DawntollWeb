namespace Dawntoll.Core;

public readonly record struct WallBay(Footprint Bounds,int Sill,int Crown,float Wear);
public readonly record struct RoofBay(Footprint Bounds,float Sag);

public sealed class ShelterShell
{
    public WallBay[] Panels { get; }
    public Footprint[] Walls { get; }
    public RoofBay[] Roof { get; }

    public ShelterShell(int seed,Footprint bounds,IEnumerable<Footprint> sides)
    {
        var random = new Random(seed);
        var scarX = random.Next(bounds.Left,bounds.Right);
        var scarZ = random.Next(bounds.Back,bounds.Front);
        var radius = random.Next(200,510);
        float Wear(int x,int z)
        {
            var distance = Math.Sqrt((x-scarX)*(x-scarX)+(z-scarZ)*(z-scarZ));
            return (float)Math.Clamp(1-distance/radius+random.NextDouble()*.35,0,1);
        }
        var panels = new List<WallBay>();
        foreach (var side in sides)
        {
            var across = side.Right-side.Left > side.Front-side.Back;
            var begin = across ? side.Left : side.Back;
            var end = across ? side.Right : side.Front;
            var divisions = Math.Max(1,(end-begin)/84);
            for (var i=0;i<divisions;i++)
            {
                var a = begin+(end-begin)*i/divisions;
                var b = begin+(end-begin)*(i+1)/divisions;
                var panel = across ? side with { Left=a, Right=b } : side with { Back=a, Front=b };
                var wear = Wear((panel.Left+panel.Right)/2,(panel.Front+panel.Back)/2);
                var sill = wear>.83f ? 0 : (int)(100-70*wear*wear);
                var crown = wear>.77f ? 0 : (int)(100-88*wear*wear);
                panels.Add(new(panel,sill,crown,wear));
            }
        }
        Panels = panels.ToArray();
        Walls = Panels.Where(p=>p.Sill>0).Select(p=>p.Bounds).ToArray();
        var roof = new List<RoofBay>();
        var rows = Math.Max(2,(bounds.Front-bounds.Back)/79);
        var middle = (bounds.Left+bounds.Right)/2;
        for (var i=0;i<rows;i++)
        for (var half=0;half<2;half++)
        {
            var back=bounds.Back+i*(bounds.Front-bounds.Back)/rows;
            var front=bounds.Back+(i+1)*(bounds.Front-bounds.Back)/rows;
            var left=half==0 ? bounds.Left-18 : middle;
            var right=half==0 ? middle : bounds.Right+18;
            var wear=Wear((left+right)/2,(back+front)/2);
            if (wear>.89f) continue;
            var loss=(int)(Math.Max(0,wear-.43f)*(right-left));
            if (half==0) left+=loss; else right-=loss;
            roof.Add(new(new(left,back,right,front),wear*wear*.34f));
        }
        Roof=roof.ToArray();
    }
}
