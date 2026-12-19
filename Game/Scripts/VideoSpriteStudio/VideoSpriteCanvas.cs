using System;
using System.Collections.Generic;
using System.IO;
using Godot;

/// <summary>Source-coordinate ROI/anchor/alpha editing. Original RGB pixels are never painted.</summary>
public partial class VideoSpriteCanvas : Control {
    public Texture2D? Frame, Previous, Next;
    public Color FrameTint=Colors.White;
    public Image? SourceImage, Mask;
    public string Tool="view";
    public float Zoom=1, BrushRadius=10;
    public bool ShowMask, Onion, LitPreviewActive;
    public int BackgroundMode;
    public bool OnionPrevious=true,OnionNext=true;
    public float OnionAlpha=.25f;
    public bool ShowMannequin=true;
    public string MannequinRole="idle";
    public float MannequinOpacity=.34f;
    public Vector2 ContentOffset=Vector2.Zero,ContentScale=Vector2.One;
    public Vector2 PreviousOffset=Vector2.Zero,PreviousScale=Vector2.One,NextOffset=Vector2.Zero,NextScale=Vector2.One;
    public event Action<Vector2>? ContentDragged;
    private Vector2 lastMouse;
    public Rect2? Region;
    public Vector2? Pivot;
    public event Action<Rect2>? RegionChanged;
    public event Action<Vector2>? AnchorChanged;
    public event Action<Image>? MaskChanged;
    private Texture2D? maskTexture;
    private bool dragging;
    private Vector2 start;
    protected virtual Rect2 ImageRect {
        get {if(Frame is null)return new();var dimensions=Frame.GetSize();float fit=Math.Min(Size.X/dimensions.X,Size.Y/dimensions.Y)*Zoom;var size=dimensions*fit;return new Rect2((Size-size)/2,size);}
    }
    public Rect2 FrameRect=>ImageRect;
    public override void _EnterTree(){MannequinReferenceRenderer.ConfigChanged+=QueueRedraw;}
    public override void _ExitTree(){MannequinReferenceRenderer.ConfigChanged-=QueueRedraw;}
    public override void _Ready(){ClipContents=true;MouseFilter=MouseFilterEnum.Stop;TextureFilter=TextureFilterEnum.Nearest;Resized+=QueueRedraw;}
    private static ImageTexture? checkerTexture;
    private readonly Dictionary<string, (Image Img, ImageTexture Tex, long Ticks)> frameCache = new();
    private readonly Queue<string> frameCacheOrder = new();
    private readonly Dictionary<string, (Image Img, ImageTexture Tex, long Ticks)> maskCache = new();
    private readonly Queue<string> maskCacheOrder = new();

    private static ImageTexture GetCheckerTexture() {
        if (checkerTexture is not null) return checkerTexture;
        var img = Image.CreateEmpty(32, 32, false, Image.Format.Rgb8);
        var a = new Color("26282b");
        var b = new Color("34373b");
        img.FillRect(new Rect2I(0, 0, 16, 16), a);
        img.FillRect(new Rect2I(16, 0, 16, 16), b);
        img.FillRect(new Rect2I(0, 16, 16, 16), b);
        img.FillRect(new Rect2I(16, 16, 16, 16), a);
        return checkerTexture = ImageTexture.CreateFromImage(img);
    }

    public void SetFrame(string? file,string? mask=null) {
        if (file is not null && File.Exists(file)) {
            long ticks = File.GetLastWriteTimeUtc(file).Ticks;
            if (frameCache.TryGetValue(file, out var cached) && cached.Ticks == ticks) {
                SourceImage = cached.Img;
                Frame = cached.Tex;
            } else {
                SourceImage = Image.LoadFromFile(file);
                if (SourceImage is not null) {
                    var tex = ImageTexture.CreateFromImage(SourceImage);
                    Frame = tex;
                    if (frameCache.Count >= 300 && frameCacheOrder.Count > 0) frameCache.Remove(frameCacheOrder.Dequeue());
                    if (!frameCache.ContainsKey(file)) frameCacheOrder.Enqueue(file);
                    frameCache[file] = (SourceImage, tex, ticks);
                } else {
                    Frame = null;
                }
            }
        } else {
            SourceImage = null;
            Frame = null;
        }

        if (mask is not null && File.Exists(mask)) {
            long mticks = File.GetLastWriteTimeUtc(mask).Ticks;
            if (maskCache.TryGetValue(mask, out var mc) && mc.Ticks == mticks) {
                Mask = mc.Img;
                maskTexture = mc.Tex;
                QueueRedraw();
                return;
            }
            Mask = Image.LoadFromFile(mask);
            UpdateMask();
            if (Mask is not null && maskTexture is ImageTexture mtex) {
                if (maskCache.Count >= 300 && maskCacheOrder.Count > 0) maskCache.Remove(maskCacheOrder.Dequeue());
                if (!maskCache.ContainsKey(mask)) maskCacheOrder.Enqueue(mask);
                maskCache[mask] = (Mask, mtex, mticks);
            }
        } else {
            Mask = null;
            maskTexture = null;
            QueueRedraw();
        }
    }
    public void UpdateMask() {
        maskTexture=null;
        if(Mask is not null){var overlay=Image.CreateEmpty(Mask.GetWidth(),Mask.GetHeight(),false,Image.Format.Rgba8);
            // A shader would be faster, but this is only rebuilt after discrete mask strokes.
            byte[] a=Mask.GetData();Mask.Convert(Image.Format.L8);a=Mask.GetData();byte[] rgba=new byte[a.Length*4];
            for(int i=0;i<a.Length;i++){rgba[i*4]=255;rgba[i*4+1]=40;rgba[i*4+2]=55;rgba[i*4+3]=(byte)(a[i]*.5f);}overlay.SetData(Mask.GetWidth(),Mask.GetHeight(),false,Image.Format.Rgba8,rgba);maskTexture=ImageTexture.CreateFromImage(overlay);
        }QueueRedraw();
    }
    protected virtual void DrawMannequinBackdrop() => MannequinReferenceRenderer.DrawBehind(this,new Rect2(Vector2.Zero,Size),MannequinRole,MannequinOpacity,15f);
    protected virtual void DrawExtraBackLayers() {}
    protected virtual void DrawExtraFrontLayers() {}
    public override void _Draw() {
        if(!LitPreviewActive){
            if(BackgroundMode==0){DrawTextureRect(GetCheckerTexture(),new Rect2(Vector2.Zero,Size),true);}
            else DrawRect(new Rect2(Vector2.Zero,Size),new Color(BackgroundMode==1?"eeeeee":"080a0d"));
        }
        if(ShowMannequin)DrawMannequinBackdrop();
        if(Frame is null)return;var rect=ImageRect;
        Vector2 contentAnchor=Pivot??Frame.GetSize()/2;float fit=rect.Size.X/Frame.GetWidth();
        Rect2 Transformed(Vector2 sc,Vector2 off)=>new(rect.Position+(contentAnchor*(Vector2.One-sc)+off)*fit,rect.Size*sc);
        if(Onion&&OnionPrevious&&Previous is not null)DrawTextureRect(Previous,Transformed(PreviousScale,PreviousOffset),false,new Color(.3f,.75f,1,OnionAlpha));
        DrawGhosts(false,rect,contentAnchor,fit);
        DrawExtraBackLayers();
        var contentRect=new Rect2(rect.Position+(contentAnchor*(Vector2.One-ContentScale)+ContentOffset)*fit,rect.Size*ContentScale);
        var mainClip=contentRect.Intersection(rect);if(!LitPreviewActive&&mainClip.HasArea())DrawTextureRectRegion(Frame,mainClip,new Rect2((mainClip.Position-contentRect.Position)/contentRect.Size*Frame.GetSize(),mainClip.Size/contentRect.Size*Frame.GetSize()),FrameTint);
        DrawGhosts(true,rect,contentAnchor,fit);
        DrawExtraFrontLayers();
        if(Onion&&OnionNext&&Next is not null)DrawTextureRect(Next,Transformed(NextScale,NextOffset),false,new Color(1,.4f,.3f,OnionAlpha));
        if(ShowMask&&maskTexture is not null)DrawTextureRect(maskTexture,rect,false);
        float scale=rect.Size.X/Frame.GetWidth();
        if(Region is{} roi)DrawRect(new Rect2(rect.Position+roi.Position*scale,roi.Size*scale),new Color("f1c77d"),false,2);
        if(Pivot is{} anchor){Vector2 c=rect.Position+anchor*scale;DrawLine(c-new Vector2(9,0),c+new Vector2(9,0),new Color("79e8dd"),2);DrawLine(c-new Vector2(0,9),c+new Vector2(0,9),new Color("79e8dd"),2);}
        DrawGhostHandle();
    }
    private Vector2 SourcePoint(Vector2 pos){var r=ImageRect;return (pos-r.Position)/(r.Size.X/Frame!.GetWidth());}
    private void Paint(Vector2 point) {
        if(SourceImage is null)return;
        if(Mask is null){Mask=Image.CreateEmpty(SourceImage.GetWidth(),SourceImage.GetHeight(),false,Image.Format.L8);Mask.Fill(Colors.White);}
        int radius=(int)BrushRadius;
        for(int y=Math.Max(0,(int)point.Y-radius);y<Math.Min(Mask.GetHeight(),point.Y+radius);y++)for(int x=Math.Max(0,(int)point.X-radius);x<Math.Min(Mask.GetWidth(),point.X+radius);x++)if(new Vector2(x,y).DistanceTo(point)<=radius){float alpha=Tool=="erase"?0:SourceImage.GetPixel(x,y).A;Mask.SetPixel(x,y,new Color(alpha,alpha,alpha));}
        UpdateMask();
    }
    public override void _GuiInput(InputEvent e) {
        if(Tool=="ghost"){HandleGhostInput(e);return;}
        if(Frame is null)return;
        if(e is InputEventMouseButton b&&b.ButtonIndex==MouseButton.Left) {
            var point=SourcePoint(b.Position);point=point.Clamp(Vector2.Zero,Frame.GetSize()-Vector2.One);
            if(b.Pressed&&ImageRect.HasPoint(b.Position)){
                dragging=true;start=point;lastMouse=b.Position;
                if(Tool=="anchor"){Pivot=point;AnchorChanged?.Invoke(point);}
                if(Tool is "erase" or "restore")Paint(point);
            }else if(!b.Pressed&&dragging){dragging=false;if(Tool=="roi"&&Region is{} roi&&roi.Size.X>=4&&roi.Size.Y>=4)RegionChanged?.Invoke(roi);if(Tool is "erase" or "restore"&&Mask is not null)MaskChanged?.Invoke(Mask);}
            QueueRedraw();AcceptEvent();
        }
        if(e is InputEventMouseMotion move&&dragging){var p=SourcePoint(move.Position).Clamp(Vector2.Zero,Frame.GetSize()-Vector2.One);if(Tool=="move"){var delta=(move.Position-lastMouse)/(ImageRect.Size.X/Frame.GetWidth());lastMouse=move.Position;ContentDragged?.Invoke(delta);}if(Tool=="roi")Region=new Rect2(start.Min(p),(p-start).Abs());if(Tool is "erase" or "restore")Paint(p);QueueRedraw();AcceptEvent();}
    }
}
