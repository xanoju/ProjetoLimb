using System.Text.Json.Nodes;
using Godot;
using Threadbound.Core.Duel;
using Threadbound.Presentation;

public partial class DuelView {
    private static readonly Color Gold = new("e9c985"), Pale = new("f4e8d3"), Quiet = new("a8adb9"), Red = new("ef8b7a"), Blue = new("8acbe3");
    private readonly Dictionary<(Color, Color, int), StyleBoxFlat> panelStyles = [];
    private void LabelAt(string text, float x, float y, int size = 18, Color? color = null, float width = -1, HorizontalAlignment align = HorizontalAlignment.Left) =>
        LabelOn(this, text, x, y, size, color, width, align);
    private static void LabelOn(CanvasItem target, string text, float x, float y, int size = 18, Color? color = null, float width = -1, HorizontalAlignment align = HorizontalAlignment.Left) =>
        target.DrawString(ThemeDB.FallbackFont, new Vector2(x, y), text, align, width, size, color ?? Pale);
    private void Paragraph(string text, Rect2 rect, int size = 15, Color? color = null, int lines = 3) =>
        DrawMultilineString(ThemeDB.FallbackFont, rect.Position, text, HorizontalAlignment.Left, rect.Size.X, size, lines, color ?? Quiet);
    private void Panel(Rect2 rect, Color color, Color edge, int radius = 10) {
        var key = (color, edge, radius);
        if (!panelStyles.TryGetValue(key, out var box)) {
            box = new StyleBoxFlat { BgColor = color, BorderColor = edge, CornerRadiusTopLeft = radius, CornerRadiusTopRight = radius, CornerRadiusBottomLeft = radius, CornerRadiusBottomRight = radius };
            box.SetBorderWidthAll(1); panelStyles[key] = box;
        }
        DrawStyleBox(box, rect);
    }
    private ulong preparedRenderProcessFrame = ulong.MaxValue;
    private void SyncFramePresentationBeforeLit() {
        if (displayed is null || hudRoot is null) return;
        RefreshHudGeometry();
        PrepareArenaRender();
        FollowVictoryAura();
        UpdateCinemaHudData();
        SyncLitStageFrame();
        preparedRenderProcessFrame = Engine.GetProcessFrames();
    }
    public override void _Draw() {
        if(displayed is null||hudRoot is null)return;RefreshHudGeometry();frameCoins.Clear();
        if(preparedRenderProcessFrame!=Engine.GetProcessFrames()){PrepareArenaRender();UpdateCinemaHudData();SyncLitStageFrame();}
        bool litOn=LitActive;
        base.DrawSetTransform(Vector2.Zero);
        if(!litOn){DrawRect(new Rect2(Vector2.Zero,Size),new Color("090a0d"));DrawArenaBackground();}
        DrawCinematicParticipants();
        if(!litOn)DrawFighterShadows();
        if(motionTrailOverlay is null)DrawMotionTrailsOn(this);
        Fighter(true,displayed.Player);Fighter(false,displayed.Enemy);
        if(frontVfxAdditiveOverlay is null){DrawYellowCollisionVfxOn(this);DrawDirectionalHitFxOn(this);}
        if(catalog.Policy!="threadbound-v2"){DrawChoreography();DrawClashReactions();DrawImpact();DrawV6Effects();}
        base.DrawSetTransform(Vector2.Zero);
        if(!litOn)DrawArenaForeground();
        if(!litOn){
            if(!ReferenceHudActive)DrawRect(arenaRect,IAPunkTheme.Steel,false,1);
            if(!(IsToolPreview&&ToolArenaOnly)){
                var chosen=Session.IsV2?CurrentV2Skill():Selected>=0?catalog.Skill(SelectedSkillId(Selected)):null;var pCoins=playerCoinZone.GlobalPosition-GlobalPosition;var eCoins=enemyCoinZone.GlobalPosition-GlobalPosition;
                if(!ReferenceHudActive&&(!CinemaHudEnabled||cinemaHud.Blend<.1f))DrawCoinRow(leftCoins,chosen,pCoins+new Vector2(playerCoinZone.Size.X/2,16*hudUnit),"player");if(!ReferenceHudActive&&(!CinemaHudEnabled||cinemaHud.Blend<.1f))DrawCoinRow(rightCoins,shownIntent,eCoins+new Vector2(enemyCoinZone.Size.X/2,16*hudUnit),"enemy");
            }
        }
        backEffectsOverlay?.QueueRedraw();
        motionTrailOverlay?.QueueRedraw();
        backVfxAdditiveOverlay?.QueueRedraw();
        frontVfxAdditiveOverlay?.QueueRedraw();
        hudCoinsOverlay?.QueueRedraw();
        slashWipeColorOverlay?.QueueRedraw();
        slashWipeLightOverlay?.QueueRedraw();
        CaptureRenderedFrame();SampleCinematicAudit();SampleDynamicAudit();
    }
    private void Hud(DuelFighterView f, Rect2 rect, bool player) {
        LabelAt(f.Name.ToUpperInvariant(), rect.Position.X, rect.Position.Y + 20, 21, player ? Gold : Red);
        LabelAt($"{f.Hp} / {f.MaxHp} HP", rect.Position.X, rect.Position.Y + 20, 17, Pale, rect.Size.X, HorizontalAlignment.Right);
        float y = rect.Position.Y + 33;
        DrawRect(new Rect2(rect.Position.X, y, rect.Size.X, 8), new Color("28303b"));
        DrawRect(new Rect2(rect.Position.X, y, rect.Size.X * f.Hp / f.MaxHp, 8), player ? new Color("d0b576") : new Color("ad605c"));
        foreach (int threshold in (player ? catalog.Player : catalog.Enemy).StaggerThresholds) {
            float x = rect.Position.X + rect.Size.X * threshold / f.MaxHp;
            DrawLine(new Vector2(x, y - 3), new Vector2(x, y + 11), Pale, 2);
        }
        string faceMode = fixedFaces is null ? $"Cara {f.Heads:P0}" : "Face fixa · laboratório";
        LabelAt($"SP {f.Sp:+0;-0;0}  ·  {faceMode}", rect.Position.X, y + 32, 16, Blue);
        LabelAt($"PASSIVA · {f.SpecialCharges}/7 CARAS", rect.Position.X, y + 51, 12, Gold);
        string state = f.Hp == 0 ? "DERROTADO" : f.Stagger > 0 ? "STAGGER" : f.Shield > 0 ? $"ESCUDO {f.Shield}" : "PRONTO";
        if (f.Burn > 0) state += $"  ·  BURN {f.Burn}";
        LabelAt(state, rect.Position.X, y + 32, 14, f.Stagger > 0 ? Red : Quiet, rect.Size.X, HorizontalAlignment.Right);
    }
    private void SkillBanner(DuelSkill? skill, Rect2 rect, bool player) {
        Panel(rect, new Color(.06f, .085f, .12f, .87f), new Color("363e4b"));
        string stats = skill is null ? "" : $" · {skill.Kind.ToUpperInvariant()} · O{skill.OffenseLevel} · CLASH {skill.ClashModifier:+0;-0;0}";
        LabelAt((player ? "SUA RESPOSTA" : "INTENÇÃO INIMIGA") + stats, rect.Position.X + 14, rect.Position.Y + 18, 11, Quiet);
        LabelAt(skill?.Name ?? "SELECIONE UMA CARTA", rect.Position.X + 14, rect.Position.Y + 44, 20, player ? Gold : Red);
        if (skill is not null) LabelAt($"{skill.BasePower}  {(skill.CoinPower >= 0 ? "+" : "−")}{Math.Abs(skill.CoinPower)} × {skill.CoinCount}", rect.Position.X + 300, rect.Position.Y + 44, 17, skill.CoinPower < 0 ? Blue : Pale, 175, HorizontalAlignment.Right);
    }
    private void Fighter(bool player, DuelFighterView state) {
        var render = player ? playerRender : enemyRender; var place = player ? arenaPlacement.Player : arenaPlacement.Enemy;
        var pose = render.Pose; var texture = render.Texture;
        float x = place.X, floor = place.Y, height = render.Definition.Height;
        float px = render.Definition.PivotX, py = render.Definition.PivotY;
        float ratio = height / texture.GetHeight();
        float facing = player ? 1 : -1;
        Color tint = state.Hp == 0 ? new Color(.52f, .55f, .66f, .94f) : state.Stagger > 0 ? new Color(.7f, .75f, .85f) : Colors.White;
        if (catalog.Policy != "threadbound-v2" && clock - impactTime < .1 && attackSide != (player ? 1 : -1)) tint = new Color(1.6f, 1.3f, 1.2f);
        LocalTransform(Vector2.Zero, 0, Vector2.One);
        float lean = render.Angle;
        Vector2 scales = new Vector2(pose.ScaleX, pose.ScaleY) * CombatFeelScale(player);
        tint = CombatFeelTint(player, tint);
        if (!LitActive) {
            if (catalog.Policy != "threadbound-v2" && !ReducedMotion && pose.Trail > .2) for (int ghost = 3; ghost >= 1; ghost--) {
                ArenaTransform(new Vector2(x - facing * ghost * 12, floor), lean, scales);
                DrawTextureRect(texture, new Rect2(-texture.GetWidth() * px * ratio, -height * py, texture.GetWidth() * ratio, height), false, new Color(.55f, .75f, 1, pose.Trail * .08f));
            }
            DrawCharacterAfterimages(player,render,place,false);
            DrawCharacterVfx(player,render,place,front:false,additivePass:false);
            tint.A*=CharacterTransitionAlpha(player);
            ArenaTransform(new Vector2(x, floor), lean, scales);
            DrawTextureRect(texture, new Rect2(-texture.GetWidth() * px * ratio, -height * py, texture.GetWidth() * ratio, height), false, tint);
        }
        DrawCharacterAfterimages(player,render,place,true);
        DrawCharacterVfx(player,render,place,front:true,additivePass:false);
        RecordCharacterPresentation(player);
        LocalTransform(Vector2.Zero, 0, Vector2.One);
        if(player)DrawAngel(place.X,place.Y);
    }
    // Local transforms compose with the viewport transform; draw code stays in a 1440×900 design space.
    private void LocalTransform(Vector2 position, float rotation, Vector2 scale) => LocalTransformOn(this, position, rotation, scale);
    private void LocalTransformOn(CanvasItem target, Vector2 position, float rotation, Vector2 scale) => target.DrawSetTransform(viewportOffset + position * viewportScale, rotation, scale * viewportScale);
    private void Card(DuelSkill skill, int index) {
        var rect = new Rect2(40 + index * 460, 647, 440, 158); bool selected = index == Selected;
        Color color = skill.CoinPower < 0 ? Blue : Gold;
        Panel(rect, new Color(selected ? "24313b" : "131d29"), selected ? color : new Color("44505e"), 8);
        DrawRect(new Rect2(rect.Position + new Vector2(0, 8), new Vector2(3, 142)), selected ? color : new Color("59616b"));
        LabelAt($"0{index + 1}", rect.Position.X + 17, rect.Position.Y + 30, 14, Quiet);
        LabelAt(skill.Id == "quick_cut" ? "ATTACK 1 · CORTE RÁPIDO" : skill.Name, rect.Position.X + 52, rect.Position.Y + 31, skill.Id == "quick_cut" ? 18 : 21, selected ? color : Pale);
        DrawSkillIcon(skill.Icon, rect.Position + new Vector2(398, 34), color);
        LabelAt($"BASE {skill.BasePower}    {(skill.CoinPower < 0 ? "−" : "+")}{Math.Abs(skill.CoinPower)} × {skill.CoinCount} moedas    [{skill.Minimum}–{skill.Maximum}]", rect.Position.X + 18, rect.Position.Y + 60, 17, color);
        Paragraph(skill.Description, new Rect2(rect.Position + new Vector2(18, 85), new Vector2(400, 56)), 14, Quiet, 3);
        LabelAt($"{skill.Physical} / {skill.Affinity} · Offense {skill.OffenseLevel}" + (selected ? "     ✓ SELECIONADA" : ""), rect.Position.X + 18, rect.Position.Y + 143, 12, selected ? color : Quiet);
    }
    private void DrawSkillIcon(string icon, Vector2 at, Color color) {
        DrawArc(at, 20, 0, Mathf.Tau, 32, new Color(color, .3f), 1, true);
        if (icon == "shield") DrawPolyline([at + new Vector2(-12, -10), at + new Vector2(12, -10), at + new Vector2(10, 5), at + new Vector2(0, 15), at + new Vector2(-10, 5), at + new Vector2(-12, -10)], color, 2, true);
        else {
            DrawLine(at + new Vector2(-9, 12), at + new Vector2(9, -12), color, 3, true);
            DrawLine(at + new Vector2(-12, 1), at + new Vector2(0, 11), color, 2, true);
            if (icon == "hammer") DrawLine(at + new Vector2(-1, -14), at + new Vector2(17, -2), color, 8, true);
            if (icon == "thorn") { DrawLine(at + new Vector2(-14, -5), at + new Vector2(10, 10), color, 2, true); DrawLine(at + new Vector2(0, -16), at + new Vector2(0, 15), color, 1, true); }
        }
    }
    private void DrawCoinRow(DuelCoinView[] coins, DuelSkill? fallback, Vector2 center, string actor) =>
        DrawCoinRowOn(this, coins, fallback, center, actor);
    private void DrawCoinRowOn(CanvasItem target, DuelCoinView[] coins, DuelSkill? fallback, Vector2 center, string actor) {
        bool sharedRolling = SharedExchange is not null && !SharedRevealed;
        if (sharedRolling) coins = actor == "player" ? SharedExchange!.Begin.PlayerCoins : SharedExchange!.Begin.EnemyCoins;
        int count = coins.Length > 0 ? coins.Length : fallback?.CoinCount ?? 0;
        float originalUiScale=coinUiScale;float space=actor=="player"?playerCoinZone.Size.X:enemyCoinZone.Size.X;coinUiScale=Math.Min(coinUiScale,Math.Max(.15f,space/Math.Max(70,count*70)));
        for (int i = 0; i < count; i++) {
            var coin = coins.Length > 0 ? coins[i] : null;
            bool beforeReveal = activeStep?.Coin?.CoinId == coin?.Id && activeStep?.Coin is not null && activeRig?.Definition is { } clip
                && activeRig.PlaybackPosition < clip.Sections[activeStep.Section].Markers["reveal"];
            bool rolling = Busy && coin?.Destroyed != true && (sharedRolling&&(!Session.IsV2||SharedExchange!.Coins.Any(c=>c.CoinId==coin?.Id)) || beforeReveal&&(!Session.IsV2||activeStep?.Coin?.CoinId==coin?.Id));
            bool flip = !ReducedMotion && rolling;
            double breakAge = coin is not null && breakTimes.TryGetValue(coin.Id, out var t) ? clock - t : 100;
            var pos = center + new Vector2((i - (count - 1) / 2f) * 70 * coinUiScale, 0);
            CoinOn(target, pos, rolling ? null : coin?.Heads, coin?.Power ?? fallback?.CoinPower ?? 0, coin?.Destroyed ?? false, flip, breakAge, i,
                sharedRolling ? SharedTime : activeRig?.PlaybackPosition ?? age, actor, coin?.Id ?? "", coin?.Index ?? i + 1);
        }
        coinUiScale=originalUiScale;
    }
    private void CoinOn(CanvasItem target, Vector2 center, bool? heads, int power, bool broken, bool flip, double brokenAge, int index, double spinTime, string actor, string id, int originalIndex) {
        Color metal = power < 0 ? Blue : Gold;
        float xscale = flip ? Math.Max(.10f, Math.Abs((float)Math.Cos(spinTime * 35))) : 1;
        frameCoins.Add(new(actor, id, originalIndex, flip, broken ? null : heads, xscale, spinTime));
        if (broken) {
            LocalTransformOn(target,center,0,Vector2.One*coinUiScale);center=Vector2.Zero;
            target.DrawArc(center, 23, .2f, 2.5f, 18, new Color(metal, .2f), 2, true); target.DrawArc(center, 23, 3.2f, 5.8f, 18, new Color(metal, .2f), 2, true);
            target.DrawLine(center + new Vector2(-8, -12), center + new Vector2(4, 0), new Color(metal, .35f), 2);
            target.DrawLine(center + new Vector2(4, 0), center + new Vector2(-3, 13), new Color(metal, .35f), 2);
            if (!ReducedMotion && brokenAge < .5) for (int s = 0; s < 8; s++) {
                float angle = s * Mathf.Tau / 8, d = 16 + (float)brokenAge * 95;
                var p = center + Vector2.FromAngle(angle) * d + new Vector2(0, (float)(brokenAge * brokenAge * 100));
                target.DrawColoredPolygon([p, p + Vector2.FromAngle(angle + 1) * 8, p + Vector2.FromAngle(angle - 1) * 6], new Color(metal, 1 - (float)brokenAge * 2));
            }
            LocalTransformOn(target,Vector2.Zero,0,Vector2.One);return;
        }
        LocalTransformOn(target, center, 0, new Vector2(xscale, 1)*coinUiScale);
        bool face = flip ? Math.Cos(spinTime * 35) > 0 : heads ?? true;
        if (IAPunkArt.Tile(face ? IAPunkTile.Heads : IAPunkTile.Tails) is { } token)
            target.DrawTextureRect(token, new Rect2(-27, -27, 54, 54), false);
        else
        {
            target.DrawCircle(Vector2.Zero, 27, IAPunkTheme.Paper);
            target.DrawArc(Vector2.Zero, 25, 0, Mathf.Tau, 40, IAPunkTheme.Ink, 2, true);
            LabelOn(target, face ? "◆" : "◐", -16, 7, 22, IAPunkTheme.Ink, 32, HorizontalAlignment.Center);
        }
        if (flip) target.DrawArc(new Vector2(-3, -3), 19, (float)spinTime * 8, (float)spinTime * 8 + 1.7f, 20, new Color(1, 1, .9f, .7f), 3, true);
        LocalTransformOn(target, Vector2.Zero, 0, Vector2.One);
        LabelOn(target, heads is null && !Busy ? $"{(power >= 0 ? "+" : "−")}{Math.Abs(power)}" : heads == true ? "CARA" : heads == false ? "COROA" : "…", center.X - 34, center.Y + 43*coinUiScale, Math.Max(9,(int)(11*hudUnit)), metal, 68, HorizontalAlignment.Center);
    }
    private void DrawImpact() {
        double time = clock - impactTime;
        if (time > .42 || shownDamage is null) return;
        bool targetPlayer = attackSide != 1; var pose = ActorMotion(targetPlayer);
        Vector2 center = new(ActorRoot(targetPlayer) + (ReducedMotion ? 0 : pose.X * (targetPlayer ? 1 : -1)), 432 + (ReducedMotion ? 0 : pose.Y));
        ArenaTransform(Vector2.Zero);
        Color tint = lastVfx == "blue" ? Blue : lastVfx == "red" ? Red : Gold;
        if (!ReducedMotion) {
            for (int i = 0; i < 11; i++) {
                float angle = i * Mathf.Tau / 11 + .3f, progress = (float)time / .42f;
                DrawLine(center + Vector2.FromAngle(angle) * (18 + progress * 60), center + Vector2.FromAngle(angle) * (42 + progress * 110), new Color(tint, 1 - progress), 2, true);
            }
            DrawLine(center + new Vector2(-60, 40), center + new Vector2(65, -70), new Color(tint, (float)Math.Max(0, 1 - time * 5)), lastAnimation == "heavy" ? 7 : 3, true);
        }
        // Damage is displayed in the fixed HUD log, independently of world zoom.
        LocalTransform(Vector2.Zero, 0, Vector2.One);
    }
}


