using Godot;
using Threadbound.Core.Duel;
using Threadbound.Presentation;

public partial class DuelView {
    private void ShowAnimationConfigurationError(Exception error) {
        controls.Hide(); SetProcess(false); SetProcessInput(false); GD.PushError(error.ToString());
        var panel = new PanelContainer(); panel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); panel.AddThemeStyleboxOverride("panel", GameApp.Box("#101826", "#d87575")); AddChild(panel);
        var box = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center }; panel.AddChild(box);
        box.AddChild(GameApp.Text("ERRO NA COREOGRAFIA · REPRODUÇÃO BLOQUEADA", 28, new Color("ffb4a3")));
        box.AddChild(GameApp.Text(error.Message, 22));
        box.AddChild(GameApp.Text("Corrija Data/Animation/duel-animations.json, compile e abra o modo novamente. Nenhuma animação genérica substituiu o clip ausente.", 18));
        var back = new Button { Text = "Voltar ao menu", CustomMinimumSize = new Vector2(0, 50) }; back.Pressed += () => ExitRequested?.Invoke(); box.AddChild(back);
    }
    private AnimationDefinitions animationData = null!;
    private CoinAnimationDirector animationDirector = null!;
    private CombatAnimationEventBridge animationBridge = new();
    private readonly Dictionary<string, CoinMotionRig> motionRigs = [];
    private readonly Queue<AnimationStep> animationQueue = new();
    private AnimationStep? activeStep;
    private CoinMotionRig? activeRig;
    private bool animationDone, paused;
    private bool suppressAnimationSound;
    private string pendingAttack = "";
    private int presentationEpoch;
    private string choreographyLabel = "";
    private string lastMarker = "";
    private double contactAt = -100;
    private readonly List<AnimationTrace> animationTrace = [];
    private readonly ClashChoreographyController clashChoreography = new();
    public ClashArenaFrame ArenaFrame => clashChoreography.Frame;
    public float PlaybackSpeed => IsToolPreview&&ToolPlaybackRate is{} rate?rate:SpeedMultipliers[SpeedLevel - 1];
    public IReadOnlyList<AnimationTrace> AnimationTraceLog => animationTrace;
    public string ActiveClip => activeStep?.Clip ?? "";
    public string ActiveSection => activeStep?.Section ?? "";
    public bool AnimationPaused => paused;
    public double AnimationPosition => activeRig?.PlaybackPosition ?? 0;
    public DuelSnapshot DisplaySnapshot => displayed;
    public IReadOnlyList<DuelEvent> DisplayedEvents => presented;
    public sealed record AnimationTrace(ulong Frame, int Epoch, string Kind, string Clip, string Section, string Actor,
        string CoinId, int OriginalIndex, int Exchange, bool? Heads, string Marker, int EventSequence, int PlayerHp, int EnemyHp,
        float PlayerX, float EnemyX, float CameraCenter, float CameraZoom, string MotionPhase, string PlayerReaction, string EnemyReaction);

    private void InitializeDirector() {
        animationData = System.Text.Json.JsonSerializer.Deserialize<AnimationDefinitions>(System.IO.File.ReadAllText(ProjectSettings.GlobalizePath("res://Resources/Data/Animation/duel-animations.json")),AnimationDefinitions.Json)!;
        if(sampleMovie && OS.GetCmdlineUserArgs().Contains("--asymmetric-prep"))ConfigureAsymmetricAuditClips();
        if(editorCharacter is not null)EditorDuelCatalog.AddPresentation(animationData,catalog,editorCharacter,editorVisuals!,"player",false);
        if(enemyCharacter is not null)EditorDuelCatalog.AddPresentation(animationData,catalog,enemyCharacter,editorVisuals!,"enemy",false);
        if(editorCharacter is not null)ChoreographyBindings.ApplyDefinitions(cinema.Profile,editorCharacter,animationData,"player",m=>GD.PushWarning(m));
        if(enemyCharacter is not null)ChoreographyBindings.ApplyDefinitions(cinema.Profile,enemyCharacter,animationData,"enemy",m=>GD.PushWarning(m));
        animationData.Validate(catalog);
        animationDirector = new CoinAnimationDirector(animationData);
        simultaneous = new SimultaneousClashPresenter(animationData);
        var library = CoinMotionRig.BuildLibrary(animationData);
        if (!IsToolPreview && (OS.GetCmdlineUserArgs().Contains("--coin-director-smoke") || OS.GetCmdlineUserArgs().Contains("--coin-director-video"))) {
            string path = ProjectSettings.GlobalizePath("res://Animations/Duel"); System.IO.Directory.CreateDirectory(path);
            var result = ResourceSaver.Save(library, path + "/CoinLibrary.tres");
            if (result != Error.Ok) throw new Exception("Não foi possível salvar AnimationLibrary: " + result);
        }
        foreach (string id in new[] { "player", "enemy", "beat" }) {
            var rig = new CoinMotionRig { Name = "CoinRig_" + id }; AddChild(rig); rig.Initialize(animationData, library); motionRigs[id] = rig;
            rig.Marker += AnimationMarkerReached; rig.Finished += RigFinished;
        }
        ConfigureCharacterRecovery();
        EnsureClashChoreography();
    }
    private void Trace(string kind, string marker = "", int sequence = 0, CoinAnimationSelection? selection = null) {
        if (animationTrace.Count >= 4000 && !sampleMovie && !captureCharacterPresentation && !OS.GetCmdlineUserArgs().Any(a => a.Contains("audit") || a.Contains("smoke") || a.Contains("video")))
            animationTrace.RemoveAt(0);
        var coin = selection ?? activeStep?.Coin;
        animationTrace.Add(new(Engine.GetProcessFrames(), presentationEpoch, kind, selection?.Clip ?? activeStep?.Clip ?? "", selection?.Section ?? activeStep?.Section ?? "", selection?.Actor ?? activeStep?.Actor ?? "",
            coin?.CoinId ?? "", coin?.OriginalIndex ?? 0, coin?.Exchange ?? activeStep?.Exchange?.Exchange ?? 0, coin?.Heads, marker, sequence, displayed.Player.Hp, displayed.Enemy.Hp,
            ArenaFrame.PlayerX, ArenaFrame.EnemyX, ArenaFrame.CameraCenter, ArenaFrame.CameraZoom, ArenaFrame.Phase, ActorReaction(true).ToString(), ActorReaction(false).ToString()));
    }
    private bool stepMode, waitingForCoin, waitingForPreDamage, preDamagePauseArmed;
    private double coinPauseAt = double.PositiveInfinity;
    private Node2D? victoryAura;
    private string auraOwner = "";

    private bool HasPendingExchangeReaction() =>
        Session.IsV2 && Session.Phase == "Reaction" && Session.PendingReaction is { Window: "Exchange" } r
        && SharedExchange is { } ex && r.CardIndex == ex.Begin.CardIndex && r.Exchange == ex.Begin.Exchange;

    private bool HasPendingPreDamageReaction() =>
        Session.IsV2 && Session.Phase == "Reaction" && Session.PendingReaction is { Window: "PreDamage" } reaction
        && reaction.CardIndex == cinemaHud.Clash;

    private void ToggleStrikeMode()
    {
        if (!ReferenceHudActive || IsToolPreview) return;
        stepMode = !stepMode;
        if (!stepMode && AtDecision) ContinueFromPause(null);
        else if (stepMode && timedDecision > 0)
        {
            waitingForCoin = ShowingCoin;
            waitingForPreDamage = !waitingForCoin;
            timedDecision = 0;
            paused = true;
        }
        SavePlaybackPreferences();
    }

    private double victoryCueRemaining;
    // Hold the fully opened band while the winner's spiral keeps its own clock.
    private const float VictoryHoldAge = .22f, VictoryFadeEnd = .445f;
    private float victoryAuraTime;
    private float VictoryRise => Mathf.SmoothStep(VictoryHoldAge, VictoryFadeEnd, cutInAge);
    private float VictoryOpacity => 1 - Mathf.SmoothStep(VictoryHoldAge + .045f, VictoryFadeEnd, cutInAge);
    // Only the presentation waits. Event delivery still belongs to the original clip markers.
    private const float ResultSeconds = .40f, BreakSeconds = .30f, FeedSeconds = .20f;
    private float resultAge = ResultSeconds, timedDecision;
    private bool ShowingCoin => waitingForCoin || (timedDecision > 0 && SharedExchange != null);
    private bool ShowingPreDamage => waitingForPreDamage || (timedDecision > 0 && SharedExchange == null);
    private bool VictoryVisible => battleCutIn != null && auraOwner.Length > 0 && cutInAge < VictoryFadeEnd && victoryCueRemaining > 0;
    private float breakRemaining, feedRemaining;
    private bool waitingAfterReaction;
    private string chosenReaction = "";
    private bool StageCoins => ReferenceHudActive && !IsToolPreview && Session.IsV2;
    private bool AwaitingDash => feedRemaining > 0 && CinemaEnabled && cinema.Phase == "Dash";
    private bool AtDecision => ShowingCoin || ShowingPreDamage || waitingAfterReaction;

    private bool HoldCoinMotion(double delta)
    {
        if (!StageCoins) return false;
        // The gold pulse can complete while the actors wait at contact.
        float dt = (float)delta;
        if (!paused || waitingForCoin) resultAge = Math.Min(ResultSeconds, resultAge + dt);
        if (timedDecision > 0 && !paused)
        {
            if (timedDecision <= dt) ContinueFromPause(null);
            else timedDecision -= dt;
        }
        if (timedDecision <= 0 && resultAge >= .15f && breakRemaining <= 0 && feedRemaining <= 0)
            return false;
        if (!paused && !AwaitingDash)
        {
            breakRemaining = Math.Max(0, breakRemaining - dt);
            feedRemaining = Math.Max(0, feedRemaining - dt);
        }
        foreach (var motion in motionRigs.Values) motion.Player.SpeedScale = 0;
        return true;
    }

    private void ArmCoinPause(AnimationStep step)
    {
        // Stop after the shared contact has delivered both faces and the comparison result.
        coinPauseAt = !IsToolPreview && ReferenceHudActive && step.Clash is { } block
            ? block.Contact + .0001 : double.PositiveInfinity;
    }

    private void AdvanceCoinResult(CoinMotionRig rig, double delta)
    {
        if (!paused && rig == activeRig && rig.Player.SpeedScale > 0 && double.IsFinite(coinPauseAt))
        {
            double left = coinPauseAt - rig.PlaybackPosition;
            if (left <= delta * rig.Player.SpeedScale)
            {
                coinPauseAt = double.PositiveInfinity;
                if (!StageCoins) { rig.Player.Advance(delta); return; }
                if (left > 0) rig.Player.Advance(left / rig.Player.SpeedScale);
                if (SharedExchange is null || !SharedRevealed)
                    throw new InvalidOperationException("Resultado de moeda ainda não foi revelado.");
                resultAge = 0;
                rig.Player.SpeedScale = 0;
                if (stepMode)
                {
                    waitingForCoin = paused = true;
                    Trace("CoinResultPaused");
                }
                else timedDecision = ResultSeconds;
                return;
            }
        }
        // A slow frame must not run past the fracture marker and finish the clip at once.
        if (StageCoins && rig == activeRig && SharedRevealed && SharedExchange is { Destroyed: not null } exchange
            && rig.Player.SpeedScale > 0 && activeStep?.Clash != null && lastMarker != "knockback")
        {
            double untilBreak = exchange.Knockback + .0001 - rig.PlaybackPosition;
            if (untilBreak > 0) delta = Math.Min(delta, untilBreak / rig.Player.SpeedScale);
        }
        rig.Player.Advance(delta);
    }

    private void AppendDirectedEvents(IReadOnlyList<DuelEvent> more)
    {
        if (more.Count == 0) return;
        AppendClashChoreography(more);
        foreach (var step in animationDirector.Build(more))
            animationQueue.Enqueue(step.Clip == "@recovery" && authoredRecoverySeconds > 0 ? step with { BeatDuration = authoredRecoverySeconds } : step);
    }

    private void ContinueFromPause(string? reactionPassiveId = null)
    {
        if (!Busy || !AtDecision) return;
        bool resolveExchange = ShowingCoin && HasPendingExchangeReaction();
        bool resolvePreDamage = ShowingPreDamage && HasPendingPreDamageReaction();
        if (resolveExchange || resolvePreDamage)
        {
            var more = Session.ResolveReaction(reactionPassiveId);
            AppendDirectedEvents(more);
            // ResolveReaction may already have advanced to a later pair. Present the
            // returned snapshots at their own markers, including the passive impact.
            if (!string.IsNullOrEmpty(reactionPassiveId))
                chosenReaction = reactionPassiveId;
        }
        if ((ShowingPreDamage || waitingAfterReaction) && VictoryVisible &&
            string.IsNullOrEmpty(reactionPassiveId) && !ReducedMotion &&
            victoryAura != null && !victoryAura.Call("is_playing").AsBool())
            victoryAura.Call("play");
        timedDecision = 0;
        waitingForCoin = waitingForPreDamage = waitingAfterReaction = false;
        preDamagePauseArmed = false;
        paused = false;
        Trace(string.IsNullOrEmpty(reactionPassiveId) ? "Resumed" : "ReactionChosen", reactionPassiveId ?? "");
    }

    private void PrepareVictoryAura()
    {
        if (IsToolPreview || !ReferenceHudActive || victoryAura != null) return;
        var bridge = new PixelFxBridge();
        var config = bridge.LoadAllPresets().FirstOrDefault(p => p.Name == "AuraVitoriaClash" && p.EffectId == "holy/clash-victory")
            ?? new VfxPresetData { EffectId = "holy/clash-victory", Seed = 17 };
        victoryAura = bridge.CreatePixelFx2D(config);
        victoryAura.Name = "ClashVictoryAura";
        victoryAura.Set("autoplay", false);
        victoryAura.Hide();
        AddChild(victoryAura);
        // Bake outside the hit frame, using the exact options of the studio node.
        victoryAura.GetScript().AsGodotObject().Call("prebake", config.EffectId, victoryAura.Call("fx_options"), "");
    }

    private void ShowVictoryAura(string actor)
    {
        if (!StageCoins || actor is not ("player" or "enemy")) return;
        victoryCueRemaining = battleCutIn != null ? CutInSeconds : .30;
        victoryAuraTime = cutInAge = 0;
        preDamagePauseArmed = true;
        auraOwner = actor;
        if (victoryAura is null || !VictoryVisible) return;
        victoryAura.ZIndex = LitActive ? -4 : 1;
        Color auraTint = ActorThemeProfile(actor == "player").IsExplicit
            ? ActorThemeColor(actor == "player").Lerp(Colors.White, 0.25f)
            : Colors.White;
        auraTint.A = ReducedMotion ? .52f : 1f;
        victoryAura.Modulate = auraTint;
        victoryAura.Call("play");
    }

    private void FollowVictoryAura()
    {
        if (victoryAura is null) return;
        if (!VictoryVisible) { victoryAura.Hide(); return; }
        var place = auraOwner == "player" ? arenaPlacement.Player : arenaPlacement.Enemy;
        float rise = ReducedMotion ? 0 : VictoryRise;
        victoryAura.Position = ArenaPoint(new Vector2(place.X, place.Y - 112 * rise));
        victoryAura.Modulate = new Color(victoryAura.Modulate, (ReducedMotion ? .52f : 1f) *
            VictoryOpacity);
        victoryAura.Scale = Vector2.One * (2.9f * ArenaZoom * ArenaPixelsPerUnit);
    }

    private void ClearStrikePresentation()
    {
        victoryCueRemaining = 0;
        battleCutIn = null;
        breakRemaining = feedRemaining = timedDecision = 0;
        resultAge = ResultSeconds;
        damagePanelHidden = false;
        waitingAfterReaction = false;
        chosenReaction = "";
        waitingForCoin = false;
        waitingForPreDamage = false;
        preDamagePauseArmed = false;
        coinPauseAt = double.PositiveInfinity;
        auraOwner = "";
        victoryAura?.Hide();
        if (cinemaHudView != null)
        {
            cinemaHudView.StrikePrompt = "";
            cinemaHudView.StrikeHighlightCoin = true;
        }
    }

    private void StartDirectedPlayback(IReadOnlyList<DuelEvent> events) {
        PrepareVictoryAura();
        previousWasAttack = false; attackGapRemaining = 0;
        animationQueue.Clear(); animationBridge = new CombatAnimationEventBridge();
        AuthoringSteps=animationDirector.Build(events);
        foreach (var step in AuthoringSteps) animationQueue.Enqueue(step.Clip=="@recovery"&&authoredRecoverySeconds>0?step with{BeatDuration=authoredRecoverySeconds}:step);
        activeStep = null; activeRig = null; animationDone = false; paused = false; pendingAttack = ""; presentationEpoch++;
        hudPlayerCard = hudEnemyCard = null;
        hudCoinPowers.Clear();
        hudCoinModifiers.Clear();
        hudLastCoin.Clear();
        Busy = true;armedHand=-1;if(CinemaHudEnabled){cinemaHud.Reset();cinemaHud.Enter(Math.Max(1,events.Where(e=>e.Kind=="SkillsPrepared").Select(e=>e.CardIndex).DefaultIfEmpty(1).Max()));} BeginClashChoreography(events); ResetSlashWipe(); TriggerSlashWipePhase1(); UpdateControls();
    }
    private double attackGapRemaining;
    private bool previousWasAttack;
    private void TickDirector(double delta) {
        if (VictoryVisible && (!paused || waitingForPreDamage || waitingAfterReaction))
            victoryAuraTime += (float)delta;
        pauseButton.Text = paused ? "P · Seguir" : "P · Pausa";
        pauseButton.Disabled = skipButton.Disabled = !Busy;
        if (HoldCoinMotion(delta)) return;
        foreach (var rig in motionRigs.Values) {
            // Keep each exchange at the selected pace so every coin remains readable.
            float sectionSpeed = 1;
            if (CinemaEnabled && rig == activeRig && activeStep?.Section == "Attack" && rig.Definition is {} clip && cinema.Profile.MinimumAttackSeconds > 0&&clip.Choreography?.ExactFrames!=true) {
                var attack = clip.Sections["Attack"];
                sectionSpeed = (float)Math.Min(1, (attack.End - attack.Start) / cinema.Profile.MinimumAttackSeconds);
            }
            if(CinemaEnabled && activeRig==rig&&rig.Definition?.Choreography?.ExactFrames!=true&&!(SharedExchange is{} authoredExchange&&authoredExchange.Rolls.Any(r=>animationData.Clip(authoredExchange.Action(r.Actor).Coin.Clip).Choreography?.ExactFrames==true))){
                var profile=cinema.Profile;
                if(activeStep?.Clash is {} exchange)sectionSpeed*=SharedTime<exchange.Contact?profile.WindupSpeed:profile.ReactionSpeed;
                else if(activeStep?.Section=="Attack")sectionSpeed*=profile.StrikeSpeed;
                else if(activeStep?.Clip=="@recovery")sectionSpeed*=profile.RecoverySpeed;
            }
            rig.Player.SpeedScale = paused||CinematicHolding||IsClashHitstop||IsClashChaseDash||CinemaEnabled&&cinema.Phase=="Dash" ? 0 : PlaybackSpeed * sectionSpeed;
        }
        if (!Busy || paused||CinematicHolding||IsClashHitstop||IsClashChaseDash||CinemaEnabled&&cinema.Phase=="Dash"||CinemaHudEnabled&&cinemaHud.BlocksFirstAction) return;
        if (clashChoreography.IsAnimating && activeRig is not null) clashChoreography.Sample(activeRig.NormalizedPosition);
        if (animationDone) {
            Trace(activeStep?.Finisher == true ? "FinisherCompleted" : "ClipCompleted", "finished");
            if (activeStep?.Finisher == true) Trace("ActionCompleted");
            previousWasAttack = activeStep?.Section == "Attack";
            attackGapRemaining = previousWasAttack && CinemaEnabled ? cinema.Profile.AttackGapSeconds : 0;
            bool reacted = chosenReaction.Length > 0 && activeStep is { Clip: "@passive", Actor: "player" }
                && activeStep.Skill == chosenReaction;
            activeStep = null; activeRig = null; animationDone = false;
            if (reacted)
            {
                chosenReaction = "";
                if (StageCoins && stepMode)
                {
                    waitingAfterReaction = paused = true;
                    return;
                }
            }
            if(IsToolPreview&&PreviewPauseAfterAction){paused=true;return;}
        }
        if (activeStep is not null) return;
        // A selected reaction may play under the held band. The next damage
        // clip still waits for the player's confirmation and the entire exit.
        if (victoryCueRemaining > 0 && chosenReaction.Length == 0)
        {
            double advance = preDamagePauseArmed
                ? Math.Min(delta, Math.Max(0, VictoryHoldAge - cutInAge)) : delta;
            cutInAge += (float)advance;
            victoryCueRemaining = Math.Max(0, victoryCueRemaining - advance);
            if (preDamagePauseArmed && cutInAge >= VictoryHoldAge)
            {
                preDamagePauseArmed = false;
                if (stepMode)
                {
                    waitingForPreDamage = paused = true;
                    Trace("PreDamagePaused");
                    return;
                }
                if (HasPendingPreDamageReaction())
                {
                    timedDecision = ResultSeconds;
                    return;
                }
            }
            if (victoryCueRemaining > 0) return;
            victoryAura?.Hide();
            battleCutIn = null;
            auraOwner = "";
        }
        while (animationQueue.TryPeek(out var next)) {
            if (previousWasAttack && next.Section == "Attack" && attackGapRemaining > 0) {
                attackGapRemaining -= delta * PlaybackSpeed;
                return;
            }
            if ((next.Clash is not null || next.Section == "Attack") && TryStartChaseDashForNext(next)) {
                return;
            }
            animationQueue.Dequeue();
            if (next.Clip != "@instant") previousWasAttack = false;
            activeStep = next; lastMarker = "";
            if (next.Clip == "@instant") {
                activeRig = null; lastMarker = "apply"; ApplySnapshots("apply");
                activeStep = null;
                if (victoryCueRemaining > 0) return;
                continue; // no timer, animation, await or idle frame between state changes
            }
            var playerPose = motionRigs["player"].Pose; var enemyPose = motionRigs["enemy"].Pose;
            activeRig = motionRigs[next.Clip.StartsWith('@') ? "beat" : next.Actor]; activeRig.PlayStep(next);
            ArmCoinPause(next);
            if (next.Clash is { } block)
            {
                BeginSharedExchange(block, playerPose, enemyPose);
                if (StageCoins)
                {
                    feedRemaining = FeedSeconds;
                    activeRig.Player.SpeedScale = 0;
                }
            }
            else if (next.Clip == "@recovery") { if(CinemaHudEnabled)cinemaHud.Exit(Session.Phase!="Planning"); clashChoreography.BeginRecovery(playerPose, enemyPose); Trace("RecoveryStarted"); }
            else if (next.Clip == "@passive") {
                stage = "Passive"; focus = true;
                var passiveList = next.Actor == "player" ? displayed?.V2?.Player.Passives : displayed?.V2?.Enemy.Passives;
                string pName = passiveList?.FirstOrDefault(p => p.Id == next.Skill)?.Name ?? next.Skill;
                headline = "PASSIVA · " + pName.ToUpperInvariant();
                Trace("PassiveStarted");
            }
            else if (next.Section == "Attack" && pendingAttack.Length > 0) {
                clashChoreography.BeginAttack(pendingAttack, animationData.Skill(next.Skill).Clash!, playerPose, enemyPose);
                pendingAttack = ""; Trace("PostClashApproachStarted");
            }
            if (!next.Clip.StartsWith('@')) {
                choreographyLabel = $"{animationData.Skill(next.Skill).Label} · {animationData.Clip(next.Clip).Label}";
                Trace(next.Finisher ? "FinisherStarted" : "ClipStarted");
                if (next.Finisher) { stage = "Finisher"; contactAt = -100; shownDamage = null; headline = "FINALIZAÇÃO · SEM DANO ADICIONAL"; detail = next.Clip; focus = true; }
            }
            return;
        }
        if (Session.IsV2 && Session.Phase == "Reaction")
        {
            AppendDirectedEvents(Session.ResolveReaction(null));
            if (animationQueue.Count > 0) return;
        }
        CompleteDirectedPlayback();
    }
    private void ApplySnapshots(string marker) {
        foreach (var ev in animationBridge.Deliver(activeStep!, marker)) {
            Present(ev); Trace("SnapshotApplied", marker, ev.Sequence);
            if (ev.Kind == "AttackStarted") pendingAttack = ev.Actor;
            if (ev.Kind == "ClashWon")
            {
                BeginBattleCutIn(ev);
                ShowVictoryAura(ev.Actor);
                Trace("ClashLostDerived", ev.Target, ev.Sequence);
            }
            if (ev.Kind is "Hit" or "SkillEnded") battleCutIn = null;
            if (ev.Kind == "SkillEnded") {
                Trace("AttackSequenceCompleted", marker, ev.Sequence);
                if (!animationQueue.TryPeek(out var following) || !following.Finisher) Trace("ActionCompleted", marker, ev.Sequence);
            }
        }
    }
    private void AnimationMarkerReached(CoinMotionRig rig, string marker) {
        if (!Busy || rig != activeRig || activeStep is null) return;
        if (clashChoreography.IsAnimating) clashChoreography.Sample(rig.NormalizedPosition);
        lastMarker = marker; Trace("Marker", marker);if(IsToolPreview)PreviewCues.Add(new(PreviewTime,marker,activeStep.Actor,activeStep.Coin?.OriginalIndex??activeStep.Clash?.Begin.Exchange??0,activeStep.Clip));if(CinemaEnabled&&marker is "contact" or "impact")cinema.Impact();OnClashChoreographyImpact(activeStep,marker);
        bool jointContact = activeStep.Clash is not null && marker == "contact", wasSuppressed = suppressAnimationSound;
        if (jointContact) suppressAnimationSound = true;
        try {
            ApplySnapshots(marker);
        } finally { suppressAnimationSound = wasSuppressed; }
        if (jointContact) RevealSharedExchange();
        if (marker == "contact" && activeStep.Clip == "@exchange") { contactAt = clock; Trace("WeaponContactNoDamage", marker); }
        if (marker is "contact" or "impact" && !activeStep.Clip.StartsWith('@')) {
            contactAt = clock;
            if (activeStep.Finisher) { Trace("VisualOnlyImpact", marker); headline = "FINALIZAÇÃO · SEM DANO ADICIONAL"; }
        }
    }
    private void RigFinished(CoinMotionRig rig) {
        if (!Busy || rig != activeRig || activeStep is null) return;
        if (clashChoreography.IsAnimating) {
            var frame = clashChoreography.Complete();
            // An attack rig retains its final authored pose/definition until the next
            // clip. Clearing it in AnimationFinished can precede this frame's Draw.
            if (activeStep.Section != "Attack") {
                motionRigs["player"].HoldPose(frame.PlayerMotion);
                motionRigs["enemy"].HoldPose(frame.EnemyMotion);
            }
            Trace(activeStep.Clash is not null ? "ExchangeMotionCompleted" : activeStep.Clip == "@recovery" ? "RecoveryCompleted" : "PreparationCompleted");
        }
        if (activeStep.Clash is not null) { SyncEvent("ExchangeFinished", "finished", activeStep.Clash.Duration, "both"); simultaneous.Reset(); }
        animationDone = true;
    }
    private void CompleteDirectedPlayback() {
        ClearStrikePresentation();
        ResetSlashWipe();
        if(CinemaHudEnabled)cinemaHud.Exit(Session.Phase!="Planning");Busy = false; focus = false; paused = false; Selected = -1; forecast = null; shownIntent = Session.Intent;
        activeStep = null; activeRig = null; choreographyLabel = ""; pendingAttack = "";
        clashChoreography.Reset();
        simultaneous.Reset();
        foreach (var rig in motionRigs.Values) rig.ResetPose(); EndClashChoreography(); UpdateControls();SaveV2Progress();PlaybackCompleted?.Invoke(Session);
    }
    public void PauseAnimation() {
        if (!Busy) return;
        if (AtDecision && timedDecision <= 0) { ContinueFromPause(null); return; }
        paused = !paused; Trace(paused ? "InterruptedPaused" : "Resumed");
    }
    public void SkipAnimation() {
        if (!Busy) return;
        Trace("Skip");
        if (Session.IsV2 && Session.Phase == "Reaction") AppendDirectedEvents(Session.ResolveRemainingWithoutReactions());
        var remaining = activeStep is null ? animationQueue.ToArray() : new[] { activeStep }.Concat(animationQueue).ToArray();
        suppressAnimationSound = true;
        try { foreach (var ev in animationBridge.Flush(remaining)) { Present(ev); Trace("SnapshotSkipped", "skip", ev.Sequence); } }
        finally { suppressAnimationSound = false; }
        animationQueue.Clear(); foreach (var rig in motionRigs.Values) rig.ResetPose();
        CompleteDirectedPlayback();
    }
    private void ResetDirector() {
        ClearStrikePresentation();
        ResetCharacterContactAlignment();
        ResetClashChoreography();
        ResetRulerChoreography();
        ResetSlashWipe();
        ResetMotionTrails();
        lastFrameAudio.Clear(); AuthoredFrameAudioPlayCount = 0;
        presentationEpoch++; animationQueue.Clear(); activeStep = null; activeRig = null; animationDone = false; paused = false; pendingAttack = "";
        clashChoreography.Reset();
        simultaneous?.Reset(); coinSyncEvents.Clear(); renderedCombatFrames.Clear();
        foreach (var rig in motionRigs.Values) rig.ResetPose(); animationBridge.Reset(); choreographyLabel = ""; animationTrace.Clear();
    }
    public void RestartDirectedBattle(uint newSeed) {
        if (Busy) { Trace("CancelledForRestart"); animationQueue.Clear(); foreach (var rig in motionRigs.Values) rig.ResetPose(); Busy = false; }
        StartNew(newSeed);
    }
}
