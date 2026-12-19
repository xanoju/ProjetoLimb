using Godot;
using Threadbound.Presentation;

// AnimationPlayer owns time and completion; these properties also drive the existing illustrated renderer.
public partial class CoinMotionRig : Node {
    [Export] public float MotionX { get; set; }
    [Export] public float MotionY { get; set; }
    [Export] public float MotionAngle { get; set; }
    [Export] public float MotionScaleX { get; set; } = 1;
    [Export] public float MotionScaleY { get; set; } = 1;
    [Export] public int PoseCode { get; set; }
    [Export] public float Trail { get; set; }
    [Export] public float CameraPush { get; set; }
    public event Action<CoinMotionRig, string>? Marker;
    public event Action<CoinMotionRig>? Finished;
    public AnimationPlayer Player { get; private set; } = null!;
    public AnimationStep? Step { get; private set; }
    public AnimationClipDefinition? Definition { get; private set; }
    public MotionPose Pose => transition.Evaluate(new(MotionX, MotionY, MotionAngle, MotionScaleX, MotionScaleY, PoseCode, Trail, CameraPush),
        ended ? end - start : Math.Max(0, Player.CurrentAnimationPosition - start), Step?.BlendSeconds ?? 0, Step?.OffsetX ?? 0, Step?.OffsetY ?? 0);
    public double PlaybackPosition => Player.IsPlaying() ? Player.CurrentAnimationPosition : end;
    public double NormalizedPosition => end <= start ? 1 : Math.Clamp((PlaybackPosition - start) / (end - start), 0, 1);
    private readonly ComboTransitionController transition = new();
    private AnimationDefinitions definitions = null!;
    private double start, end;
    private bool ended = true;
    private bool suppress;
    private readonly AnimationLibrary sharedLibrary = new();
    public void Initialize(AnimationDefinitions data, AnimationLibrary library) {
        definitions = data;
        Player = new AnimationPlayer { Name = "Player", RootNode = new NodePath(".."), CallbackModeProcess=AnimationMixer.AnimationCallbackModeProcess.Manual, CallbackModeMethod = AnimationMixer.AnimationCallbackModeMethod.Immediate };
        AddChild(Player); Player.AddAnimationLibrary("coins", library);
        var beats = new AnimationLibrary();
        foreach (double duration in definitions.Beats.Values.Concat(definitions.Skills.Select(s => s.Clash!.PreparationSeconds + s.Clash.RecoverySeconds)).Distinct()) {
            var anim = new Animation { Length = (float)duration };
            int track = anim.AddTrack(Animation.TrackType.Method); anim.TrackSetPath(track, new NodePath("."));
            anim.TrackInsertKey(track, .005, MethodKey("Beat:apply"));
            beats.AddAnimation(BeatName(duration), anim);
        }
        Player.AddAnimationLibrary("beats", beats);
        var choreography = new AnimationLibrary();
        void Timeline(string id, string section, double duration, params (string Name, double At)[] markers) {
            var anim = new Animation { Length = (float)duration };
            int track = anim.AddTrack(Animation.TrackType.Method); anim.TrackSetPath(track, new NodePath("."));
            foreach (var (name, at) in markers) {
                anim.AddMarker(name, duration * at); anim.TrackInsertKey(track, duration * at, MethodKey(section + ":" + name));
            }
            choreography.AddAnimation(id, anim);
        }
        Timeline("exchange", "Exchange", data.Beats["ExchangeChoreography"], ("prepare", .04), ("contact", .32), ("result", .40), ("knockback", .52), ("reposition", .82));
        Timeline("recovery", "Recovery", data.Beats["Recovery"], ("recovery", .04), ("ready", .97));
        Player.AddAnimationLibrary("choreography", choreography);
        Player.AddAnimationLibrary("shared", sharedLibrary);
        Player.AnimationFinished += _ => { if (suppress) return; ended = true; Finished?.Invoke(this); };
    }
    private static string BeatName(double duration) => "d" + (int)Math.Round(duration * 1000);
    public void ConfigureRecovery(double seconds){
        var library=Player.GetAnimationLibrary("choreography");library.RemoveAnimation("recovery");
        var animation=new Animation{Length=(float)seconds};int track=animation.AddTrack(Animation.TrackType.Method);animation.TrackSetPath(track,new NodePath("."));
        foreach(var (name,fraction) in new[]{("recovery",.04),("ready",.97)})animation.TrackInsertKey(track,seconds*fraction,MethodKey("Recovery:"+name));
        library.AddAnimation("recovery",animation);
    }
    private static Godot.Collections.Dictionary MethodKey(string name) => new() { ["method"] = nameof(AnimationMarker), ["args"] = new Godot.Collections.Array { name } };
    private static void InsertMarkerMethod(Animation animation,int track,double time,string marker){
        // Godot replaces a key inserted at the same timestamp on one method
        // track. Keep logical and visual markers together, in insertion order.
        for(int i=0;i<animation.TrackGetKeyCount(track);i++)if(Math.Abs(animation.TrackGetKeyTime(track,i)-time)<1e-8){
            var existing=animation.TrackGetKeyValue(track,i).AsGodotDictionary()["args"].AsGodotArray()[0].AsString();
            marker=existing+"|"+marker;break;
        }
        animation.TrackInsertKey(track,time,MethodKey(marker));
    }
    public static AnimationLibrary BuildLibrary(AnimationDefinitions data) {
        var library = new AnimationLibrary();
        foreach (var clip in data.Clips) {
            var anim = new Animation { ResourceName = clip.Id, Length = (float)clip.Sections.Values.Max(s => s.End) + .00001f };
            string[] names = ["MotionX", "MotionY", "MotionAngle", "MotionScaleX", "MotionScaleY", "PoseCode", "Trail", "CameraPush"];
            foreach (string name in names) {
                int track = anim.AddTrack(Animation.TrackType.Value); anim.TrackSetPath(track, new NodePath(".:" + name));
                anim.ValueTrackSetUpdateMode(track, name == "PoseCode" ? Animation.UpdateMode.Discrete : Animation.UpdateMode.Continuous);
                foreach (var k in clip.Keys) {
                    float value = name switch { "MotionX" => k.X, "MotionY" => k.Y, "MotionAngle" => k.Angle, "MotionScaleX" => k.ScaleX, "MotionScaleY" => k.ScaleY, "PoseCode" => k.Pose, "Trail" => k.Trail, _ => k.Camera };
                    anim.TrackInsertKey(track, k.Time, name == "PoseCode" ? Variant.From((int)value) : Variant.From(value));
                }
            }
            int methods = anim.AddTrack(Animation.TrackType.Method); anim.TrackSetPath(methods, new NodePath("."));
            foreach (var (name, section) in clip.Sections) {
                anim.AddMarker(name + "_start", section.Start); anim.AddMarker(name + "_end", section.End);
                foreach (var (marker, time) in section.Markers) {
                    anim.AddMarker(name + "_" + marker, time); InsertMarkerMethod(anim,methods,time,name + ":" + marker);
                }
            }
            library.AddAnimation(clip.Id, anim);
        }
        return library;
    }
    public void PlayStep(AnimationStep step) {
        var oldPose = Pose;
        transition.Begin(oldPose); suppress = true; Player.Stop(true); suppress = false; Step = step; ended = false;
        if (step.Clash is { } exchange) {
            Definition = null; start = 0; end = exchange.Duration;
            if (sharedLibrary.HasAnimation("exchange")) sharedLibrary.RemoveAnimation("exchange");
            var anim = new Animation { Length = (float)end };
            int track = anim.AddTrack(Animation.TrackType.Method); anim.TrackSetPath(track, new NodePath("."));
            foreach (var (name, time) in new[] { ("begin", .001), ("movement", exchange.Preparation), ("contact", exchange.Contact), ("knockback", exchange.Knockback), ("reposition", exchange.Reposition) }) {
                anim.AddMarker(name, time); InsertMarkerMethod(anim,track,time,"SimultaneousClash:" + name);
            }
            foreach(string actor in new[]{"player","enemy"}){
                var coin=exchange.Action(actor).Coin;var recipe=definitions.Clip(coin.Clip).Choreography;if(recipe is null)continue;
                double entry=Math.Max(0,exchange.Contact-recipe.Contact);
                foreach(var marker in recipe.Markers.Where(m=>m.Applicable)){
                    string name="v6_"+actor+"_"+marker.Id;double time=Math.Clamp(entry+marker.Time,.001,end-.001);
                    anim.AddMarker(name,time);InsertMarkerMethod(anim,track,time,"SimultaneousClash:"+name);
                }
            }
            sharedLibrary.AddAnimation("exchange", anim); Player.Play("shared/exchange"); Player.Advance(0);
        } else if (step.Clip is "@exchange" or "@recovery") {
            Definition = null; start = 0; end = step.BeatDuration;
            Player.Play("choreography/" + (step.Clip == "@exchange" ? "exchange" : "recovery"));
        } else if (step.Clip == "@passive") {
            Definition = null; start = 0; end = Math.Max(0.15, step.BeatDuration);
            if (sharedLibrary.HasAnimation("passive")) sharedLibrary.RemoveAnimation("passive");
            var anim = new Animation { Length = (float)end };
            int track = anim.AddTrack(Animation.TrackType.Method); anim.TrackSetPath(track, new NodePath("."));
            double applyAt = Math.Min(0.005, end * 0.1);
            anim.AddMarker("apply", applyAt); InsertMarkerMethod(anim, track, applyAt, "Passive:apply");
            if (step.PassiveImpactSeconds >= 0) {
                double impactAt = step.PassiveImpactSeconds > applyAt && step.PassiveImpactSeconds < end - 0.005 ? step.PassiveImpactSeconds : end * 0.45;
                anim.AddMarker("impact", impactAt); InsertMarkerMethod(anim, track, impactAt, "Passive:impact");
            }
            sharedLibrary.AddAnimation("passive", anim); Player.Play("shared/passive"); Player.Advance(0);
        } else if (step.Clip == "@beat") {
            Definition = null; start = 0; end = step.BeatDuration; Player.Play("beats/" + BeatName(end));
        } else {
            Definition = definitions.Clip(step.Clip); var section = Definition.Sections[step.Section]; start = section.Start; end = section.End;
            string name = "coins/" + step.Clip;
            if (!Player.HasAnimation(name)) throw new InvalidOperationException($"Skill {step.Skill}, moeda {step.Coin?.OriginalIndex}: AnimationPlayer não contém {step.Clip}.");
            Player.PlaySectionWithMarkers(name, step.Section + "_start", step.Section + "_end", 0);
            Player.Advance(0);
        }
    }
    public void AnimationMarker(string marker) {
        if(marker.Contains('|')){foreach(var name in marker.Split('|'))AnimationMarker(name);return;}
        if (suppress || Step is null || ended || !marker.StartsWith(Step.Section + ":", StringComparison.Ordinal)) return;
        Marker?.Invoke(this, marker[(marker.IndexOf(':') + 1)..]);
    }
    public void ResetPose() {
        suppress = true; Player.Stop(); suppress = false; Step = null; Definition = null; ended = true;
        MotionX = MotionY = MotionAngle = Trail = CameraPush = 0; MotionScaleX = MotionScaleY = 1; PoseCode = 0; transition.Begin(MotionPose.Rest);
    }
    public void HoldPose(MotionPose pose) {
        suppress = true; Player.Stop(true); suppress = false; Step = null; Definition = null; ended = true; start = 0; end = 1;
        MotionX = pose.X; MotionY = pose.Y; MotionAngle = pose.Angle; MotionScaleX = pose.ScaleX; MotionScaleY = pose.ScaleY;
        PoseCode = pose.Pose; Trail = pose.Trail; CameraPush = pose.Camera; transition.Begin(pose);
    }
}
