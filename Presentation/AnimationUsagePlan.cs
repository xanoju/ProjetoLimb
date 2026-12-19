using System.Text.Json.Nodes;
namespace Threadbound.Presentation;

// The public animation document has one interpretation in the editor and renderer.
public sealed class AnimationUsagePlan {
    public int First { get; }
    public int Last { get; }
    public int ImpactFrame { get; }
    public IReadOnlyList<int> ImpactFrames { get; }
    public double SourceSeconds { get; }
    public double Duration { get; }
    public double Pause { get; }
    public double Contact { get; }
    public double Length => Duration + Pause;
    public double OffsetX { get; }
    public double OffsetY { get; }
    public double Scale { get; }
    public bool ExactFrames {get;}
    private readonly double[] durations;
    private readonly double beforeImpact;
    public AnimationUsagePlan(JsonObject animation, JsonNode? timing = null) {
        timing ??= animation["usage_timing"];
        ExactFrames=CharacterAnimationProfile.Authored(animation);
        var frames = animation["frames"]!.AsArray();
        durations = frames.Select(f => Number(f, "duration_ms", 120) / 1000).ToArray();
        First = (int)Number(timing, "start_frame", 0);
        Last = (int)Number(timing, "end_frame", frames.Count - 1);
        int impact = (int)Number(timing, "impact_frame", Number(animation, "impact_frame", -1));
        if (First < 0 || Last < First || Last >= frames.Count || durations.Any(d => !double.IsFinite(d) || d <= 0))
            throw new InvalidDataException("Trecho ou duração de frame inválido.");
        if (impact != -1 && (impact < First || impact > Last))
            throw new InvalidDataException("O impacto deve estar dentro do trecho selecionado.");
        ImpactFrame = impact == -1 ? CharacterAnimationProfile.DefaultImpactFrame(animation, First, Last) : impact;
        var impacts = CharacterAnimationProfile.ImpactFrames(animation).Where(i => i >= First && i <= Last).ToList();
        if (impacts.Count == 0) impacts.Add(ImpactFrame);
        else if (!impacts.Contains(ImpactFrame) && impact >= 0) { impacts.Insert(0, ImpactFrame); impacts.Sort(); }
        ImpactFrames = impacts;
        SourceSeconds = durations.Skip(First).Take(Last - First + 1).Sum();
        double speed = Number(timing, "speed", 1);
        double duration = Number(timing, "duration_seconds", 0);
        if (speed <= 0 || duration < 0) throw new InvalidDataException("Velocidade/duração inválida.");
        Duration = Math.Max(ExactFrames?.01:.05, duration > 0 ? duration : SourceSeconds / speed);
        Pause = Number(timing, "pause_seconds", 0);
        OffsetX = Number(timing, "offset_x", 0);
        OffsetY = Number(timing, "offset_y", 0);
        Scale = Number(timing, "scale", 1);
        beforeImpact = durations.Skip(First).Take(ImpactFrame - First).Sum();
        double contact=ExactFrames?CharacterAnimationProfile.EventTime(animation,"impact")/1000:Number(timing,"impact_seconds",-1);
        Contact = Math.Clamp(contact>=0?contact:Duration * beforeImpact / SourceSeconds, .003, Duration - .003);
    }
    public int FrameAtFraction(double fraction) {
        double remaining = Math.Clamp(fraction, 0, 1) * SourceSeconds + .0005;
        for (int i = First; i < Last; i++) {
            remaining -= durations[i];
            if (remaining < 0) return i;
        }
        return Last;
    }
    public double FrameLocalFraction(double fraction, int frameIndex) {
        int clamped = Math.Clamp(frameIndex, First, Last);
        double before = durations.Skip(First).Take(clamped - First).Sum();
        double elapsed = Math.Clamp(fraction, 0, 1) * SourceSeconds - before;
        return Math.Clamp(elapsed / Math.Max(0.0001, durations[clamped]), 0, 1);
    }
    public double ContactProgress(double progress, double contactFraction) {
        double strike = beforeImpact / SourceSeconds;
        double pauseFraction = Pause / Length;
        if (progress <= contactFraction) return strike * progress / Math.Max(.001, contactFraction);
        return strike + (1 - strike) * Math.Clamp(
            (progress - contactFraction - pauseFraction) / Math.Max(.001, 1 - contactFraction - pauseFraction), 0, 1);
    }
    public double FrameSeconds(int index) {
        if(ExactFrames)return durations[index]*Duration/SourceSeconds+(index==ImpactFrame?Pause:0);
        double seconds=index<ImpactFrame
            ? Contact*durations[index]/Math.Max(.0001,beforeImpact)
            : (Duration-Contact)*durations[index]/Math.Max(.0001,SourceSeconds-beforeImpact);
        if(ImpactFrame==First&&index==First)seconds+=Contact;
        return seconds+(index==ImpactFrame?Pause:0);
    }
    public double FrameStartSeconds(int index) => Enumerable.Range(First,index-First).Sum(FrameSeconds);
    public int FrameAtTime(double seconds) => FrameAtFraction(ExactFrames?seconds/Length:ContactProgress(seconds/Length,Contact/Length));
    public double FrameFraction(int index) => durations.Skip(First).Take(index - First).Sum() / SourceSeconds;
    public static double Number(JsonNode? node, string key, double fallback) =>
        double.TryParse(node?[key]?.ToString(), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out double value) && double.IsFinite(value) ? value : fallback;
}
