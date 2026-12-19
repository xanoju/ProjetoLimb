using Godot;
using Threadbound.Presentation;

public partial class ChoreographyArenaOverlay:Control {
    public DuelView Duel=null!;public CombatCinemaProfile Profile=null!;
    public string Selected="player";public bool Grid=true,Guides=true,CameraEditing=true;
    public event Action<string>? ActorSelected,ActorActivated;
    public event Action<string,Vector2>? ActorMoved;
    public event Action<Vector2>? MeetingMoved;
    public event Action<float,Vector2>? CameraChanged;
    private string drag="";private Vector2 delta,origin;private bool dragMoved;
    public override void _Ready(){MouseFilter=MouseFilterEnum.Stop;ClipContents=true;SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);}
    private Vector2 Project(Vector2 world)=>Duel.ToolProject(world)*Size/Duel.Size;
    private Vector2 World(Vector2 point)=>Duel.ToolUnproject(point*Duel.Size/Size);
    public override void _Draw(){
        if(Duel is null||Duel.Size.X<1)return;
        if(Grid){int n=Math.Max(8,Profile.Grid);var a=World(Vector2.Zero);var z=World(Size);for(float x=MathF.Floor(a.X/n)*n;x<z.X;x+=n)DrawLine(Project(new(x,a.Y)),Project(new(x,z.Y)),new Color(.7f,.85f,1,.10f));for(float y=MathF.Floor(a.Y/n)*n;y<z.Y;y+=n)DrawLine(Project(new(a.X,y)),Project(new(z.X,y)),new Color(.7f,.85f,1,.10f));}
        foreach(string actor in new[]{"player","enemy"}){
            var rect=Duel.ToolActorBounds(actor=="player");rect=new(rect.Position*Size/Duel.Size,rect.Size*Size/Duel.Size);if(actor!=Selected)continue;
            var c=new Color(actor=="player"?"e6bd72":"e07880");DrawRect(rect,c,false,1.5f);foreach(var at in new[]{rect.Position,rect.End,new(rect.End.X,rect.Position.Y),new(rect.Position.X,rect.End.Y)})DrawRect(new(at-new Vector2(3,3),new(6,6)),c);
            if(Guides){var spawn=actor=="player"?Profile.Ally:Profile.Enemy;var foot=Project(new(spawn.X,spawn.Y));DrawLine(foot-new Vector2(7,0),foot+new Vector2(7,0),c);DrawLine(foot-new Vector2(0,7),foot+new Vector2(0,7),c);}
        }
        if(Guides){
            float step=Duel.ToolAverageSpriteWidth();
            float rulerCenter=Duel.Busy||Duel.CinematicState.Phase=="Return"?Duel.ActiveRulerCenterX:Profile.MeetingX;
            var axisStart=Project(new(rulerCenter-5f*step,Profile.MeetingY));
            var axisEnd=Project(new(rulerCenter+5f*step,Profile.MeetingY));
            DrawLine(axisStart,axisEnd,new Color("49cedc",0.28f),1.5f);
            Color markColor=new("49cedc"),darkEdge=new(0.04f,0.07f,0.10f,0.85f);
            for(int slot=-5;slot<=5;slot++){
                float worldX=rulerCenter+slot*step;
                var at=Project(new(worldX,Profile.MeetingY));
                bool isCenter=slot==0;
                float arm=isCenter?13f:9f;
                float stroke=isCenter?2.4f:1.7f;
                Color col=isCenter?markColor:new Color(markColor,0.86f);
                DrawLine(at-new Vector2(arm,0),at+new Vector2(arm,0),darkEdge,stroke+2.2f);
                DrawLine(at-new Vector2(0,arm),at+new Vector2(0,arm),darkEdge,stroke+2.2f);
                DrawLine(at-new Vector2(arm,0),at+new Vector2(arm,0),col,stroke);
                DrawLine(at-new Vector2(0,arm),at+new Vector2(0,arm),col,stroke);
                string tag=slot>0?$"+{slot}":slot==0?"+0":$"{slot}";
                var pill=new Rect2(at.X-13f,at.Y-arm-17f,26f,14f);
                DrawRect(pill,new Color(0.05f,0.08f,0.12f,0.78f),true);
                DrawString(IAPunkTheme.Title,new Vector2(pill.Position.X+2f,pill.Position.Y+11f),tag,HorizontalAlignment.Center,22f,isCenter?11:10,col);
            }
            DrawRect(new Rect2(new Vector2(14,14),Size-new Vector2(28,28)),new Color(1,1,1,.2f),false);
        }
    }
    public override void _GuiInput(InputEvent e){
        if(e is InputEventMouseButton b){
            if(b.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown&&b.Pressed){CameraChanged?.Invoke(b.ButtonIndex==MouseButton.WheelUp?1.12f:1/1.12f,Vector2.Zero);AcceptEvent();return;}
            if(b.Pressed){
                origin=b.Position;dragMoved=false;if(b.ButtonIndex==MouseButton.Middle){drag="camera";return;}
                if(b.ButtonIndex!=MouseButton.Left)return;
                var world=World(b.Position);if(Guides&&world.DistanceTo(new(Profile.MeetingX,Profile.MeetingY))<25){drag="meeting";return;}
                var ordered=Selected=="player"?new[]{"player","enemy"}:new[]{"enemy","player"};
                foreach(string actor in ordered)if(Duel.ToolActorBounds(actor=="player").HasPoint(b.Position*Duel.Size/Size)){Selected=actor;ActorSelected?.Invoke(actor);drag=actor;var spawn=actor=="player"?Profile.Ally:Profile.Enemy;delta=world-new Vector2(spawn.X,spawn.Y);QueueRedraw();return;}
            }else if(drag.Length>0){var world=World(b.Position)-delta;
                if(drag=="camera"){if(dragMoved)CameraChanged?.Invoke(1,(origin-b.Position)*Duel.Size/Size);}
                else if(drag=="meeting")MeetingMoved?.Invoke(World(b.Position));
                else if(!dragMoved)ActorActivated?.Invoke(drag);
                else ActorMoved?.Invoke(drag,world);
                drag="";dragMoved=false;AcceptEvent();
            }
        }
        if(e is InputEventMouseMotion motion){
            if(drag.Length>0){
                if(origin.DistanceTo(motion.Position)>5f)dragMoved=true;
                MouseDefaultCursorShape=CursorShape.Drag;
                if(dragMoved&&drag is "player" or "enemy"){
                    var world=World(motion.Position)-delta;
                    world.X=CombatMapGrid.Position(world.X,Profile.Grid,Profile.Snap,Profile.ArenaLeft+50,Profile.ArenaRight-50);
                    world.Y=CombatMapGrid.Position(world.Y,Profile.Grid,Profile.Snap,300,590);
                    Duel.PlaceToolActor(drag,world);
                }
            }else{
                var world=World(motion.Position);
                bool onMeeting=Guides&&world.DistanceTo(new(Profile.MeetingX,Profile.MeetingY))<25;
                bool onActor=false;
                var ordered=Selected=="player"?new[]{"player","enemy"}:new[]{"enemy","player"};
                foreach(string actor in ordered)if(Duel.ToolActorBounds(actor=="player").HasPoint(motion.Position*Duel.Size/Size)){onActor=true;break;}
                MouseDefaultCursorShape=onMeeting||onActor?CursorShape.PointingHand:CursorShape.Arrow;
                TooltipText=onMeeting?"Marco +0 (encontro) · arraste para reposicionar"
                    :onActor?"Clique no personagem para editar o sprite atual · Arraste para mover"
                    :"Arraste personagens ou encontro · roda: zoom · botão central: câmera";
            }
        }
    }
}
