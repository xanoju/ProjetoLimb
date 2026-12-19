namespace Threadbound.Presentation;

// Pure presentation geometry. This module cannot mutate or resolve combat state.
public readonly record struct ContactPoint(float X,float Y,float Radius=0);
public readonly record struct ContactShift(float PlayerX,float PlayerY,float EnemyX,float EnemyY);
public static class VisualContactAlignment {
    public static ContactPoint Local(ContactPoint pixel,VisualBounds used,float pivotX,float pivotY,float pixelsToWorld,bool mirrored,float scaleX=1,float scaleY=1){
        float width=used.Right-used.Left,height=used.Bottom-used.Top;
        float x=(mirrored?used.Right-pixel.X:pixel.X-used.Left)-pivotX*width;
        float y=pixel.Y-used.Top-pivotY*height;
        return new(x*pixelsToWorld*scaleX,y*pixelsToWorld*scaleY,pixel.Radius*pixelsToWorld*Math.Max(Math.Abs(scaleX),Math.Abs(scaleY)));
    }
    public static ContactShift Solve(ContactPoint player,ContactPoint enemy,bool shared,bool playerAttacks=true){
        float dx=enemy.X-player.X,dy=enemy.Y-player.Y,distance=MathF.Sqrt(dx*dx+dy*dy),r=player.Radius+enemy.Radius;
        float amount=distance<=r||distance==0?0:(distance-r)/distance;dx*=amount;dy*=amount;
        return shared?new(dx/2,dy/2,-dx/2,-dy/2):playerAttacks?new(dx,dy,0,0):new(0,0,-dx,-dy);
    }
}
