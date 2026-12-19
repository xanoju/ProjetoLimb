using Godot;
using System.Text.Json;
using Threadbound.Core.Duel;
using Threadbound.Presentation;

public partial class GameApp {
    private async System.Threading.Tasks.Task SimultaneousClashSmokeTest() {
        bool video = OS.GetCmdlineUserArgs().Contains("--simultaneous-clash-video");
        string audit = OS.GetCmdlineUserArgs().Contains("--reference-choreography") ? "ReferenceChoreography" : "SimultaneousClash";
        string output = ProjectSettings.GlobalizePath("res://../PrivateReview/" + audit + "/" + (video ? "Video" : "GUI"));
        if (FastClashAuditRoot() is { } fastRoot) {
            string pass = OS.GetCmdlineUserArgs().First(x => x.StartsWith("--audit-pass=", StringComparison.Ordinal))["--audit-pass=".Length..];
            if (!System.Text.RegularExpressions.Regex.IsMatch(pass, @"^(Video|GUI)[0-9]+$")) throw new ArgumentException("Invalid audit pass");
            output = System.IO.Path.Combine(fastRoot, pass);
            if (System.IO.Directory.Exists(output) && System.IO.Directory.EnumerateFileSystemEntries(output).Any())
                throw new System.IO.IOException("Refusing to overwrite previous capture: " + output);
        }
        System.IO.Directory.CreateDirectory(output); resultsPath = output;
        var checks = new List<string>(); var captures = new HashSet<string>(); var evidence = new List<object>(); var speedEvidence = new List<object>();
        void Need(bool value, string message) { if (!value) throw new Exception(message); }
        void Write(string name, object value) => System.IO.File.WriteAllText(System.IO.Path.Combine(output,name),JsonSerializer.Serialize(value,DuelCatalog.Json));
        try {
            await Frames(10); await Click("DuelMode"); await Frames(5); var duel = duelView!;
            Need(!duel.Busy && duel.Session.Draws == 0 && duel.FixedFaces is null && duel.SpeedLevel == 3 && duel.PlaybackSpeed == 1f,"FAST CLASH manual start/speed changed"); checks.Add("manual_seeded_start_and_fast_clash_default");
            async System.Threading.Tasks.Task ChooseSpeed(int level) {
                await Click("DuelSpeed");
                await Click("DuelSpeed" + level);
                Need(duel.SpeedLevel == level, "Speed choice did not apply");
            }
            if (!video) {
                float[] factors = [.25f,.5f,1f,1.25f,1.5f];
                await Click("DuelSpeed"); await Screenshot("speed-menu");
                for (int level=1;level<=5;level++) {
                    if (level>1) await Click("DuelSpeed");
                    var button=FindButton("DuelSpeed"+level);
                    Need(GetViewportRect().Encloses(button.GetGlobalRect()),"Speed option outside viewport");
                    await Click("DuelSpeed"+level);
                    Need(duel.SpeedLevel==level && duel.PlaybackSpeed==factors[level-1],"Incorrect speed option");
                }
                checks.Add("all_five_levels_selectable_by_mouse");
                for (int level=1;level<=5;level++) {
                    await ChooseSpeed(level); duel.StartFaceFixture("SINCRONO"); duel.Confirm();
                    string journal=JsonSerializer.Serialize(duel.Session.Journal);
                    for(int i=0;i<600&&!duel.CoinSyncEvents.Any(e=>e.Kind=="WeaponContact");i++)await Frames(1);
                    var start=duel.CoinSyncEvents.First(e=>e.Kind=="SpinStarted"); var contact=duel.CoinSyncEvents.First(e=>e.Kind=="WeaponContact");
                    double measured=(contact.Frame-start.Frame)/60d, expected=.15/factors[level-1];
                    Need(Math.Abs(measured-expected)<.035,"Speed did not affect actual contact timing");
                    Need(duel.CoinSyncEvents.Where(e=>e.Kind=="FaceRevealed").All(e=>e.Frame==contact.Frame),"Speed split coin reveal");
                    duel.SkipAnimation();
                    Need(!duel.Busy && journal==JsonSerializer.Serialize(duel.Session.Journal) && duel.DisplaySnapshot==duel.Session.Snapshot(),"Speed changed the combat result");
                    speedEvidence.Add(new { level, multiplier=factors[level-1], measuredSeconds=measured, expectedSeconds=expected });
                }
                checks.Add("all_five_levels_change_real_clash_timing_without_changing_core");
                await Click("DirectorLab"); await Click("LabNormal"); await ChooseSpeed(3);
            }
            foreach (string fixture in video ? new[] { "SINCRONO", "SENTINELA" } : new[] { "SINCRONO", "RESPOSTA", "HTH", "SENTINELA" }) {
                await Click("DirectorLab"); await Click("Lab_" + fixture); await Frames(10);
                Need(duel.FixedFaces == fixture && !duel.Busy && duel.Session.Draws == 0,"Fixture auto-started or not selected");
                if (!video && fixture=="SINCRONO") await ChooseSpeed(1);
                await Screenshot(fixture + "-00-planning"); await Click("DuelConfirm");
                string immutable = JsonSerializer.Serialize(duel.Session.Journal); bool paused = false, accelerated = false, restored = false;
                for(int frame=0;duel.Busy&&frame<15000;frame++) {
                    if (duel.SharedExchange is { } block) {
                        string phase = !duel.SharedRevealed && duel.SharedTime > block.Preparation + .05 ? "rolling" : duel.SharedRevealed && duel.SharedTime < block.Knockback ? "contact" : duel.SharedTime > block.Reposition ? "recoil" : "";
                        string shot = fixture + "-exchange-" + block.Begin.Exchange + "-" + phase;
                        if(phase.Length>0&&captures.Add(shot)) await Screenshot(shot);
                        if(!video&&fixture=="SINCRONO"&&block.Begin.Exchange==1&&duel.SharedTime>.015&&!paused) {
                            await Click("DirectorPause"); await Frames(2); double time=duel.SharedTime; int delivered=duel.DisplayedEvents.Count; var before=duel.RenderedCombatFrames.Last();
                            await ChooseSpeed(5); Need(duel.AnimationPaused && duel.PlaybackSpeed==1.5f,"Cannot choose speed while paused");
                            await Frames(20); var after=duel.RenderedCombatFrames.Last();
                            Need(time==duel.SharedTime&&delivered==duel.DisplayedEvents.Count&&before.Player.Pose==after.Player.Pose&&before.Enemy.Pose==after.Enemy.Pose&&before.Coins.SequenceEqual(after.Coins),"Pause advanced shared coin/body clock");
                            await ChooseSpeed(1);
                            Need(time==duel.SharedTime && delivered==duel.DisplayedEvents.Count,"Speed selection advanced paused battle");
                            checks.Add("paused_mid_spin_speed_change_bodies_coins_and_events_frozen"); await Screenshot("paused-during-shared-spin"); await Click("DirectorPause"); paused=true;
                        }
                        if(!video&&fixture=="SINCRONO"&&block.Begin.Exchange==1&&paused&&!accelerated&&!duel.SharedRevealed) {
                            await ChooseSpeed(5);
                            var changed=duel.CoinSyncEvents.Last(e=>e.Kind=="SpeedChanged");
                            Need(changed.ObservedTime<block.Contact && !duel.AnimationPaused && duel.PlaybackSpeed==1.5f,"Speed not changed during a live spin");
                            accelerated=true; checks.Add("speed_changed_by_mouse_during_live_spin");
                        }
                        if(!video&&accelerated&&!restored&&block.Begin.Exchange>=2) {await ChooseSpeed(3);Need(duel.PlaybackSpeed==1f,"Default pace not restored");restored=true;}
                    }
                    if(duel.ActiveSection=="Attack"&&duel.AnimationTraceLog.LastOrDefault()?.Marker=="impact"&&captures.Add(fixture+"-"+duel.ActiveClip))await Screenshot(fixture+"-attack-"+duel.ActiveClip);
                    if(duel.ActiveSection=="Finisher"&&duel.AnimationTraceLog.LastOrDefault()?.Marker=="impact"&&captures.Add(fixture+"-finisher"))await Screenshot(fixture+"-finisher");
                    await Frames(1);
                }
                Need(!duel.Busy,"Playback did not end"); await Frames(4); await Screenshot(fixture+"-complete");
                var events=duel.Session.Journal.ToArray(); var trace=duel.AnimationTraceLog.ToArray(); var syncEvents=duel.CoinSyncEvents.ToArray(); var frames=duel.RenderedCombatFrames.ToArray();
                Write(fixture+"-evidence.json",new{fixture,events,trace,syncEvents,frames});
                Need(JsonSerializer.Serialize(events)==immutable,"Presentation mutated precomputed journal");
                var reference=new DuelSession(DuelCatalog.Load(ProjectSettings.GlobalizePath("res://Resources/Data/Duel/duel.json")),2048,new FixedFaceFixture(fixture)); reference.Resolve("quick_cut");
                Need(JsonSerializer.Serialize(reference.Journal)==immutable&&reference.Draws==duel.Session.Draws,"Fixture differs from independent Core execution");
                Need(duel.DisplaySnapshot==duel.Session.Snapshot(),"Final HUD differs from Core");
                var roundEvents=events.Where(e=>e.Kind!="RoundPrepared"||e.State.Round>1).ToArray();
                Need(trace.Where(t=>t.Kind=="SnapshotApplied").Select(t=>t.EventSequence).SequenceEqual(roundEvents.Select(e=>e.Sequence)),"Runtime delivery reordered/lost an event");
                foreach(var start in events.Where(e=>e.Kind=="ExchangeStarted")) {
                    string id=$"r{start.State.Round}:clash:{start.Exchange}"; var spins=syncEvents.Where(e=>e.Timeline==id&&e.Kind=="SpinStarted").ToArray(); var reveal=syncEvents.Where(e=>e.Timeline==id&&e.Kind=="FaceRevealed").ToArray();
                    var rolls=events.Where(e=>e.Kind=="CoinRolled"&&e.Roll!.Phase=="Clash"&&e.Exchange==start.Exchange).ToArray();
                    Need(spins.Length==rolls.Length&&spins.Select(e=>e.CoinId).SequenceEqual(rolls.Select(e=>e.CoinId)),"Not every surviving coin started");
                    Need(spins.All(e=>e.LogicalTime==0&&e.Heads is null)&&spins.Select(e=>e.Frame).Distinct().Count()==1&&spins.Select(e=>e.ObservedTime).Distinct().Count()==1,"Spin start does not share a logical origin");
                    var contact=syncEvents.Single(e=>e.Timeline==id&&e.Kind=="WeaponContact");
                    Need(reveal.Length==rolls.Length&&reveal.All(e=>e.Marker=="contact"&&e.Frame==contact.Frame&&e.LogicalTime==contact.LogicalTime&&e.ObservedTime==contact.ObservedTime),"Reveal split across contact markers/clocks");
                    Need(reveal.Select(e=>e.Heads).SequenceEqual(rolls.Select(e=>(bool?)e.Roll!.Heads)),"Rendered face differs from Core");
                    var rendered=frames.Where(f=>f.Timeline==id).ToArray(); var rolling=rendered.Where(f=>!f.Revealed&&f.Time>.005).ToArray();
                    Need(rolling.Length>4,"No observed rolling frames");
                    foreach(var frame in rolling) {
                        var coins=frame.Coins.Where(c=>spins.Any(s=>s.CoinId==c.Id)).ToArray();
                        Need(coins.Length==spins.Length&&coins.All(c=>c.Spinning&&c.ShownHeads is null&&Math.Abs(c.SpinTime-frame.Time)<1e-9),"Draw used separate clocks or leaked a face");
                        Need(coins.Select(c=>c.HorizontalScale).Distinct().Count()==1,"Draw transform phase differs between coins");
                        Need(frame.Time<frame.ContactTime+.04,"Coins still rolling after contact");
                    }
                    Need(rolling.Select(f=>f.Player.Pose).Distinct().Count()>3&&rolling.Select(f=>f.Enemy.Pose).Distinct().Count()>3,"Both bodies did not animate while coins rolled");
                    Need(rendered.Any(f=>f.Revealed&&f.Coins.Where(c=>reveal.Any(r=>r.CoinId==c.Id)).All(c=>!c.Spinning)),"No shared stopped frame");
                    Need(rendered.All(f=>f.PlayerHp==start.State.Player.Hp&&f.EnemyHp==start.State.Enemy.Hp),"HP changed during normal Clash");
                    var actions=trace.Where(t=>t.Kind=="ClashActionStarted"&&t.Exchange==start.Exchange).ToArray();
                    Need(actions.Length==2&&actions.Select(t=>t.Actor).Distinct().Count()==2,"Not one confrontation action per side");
                    foreach(var action in actions) {
                        var bodies=rolling.Select(f=>action.Actor=="player"?f.Player:f.Enemy).ToArray();
                        Need(bodies.All(b=>b.Clip==action.Clip&&b.CoinId==action.CoinId),"Sequential preparation clips returned");
                    }
                }
                foreach(var f in frames) {
                    Need(f.Player.Bounds.Right+7.9<=f.Enemy.Bounds.Left,"Rendered sprites overlap");
                    Need(f.Player.Bounds.Left>=139.9&&f.Enemy.Bounds.Right<=1300.1&&Math.Min(f.Player.Bounds.Top,f.Enemy.Bounds.Top)>=144.9&&Math.Max(f.Player.Bounds.Bottom,f.Enemy.Bounds.Bottom)<=565.1,"Rendered body escaped bounds");
                    Need(720+(f.Player.Bounds.Left-f.CameraCenter)*f.CameraZoom>=59.8&&720+(f.Enemy.Bounds.Right-f.CameraCenter)*f.CameraZoom<=1380.2,"Camera clips a combatant");
                }
                var starts=trace.Where(t=>t.Kind=="ExchangeMotionStarted").ToArray(); var ends=trace.Where(t=>t.Kind=="ExchangeMotionCompleted").ToArray();
                Need(starts.Length==ends.Length,"Unfinished shared movement"); for(int i=1;i<starts.Length;i++)Need(starts[i].PlayerX==ends[i-1].PlayerX&&starts[i].EnemyX==ends[i-1].EnemyX,"Positions reset between exchanges");
                string winner=events.Single(e=>e.Kind=="ClashWon").Actor;
                foreach(var frame in frames.Where(f=>f.Section is "Attack" or "Finisher"))Need((winner=="player"?frame.Enemy:frame.Player).RigClip=="","Loser played an offensive animation after Clash");
                foreach(var hit in events.Where(e=>e.Kind=="Hit")) {
                    var applied=trace.Single(t=>t.Kind=="SnapshotApplied"&&t.EventSequence==hit.Sequence);
                    Need(applied.Marker=="impact"&&trace.Any(t=>t.Kind=="Marker"&&t.Marker=="impact"&&t.Frame==applied.Frame&&t.CoinId==hit.CoinId),"HP was not synchronized with impact");
                    Need(applied.PlayerHp==hit.State.Player.Hp&&applied.EnemyHp==hit.State.Enemy.Hp,"Impact HUD values differ");
                }
                Need(trace.Count(t=>t.Kind=="FinisherStarted")==1&&trace.Count(t=>t.Kind=="FinisherCompleted")==1,"Finisher not exactly once");
                Need(trace.Where(t=>t.Kind is "FinisherStarted" or "ClipStarted"&&t.Section=="Attack").All(t=>t.Actor==winner),"Wrong post-Clash attacker");
                evidence.Add(new{fixture,exchanges=starts.Length,rolls=syncEvents.Count(e=>e.Kind=="SpinStarted"),renderedFrames=frames.Length,winner,draws=duel.Session.Draws,final=duel.Session.Snapshot()});
                checks.Add(fixture+":shared_clock_rendered_faces_segments_contact_bounds_camera_order_hp_combo_finisher");
                GD.Print("SIMULTANEOUS_FIXTURE_PASS "+fixture);
                await Frames(video?45:4);
            }
            if(!video) {
                duel.StartFaceFixture("SINCRONO"); duel.Confirm();
                for(int i=0;i<600&&!(duel.SharedExchange is not null&&duel.SharedTime>.035&&!duel.SharedRevealed);i++)await Frames(1);
                Need(duel.SharedExchange is not null&&!duel.SharedRevealed,"Skip did not start during rolling"); string journal=JsonSerializer.Serialize(duel.Session.Journal); await Click("DirectorSkip");
                Need(!duel.Busy&&duel.DisplaySnapshot==duel.Session.Snapshot()&&journal==JsonSerializer.Serialize(duel.Session.Journal),"Skip changed Core or failed final display");
                var sequences=duel.AnimationTraceLog.Where(t=>t.Kind is "SnapshotApplied" or "SnapshotSkipped").Select(t=>t.EventSequence).ToArray(); Need(sequences.Distinct().Count()==sequences.Length,"Skip duplicated event"); checks.Add("skip_mid_roll_flushes_snapshots_once");
                duel.StartFaceFixture("SINCRONO");duel.Confirm();
                for(int i=0;i<600&&duel.SharedExchange is null;i++)await Frames(1);
                duel.RestartDirectedBattle(2048);await Frames(20);Need(!duel.Busy&&duel.Session.Draws==0&&duel.CoinSyncEvents.Count==0&&duel.SharedExchange is null,"Restart retained old exchange");checks.Add("restart_cancels_pending_shared_timeline");
                await Click("DirectorLab"); await Click("LabNormal");Need(duel.FixedFaces is null&&!duel.Busy,"Normal RNG mode not restored");
                duel.RestartDirectedBattle(73);duel.Select(0);duel.Confirm();
                var normal=new DuelSession(DuelCatalog.Load(ProjectSettings.GlobalizePath("res://Resources/Data/Duel/duel.json")),73);normal.Resolve("quick_cut");duel.SkipAnimation();
                Need(JsonSerializer.Serialize(normal.Journal)==JsonSerializer.Serialize(duel.Session.Journal),"Normal seeded mode changed");checks.Add("normal_seeded_mode_independent_core_parity");
            }
            Write("results.json",new{passed=true,utc=DateTime.UtcNow,engine=Engine.GetVersionInfo()["string"].AsString(),video,checks,evidence,speedEvidence});
            GD.Print("SIMULTANEOUS_GUI_PASS");GetTree().Quit();
        } catch(Exception ex) {
            if(IsInstanceValid(duelView)) Write("failure-evidence.json",new{trace=duelView!.AnimationTraceLog,syncEvents=duelView.CoinSyncEvents,frames=duelView.RenderedCombatFrames,events=duelView.Session.Journal});
            await Screenshot("failure");Write("results.json",new{passed=false,utc=DateTime.UtcNow,error=ex.ToString(),checks,evidence});GD.PushError(ex.ToString());GetTree().Quit(9);
        }
    }
}
