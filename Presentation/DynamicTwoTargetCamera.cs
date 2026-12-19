namespace Threadbound.Presentation;

public sealed class DynamicCameraSettings {
    public bool Enabled {get;set;}=true;
    public float MinZoom {get;set;}=.4f;
    public float MaxZoom {get;set;}=1.4f;
    public float ApproachSpeed {get;set;}=5;
    public float RetreatSpeed {get;set;}=16;
    public float PositionSmoothing {get;set;}=9;
    public float ZoomSmoothing {get;set;}=10;
    public float ResponseSeconds {get;set;}=.1f;
    public float ZoomTolerance {get;set;}=.015f;
    public float MarginX {get;set;}=48;
    public float MarginY {get;set;}=28;
    public void Validate(){
        if(!(MinZoom is >=.1f and <=3&&MaxZoom>=MinZoom&&MaxZoom<=4&&ApproachSpeed is >=.1f and <=60&&RetreatSpeed is >=.1f and <=100&&PositionSmoothing is >=.1f and <=60&&ZoomSmoothing is >=.1f and <=60&&ResponseSeconds is >=.01f and <=3&&ZoomTolerance is >=0 and <=.15f&&MarginX is >=0 and <=300&&MarginY is >=0 and <=150))throw new InvalidDataException("Parâmetros da câmera dinâmica inválidos.");
    }
}

public sealed record CameraTarget(float X,float Y,VisualBounds Area) {
    public VisualBounds Bounds=>Area.Offset(X,Y);
}
public sealed record DynamicCameraFrame(float X,float Y,float Zoom,float DesiredZoom,VisualBounds Targets,bool Fits,bool SafetyLimited);

// Receives stable character envelopes, never the alpha mask of the displayed frame.
// It has no knowledge of Clash phases, RNG, animation clocks or combat sessions.
public sealed class DynamicTwoTargetCameraDirector {
    private bool initialized;
    private float x,y,zoom;
    public void Reset()=>initialized=false;
    public DynamicCameraFrame Follow(CameraTarget a,CameraTarget b,DynamicCameraSettings settings,VisualBounds map,float width,float height,float delta,float offsetX=0,float offsetY=0){
        settings.Validate();if(width<=0||height<=0||map.Right<=map.Left||map.Bottom<=map.Top)throw new InvalidDataException("Viewport/mapa inválido.");
        var ab=a.Bounds;var bb=b.Bounds;
        var bounds=new VisualBounds(Math.Min(ab.Left,bb.Left),Math.Min(ab.Top,bb.Top),Math.Max(ab.Right,bb.Right),Math.Max(ab.Bottom,bb.Bottom));
        // Margins are screen pixels, so opening the zoom does not shrink them.
        float fit=Math.Min((width-2*settings.MarginX)/Math.Max(1,bounds.Right-bounds.Left),(height-2*settings.MarginY)/Math.Max(1,bounds.Bottom-bounds.Top));
        float lower=Math.Max(settings.MinZoom,Math.Max(width/(map.Right-map.Left),height/(map.Bottom-map.Top)));
        bool possible=fit+1e-5>=lower&&lower<=settings.MaxZoom&&bounds.Left>=map.Left&&bounds.Right<=map.Right&&bounds.Top>=map.Top&&bounds.Bottom<=map.Bottom;
        // A small reserve makes ordinary knockback smooth. The hard safety
        // projection only intervenes when a sudden throw would otherwise clip.
        float desired=Math.Clamp(fit*.94f,Math.Min(lower,settings.MaxZoom),settings.MaxZoom);
        float targetX=(bounds.Left+bounds.Right)/2+offsetX,targetY=(bounds.Top+bounds.Bottom)/2+offsetY;
        if(!initialized){x=targetX;y=targetY;zoom=desired;initialized=true;}
        float response=.1f/settings.ResponseSeconds;
        float mixZoom=1-MathF.Exp(-Math.Max(0,delta)*(desired<zoom?settings.RetreatSpeed:settings.ApproachSpeed)*settings.ZoomSmoothing/10*response);
        if(Math.Abs(desired-zoom)>settings.ZoomTolerance)zoom+=(desired-zoom)*mixZoom;
        float mixPosition=1-MathF.Exp(-Math.Max(0,delta)*settings.PositionSmoothing*response);
        x+=(targetX-x)*mixPosition;y+=(targetY-y)*mixPosition;
        bool limited=possible&&zoom>fit;zoom=Math.Clamp(possible?Math.Min(zoom,fit):zoom,Math.Min(lower,settings.MaxZoom),settings.MaxZoom);
        var required=new VisualBounds(bounds.Left-settings.MarginX/zoom,bounds.Top-settings.MarginY/zoom,bounds.Right+settings.MarginX/zoom,bounds.Bottom+settings.MarginY/zoom);
        possible=possible&&required.Left>=map.Left-.001f&&required.Right<=map.Right+.001f&&required.Top>=map.Top-.001f&&required.Bottom<=map.Bottom+.001f;
        float halfW=width/(2*zoom),halfH=height/(2*zoom);
        float lx=Math.Max(map.Left+halfW,required.Right-halfW),hx=Math.Min(map.Right-halfW,required.Left+halfW);
        float ly=Math.Max(map.Top+halfH,required.Bottom-halfH),hy=Math.Min(map.Bottom-halfH,required.Top+halfH);
        if(lx<=hx)x=Math.Clamp(x,lx,hx);else x=map.Right-map.Left>=2*halfW?Math.Clamp(targetX,map.Left+halfW,map.Right-halfW):(map.Left+map.Right)/2;
        if(ly<=hy)y=Math.Clamp(y,ly,hy);else y=map.Bottom-map.Top>=2*halfH?Math.Clamp(targetY,map.Top+halfH,map.Bottom-halfH):(map.Top+map.Bottom)/2;
        return new(x,y,zoom,desired,required,possible,limited);
    }
}
