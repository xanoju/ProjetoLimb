using Godot;

/// <summary>Resolution-independent panel ornaments and skill emblems. No baked UI text.</summary>
public partial class StudioDecor : Control {
    public bool Emblem { get; set; }
    public bool Shield { get; set; }
    public bool Selected { get; set; }
    public override void _Ready() { MouseFilter = MouseFilterEnum.Ignore; Resized += QueueRedraw; }
    public override void _Draw() {
        var gold = Selected ? IAPunkTheme.Amber : IAPunkTheme.Steel;
        if (Emblem) {
            Vector2 c = Size / 2; float r = Math.Min(Size.X, Size.Y) / 2 - 3;
            DrawCircle(c, r, new Color(Shield ? "162127" : "260e14"));
            DrawArc(c,r,0,Mathf.Tau,64,new Color("c3b99d"),2,true);
            DrawArc(c,r-5,0,Mathf.Tau,64,new Color("544a3c"),1,true);
            if (Shield) {
                Vector2[] pts = [c+new Vector2(-r*.43f,-r*.42f),c+new Vector2(0,-r*.6f),c+new Vector2(r*.43f,-r*.42f),c+new Vector2(r*.3f,r*.2f),c+new Vector2(0,r*.58f),c+new Vector2(-r*.3f,r*.2f)];
                DrawColoredPolygon(pts,new Color("647a88"));
                DrawPolyline([..pts,pts[0]],new Color("d5ded6"),2,true);
                DrawLine(c+new Vector2(0,-r*.5f),c+new Vector2(0,r*.4f),new Color("c9d3cb"),2,true);
            } else {
                for(int i=0;i<3;i++) {
                    float offset=(i-1)*r*.24f;
                    Vector2 a=c+new Vector2(-r*.5f+offset,r*.52f),b=c+new Vector2(r*.46f+offset,-r*.55f);
                    DrawLine(a,b,new Color("780d25"),8,true);
                    DrawLine(a,b,new Color("eb3145"),3,true);
                    DrawLine(a.Lerp(b,.2f),b,new Color("ffd0b9"),1,true);
                }
            }
            return;
        }
        if (Size.X < 32 || Size.Y < 24) return;
        foreach (var corner in new[] { Vector2.Zero, new Vector2(Size.X, 0), new Vector2(0, Size.Y), Size })
        {
            Vector2 d = new(corner.X == 0 ? 1 : -1, corner.Y == 0 ? 1 : -1);
            Vector2 P(float x, float y) => corner + new Vector2(x * d.X, y * d.Y);
            DrawPolyline([P(3, 18), P(6, 10), P(10, 6), P(18, 3)], gold, 1.5f, true);
        }
    }
}
