using Godot;
using Threadbound.Presentation;

public partial class DuelView {
    public CombatCinemaProfile? CinematicOverride;
    public event Action? CombatManagerRequested;
    private readonly CombatCinematicDirector cinema=new();private CinematicScreenEffects cinemaEffects=null!;private float cinemaCenterY=371;
    public CombatCinematicDirector CinematicState=>cinema;
    private bool CinemaEnabled=>cinema.Profile.Enabled;
    private bool CinematicHolding=>CinemaEnabled&&cinema.HoldRemaining>0;
    private CombatCinemaProfile ReadCinematicProfile(){
        string? arg=OS.GetCmdlineUserArgs().FirstOrDefault(x=>x.StartsWith("--cinematic-profile="));string path=arg is null?CombatCinemaStore.EncounterPath(ProjectSettings.GlobalizePath("res://")):arg["--cinematic-profile=".Length..];
        return CinematicOverride??(File.Exists(path)?CombatCinemaStore.Load(path):new CombatCinemaProfile());
    }
    private void InitializeCinematic(){
        cinema.Configure(ReadCinematicProfile());
        ConfigureCharacterDash();
        cinemaEffects=new CinematicScreenEffects{Position=new(0,137),Size=new(1440,468),Director=cinema};controls.AddChild(cinemaEffects);controls.MoveChild(cinemaEffects,0);
        AddButton("CombatManager","Gerenciar combate",new(550,600,200,32),()=>{if(!Busy)CombatManagerRequested?.Invoke();});
    }
    public void SyncMosaicLive(CombatMosaicSettings mosaic){cinema.Profile.Mosaic=mosaic;clashDirector?.ConfigureMosaic(mosaic);if(cinemaHudView is not null){cinemaHudView.Mosaic=mosaic;cinemaHudView.QueueRedraw();}QueueRedraw();}
    public void ApplyCinematic(CombatCinemaProfile profile){if(Busy)return;profile.Validate();ValidateTrackingProfile(profile);bool reload=System.Text.Json.JsonSerializer.Serialize(cinema.Profile.Choreography)!=System.Text.Json.JsonSerializer.Serialize(profile.Choreography);cinema.Configure(profile);clashDirector?.ConfigureMosaic(profile.Mosaic);ResetTrackingCamera();SyncReferenceHudMode();CinematicOverride=profile.Copy();if(reload)RebuildAuthoringPresentation();ConfigureCharacterDash();ResetRulerChoreography();QueueRedraw();}
    private void TickCinematic(double delta){if(!CinemaEnabled)return;float dt=(float)delta*(paused?0:PlaybackSpeed);cinemaDelta=dt;if(cameraProbeActive)return;bool action=activeStep?.Section=="Attack";float contact=(float)(SharedExchange?.Contact??.15);if(action&&activeRig?.Definition is{} definition){var s=definition.Sections["Attack"];contact=(float)(s.Markers["impact"]-s.Start);}cinema.Tick(dt,Busy&&activeStep?.Clip!="@recovery"&&(!CinemaHudEnabled||cinemaHud.CameraAllowed(cinema.Profile.CinematicHud)),SharedExchange is not null||action,contact);if(cinema.Phase=="Dash")foreach(var rig in motionRigs.Values)rig.Player.SpeedScale=0;}
    private System.Text.Json.Nodes.JsonNode? ActiveUsage(bool player){if(ActiveAuthoringBlock(player?"player":"enemy") is not null)return null;string actor=player?"player":"enemy";if(SharedExchange is{} block&&block.Begin.Ruleset=="threadbound-v2"&&block.Rolls.Any(r=>r.Actor==actor))return editorVisuals?.GetValueOrDefault(VisualCoinKey(block.Action(actor).Coin))?["usage_timing"];if((player?editorCharacter:enemyCharacter) is not null&&activeStep?.Actor==actor&&activeStep.Coin is{} coin&&activeStep.Section=="Attack")return editorVisuals?.GetValueOrDefault(DuelVisualLibrary.CoinKey(actor,activeStep.Skill,coin.OriginalIndex,coin.Heads))?["usage_timing"];return null;}
    private ActorRender ScaleCinematicActor(ActorRender render,bool player){var d=render.Definition;var pose=render.Pose;var usage=ActiveUsage(player);float usageScale=(float)EditorDuelCatalog.Number(usage,"scale",1);pose=pose with{ScaleX=pose.ScaleX*usageScale*d.ScaleX,ScaleY=pose.ScaleY*usageScale*d.ScaleY};float scale=1;if(CinemaEnabled){var spawn=player?cinema.Profile.Ally:cinema.Profile.Enemy;scale=spawn.Scale;if(!Busy||cinema.Phase=="Return"){float flip=(player?spawn.FaceRight:!spawn.FaceRight)?1:-1;pose=pose with{ScaleX=pose.ScaleX*flip};}}return ApplyAuthoringTransform(render with{Pose=pose,Definition=new ActorVisualDefinition{Height=d.Height*scale,PivotX=d.PivotX,PivotY=d.PivotY,Clearance=d.Clearance,ScaleX=d.ScaleX,ScaleY=d.ScaleY}},player);}
    private Vector2 CinematicRoot(bool player){if(RulerChoreographyEnabled)return new Vector2(player?rulerPlayerX:rulerEnemyX,cinema.Profile.MeetingY)+(player?probePlayer:probeEnemy);var p=cinema.Profile;float x=player?cinema.PlayerX:cinema.EnemyX,y=player?cinema.PlayerY:cinema.EnemyY;
        if(cinema.Phase=="Combat"&&SharedExchange is not null){
            if(SharedExchange.Begin.Exchange==1&&SharedTime<SharedExchange.Contact)return new(p.MeetingX+(player?-1:1)*p.Separation/2,p.MeetingY);
            float sourceContact=Math.Max(1,Math.Max(SharedExchange?.PlayerSettings.ContactDistance??350,SharedExchange?.EnemySettings.ContactDistance??350));
            x=p.MeetingX+((player?ArenaFrame.PlayerX:ArenaFrame.EnemyX)-720)*p.Separation/sourceContact;y=p.MeetingY;
            float px=player?x:cinema.PlayerX,ex=player?cinema.EnemyX:x;cinema.TrackRoots(px,y,ex,y);
        }return new Vector2(x,y)+(player?probePlayer:probeEnemy);
    }
    private CombatCinemaFraming FrameCinematic(){if(IsToolPreview&&ToolEditCamera is{} edit)return edit;if(cinema.Profile.DynamicCamera.Enabled)return ApplyV6Camera(FrameDynamicCamera());var p=arenaPlacement.Player.Bounds;var e=arenaPlacement.Enemy.Bounds;var envelope=IncludeExtras(new(Math.Min(p.Left,e.Left),Math.Min(p.Top,e.Top),Math.Max(p.Right,e.Right),Math.Max(p.Bottom,e.Bottom)));if(AngelPresentation() is{} angel){var visual=videoGeometry.GetValueOrDefault(angel.Texture)??new ActorVisualDefinition();float h=visual.Height*cinema.Profile.Ally.Scale,w=h*angel.Texture.GetWidth()/angel.Texture.GetHeight();float ax=arenaPlacement.Player.X+80-w*visual.PivotX,ay=arenaPlacement.Player.Y-95-h*visual.PivotY;envelope=new(Math.Min(envelope.Left,ax),Math.Min(envelope.Top,ay),Math.Max(envelope.Right,ax+w),Math.Max(envelope.Bottom,ay+h));}var frame=CombatCinemaCamera.Fit(envelope.Left,envelope.Top,envelope.Right,envelope.Bottom,cinema.Profile,cinema.Blend,ArenaLogicalHeight);var shake=ImpactShakeOffset();if(shake!=Vector2.Zero){float left=Math.Min(p.Left,e.Left),right=Math.Max(p.Right,e.Right),half=(720-cinema.Profile.MarginX)/frame.Zoom;float low=right-half,high=left+half;float nextX=low<=high?Math.Clamp(frame.X+shake.X,low,high):frame.X;float top=Math.Min(p.Top,e.Top),bottom=Math.Max(p.Bottom,e.Bottom),halfY=(ArenaLogicalHeight/2-cinema.Profile.MarginY)/frame.Zoom;float lowY=bottom-halfY,highY=top+halfY;float nextY=lowY<=highY?Math.Clamp(frame.Y+shake.Y,lowY,highY):frame.Y;frame=frame with{X=nextX,Y=nextY};}return ApplyV6Camera(frame);}
}
