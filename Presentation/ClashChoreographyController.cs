using Threadbound.Core.Duel;

namespace Threadbound.Presentation;

public enum ClashReaction { None, ClashAttack, DominantStrike, SuccessfulBlock, BrokenBlock, LightRecoil, StrongRecoil, OffBalance, Recovery, AttackImpact }
public sealed record ClashArenaFrame(float PlayerX, float EnemyX, MotionPose PlayerMotion, MotionPose EnemyMotion,
    ClashReaction PlayerReaction, ClashReaction EnemyReaction, float CameraCenter, float CameraZoom, float Shake, float Contact, string Phase);

// Pure presentation: reads the winner already selected by the Core. Owns no HP, coins or RNG.
// Progress comes from AnimationPlayer, so pause, speed changes and completion share one clock.
public sealed class ClashChoreographyController {
    public const float PlayerHome = 365, EnemyHome = 1075, ArenaLeft = 280, ArenaRight = 1160;
    public const float DesiredDistance = 280, ContactDistance = 230;
    public static readonly MotionPose ReadyPose = new(0, 0, 0, 1, 1, 1, 0, 0);
    public ClashArenaFrame Frame { get; private set; } = Home();
    public bool IsAnimating => mode.Length > 0;
    private string mode = "", winner = "";
    private string previousWinner = "";
    private bool strong;
    private ClashArenaFrame from = Home();
    private float toPlayer, toEnemy, contactPlayer, contactEnemy;
    private ClashExchangeTimeline? shared;
    private static ClashArenaFrame Home() => new(PlayerHome, EnemyHome, MotionPose.Rest, MotionPose.Rest,
        ClashReaction.None, ClashReaction.None, 720, 1, 0, 0, "Planning");
    public int DirectionToOpponent(string actor) => actor == "player" ? 1 : actor == "enemy" ? -1 : throw new ArgumentException("Unknown actor");
    private void Begin(string next, MotionPose player, MotionPose enemy) {
        from = Frame with { PlayerMotion = player, EnemyMotion = enemy }; Frame = from; mode = next; shared = null;
    }
    public void BeginPreparation(MotionPose player, MotionPose enemy, float distance = DesiredDistance) {
        Begin("Preparation", player, enemy);
        float center = Math.Clamp((Frame.PlayerX + Frame.EnemyX) / 2, ArenaLeft + distance / 2, ArenaRight - distance / 2);
        toPlayer = center - distance / 2; toEnemy = center + distance / 2;
    }
    public void BeginSimultaneous(ClashExchangeTimeline timeline, MotionPose player, MotionPose enemy) {
        Begin("Simultaneous", player, enemy); shared = timeline; winner = timeline.Result.Actor;
        var losing = winner == "player" ? timeline.Destroyed?.EnemyCoins : timeline.Destroyed?.PlayerCoins;
        strong = losing is { Length: > 0 } && losing.All(c => c.Destroyed);
        var settings = winner == "enemy" ? timeline.EnemySettings : timeline.PlayerSettings;
        float contact = Math.Max(timeline.PlayerSettings.ContactDistance, timeline.EnemySettings.ContactDistance);
        // Pursuit follows the PREVIOUS exchange, never the unrevealed result of this one.
        float gap = Frame.EnemyX - Frame.PlayerX;
        float closing = gap <= contact + 32 ? 0 : gap - contact;
        float playerShare = previousWinner == "player" ? 1f : previousWinner == "enemy" ? 0f : .5f;
        contactPlayer = Frame.PlayerX + closing * playerShare;
        contactEnemy = Frame.EnemyX - closing * (1 - playerShare);
        float recoil = Math.Clamp(settings.KnockbackDistance * .4f, 20, 40);
        // A planted victor and an independently displaced loser. No pair-wide slide.
        toPlayer = winner == "enemy" ? Math.Max(ArenaLeft, contactPlayer - recoil) : winner=="player"?Math.Min(contactPlayer+18,contactEnemy-300):contactPlayer;
        toEnemy = winner == "player" ? Math.Min(ArenaRight, contactEnemy + recoil) : winner=="enemy"?Math.Max(contactEnemy-18,contactPlayer+300):contactEnemy;
    }
    public void BeginAttack(string actor, ClashPresentationSettings settings, MotionPose player, MotionPose enemy) {
        Begin("AttackApproach", player, enemy); winner = actor;
        toPlayer = actor == "player" ? Math.Clamp(Frame.EnemyX - settings.AttackDistance, ArenaLeft, Frame.EnemyX - 300) : Frame.PlayerX;
        toEnemy = actor == "enemy" ? Math.Clamp(Frame.PlayerX + settings.AttackDistance, Frame.PlayerX + 300, ArenaRight) : Frame.EnemyX;
    }
    public void BeginExchange(DuelEvent resolved, DuelEvent? destroyed, MotionPose player, MotionPose enemy) {
        if (resolved.Kind != "ExchangeResolved" || resolved.Actor is not ("player" or "enemy" or "")) throw new ArgumentException("Expected a Core exchange result");
        Begin("Exchange", player, enemy); winner = resolved.Actor;
        var losingCoins = winner == "player" ? destroyed?.EnemyCoins : destroyed?.PlayerCoins;
        strong = losingCoins is { Length: > 0 } && losingCoins.All(c => c.Destroyed);
        float direction = winner == "player" ? 1 : winner == "enemy" ? -1 : 0;
        float center = (Frame.PlayerX + Frame.EnemyX) / 2;
        float endCenter = Math.Clamp(center + direction * (strong ? 104 : 80), ArenaLeft + DesiredDistance / 2, ArenaRight - DesiredDistance / 2);
        toPlayer = endCenter - DesiredDistance / 2; toEnemy = endCenter + DesiredDistance / 2;
        float contactCenter = Math.Clamp(center + direction * 24, ArenaLeft + ContactDistance / 2, ArenaRight - ContactDistance / 2);
        contactPlayer = contactCenter - ContactDistance / 2; contactEnemy = contactCenter + ContactDistance / 2;
    }
    public void BeginRecovery(MotionPose player, MotionPose enemy) {
        Begin("Recovery", player, enemy); toPlayer = PlayerHome; toEnemy = EnemyHome;
    }
    public ClashArenaFrame Sample(double progress) {
        if (!IsAnimating) return Frame;
        float t = (float)Math.Clamp(progress, 0, 1), a = Ease(mode == "AttackApproach" ? t / .38f : t);
        if (shared is not null) return SampleShared(t);
        float p, e, contact = 0, shake = 0;
        MotionPose pm, em;
        ClashReaction pr = ClashReaction.Recovery, er = ClashReaction.Recovery;
        string phase = mode;
        if (mode == "Exchange") {
            if (t <= .36f) { float k = Ease(t / .36f); p = Mix(from.PlayerX, contactPlayer, k); e = Mix(from.EnemyX, contactEnemy, k); }
            else { float k = Ease((t - .36f) / .46f); p = Mix(contactPlayer, toPlayer, k); e = Mix(contactEnemy, toEnemy, k); }
            var strike = new MotionPose(12, -4, .15f, 1, .97f, 1, .8f, 0);
            var block = new MotionPose(-5, 3, -.16f, 1, .94f, 1, .25f, 0);
            var recoil = new MotionPose(-10, strong ? -8 : 0, strong ? -.32f : -.20f, 1, strong ? .86f : .94f, 1, 0, 0);
            MotionPose ActorPose(bool player) {
                bool dominant = winner == (player ? "player" : "enemy");
                var initial = player ? from.PlayerMotion : from.EnemyMotion;
                var atContact = dominant ? strike : block;
                if (t < .36f) return Blend(initial, atContact, Ease(t / .36f));
                var pushed = dominant || winner == "" ? ReadyPose : recoil;
                if (t < .65f) return Blend(atContact, pushed, Ease((t - .36f) / .29f));
                return Blend(pushed, ReadyPose, Ease((t - .65f) / .35f));
            }
            ClashReaction Reaction(bool player) {
                bool dominant = winner == (player ? "player" : "enemy");
                if (t >= .82f) return ClashReaction.Recovery;
                if (winner == "") return t < .52f ? ClashReaction.SuccessfulBlock : ClashReaction.LightRecoil;
                if (dominant) return ClashReaction.DominantStrike;
                if (t < .36f) return ClashReaction.SuccessfulBlock;
                if (t < .52f) return ClashReaction.BrokenBlock;
                if (t < .70f) return strong ? ClashReaction.StrongRecoil : ClashReaction.LightRecoil;
                return strong ? ClashReaction.OffBalance : ClashReaction.Recovery;
            }
            pm = ActorPose(true); em = ActorPose(false); pr = Reaction(true); er = Reaction(false);
            phase = t < .30f ? "ExchangeChoreography" : t < .40f ? "WeaponContact" : t < .52f ? "ExchangeResult" : t < .82f ? "Knockback" : "Reposition";
            contact = t < .30f || t > .52f ? 0 : MathF.Sin((t - .30f) / .22f * MathF.PI);
            shake = 0;
        } else {
            p = Mix(from.PlayerX, toPlayer, a); e = Mix(from.EnemyX, toEnemy, a);
            var target = mode == "Recovery" ? MotionPose.Rest : ReadyPose;
            pm = Blend(from.PlayerMotion, mode == "AttackApproach" && winner != "player" ? MotionPose.Rest : target, a);
            em = Blend(from.EnemyMotion, mode == "AttackApproach" && winner != "enemy" ? MotionPose.Rest : target, a);
        }
        float center = Mix(from.CameraCenter, (toPlayer + toEnemy) / 2, a);
        float zoom = Mix(from.CameraZoom, mode == "Recovery" ? 1 : 1.06f, a) + contact * .018f;
        Frame = new(p, e, pm, em, pr, er, center, zoom, shake, contact, phase);
        return Frame;
    }
    public ClashArenaFrame Complete() { Sample(1); if (shared is not null) previousWinner = winner; mode = ""; return Frame; }
    public void Reset() { mode = winner = previousWinner = ""; shared = null; Frame = from = Home(); }
    private ClashArenaFrame SampleShared(float progress) {
        var timeline = shared!; float time = progress * (float)timeline.Duration;
        float contact = (float)timeline.Contact, knockback = (float)timeline.Knockback, reposition = (float)timeline.Reposition;
        float approach = Ease(time / Math.Max(.01f, contact));
        float p = Mix(from.PlayerX, contactPlayer, approach), e = Mix(from.EnemyX, contactEnemy, approach);
        float release = contact + .015f;
        if (time >= release) {
            float u = Math.Clamp((time - release) / Math.Max(.01f, (float)timeline.Duration - release), 0, 1);
            float move = 1 - MathF.Pow(1 - u, 3); // fast recoil, slower settling
            p = Mix(contactPlayer, toPlayer, move); e = Mix(contactEnemy, toEnemy, move);
        }
        MotionPose Pose(bool player) {
            if (time < contact) return ReadyPose;
            bool dominant = winner == (player ? "player" : "enemy");
            var cfg = player ? timeline.PlayerSettings : timeline.EnemySettings;
            var reaction = winner == "" ? ReadyPose : dominant ? new MotionPose(0, 0, .055f, 1, 1, 1, 0, 0) : new MotionPose(-16 * cfg.ReactionIntensity, strong ? -12 : 2,
                (strong ? -.30f : -.23f) * cfg.ReactionIntensity, 1, .94f, 2, 0, 0);
            if (time < reposition) return Blend(ReadyPose, reaction, Ease((time - release) / .035f));
            return Blend(reaction, ReadyPose, Ease((time - reposition) / Math.Max(.01f, (float)timeline.Duration - reposition)));
        }
        ClashReaction Reaction(bool player) {
            if (time < contact) return ClashReaction.ClashAttack;
            if (time >= reposition) return ClashReaction.Recovery;
            if (winner == "") return ClashReaction.SuccessfulBlock;
            if (winner == (player ? "player" : "enemy")) return ClashReaction.DominantStrike;
            if (time < knockback) return ClashReaction.BrokenBlock;
            return strong ? ClashReaction.StrongRecoil : ClashReaction.LightRecoil;
        }
        float flash = time < contact ? 0 : Math.Max(0, 1 - (time - contact) / .075f);
        float shake = 0;
        string phase = time < contact ? "SimultaneousCombatAndCoinSpin" : time < knockback ? "ContactAndJointReveal" : time < reposition ? "Knockback" : "ContinuousFollowThrough";
        float framing = Ease(time / Math.Max(.01f, contact));
        float pullback = Ease((time - release) / Math.Max(.01f, (float)timeline.Duration - release));
        float cameraCenter = Mix(from.CameraCenter, (p + e) / 2, Ease(progress * 2));
        Frame = new(p, e, Pose(true), Pose(false), Reaction(true), Reaction(false), cameraCenter,
            Mix(from.CameraZoom, 1.10f, framing) - .02f * pullback + flash * .01f, shake, flash, phase);
        return Frame;
    }
    private static float Ease(float t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
    private static float Mix(float x, float y, float a) => x + (y - x) * a;
    private static MotionPose Blend(MotionPose a, MotionPose b, float t) => new(Mix(a.X, b.X, t), Mix(a.Y, b.Y, t), Mix(a.Angle, b.Angle, t),
        Mix(a.ScaleX, b.ScaleX, t), Mix(a.ScaleY, b.ScaleY, t), t < .5f ? a.Pose : b.Pose, Mix(a.Trail, b.Trail, t), Mix(a.Camera, b.Camera, t));
}
