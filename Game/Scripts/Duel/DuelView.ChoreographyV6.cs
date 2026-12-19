using Godot;
using Threadbound.Presentation;

public partial class DuelView {
    public AnimationDefinitions PreviewAnimationDefinitions=>animationData;
    public bool ToolArenaOnly {get;set;}
    public bool ToolShowReferenceHud {get;set;}
    public CombatCinemaFraming? ToolEditCamera {get;set;}
    public float? ToolPlaybackRate {get;set;}
    public IReadOnlyList<AnimationStep> AuthoringSteps {get;private set;}=[];
    public Vector2 ToolProject(Vector2 world)=>ArenaPoint(world);
    public sealed record PreviewPhasePoint(string Id,string Label,double Time,string Kind);
    public sealed record EditableSpriteTarget(string Actor,string CharacterId,string AnimationId,int FrameIndex,string Caption,string MannequinRole,string SpritePath);
    public sealed record ToolLiveCoinInfo(string Id,int Index,bool? Heads,int? Power,bool Destroyed,bool ActiveInStep,bool Spinning);
    public sealed record ToolLiveActorStatus(string Actor,string Name,string ActionTag,string ActionDetail,string ClipKey,int FrameIndex,int FrameCount,float RulerSlot,string SkillName,int CurrentPower,ToolLiveCoinInfo[] Coins);
    public sealed record ToolLiveCombatSnapshot(string PhaseLabel,string OutcomeCode,string OutcomeBadge,string ClashSummary,int ExchangeNumber,bool Revealed,int PlayerRollPower,int EnemyRollPower,bool? PlayerRollHeads,bool? EnemyRollHeads,bool PlayerRolledInExchange,bool EnemyRolledInExchange,ToolLiveActorStatus Player,ToolLiveActorStatus Enemy);

    public ToolLiveCombatSnapshot GetToolLiveCombatSnapshot(){
        var pSkillId=ResolveDefenderSkillId("player");
        var eSkillId=ResolveDefenderSkillId("enemy");
        var pSkill=pSkillId.Length>0?catalog.Skills.FirstOrDefault(s=>s.Id==pSkillId):null;
        var eSkill=eSkillId.Length>0?catalog.Skills.FirstOrDefault(s=>s.Id==eSkillId):null;

        var st=CurrentCoinRulerState;
        var ex=Busy&&cinema.Phase!="Dash"?SharedExchange:null;
        var pRoll=ex?.Rolls.FirstOrDefault(r=>r.Actor=="player");
        var eRoll=ex?.Rolls.FirstOrDefault(r=>r.Actor=="enemy");
        int pRollPower=pRoll?.Roll?.PowerAfter??0;
        int eRollPower=eRoll?.Roll?.PowerAfter??0;
        bool? pRollHeads=pRoll?.Roll?.Heads;
        bool? eRollHeads=eRoll?.Roll?.Heads;

        ToolLiveCoinInfo[] BuildCoins(string actor,Threadbound.Core.Duel.DuelCoinView[] rawCoins,Threadbound.Core.Duel.DuelSkill? skill){
            var rollInEx=actor=="player"?pRoll:eRoll;
            if(rawCoins.Length>0){
                return rawCoins.Select(c=>{
                    bool isExCoin=rollInEx is not null&&rollInEx.CoinId==c.Id;
                    bool isAtkCoin=ex is null&&activeStep?.Section is "Attack" or "Finisher"&&activeStep.Actor==actor&&activeStep.Coin?.CoinId==c.Id;
                    bool? heads=isExCoin&&rollInEx?.Roll is not null?rollInEx.Roll.Heads:c.Heads;
                    int? pow=isExCoin&&rollInEx?.Roll is not null?rollInEx.Roll.PowerAfter:(c.Value??(c.Heads is not null?c.Power:null));
                    bool destroyed=c.Destroyed||(SharedRevealed&&ex?.Destroyed?.CoinId==c.Id);
                    bool spinning=isExCoin&&!SharedRevealed;
                    return new ToolLiveCoinInfo(c.Id,c.Index,heads,pow,destroyed,isExCoin||isAtkCoin,spinning);
                }).ToArray();
            }
            int count=Math.Max(1,skill?.CoinCount??1);
            return Enumerable.Range(1,count).Select(i=>new ToolLiveCoinInfo($"preview:{actor}:{i}",i,null,null,false,false,false)).ToArray();
        }

        ToolLiveActorStatus BuildActor(bool isPlayer,Threadbound.Core.Duel.DuelCoinView[] rawCoins,Threadbound.Core.Duel.DuelSkill? skill){
            string actor=isPlayer?"player":"enemy";
            string name=isPlayer?(displayed?.Player.Name??catalog.Player.Name):(displayed?.Enemy.Name??catalog.Enemy.Name);
            RenderedSprites.TryGetValue(actor,out var probe);
            string clipKey=probe?.Key??(actor+"_idle");
            int frameIdx=probe?.Frame??0;
            int frameCount=editorVisuals is not null&&editorVisuals.TryGetValue(clipKey,out var clipObj)&&clipObj["frames"] is System.Text.Json.Nodes.JsonArray fs&&fs.Count>0?fs.Count:Math.Max(1,videoClips.GetValueOrDefault(clipKey)?.Length??1);
            frameIdx=Math.Clamp(frameIdx,0,Math.Max(0,frameCount-1));
            float slot=RulerSlotForActor(isPlayer);
            bool isIdleClip=clipKey==actor+"_idle";

            string actionTag;
            if(!Busy&&cinema.Phase=="Normal")actionTag="IDLE";
            else if(cinema.Phase=="Return")actionTag="RETORNO";
            else if(cinema.Phase=="Dash"){
                actionTag=cinema.DashProgress<ComputeSharedDashPrepEnd()?"PREPARAÇÃO":"DASH";
            }else if(st.Valid){
                if(st.IsTie)actionTag=st.InPrep?(isIdleClip?"IDLE":"PREPARAÇÃO"):st.InCollisionWindow?"EMPATE · ATAQUE":"RECUO";
                else if(st.Attacker==actor)actionTag=isIdleClip?"IDLE":st.InPrep?"PREPARAÇÃO":st.InCollisionWindow?(ex is not null?"ATAQUE · COLISÃO":"ATAQUE · DANO"):"ATAQUE · FINAL";
                else if(ex is null)actionTag=!st.InPrep&&videoClips.ContainsKey(actor+"_hit")?"RECEBER DANO":(st.DefenderShouldDefend?"DEFESA":(st.PushProgress>=0.65?"EMPURRÃO · IDLE":"IDLE"));
                else actionTag=st.DefenderShouldDefend?"DEFESA":(st.PushProgress>=0.65?"EMPURRÃO · IDLE":"IDLE");
            }else if(stage=="Guard")actionTag="GUARDA";
            else actionTag="IDLE";

            var editable=ResolveEditableSpriteAtTime(actor);
            string caption=editable?.Caption??clipKey;
            if(caption.Length>26)caption=caption[..25]+"…";
            string actionDetail=$"F{frameIdx+1}/{frameCount} · {caption}";

            var coins=BuildCoins(actor,rawCoins,skill);
            int curPow=ex is not null
                ?(isPlayer?pRollPower:eRollPower)
                :activeStep?.Actor==actor&&activeStep.Coin is{} ac
                    ?(coins.FirstOrDefault(c=>c.Id==ac.CoinId)?.Power??(isPlayer?playerPower:enemyPower))
                    :(skill?.BasePower??0);
            return new ToolLiveActorStatus(actor,name,actionTag,actionDetail,clipKey,frameIdx,frameCount,slot,skill?.Name??"",curPow,coins);
        }

        string phaseLabel,outcomeCode,outcomeBadge,clashSummary;
        if(!Busy&&cinema.Phase=="Normal"){
            phaseLabel="REPOUSO";outcomeCode="IDLE";outcomeBadge="PARADO · PRONTO";
            clashSummary="Pressione Reproduzir ou arraste a barra de eventos";
        }else if(cinema.Phase=="Dash"){
            phaseLabel="DASH";outcomeCode="DASH";outcomeBadge="APROXIMAÇÃO AO +0";
            clashSummary="Ambos avançam até o encontro (+0) e recuam p/ ±1";
        }else if(cinema.Phase=="Return"){
            phaseLabel="RETORNO";outcomeCode="RETURN";outcomeBadge="RETORNO AO CENTRO (±4)";
            clashSummary="Reposicionando duelistas para a próxima rodada";
        }else if(ex is not null){
            phaseLabel=$"CLASH {ex.Begin.Exchange}";
            bool pRolled=pRoll is not null,eRolled=eRoll is not null;
            if(pRolled&&eRolled){
                if(ex.Result.Actor=="player"){outcomeCode="PLAYER_WIN";outcomeBadge=$"◀ ALIADO VENCE · {pRollPower} × {eRollPower}";}
                else if(ex.Result.Actor=="enemy"){outcomeCode="ENEMY_WIN";outcomeBadge=$"INIMIGO VENCE · {pRollPower} × {eRollPower} ▶";}
                else{outcomeCode="TIE";outcomeBadge=$"⚔ EMPATE · {pRollPower} × {eRollPower}";}
            }else if(eRolled){
                outcomeCode="UNPAIRED_ENEMY";outcomeBadge=$"INIMIGO SEM PAR · — × {eRollPower} ▶";
            }else if(pRolled){
                outcomeCode="UNPAIRED_PLAYER";outcomeBadge=$"◀ ALIADO SEM PAR · {pRollPower} × —";
            }else{
                outcomeCode="CLASH";outcomeBadge="CLASH";
            }
            clashSummary=SharedRevealed?ex.Result.Text:(st.InPrep?"Preparação · aguardando colisão":"Colisão · revelando troca");
        }else if(activeStep is{Section:"Attack" or "Finisher"} step){
            phaseLabel=step.Section=="Finisher"?"FINALIZAÇÃO":$"DANO · GOLPE {step.Coin?.OriginalIndex??1}";
            outcomeCode=step.Actor=="player"?"DAMAGE_PLAYER":"DAMAGE_ENEMY";
            string sideArrow=step.Actor=="player"?"◀ ALIADO ATACA":"INIMIGO ATACA ▶";
            string coinTag=step.Coin is{} sc?$" · M{sc.OriginalIndex} {(sc.Heads?"CARA":"COROA")}":"";
            string dmgTag=shownDamage is{} dmg&&step.Actor==(attackSide>0?"player":"enemy")?$" · −{dmg.HpLost} HP":"";
            outcomeBadge=sideArrow+coinTag+dmgTag;
            clashSummary=v2ClashSummary.Length>0?v2ClashSummary:headline;
        }else{
            phaseLabel=stage=="Guard"?"GUARDA":"COMBATE";
            outcomeCode=Busy?"ACTIVE":"IDLE";
            outcomeBadge=headline.Length>0?headline:"AGUARDANDO AÇÃO";
            clashSummary=v2ClashSummary.Length>0?v2ClashSummary:detail;
        }

        var playerStatus=BuildActor(true,leftCoins,pSkill);
        var enemyStatus=BuildActor(false,rightCoins,eSkill);
        return new ToolLiveCombatSnapshot(phaseLabel,outcomeCode,outcomeBadge,clashSummary,ex?.Begin.Exchange??0,SharedRevealed,pRollPower,eRollPower,pRollHeads,eRollHeads,pRoll is not null,eRoll is not null,playerStatus,enemyStatus);
    }

    public float ToolAverageSpriteWidth(){
        float ActorIdleWidth(bool player){
            string key=player?"player_idle":"enemy_idle";
            float scale=CinemaEnabled?(player?cinema.Profile.Ally.Scale:cinema.Profile.Enemy.Scale):1f;
            if(videoClips.TryGetValue(key,out var frames)&&frames.Length>0){
                System.Text.Json.Nodes.JsonArray? fs=editorVisuals?.TryGetValue(key,out var anim)==true?anim["frames"] as System.Text.Json.Nodes.JsonArray:null;
                double sum=0;int count=0;
                for(int i=0;i<frames.Length;i++){
                    var tex=frames[i];
                    if(tex.GetHeight()<=0)continue;
                    float h=videoGeometry.TryGetValue(tex,out var g)?g.Height*MathF.Abs(g.ScaleX):300f;
                    float w=h*scale*tex.GetWidth()/Math.Max(1f,tex.GetHeight());
                    if(fs is not null&&i<fs.Count&&fs[i]?["sprite"]?.ToString() is{Length:>0} sp){
                        try{
                            var meta=SpriteSourceMetadata.Read(sp);
                            var used=meta.Used.HasArea()?meta.Used:new Rect2I(0,0,Math.Max(1,meta.Width),Math.Max(1,meta.Height));
                            var solid=meta.SolidUsed.HasArea()?meta.SolidUsed:used;
                            w*=(float)solid.Size.X/Math.Max(1f,used.Size.X);
                        }catch{ }
                    }
                    sum+=w;
                    count++;
                }
                if(count>0)return (float)(sum/count);
            }
            if(arenaPlacement is not null){
                var b=(player?arenaPlacement.Player:arenaPlacement.Enemy).Bounds;
                float bw=b.Right-b.Left;
                if(bw>10f)return bw;
            }
            var r=player?playerRender:enemyRender;
            if(r?.Texture is not null&&r.Texture.GetHeight()>0)
                return r.Definition.Height*scale*r.Texture.GetWidth()/Math.Max(1f,r.Texture.GetHeight());
            return 140f;
        }
        return Math.Clamp((ActorIdleWidth(true)+ActorIdleWidth(false))*0.5f,48f,600f);
    }

    public EditableSpriteTarget? ResolveEditableSpriteAtTime(string actor){
        string characterId=(actor=="player"?PlayerCharacterId:EnemyCharacterId)??"";
        var doc=actor=="player"?editorCharacter:enemyCharacter;
        if(doc is null||characterId.Length==0)return null;
        string idleId=doc["idle_animation"]?.ToString()??"";
        RenderedSprites.TryGetValue(actor,out var probe);
        string key=probe?.Key is{Length:>0}?probe.Key:actor+"_idle";
        int frameIndex=probe?.Frame??0;
        string animId=idleId;
        string caption="Repouso (Idle)";
        if(editorVisuals is not null&&editorVisuals.TryGetValue(key,out var clipObj)&&clipObj["frames"] is System.Text.Json.Nodes.JsonArray clipFrames&&clipFrames.Count>0){
            int clamped=Math.Clamp(frameIndex,0,clipFrames.Count-1);
            var fr=clipFrames[clamped];
            if(fr?["clip_id"]?.ToString() is{Length:>0} segAnimId){
                animId=segAnimId;
                string segFrameId=fr["id"]?.ToString()??"";
                var segAnim=doc["animations"]?.AsArray().OfType<System.Text.Json.Nodes.JsonObject>().FirstOrDefault(a=>a["id"]?.ToString()==animId);
                if(segAnim?["frames"] is System.Text.Json.Nodes.JsonArray segFs){
                    int matched=Enumerable.Range(0,segFs.Count).FirstOrDefault(ix=>segFrameId.EndsWith("_"+(segFs[ix]?["id"]?.ToString()??""),StringComparison.Ordinal),0);
                    frameIndex=Math.Clamp(matched,0,Math.Max(0,segFs.Count-1));
                }else frameIndex=0;
            }else if(clipObj["id"]?.ToString() is{Length:>0} directId&&doc["animations"]?.AsArray().OfType<System.Text.Json.Nodes.JsonObject>().Any(a=>a["id"]?.ToString()==directId)==true){
                animId=directId;
                frameIndex=clamped;
            }
        }
        if(doc["animations"]?.AsArray().OfType<System.Text.Json.Nodes.JsonObject>().Any(a=>a["id"]?.ToString()==animId)!=true)animId=idleId;
        var targetAnim=doc["animations"]?.AsArray().OfType<System.Text.Json.Nodes.JsonObject>().FirstOrDefault(a=>a["id"]?.ToString()==animId);
        int maxFrames=targetAnim?["frames"] is System.Text.Json.Nodes.JsonArray tfs?tfs.Count:0;
        frameIndex=maxFrames>0?Math.Clamp(frameIndex,0,maxFrames-1):0;
        string animName=targetAnim?["name"]?.ToString()??animId;
        if(key.Contains("dash",StringComparison.OrdinalIgnoreCase))caption="Dash / Aproximação · "+animName;
        else if(key.Contains("defense",StringComparison.OrdinalIgnoreCase))caption="Defesa · "+animName;
        else if(key.Contains("_hit",StringComparison.OrdinalIgnoreCase))caption="Receber dano · "+animName;
        else if(SharedExchange is not null)caption="Clash · "+animName;
        else if(activeStep?.Section=="Attack")caption="Ataque · "+animName;
        else caption=animName;
        string mannequinRole=key.Contains("dash",StringComparison.OrdinalIgnoreCase)?"dash":"idle";
        string spritePath=probe?.Path??(maxFrames>0?targetAnim!["frames"]![frameIndex]?["sprite"]?.ToString()??"":"");
        return new(actor,characterId,animId,frameIndex,caption,mannequinRole,spritePath);
    }

    public (IReadOnlyList<PreviewPhasePoint> Phases,double Duration) SampleToolPreviewSchedule(){
        if(!IsToolPreview)return([new("idle","Repouso",0,"Idle")],0);
        double restoreTime=Busy||PreviewTime>0?PreviewTime:-1;
        bool wasPaused=paused;
        var phases=new List<PreviewPhasePoint>{new("idle","Repouso",0,"Idle")};
        StartToolPreview(previewPlayerSkill,previewEnemySkill,previewFaces);
        PreviewPauseAfterAction=false;paused=false;
        string prevPhase=cinema.Phase;
        int lastExchange=-1;
        string lastAttackKey="";
        double totalDuration=0;
        RunToolSeek(()=>{
            int steps=0;
            while(Busy&&steps++<3600){
                AdvanceToolPreview(1.0/60);
                totalDuration=PreviewTime;
                if(cinema.Phase=="Dash"&&prevPhase!="Dash")phases.Add(new("dash","Dash",PreviewTime,"Dash"));
                prevPhase=cinema.Phase;
                if(cinema.Phase!="Dash"&&SharedExchange is{} ex&&ex.Begin.Exchange!=lastExchange){
                    lastExchange=ex.Begin.Exchange;
                    phases.Add(new($"clash_{lastExchange}",$"Clash {lastExchange}",PreviewTime,"Clash"));
                }
                if(activeStep is{Section:"Attack"} step){
                    string atkKey=$"{step.Actor}:{step.Coin?.CoinId ?? step.Clip}";
                    if(atkKey!=lastAttackKey){
                        lastAttackKey=atkKey;
                        string who=step.Actor=="player"?"Aliado":"Inimigo";
                        int coinNum=step.Coin?.OriginalIndex??1;
                        phases.Add(new($"atk_{phases.Count}",$"{who} · Golpe {coinNum}",PreviewTime,"Attack"));
                    }
                }
            }
            if(cinema.Phase=="Return"){
                phases.Add(new("return","Retorno",PreviewTime,"Return"));
            }
        });
        if(restoreTime>=0){
            SeekToolPreview(restoreTime);
            paused=wasPaused;
        }else{
            ConfigurePractice(previewPlayerSkill,previewEnemySkill,previewFaces,false);
            paused=true;
        }
        return(phases,Math.Max(0.1,totalDuration));
    }

    public void SeekToolPreviewIncremental(double time){
        if(!IsToolPreview)return;
        double target=Math.Max(0,time);
        if(!Busy||target<PreviewTime-0.0005){
            SeekToolPreview(target);
            return;
        }
        bool stop=PreviewPauseAfterAction;PreviewPauseAfterAction=false;paused=false;
        double left=target-PreviewTime;
        RunToolSeek(()=>{
            int guard=0;
            while(left>0.0001&&Busy&&guard++<3600){
                double dt=Math.Min(1.0/60,left);
                AdvanceToolPreview(dt);
                left-=dt;
            }
        });
        paused=true;PreviewPauseAfterAction=stop;
    }

    public void ApplyLiveCharacterDocument(string actor,System.Text.Json.Nodes.JsonObject updatedDoc){
        if(!IsToolPreview)return;
        var clone=updatedDoc.DeepClone().AsObject();
        if(actor=="player")editorCharacter=clone;else enemyCharacter=clone;
        var data=editorVisuals??new Dictionary<string,System.Text.Json.Nodes.JsonObject>();
        EditorDuelCatalog.Bind(clone,catalog,data,actor,null);
        ChoreographyBindings.RegisterVisuals(CinematicOverride??new(),clone,data,actor);
        editorVisuals=data;
        ReloadActorVideoClips(actor,data);
        QueueRedraw();
    }
    public double AuthoringCursor(string actor,int coin,bool clash){
        if(!Busy||cinema.Phase=="Dash")return 0;
        if(clash&&SharedExchange is{} exchange&&exchange.Action(actor).Coin.OriginalIndex==coin)return SharedTime;
        if(!clash&&activeStep?.Actor==actor&&activeStep.Coin?.OriginalIndex==coin&&activeStep.Section=="Attack"&&activeRig?.Definition is{} definition)
            return activeRig.PlaybackPosition-definition.Sections["Attack"].Start;
        return 0;
    }
    public Vector2 ToolUnproject(Vector2 screen)=>new Vector2(ArenaCenter,CinemaEnabled?cinemaCenterY:371)+(screen-arenaRect.GetCenter())/Math.Max(.001f,ArenaZoom*ArenaPixelsPerUnit);
    public Rect2 ToolActorBounds(bool player){if(arenaPlacement is null)return new Rect2();var b=(player?arenaPlacement.Player:arenaPlacement.Enemy).Bounds;return new(ArenaPoint(new(b.Left,b.Top)),new Vector2(b.Right-b.Left,b.Bottom-b.Top)*ArenaZoom*ArenaPixelsPerUnit);}
    public (ChoreographyRecipe? Recipe,double Time) ActiveAuthoring(string actor){
        if(!Busy||cinema.Phase=="Dash")return(null,0);
        if(SharedExchange is{} ex){
            var action=ex.Action(actor);var definition=animationData.Clip(action.Coin.Clip);
            if(definition.Choreography is{} recipe)return(recipe,SharedTime-Math.Max(0,ex.Contact-recipe.Contact));
            var other=ex.Action(actor=="player"?"enemy":"player");var fallback=animationData.Clip(other.Coin.Clip).Choreography;
            return(fallback,fallback is null?0:SharedTime-Math.Max(0,ex.Contact-fallback.Contact));
        }
        if(activeRig?.Definition?.Choreography is{} authored&&activeStep is not null){var section=activeRig.Definition.Sections[activeStep.Section];return(authored,activeRig.PlaybackPosition-section.Start);}
        return(null,0);
    }
    private ChoreographyBlock? ActiveAuthoringBlock(string actor){var sample=ActiveAuthoring(actor);var block=sample.Recipe?.Blocks.FirstOrDefault(b=>b.Enabled&&b.Track==actor&&sample.Time>=b.Start&&sample.Time<=b.End);return block??(sample.Recipe?.ExactFrames==true?sample.Recipe.Blocks.LastOrDefault(b=>b.Enabled&&b.Track==actor&&sample.Time>=b.End):null);}
    private Texture2D? TryChoreographySprite(string actor,Texture2D fallback){
        var sample=ActiveAuthoring(actor);if(sample.Recipe is not{} recipe)return null;
        if(!recipe.Blocks.Any(b=>b.Enabled&&b.Track==actor))return null;
        var block=ActiveAuthoringBlock(actor);if(block is null)return VideoFrame(actor+"_idle",0,fallback);
        string key=ChoreographyBindings.VisualKey(actor,recipe.Id,block.Id);if(!videoClips.ContainsKey(key))return null;
        double u=Math.Clamp((sample.Time-block.Start)/(block.End-block.Start),0,1);
        if(block.Loop){double source=VideoPlan(key).SourceSeconds;u=((sample.Time-block.Start)*block.Speed%source)/source;}
        double sourceAt=block.SourceFrom+(block.SourceTo-block.SourceFrom)*u;
        if(!VideoPlan(key).ExactFrames&&recipe.Marker(recipe.IsClash?"contact":"impact").Block==block.Id){
            var plan=VideoPlan(key);double sourceContact=plan.FrameFraction(plan.ImpactFrame);
            double contact=Math.Clamp((recipe.Contact-block.Start)/(block.End-block.Start),.001,.999);
            if(sourceContact>=block.SourceFrom&&sourceContact<=block.SourceTo)
                sourceAt=u<=contact?block.SourceFrom+(sourceContact-block.SourceFrom)*u/contact:sourceContact+(block.SourceTo-sourceContact)*(u-contact)/(1-contact);
        }
        return VideoFrame(key,sourceAt,fallback);
    }
    public void SeekAuthoringRecipe(string id,double time){
        if(!IsToolPreview)throw new InvalidOperationException("Busca somente na prévia.");
        StartToolPreview(previewPlayerSkill,previewEnemySkill,previewFaces);PreviewPauseAfterAction=false;paused=false;
        RunToolSeek(()=>{int steps=0;while(Busy&&steps++<3600){var sample=ActiveAuthoring("player");if(sample.Recipe?.Id!=id)sample=ActiveAuthoring("enemy");if(sample.Recipe?.Id==id&&sample.Time>=time)break;AdvanceToolPreview(1.0/60);}});
        paused=true;
    }
    public void SeekAuthoringAction(string actor,int coin,int exchange){
        StartToolPreview(previewPlayerSkill,previewEnemySkill,previewFaces);PreviewPauseAfterAction=false;paused=false;
        RunToolSeek(()=>{int steps=0;while(Busy&&steps++<3600){bool at=exchange>0?SharedExchange?.Begin.Exchange==exchange:activeStep?.Actor==actor&&activeStep.Coin?.OriginalIndex==coin&&activeStep.Section=="Attack";if(at)break;AdvanceToolPreview(1.0/60);}});
        paused=true;
    }
    private ActorRender ApplyAuthoringTransform(ActorRender render,bool player){
        var b=ActiveAuthoringBlock(player?"player":"enemy");if(b is null)return render;
        var pose=render.Pose;pose=pose with{X=pose.X+(float)b.OffsetX,Y=pose.Y+(float)b.OffsetY,ScaleX=pose.ScaleX*(float)b.Scale*(b.Flip?-1:1),ScaleY=pose.ScaleY*(float)b.Scale};
        return render with{Pose=pose};
    }
    private void RebuildAuthoringPresentation(){
        foreach(var rig in motionRigs.Values){RemoveChild(rig);rig.QueueFree();}motionRigs.Clear();
        foreach(var actor in new[]{"player","enemy"}){
            var doc=actor=="player"?editorCharacter:enemyCharacter;string? id=actor=="player"?PlayerCharacterId:EnemyCharacterId;
            if(doc is not null&&id is not null){var disk=CharacterLibrary.Read(ProjectSettings.GlobalizePath("res://CharacterLibrary"),id);doc["animations"]=disk["animations"]!.DeepClone();}
        }
        videoClips.Clear();videoGeometry.Clear();videoPlans.Clear();LoadVideoClips();InitializeDirector();ResetDirector();
    }
    public void PlaceToolActor(string actor,Vector2 point){
        if(!IsToolPreview)return;var spawn=actor=="player"?cinema.Profile.Ally:cinema.Profile.Enemy;spawn.X=point.X;spawn.Y=point.Y;cinema.Reset();ResetTrackingCamera();QueueRedraw();
    }
    public void SetAuthoringView(bool arenaOnly,CombatCinemaFraming? camera){
        ToolArenaOnly=arenaOnly;
        ToolEditCamera=camera;
        controls.Visible=!arenaOnly;
        if(!arenaOnly&&ToolShowReferenceHud){BuildReferenceHud();RefreshReferenceGeometry();}
        QueueRedraw();
    }
}
