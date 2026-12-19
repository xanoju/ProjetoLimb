using Godot;
using Threadbound.Presentation;

public partial class DuelView {
    private SimultaneousClashPresenter simultaneous = null!;
    public ClashExchangeTimeline? SharedExchange => simultaneous?.Active;
    public bool SharedRevealed => simultaneous?.Revealed == true;
    public double SharedTime => activeStep?.Clash is null ? 0 : activeRig?.PlaybackPosition ?? 0;
    public sealed record CoinSyncEvent(ulong Frame, int Epoch, string Timeline, string Kind, string Marker, double LogicalTime, double ObservedTime, string Actor, string CoinId, bool? Heads);
    public sealed record RenderedCoin(string Actor, string Id, int OriginalIndex, bool Spinning, bool? ShownHeads, float HorizontalScale, double SpinTime);
    public sealed record RenderedActor(string Actor, string Clip, string CoinId, string RigClip, MotionPose Pose, float X, float Y, VisualBounds Bounds, float RootX);
    public sealed record RenderedCombatFrame(ulong Frame, int Epoch, string Timeline, string Section, double Time, double ContactTime, bool Revealed,
        bool Paused, float Speed, int PlayerHp, int EnemyHp, RenderedActor Player, RenderedActor Enemy, RenderedCoin[] Coins, float CameraCenter, float CameraZoom);
    private readonly List<CoinSyncEvent> coinSyncEvents = [];
    private readonly List<RenderedCombatFrame> renderedCombatFrames = [];
    private readonly List<RenderedCoin> frameCoins = [];
    public IReadOnlyList<CoinSyncEvent> CoinSyncEvents => coinSyncEvents;
    public IReadOnlyList<RenderedCombatFrame> RenderedCombatFrames => renderedCombatFrames;
    private bool CaptureRenderedEvidence => OS.GetCmdlineUserArgs().Any(x => x is "--simultaneous-clash-smoke" or "--simultaneous-clash-video" or "--video-duel-audit" || x.StartsWith("--brawler-matchup-audit=", StringComparison.Ordinal));
    private void SyncEvent(string kind, string marker, double logicalTime, string actor, string id = "", bool? heads = null) {
        if (SharedExchange is not { } block) return;
        coinSyncEvents.Add(new(Engine.GetProcessFrames(), presentationEpoch, block.Id, kind, marker, logicalTime, SharedTime, actor, id, heads));
    }
    private void BeginSharedExchange(ClashExchangeTimeline block, MotionPose player, MotionPose enemy) {
        simultaneous.Begin(block, player, enemy); clashChoreography.BeginSimultaneous(block, player, enemy);
        choreographyLabel = "Os dois lados lutam enquanto todas as moedas giram";
        Trace("ExchangeMotionStarted");
        foreach (var coin in block.Coins) {
            SyncEvent("SpinStarted", "begin", 0, coin.Actor, coin.CoinId);
            Trace("CoinSegmentBound", "begin", selection: coin);
        }
        foreach (string actor in new[] { "player", "enemy" }) Trace("ClashActionStarted", "begin", selection: block.Action(actor).Coin);
    }
    private void RevealSharedExchange() {
        if (SharedExchange is not { } block) return;
        simultaneous.Reveal();
        SyncEvent("WeaponContact", "contact", block.Contact, "both");
        foreach (var coin in block.Coins) SyncEvent("FaceRevealed", "contact", block.Contact, coin.Actor, coin.CoinId, coin.Heads);
        choreographyLabel = block.Result.Actor == "" ? "Empate matemático · posições preservadas" : block.Result.Actor == "player" ? "Paladino vence · Cavaleiro Negro defende e recua" : "Cavaleiro Negro vence · Paladino defende e recua";
        contactAt = clock;
        Trace("WeaponContactNoDamage", "contact");
    }
    private void CaptureRenderedFrame() {
        if (!CaptureRenderedEvidence || !Busy || renderedCombatFrames.Count >= 18000) return;
        ulong frame = Engine.GetProcessFrames();
        // Fast exchanges last only 18 frames at 60 fps: retain every actual draw.
        RenderedActor Actor(bool player) {
            string actor = player ? "player" : "enemy"; var segment = simultaneous.SegmentAt(actor, SharedTime);
            var render = player ? playerRender : enemyRender; var place = player ? arenaPlacement.Player : arenaPlacement.Enemy;
            return new(actor, segment?.Coin.Clip ?? motionRigs[actor].Step?.Clip ?? "", segment?.Coin.CoinId ?? motionRigs[actor].Step?.Coin?.CoinId ?? "",
                motionRigs[actor].Step?.Clip ?? "", render.Pose, place.X, place.Y, place.Bounds, player ? ArenaFrame.PlayerX : ArenaFrame.EnemyX);
        }
        renderedCombatFrames.Add(new(frame, presentationEpoch, SharedExchange?.Id ?? "", activeStep?.Section ?? "", SharedTime, SharedExchange?.Contact ?? 0,
            SharedRevealed, paused, PlaybackSpeed, displayed.Player.Hp, displayed.Enemy.Hp, Actor(true), Actor(false), frameCoins.ToArray(), ArenaCenter, ArenaZoom));
    }
}
