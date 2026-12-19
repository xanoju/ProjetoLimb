using Godot;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public partial class CharacterFramesTimeline:Control {
    public JsonObject? Animation;
    public int SelectedFrame;
    public string SelectedGhost="";
    public string SelectedLight="";
    public double CursorMs,Zoom=1;
    public Func<string,Texture2D?>? Texture;
    public event Action<int>? FrameSelected;
    public event Action<int,int>? FrameMoved;
    public event Action<int,int>? FrameDurationChanged;
    public event Action<string>? GhostSelected;
    public event Action<string,double,double>? GhostChanged;
    public event Action<string>? LightSelected;
    public event Action<string,double,double>? LightChanged;
    public event Action<string,double>? EventMoved;
    public event Action<string>? EventSelected;
    private readonly List<Rect2> frameRects=[];
    private readonly Dictionary<string,Rect2> ghostRects=[],lightRects=[],eventRects=[];
    private string drag="";
    private int draggingFrame;
    private float beginX;
    private double initialDuration,initialStart;
    private bool resizing;
    private float frameDragX;
    private const float Left=84,FramesY=76;
    private void Text(string value,Vector2 point,int size,Color color,float width=-1)=>DrawString(IAPunkTheme.Title,point,value,HorizontalAlignment.Left,width,size,color);
    private double TimeAt(float x)=>Math.Max(0,(x-Left)/PixelsPerMs);
    public override void _Ready(){MouseExited+=()=>{if(drag.Length==0){hoverFrame=-1;hoverEdge=0;MouseDefaultCursorShape=CursorShape.Arrow;QueueRedraw();}};FocusMode=FocusModeEnum.All;MouseFilter=MouseFilterEnum.Stop;TooltipText="Clique para selecionar. Arraste o frame para reorganizar; as bordas alteram somente a duração. Esc / botão direito cancela. Ctrl+roda: zoom.";}
    public override void _Draw(){
        frameRects.Clear();ghostRects.Clear();lightRects.Clear();eventRects.Clear();
        if(Animation is null||Animation["frames"] is not JsonArray frames||frames.Count==0){
            if(CustomMinimumSize!=new Vector2(200,FramesY+120))CustomMinimumSize=new(200,FramesY+120);
            DrawRect(new(Vector2.Zero,Size),new Color("181B21"));DrawRect(new(Vector2.Zero,Size),IAPunkTheme.Ink,false,3);
            Text("Sem frames nesta animação",new(16,FramesY+28),14,IAPunkTheme.Muted);
            return;
        }
        var ghosts=CharacterDirectorData.Ghosts(Animation).ToArray();
        var lights=CharacterDirectorData.Lights(Animation).ToArray();
        float width=Left+(float)DisplayDurationMs*PixelsPerMs+24,height=FramesY+FrameHeight+24+(ghosts.Length+lights.Length)*38;
        if(CustomMinimumSize!=new Vector2(width,height))CustomMinimumSize=new(width,height);
        DrawRect(new(Vector2.Zero,Size),new Color("181B21"));var visible=GetParent() is ScrollContainer sc?new Rect2(sc.ScrollHorizontal,0,sc.Size.X,Size.Y):new Rect2(Vector2.Zero,Size);
        Text("EVENTOS",new(6,31),13,IAPunkTheme.Bone);float chipWidth=Math.Max(25,((GetParent() as Control)?.Size.X??600)-Left-10)/11;
        int ordinal=0;foreach(var e in ChoreographySemantics.All){float x=Left+ordinal*chipWidth;var r=new Rect2(x,7,chipWidth-2,27);DrawStyleBox(IAPunkTheme.InkedPlate(new Color("333944"),0,0,2,1,3),r);Text((ordinal+1).ToString("00"),r.Position+new Vector2(5,19),14,IAPunkTheme.Hazard);eventRects[e.Id]=r;ordinal++;}
        DrawLine(new(0,44),new(Size.X,44),IAPunkTheme.Ink,2);
        Text("FRAMES",new(6,FramesY+25),13,IAPunkTheme.Bone);float at=Left;
        for(int i=0;i<frames.Count;i++){
            var frame=frames[i]!;float w=(float)FrameMilliseconds(i)*PixelsPerMs;var r=new Rect2(at,FramesY,Math.Max(2,w-2),FrameHeight);frameRects.Add(r);
            if(r.Intersects(visible)){
                bool sel=i==SelectedFrame;
                DrawStyleBox(IAPunkTheme.InkedPlate(sel?new Color("5C372B"):new Color("2B303A"),0,0,3,1,4,sel?IAPunkTheme.Hazard:IAPunkTheme.Ink),r);
                if(w>30)Text(w>=80?$"{i+1} · {FrameMilliseconds(i):0} ms":$"{i+1}",r.Position+new Vector2(6,22),15,sel?IAPunkTheme.BoneHover:IAPunkTheme.Bone,Math.Max(1,w-10));
                string spritePath=frame["sprite"]?.ToString()??"";
                if(spritePath.StartsWith("res://",StringComparison.Ordinal)&&File.Exists(ProjectSettings.GlobalizePath(spritePath))&&Texture?.Invoke(spritePath) is{} tex){var bounds=SpriteSourceMetadata.Read(spritePath).Used;var imageSize=(Vector2)bounds.Size;float fit=Math.Min(Math.Max(1,w-10)/Math.Max(1,imageSize.X),(FrameHeight-45)/Math.Max(1,imageSize.Y));DrawTextureRectRegion(tex,new(r.Position+new Vector2(w/2-imageSize.X*fit/2,34),imageSize*fit),new(bounds.Position,bounds.Size));}
                if(w>60)Text(((at-Left)/PixelsPerMs).ToString("0")+" ms",new(at,FramesY-8),13,new("9fb2c2"));
                foreach(int edge in new[]{-1,1}){float x=edge<0?r.Position.X+5:r.End.X-5;bool hot=(ResizingDuration&&draggingFrame==i&&resizeEdge==edge)||(drag.Length==0&&hoverFrame==i&&hoverEdge==edge);if(hot)DrawRect(new(x-5,r.Position.Y,10,r.Size.Y),new Color("f2b63d55"));DrawLine(new(x,r.Position.Y+6),new(x,r.End.Y-6),new Color(hot?"fac85c":"788896"),hot?4:2);}
            }at+=w;
        }
        float y=FramesY+FrameHeight+17;
        foreach(var g in ghosts){double start=g.Start;if(ResizingDuration&&Animation["frames"]!.AsArray().IndexOf(g.Frame)>draggingFrame)start+=previewDuration-initialDuration;float x=Left+(float)start*PixelsPerMs,w=(float)CharacterAnimationProfile.Number(g.Layer,"duration_ms",120)*PixelsPerMs;var rect=new Rect2(x,y,Math.Max(12,w),32);ghostRects[g.Layer["id"]!.ToString()]=rect;
            if(rect.Intersects(visible)){bool gSel=g.Layer["id"]!.ToString()==SelectedGhost;DrawStyleBox(IAPunkTheme.InkedPlate(gSel?IAPunkTheme.Plum:new Color("4A2E4B"),0,0,2,1,4,gSel?IAPunkTheme.Hazard:IAPunkTheme.Ink),rect);Text("Fantasma · "+g.Layer["opacity"]+" · "+g.Layer["duration_ms"]+" ms",rect.Position+new Vector2(6,21),14,IAPunkTheme.BoneHover,w-10);DrawLine(rect.End-new Vector2(6,22),rect.End-new Vector2(6,5),IAPunkTheme.Bone,2);}y+=38;
        }
        foreach(var l in lights){
            string lid=l.Layer["id"]!.ToString();
            string scope=l.Layer["scope"]?.ToString()??"frame";
            double dur=scope=="frame"?FrameMilliseconds(l.FrameIndex):CharacterAnimationProfile.Number(l.Layer,"duration_ms",FrameMilliseconds(l.FrameIndex));
            double start=scope=="frame"?DisplayFrameStart(l.FrameIndex):l.Start;
            if(scope!="frame"&&ResizingDuration&&l.FrameIndex>draggingFrame)start+=previewDuration-initialDuration;
            float x=Left+(float)start*PixelsPerMs,w=(float)dur*PixelsPerMs;
            var rect=new Rect2(x,y,Math.Max(16,w),32);lightRects[lid]=rect;
            if(rect.Intersects(visible)){
                bool lSel=lid==SelectedLight;
                Color lCol=Color.FromHtml(l.Layer["color"]?.ToString()??"#ffd98a");
                if((l.Layer["blend"]?.ToString()??"add")=="subtract")lCol=new Color("8f63ff");
                Color fill=lSel?lCol.Darkened(0.45f):lCol.Darkened(0.68f);
                DrawStyleBox(IAPunkTheme.InkedPlate(fill,0,0,2,1,4,lSel?IAPunkTheme.Hazard:lCol),rect);
                string tag=scope=="frame"?$"Luz (f{l.FrameIndex+1})":$"Luz · {dur:0} ms";
                Text($"{l.Layer["name"]??tag} · {tag}",rect.Position+new Vector2(6,21),14,IAPunkTheme.BoneHover,Math.Max(8,w-12));
                DrawLine(rect.End-new Vector2(6,22),rect.End-new Vector2(6,5),lSel?IAPunkTheme.Hazard:lCol,2);
            }
            y+=38;
        }
        float cursor=Left+(float)CursorMs*PixelsPerMs;DrawLine(new(cursor,44),new(cursor,Size.Y),IAPunkTheme.Hazard,3);
        if(drag=="frame"&&Math.Abs(frameDragX-beginX)>6)DrawLine(new(frameDragX,FramesY-5),new(frameDragX,FramesY+FrameHeight+5),IAPunkTheme.Hazard,3);
        Text($"{DisplayDurationMs:0} ms · {frames.Count} frames",new(Left,59),14,IAPunkTheme.Paper);
        DrawRect(new(Vector2.Zero,Size),IAPunkTheme.Ink,false,3);
    }
    public string GetFrameGeometry()=>System.Text.Json.JsonSerializer.Serialize(new{PixelsPerMs,DisplayDurationMs,Resizing=ResizingDuration,Frames=frameRects.Select((r,i)=>new{Index=i,X=r.Position.X,Y=r.Position.Y,Width=r.Size.X,Height=r.Size.Y}),Ghosts=ghostRects.Select(p=>new{Id=p.Key,X=p.Value.Position.X,Y=p.Value.Position.Y,Width=p.Value.Size.X,Height=p.Value.Size.Y})});
    // Reordering stays in this control: focus/inspector refreshes must not cancel
    // Godot's global drag payload before the release reaches the timeline.
    public override Variant _GetDragData(Vector2 at)=>default;
    public override bool _CanDropData(Vector2 at,Variant value)=>value.VariantType==Variant.Type.String&&value.AsString().StartsWith("director-frame:");
    public override void _DropData(Vector2 at,Variant value)=>MoveFrameAt(int.Parse(value.AsString().Split(':')[1]),at.X);
    private void MoveFrameAt(int from,float x){int insertion=frameRects.FindIndex(r=>x<r.GetCenter().X);if(insertion<0)insertion=frameRects.Count;if(insertion>from)insertion--;int to=Math.Clamp(insertion,0,frameRects.Count-1);if(to!=from)FrameMoved?.Invoke(from,to);}
    public override void _GuiInput(InputEvent input){
        if(Animation is null||Animation["frames"] is not JsonArray fs||fs.Count==0)return;
        if(input is InputEventKey{Pressed:true,Keycode:Key.Escape}&&CancelInteraction()){AcceptEvent();return;}
        if(input is InputEventMouseButton{Pressed:true,ButtonIndex:MouseButton.Right}&&CancelInteraction()){AcceptEvent();return;}
        if(input is InputEventMouseButton wheel&&wheel.Pressed&&wheel.CtrlPressed&&wheel.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown){if(drag.Length==0){Zoom=Math.Clamp(Zoom*(wheel.ButtonIndex==MouseButton.WheelUp?1.25:1/1.25),.05,10);QueueRedraw();}AcceptEvent();return;}
        if(input is InputEventMouseButton mouse&&mouse.ButtonIndex==MouseButton.Left){
            if(mouse.Pressed){GrabFocus();beginX=mouse.Position.X;
                var ev=eventRects.FirstOrDefault(p=>p.Value.HasPoint(mouse.Position));if(ev.Key is not null){drag="event:"+ev.Key;initialStart=CharacterAnimationProfile.EventTime(Animation!,ev.Key);EventSelected?.Invoke(ev.Key);AcceptEvent();return;}
                var ghost=ghostRects.FirstOrDefault(p=>p.Value.HasPoint(mouse.Position));if(ghost.Key is not null){drag="ghost:"+ghost.Key;resizing=mouse.Position.X>ghost.Value.End.X-11;initialStart=TimeAt(ghost.Value.Position.X);initialDuration=ghost.Value.Size.X/PixelsPerMs;GhostSelected?.Invoke(ghost.Key);AcceptEvent();return;}
                var light=lightRects.FirstOrDefault(p=>p.Value.HasPoint(mouse.Position));if(light.Key is not null){drag="light:"+light.Key;resizing=mouse.Position.X>light.Value.End.X-11;initialStart=TimeAt(light.Value.Position.X);initialDuration=light.Value.Size.X/PixelsPerMs;LightSelected?.Invoke(light.Key);AcceptEvent();return;}
                var edge=ResizeHandle(mouse.Position);int i=edge.Frame>=0?edge.Frame:frameRects.FindIndex(r=>r.HasPoint(mouse.Position));if(i<0)return;SelectedFrame=draggingFrame=i;FrameSelected?.Invoke(i);if(edge.Frame>=0)BeginDurationResize(i,edge.Edge,mouse.Position.X);else{drag="frame";frameDragX=mouse.Position.X;}QueueRedraw();AcceptEvent();
            }else if(ResizingDuration){PreviewDurationAt(mouse.Position.X);CommitDurationResize();HoverAt(mouse.Position);AcceptEvent();}
            else if(drag.Length>0){double delta=(mouse.Position.X-beginX)/PixelsPerMs;if(drag=="frame"){if(Math.Abs(mouse.Position.X-beginX)>6)MoveFrameAt(draggingFrame,mouse.Position.X);}else if(drag.StartsWith("event:")){if(Math.Abs(mouse.Position.X-beginX)>2)EventMoved?.Invoke(drag[6..],Math.Max(0,initialStart+delta));}else if(drag.StartsWith("ghost:"))GhostChanged?.Invoke(drag[6..],resizing?initialStart:Math.Max(0,initialStart+delta),resizing?Math.Max(1,initialDuration+delta):initialDuration);else if(drag.StartsWith("light:")&&Math.Abs(mouse.Position.X-beginX)>2)LightChanged?.Invoke(drag[6..],resizing?initialStart:Math.Max(0,initialStart+delta),resizing?Math.Max(1,initialDuration+delta):initialDuration);drag="";HoverAt(mouse.Position);QueueRedraw();AcceptEvent();}
        }
        if(input is InputEventMouseMotion motion){
            if(ResizingDuration)PreviewDurationAt(motion.Position.X);
            else if(drag=="frame"){frameDragX=motion.Position.X;TooltipText="Solte para reorganizar este frame. Esc cancela.";MouseDefaultCursorShape=CursorShape.Drag;QueueRedraw();}
            else if(drag.Length>0){TooltipText=(Math.Max(1,initialDuration+(motion.Position.X-beginX)/PixelsPerMs)).ToString("0")+" ms";MouseDefaultCursorShape=CursorShape.Hsize;}
            else {HoverAt(motion.Position);var ev=eventRects.FirstOrDefault(p=>p.Value.HasPoint(motion.Position));TooltipText=hoverFrame>=0?"Arraste a borda para ajustar a duração · Esc / botão direito cancela":ev.Key is null?"Arraste o corpo para reorganizar; as bordas ajustam a duração.":ChoreographySemantics.All.Single(e=>e.Id==ev.Key).Name+" · "+CharacterAnimationProfile.EventTime(Animation!,ev.Key).ToString("0")+" ms";}
        }
    }
}
