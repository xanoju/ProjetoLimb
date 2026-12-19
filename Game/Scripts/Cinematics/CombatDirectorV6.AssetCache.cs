using Godot;
using System.Diagnostics;

public partial class CombatDirectorV6 {
    private readonly Dictionary<string,(long Modified,long Length,Texture2D Texture)> portraitCache=new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,(long Modified,long Length,string Id,string Name)> rosterCache=new(StringComparer.OrdinalIgnoreCase);
    private string[]? cachedArenaBgPaths;
    private string[]? cachedRosterFiles;
    private long cachedRosterTick;
    private static readonly long RosterTtlTicks=Stopwatch.Frequency*2;

    private string[] ArenaBackgroundPaths()=>cachedArenaBgPaths??=Directory.EnumerateFiles(Path.Combine(GameRoot,"Art"),"*.png",SearchOption.AllDirectories)
        .Where(f=>Path.GetFileName(f).Contains("background",StringComparison.OrdinalIgnoreCase))
        .Select(f=>"res://"+Path.GetRelativePath(GameRoot,f).Replace('\\','/'))
        .ToArray();

    private string[] RosterFiles(){
        long now=Stopwatch.GetTimestamp();
        if(cachedRosterFiles is not null&&now-cachedRosterTick<RosterTtlTicks)return cachedRosterFiles;
        cachedRosterTick=now;
        return cachedRosterFiles=Directory.GetFiles(Root,"*.json").Order().ToArray();
    }
    private Texture2D? PortraitTexture(string resource){
        if(!resource.StartsWith("res://",StringComparison.Ordinal))return null;
        string file=ProjectSettings.GlobalizePath(resource);if(!File.Exists(file))return null;
        var info=SpriteSourceMetadata.Read(resource);
        if(portraitCache.TryGetValue(resource,out var cached)&&cached.Modified==info.Modified&&cached.Length==info.Length)return cached.Texture;
        using var image=Image.LoadFromFile(file);
        using var cropped=info.Used.HasArea()?image.GetRegion(info.Used):(Image)image.Duplicate();
        var texture=ImageTexture.CreateFromImage(cropped);portraitCache[resource]=(info.Modified,info.Length,texture);return texture;
    }
    private (string Id,string Name) RosterEntry(string path){
        var info=new FileInfo(path);
        if(rosterCache.TryGetValue(path,out var known)&&known.Modified==info.LastWriteTimeUtc.Ticks&&known.Length==info.Length)return(known.Id,known.Name);
        var doc=CharacterLibrary.Read(Root,Path.GetFileNameWithoutExtension(path));
        string id=S(doc,"id"),name=S(doc,"name");rosterCache[path]=(info.LastWriteTimeUtc.Ticks,info.Length,id,name);return(id,name);
    }
}
