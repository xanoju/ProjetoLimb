using Godot;
using System.Text.Json;
using Threadbound.Core.Duel;
using Threadbound.Presentation;

public partial class GameApp {
    private async System.Threading.Tasks.Task CoinDirectorSmokeTest() {
        string output = ProjectSettings.GlobalizePath("res://../PrivateReview/CoinDirector");
        bool video = OS.GetCmdlineUserArgs().Contains("--coin-director-video");
        System.IO.Directory.CreateDirectory(output); resultsPath = output;
        var checks = new List<string>(); var captures = new HashSet<string>();
        var allTraces = new Dictionary<string, IReadOnlyList<DuelView.AnimationTrace>>();
        try {
            await Frames(10); await Click("DuelMode"); await Frames(5); var duel = duelView!;
            if (duel.Session.Draws != 0 || duel.Busy || duel.FixedFaces is not null) throw new Exception("Normal start is not manual/seeded");
            if (duel.PlaybackSpeed != .4f) throw new Exception("Normal speed must be half the previous 0.8 rate");
            checks.Add("normal_start_no_fixture_no_auto_battle");
            checks.Add("normal_playback_at_half_previous_speed");
            foreach (string faces in video ? new[] { "VIRADA" } : new[] { "HHH", "TTT", "HTH", "THT", "VIRADA" }) {
                await Click("DirectorLab"); await Click(faces == "VIRADA" ? "Lab_REVERSAL" : "Lab_" + faces); await Frames(10);
                if (duel.FixedFaces != faces || duel.Session.Draws != 0) throw new Exception("Fixture selection auto-executed combat");
                if (faces == "HTH") await Screenshot("01-HTH-planning");
                await Click("DuelConfirm"); string digest = JsonSerializer.Serialize(duel.Session.Journal);
                bool paused = false;
                for (int frame = 0; duel.Busy && frame < 6000; frame++) {
                    var latest = duel.AnimationTraceLog.LastOrDefault();
                    if (faces == "VIRADA" && duel.ActiveSection == "SimultaneousClash" && latest?.Marker is "contact" or "knockback") {
                        string shot = "clash-" + latest.Exchange + "-" + latest.Marker;
                        if (captures.Add(shot)) await Screenshot(shot);
                    }
                    if (duel.ActiveSection == "Attack" && duel.ActiveClip.StartsWith("attack1_") && duel.AnimationTraceLog.LastOrDefault()?.Marker == "impact" && captures.Add(duel.ActiveClip)) await Screenshot("clip-" + duel.ActiveClip);
                    if (duel.ActiveSection == "Finisher" && duel.AnimationTraceLog.LastOrDefault()?.Marker == "impact" && captures.Add("attack1_finisher")) await Screenshot("clip-attack1_finisher");
                    if (!video && !paused && faces == "HTH" && duel.ActiveSection == "Attack" && duel.AnimationPosition > .5) {
                        await Click("DirectorPause"); double position = duel.AnimationPosition; int delivered = duel.DisplayedEvents.Count; var arenaBefore = duel.ArenaFrame;
                        await Frames(15);
                        if (Math.Abs(duel.AnimationPosition - position) > .0001 || delivered != duel.DisplayedEvents.Count || arenaBefore != duel.ArenaFrame) throw new Exception("Pause advanced timeline, arena or HUD");
                        await Click("DirectorPause"); paused = true; checks.Add("real_animation_pause_resume");
                    }
                    await Frames(1);
                }
                if (duel.Busy) throw new Exception("AnimationFinished did not complete playback: " + duel.ActiveClip);
                if (JsonSerializer.Serialize(duel.Session.Journal) != digest) throw new Exception("Animation mutated journal");
                var trace = duel.AnimationTraceLog.ToArray(); allTraces[faces] = trace;
                string[] expected = (faces == "VIRADA" ? "HT" : faces).Select((f, i) => f == 'H' ? "attack1_head_" + (i + 1) : "attack1_tail_" + (i == 1 ? "b" : "a")).ToArray();
                if (!trace.Where(t => t.Kind == "ClipStarted" && t.Section == "Attack").Select(t => t.Clip).SequenceEqual(expected)) throw new Exception("Wrong rendered combo: " + faces);
                if (trace.Count(t => t.Kind == "FinisherStarted") != 1 || trace.Count(t => t.Kind == "FinisherCompleted") != 1) throw new Exception("Finisher not exactly once");
                if (duel.DisplaySnapshot != duel.Session.Snapshot()) throw new Exception("Final HUD differs from Core");
                foreach (var hit in duel.Session.Journal.Where(e => e.Kind == "Hit")) {
                    var applied = trace.Single(t => t.Kind == "SnapshotApplied" && t.EventSequence == hit.Sequence);
                    if (applied.Marker != "impact" || !trace.Any(t => t.Kind == "Marker" && t.Marker == "impact" && t.Frame == applied.Frame && t.CoinId == applied.CoinId)) throw new Exception("HP not applied on actual impact marker frame");
                    if ((hit.Actor == "player" ? applied.EnemyReaction : applied.PlayerReaction) != "AttackImpact") throw new Exception("Real hit missing injury reaction");
                    var before = trace.Last(t => t.Kind == "SnapshotApplied" && t.Frame <= applied.Frame && t.EventSequence < hit.Sequence);
                    if (before.EnemyHp == applied.EnemyHp && hit.Damage!.HpLost > 0) throw new Exception("HP changed early or never changed at impact");
                }
                if (trace.Count(t => t.Kind == "CoinSegmentBound") != (faces == "VIRADA" ? 18 : 15)) throw new Exception("Clash did not animate all Core tosses");
                var starts = trace.Where(t => t.Kind == "ExchangeMotionStarted").ToArray();
                var ends = trace.Where(t => t.Kind == "ExchangeMotionCompleted").ToArray();
                var resolved = duel.Session.Journal.Where(e => e.Kind == "ExchangeResolved").ToArray();
                if (starts.Length != resolved.Length || ends.Length != starts.Length) throw new Exception("Missing exchange choreography");
                for (int i = 0; i < starts.Length; i++) {
                    if (i > 0 && (starts[i].PlayerX != ends[i - 1].PlayerX || starts[i].EnemyX != ends[i - 1].EnemyX)) throw new Exception("Teleported home between exchanges");
                    float displacement = ends[i].PlayerX - starts[i].PlayerX;
                    if (resolved[i].Actor == "player" && displacement <= 0 || resolved[i].Actor == "enemy" && displacement >= 0) throw new Exception("Wrong dominant movement direction");
                    foreach (var t in trace.Where(t => t.Section == "SimultaneousClash" && t.Exchange == resolved[i].Exchange)) {
                        if (t.PlayerHp != resolved[i].State.Player.Hp || t.EnemyHp != resolved[i].State.Enemy.Hp || t.PlayerReaction == "AttackImpact" || t.EnemyReaction == "AttackImpact") throw new Exception("Clash presented damage or injury");
                    }
                }
                if (trace.Any(t => t.PlayerX < ClashChoreographyController.ArenaLeft || t.EnemyX > ClashChoreographyController.ArenaRight || t.EnemyX <= t.PlayerX)) throw new Exception("Arena bounds/crossing error");
                if (duel.ArenaFrame.PlayerX != 365 || duel.ArenaFrame.EnemyX != 1075 || duel.ArenaFrame.CameraZoom != 1) throw new Exception("Recovery failed to restore arena");
                if (faces == "VIRADA" && !resolved.Select(e => e.Actor).SequenceEqual(new[] { "player", "player", "enemy", "player" })) throw new Exception("Reversal fixture did not reverse initiative");
                checks.Add("continuous_exchange_positions_no_hp_damage_" + faces);
                checks.Add("combo_" + faces + "_impact_frame_finisher_and_core_invariant");
                await Frames(video ? 18 : 3);
            }
            if (!video) {
                await Click("DirectorLab"); await Click("Lab_HTH"); await Click("DuelConfirm");
                for (int i = 0; i < 3000 && duel.ActiveSection != "Attack"; i++) await Frames(1);
                string beforeSkip = JsonSerializer.Serialize(duel.Session.Journal); await Click("DirectorSkip");
                if (duel.Busy || duel.DisplaySnapshot != duel.Session.Snapshot() || JsonSerializer.Serialize(duel.Session.Journal) != beforeSkip) throw new Exception("Skip changed math or failed to restore HUD");
                checks.Add("real_skip_mid_combo");
                await Click("DirectorLab"); await Click("Lab_HHH"); await Click("DuelConfirm"); await Frames(12);
                duel.RestartDirectedBattle(2048); await Frames(30);
                if (duel.Busy || duel.Session.Draws != 0 || duel.Session.Round != 1 || duel.AnimationTraceLog.Count != 0) throw new Exception("Stale marker after restart");
                checks.Add("real_restart_cancels_pending_callbacks");
                await Click("DirectorLab"); await Click("LabNormal");
                if (duel.FixedFaces is not null || duel.Session.Draws != 0) throw new Exception("Fixture leaked to normal game");
                var reference = new DuelSession(DuelCatalog.Load(ProjectSettings.GlobalizePath("res://Resources/Data/Duel/duel.json")), duel.Session.Seed);
                reference.Resolve("heavy_blow"); await Click("DuelCard2"); await Click("DuelSpeed"); await Click("DuelMotion"); await Click("DuelConfirm");
                for (int i = 0; duel.Busy && i < 4000; i++) await Frames(1);
                if (duel.Busy || JsonSerializer.Serialize(duel.Session.Journal) != JsonSerializer.Serialize(reference.Journal)) throw new Exception("Normal seed/fast/reduced motion result changed");
                checks.Add("normal_rng_fast_reduced_motion_match_reference");
                // Real end-to-end fixture with one HP: Core stops after the first strike; director only finishes visually.
                duel.RunDirectorDeathFixture();
                for (int i = 0; duel.Busy && i < 4000; i++) await Frames(1);
                if (duel.Busy || duel.Session.Journal.Count(e => e.Kind == "Hit") != 1 || duel.AnimationTraceLog.Count(t => t.Kind == "FinisherCompleted") != 1) throw new Exception("Death during combo mishandled");
                checks.Add("real_target_death_stops_strikes_visual_finisher_only");
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(output, video ? "video-trace.json" : "gui-results.json"), JsonSerializer.Serialize(new { passed = true, utc = DateTime.UtcNow, checks, captures, traces = allTraces, video }, AnimationDefinitions.Json));
            GD.Print(video ? "COIN_DIRECTOR_VIDEO_PASS" : "COIN_DIRECTOR_GUI_PASS"); GetTree().Quit();
        } catch (Exception ex) {
            await Screenshot("failure"); System.IO.File.WriteAllText(System.IO.Path.Combine(output, "failure.json"), JsonSerializer.Serialize(new { passed = false, error = ex.ToString(), checks, trace = duelView?.AnimationTraceLog }, AnimationDefinitions.Json)); GD.PushError(ex.ToString()); GetTree().Quit(8);
        }
    }
}
