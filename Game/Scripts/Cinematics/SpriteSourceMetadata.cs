using Godot;

// Small CPU metadata only: no Image/Texture is retained globally. A changed PNG
// invalidates its entry automatically, including imports from the sprite editor.
public readonly record struct SpriteSourceInfo(int Width,int Height,Rect2I Used,long Modified,long Length,float FootPivotX=.5f,Rect2I SolidUsed=default,Rect2I FootUsed=default);
public static class SpriteSourceMetadata {
    private static readonly Dictionary<string,(SpriteSourceInfo Info,long CheckedTick)> entries=new(StringComparer.OrdinalIgnoreCase);
    private static readonly long StatTtlTicks = System.Diagnostics.Stopwatch.Frequency / 2;
    public static long Decodes {get;private set;}
    public static long Hits {get;private set;}
    private static (Rect2I Solid,float FootPivotX,Rect2I FootUsed) ComputeSolidMetrics(Image image,Rect2I used){
        if(!used.HasArea())return (used,.5f,used);
        int minX=int.MaxValue,minY=int.MaxValue,maxX=-1,maxY=-1;
        for(int y=used.Position.Y;y<used.End.Y;y++){
            for(int x=used.Position.X;x<used.End.X;x++){
                if(image.GetPixel(x,y).A<0.16f)continue;
                if(x<minX)minX=x;if(x>maxX)maxX=x;
                if(y<minY)minY=y;if(y>maxY)maxY=y;
            }
        }
        var solid=maxX>=minX&&maxY>=minY?new Rect2I(minX,minY,maxX-minX+1,maxY-minY+1):used;
        int bootBandTop=solid.End.Y-Math.Max(4,(int)MathF.Ceiling(solid.Size.Y*.12f));
        int fMinX=int.MaxValue,fMinY=int.MaxValue,fMaxX=-1,fMaxY=-1;
        for(int y=bootBandTop;y<solid.End.Y;y++){
            for(int x=solid.Position.X;x<solid.End.X;x++){
                if(image.GetPixel(x,y).A<0.30f)continue;
                if(x<fMinX)fMinX=x;if(x>fMaxX)fMaxX=x;
                if(y<fMinY)fMinY=y;if(y>fMaxY)fMaxY=y;
            }
        }
        var footUsed=fMaxX>=fMinX&&fMaxY>=fMinY
            ?new Rect2I(fMinX,fMinY,fMaxX-fMinX+1,fMaxY-fMinY+1)
            :new Rect2I(solid.Position.X,bootBandTop,solid.Size.X,Math.Max(1,solid.End.Y-bootBandTop));
        int footTop=solid.End.Y-Math.Max(1,(int)(solid.Size.Y*.18f));
        double footSum=0,massSum=0;int footCount=0,massCount=0;
        for(int y=solid.Position.Y;y<solid.End.Y;y+=2){
            bool inFoot=y>=footTop;
            for(int x=solid.Position.X;x<solid.End.X;x+=2){
                float a=image.GetPixel(x,y).A;
                if(a<0.16f)continue;
                massSum+=x;massCount++;
                if(inFoot&&a>=.45f){footSum+=x;footCount++;}
            }
        }
        double center=footCount>=10?footSum/footCount:massCount>0?massSum/massCount:solid.Position.X+solid.Size.X*.5;
        float footPivotX=Math.Clamp((float)((center-solid.Position.X)/Math.Max(1,solid.Size.X)),.15f,.85f);
        return (solid,footPivotX,footUsed);
    }
    // Read on the main thread, Prime from the battle loading screen's workers.
    private static readonly object gate=new();
    public static string FullPath(string resource)=>resource.StartsWith("res://",StringComparison.Ordinal)?ProjectSettings.GlobalizePath(resource):Path.GetFullPath(resource);
    public static SpriteSourceInfo Read(string resource) {
        string path=FullPath(resource);
        long now=System.Diagnostics.Stopwatch.GetTimestamp();
        (SpriteSourceInfo Info,long CheckedTick) known;bool found;
        lock(gate){found=entries.TryGetValue(path,out known);}
        if(found&&now-known.CheckedTick<StatTtlTicks){Hits++;return known.Info;}
        var file=new FileInfo(path);
        if(!file.Exists){lock(gate)entries.Remove(path);throw new FileNotFoundException("Sprite ausente.",path);}
        long modified=file.LastWriteTimeUtc.Ticks,length=file.Length;
        if(known.Info.Width>0&&known.Info.Modified==modified&&known.Info.Length==length){lock(gate)entries[path]=(known.Info,now);Hits++;return known.Info;}
        using var image=Image.LoadFromFile(path);
        if(image.IsEmpty())throw new InvalidDataException("Não foi possível decodificar o sprite: "+resource);
        var value=Analyze(image,modified,length);
        lock(gate)entries[path]=(value,now);Decodes++;return value;
    }
    /// <summary>Pure analysis of an already decoded image (safe on worker threads).</summary>
    public static SpriteSourceInfo Analyze(Image image,long modified,long length){
        var used=image.GetUsedRect();
        var (solid,footPivotX,footUsed)=ComputeSolidMetrics(image,used);
        return new SpriteSourceInfo(image.GetWidth(),image.GetHeight(),used,modified,length,footPivotX,solid,footUsed);
    }
    /// <summary>Stores metadata computed elsewhere (the loading screen) so the duel never decodes this PNG again.</summary>
    public static void Prime(string resource,SpriteSourceInfo info){
        lock(gate)entries[FullPath(resource)]=(info,System.Diagnostics.Stopwatch.GetTimestamp());
    }
}
