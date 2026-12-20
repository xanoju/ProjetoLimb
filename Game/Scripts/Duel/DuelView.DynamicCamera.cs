using Godot;
using Threadbound.Presentation;

public partial class DuelView {
    private readonly DynamicTwoTargetCameraDirector twoTargetCamera=new();
    private readonly Dictionary<string,CombatActorVisualProfile> cinematicActors=[];
    private Vector2 playerWorldRoot,enemyWorldRoot;
    private float cinemaDelta;
    private ulong cameraFrameNumber=ulong.MaxValue;
    private DynamicCameraFrame? trackingFrame;
    // Test-only presentation offsets. The normal path leaves these at zero.
    private Vector2 probePlayer,probeEnemy;
    private void PrepareCinematicActors(){
        cinematicActors.Clear();var root=ProjectSettings.GlobalizePath("res://CharacterLibrary");
        bool normalizeV2=catalog?.Policy=="threadbound-v2";
        cinematicActors["player"]=CombatActorVisuals.Prepare(editorCharacter??CharacterLibrary.Read(root,GameApp.ResolveAvailableCombatCharacter(PlayerCharacterId)),CinematicOverride,"player",normalizeV2);
        cinematicActors["enemy"]=CombatActorVisuals.Prepare(enemyCharacter??CharacterLibrary.Read(root,GameApp.ResolveAvailableCombatCharacter(EnemyCharacterId,PlayerCharacterId)),CinematicOverride,"enemy",normalizeV2);
        ResetTrackingCamera();
        SyncActorThemeColorsToDirector();
        PrepareCutInFocus(true);
        PrepareCutInFocus(false);
    }
    private void ResetTrackingCamera(){twoTargetCamera.Reset();cameraFrameNumber=ulong.MaxValue;trackingFrame=null;}
    private float ActorVisualFacing(bool player)=>CinemaEnabled&&(!Busy||cinema.Phase=="Return")?((player?cinema.Profile.Ally:cinema.Profile.Enemy).FaceRight?1:-1):(player?1:-1);
    private void ValidateTrackingProfile(CombatCinemaProfile profile){
        if(!profile.Enabled||!profile.DynamicCamera.Enabled||cinematicActors.Count<2)return;
        void Check(float ax,float ay,float bx,float by){var f=new DynamicTwoTargetCameraDirector().Follow(new(ax,ay,CombatActorVisuals.Scaled(cinematicActors["player"].Area,profile.Ally.Scale)),new(bx,by,CombatActorVisuals.Scaled(cinematicActors["enemy"].Area,profile.Enemy.Scale,true)),profile.DynamicCamera,profile.ArenaBounds,1440,ArenaLogicalHeight,0);if(!f.Fits)throw new InvalidDataException("O zoom mínimo ou os limites do mapa não permitem enquadrar ambos os combatentes.");}
        Check(profile.Ally.X,profile.Ally.Y,profile.Enemy.X,profile.Enemy.Y);Check(profile.MeetingX-profile.Separation/2,profile.MeetingY,profile.MeetingX+profile.Separation/2,profile.MeetingY);
    }
    private CameraTarget TrackingTarget(bool player){
        var area=cinematicActors[player?"player":"enemy"].Area;
        if(player&&activeStep?.Skill=="angel_special"&&activeStep.Actor=="player"&&activeStep.Section is "Attack" or "Finisher"&&cinematicActors["player"].Summon is{} summon)area=CombatActorVisuals.Union(area,summon);
        if(!ReferenceHudActive&&CinemaHudEnabled&&cinemaHud.Blend>0)area=new(area.Left,area.Top-165*cinemaHud.Blend,area.Right,area.Bottom);
        var spawn=player?cinema.Profile.Ally:cinema.Profile.Enemy;
        var root=player?playerWorldRoot:enemyWorldRoot;
        return new(root.X,root.Y,CombatActorVisuals.Scaled(area,spawn.Scale,ActorVisualFacing(player)<0));
    }
    private Vector2 ImpactShakeOffset(){
        if(ReducedMotion||!CinemaEnabled)return Vector2.Zero;
        float duration=Math.Max(cinema.Profile.ShakeSeconds,.22f);
        float strength=cinema.Profile.Shake>0?cinema.Profile.Shake:14f;
        if(cinema.ImpactAge>=duration||strength<=0)return Vector2.Zero;
        float t=Math.Clamp(cinema.ImpactAge/duration,0,1);
        float decay=(1-t)*(1-t);
        // Directional kick along the blow (attackSide), damped spring back; small vertical drop only.
        float dir=attackSide==0?1f:attackSide;
        float spring=MathF.Cos(t*MathF.Tau*1.5f);
        return new(dir*spring*strength*decay,MathF.Sin(t*MathF.Tau*1.75f+.5f)*strength*.3f*decay);
    }
    public Vector2 CurrentShakeOffset => ReferenceHudActive && clashDirector != null
        ? (ReducedMotion ? Vector2.Zero : clashDirector.ShakeOffset) : ImpactShakeOffset();
    private CombatCinemaFraming FrameDynamicCamera(){
        if(cameraFrameNumber!=Engine.GetProcessFrames()||trackingFrame is null){
            var cameraSettings=cinema.Profile.DynamicCamera;if(CinemaHudEnabled&&Math.Abs(cinema.Profile.CinematicHud.CameraIntensity-1)>.0001f){cameraSettings=cinema.Profile.Copy().DynamicCamera;cameraSettings.MaxZoom=Math.Max(cameraSettings.MinZoom,Math.Min(4,cameraSettings.MaxZoom*(1+(cinema.Profile.CinematicHud.CameraIntensity-1)*cinemaHud.Blend)));}
            trackingFrame=twoTargetCamera.Follow(TrackingTarget(true),TrackingTarget(false),cameraSettings,cinema.Profile.ArenaBounds,1440,ArenaLogicalHeight,cinemaDelta,cinema.Profile.OffsetX,cinema.Profile.OffsetY);
            cameraFrameNumber=Engine.GetProcessFrames();
        }
        if(!trackingFrame.Fits)notice="Enquadramento incompatível com os limites de zoom/mapa. Reduza o zoom mínimo ou amplie a arena.";
        float x=trackingFrame.X,y=trackingFrame.Y;var shake=ReferenceHudActive && clashDirector != null ? Vector2.Zero : ImpactShakeOffset();
        if(shake!=Vector2.Zero&&trackingFrame.Fits){
            float half=720/trackingFrame.Zoom,halfY=ArenaLogicalHeight/(2*trackingFrame.Zoom);
            float low=Math.Max(cinema.Profile.ArenaLeft+half,trackingFrame.Targets.Right-half),high=Math.Min(cinema.Profile.ArenaRight-half,trackingFrame.Targets.Left+half);
            if(low<=high)x=Math.Clamp(x+shake.X,low,high);
            float lowY=Math.Max(cinema.Profile.ArenaTop+halfY,trackingFrame.Targets.Bottom-halfY),highY=Math.Min(cinema.Profile.ArenaBottom-halfY,trackingFrame.Targets.Top+halfY);
            if(lowY<=highY)y=Math.Clamp(y+shake.Y,lowY,highY);
        }
        return new(x,y,trackingFrame.Zoom);
    }
    private string? loadedBackgroundPath;
    private bool loadedBackgroundCampaign;
    private IAPunkParallaxArena? parallaxArena;
    public string? ActiveParallaxArenaId => parallaxArena?.ArenaId;

    private void SyncArenaBackdrop(){
        string requested = cinema.Profile.Background ?? "";
        if (loadedBackgroundPath == requested && loadedBackgroundCampaign == IsCampaignEncounter) return;
        loadedBackgroundPath = requested;
        loadedBackgroundCampaign = IsCampaignEncounter;
        parallaxArena = IAPunkParallaxArena.TryResolve(requested, IsCampaignEncounter);
        RestoreArenaAtmosphere();
        if (parallaxArena is null && !string.IsNullOrWhiteSpace(requested))
            backdrop = IAPunkArt.Arena(requested, IsCampaignEncounter) ?? GD.Load<Texture2D>(requested) ?? backdrop;
    }
    private ParallaxCameraState CurrentParallaxCamera() => new(
        ReferenceHudActive ? IAPunkHudSpace.Fit(Size).Bounds : arenaRect,
        arenaRect,
        ArenaCenter,
        CinemaEnabled ? cinemaCenterY : 371f,
        ArenaZoom,
        ArenaPixelsPerUnit,
        CinemaEnabled ? cinema.Profile.MeetingX : 720f,
        CinemaEnabled ? cinema.Profile.MeetingY : 556f,
        cinema.Profile.ArenaBounds,
        clock,
        ReducedMotion,
        ReferenceHudActive,
        CinemaEnabled && cinema.Profile.DynamicCamera.Enabled
    );
    private void ComputeSingleBackdropDraw(out Rect2 dest, out Rect2 src, out Color tint)
    {
        if (ReferenceHudActive)
        {
            dest = IAPunkHudSpace.Fit(Size).Bounds;
            var textureSize = backdrop.GetSize();
            float ratio = Math.Max(dest.Size.X / textureSize.X, dest.Size.Y / textureSize.Y);
            var sourceSize = dest.Size / Math.Max(.001f, ratio);
            src = new Rect2((textureSize - sourceSize) / 2, sourceSize);
            tint = Colors.White;
            return;
        }
        bool isIAPunkArena = IAPunkArt.IsArena(backdrop);
        tint = isIAPunkArena ? new Color(.96f, .96f, .98f) : new Color(.57f, .61f, .68f);
        dest = arenaRect;
        if (!CinemaEnabled || !cinema.Profile.DynamicCamera.Enabled)
        {
            float z = Math.Max(1, ArenaZoom);
            var size = backdrop.GetSize() / z;
            var start = (backdrop.GetSize() - size) / 2;
            start.X = Mathf.Clamp(start.X + (ArenaCenter - 720) * .3f, 0, backdrop.GetWidth() - size.X);
            src = new Rect2(start, size);
            return;
        }
        var map = cinema.Profile.ArenaBounds;
        float width = 1440 / ArenaZoom, height = ArenaLogicalHeight / ArenaZoom;
        float x = ArenaCenter - width / 2, y = cinemaCenterY - height / 2;
        var pixels = backdrop.GetSize();
        src = new Rect2((x - map.Left) / (map.Right - map.Left) * pixels.X, (y - map.Top) / (map.Bottom - map.Top) * pixels.Y, width / (map.Right - map.Left) * pixels.X, height / (map.Bottom - map.Top) * pixels.Y);
        if (isIAPunkArena)
        {
            float top = Mathf.Clamp(src.Position.Y - pixels.Y * .14f, 0, Math.Max(0, pixels.Y - src.Size.Y));
            src.Position = new Vector2(src.Position.X, top);
        }
    }

    private void DrawArenaBackground(){
        SyncArenaBackdrop();
        if (parallaxArena is not null)
        {
            parallaxArena.DrawBackground(this, CurrentParallaxCamera());
            return;
        }
        ComputeSingleBackdropDraw(out Rect2 dest, out Rect2 src, out Color arenaTint);
        DrawTextureRectRegion(backdrop, dest, src, arenaTint);
    }
    private void DrawArenaForeground(){
        if (parallaxArena is not null)
            parallaxArena.DrawForeground(this, CurrentParallaxCamera());
    }
    public (float PlayerFootY,float EnemyFootY,float PlayerShadowY,float EnemyShadowY,float PlayerWorldHeight) CurrentFloorAlignment =>
        (arenaPlacement?.Player.Y??0f,arenaPlacement?.Enemy.Y??0f,arenaPlacement is null?0f:ShadowFor(true).GroundY,arenaPlacement is null?0f:ShadowFor(false).GroundY,playerRender?.Definition.Height??0f);
    private (float CenterX, float SoleY, float FootSpanW) ResolveFighterFootAnchor(bool player) {
        var place = player ? arenaPlacement.Player : arenaPlacement.Enemy;
        var render = player ? playerRender : enemyRender;
        float fallbackX = place.X;
        float fallbackY = place.Bounds.Bottom > place.Bounds.Top ? place.Bounds.Bottom : place.Y;
        float fallbackSpan = Math.Clamp((place.Bounds.Right - place.Bounds.Left) * 0.65f, 80f, 220f);
        if (render is null || !CurrentSprite(player ? "player" : "enemy", out _, out var frame, out _))
            return (fallbackX, fallbackY, fallbackSpan);
        string spritePath = frame["sprite"]?.ToString() ?? "";
        if (!spritePath.StartsWith("res://", StringComparison.Ordinal))
            return (fallbackX, fallbackY, fallbackSpan);
        try {
            var info = SpriteSourceMetadata.Read(spritePath);
            var used = info.Used.HasArea() ? info.Used : new Rect2I(0, 0, Math.Max(1, info.Width), Math.Max(1, info.Height));
            var foot = info.FootUsed.HasArea() ? info.FootUsed : (info.SolidUsed.HasArea() ? info.SolidUsed : used);
            bool mirrored = !player;
            float ratio = render.Definition.Height / Math.Max(1f, render.Texture.GetHeight());
            float footCenterRawX = foot.Position.X + foot.Size.X * 0.5f;
            float footBottomRawY = foot.End.Y;
            float localFootX = ((mirrored ? used.End.X - footCenterRawX : footCenterRawX - used.Position.X) - render.Definition.PivotX * used.Size.X) * ratio;
            float localFootY = (footBottomRawY - used.Position.Y - render.Definition.PivotY * used.Size.Y) * ratio;
            float worldX = place.X + localFootX * render.Pose.ScaleX;
            float worldY = place.Y + localFootY * render.Pose.ScaleY;
            float footSpanW = Math.Max(48f, foot.Size.X * ratio * MathF.Abs(render.Pose.ScaleX));
            return (worldX, worldY, footSpanW);
        } catch {
            return (fallbackX, fallbackY, fallbackSpan);
        }
    }

    private FighterShadow ShadowFor(bool player){
        var root=player?playerWorldRoot:enemyWorldRoot;var place=player?arenaPlacement.Player:arenaPlacement.Enemy;var probe=player?probePlayer:probeEnemy;
        float scale=CinemaEnabled?(player?cinema.Profile.Ally.Scale:cinema.Profile.Enemy.Scale):1;
        var body=cinematicActors[player?"player":"enemy"].Body;scale*=body.Factor;var defaults=cinema.Profile.Shadows;
        if(catalog?.Policy=="threadbound-v2"){
            var foot=ResolveFighterFootAnchor(player);
            float centerX=foot.CenterX;
            float groundY=foot.SoleY-probe.Y-1.5f*scale;
            var placed=FighterShadowLayout.Place(centerX,groundY,scale,cinematicActors[player?"player":"enemy"].Shadow,defaults);
            float visualW=Math.Clamp(foot.FootSpanW*1.48f,155f*scale,275f*scale);
            float visualH=Math.Clamp(placed.Height*1.08f,22f*scale,32f*scale);
            float opacity=Math.Max(placed.Opacity,.54f);
            return placed with{X=centerX,GroundY=groundY,Width=visualW,Height=visualH,Opacity=opacity};
        }
        return FighterShadowLayout.Place(place.X+ActorVisualFacing(player)*body.FootX*scale,root.Y-probe.Y,scale,cinematicActors[player?"player":"enemy"].Shadow,defaults);
    }
    private static ImageTexture? softShadowTexture;
    private static ImageTexture GetSoftShadowTexture() {
        if (softShadowTexture is not null) return softShadowTexture;
        const int size = 128;
        using var img = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        float center = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++) {
            float dy = (y - center) / center;
            for (int x = 0; x < size; x++) {
                float dx = (x - center) / center;
                float r = MathF.Sqrt(dx * dx + dy * dy);
                // Hold a solid stance-wide occlusion plateau (r <= 0.50) across both boots, then feather cleanly.
                float t = Math.Clamp((1f - r) / 0.50f, 0f, 1f);
                float smooth = t * t * (3f - 2f * t);
                float a = MathF.Pow(smooth, 1.25f);
                img.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        softShadowTexture = ImageTexture.CreateFromImage(img);
        return softShadowTexture;
    }

    private void DrawGroundProjection(CanvasItem target, bool player, float floorY, float alpha)
    {
        var render = player ? playerRender : enemyRender;
        if (render is null || arenaPlacement is null) return;
        var place = player ? arenaPlacement.Player : arenaPlacement.Enemy;
        float radians = Mathf.DegToRad(litAtmosphere.DirectionalAngleDeg);
        float screenFloor = ArenaPoint(new(place.X, floorY)).Y;
        // Project the current pose about the soles, with perspective compression along the deck.
        float reach = Math.Clamp(.62f / litAtmosphere.DirectionalHeight, .35f, 1.45f);
        Vector2 cast = new(-MathF.Cos(radians) * reach, -.27f * MathF.Sin(radians) * reach);
        Transform2D ground = new(Vector2.Right, cast, (Vector2.Down - cast) * screenFloor);
        Vector2 size = render.Texture.GetSize();
        var def = render.Definition;
        float factor = def.Height / Math.Max(1f, size.Y) * ArenaZoom * ArenaPixelsPerUnit;
        var body = new Transform2D(render.Angle, new Vector2(render.Pose.ScaleX, render.Pose.ScaleY) * factor,
            0f, ArenaPoint(new(place.X, place.Y)));
        float opacity = Math.Clamp(litAtmosphere.DirectionalEnergy * .86f, 0f, .63f) * alpha;
        target.DrawSetTransformMatrix(ground * body);
        target.DrawTextureRect(render.Texture, new Rect2(-size * new Vector2(def.PivotX, def.PivotY), size),
            false, new Color(.025f, .045f, .12f, opacity));
    }

    private void DrawFighterShadows() => DrawFighterShadowsOn(this);
    private void DrawFighterShadowsOn(CanvasItem target) {
        var tex = GetSoftShadowTexture();
        var rect = new Rect2(-1f, -1f, 2f, 2f);
        float rad = Mathf.DegToRad(litAtmosphere.DirectionalAngleDeg);
        float cosDir = MathF.Cos(rad);
        bool isV2 = catalog?.Policy == "threadbound-v2";
        foreach (bool player in new[] { true, false }) {
            var shadow = ShadowFor(player);
            if (!shadow.Visible) continue;
            float alphaMul = CharacterTransitionAlpha(player);
            if (displayed is not null) {
                var state = player ? displayed.Player : displayed.Enemy;
                if (state.Hp == 0) alphaMul *= 0.88f;
            }
            if (alphaMul <= 0.01f) continue;

            float scale = Math.Max(0.25f, shadow.Width / 220f);
            float castDx = cosDir * 16f * scale;
            float anchorY = shadow.GroundY + (isV2 ? 0f : 14f * scale);

            if (LitActive && litAtmosphere.SkyLight != "" && litAtmosphere.DirectionalEnabled && litAtmosphere.ShadowsEnabled)
                DrawGroundProjection(target, player, anchorY, alphaMul);

            // Layer 1: Directional cast penumbra along twilight angle.
            ArenaTransformOn(target, new(shadow.X + castDx * 0.65f, anchorY + 2.5f * scale), 0, new Vector2(shadow.Width * 0.64f, shadow.Height * 0.56f));
            target.DrawTextureRect(tex, rect, false, new Color(0.03f, 0.045f, 0.085f, Math.Clamp(shadow.Opacity * 0.66f, 0.30f, 0.44f) * alphaMul));

            // Layer 2: Stance-wide dark contact core directly hugging both boot soles.
            ArenaTransformOn(target, new(shadow.X, anchorY), 0, new Vector2(shadow.Width * 0.54f, shadow.Height * 0.36f));
            target.DrawTextureRect(tex, rect, false, new Color(0.01f, 0.014f, 0.03f, Math.Clamp(shadow.Opacity * 1.72f, 0.78f, 0.90f) * alphaMul));

            // Layer 3: Razor contact seam right beneath the boot tread.
            ArenaTransformOn(target, new(shadow.X, anchorY - 1f * scale), 0, new Vector2(shadow.Width * 0.46f, shadow.Height * 0.17f));
            target.DrawTextureRect(tex, rect, false, new Color(0.005f, 0.008f, 0.018f, 0.74f * alphaMul));
        }
        LocalTransformOn(target, Vector2.Zero, 0, Vector2.One);
    }
}
