using Godot;
using Threadbound.Presentation;

public partial class CinematicScreenEffects:Control {
    public bool SuppressFrame;public CombatCinematicDirector Director=new();private string framePath="";private Texture2D? frame;private bool hadVisual;
    public override void _Ready(){MouseFilter=MouseFilterEnum.Ignore;}
    public override void _Process(double delta){
        bool active=IsVisibleInTree()&&Director.Profile.Enabled&&(Director.EffectAlpha>.001f||Director.ImpactAge<.12f||(Director.Profile.Transition&&Director.Phase=="Return"&&Director.Blend>.001f));
        if(active||hadVisual){hadVisual=active;QueueRedraw();}
    }
    public override void _Draw(){var p=Director.Profile;if(!p.Enabled)return;float a=Director.EffectAlpha;
        if(framePath!=p.FramePng){framePath=p.FramePng;frame=null;string path=ProjectSettings.GlobalizePath(framePath);if(File.Exists(path)){using var im=Image.LoadFromFile(path);frame=ImageTexture.CreateFromImage(im);}}
        float opacity=a*p.FrameOpacity;var shift=new Vector2(p.FrameX/1440*Size.X,p.FrameY/468*Size.Y);
        if(!SuppressFrame&&p.Frame&&opacity>.001){
            if(frame is not null){var size=Size*p.FrameScale*(.96f+.04f*a);DrawTextureRect(frame,new Rect2((Size-size)/2+shift,size),false,new Color(1,1,1,opacity));}
            else{
                float thick=Math.Min(Size.Y/5,18*p.FrameScale);var ink=new Color(.015f,.012f,.02f,opacity);DrawRect(new Rect2(shift,new Vector2(Size.X,thick)),ink);DrawRect(new Rect2(shift+new Vector2(0,Size.Y-thick),new Vector2(Size.X,thick)),ink);
                var gold=new Color(.72f,.51f,.3f,opacity*.75f);float l=Math.Min(75,Size.X*.09f);foreach(var corner in new[]{Vector2.Zero,new Vector2(Size.X,0),new Vector2(0,Size.Y),Size}){float dx=corner.X==0?1:-1,dy=corner.Y==0?1:-1;var at=corner+shift+new Vector2(dx*8,dy*8);DrawPolyline([at+new Vector2(dx*l,0),at,at+new Vector2(0,dy*l*.5f)],gold,2,true);DrawPolyline([at+new Vector2(dx*18,dy*4),at+new Vector2(dx*8,dy*12),at+new Vector2(dx*18,dy*20)],gold,1,true);}
            }
        }
        for(int i=0;i<16;i++){float alpha=p.Vignette*a*.055f*(1-i/16f);var c=new Color(0,0,0,alpha);float inset=i*Size.Y*.012f;DrawRect(new Rect2(inset,inset,Size.X-2*inset,Size.Y-2*inset),c,false,Math.Max(1,Size.Y*.025f));}
        if(Director.Phase=="Dash")for(int i=0;i<14;i++){float y=(i+.5f)/14*Size.Y;float length=Size.X*(.08f+.025f*(i%3));var c=new Color(.85f,.8f,.65f,p.SpeedLines*a*.5f);DrawLine(new(0,y),new(length,y+(i%2==0?9:-9)),c,1.5f,true);DrawLine(new(Size.X,y),new(Size.X-length,y+(i%2==0?9:-9)),c,1.5f,true);}
        float flash=p.Flash*Math.Max(0,1-Director.ImpactAge/.08f);if(flash>0)DrawRect(new Rect2(Vector2.Zero,Size),new Color(1,.9f,.75f,flash));
        if(p.Transition&&Director.Phase=="Return")DrawRect(new Rect2(Vector2.Zero,Size),new Color(0,0,0,Director.Blend*.2f));
    }
}
