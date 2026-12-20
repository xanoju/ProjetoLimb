using Godot;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public partial class DuelView {
    private sealed record EditorRenderedVisual(ulong Frame,ulong Milliseconds,string Coin,string Key,int SpriteFrame,string Sprite);
    private readonly List<EditorRenderedVisual> editorRenderedVisuals=[];
    private void RecordEditorVisual(string key,int index){RecordV2Visual(key,index);if(!(OS.GetCmdlineUserArgs().Contains("--editor-runtime-audit")||OS.GetCmdlineUserArgs().Contains("--shared-authoring-audit")||OS.GetCmdlineUserArgs().Contains("--duel-expedition-audit"))||activeStep?.Section!="Attack"||activeStep.Actor!="player"||activeStep.Coin is null||!(editorCharacter is not null&&key.StartsWith("player/",StringComparison.Ordinal)))return;
        ulong f=Engine.GetProcessFrames();if(editorRenderedVisuals.LastOrDefault() is{} last&&last.Frame==f&&last.Key==key)return;editorRenderedVisuals.Add(new(f,Time.GetTicksMsec(),activeStep.Coin.CoinId,key,index,editorVisuals![key]["frames"]![index]!["sprite"]!.GetValue<string>()));}
    private readonly bool sampleMovie = OS.GetCmdlineUserArgs().Contains("--v5-sample");
    private readonly List<object> sampledSprites = [];
    private void RecordRenderedSample(string key,int index){
        CaptureSpriteProbe(key,index);
        if (!sampleMovie || !Busy || displayed.Round != 1) return;
        sampledSprites.Add(new {frame=Engine.GetProcessFrames(),key,index,phase=cinema.Phase,section=activeStep?.Section,path=editorVisuals![key]["frames"]![index]!["sprite"]!.GetValue<string>()});
    }
    private Button specialButton=null!;
    private void UpdateSpecialCaption(){specialButton.Text=displayed.Player.SpecialCharges>=7?$"4 · INVOCAR ANJO · {displayed.Player.SpecialCharges} CARGAS":$"ESPECIAL · {displayed.Player.SpecialCharges}/7 CARAS";}
    private readonly Dictionary<string,Texture2D[]> videoClips=new();
    private readonly Dictionary<Texture2D,ActorVisualDefinition> videoGeometry=new();
    public int AuthoredFrameAudioPlayCount { get; private set; }
    private readonly Dictionary<string,(int Epoch,string ActionId,string Key,int Index)> lastFrameAudio=new();
    private readonly HashSet<(int Epoch,string ActionId,string Actor,string Key,int Index)> firedSecondaryImpacts=[];
    private string CurrentPlaybackActionId()=>SharedExchange is{} ex?$"clash/{ex.Begin.Exchange}":activeStep is not null?$"{activeStep.Actor}/{activeStep.Section}/{activeStep.Coin?.CoinId??activeStep.Clip}":"";
    private static string ResolveFrameSoundCue(JsonNode? frame,string phase){
        string cue=CharacterAnimationProfile.FrameSound(frame,phase);
        return cue.Length>0?cue:CharacterAnimationProfile.FrameSound(frame,"any");
    }
    private static bool IsSkillCardAudioKey(string key)=>key.Contains('/',StringComparison.Ordinal)&&!key.Contains("/transform/",StringComparison.Ordinal);
    private void TriggerFrameAudioCue(string key,int index,double progress=0){
        if(!Busy||!IsSkillCardAudioKey(key))return;
        string actor=key.StartsWith("enemy",StringComparison.Ordinal)?"enemy":"player";
        if(key.StartsWith(actor+"/defense/",StringComparison.Ordinal)){
            string[] parts=key.Split('/');
            string defSkill=parts.Length>=3?parts[2]:"";
            string activeSkill=SharedExchange is{} ex&&ex.Rolls.Any(r=>r.Actor==actor)
                ?ex.Action(actor).Coin.Skill
                :ResolveDefenderSkillId(actor);
            if(activeSkill.Length>0&&defSkill.Length>0&&!string.Equals(defSkill,activeSkill,StringComparison.Ordinal))return;
        }
        bool isDamagePhase=SharedExchange is null&&activeStep?.Section is "Attack" or "Finisher";
        bool isClashPhase=SharedExchange is not null||activeStep?.Section is "Clash" or "SimultaneousClash";
        string audioKey=key;
        int audioIndex=index;
        if(isDamagePhase&&activeStep?.Actor==actor&&activeStep.Coin is{} atkCoin&&editorVisuals is not null){
            string victoryKey=DuelVisualLibrary.VictoryKey(actor,activeStep.Skill,atkCoin.OriginalIndex);
            if(editorVisuals.TryGetValue(victoryKey,out var vAnim)&&vAnim["frames"] is JsonArray vfs&&vfs.Count>0){
                audioKey=victoryKey;
                audioIndex=videoClips.ContainsKey(victoryKey)
                    ?VideoPlan(victoryKey).FrameAtFraction(progress)
                    :Math.Clamp((int)Math.Floor(Math.Clamp(progress,0.0,0.999999)*vfs.Count),0,vfs.Count-1);
            }
        }
        string actionId=CurrentPlaybackActionId();
        bool sameClip=lastFrameAudio.TryGetValue(actor,out var prev)&&prev.Epoch==presentationEpoch&&prev.ActionId==actionId&&prev.Key==audioKey;
        if(sameClip&&prev.Index==audioIndex)return;
        int scanStart=sameClip&&prev.Index>=0&&prev.Index<audioIndex?prev.Index+1:audioIndex;
        lastFrameAudio[actor]=(presentationEpoch,actionId,audioKey,audioIndex);
        if(Muted||suppressAnimationSound||IsToolPreview||!IsInstanceValid(frameAudioPlayer))return;
        if(editorVisuals is null||!editorVisuals.TryGetValue(audioKey,out var anim))return;
        if(anim["frames"] is not JsonArray fs||audioIndex<0||audioIndex>=fs.Count)return;
        string phase=isDamagePhase?"damage":isClashPhase?"clash":"any";
        for(int fi=Math.Max(0,scanStart);fi<=audioIndex;fi++){
            string cue=ResolveFrameSoundCue(fs[fi],phase);
            if(string.IsNullOrWhiteSpace(cue))continue;
            if(MotionSoundSynth.Resolve(cue) is{} stream){
                var playerNode=frameAudioPool.FirstOrDefault(p=>IsInstanceValid(p)&&!p.Playing)??frameAudioPool[(frameAudioCursor++)%Math.Max(1,frameAudioPool.Count)];
                if(IsInstanceValid(playerNode)){playerNode.Stream=stream;playerNode.VolumeDb=-6;playerNode.Play();AuthoredFrameAudioPlayCount++;}
            }
        }
    }
    private void TriggerFrameImpactCue(string key,int index){
        if(!Busy||IsToolPreview)return;
        bool inClash=SharedExchange is not null;
        bool inAttack=activeStep?.Section is "Attack" or "Finisher";
        string actor=key.StartsWith("enemy",StringComparison.Ordinal)?"enemy":"player";
        bool inPassive=activeStep?.Clip=="@passive"&&activeStep.Actor==actor;
        if(!inClash&&!inAttack&&!inPassive)return;
        if(!inClash&&activeStep?.Actor!=actor)return;
        if(editorVisuals is null||!editorVisuals.TryGetValue(key,out var anim))return;
        if(anim["frames"] is not JsonArray fs||index<0||index>=fs.Count)return;
        if(CharacterAnimationProfile.IsPrepFrame(fs[index])||fs[index]?["contacts"]?["offense"] is null)return;
        var impacts=CharacterAnimationProfile.ImpactFrames(anim);
        if(impacts.Count<=1||!impacts.Contains(index))return;
        int primary=VideoPlan(key).ImpactFrame;
        if(index==primary)return;
        string actionId=CurrentPlaybackActionId();
        if(!firedSecondaryImpacts.Add((presentationEpoch,actionId,actor,key,index)))return;
        if(CinemaEnabled)cinema.Impact();
        impactTime=clock;
        bool isTie=inClash&&string.IsNullOrEmpty(SharedExchange?.Result.Actor);
        bool attackerIsPlayer=actor=="player";
        Callable.From(()=>{
            if(!IsInstanceValid(this)||!Busy)return;
            clashDirector?.TriggerSecondaryImpact(inClash,attackerIsPlayer,ComputeClashScreenPoint(inClash,attackerIsPlayer,isTie),ReducedMotion);
            SpawnYellowCollisionVfx(inClash,attackerIsPlayer,isTie,heavy:!inClash);
        }).CallDeferred();
    }
    private sealed record PreparedSpriteFrame(SpriteSourceInfo Source,Texture2D Texture);
    // Owned by this DuelView. Crop/flip pixels are independent of pivot, timing,
    // scale and coin face, so editing those settings reuses the same GPU image.
    private readonly Dictionary<string,PreparedSpriteFrame> preparedSpriteFrames=new(StringComparer.OrdinalIgnoreCase);
    private PreparedSpriteFrame PreparedFrame(string path,bool flip){
        var source=SpriteSourceMetadata.Read(path);string key=(flip?"flip:":"normal:")+path;
        if(preparedSpriteFrames.TryGetValue(key,out var cached)&&cached.Source==source&&GodotObject.IsInstanceValid(cached.Texture))return cached;
        // Preloaded by the battle loading screen (CharacterLibrary/Loading/<id>.json); disk is the fallback.
        if(Threadbound.Loading.SpriteMemoryCache.Cropped(path,source) is{} preloaded){
            if(!flip)return preparedSpriteFrames[key]=new(source,ImageTexture.CreateFromImage(preloaded));
            using var mirrored=(Image)preloaded.Duplicate();mirrored.FlipX();
            return preparedSpriteFrames[key]=new(source,ImageTexture.CreateFromImage(mirrored));
        }
        using var image=Image.LoadFromFile(ProjectSettings.GlobalizePath(path));
        var rect=source.Used.HasArea()?source.Used:new Rect2I(0,0,source.Width,source.Height);
        using var cropped=image.GetRegion(rect);if(flip)cropped.FlipX();
        return preparedSpriteFrames[key]=new(source,ImageTexture.CreateFromImage(cropped));
    }
    private readonly Dictionary<string,int> videoContacts=new() {
        ["player_dash"]=10,["enemy_dash"]=11,["player_attack1"]=15,["player_attack2"]=11,
        ["enemy_attack1"]=15,["enemy_attack2"]=15,["enemy_special"]=15,["angel_lance"]=12
    };
    private string VisualCoinKey(CoinAnimationSelection coin)=>coin.Variant=="victory"?DuelVisualLibrary.VictoryKey(coin.Actor,coin.Skill,coin.OriginalIndex):coin.Variant is "destroyed" or "defeat"?DuelVisualLibrary.DestroyedKey(coin.Actor,coin.Skill,coin.OriginalIndex):DuelVisualLibrary.CoinKey(coin.Actor,coin.Skill,coin.OriginalIndex,coin.Heads);
    private string SelectedSkillId(int index)=>Session?.IsV2==true?V2Hand()[index].SkillId:index==3?catalog.Player.SpecialSkill!:catalog.Player.Skills[cardPage*3+index];
    private readonly Dictionary<string,int> videoStarts=new(){["player_attack1"]=12,["player_attack2"]=6,["enemy_attack1"]=12,["enemy_attack2"]=10};
    private void LoadVideoClips(){
        var data=editorCharacter is not null&&enemyCharacter is not null&&catalog.Policy=="threadbound-v2"
            ?new Dictionary<string,JsonObject>()
            :DuelVisualLibrary.Load(ProjectSettings.GlobalizePath("res://"));
        if(editorCharacter is not null)EditorDuelCatalog.Bind(editorCharacter,catalog,data,"player",message=>GD.PushWarning(message));if(enemyCharacter is not null)EditorDuelCatalog.Bind(enemyCharacter,catalog,data,"enemy",message=>GD.PushWarning(message));if(editorCharacter is not null)ChoreographyBindings.RegisterVisuals(CinematicOverride??new(),editorCharacter,data,"player");if(enemyCharacter is not null)ChoreographyBindings.RegisterVisuals(CinematicOverride??new(),enemyCharacter,data,"enemy");editorVisuals=data;
        float? editorScale=null,editorCanvasH=null;
        if(editorCharacter is not null&&(editorCharacter["duel_actor"] is null||catalog.Policy=="threadbound-v2")){
            var idleMeta=SpriteSourceMetadata.Read(data["player_idle"]["frames"]![0]!["sprite"]!.GetValue<string>());
            var idleSolid=idleMeta.SolidUsed.HasArea()?idleMeta.SolidUsed:idleMeta.Used;
            editorScale=300f/Math.Max(1,idleSolid.Size.Y);editorCanvasH=Math.Max(1,idleMeta.Height);
        }
        float? enemyScale=null,enemyCanvasH=null;
        if(enemyCharacter is not null&&(enemyCharacter["duel_actor"] is null||catalog.Policy=="threadbound-v2")){
            var idleMeta=SpriteSourceMetadata.Read(data["enemy_idle"]["frames"]![0]!["sprite"]!.GetValue<string>());
            var idleSolid=idleMeta.SolidUsed.HasArea()?idleMeta.SolidUsed:idleMeta.Used;
            enemyScale=300f/Math.Max(1,idleSolid.Size.Y);enemyCanvasH=Math.Max(1,idleMeta.Height);
        }
        var loaded=new Dictionary<string,Texture2D[]>();
        foreach(var pair in data){
            bool flip=pair.Key.StartsWith("enemy");
            bool isDashClip=pair.Key is "player_dash" or "enemy_dash";
            bool isIdleClip=pair.Key is "player_idle" or "enemy_idle";
            videoContacts[pair.Key]=pair.Value["impact_frame"]?.GetValue<int>() is int impact&&impact>=0?impact:(pair.Value["frames"]!.AsArray().Count-1)/2;
            videoStarts[pair.Key]=pair.Value["start_frame"]?.GetValue<int>()??0;
            string cache=(isDashClip?"dash:":(flip?"enemy:":"player:"))+string.Join('|',pair.Value["frames"]!.AsArray().Select(f=>f!["sprite"]!.GetValue<string>()+f["clip_origin"]?.ToJsonString()+f["clip_render_scale"]?.ToJsonString()+f["clip_id"]?.ToString()+f["scale"]?.ToJsonString()+f["scale_x"]?.ToJsonString()+f["scale_y"]?.ToJsonString()+f["offset_x"]?.ToJsonString()+f["offset_y"]?.ToJsonString()))+pair.Value["origin"]?.ToJsonString()+pair.Value["duel_render_scale"]?.ToJsonString();
            if(loaded.TryGetValue(cache,out var existing)){videoClips[pair.Key]=existing;continue;}
            var images=pair.Value["frames"]!.AsArray().Select(n=>PreparedFrame(n!["sprite"]!.GetValue<string>(),flip)).ToArray();
            var bounds=images.Select(im=>{var b=im.Source.Used;return b.HasArea()?b:new Rect2I(0,0,im.Source.Width,im.Source.Height);}).ToArray();
            // Keep source masks and renders intact. Crop transparent padding only
            // in GPU textures, retaining the original foot anchor for every frame.
            int neutral=pair.Key=="angel_appear"?images.Length-1:0;
            float scale=Math.Min(300f/Math.Max(1,bounds[neutral].Size.Y),Math.Min(470f/bounds.Max(b=>Math.Max(1,b.Size.X)),340f/bounds.Max(b=>Math.Max(1,b.Size.Y))));
            scale=pair.Value["duel_render_scale"]?.GetValue<float>()??scale;
            if(editorScale.HasValue&&pair.Key.StartsWith("player",StringComparison.Ordinal))scale=editorScale.Value;if(enemyScale.HasValue&&pair.Key.StartsWith("enemy",StringComparison.Ordinal))scale=enemyScale.Value;
            var segmentScales=new Dictionary<string,float>();
            foreach(var group in pair.Value["frames"]!.AsArray().Select((f,i)=>(Frame:f!,Index:i)).Where(f=>f.Frame["clip_id"] is not null).GroupBy(f=>f.Frame["clip_id"]!.ToString())){
                var bb=group.Select(f=>bounds[f.Index]).ToArray();segmentScales[group.Key]=(float)EditorDuelCatalog.Number(group.First().Frame,"clip_render_scale",Math.Min(300f/Math.Max(1,bb[0].Size.Y),Math.Min(470f/bb.Max(b=>Math.Max(1,b.Size.X)),340f/bb.Max(b=>Math.Max(1,b.Size.Y)))));
            }
            float? actorScale=flip?enemyScale:editorScale;
            videoClips[pair.Key]=BuildClipTextures(pair.Value,images,bounds,actorScale,scale,1f,flip,isDashClip,isIdleClip,segmentScales);
            loaded[cache]=videoClips[pair.Key];
        }
        PrepareCinematicActors();
        var adjusted=new HashSet<Texture2D>();foreach(var pair in videoClips){float factor=cinematicActors[pair.Key.StartsWith("enemy",StringComparison.Ordinal)?"enemy":"player"].Body.Factor;foreach(var texture in pair.Value)if(adjusted.Add(texture)){var g=videoGeometry[texture];videoGeometry[texture]=new(){Height=g.Height*factor,PivotX=g.PivotX,PivotY=g.PivotY,Clearance=g.Clearance,ScaleX=g.ScaleX,ScaleY=g.ScaleY};}}
    }
    private Texture2D[] BuildClipTextures(
        JsonObject anim,
        PreparedSpriteFrame[] images,
        Rect2I[] bounds,
        float? actorScale,
        float fallbackScale,
        float bodyFactor,
        bool flip,
        bool isDashClip,
        bool isIdleClip,
        IReadOnlyDictionary<string,float>? segmentScales=null){
        var baseSource=images[0].Source;
        var baseRect=bounds[0];
        var baseSolid=baseSource.SolidUsed.HasArea()?baseSource.SolidUsed:baseRect;
        float baseSolidCenterRawX=baseSolid.Position.X+baseSolid.Size.X*0.5f;
        return images.Select((im,i)=>{
            var rect=bounds[i];var frame=anim["frames"]![i]!;var origin=CharacterAnimationProfile.Origin(anim,frame);float ox=(float)origin.X,oy=(float)origin.Y;
            var (userScaleX,userScaleY)=CharacterAnimationProfile.FrameScale(frame);
            float userOffX=Math.Clamp((float)CharacterAnimationProfile.Number(frame,"offset_x",0.0),-300f,300f);
            float userOffY=Math.Clamp((float)CharacterAnimationProfile.Number(frame,"offset_y",0.0),-300f,300f);
            bool lockIdleAnchor=actorScale.HasValue&&isIdleClip&&im.Source.Width==baseSource.Width&&im.Source.Height==baseSource.Height;
            var solid=im.Source.SolidUsed.HasArea()?im.Source.SolidUsed:rect;
            float solidCenterRawX=lockIdleAnchor?baseSolidCenterRawX:(solid.Position.X+solid.Size.X*0.5f);
            float solidCenterNorm=(solidCenterRawX-rect.Position.X)/Math.Max(1f,rect.Size.X);
            float frameScale=actorScale.HasValue
                ?300f/Math.Max(1,(lockIdleAnchor?baseRect:rect).Size.Y)
                :(segmentScales is not null&&frame["clip_id"] is not null?segmentScales[frame["clip_id"]!.ToString()]:fallbackScale);
            float pivotX=actorScale.HasValue
                ?(flip?1f-solidCenterNorm:solidCenterNorm)
                :(flip?1f-(im.Source.Width*ox-rect.Position.X)/rect.Size.X:(im.Source.Width*ox-rect.Position.X)/rect.Size.X);
            float rawFloorY=isDashClip?solid.End.Y:rect.End.Y-userOffY/Math.Max(0.0001f,frameScale*userScaleY);
            float pivotY=actorScale.HasValue
                ?(rawFloorY-rect.Position.Y)/Math.Max(1,rect.Size.Y)
                :(im.Source.Height*oy-rect.Position.Y)/rect.Size.Y;
            float frameScaleX=frameScale*userScaleX,frameScaleY=frameScale*userScaleY;
            float aspectScaleX=userScaleX/Math.Max(0.0001f,userScaleY);
            if(Math.Abs(userScaleX-1f)>0.0005f||Math.Abs(userScaleY-1f)>0.0005f||Math.Abs(userOffX)>0.01f||(!actorScale.HasValue&&Math.Abs(userOffY)>0.01f)){
                float renderedW=Math.Max(1f,rect.Size.X*frameScaleX);
                float renderedH=Math.Max(1f,rect.Size.Y*frameScaleY);
                pivotX-=(flip?-userOffX:userOffX)/renderedW;
                if(!actorScale.HasValue)pivotY-=userOffY/renderedH;
            }
            float defHeight=rect.Size.Y*frameScaleY*bodyFactor;
            Texture2D texture=im.Texture;
            if(videoGeometry.TryGetValue(texture,out var existingG)&&(Math.Abs(existingG.Height-defHeight)>0.001f||Math.Abs(existingG.PivotX-pivotX)>0.0001f||Math.Abs(existingG.PivotY-pivotY)>0.0001f||Math.Abs(existingG.ScaleX-aspectScaleX)>0.0005f)){
                texture=new AtlasTexture{Atlas=texture,Region=new(0,0,texture.GetWidth(),texture.GetHeight())};
            }
            videoGeometry[texture]=new(){Height=defHeight,PivotX=pivotX,PivotY=pivotY,Clearance=4,ScaleX=aspectScaleX,ScaleY=1f};
            return texture;
        }).ToArray();
    }
    private void ReloadActorVideoClips(string targetActor,Dictionary<string,JsonObject> data){
        bool isPlayer=targetActor=="player";
        float? actorScale=null;
        var targetDoc=isPlayer?editorCharacter:enemyCharacter;
        string idleKey=isPlayer?"player_idle":"enemy_idle";
        if(targetDoc is not null&&(targetDoc["duel_actor"] is null||catalog.Policy=="threadbound-v2")&&data.TryGetValue(idleKey,out var idleObj)&&idleObj["frames"] is JsonArray idleFs&&idleFs.Count>0){
            var idleMeta=SpriteSourceMetadata.Read(idleFs[0]!["sprite"]!.GetValue<string>());
            var idleSolid=idleMeta.SolidUsed.HasArea()?idleMeta.SolidUsed:idleMeta.Used;
            actorScale=300f/Math.Max(1,idleSolid.Size.Y);
        }
        float bodyFactor=cinematicActors.TryGetValue(targetActor,out var ca)?ca.Body.Factor:1f;
        foreach(var pair in data){
            bool belongs=isPlayer?(pair.Key.StartsWith("player",StringComparison.Ordinal)||pair.Key.StartsWith("angel_",StringComparison.Ordinal)):pair.Key.StartsWith("enemy",StringComparison.Ordinal);
            if(!belongs)continue;
            var frameNodes=pair.Value["frames"]?.AsArray();
            if(frameNodes is null||frameNodes.Count==0)continue;
            bool allExist=frameNodes.All(n=>n?["sprite"]?.ToString() is{Length:>0} sp&&File.Exists(ProjectSettings.GlobalizePath(sp)));
            if(!allExist)continue;
            bool flip=pair.Key.StartsWith("enemy",StringComparison.Ordinal);
            bool isDashClip=pair.Key is "player_dash" or "enemy_dash";
            bool isIdleClip=pair.Key is "player_idle" or "enemy_idle";
            videoContacts[pair.Key]=pair.Value["impact_frame"]?.GetValue<int>() is int impact&&impact>=0?impact:(frameNodes.Count-1)/2;
            videoStarts[pair.Key]=pair.Value["start_frame"]?.GetValue<int>()??0;
            var images=frameNodes.Select(n=>PreparedFrame(n!["sprite"]!.GetValue<string>(),flip)).ToArray();
            var bounds=images.Select(im=>{var b=im.Source.Used;return b.HasArea()?b:new Rect2I(0,0,im.Source.Width,im.Source.Height);}).ToArray();
            int neutral=pair.Key=="angel_appear"?images.Length-1:0;
            float fallbackScale=images.Length==0?1f:Math.Min(300f/Math.Max(1,bounds[Math.Clamp(neutral,0,bounds.Length-1)].Size.Y),Math.Min(470f/bounds.Max(b=>Math.Max(1,b.Size.X)),340f/bounds.Max(b=>Math.Max(1,b.Size.Y))));
            fallbackScale=pair.Value["duel_render_scale"]?.GetValue<float>()??fallbackScale;
            if(actorScale.HasValue)fallbackScale=actorScale.Value;
            videoPlans.Remove(pair.Key);
            videoClips[pair.Key]=BuildClipTextures(pair.Value,images,bounds,actorScale,fallbackScale,bodyFactor,flip,isDashClip,isIdleClip);
        }
    }
    private void DisposeDuelTextures(){
        var disposed=new HashSet<Texture2D>();
        foreach(var texture in videoClips.Values.SelectMany(v=>v)){
            if(texture is AtlasTexture&&disposed.Add(texture)&&GodotObject.IsInstanceValid(texture))texture.Dispose();
        }
        foreach(var texture in videoClips.Values.SelectMany(v=>v)){
            if(texture is not AtlasTexture&&disposed.Add(texture)&&GodotObject.IsInstanceValid(texture))texture.Dispose();
        }
        foreach(var frame in preparedSpriteFrames.Values){
            if(disposed.Add(frame.Texture)&&GodotObject.IsInstanceValid(frame.Texture))frame.Texture.Dispose();
        }
        foreach(var entry in afterimageTextures.Values){
            if(disposed.Add(entry.Texture)&&GodotObject.IsInstanceValid(entry.Texture))entry.Texture.Dispose();
        }
        preparedSpriteFrames.Clear();afterimageTextures.Clear();videoClips.Clear();videoGeometry.Clear();videoPlans.Clear();
    }
    public void RefreshEditedVisuals(){
        if(Busy)return;
        // Validate first, so an invalid edit cannot discard the current visuals.
        if(editorCharacter is null||enemyCharacter is null||catalog.Policy!="threadbound-v2")
            DuelVisualLibrary.Load(ProjectSettings.GlobalizePath("res://"));
        bool rebuild=editorCharacter is not null||enemyCharacter is not null;
        if(rebuild){var updated=Threadbound.Core.Duel.DuelCatalog.Load(ProjectSettings.GlobalizePath("res://Resources/Data/Duel/duel.json"));updated.Policy=catalog.Policy;var document=EditorDuelCatalog.Register(updated,ProjectSettings.GlobalizePath("res://"),PlayerCharacterId);ResetDirector();catalog=updated;editorCharacter=document;if(enemyCharacter is not null)enemyCharacter=EditorDuelCatalog.RegisterEnemy(catalog,ProjectSettings.GlobalizePath("res://"),EnemyCharacterId!);foreach(var rig in motionRigs.Values){RemoveChild(rig);rig.QueueFree();}motionRigs.Clear();}
        DisposeDuelTextures();LoadVideoClips();QueueRedraw();
        if(rebuild){InitializeDirector();cardPage=0;StartNew(seed);}
    }
    private readonly HashSet<string> missingSpriteKeys=[];
    private readonly Dictionary<string,AnimationUsagePlan> videoPlans=[];
    private AnimationUsagePlan VideoPlan(string key){
        if(!videoPlans.TryGetValue(key,out var plan)){plan=new AnimationUsagePlan(editorVisuals![key]);videoPlans[key]=plan;}
        return plan;
    }
    private readonly Dictionary<string, (string Key, int Frame, double LocalFraction)> renderedFrameProgress = [];
    private double VideoContactProgress(string clip,double progress,double contact)=>
        editorVisuals?.ContainsKey(clip)==true?VideoPlan(clip).ContactProgress(progress,contact):0;
    private Texture2D VideoFrame(string key,double progress,Texture2D fallback){
        if(!videoClips.TryGetValue(key,out var frames)){
            if(missingSpriteKeys.Add(key))GD.PushWarning($"Clip {key} ausente. Usando pose de reserva.");
            return fallback;
        }
        var plan=VideoPlan(key);
        int index=plan.FrameAtFraction(progress);
        string actor=key.StartsWith("enemy",StringComparison.Ordinal)?"enemy":"player";
        renderedFrameProgress[actor]=(key,index,plan.FrameLocalFraction(progress,index));
        TriggerFrameAudioCue(key,index,progress);
        TriggerFrameImpactCue(key,index);
        RecordEditorVisual(key,index);RecordRenderedSample(key,index);
        return frames[index];
    }
    private string ResolveDefenderSkillId(string actor)
    {
        var hudSkill = actor == "player" ? hudPlayerCard : hudEnemyCard;
        if (hudSkill is not null && !string.IsNullOrEmpty(hudSkill.Id))
            return hudSkill.Id;
        var side = actor == "player" ? displayed?.V2?.Player : displayed?.V2?.Enemy;
        if (side is not null)
        {
            var resolving = side.Cards.FirstOrDefault(c => c.State == Threadbound.Core.Duel.CardZone.RESOLVING);
            if (resolving is not null) return resolving.SkillId;
            if (side.Selected.Length > 0)
            {
                var selected = side.Cards.FirstOrDefault(c => c.Id == side.Selected[0]);
                if (selected is not null) return selected.SkillId;
            }
            if (side.Cards.Length > 0) return side.Cards[0].SkillId;
        }
        if (displayed is not null)
        {
            var last = presented.LastOrDefault(e => e.Actor == actor && e.Skill.Length > 0 && e.State.Round == displayed.Round);
            if (last is not null) return last.Skill;
        }
        return (actor == "player" ? catalog.Player.Skills : catalog.Enemy.Skills).FirstOrDefault() ?? "";
    }
    private static bool IsGuardStep(AnimationStep? step) =>
        step is not null && step.Markers.TryGetValue("impact", out var evs) && evs.Any(e => e.Kind == "Guard");

    private bool HasDistinctDefenseClip(string actor) {
        if (!videoClips.ContainsKey(actor + "_defense")) return false;
        if (editorVisuals is null) return true;
        if (!editorVisuals.TryGetValue(actor + "_defense", out var defObj)) return false;
        if (!editorVisuals.TryGetValue(actor + "_idle", out var idleObj)) return true;
        string? defId = defObj["id"]?.ToString(), idleId = idleObj["id"]?.ToString();
        if (!string.IsNullOrEmpty(defId) && !string.IsNullOrEmpty(idleId)) return defId != idleId;
        return !ReferenceEquals(defObj, idleObj);
    }

    private string ResolveDefenseClip(string actor,string skill,int coinIndex){
        if(!string.IsNullOrEmpty(skill)){
            string coinDef=$"{actor}/defense/{skill}/{coinIndex}";
            if(videoClips.ContainsKey(coinDef))return coinDef;
            string prefix=$"{actor}/defense/{skill}/";
            string? nearest=null;int bestDist=int.MaxValue;
            foreach(string k in videoClips.Keys){
                if(!k.StartsWith(prefix,StringComparison.Ordinal))continue;
                if(int.TryParse(k[prefix.Length..],out int idx)){
                    int d=Math.Abs(idx-coinIndex);
                    if(d<bestDist||(d==bestDist&&string.CompareOrdinal(k,nearest)<0)){bestDist=d;nearest=k;}
                }
            }
            if(nearest is not null)return nearest;
        }
        string anyPrefix=$"{actor}/defense/";
        string? anyDef=videoClips.Keys.Where(k=>k.StartsWith(anyPrefix,StringComparison.Ordinal)).OrderBy(k=>k,StringComparer.Ordinal).FirstOrDefault();
        if(anyDef is not null)return anyDef;
        if(HasDistinctDefenseClip(actor))return actor+"_defense";
        if(!string.IsNullOrEmpty(skill)){
            string destroyed=DuelVisualLibrary.DestroyedKey(actor,skill,coinIndex);
            if(videoClips.ContainsKey(destroyed))return destroyed;
        }
        return videoClips.ContainsKey(actor+"_defense")?actor+"_defense":actor+"_idle";
    }
    private Texture2D ActorVideo(bool player,Texture2D fallback,bool hit){
        string actor=player?"player":"enemy";
        // Chase Dash overrides everything so the attacker visibly dashes after the knocked-back defender.
        if(Busy&&clashDirector is not null&&((player&&clashDirector.PlayerChasing)||(!player&&clashDirector.EnemyChasing))&&videoClips.ContainsKey(actor+"_dash")){
            return VideoFrame(actor+"_dash",clashDirector.ChaseProgress,fallback);
        }
        bool isGuardStep=IsGuardStep(activeStep);
        bool isClashLoser=Busy&&SharedExchange is{} activeEx&&activeEx.Begin.Ruleset=="threadbound-v2"&&((activeEx.Result.Actor.Length>0&&activeEx.Result.Actor!=actor&&activeEx.Rolls.Any(r=>r.Actor==actor))||(!activeEx.Rolls.Any(r=>r.Actor==actor)&&activeEx.Rolls.Any(r=>r.Actor!=actor)));
        bool isClashTie=Busy&&SharedExchange is{} tieEx&&tieEx.Begin.Ruleset=="threadbound-v2"&&tieEx.Result.Actor.Length==0&&tieEx.Rolls.Any(r=>r.Actor=="player")&&tieEx.Rolls.Any(r=>r.Actor=="enemy");
        bool isAttackDefender=Busy&&activeStep?.Section=="Attack"&&!isGuardStep&&activeStep.Actor!=actor;
        bool isPassiveDefender=Busy&&activeStep?.Clip=="@passive"&&activeStep.IsClashReaction&&activeStep.Actor!=actor;
        if(!isClashLoser&&!isClashTie&&!isAttackDefender&&!isPassiveDefender&&TryChoreographySprite(actor,fallback) is{} authored)return authored;
        string clip=actor+"_idle";if(Session.IsV2&&!Busy){string transformed=(player?displayed.V2?.Player:displayed.V2?.Enemy)?.Transformation??"";if(videoClips.ContainsKey(actor+"/transform/"+transformed))return VideoFrame(actor+"/transform/"+transformed,(clock%1),fallback);}
        double idleLen=IdleLoopDuration(actor+"_idle");
        double idleT=(clock%idleLen)/idleLen;
        double t=idleT;
        if(Busy&&CinemaEnabled&&cinema.Phase=="Dash"){clip=actor+"_dash";t=videoClips.ContainsKey(clip)&&VideoPlan(clip).ExactFrames?Math.Clamp(cinema.DashProgress*cinema.DashDuration/VideoPlan(clip).Length,0,1):cinema.DashProgress;}
        else if(Busy&&SharedExchange is{} ex){
            bool actorRolled=ex.Rolls.Any(r=>r.Actor==actor);
            bool otherRolled=ex.Rolls.Any(r=>r.Actor!=actor);
            if(ex.Begin.Ruleset=="threadbound-v2"&&!actorRolled&&!otherRolled)return VideoFrame(clip,idleT,fallback);
            bool isUnpairedDefender=ex.Begin.Ruleset=="threadbound-v2"&&!actorRolled&&otherRolled;
            clip=actor+"_attack"+(1+(ex.Begin.Exchange-1)%2);
            // One strike per exchange; hold it during mathematical recoil.
            t=VideoContactProgress(clip,Math.Clamp(Math.Min(SharedTime,ex.Contact)/Math.Max(.01,ex.Duration),0,1),ex.Contact/Math.Max(.01,ex.Duration));
            if((player?editorCharacter:enemyCharacter) is not null){
                if(Session.IsV2){
                    // Rule: tie => both execute attack; winner => attack; loser or unpaired defender => defense ONLY during collision window!
                    if((ex.Result.Actor.Length>0&&ex.Result.Actor!=actor)||isUnpairedDefender){
                        string defSkill=actorRolled?ex.Action(actor).Coin.Skill:ResolveDefenderSkillId(actor);
                        int defCoinIdx=actorRolled?ex.Action(actor).Coin.OriginalIndex:ex.Begin.Exchange;
                        if(RulerChoreographyEnabled){
                            if(RulerDefenderShouldDefend(actor)){
                                (clip,t)=ResolveDefenseSample(actor,defSkill,defCoinIdx);
                                clashDirector?.RecordDefenseVisual(player);
                            }else{
                                clip=actor+"_idle";
                                t=idleT;
                            }
                        }else{
                            clip=ResolveDefenseClip(actor,defSkill,defCoinIdx);
                            clashDirector?.RecordDefenseVisual(player);
                            t=0;
                        }
                    }else{
                        var action=ex.Action(actor).Coin;
                        string atkClip=DuelVisualLibrary.CoinKey(actor,action.Skill,action.OriginalIndex,action.Heads);
                        clip=videoClips.ContainsKey(atkClip)?atkClip:VisualCoinKey(action);
                        var section=animationData.Clip(action.Clip).Sections["Clash"];
                        double length=section.End-section.Start,contact=section.Markers["contact"]-section.Start;
                        double entry=Math.Max(0,ex.Contact-contact);
                        if(SharedTime<entry)return VideoFrame(actor+"_idle",idleT,fallback);
                        double local=SharedTime-entry;
                        t=VideoContactProgress(clip,Math.Clamp(local/length,0,1),contact/length);
                    }
                }else{
                    var action=ex.Action(actor).Coin;
                    clip=VisualCoinKey(action);
                    t=VideoContactProgress(clip,Math.Clamp(SharedTime/ex.Duration,0,1),ex.Contact/ex.Duration);
                }
            }else if(isUnpairedDefender){
                if(!RulerChoreographyEnabled||RulerDefenderShouldDefend(actor)){
                    clip=ResolveDefenseClip(actor,ResolveDefenderSkillId(actor),ex.Begin.Exchange);
                    clashDirector?.RecordDefenseVisual(player);
                    t=0;
                }else{
                    clip=actor+"_idle";
                    t=idleT;
                }
            }
            // Dash enters the first clash; commit the strike at reveal.
            if((player?editorCharacter:enemyCharacter) is null&&ex.Begin.Exchange==1&&SharedTime<ex.Contact*.72){clip=actor+"_dash";t=SharedTime/(ex.Contact*.72)*Math.Clamp(videoContacts[clip]/(double)Math.Max(1,videoClips[clip].Length-1),0,1);}
            if(ex.Begin.Ruleset!="threadbound-v2"&&SharedTime>=ex.Contact&&ex.Result.Actor.Length>0&&ex.Result.Actor!=actor){clip=actor+"_defense";t=0;}
        }else if(Busy&&activeStep?.Clip=="@passive"){
            if(activeStep.Actor==actor){
                string pKey=$"{actor}/passive/{activeStep.Skill}";
                if(!videoClips.ContainsKey(pKey)&&activeStep.IsClashReaction&&videoClips.ContainsKey(actor+"_attack1"))pKey=actor+"_attack1";
                if(videoClips.ContainsKey(pKey)){
                    clip=pKey;
                    double pLen=Math.Max(0.05,VideoPlan(pKey).ExactFrames?VideoPlan(pKey).Length:activeStep.BeatDuration>0?activeStep.BeatDuration:VideoPlan(pKey).Length);
                    t=Math.Clamp((activeRig?.PlaybackPosition??0)/pLen,0,1);
                }
            }else if(activeStep.IsClashReaction){
                string defSkill=ResolveDefenderSkillId(actor);
                if(RulerChoreographyEnabled){
                    (clip,t)=ResolveDefenseSample(actor,defSkill,1);
                    clashDirector?.RecordDefenseVisual(player);
                }else{
                    clip=ResolveDefenseClip(actor,defSkill,1);
                    clashDirector?.RecordDefenseVisual(player);
                    t=0;
                }
            }else if(RulerChoreographyEnabled){
                var st=EvaluateActiveCoinRulerState();
                if(st.Valid&&!st.InPrep&&videoClips.ContainsKey(actor+"_hit")){(clip,t)=ResolveHitSample(actor,st);clashDirector?.RecordHitVisual(player);}
                else{clip=actor+"_idle";t=idleT;}
            }
        }else if(Busy&&activeStep?.Actor==actor&&!isGuardStep&&activeStep.Section is "Attack" or "Finisher"){
            clip=actor+"_attack"+(1+Math.Max(0,(activeStep.Coin?.OriginalIndex??1)-1)%2);
            t=activeRig?.NormalizedPosition??0;
            if(activeStep.Skill=="dark_special")clip="enemy_special";
            if(activeStep.Section=="Attack"&&activeStep.Coin is{} coin){var bound=DuelVisualLibrary.CoinKey(actor,activeStep.Skill,coin.OriginalIndex,coin.Heads);if(videoClips.ContainsKey(bound))clip=bound;}
            if(activeRig?.Definition is{} definition){var section=definition.Sections[activeStep.Section];t=VideoContactProgress(clip,t,(section.Markers.GetValueOrDefault("impact",section.Markers.GetValueOrDefault("contact",section.End))-section.Start)/(section.End-section.Start));}
            if(!Session.IsV2&&activeStep.Skill=="angel_special"){clip="player_cast";t=.7;}
        }else if(Busy&&activeStep?.Section=="Attack"&&!isGuardStep&&activeStep.Actor!=actor&&(videoClips.ContainsKey(actor+"_hit")||videoClips.ContainsKey(actor+"_defense")||videoClips.Keys.Any(k=>k.StartsWith(actor+"/defense/",StringComparison.Ordinal)))){
            bool hasHitClip=videoClips.ContainsKey(actor+"_hit");
            if(RulerChoreographyEnabled){
                var st=EvaluateActiveCoinRulerState();
                if(hasHitClip){
                    if(st.Valid&&!st.InPrep&&st.Attacker!=actor){
                        (clip,t)=ResolveHitSample(actor,st);
                        clashDirector?.RecordHitVisual(player);
                    }else{
                        clip=actor+"_idle";
                        t=idleT;
                    }
                }else if(RulerDefenderShouldDefend(actor)){
                    (clip,t)=ResolveDefenseSample(actor,ResolveDefenderSkillId(actor),activeStep.Coin?.OriginalIndex??1);
                    clashDirector?.RecordDefenseVisual(player);
                }else{
                    clip=actor+"_idle";
                    t=idleT;
                }
            }else if(hasHitClip){
                clip=actor+"_hit";
                var inc=IncomingReactionTime(actor);
                double hitLen=Math.Max(0.05,VideoPlan(clip).ExactFrames?VideoPlan(clip).Length:0.30);
                t=inc is >=0?Math.Clamp(inc.Value/hitLen,0,1):Math.Clamp(activeRig?.NormalizedPosition??0,0,1);
                clashDirector?.RecordHitVisual(player);
            }else{
                // Fallback when {actor}_hit is missing: hold defense/bracing stance while taking hits.
                clip=ResolveDefenseClip(actor,ResolveDefenderSkillId(actor),activeStep.Coin?.OriginalIndex??1);
                clashDirector?.RecordDefenseVisual(player);
                t=0;
            }
        }else if(Busy&&(stage=="Guard"||isGuardStep)&&(attackingActor==actor||activeStep?.Actor==actor)){
            clip=videoClips.ContainsKey(actor+"_defense")?actor+"_defense":actor+"_idle";t=0;
            var rolled=presented.LastOrDefault(e=>e.Actor==actor&&e.Roll?.Phase=="Guard"&&e.State.Round==displayed.Round);
            if(rolled?.Roll is{} roll){var coins=player?rolled.PlayerCoins:rolled.EnemyCoins;var index=coins.FirstOrDefault(c=>c.Id==rolled.CoinId)?.Index??1;var bound=DuelVisualLibrary.CoinKey(actor,rolled.Skill,index,roll.Heads);if(videoClips.ContainsKey(bound))clip=bound;}
        }else if(Busy){t=0;}
        // The defender does not play attack footage during the winner's combo.
        var incoming=IncomingReactionTime(actor);bool pendingReaction=incoming is >=0&&incoming<VideoPlan(actor+"_hit").Length;
        bool authoredReaction=videoClips.ContainsKey(actor+"_hit")&&VideoPlan(actor+"_hit").ExactFrames&&activeStep?.Actor!=actor&&clock-contactAt>=0&&clock-contactAt<VideoPlan(actor+"_hit").Length;
        if(!RulerChoreographyEnabled&&(incoming is not null?pendingReaction||incoming>=VideoPlan(actor+"_hit").Length&&hit:hit||authoredReaction)&&SharedExchange is null){clip=videoClips.ContainsKey(actor+"_hit")?actor+"_hit":videoClips.ContainsKey(actor+"_defense")?actor+"_defense":actor+"_idle";t=Math.Clamp((pendingReaction?incoming!.Value:clock-contactAt)/(VideoPlan(clip).ExactFrames?VideoPlan(clip).Length:.30),0,1);}
        else if(Busy&&activeStep?.Clip=="@recovery"&&videoClips.ContainsKey(actor+"_recovery")){clip=actor+"_recovery";t=VideoPlan(clip).ExactFrames?(activeRig?.PlaybackPosition??0)/VideoPlan(clip).Length:activeRig?.NormalizedPosition??0;}
        else if(SharedExchange is null&&(player?displayed.Player:displayed.Enemy).Hp<=0&&videoClips.ContainsKey(actor+"_death")){clip=actor+"_death";t=1;}
        if(clip==actor+"_idle"&&(player?editorCharacter:enemyCharacter) is not null){double duration=IdleLoopDuration(clip);bool loop=editorVisuals![clip]["director"]?["loop"]?.ToString()!="false";t=loop?(clock%Math.Max(.001,duration))/Math.Max(.001,duration):Math.Clamp(clock/duration,0,1);}
        return VideoFrame(clip,t,fallback);
    }
    private double IdleLoopDuration(string clip){
        if(editorVisuals?.TryGetValue(clip,out var anim)==true){
            double ms=Math.Max(1.0,CharacterAnimationProfile.Milliseconds(anim));
            double spd=Math.Max(0.05,CharacterAnimationProfile.Number(anim,"speed",1.0));
            return Math.Max(0.05,ms/1000.0/spd);
        }
        return videoClips.ContainsKey(clip)?Math.Max(0.2,VideoPlan(clip).SourceSeconds):1.0;
    }
    private (Texture2D Texture,double Time,double Contact)? AngelPresentation(){
        if(!Busy||activeStep?.Actor!="player"||activeStep.Skill!="angel_special"||activeStep.Section is not ("Attack" or "Finisher"))return null;
        double t=activeRig?.NormalizedPosition??0;
        double contact=.65;
        if(activeRig?.Definition is{} definition){var section=definition.Sections[activeStep.Section];contact=(section.Markers.GetValueOrDefault("impact",section.Markers.GetValueOrDefault("contact",section.End))-section.Start)/(section.End-section.Start);}
        // Appearance is attached to the first SURVIVING coin, even when the
        // original first coin was destroyed. The finisher holds the final pose.
        bool first=activeStep.Section=="Attack"&&!presented.Any(e=>e.Kind=="Hit"&&e.Actor=="player"&&e.Skill=="angel_special"&&e.State.Round==displayed.Round&&e.CoinId!=activeStep.Coin?.CoinId);
        double summon=contact*.55;
        string key=first&&t<summon?"angel_appear":"angel_lance";
        if(key=="angel_lance"&&activeStep.Coin is{} coin){var bound=DuelVisualLibrary.CoinKey("player",activeStep.Skill,coin.OriginalIndex,coin.Heads);if(videoClips.ContainsKey(bound))key=bound;}
        double phase=key=="angel_appear"?t/summon:VideoContactProgress(key,first?(t-summon)/(1-summon):t,first?(contact-summon)/(1-summon):contact);
        if(activeStep.Section=="Finisher")phase=1;
        return (VideoFrame(key,phase,knightReady),t,contact);
    }
    private void DrawAngel(float x,float y){
        if(AngelPresentation() is not{} angel)return;var texture=angel.Texture;double t=angel.Time,contact=angel.Contact;
        var visual=videoGeometry.GetValueOrDefault(texture)??new ActorVisualDefinition();
        float height=visual.Height*(CinemaEnabled?cinema.Profile.Ally.Scale:1),width=height*texture.GetWidth()/texture.GetHeight();
        float bodyFactor=cinematicActors["player"].Body.Factor;ArenaTransform(new Vector2(x+80*bodyFactor,y-95*bodyFactor));
        float alpha=activeStep!.Section=="Finisher"?(float)(1-t):1;
        DrawTextureRect(texture,new Rect2(-width*visual.PivotX,-height*visual.PivotY,width,height),false,new Color(1,1,1,alpha));
        if(activeStep.Section=="Attack"&&t>=contact*.72&&t<=contact+.045){
            float flight=(float)Math.Clamp((t-contact*.72)/Math.Max(.001,contact*.28),0,1);
            Vector2 from=new(x+115,y-235),to=new(arenaPlacement.Enemy.X,arenaPlacement.Enemy.Y-130);
            Vector2 tip=from.Lerp(to,flight),direction=(to-from).Normalized(),side=new(-direction.Y,direction.X);
            ArenaTransform(Vector2.Zero);
            DrawLine(tip-direction*95,tip, new Color(Gold,.35f),10,true);
            DrawLine(tip-direction*70,tip,Pale,3,true);
            DrawColoredPolygon([tip+direction*12,tip-direction*15+side*7,tip-direction*9,tip-direction*15-side*7],Gold);
        }
        LocalTransform(Vector2.Zero,0,Vector2.One);
    }
}

