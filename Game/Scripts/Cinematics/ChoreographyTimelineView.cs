using Godot;
using Threadbound.Presentation;

public partial class ChoreographyTimelineView:Control {
    public ChoreographyRecipe? Player,Enemy,Selected;
    public double Cursor,PixelsPerSecond=340,Zoom=1;
    public bool Snap=true;public double SnapSeconds=1.0/60;
    public string SelectedBlock="",SelectedMarker="";
    public event Action<string>? BlockSelected,MarkerSelected;
    public event Action<string,double>? MarkerMoved;
    public event Action<string,double,double>? BlockMoved;
    public event Action<double>? Seek;
    private readonly Dictionary<string,Rect2> blocks=[],markers=[];
    private readonly HashSet<string> collapsed=[];
    private string drag="";private bool resizing;private double initialStart,initialDuration;private float initialX;
    private const float Labels=112,Top=80,Row=34;
    private double? dragTime;
    private static readonly string[] Tracks=["player","enemy","camera","fx","hud"];
    private static readonly string[] Names=["Aliado","Inimigo","Câmera","Efeitos","HUD"];
    public override void _Ready(){MouseFilter=MouseFilterEnum.Stop;ClipContents=true;FocusMode=FocusModeEnum.All;CustomMinimumSize=new(400,274);}
    public double Offset(ChoreographyRecipe r)=>r.IsClash?Math.Max(0,Math.Max(Player?.Contact??0,Enemy?.Contact??0)-r.Contact):0;
    public double TimeAt(float x)=>Math.Max(0,(x-Labels)/PixelsPerSecond);
    private float X(double t)=>(float)(Labels+t*PixelsPerSecond);
    private double Snapped(double time)=>Snap?Math.Round(time/Math.Max(.001,SnapSeconds))*Math.Max(.001,SnapSeconds):time;
    private void Text(string text,Vector2 at,int size,Color color,float width=-1)=>DrawString(IAPunkTheme.Title,at,text,HorizontalAlignment.Left,width,size,color);
    public override void _Draw(){
        DrawRect(new(Vector2.Zero,Size),new Color("181B21"));
        DrawRect(new(0,0,Labels-2,Size.Y),new Color("252A32"));
        blocks.Clear();markers.Clear();
        double length=Math.Max(Player is{} p?p.Duration+Offset(p):1,Enemy is{} e?e.Duration+Offset(e):1);
        float available=Math.Max(400,(GetParent() as Control)?.Size.X??600);PixelsPerSecond=Math.Max(70,(available-Labels-25)/Math.Max(.05,length))*Zoom;
        float targetWidth=(float)Math.Max(available-15,Labels+length*PixelsPerSecond+10);
        if(MathF.Abs(targetWidth-CustomMinimumSize.X)>1f||MathF.Abs(274f-CustomMinimumSize.Y)>0.5f)CustomMinimumSize=new(targetWidth,274);
        double step=new[]{1.0/60,.05,.1,.2,.5,1,2,5,10,20}.FirstOrDefault(s=>s*PixelsPerSecond>=66,20);
        for(double t=0;t<=length+.01;t+=step){float x=X(t);DrawLine(new(x,22),new(x,Size.Y),new Color(1,1,1,.08f));Text((t*1000).ToString("0")+" ms",new(x+3,17),12,new("9fb2c2"));}
        Text("EVENTOS",new(9,43),12,IAPunkTheme.Bone);
        if(Selected is{} selected){
            float width=Math.Max(25,(available-Labels-12)/Math.Max(1,selected.Markers.Count));int ordinal=0;
            foreach(var marker in selected.Markers){
                float x=X(marker.Time+Offset(selected));int slot=ordinal++;float at=Labels+slot*width;
                var rect=new Rect2(at+1,29,Math.Max(23,width-4),24);
                bool mSel=marker.Id==SelectedMarker;
                var lineCol=marker.Applicable?marker.Kind=="Logical"?IAPunkTheme.Hazard:IAPunkTheme.Cyan:new Color("617382");
                DrawLine(new(x,24),new(rect.GetCenter().X,29),new Color(lineCol,.28f));
                var chipStyle=mSel?ChipSelectedStyle:ChipNormalStyle;
                DrawStyleBox(chipStyle,rect);
                var textCol=mSel?IAPunkTheme.InkText:(marker.Applicable?IAPunkTheme.Bone:new Color("7D8894"));
                Text((slot+1).ToString("00"),new(rect.Position.X+5,rect.Position.Y+17),12,textCol,rect.Size.X-6);
                if(mSel)DrawLine(new(x,24),new(x,Size.Y),IAPunkTheme.Hazard,3);
                markers[marker.Id]=rect;
            }
            var current=selected.Markers.FirstOrDefault(m=>m.Id==SelectedMarker);
            Text(current is null?"Selecione um evento · menu: nomes completos":current.Name+" · "+(current.Time*1000).ToString("0")+" ms"+(current.Applicable?"":" · N/A"),new(Labels+2,71),12,IAPunkTheme.Paper,available-Labels-10);
        }
        float yy=Top;
        for(int track=0;track<Tracks.Length;track++){
            string id=Tracks[track];
            DrawRect(new(0,yy,Size.X,Row),new Color(track%2==0?"262B34":"1E2229"));
            DrawRect(new(0,yy,Labels-2,Row),new Color(track%2==0?"2B313B":"222730"));
            DrawLine(new(0,yy),new(Size.X,yy),IAPunkTheme.Ink,2);
            Text((collapsed.Contains(id)?"▸ ":"▾ ")+Names[track],new(9,yy+22),14,IAPunkTheme.Bone);
            if(!collapsed.Contains(id))foreach(var recipe in new[]{Player,Enemy}.OfType<ChoreographyRecipe>())foreach(var block in recipe.Blocks.Where(b=>b.Track==id)){
                var rect=new Rect2(X(block.Start+Offset(recipe)),yy+4,Math.Max(8,(float)((block.End-block.Start)*PixelsPerSecond)),Row-8);
                Color color=id switch{"player"=>new("C4563D"),"enemy"=>new("A04F83"),"camera"=>new("346E8C"),"fx"=>new("3E8058"),_=>new("9A7432")};
                if(!block.Enabled)color=color.Darkened(.65f);DrawStyleBox(Style(color,block.Id==SelectedBlock),rect);
                string label=ChoreographySemantics.All.FirstOrDefault(s=>s.Id==block.Stage)?.Name??block.Stage;Text(label,new(rect.Position.X+6,rect.Position.Y+18),13,IAPunkTheme.BoneHover,rect.Size.X-10);
                DrawLine(new(rect.End.X-5,rect.Position.Y+4),new(rect.End.X-5,rect.End.Y-4),new Color(1,1,1,.5f),2);blocks[recipe.Id+"|"+block.Id]=rect;
            }
            yy+=Row;
        }
        DrawLine(new(0,yy),new(Size.X,yy),IAPunkTheme.Ink,2);
        DrawLine(new(Labels-2,0),new(Labels-2,Size.Y),IAPunkTheme.Ink,3);
        if(dragTime is{} preview)DrawLine(new(X(preview),22),new(X(preview),yy+4),new Color("e9ce8c"),2);
        DrawLine(new(X(Cursor),22),new(X(Cursor),yy+4),IAPunkTheme.Hazard,3);Text(Cursor.ToString("0.000")+" s",new(X(Cursor)+4,yy+20),12,IAPunkTheme.BoneHover);
        DrawRect(new(Vector2.Zero,Size),IAPunkTheme.Ink,false,3);
    }
    public string GetTimelineDiagnostics()=>System.Text.Json.JsonSerializer.Serialize(new{
        Width=Size.X,Height=Size.Y,PixelsPerSecond,Cursor,Labels,Top,Row,
        Markers=markers.Select(p=>new{Id=p.Key,X=p.Value.Position.X,Y=p.Value.Position.Y,Width=p.Value.Size.X,Height=p.Value.Size.Y}),
        Blocks=blocks.Select(p=>new{Id=p.Key,X=p.Value.Position.X,Y=p.Value.Position.Y,Width=p.Value.Size.X,Height=p.Value.Size.Y})
    });
    private static readonly StyleBoxFlat ChipSelectedStyle=IAPunkTheme.InkedPlate(IAPunkTheme.Hazard,0,0,2,1,3,IAPunkTheme.Ink);
    private static readonly StyleBoxFlat ChipNormalStyle=IAPunkTheme.InkedPlate(new Color("2F3540"),0,0,2,1,3,IAPunkTheme.Ink);
    private static readonly Dictionary<(Color,bool),StyleBoxFlat> BlockStyles=[];
    private static StyleBoxFlat Style(Color color,bool selected){
        var key=(color,selected);
        if(!BlockStyles.TryGetValue(key,out var s)){s=new StyleBoxFlat{BgColor=color,BorderColor=selected?IAPunkTheme.Hazard:IAPunkTheme.Ink,CornerRadiusTopLeft=4,CornerRadiusBottomRight=4,CornerRadiusTopRight=4,CornerRadiusBottomLeft=4};s.BorderWidthLeft=2;s.BorderWidthTop=2;s.BorderWidthRight=3;s.BorderWidthBottom=3;BlockStyles[key]=s;}
        return s;
    }
    public override void _GuiInput(InputEvent input){
        if(input is InputEventMouseButton mouse&&mouse.ButtonIndex==MouseButton.Left){
            if(mouse.Pressed){
                GrabFocus();
                if(mouse.Position.X<Labels&&mouse.Position.Y>=Top){int i=(int)((mouse.Position.Y-Top)/Row);if(i>=0&&i<Tracks.Length){if(!collapsed.Add(Tracks[i]))collapsed.Remove(Tracks[i]);QueueRedraw();}return;}
                var marker=markers.FirstOrDefault(p=>p.Value.HasPoint(mouse.Position));
                if(marker.Key is not null){SelectedMarker=marker.Key;SelectedBlock="";drag=Selected!.Marker(marker.Key).Applicable?"marker:"+marker.Key:"";initialX=mouse.Position.X;initialStart=Selected!.Marker(marker.Key).Time;MarkerSelected?.Invoke(marker.Key);QueueRedraw();AcceptEvent();return;}
                var block=blocks.LastOrDefault(p=>p.Value.HasPoint(mouse.Position));
                if(block.Key is not null){var keys=block.Key.Split('|');SelectedBlock=keys[1];SelectedMarker="";BlockSelected?.Invoke(block.Key);var recipe=new[]{Player,Enemy}.OfType<ChoreographyRecipe>().Single(r=>r.Id==keys[0]);var b=recipe.Blocks.Single(b=>b.Id==keys[1]);initialX=mouse.Position.X;initialStart=b.Start;initialDuration=b.Duration;resizing=mouse.Position.X>block.Value.End.X-10;drag=block.Key;QueueRedraw();AcceptEvent();return;}
                Seek?.Invoke(TimeAt(mouse.Position.X));
            }else if(drag.Length>0){
                if(drag.StartsWith("marker:")){if(Math.Abs(mouse.Position.X-initialX)>2){double at=Snapped(initialStart+(mouse.Position.X-initialX)/PixelsPerSecond);MarkerMoved?.Invoke(drag[7..],Math.Max(0,at));}}
                else{var id=drag.Split('|')[1];var recipe=new[]{Player,Enemy}.OfType<ChoreographyRecipe>().Single(r=>r.Id==drag.Split('|')[0]);var b=recipe.Blocks.Single(b=>b.Id==id);double shift=(mouse.Position.X-initialX)/PixelsPerSecond;BlockMoved?.Invoke(drag,Math.Max(0,resizing?initialStart:Snapped(initialStart+shift)),Math.Max(.01,resizing?Snapped(initialDuration+shift*b.Speed):initialDuration));}
                drag="";dragTime=null;MouseDefaultCursorShape=CursorShape.Arrow;AcceptEvent();
            }
        }else if(input is InputEventMouseMotion motion&&drag.Length>0){MouseDefaultCursorShape=resizing?CursorShape.Hsize:CursorShape.Drag;dragTime=drag.StartsWith("marker:")?Math.Max(0,initialStart+(motion.Position.X-initialX)/PixelsPerSecond):TimeAt(motion.Position.X);TooltipText=(dragTime.Value*1000).ToString("0")+" ms";QueueRedraw();}
        else if(input is InputEventMouseMotion hover){
            var hit=markers.FirstOrDefault(m=>m.Value.HasPoint(hover.Position));
            if(hit.Key is not null&&Selected is{} recipe){var m=recipe.Marker(hit.Key);TooltipText=m.Name+" · "+(m.Time*1000).ToString("0")+" ms · "+(m.Applicable?m.Kind:"Não se aplica a esta ação")+"\n"+(ChoreographySemantics.All.FirstOrDefault(s=>s.Id==m.Id)?.Meaning??"Evento visual adicional.");}
            else TooltipText="Clique para buscar. Arraste um evento ou clipe; a borda direita ajusta a duração. Ctrl + roda: zoom.";
        }
        else if(input is InputEventKey key&&key.Pressed&&key.Keycode is Key.Left or Key.Right){
            double direction=key.Keycode==Key.Left?-1:1;
            if(Selected?.Markers.FirstOrDefault(m=>m.Id==SelectedMarker) is{Applicable:true} marker)MarkerMoved?.Invoke(marker.Id,Math.Max(0,marker.Time+direction*SnapSeconds));
            else Seek?.Invoke(Math.Max(0,Cursor+direction*SnapSeconds));AcceptEvent();
        }
        else if(input is InputEventMouseButton wheel&&wheel.Pressed&&wheel.CtrlPressed&&wheel.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown){Zoom=Math.Clamp(Zoom*(wheel.ButtonIndex==MouseButton.WheelUp?1.2:1/1.2),.5,8);QueueRedraw();AcceptEvent();}
    }
}
