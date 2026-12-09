using System.Numerics;
using Dawntoll.Core;

namespace Dawntoll.Web.Rendering;

public sealed partial class ValleyRenderer
{
    private void Item(ItemKind kind, Vector3 at, float yaw, float roll, float size, Vector3 travel = default)
    {
        var steel = new Vector3(.65f,.73f,.75f);
        var grip = new Vector3(.20f,.17f,.17f);
        void Piece(float x,float y,float z,float w,float h,float d,Vector3 color,float tilt=0)
        {
            var a = x*MathF.Cos(roll)-y*MathF.Sin(roll);
            var b = x*MathF.Sin(roll)+y*MathF.Cos(roll);
            var center = new Vector3(a*MathF.Cos(yaw)+z*MathF.Sin(yaw),b,z*MathF.Cos(yaw)-a*MathF.Sin(yaw));
            Box(at+center*size,new Vector3(w,h,d)*size,color,yaw,travel:travel,roll:roll+tilt);
        }
        switch (kind)
        {
            case ItemKind.Wrench:
                Piece(0,.15f,0,.028f,.23f,.017f,steel);
                Piece(0,.045f,0,.034f,.115f,.023f,grip);
                Piece(0,.395f,0,.075f,.032f,.028f,steel);
                Piece(-.069f,.445f,0,.024f,.063f,.028f,steel,-.14f);
                Piece(.057f,.445f,0,.024f,.049f,.028f,steel,.26f);
                break;
            case ItemKind.WireBat:
                var oak = new Vector3(.62f,.35f,.17f);
                Piece(0,.10f,0,.031f,.17f,.03f,grip);
                Piece(0,-.07f,0,.047f,.018f,.045f,oak);
                Piece(0,.31f,0,.046f,.08f,.041f,oak);
                Piece(0,.54f,0,.064f,.17f,.058f,oak);
                for (var i=0;i<5;i++)
                {
                    var y=.41f+i*.059f;
                    Piece(0,y,-.061f,.071f,.009f,.009f,steel,.23f);
                    Piece(0,y+.016f,.061f,.07f,.009f,.009f,steel,-.23f);
                    Piece(-.066f,y,0,.009f,.009f,.066f,steel);
                    Piece(.066f,y+.014f,0,.009f,.009f,.066f,steel);
                    Piece(i%2==0?.072f:-.072f,y+.022f,-.044f,.009f,.032f,.009f,steel,i%2==0?-.63f:.63f);
                }
                break;
            case ItemKind.Part:
                var brass = new Vector3(.83f,.52f,.22f);
                Piece(0,.09f,0,.15f,.12f,.09f,brass);
                Piece(0,.09f,-.095f,.077f,.071f,.011f,Iron);
                for (var i=-1;i<=1;i++)
                    Piece(i*.092f,.22f,0,.023f,.033f,.085f,steel);
                break;
        }
    }

    private byte[] HeldModel(ItemKind? kind)
    {
        _instances.Clear();
        if (kind != null)
        {
            Item(kind.Value,Vector3.Zero,-.25f,-.24f,1);
            Box(new(-.015f,-.065f,.025f),new(.048f,.065f,.046f),new(.74f,.50f,.35f),roll:-.25f);
            Box(new(.017f,-.19f,.048f),new(.062f,.105f,.068f),new(.25f,.31f,.29f),roll:.19f);
        }
        return InstanceBytes();
    }
}
