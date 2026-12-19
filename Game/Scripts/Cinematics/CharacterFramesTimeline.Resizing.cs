using Godot;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public partial class CharacterFramesTimeline {
    public event Action<int,int>? FrameDurationPreview;
    public bool ResizingDuration=>drag=="duration";
    private int hoverFrame=-1,hoverEdge,resizeEdge=1,previewDuration;
    private float lockedPixelsPerMs;
    private readonly Dictionary<string,float> timeScales=[];
    private string ScaleKey=>Animation?["id"]?.ToString()??"unbound";
    private float PixelsPerMs {
        get {
            if(ResizingDuration)return lockedPixelsPerMs;
            if(Animation is null||Animation["frames"] is not JsonArray fs||fs.Count==0)return 1f*(float)Zoom;
            if(!timeScales.TryGetValue(ScaleKey,out float scale))timeScales[ScaleKey]=scale=(float)(80/Math.Max(1,fs.Min(f=>CharacterAnimationProfile.Number(f,"duration_ms",120))));
            return scale*(float)Zoom;
        }
    }
    private double FrameMilliseconds(int index)=>ResizingDuration&&index==draggingFrame?previewDuration:CharacterAnimationProfile.Number(Animation!["frames"]![index],"duration_ms",120);
    public double DisplayDurationMs=>Animation?["frames"] is not JsonArray fs||fs.Count==0?0:Enumerable.Range(0,fs.Count).Sum(FrameMilliseconds);
    public double DisplayFrameStart(int index)=>Animation?["frames"] is not JsonArray fs||fs.Count==0?0:Enumerable.Range(0,Math.Clamp(index,0,fs.Count)).Sum(FrameMilliseconds);
    private float FrameHeight=>Math.Clamp(((GetParent() as Control)?.Size.Y??300)-FramesY-36-(Animation is null?0:(CharacterDirectorData.Ghosts(Animation).Count()+CharacterDirectorData.Lights(Animation).Count())*38),100,220);
    private (int Frame,int Edge) ResizeHandle(Vector2 point){
        if(point.Y<FramesY-3||point.Y>FramesY+FrameHeight+3)return(-1,0);
        float distance=11;int frame=-1,edge=0;
        for(int i=0;i<frameRects.Count;i++)foreach(int side in new[]{-1,1}){
            var r=frameRects[i];float d=Math.Abs(point.X-(side<0?r.Position.X:r.End.X));
            if(d<distance||(Math.Abs(d-distance)<.01f&&i==SelectedFrame)){distance=d;frame=i;edge=side;}
        }return(frame,edge);
    }
    private void HoverAt(Vector2 point){
        var hit=ResizeHandle(point);if(hit.Frame!=hoverFrame||hit.Edge!=hoverEdge){hoverFrame=hit.Frame;hoverEdge=hit.Edge;QueueRedraw();}
        MouseDefaultCursorShape=hit.Frame>=0?CursorShape.Hsize:CursorShape.Arrow;
    }
    private void BeginDurationResize(int frame,int edge,float x){
        lockedPixelsPerMs=PixelsPerMs;drag="duration";draggingFrame=frame;resizeEdge=edge;beginX=x;initialDuration=previewDuration=(int)CharacterAnimationProfile.Number(Animation!["frames"]![frame],"duration_ms",120);MouseDefaultCursorShape=CursorShape.Hsize;
    }
    private void PreviewDurationAt(float x){
        double total=CharacterAnimationProfile.Milliseconds(Animation!);int maximum=(int)Math.Max(1,120000-total+initialDuration);
        int next=Math.Clamp((int)Math.Round(initialDuration+(x-beginX)*resizeEdge/Math.Max(.0001f,lockedPixelsPerMs)),1,maximum);
        if(next==previewDuration)return;previewDuration=next;TooltipText=$"Frame {draggingFrame+1}: {next} ms · Esc / botão direito cancela";FrameDurationPreview?.Invoke(draggingFrame,next);QueueRedraw();
    }
    private void CommitDurationResize(){
        int frame=draggingFrame,value=previewDuration;float scale=lockedPixelsPerMs/(float)Zoom;drag="";
        if(value!=(int)initialDuration)FrameDurationChanged?.Invoke(frame,value);
        timeScales[ScaleKey]=scale;FrameDurationPreview?.Invoke(frame,(int)CharacterAnimationProfile.Number(Animation!["frames"]![frame],"duration_ms",120));QueueRedraw();
    }
    public bool CancelInteraction(){
        if(drag.Length==0)return false;bool duration=ResizingDuration;int frame=draggingFrame;drag="";MouseDefaultCursorShape=CursorShape.Arrow;
        if(duration)FrameDurationPreview?.Invoke(frame,(int)initialDuration);QueueRedraw();return true;
    }
    public string GetInteractionDiagnostics()=>System.Text.Json.JsonSerializer.Serialize(new{Active=drag,Frame=draggingFrame,Edge=resizeEdge,PreviewMilliseconds=ResizingDuration?previewDuration:(int?)null,HoverFrame=hoverFrame,HoverEdge=hoverEdge,Cursor=MouseDefaultCursorShape.ToString(),DisplayDurationMs});
}
