using Godot;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public partial class DuelView {
    private readonly Dictionary<string,(SpriteSourceInfo Source,Texture2D Texture)> afterimageTextures=new();
    private readonly HashSet<string> presentationWarnings=[];
    private string contactAction="";
    private Vector2 contactPlayerShift,contactEnemyShift,contactFromPlayer,contactFromEnemy,contactToPlayer,contactToEnemy;
    private double contactReturnAt=-1;
    private readonly List<object> visualContactTrace=[];
    private string contactRecorded="";
    private double authoredRecoverySeconds;
    private bool captureCharacterPresentation;
    private readonly List<object> characterPresentationFrames=[];
    public void BeginPresentationCapture(){characterPresentationFrames.Clear();visualContactTrace.Clear();captureCharacterPresentation=true;}
    public void EndPresentationCapture()=>captureCharacterPresentation=false;
    public string GetCombatProgress()=>System.Text.Json.JsonSerializer.Serialize(new{Busy,Phase=Session.Phase,Round=Session.Round,PlayerHp=displayed.Player.Hp,EnemyHp=displayed.Enemy.Hp,Frames=characterPresentationFrames.Count});
    private void RecordCharacterPresentation(bool player){
        if(!captureCharacterPresentation||!Busy)return;string actor=player?"player":"enemy";if(!CurrentSprite(actor,out var animation,out var frame,out int index))return;double now=CharacterClipMilliseconds(actor,animation);
        var activeGhosts=CharacterDirectorData.Ghosts(animation).Where(g=>now>=g.Start&&now<g.Start+CharacterAnimationProfile.Number(g.Layer,"duration_ms",CharacterAnimationProfile.Number(g.Frame,"duration_ms",120))).Select(g=>new{Id=CharacterAnimationProfile.Text(g.Layer,"id"),Sprite=CharacterAnimationProfile.Text(g.Layer,"sprite"),Opacity=CharacterAnimationProfile.Number(g.Layer,"opacity",.35)}).ToArray();
        characterPresentationFrames.Add(new{Frame=Engine.GetProcessFrames(),Actor=actor,Key=RenderedSprites[actor].Key,SpriteFrame=index,Sprite=CharacterAnimationProfile.Text(frame,"sprite"),TimeMs=now,DurationMs=CharacterAnimationProfile.Milliseconds(animation),Phase=cinema.Phase,Section=activeStep?.Section,Coin=activeStep?.Coin?.OriginalIndex,Exact=CharacterAnimationProfile.Authored(animation),Ghosts=activeGhosts});
    }
    private Texture2D GhostTexture(string path){
        var info=SpriteSourceMetadata.Read(path);if(afterimageTextures.TryGetValue(path,out var cached)&&cached.Source==info)return cached.Texture;
        using var image=Image.LoadFromFile(ProjectSettings.GlobalizePath(path));var texture=ImageTexture.CreateFromImage(image);afterimageTextures[path]=(info,texture);return texture;
    }
    private bool CurrentSprite(string actor,out JsonObject animation,out JsonObject frame,out int index){
        animation=frame=null!;index=0;if(!RenderedSprites.TryGetValue(actor,out var sample)||editorVisuals?.TryGetValue(sample.Key,out var found)!=true)return false;animation=found!;
        index=Math.Clamp(sample.Frame,0,animation!["frames"]!.AsArray().Count-1);frame=animation["frames"]![index]!.AsObject();return true;
    }
    private double CharacterClipMilliseconds(string actor,JsonObject animation){
        if(RenderedSprites.TryGetValue(actor,out var sample)&&renderedFrameProgress.TryGetValue(actor,out var fp)&&fp.Key==sample.Key&&fp.Frame==sample.Frame&&animation["frames"] is JsonArray fs&&fs.Count>0){
            int target=Math.Clamp(fp.Frame,0,fs.Count-1);
            double startMs=0;
            for(int i=0;i<target;i++)startMs+=Math.Max(1.0,CharacterAnimationProfile.Number(fs[i],"duration_ms",120.0));
            double frameDur=Math.Max(1.0,CharacterAnimationProfile.Number(fs[target],"duration_ms",120.0));
            return startMs+Math.Clamp(fp.LocalFraction,0.0,1.0)*frameDur;
        }
        if(CinemaEnabled&&cinema.Phase=="Dash")return cinema.DashProgress*cinema.DashDuration*1000;
        if(RenderedSprites.GetValueOrDefault(actor)?.Key==actor+"_hit"&&IncomingReactionTime(actor) is{} incoming)return Math.Max(0,incoming)*1000;
        if(RenderedSprites.GetValueOrDefault(actor)?.Key==actor+"_hit"&&clock-contactAt>=0)return(clock-contactAt)*1000;
        if(activeStep?.Clip=="@recovery")return(activeRig?.PlaybackPosition??0)*1000;
        var authored=ActiveAuthoring(actor);if(authored.Recipe is not null&&authored.Recipe.Actor==actor)return Math.Max(0,authored.Time*1000);
        if(activeStep?.Actor==actor&&activeStep.Section=="Attack"&&activeRig?.Definition is{} definition)return (activeRig.PlaybackPosition-definition.Sections["Attack"].Start)*1000;
        return(clock*1000)%Math.Max(1,CharacterAnimationProfile.Milliseconds(animation));
    }
    private double? IncomingReactionTime(string actor){
        if(activeStep?.Section!="Attack"||activeStep.Actor==actor||activeRig?.Definition is not{} definition||!videoClips.ContainsKey(actor+"_hit")||!VideoPlan(actor+"_hit").ExactFrames)return null;
        var section=definition.Sections["Attack"];return activeRig.PlaybackPosition-section.Markers["impact"]+VideoPlan(actor+"_hit").Contact;
    }
    private float CharacterTransitionAlpha(bool player){
        if(!CurrentSprite(player?"player":"enemy",out var animation,out var frame,out _))return 1;
        double ms=CharacterAnimationProfile.Number(frame,"transition_ms",0);return ms<=0?1:(float)Math.Clamp((CharacterClipMilliseconds(player?"player":"enemy",animation)-CharacterAnimationProfile.Number(frame,"segment_start_ms",0))/ms,0,1);
    }
    private void DrawCharacterAfterimages(bool player,ActorRender render,ActorRenderPlacement place,bool front)
        => DrawCharacterAfterimagesOn(this,player,render,place,front);
    private void DrawCharacterAfterimagesOn(CanvasItem target,bool player,ActorRender render,ActorRenderPlacement place,bool front){
        string actor=player?"player":"enemy";if(!CurrentSprite(actor,out var animation,out var frame,out _))return;
        var ghosts=CharacterDirectorData.Ghosts(animation).ToArray();bool transition=frame["transition_from"] is not null&&CharacterTransitionAlpha(player)<1;
        if(ghosts.Length==0&&!transition)return;
        var source=SpriteSourceMetadata.Read(frame["sprite"]!.ToString());float ratio=render.Definition.Height/render.Texture.GetHeight();var size=new Vector2(source.Width,source.Height);
        var origin=CharacterAnimationProfile.Origin(animation,frame);float ox=(float)origin.X,oy=(float)origin.Y;var anchor=size*new Vector2(ox,oy);var canvas=new Rect2(-anchor*ratio,size*ratio);double now=CharacterClipMilliseconds(actor,animation);
        ArenaTransformOn(target,new(place.X,place.Y),render.Angle,new(render.Pose.ScaleX*(player?1:-1),render.Pose.ScaleY));
        foreach(var item in ghosts.OrderBy(g=>CharacterAnimationProfile.Number(g.Layer,"order",-1))){
            var g=item.Layer;double duration=CharacterAnimationProfile.Number(g,"duration_ms",CharacterAnimationProfile.Number(item.Frame,"duration_ms",120));if(now<item.Start||now>=item.Start+duration||(CharacterAnimationProfile.Number(g,"order",-1)>0)!=front)continue;
            var texture=GhostTexture(g["sprite"]!.ToString());var bounds=SpriteSourceMetadata.Read(g["sprite"]!.ToString()).Used;AfterimageDrawing.Draw(target,AfterimageDrawing.Layer(g,texture,new(bounds.Position,bounds.Size),size,anchor),canvas,anchor,ratio);
        }
        if(!front&&transition){var g=AfterimageDefinition.Create(frame["transition_from"]!.ToString(),1,source.Width,source.Height,ox,oy);g["opacity"]=1-CharacterTransitionAlpha(player);var texture=GhostTexture(g["sprite"]!.ToString());var b=SpriteSourceMetadata.Read(g["sprite"]!.ToString()).Used;AfterimageDrawing.Draw(target,AfterimageDrawing.Layer(g,texture,new(b.Position,b.Size),size,anchor),canvas,anchor,ratio);}
        LocalTransformOn(target,Vector2.Zero,0,Vector2.One);
    }

    private void DrawCharacterVfx(bool player,ActorRender render,ActorRenderPlacement place,bool front,bool additivePass)
        => DrawCharacterVfxOn(this,player,render,place,front,additivePass);

    private void DrawCharacterVfxOn(CanvasItem target,bool player,ActorRender render,ActorRenderPlacement place,bool front,bool additivePass)
    {
        string actor=player?"player":"enemy";
        if(!CurrentSprite(actor,out _,out var frame,out _))return;
        if(frame["vfx"] is not JsonArray vfxArr||vfxArr.Count==0)return;

        string charSpritePath=frame["sprite"]?.ToString()??"";
        var source=SpriteSourceMetadata.Read(charSpritePath);
        var used=source.Used.HasArea()?source.Used:new Rect2I(0,0,Math.Max(1,source.Width),Math.Max(1,source.Height));
        Vector2 charTexSize=new(Math.Max(1,source.Width),Math.Max(1,source.Height));
        float ratio=render.Definition.Height/Math.Max(1f,render.Texture.GetHeight());
        bool mirrored=actor=="enemy";
        bool effectiveMirror=mirrored^(render.Pose.ScaleX<0);

        foreach(var vfxNode in FrameVfxDrawing.OrderedLayers(frame,frontOnly:front,backOnly:!front))
        {
            var p=FrameVfxDefinition.Resolve(vfxNode,charTexSize.X*0.5,charTexSize.Y*0.5);
            if((p.Blend=="add")!=additivePass)continue;
            var tex=FrameVfxDrawing.LoadTexture(vfxNode["sprite"]?.ToString()??"");
            if(tex is null)continue;

            float lx=((mirrored?used.End.X-(float)p.X:(float)p.X-used.Position.X)-render.Definition.PivotX*used.Size.X)*ratio;
            float ly=((float)p.Y-used.Position.Y-render.Definition.PivotY*used.Size.Y)*ratio;
            Vector2 worldCenter=new Vector2(place.X,place.Y)+new Vector2(lx*render.Pose.ScaleX,ly*render.Pose.ScaleY).Rotated(render.Angle);

            Vector2 baseCharPx=FrameVfxDrawing.BaseSizeInCharPixels(tex.GetSize(),charTexSize);
            float vw=Math.Max(1f,baseCharPx.X*(float)p.ScaleX*ratio*MathF.Abs(render.Pose.ScaleX));
            float vh=Math.Max(1f,baseCharPx.Y*(float)p.ScaleY*ratio*MathF.Abs(render.Pose.ScaleY));
            float vfxRot=Mathf.DegToRad((float)p.RotationDeg)*(effectiveMirror?-1f:1f);

            ArenaTransformOn(target,worldCenter,render.Angle+vfxRot,new Vector2(effectiveMirror?-1f:1f,1f));
            target.DrawTextureRect(tex,new Rect2(-vw*0.5f,-vh*0.5f,vw,vh),false,new Color(1f,1f,1f,(float)p.Opacity));
        }
        LocalTransformOn(target,Vector2.Zero,0,Vector2.One);
    }
    private void WarnPresentation(string key,string message){if(!presentationWarnings.Add(key))return;GD.PushWarning(message);notice=message;}
    private (ContactPoint Local,bool Explicit)? ContactSample(string actor,string kind,bool reference){
        string key=actor+"_idle";JsonObject? animation=null;int index=0;
        if(RulerChoreographyEnabled&&kind=="receiver"){
            string? defKey=null;
            if(SharedExchange is{} ex){
                if(ex.Rolls.Any(r=>r.Actor==actor)){var c=ex.Action(actor).Coin;defKey=ResolveDefenseClip(actor,c.Skill,c.OriginalIndex);}
                else if(ex.Rolls.Any(r=>r.Actor!=actor)){defKey=ResolveDefenseClip(actor,ResolveDefenderSkillId(actor),ex.Begin.Exchange);}
            }
            else if(activeStep?.Section=="Attack"&&activeStep.Actor!=actor&&activeStep.Coin is{} c){defKey=ResolveDefenseClip(actor,ResolveDefenderSkillId(actor),c.OriginalIndex);}
            if(defKey is not null&&editorVisuals?.TryGetValue(defKey,out var defAnim)==true&&videoClips.ContainsKey(defKey)){
                key=defKey;animation=defAnim;
                int redIdx=CharacterAnimationProfile.FirstReceiverContactFrame(defAnim);
                index=redIdx>=0?redIdx:VideoPlan(defKey).ImpactFrame;
            }
        }
        if(animation is null){
            if(reference&&SharedExchange is{} exchange&&exchange.Rolls.Any(r=>r.Actor==actor)){
                var coin=exchange.Action(actor).Coin;var recipe=animationData.Clip(coin.Clip).Choreography;key=recipe is null?VisualCoinKey(coin):ChoreographyBindings.VisualKey(actor,recipe.Id,recipe.Blocks.First(b=>b.Track==actor).Id);
            }else if(reference&&activeStep?.Actor==actor&&activeStep.Coin is{} coin&&activeStep.Section=="Attack"){
                var recipe=activeRig?.Definition?.Choreography;key=recipe is null?VisualCoinKey(coin):ChoreographyBindings.VisualKey(actor,recipe.Id,recipe.Blocks.First(b=>b.Track==actor).Id);
            }else if(reference&&kind=="receiver"&&videoClips.ContainsKey(actor+"_hit")){key=actor+"_hit";}
            else if(CurrentSprite(actor,out var current,out _,out var currentIndex)){animation=current;index=currentIndex;key=RenderedSprites[actor].Key;}
            if(animation is null){
                if(editorVisuals?.TryGetValue(key,out animation)!=true||animation is null||!videoClips.ContainsKey(key))return null;
                int impactIdx=Math.Clamp(VideoPlan(key).ImpactFrame,0,Math.Max(0,animation["frames"]!.AsArray().Count-1));
                if(RulerChoreographyEnabled&&kind=="offense"){
                    if(animation["frames"]![impactIdx]?["contacts"]?["offense"] is not null)index=impactIdx;
                    else if(CharacterAnimationProfile.LastOffenseContactFrame(animation) is int lastY&&lastY>=0)index=lastY;
                    else if(CharacterAnimationProfile.FirstOffenseContactFrame(animation) is int firstY&&firstY>=0)index=firstY;
                    else index=impactIdx;
                }else{
                    index=impactIdx;
                }
            }
        }
        var frame=animation!["frames"]![Math.Clamp(index,0,animation["frames"]!.AsArray().Count-1)]!;var contact=frame["contacts"]?[kind];bool declared=contact is not null;
        if(!declared&&kind=="offense")return null;
        var info=SpriteSourceMetadata.Read(frame["sprite"]!.ToString());var used=info.Used.HasArea()?info.Used:new Rect2I(0,0,info.Width,info.Height);
        if(!declared){
            // An old opponent can still receive a configured attack. Its body
            // envelope is the explicit, identified compatibility fallback.
            contact=new JsonObject{["x"]=used.GetCenter().X,["y"]=used.GetCenter().Y,["radius"]=8};
            if(reference)WarnPresentation(actor+"/receiver/"+key,"Contato receptor ausente em "+(actor=="player"?catalog.Player.Name:catalog.Enemy.Name)+"; usando centro visual do corpo.");
        }
        var texture=videoClips[key][Math.Clamp(index,0,videoClips[key].Length-1)];var geometry=videoGeometry[texture];var render=actor=="player"?playerRender:enemyRender;float spawn=CinemaEnabled?(actor=="player"?cinema.Profile.Ally.Scale:cinema.Profile.Enemy.Scale):1;
        var pixel=new ContactPoint((float)CharacterAnimationProfile.Number(contact,"x",0),(float)CharacterAnimationProfile.Number(contact,"y",0),(float)CharacterAnimationProfile.Number(contact,"radius",8));
        var local=VisualContactAlignment.Local(pixel,new(used.Position.X,used.Position.Y,used.End.X,used.End.Y),geometry.PivotX,geometry.PivotY,geometry.Height*spawn/texture.GetHeight(),actor=="enemy",render.Pose.ScaleX,render.Pose.ScaleY);
        return(local,declared);
    }

    private Vector2? ResolveYellowContactWorld(string actor)
    {
        if (arenaPlacement is null) return null;
        if (!CurrentSprite(actor, out _, out var frame, out _)) return null;
        if (frame["contacts"]?["offense"] is not { } contact) return null;
        string spritePath = frame["sprite"]?.ToString() ?? "";
        if (string.IsNullOrEmpty(spritePath)) return null;

        var render = actor == "player" ? playerRender : enemyRender;
        var place = actor == "player" ? arenaPlacement.Player : arenaPlacement.Enemy;
        var info = SpriteSourceMetadata.Read(spritePath);
        var used = info.Used.HasArea() ? info.Used : new Rect2I(0, 0, Math.Max(1, info.Width), Math.Max(1, info.Height));
        float ratio = render.Definition.Height / Math.Max(1f, render.Texture.GetHeight());
        bool mirrored = actor == "enemy";
        float px = (float)CharacterAnimationProfile.Number(contact, "x", 0);
        float py = (float)CharacterAnimationProfile.Number(contact, "y", 0);
        float lx = ((mirrored ? used.End.X - px : px - used.Position.X) - render.Definition.PivotX * used.Size.X) * ratio;
        float ly = (py - used.Position.Y - render.Definition.PivotY * used.Size.Y) * ratio;
        return new Vector2(place.X, place.Y) + new Vector2(lx * render.Pose.ScaleX, ly * render.Pose.ScaleY).Rotated(render.Angle);
    }
    private void ApplyCharacterContactAlignment(){
        if(!Busy&&cinema.Phase=="Normal"){contactPlayerShift=contactEnemyShift=Vector2.Zero;contactAction="";contactReturnAt=-1;return;}
        if(cinema.Phase=="Dash")return;
        if(RulerChoreographyEnabled){
            var st=EvaluateActiveCoinRulerState();
            string rKey=SharedExchange is{} rex?"clash/"+rex.Id:activeStep?.Section is "Attack" or "Finisher"&&activeStep.Coin is{} rc?rc.CoinId:activeStep?.Clip=="@passive"?(!string.IsNullOrEmpty(activeStep.ActionKey)?activeStep.ActionKey:$"passive/{activeStep.Actor}/{activeStep.Skill}"):"";
            if(rKey.Length>0&&rKey!=contactAction){contactAction=rKey;contactFromPlayer=contactToPlayer=contactPlayerShift;contactFromEnemy=contactToEnemy=contactEnemyShift;contactReturnAt=-1;}
            if(!st.Valid||st.InPrep||!st.InCollisionWindow){
                contactPlayerShift=contactEnemyShift=Vector2.Zero;
                return;
            }
            float alignWeight=1f-(float)Math.Clamp(st.PushProgress/0.65,0.0,1.0);
            bool shared=SharedExchange is not null;
            bool pAtk=st.Attacker=="player";
            string pKind=st.IsTie?"offense":pAtk?"offense":"receiver";
            string eKind=st.IsTie?"offense":!pAtk?"offense":"receiver";
            var p=ContactSample("player",pKind,false)??ContactSample("player",pKind,true);
            var e=ContactSample("enemy",eKind,false)??ContactSample("enemy",eKind,true);
            if(p is{} pp&&e is{} ee&&pp.Explicit&&ee.Explicit){
                var a=arenaPlacement.Player;var b=arenaPlacement.Enemy;
                var delta=VisualContactAlignment.Solve(pp.Local with{X=pp.Local.X+a.X,Y=pp.Local.Y+a.Y},ee.Local with{X=ee.Local.X+b.X,Y=ee.Local.Y+b.Y},shared,pAtk);
                float maxReach=rulerStepW*0.35f;
                float shiftP=Math.Clamp(delta.PlayerX*alignWeight,-maxReach,maxReach);
                float shiftE=Math.Clamp(delta.EnemyX*alignWeight,-maxReach,maxReach);
                float minSep=MathF.Max(rulerStepW*0.78f,96f);
                float sep=(b.X+shiftE)-(a.X+shiftP);
                if(sep<minSep){
                    float deficit=minSep-sep;
                    if(st.IsTie){shiftP-=deficit*0.5f;shiftE+=deficit*0.5f;}
                    else if(pAtk){shiftP-=deficit;}
                    else{shiftE+=deficit;}
                }
                contactPlayerShift=new Vector2(shiftP,0);
                contactEnemyShift=new Vector2(shiftE,0);
            }else{
                contactPlayerShift=contactEnemyShift=Vector2.Zero;
            }
            arenaPlacement=new(
                arenaPlacement.Player with{X=arenaPlacement.Player.X+contactPlayerShift.X,Bounds=arenaPlacement.Player.Bounds.Offset(contactPlayerShift.X,0)},
                arenaPlacement.Enemy with{X=arenaPlacement.Enemy.X+contactEnemyShift.X,Bounds=arenaPlacement.Enemy.Bounds.Offset(contactEnemyShift.X,0)});
            playerWorldRoot+=contactPlayerShift;enemyWorldRoot+=contactEnemyShift;
            if(alignWeight>=0.98f&&rKey.Length>0&&contactRecorded!=rKey&&p is{} pp2&&e is{} ee2){
                contactRecorded=rKey;
                var pa=new Vector2(arenaPlacement.Player.X+pp2.Local.X,arenaPlacement.Player.Y+pp2.Local.Y);
                var pb=new Vector2(arenaPlacement.Enemy.X+ee2.Local.X,arenaPlacement.Enemy.Y+ee2.Local.Y);
                visualContactTrace.Add(new{Action=rKey,Frame=Engine.GetProcessFrames(),Player=new{pa.X,pa.Y},Enemy=new{pb.X,pb.Y},Distance=pa.DistanceTo(pb),Radius=pp2.Local.Radius+ee2.Local.Radius});
            }
            return;
        }
        string key="";bool sharedLegacy=false,playerAttacks=true;double progress=1;
        if(SharedExchange is{} ex){key="clash/"+ex.Id;sharedLegacy=true;playerAttacks=ex.Result.Actor!="enemy";progress=SharedTime/Math.Max(.003,ex.Contact);}
        else if(activeStep?.Section=="Attack"&&activeStep.Coin is{} coin&&activeRig?.Definition is{} definition){key=coin.CoinId;playerAttacks=activeStep.Actor=="player";var section=definition.Sections["Attack"];progress=(activeRig.PlaybackPosition-section.Start)/Math.Max(.003,section.Markers["impact"]-section.Start);}
        bool Defense(string actor)=>sharedLegacy&&(!SharedExchange!.Rolls.Any(r=>r.Actor==actor)||SharedExchange.Action(actor).Coin.Variant is "destroyed" or "defeat");
        string pKindLegacy=Defense("player")?"receiver":sharedLegacy||playerAttacks?"offense":"receiver";
        string eKindLegacy=Defense("enemy")?"receiver":sharedLegacy||!playerAttacks?"offense":"receiver";
        if(key.Length>0&&key!=contactAction){
            contactAction=key;contactFromPlayer=contactToPlayer=contactPlayerShift;contactFromEnemy=contactToEnemy=contactEnemyShift;contactReturnAt=-1;
        }
        if(key.Length>0&&contactRecorded!=key){
            var p=ContactSample("player",pKindLegacy,true);var e=ContactSample("enemy",eKindLegacy,true);
            if(p is{} pp&&e is{} ee&&(pp.Explicit||ee.Explicit)){
                var a=arenaPlacement.Player;var b=arenaPlacement.Enemy;var delta=VisualContactAlignment.Solve(pp.Local with{X=pp.Local.X+a.X+contactFromPlayer.X,Y=pp.Local.Y+a.Y+contactFromPlayer.Y},ee.Local with{X=ee.Local.X+b.X+contactFromEnemy.X,Y=ee.Local.Y+b.Y+contactFromEnemy.Y},sharedLegacy,playerAttacks);
                float dyP=catalog?.Policy=="threadbound-v2"?0:delta.PlayerY;
                float dyE=catalog?.Policy=="threadbound-v2"?0:delta.EnemyY;
                contactToPlayer=contactFromPlayer+new Vector2(delta.PlayerX,dyP);contactToEnemy=contactFromEnemy+new Vector2(delta.EnemyX,dyE);
            }else{
                contactToPlayer=Vector2.Zero;contactToEnemy=Vector2.Zero;
            }
        }
        if(key.Length>0){float t=Math.Clamp((float)progress,0,1);t=t*t*(3-2*t);contactPlayerShift=contactFromPlayer.Lerp(contactToPlayer,t);contactEnemyShift=contactFromEnemy.Lerp(contactToEnemy,t);}
        float fade=1;if(!Busy&&cinema.Phase=="Return"){if(contactReturnAt<0)contactReturnAt=clock;fade=1-Math.Clamp((float)((clock-contactReturnAt)/Math.Max(.01,cinema.Profile.ReturnSeconds)),0,1);}
        ActorRenderPlacement Shift(ActorRenderPlacement p,Vector2 delta)=>p with{X=p.X+delta.X*fade,Y=p.Y+delta.Y*fade,Bounds=p.Bounds.Offset(delta.X*fade,delta.Y*fade)};
        arenaPlacement=new(Shift(arenaPlacement.Player,contactPlayerShift),Shift(arenaPlacement.Enemy,contactEnemyShift));playerWorldRoot+=contactPlayerShift*fade;enemyWorldRoot+=contactEnemyShift*fade;
        if(progress>=1&&key.Length>0&&contactRecorded!=key){contactRecorded=key;var p=ContactSample("player",pKindLegacy,false);var e=ContactSample("enemy",eKindLegacy,false);if(p is{} pp&&e is{} ee){var a=new Vector2(arenaPlacement.Player.X+pp.Local.X,arenaPlacement.Player.Y+pp.Local.Y);var b=new Vector2(arenaPlacement.Enemy.X+ee.Local.X,arenaPlacement.Enemy.Y+ee.Local.Y);visualContactTrace.Add(new{Action=key,Frame=Engine.GetProcessFrames(),Player=new{a.X,a.Y},Enemy=new{b.X,b.Y},Distance=a.DistanceTo(b),Radius=pp.Local.Radius+ee.Local.Radius});}}
    }
    private void ResetCharacterContactAlignment(){contactAction=contactRecorded="";contactPlayerShift=contactEnemyShift=contactFromPlayer=contactFromEnemy=contactToPlayer=contactToEnemy=Vector2.Zero;contactReturnAt=-1;visualContactTrace.Clear();}
    private void ConfigureCharacterDash(){
        double length=0;foreach(var actor in new[]{"player","enemy"})if(editorVisuals?.TryGetValue(actor+"_dash",out var clip)==true&&CharacterAnimationProfile.Authored(clip))length=Math.Max(length,VideoPlan(actor+"_dash").Length);
        cinema.AuthoredDashSeconds=length>0?(float)length:null;
    }
    private void ConfigureCharacterRecovery(){
        authoredRecoverySeconds=0;
        foreach(var actor in new[]{"player","enemy"})foreach(var role in new[]{"recovery","hit"})if(editorVisuals?.TryGetValue(actor+"_"+role,out var clip)==true&&CharacterAnimationProfile.Authored(clip))authoredRecoverySeconds=Math.Max(authoredRecoverySeconds,VideoPlan(actor+"_"+role).Length);
        if(authoredRecoverySeconds>0){authoredRecoverySeconds=Math.Max(authoredRecoverySeconds,animationData.Beats["Recovery"]);motionRigs["beat"].ConfigureRecovery(authoredRecoverySeconds);}
    }
}
