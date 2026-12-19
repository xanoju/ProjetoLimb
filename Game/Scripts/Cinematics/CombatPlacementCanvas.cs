using Godot;
using Threadbound.Presentation;
using System.Text.Json.Nodes;

public partial class CombatPlacementCanvas:Control {
    public CombatCinemaProfile Profile=new(){Enabled=true};public CombatCinematicDirector Preview=new();public bool EditingMeeting,PlayAttacks=true,LoopActions=true,FreezePreview;public bool HudEditing,MosaicPreviewActive,PauseEmbeddedRendering;public float HudBlend;public Rect2? ExternalArenaRect;public string HudOutcome="tie",HudWinner="";public readonly Dictionary<string,string> PreviewAnimationIds=[],DisplayedAnimationIds=[];public bool Playing;public float PreviewSeconds;public Vector2 ProbePlayer,ProbeEnemy;public int Selected;
    public readonly Dictionary<string,(int Skill,int Coin)> CoinChoices=[];
    public float ActionSeconds=>Math.Max(.30f,Profile.MinimumAttackSeconds);
    public event Action<int>? ActorSelected;public event Action? Changed;
    private Texture2D? backdrop; private string? backdropKey;private readonly Dictionary<string,(Texture2D Texture,Rect2 Bounds,Vector2 Origin,float BaseScale,float ScaleX,float ScaleY,float OffX,float OffY)> sprites=[];private bool dragging;
    private readonly Dictionary<string,JsonObject> documents=[];private readonly Dictionary<string,float> idleScales=[];
    private readonly Dictionary<(string CharId,string AnimId),(JsonArray Frames,double DurationSec,Vector2 Origin,float BaseScale)> animMetaCache=[];
    private readonly DynamicTwoTargetCameraDirector tracking=new();private readonly Dictionary<string,CombatActorVisualProfile> framing=[];private float frameDelta,idleRedrawTimer;
    private static readonly Dictionary<string,(long Modified,long Length,Texture2D Texture,Rect2 Bounds)> SharedSpriteCache=new(StringComparer.OrdinalIgnoreCase);
    private static readonly Queue<string> SharedSpriteFifo=new();
    private const int MaxSharedSpriteCache=192;
    public void ResetTracking()=>tracking.Reset();
    public Vector2 HudHead(bool ally){var s=ally?Profile.Ally:Profile.Enemy;var b=ComputeBounds(s,Sprite(s));return offset+new Vector2(b.GetCenter().X,b.Position.Y)*fit;}
    public string ActorDisplayName(bool ally)
    {
        var s = ally ? Profile.Ally : Profile.Enemy;
        if (!documents.ContainsKey(s.Character)) Sprite(s);
        return documents.TryGetValue(s.Character, out var d)
            ? d["name"]?.GetValue<string>() ?? s.Character
            : s.Character;
    }
    public Texture2D? ActorPortrait(bool ally)
    {
        var s = ally ? Profile.Ally : Profile.Enemy;
        if (!documents.ContainsKey(s.Character)) Sprite(s);
        if (documents.TryGetValue(s.Character, out var d))
        {
            try
            {
                string? explicitPortrait = d["portrait"]?.GetValue<string>();
                if (!string.IsNullOrWhiteSpace(explicitPortrait) && IAPunkBattleArt.LoadPortrait(explicitPortrait) is { } pTex)
                    return pTex;
                string idleId = d["idle_animation"]?.GetValue<string>() ?? "idle";
                var idle = d["animations"]?.AsArray().FirstOrDefault(a => a?["id"]?.GetValue<string>() == idleId)
                           ?? d["animations"]?.AsArray().FirstOrDefault();
                string? path = idle?["frames"]?[0]?["sprite"]?.GetValue<string>();
                if (!string.IsNullOrWhiteSpace(path) && IAPunkBattleArt.LoadPortrait(path) is { } iTex)
                    return iTex;
            }
            catch { }
        }
        return Sprite(s)?.Texture;
    }
    public override void _Process(double delta){
        if(!IsVisibleInTree()||PauseEmbeddedRendering)return;
        if(!Playing&&!FreezePreview){
            PreviewSeconds+=(float)delta;
            idleRedrawTimer+=(float)delta;
            if(idleRedrawTimer<1f/12f)return;
            frameDelta=idleRedrawTimer;
            idleRedrawTimer=0f;
            QueueRedraw();
            return;
        }
        idleRedrawTimer=0f;
        frameDelta=FreezePreview?0:(float)delta;
        QueueRedraw();
    }
    private CombatActorVisualProfile Visual(CombatSpawn a){if(framing.TryGetValue(a.Character,out var ready))return ready;if(!documents.ContainsKey(a.Character))Sprite(a);ready=CombatActorVisuals.Prepare(documents[a.Character]);framing[a.Character]=ready;return ready;}
    private float fit;private Vector2 offset,dragOffset;private readonly Dictionary<int,Rect2> hitboxes=[];
    public override void _Ready(){MouseFilter=MouseFilterEnum.Stop;ClipContents=true;Resized+=QueueRedraw;}
    private (Texture2D Texture,Rect2 Bounds,Vector2 Origin,float BaseScale,float ScaleX,float ScaleY,float OffX,float OffY)? Sprite(CombatSpawn spawn){string id=spawn.Character;try{
        if(!documents.TryGetValue(id,out var d)){d=CharacterLibrary.Read(ProjectSettings.GlobalizePath("res://CharacterLibrary"),id).DeepClone().AsObject();CharacterCombatV2.PrepareFallbacks(d,ProjectSettings.GlobalizePath("res://"));documents[id]=d;var idle=d["animations"]!.AsArray().Single(a=>a!["id"]!.GetValue<string>()==d["idle_animation"]!.GetValue<string>())!;using var im=Image.LoadFromFile(ProjectSettings.GlobalizePath(idle["frames"]![0]!["sprite"]!.GetValue<string>()));idleScales[id]=300f/Math.Max(1,im.GetUsedRect().Size.Y);}
        string aid=d["idle_animation"]!.GetValue<string>();double time=PreviewSeconds;
        if(Playing&&Preview.Phase=="Dash")aid=d["animation_roles"]?["dash"]?.GetValue<string>()??d["duel_visuals"]?[(d["duel_actor"]?.GetValue<string>()??"player")+"_dash"]?.GetValue<string>()??aid;
        if(Playing&&PlayAttacks&&Preview.Phase=="Combat"){string actor=spawn==Profile.Ally?"player":"enemy",variant="heads";if(HudEditing){bool loses=HudWinner.Length==0&&(HudOutcome=="defeat"&&actor=="player"||HudOutcome=="victory"&&actor=="enemy");variant=loses?"destroyed":HudWinner.Length==0?"victory":actor=="player"?"heads":"tails";if(HudWinner.Length>0&&HudWinner!=actor)variant="destroyed";}var choice=CoinChoices.GetValueOrDefault(spawn.Id);var coin=d["skills"]?[choice.Skill]?["coins"]?[choice.Coin];aid=coin?[variant]?.GetValue<string>()??(variant=="destroyed"?d["duel_visuals"]?[actor+"_defense"]?.GetValue<string>():null)??(variant=="destroyed"?aid:coin?["heads"]?.GetValue<string>())??aid;PreviewAnimationIds[spawn.Id]=aid;time=LoopActions?PreviewSeconds%ActionSeconds:Math.Min(ActionSeconds,PreviewSeconds);}
        DisplayedAnimationIds[spawn.Id]=aid;
        if(!animMetaCache.TryGetValue((id,aid),out var meta)){
            var a=d["animations"]!.AsArray().Single(a=>a!["id"]!.GetValue<string>()==aid)!;
            var frames=a["frames"]!.AsArray();
            double duration=0;foreach(var f in frames)duration+=f!["duration_ms"]!.GetValue<int>();duration/=1000.0;
            var origin=new Vector2(a["origin"]?[0]?.GetValue<float>()??.5f,a["origin"]?[1]?.GetValue<float>()??.85f);
            float baseScale=(d["duel_actor"] is not null?a["duel_render_scale"]?.GetValue<float>()??idleScales[id]:idleScales[id])*CharacterBodySettings.Read(d).Factor;
            meta=(frames,duration,origin,baseScale);
            animMetaCache[(id,aid)]=meta;
        }
        double at=time%Math.Max(.001,meta.DurationSec);if(Playing&&PlayAttacks&&Preview.Phase=="Combat")at=time/ActionSeconds*meta.DurationSec;else if(Playing&&Preview.Phase=="Dash")at=Preview.DashProgress*meta.DurationSec;int index=0;for(;index<meta.Frames.Count-1;index++){at-=meta.Frames[index]!["duration_ms"]!.GetValue<int>()/1000.0;if(at<0)break;}
        var frameObj=meta.Frames[index]!;var (fsx,fsy)=CharacterAnimationProfile.FrameScale(frameObj);float fox=Math.Clamp((float)CharacterAnimationProfile.Number(frameObj,"offset_x",0),-300f,300f);float foy=Math.Clamp((float)CharacterAnimationProfile.Number(frameObj,"offset_y",0),-300f,300f);
        string path=frameObj["sprite"]!.GetValue<string>(),cache=id+"/"+aid+"/"+index;if(sprites.TryGetValue(cache,out var ready))return ready;var info=SpriteSourceMetadata.Read(path);if(!SharedSpriteCache.TryGetValue(path,out var shared)||shared.Modified!=info.Modified||shared.Length!=info.Length||!GodotObject.IsInstanceValid(shared.Texture)){using var image=Image.LoadFromFile(ProjectSettings.GlobalizePath(path));var used=image.GetUsedRect();shared=(info.Modified,info.Length,ImageTexture.CreateFromImage(image),new(used.Position,used.Size));if(!SharedSpriteCache.ContainsKey(path)){while(SharedSpriteCache.Count>=MaxSharedSpriteCache&&SharedSpriteFifo.TryDequeue(out var oldest))SharedSpriteCache.Remove(oldest);SharedSpriteFifo.Enqueue(path);}SharedSpriteCache[path]=shared;}ready=(shared.Texture,shared.Bounds,meta.Origin,meta.BaseScale,fsx,fsy,fox,foy);sprites[cache]=ready;return ready;
    }catch{return null;}}
    private Vector2 GroundRoot(CombatSpawn a)=>Playing&&a==Profile.Ally?new(Preview.PlayerX,Preview.PlayerY):Playing&&a==Profile.Enemy?new(Preview.EnemyX,Preview.EnemyY):new(a.X,a.Y);
    private Vector2 Root(CombatSpawn a)=>GroundRoot(a)+(Playing&&a==Profile.Ally?ProbePlayer:Playing&&a==Profile.Enemy?ProbeEnemy:Vector2.Zero);
    private Vector2 RenderRoot(CombatSpawn a){var b=Visual(a).Body;return Root(a)+new Vector2((a.FaceRight?1:-1)*(b.OffsetX-b.FootX),b.OffsetY-b.FootY)*b.Factor*a.Scale;}
    private Rect2 ComputeBounds(CombatSpawn a,(Texture2D Texture,Rect2 Bounds,Vector2 Origin,float BaseScale,float ScaleX,float ScaleY,float OffX,float OffY)? sprite){var at=RenderRoot(a);if(sprite is not{} s)return new(at-new Vector2(40,150),new Vector2(80,150));float scaleX=s.BaseScale*a.Scale*s.ScaleX,scaleY=s.BaseScale*a.Scale*s.ScaleY;float left=a.FaceRight?(s.Bounds.Position.X-s.Texture.GetWidth()*s.Origin.X)*scaleX+s.OffX:(s.Texture.GetWidth()*s.Origin.X-s.Bounds.End.X)*scaleX-s.OffX;return new(at+new Vector2(left,(s.Bounds.Position.Y-s.Texture.GetHeight()*s.Origin.Y)*scaleY+s.OffY),new(s.Bounds.Size.X*scaleX,s.Bounds.Size.Y*scaleY));}
    public override void _Draw(){
        DrawRect(new Rect2(Vector2.Zero,Size),new Color("0b1018"));float mapWidth=Profile.ArenaRight-Profile.ArenaLeft,mapHeight=Profile.ArenaBottom-Profile.ArenaTop;
        fit=Math.Min(Size.X/mapWidth,Size.Y/mapHeight);offset=(Size-new Vector2(mapWidth,mapHeight)*fit)/2-new Vector2(Profile.ArenaLeft,Profile.ArenaTop)*fit;
        if(Playing&&Profile.Enabled){
            if(Profile.DynamicCamera.Enabled){CameraTarget Target(CombatSpawn a){var at=Root(a);var area=Visual(a).Area;if(HudEditing||MosaicPreviewActive)area=new(area.Left,area.Top-165*HudBlend,area.Right,area.Bottom);return new(at.X,at.Y,CombatActorVisuals.Scaled(area,a.Scale,!a.FaceRight));}float baseFit=MosaicPreviewActive&&ExternalArenaRect is{Size.X:>1} extRect?extRect.Size.X/1440:HudEditing?Size.X/1440:Math.Min(Size.X/1440,Size.Y/468);float viewportHeight=MosaicPreviewActive&&ExternalArenaRect is{Size.Y:>1} extRect2?extRect2.Size.Y/Math.Max(.001f,baseFit):HudEditing?Size.Y*(1-Profile.CinematicHud.TopHeight-Profile.CinematicHud.BottomHeight)/Math.Max(.001f,baseFit):468;var dc=Profile.DynamicCamera;var settings=dc;if((HudEditing||MosaicPreviewActive)&&Math.Abs(Profile.CinematicHud.CameraIntensity-1)>.0001){settings=new DynamicCameraSettings{Enabled=dc.Enabled,MinZoom=dc.MinZoom,MaxZoom=Math.Max(dc.MinZoom,Math.Min(4,dc.MaxZoom*Profile.CinematicHud.CameraIntensity)),ApproachSpeed=dc.ApproachSpeed,RetreatSpeed=dc.RetreatSpeed,PositionSmoothing=dc.PositionSmoothing,ZoomSmoothing=dc.ZoomSmoothing,ResponseSeconds=dc.ResponseSeconds,ZoomTolerance=dc.ZoomTolerance,MarginX=dc.MarginX,MarginY=dc.MarginY};}var camera=tracking.Follow(Target(Profile.Ally),Target(Profile.Enemy),settings,Profile.ArenaBounds,1440,viewportHeight,frameDelta,Profile.OffsetX,Profile.OffsetY);fit=baseFit*camera.Zoom;var center=MosaicPreviewActive&&ExternalArenaRect is{Size.Y:>1} extRect3?extRect3.GetCenter():HudEditing?new Vector2(Size.X/2,Size.Y*Profile.CinematicHud.TopHeight+viewportHeight*baseFit/2):Size/2;offset=center-new Vector2(camera.X,camera.Y)*fit;}
            else{var spriteA=Sprite(Profile.Ally);var spriteB=Sprite(Profile.Enemy);var bounds=ComputeBounds(Profile.Ally,spriteA).Merge(ComputeBounds(Profile.Enemy,spriteB));var camera=CombatCinemaCamera.Fit(bounds.Position.X,bounds.Position.Y,bounds.End.X,bounds.End.Y,Profile,Preview.Blend);fit=Math.Min(Size.X/1440,Size.Y/660)*camera.Zoom;offset=Size/2-new Vector2(camera.X,camera.Y)*fit;}
        }
        DrawSetTransform(offset,0,Vector2.One*fit);
        if (backdropKey != Profile.Background)
        {
            backdropKey = Profile.Background;
            backdrop = IAPunkArt.Arena(Profile.Background);
        }
        if (backdrop is not null)
            DrawTextureRect(backdrop, new Rect2(Profile.ArenaLeft, Profile.ArenaTop, mapWidth, mapHeight),
                false, IAPunkArt.IsArena(backdrop) ? Colors.White : new Color(.7f,.7f,.75f));
        bool hideGuides = HudEditing || MosaicPreviewActive;
        if(Profile.Snap&&!hideGuides){float safeFit=Math.Max(.001f,fit);float visLeft=Math.Max(Profile.ArenaLeft,-offset.X/safeFit),visRight=Math.Min(Profile.ArenaRight,(Size.X-offset.X)/safeFit);float visTop=Math.Max(Profile.ArenaTop,-offset.Y/safeFit),visBottom=Math.Min(Profile.ArenaBottom,(Size.Y-offset.Y)/safeFit);float gridStep=Math.Max(8f,Profile.Grid);while(gridStep*safeFit<10f)gridStep*=2f;if(visRight>visLeft&&visBottom>visTop){float startX=MathF.Floor((visLeft-Profile.ArenaLeft)/gridStep)*gridStep+Profile.ArenaLeft;float startY=MathF.Floor((visTop-Profile.ArenaTop)/gridStep)*gridStep+Profile.ArenaTop;for(float x=startX;x<=visRight;x+=gridStep)DrawLine(new(x,visTop),new(x,visBottom),new Color(1,1,1,.08f));for(float y=startY;y<=visBottom;y+=gridStep)DrawLine(new(visLeft,y),new(visRight,y),new Color(1,1,1,.08f));}}
        foreach(var a in Profile.Actors){var at=Root(a);var ground=GroundRoot(a);var shadow=FighterShadowLayout.Place(at.X+(a.FaceRight?1:-1)*Visual(a).Body.OffsetX*Visual(a).Body.Factor*a.Scale,ground.Y,a.Scale*Visual(a).Body.Factor,Visual(a).Shadow,Profile.Shadows);if(!shadow.Visible)continue;DrawSetTransform(offset+new Vector2(shadow.X,shadow.GroundY)*fit,0,new Vector2(shadow.Width/2,shadow.Height/2)*fit);DrawCircle(Vector2.Zero,1,new Color(0,0,0,shadow.Opacity));}DrawSetTransform(offset,0,Vector2.One*fit);
        hitboxes.Clear();for(int i=0;i<Profile.Actors.Count;i++){
            var a=Profile.Actors[i];Vector2 at=Root(a);
            var sprite=Sprite(a);var color=a.Team=="Ally"?new Color("dfbf7d"):new Color("d97c7c");
            if(sprite is{} s){float scaleX=s.BaseScale*a.Scale*s.ScaleX,scaleY=s.BaseScale*a.Scale*s.ScaleY;DrawSetTransform(offset+(RenderRoot(a)+new Vector2(a.FaceRight?s.OffX:-s.OffX,s.OffY))*fit,0,new Vector2(a.FaceRight?fit:-fit,fit));var texSize=s.Texture.GetSize();var scaledSize=new Vector2(texSize.X*scaleX,texSize.Y*scaleY);DrawTextureRect(s.Texture,new Rect2(-scaledSize*s.Origin,scaledSize),false);DrawSetTransform(offset,0,Vector2.One*fit);hitboxes[i]=ComputeBounds(a,sprite);}
            else{hitboxes[i]=new Rect2(at-new Vector2(40,150),new Vector2(80,150));DrawRect(hitboxes[i],new Color(color,.5f));}
            if(!hideGuides){DrawCircle(at,8,color);DrawLine(at,at+new Vector2(a.FaceRight?60:-60,0),color,3);if(i==Selected)DrawRect(hitboxes[i].Grow(6),color,false,3);DrawString(ThemeDB.FallbackFont,at+new Vector2(-80,28),a.Team+" · "+a.Character,HorizontalAlignment.Left,250,18,color);}
        }
        if(!hideGuides){DrawLine(new(Profile.MeetingX-25,Profile.MeetingY),new(Profile.MeetingX+25,Profile.MeetingY),Colors.Cyan,2);DrawLine(new(Profile.MeetingX,Profile.MeetingY-25),new(Profile.MeetingX,Profile.MeetingY+25),Colors.Cyan,2);}DrawSetTransform(Vector2.Zero);if(Playing&&Profile.DynamicCamera.Enabled&&!hideGuides){float baseFit=Math.Min(Size.X/1440,Size.Y/468),bar=(Size.Y-468*baseFit)/2;if(bar>0){DrawRect(new Rect2(0,0,Size.X,bar),new Color("0b1018"));DrawRect(new Rect2(0,Size.Y-bar,Size.X,bar),new Color("0b1018"));}}
    }
    public override void _GuiInput(InputEvent e){if(Playing)return;if(EditingMeeting){if(e is InputEventMouseButton mb&&mb.ButtonIndex==MouseButton.Left){dragging=mb.Pressed;if(dragging)MoveMeeting(mb.Position);AcceptEvent();}else if(e is InputEventMouseMotion mm&&dragging){MoveMeeting(mm.Position);AcceptEvent();}return;}if(e is InputEventMouseButton b&&b.ButtonIndex==MouseButton.Left){if(b.Pressed){var point=(b.Position-offset)/Math.Max(.001f,fit);foreach(int i in hitboxes.Keys.Reverse())if(hitboxes[i].Grow(12).HasPoint(point)){Selected=i;dragging=true;dragOffset=Root(Profile.Actors[i])-point;ActorSelected?.Invoke(i);break;}}else dragging=false;AcceptEvent();QueueRedraw();}if(e is InputEventMouseMotion m&&dragging){var p=(m.Position-offset)/Math.Max(.001f,fit)+dragOffset;var a=Profile.Actors[Selected];a.X=CombatMapGrid.Position(p.X,Profile.Grid,Profile.Snap,Profile.ArenaLeft+50,Profile.ArenaRight-50);a.Y=CombatMapGrid.Position(p.Y,Profile.Grid,Profile.Snap,300,590);Changed?.Invoke();QueueRedraw();AcceptEvent();}}
    private void MoveMeeting(Vector2 point){var world=(point-offset)/Math.Max(.001f,fit);Profile.MeetingX=CombatMapGrid.Position(world.X,Profile.Grid,Profile.Snap,Profile.ArenaLeft+150,Profile.ArenaRight-150);Profile.MeetingY=CombatMapGrid.Position(world.Y,Profile.Grid,Profile.Snap,300,590);Changed?.Invoke();QueueRedraw();}
    internal void AuditMeeting(Vector2 world){var point=world*fit+offset;_GuiInput(new InputEventMouseButton{Position=point,ButtonIndex=MouseButton.Left,Pressed=true});_GuiInput(new InputEventMouseMotion{Position=point,ButtonMask=MouseButtonMask.Left});_GuiInput(new InputEventMouseButton{Position=point,ButtonIndex=MouseButton.Left,Pressed=false});}
    internal void AuditDrag(int index,Vector2 destination){var from=hitboxes[index].GetCenter()*fit+offset;_GuiInput(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=true,Position=from});var to=(destination-dragOffset)*fit+offset;_GuiInput(new InputEventMouseMotion{Position=to});_GuiInput(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=false,Position=to});}
}
