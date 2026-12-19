using Godot;
using Threadbound.Presentation;

public partial class DuelView {
    private IEnumerable<(ChoreographyBlock Block,double Time)> AuthoringLayers(string track){
        var visited=new HashSet<string>();
        foreach(string actor in new[]{"player","enemy"}){var sample=ActiveAuthoring(actor);if(sample.Recipe is not{} recipe||!visited.Add(recipe.Id))continue;
            foreach(var b in recipe.Blocks.Where(b=>b.Enabled&&b.Track==track&&sample.Time>=b.Start&&sample.Time<=b.End))yield return(b,sample.Time);
        }
    }
    private float V6HudOpacity()=>Math.Clamp((float)(AuthoringLayers("hud").LastOrDefault().Block?.Intensity??1),0,1);
    private CombatCinemaFraming ApplyV6Camera(CombatCinemaFraming frame){
        var sample=AuthoringLayers("camera").LastOrDefault();if(sample.Block is not{} b)return frame;
        float t=(float)Math.Clamp((sample.Time-b.Start)/(b.End-b.Start),0,1);float envelope=Math.Min(1,Math.Min(t,1-t)*10);envelope=envelope*envelope*(3-2*envelope);
        var p=arenaPlacement.Player.Bounds;var e=arenaPlacement.Enemy.Bounds;float left=Math.Min(p.Left,e.Left),right=Math.Max(p.Right,e.Right),top=Math.Min(p.Top,e.Top),bottom=Math.Max(p.Bottom,e.Bottom);
        float zoom=Math.Min(frame.Zoom*(1+((float)b.Scale-1)*envelope),Math.Min((1440-2*cinema.Profile.MarginX)/Math.Max(1,right-left),(ArenaLogicalHeight-2*cinema.Profile.MarginY)/Math.Max(1,bottom-top)));zoom=Math.Max(.05f,zoom);
        float hx=(720-cinema.Profile.MarginX)/zoom,hy=(ArenaLogicalHeight/2-cinema.Profile.MarginY)/zoom;
        float x=frame.X+(float)b.OffsetX*envelope,y=frame.Y+(float)b.OffsetY*envelope;
        if(right-hx<=left+hx)x=Math.Clamp(x,right-hx,left+hx);if(bottom-hy<=top+hy)y=Math.Clamp(y,bottom-hy,top+hy);
        return new(x,y,zoom);
    }
    private void DrawV6Effects(){
        foreach(var sample in AuthoringLayers("fx")){
            var b=sample.Block;float alpha=(float)(b.Intensity*Math.Sin(Math.Clamp((sample.Time-b.Start)/(b.End-b.Start),0,1)*Math.PI));
            if(b.Effect=="Flash"){base.DrawSetTransform(Vector2.Zero);DrawRect(arenaRect,new Color(.65f,.85f,1,alpha*.15f));}
            else{ArenaTransform(Vector2.Zero);var point=new Vector2(cinema.Profile.MeetingX+(float)b.OffsetX,cinema.Profile.MeetingY-125+(float)b.OffsetY);
                if(b.Effect=="Trail")DrawLine(point-new Vector2(70,45),point+new Vector2(70,-45),new Color(.8f,.7f,.4f,alpha*.6f),4);
                else for(int i=0;i<8;i++){var direction=Vector2.FromAngle(i*Mathf.Tau/8);DrawLine(point+direction*12,point+direction*(45+(float)b.Scale*15),new Color(1,.8f,.4f,alpha*.7f),2);}
            }
        }
        LocalTransform(Vector2.Zero,0,Vector2.One);
    }
}
