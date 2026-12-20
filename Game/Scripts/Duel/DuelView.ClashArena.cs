using Godot;
using Threadbound.Presentation;

public partial class DuelView {
    private sealed record ActorRender(Texture2D Texture, MotionPose Pose, float Angle, ActorVisualDefinition Definition);
    private ActorRender playerRender = null!, enemyRender = null!;
    private DuelRenderPlacement arenaPlacement = null!;
    private DuelCameraFrame cameraFrame = new(720, 1);
    private float ArenaZoom => cameraFrame.Zoom;
    private float ArenaCenter => cameraFrame.Center;
    private float ActorRoot(bool player) => arenaPlacement is not null ? (player ? arenaPlacement.Player.X : arenaPlacement.Enemy.X) - (player ? playerRender.Pose.X : enemyRender.Pose.X) * (player ? 1 : -1)
        : player ? ArenaFrame.PlayerX : ArenaFrame.EnemyX;
    private MotionPose ActorMotion(bool player) {
        bool spatialBeat = clashChoreography.IsAnimating && activeStep?.Section is not ("Attack" or "Finisher");
        var pose = spatialBeat ? player ? ArenaFrame.PlayerMotion : ArenaFrame.EnemyMotion : motionRigs[player ? "player" : "enemy"].Pose;
        // Video sprites already animate the body. Spatial roots alone provide
        // dash and recoil; do not stack squash, rotation or shaking on top.
        if(videoClips.Count>0)return MotionPose.Rest;
        if(player&&Busy&&activeStep?.Skill=="angel_special"&&activeStep.Actor=="player"&&activeStep.Section is "Attack" or "Finisher")return MotionPose.Rest;
        if(player&&!Busy)pose=pose with{ScaleY=1+(float)Math.Sin(clock*1.8)*.006f};
        if (SharedExchange is { } exchange) {
            pose = simultaneous.PoseAt(player ? "player" : "enemy", SharedTime, pose);
            if (!ReducedMotion && exchange.Contact > 0) {
                // Rise continuously through the roll, peak on the shared contact/reveal,
                // then blend away during recoil without moving the persisted spatial roots.
                float phase = (float)Math.Clamp(SharedTime / exchange.Contact, 0, 1);
                float rise = phase * phase * (3 - 2 * phase);
                float release = (float)Math.Clamp((SharedTime - exchange.Contact) / .06, 0, 1);
                float fall = 1 - release * release * (3 - 2 * release);
                float strike = rise * fall;
                pose = pose with {
                    X = pose.X + (player ? 13 : 11) * strike,
                    Y = pose.Y - 5 * strike,
                    Angle = pose.Angle + (player ? .10f : .13f) * strike
                };
            }
            return pose;
        }
        double hitAge = clock - impactTime;
        bool finisherImpact = stage == "Finisher" && activeStep?.Actor != (player ? "player" : "enemy") && clock - contactAt is >= 0 and < .42;
        if (finisherImpact) hitAge = clock - contactAt;
        if ((stage == "Attack" && attackSide != (player ? 1 : -1) || finisherImpact) && hitAge is >= 0 and < .20) {
            float strength = hitAge < .025 ? (float)(hitAge / .025) : hitAge < .06 ? 1 : 1 - (float)((hitAge - .06) / .14);
            float intensity = activeStep is { Skill.Length: > 0 } ? animationData.Skill(activeStep.Skill).Clash!.ReactionIntensity : 1;
            pose = pose with { X = pose.X - 38 * strength * intensity, Y = pose.Y - 6 * strength, Angle = pose.Angle - .24f * strength * intensity, Pose = 2, Trail = 0 };
        }
        return pose;
    }
    private void PrepareArenaRender() {
        // Sample the shared movement and update sliding +0 ruler before building sprites and world roots.
        if (activeStep?.Clash is not null && activeRig is not null && clashChoreography.IsAnimating)
            clashChoreography.Sample(activeRig.NormalizedPosition);
        UpdateRulerPositions();
        ActorRender Build(bool player) {
            var state = player ? displayed.Player : displayed.Enemy; var pose = ActorMotion(player); var reaction = ActorReaction(player);
            bool hit = reaction is ClashReaction.AttackImpact or ClashReaction.LightRecoil or ClashReaction.StrongRecoil or ClashReaction.OffBalance || state.Hp == 0 || state.Stagger > 0;
            Texture2D texture = sentinel;
            if (player) {
                // The five supplied, foot-aligned poses are selected by the existing
                // presentation clock. No combat outcome or animation timing changes.
                texture = knightReady;
                if (hit || reaction == ClashReaction.BrokenBlock) texture = knightGuard;
                else if (!ReducedMotion && SharedExchange is { } exchange) {
                    // Both actors move as the coins spin; the committed strike appears
                    // only at the shared contact/reveal, with no repeated preparations.
                    texture = SharedTime < exchange.Contact ? knightLunge : knightSlash;
                } else if (!ReducedMotion && activeStep?.Actor == "player" && activeStep.Section is "Attack" or "Finisher" && activeRig is not null) {
                    double progress = activeRig.NormalizedPosition;
                    texture = progress < .20 ? knightOverhead : progress < .48 ? knightLunge : knightSlash;
                }
            }
            texture=ActorVideo(player,texture,hit);
            float angle = videoClips.Count>0 || ReducedMotion ? 0 : state.Hp == 0 ? (player ? -.24f : .24f) : state.Stagger > 0 ? (player ? -.12f : .12f) : pose.Angle * (player ? 1 : -1);
            // The knight's wide frame has much more transparent space than the old
            // portrait. Large rotations otherwise push its bounds outside the arena.
            if (player) angle = Math.Clamp(angle, -.20f, .20f);
            return new(texture, ReducedMotion ? MotionPose.Rest : pose, angle, videoGeometry.GetValueOrDefault(texture)??animationData.Actors[player ? "player" : "enemy"]);
        }
        playerRender = ScaleCinematicActor(Build(true),true); enemyRender = ScaleCinematicActor(Build(false),false);
        ActorRenderInput Input(bool player, ActorRender render) {
            float root = ReducedMotion ? player ? ClashChoreographyController.PlayerHome : ClashChoreographyController.EnemyHome : player ? ArenaFrame.PlayerX : ArenaFrame.EnemyX;
            float bob = 0;
            if(CinemaEnabled){var cinematic=CinematicRoot(player);root=cinematic.X;bob=cinematic.Y-556;}
            if(player)playerWorldRoot=new(root,556+bob);else enemyWorldRoot=new(root,556+bob);
            var body=cinematicActors[player?"player":"enemy"].Body;float bodyScale=body.Factor*(CinemaEnabled?(player?cinema.Profile.Ally.Scale:cinema.Profile.Enemy.Scale):1),facing=ActorVisualFacing(player);
            var usage=ActiveUsage(player);root+=(body.OffsetX-body.FootX+(float)EditorDuelCatalog.Number(usage,"offset_x",0))*bodyScale*facing;bob+=(body.OffsetY-body.FootY+(float)EditorDuelCatalog.Number(usage,"offset_y",0))*bodyScale;
            return new(root, 556 + bob, (float)render.Texture.GetWidth() / render.Texture.GetHeight(), render.Definition, render.Pose, render.Angle, player ? 1 : -1);
        }
        string? solo = activeStep?.Section is "Attack" or "Finisher" ? activeStep.Actor : null;
        if(videoClips.Count>0){
            // A longer sword frame must not push the actors apart or lift them.
            // Keep the feet on the controller's persistent horizontal roots.
            ActorRenderPlacement Stable(ActorRenderInput input){
                float x=input.RootX,y=input.FloorY;
                return new(x,y,DuelPositionController.RelativeBounds(input).Offset(x,y));
            }
            arenaPlacement=new(Stable(Input(true,playerRender)),Stable(Input(false,enemyRender)));
        }else arenaPlacement = DuelPositionController.Place(Input(true, playerRender), Input(false, enemyRender), solo);
        ApplyCharacterContactAlignment();
        if (!RulerChoreographyEnabled && clashDirector is not null && (MathF.Abs(clashDirector.PlayerKnockbackX) > 0.05f || MathF.Abs(clashDirector.EnemyKnockbackX) > 0.05f)) {
            float pkb = clashDirector.PlayerKnockbackX, ekb = clashDirector.EnemyKnockbackX;
            arenaPlacement = new(
                arenaPlacement.Player with { X = arenaPlacement.Player.X + pkb, Bounds = arenaPlacement.Player.Bounds.Offset(pkb, 0) },
                arenaPlacement.Enemy with { X = arenaPlacement.Enemy.X + ekb, Bounds = arenaPlacement.Enemy.Bounds.Offset(ekb, 0) });
            playerWorldRoot += new Vector2(pkb, 0);
            enemyWorldRoot += new Vector2(ekb, 0);
        }
        float minVisualCombatSeparation = RulerChoreographyEnabled ? 60f : 105f;
        if (videoClips.Count > 0 && (Busy || cinema.Phase == "Combat")) {
            float currentGap = arenaPlacement.Enemy.X - arenaPlacement.Player.X;
            if (currentGap < minVisualCombatSeparation) {
                float halfPush = (minVisualCombatSeparation - currentGap) * 0.5f;
                arenaPlacement = new(
                    arenaPlacement.Player with { X = arenaPlacement.Player.X - halfPush, Bounds = arenaPlacement.Player.Bounds.Offset(-halfPush, 0) },
                    arenaPlacement.Enemy with { X = arenaPlacement.Enemy.X + halfPush, Bounds = arenaPlacement.Enemy.Bounds.Offset(halfPush, 0) });
                playerWorldRoot += new Vector2(-halfPush, 0);
                enemyWorldRoot += new Vector2(halfPush, 0);
            }
        }
        float center = ArenaFrame.CameraCenter, zoom = ArenaFrame.CameraZoom;
        if (!ReducedMotion && activeRig?.Definition is { } framingClip && activeStep?.Section is "Attack" or "Finisher") {
            // Framing follows anticipation -> contact -> recovery, always containing both actors.
            var section = framingClip.Sections[activeStep.Section];
            float progress = (float)Math.Clamp((activeRig.PlaybackPosition - section.Start) / (section.End - section.Start), 0, 1);
            float push = MathF.Sin(progress * MathF.PI);
            var attacker = activeStep.Actor == "player" ? arenaPlacement.Player : arenaPlacement.Enemy;
            var target = activeStep.Actor == "player" ? arenaPlacement.Enemy : arenaPlacement.Player;
            float focusX = progress < .5f ? attacker.X * .65f + target.X * .35f : attacker.X * .35f + target.X * .65f;
            center = Mathf.Lerp(center, focusX, push * .65f);
            zoom = Mathf.Lerp(zoom, activeStep.Finisher ? 1.24f : 1.18f, push);
        }
        cameraFrame = videoClips.Count>0?new(720,1):DuelCameraDirector.Frame(arenaPlacement, ReducedMotion ? 720 : center, ReducedMotion ? 1 : zoom);
        if(CinemaEnabled){var framing=FrameCinematic();cameraFrame=new(framing.X,framing.Zoom);cinemaCenterY=framing.Y;}
        if (clashDirector is not null && !ReducedMotion)
        {
            var baseFrame = cameraFrame;
            float baseCenterY = cinemaCenterY;
            float requested = clashDirector.ZoomPunchScale;
            // The punch never crops a fighter: back the push off until both bodies stay fully framed.
            for (int attempt = 0; attempt < 6; attempt++)
            {
                ApplyImpactLens(baseFrame, baseCenterY, requested);
                if (requested <= 1f || FightersFullyFramed()) break;
                requested = 1f + (requested - 1f) * .6f;
            }
        }
    }

    private void ApplyImpactLens(DuelCameraFrame baseFrame, float baseCenterY, float punch)
    {
        float zoomFactor = punch;
        Vector2 shift = clashDirector!.ShakeOffset;
        if (ReferenceHudActive)
        {
            // Keep contact anchored as the lens moves in. A shake is measured in screen units.
            zoomFactor = 1f + (zoomFactor - 1f) * .76f;
            shift /= Math.Max(1f, baseFrame.Zoom * zoomFactor);
            if (ContactPulse > 0f)
                shift += (contactWorld - new Vector2(baseFrame.Center, baseCenterY)) * (1f - 1f / zoomFactor);
        }
        cameraFrame = new(baseFrame.Center + shift.X, baseFrame.Zoom * zoomFactor);
        cinemaCenterY = baseCenterY + shift.Y;
    }

    private bool FightersFullyFramed()
    {
        if (arenaPlacement is null) return true;
        var screen = arenaRect.Grow(1);
        foreach (var b in new[] { arenaPlacement.Player.Bounds, arenaPlacement.Enemy.Bounds })
            if (!screen.HasPoint(ArenaPoint(new(b.Left, b.Top))) || !screen.HasPoint(ArenaPoint(new(b.Right, b.Bottom))))
                return false;
        return true;
    }
    private Vector2 WeaponPoint(bool player, bool hilt) {
        if(!hilt&&ContactSample(player?"player":"enemy","offense",false) is{} contact&&contact.Explicit){var p=player?arenaPlacement.Player:arenaPlacement.Enemy;return new(p.X+contact.Local.X,p.Y+contact.Local.Y);}
        var render = player ? playerRender : enemyRender; var place = player ? arenaPlacement.Player : arenaPlacement.Enemy;
        // Anchors in the supplied 550×380 canvas; each pose has a distinct sword angle.
        Vector2 uv;
        if(videoGeometry.ContainsKey(render.Texture)) uv = hilt?new Vector2(.5f,.45f):new Vector2(player?.99f:.01f,.40f);
        else if (!player) uv = hilt ? new Vector2(.36f, .55f) : new Vector2(.07f, .76f);
        else {
            var points = render.Texture == knightOverhead ? (new Vector2(291, 70), new Vector2(402, 277))
                : render.Texture == knightLunge ? (new Vector2(264, 190), new Vector2(100, 249))
                : render.Texture == knightSlash ? (new Vector2(205, 220), new Vector2(36, 245))
                : render.Texture == knightGuard ? (new Vector2(350, 100), new Vector2(340, 363))
                : (new Vector2(252, 235), new Vector2(60, 156));
            var point = hilt ? points.Item1 : points.Item2;
            uv = new Vector2(point.X / 550, point.Y / 380);
        }
        float height = render.Definition.Height, width = height * render.Texture.GetWidth() / render.Texture.GetHeight();
        Vector2 local = new((uv.X - render.Definition.PivotX) * width * render.Pose.ScaleX, (uv.Y - render.Definition.PivotY) * height * render.Pose.ScaleY);
        return new Vector2(place.X, place.Y) + local.Rotated(render.Angle);
    }
    private Vector2 WeaponContactPoint {
        get {
            if(videoGeometry.ContainsKey(playerRender.Texture))return (WeaponPoint(true,false)+WeaponPoint(false,false))/2;
            // The knight's blade points backward in several frames. Use the forward
            // end of its red sweep at impact (or its forward silhouette otherwise),
            // so the common contact is never pulled behind the fighter by the blade.
            Vector2 uv = playerRender.Texture == knightSlash ? new Vector2(515f / 550f, 180f / 380f) : new Vector2(.80f, .50f);
            var def = playerRender.Definition;
            float height = def.Height, width = height * playerRender.Texture.GetWidth() / playerRender.Texture.GetHeight();
            Vector2 local = new((uv.X - def.PivotX) * width * playerRender.Pose.ScaleX, (uv.Y - def.PivotY) * height * playerRender.Pose.ScaleY);
            Vector2 forward = new Vector2(arenaPlacement.Player.X, arenaPlacement.Player.Y) + local.Rotated(playerRender.Angle);
            return (forward + WeaponPoint(false, false)) / 2;
        }
    }
    private ClashReaction ActorReaction(bool player) {
        if(SharedExchange is{} exchange&&exchange.Begin.Ruleset=="threadbound-v2"){string actor=player?"player":"enemy";if(!exchange.Rolls.Any(r=>r.Actor==actor))return ClashReaction.None;bool defense=exchange.Action(actor).Coin.Variant=="defeat";return defense?(SharedRevealed?ClashReaction.BrokenBlock:ClashReaction.SuccessfulBlock):ClashReaction.DominantStrike;}
        if (stage == "Attack" && clock - impactTime is >= 0 and < .20 && attackSide != (player ? 1 : -1)) return ClashReaction.AttackImpact;
        if (stage == "Finisher" && clock - contactAt is >= 0 and < .20 && activeStep?.Actor != (player ? "player" : "enemy")) return ClashReaction.AttackImpact;
        if (clashChoreography.IsAnimating) return player ? ArenaFrame.PlayerReaction : ArenaFrame.EnemyReaction;
        if (activeStep?.Section == "Clash" && activeStep.Target == (player ? "player" : "enemy") && clock - contactAt < .16) return ClashReaction.SuccessfulBlock;
        return ClashReaction.None;
    }
    private Vector2 ArenaPoint(Vector2 point)=>arenaRect.GetCenter()+new Vector2(point.X-ArenaCenter,point.Y-(CinemaEnabled?cinemaCenterY:371))*(ArenaZoom*ArenaPixelsPerUnit);
    private void ArenaTransform(Vector2 position,float rotation=0,Vector2? scale=null)=>ArenaTransformOn(this,position,rotation,scale);
    private void ArenaTransformOn(CanvasItem target,Vector2 position,float rotation=0,Vector2? scale=null)=>target.DrawSetTransform(ArenaPoint(position),rotation,(scale??Vector2.One)*(ArenaZoom*ArenaPixelsPerUnit));
    private void DrawClashReactions() {
        if (ReducedMotion) return;
        ArenaTransform(Vector2.Zero);
        foreach (bool player in new[] { true, false }) {
            var reaction = ActorReaction(player); float facing = player ? 1 : -1;
            Vector2 at = new(ActorRoot(player) + facing * 65, 422);
            float start = player ? -1.4f : 1.7f, end = player ? 1.4f : 4.5f;
            if (reaction == ClashReaction.SuccessfulBlock) {
                DrawArc(at, 58, start, end, 28, new Color(Blue, .8f), 4, true);
                DrawArc(at, 66, start, end, 28, new Color(Blue, .25f), 2, true);
            } else if (reaction == ClashReaction.BrokenBlock) {
                DrawArc(at, 65, start, start + .9f, 14, new Color(Gold, .75f), 3, true);
                DrawArc(at, 65, end - .9f, end, 14, new Color(Gold, .75f), 3, true);
                for (int i = 0; i < 4; i++) DrawLine(at + new Vector2(facing * (20 + i * 12), -30 + i * 19), at + new Vector2(facing * (32 + i * 14), -22 + i * 19), Gold, 2, true);
            }
            if (reaction is ClashReaction.LightRecoil or ClashReaction.StrongRecoil or ClashReaction.OffBalance) {
                float length = reaction == ClashReaction.LightRecoil ? 35 : 65;
                for (int i = 0; i < 3; i++) DrawLine(new Vector2(ActorRoot(player) - facing * length, 553 + i * 4), new Vector2(ActorRoot(player) + facing * 20, 553 + i * 4), new Color(Quiet, .28f - i * .06f), 2, true);
            }
        }
        if (ArenaFrame.Contact > .01) {
            Vector2 contact = WeaponContactPoint;
            for (int i = 0; i < 9; i++) {
                float a = i * Mathf.Tau / 9;
                DrawLine(contact + Vector2.FromAngle(a) * 8, contact + Vector2.FromAngle(a) * (30 + ArenaFrame.Contact * 27), new Color(Gold, ArenaFrame.Contact), 3, true);
            }
            DrawArc(contact, 28 + 9 * ArenaFrame.Contact, 0, Mathf.Tau, 32, new Color(Pale, ArenaFrame.Contact * .8f), 2, true);
        }
        LocalTransform(Vector2.Zero, 0, Vector2.One);
    }
}
