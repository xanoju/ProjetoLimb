using Godot;
using System.Text.Json;
using Threadbound.Core.Duel;

public partial class DuelView {
    private sealed record V2VisualEvidence(ulong Frame,int Round,int Card,string Coin,string Variant,bool Heads,string Key,int SpriteFrame,string Sprite,int PlayerHp,int EnemyHp);
    private readonly List<V2VisualEvidence> v2Visuals=[];
    private void RecordV2Visual(string key,int index){
        if(!OS.GetCmdlineUserArgs().Contains("--combat-v2-audit"))return;string actor=key.StartsWith("enemy")?"enemy":"player";var coin=SharedExchange?.Action(actor).Coin??(activeStep?.Actor==actor?activeStep.Coin:null);if(coin is null||coin.CoinId.Length==0)return;
        var item=new V2VisualEvidence(Engine.GetProcessFrames(),displayed.Round,displayed.V2?.CurrentClash??0,coin.CoinId,SharedExchange is not null?coin.Variant:coin.Heads?"heads":"tails",coin.Heads,key,index,editorVisuals![key]["frames"]![index]!["sprite"]!.GetValue<string>(),displayed.Player.Hp,displayed.Enemy.Hp);if(v2Visuals.LastOrDefault() is{} last&&last.Frame==item.Frame&&last.Key==item.Key&&last.SpriteFrame==index)return;v2Visuals.Add(item);
    }
    private sealed class V2ProofRandom(int shuffleDraws):IDuelRandom {
        private readonly DuelRandom next=new(771);private int draw;public double Next(){int n=draw++;if(n<shuffleDraws)return next.Next();if(n-shuffleDraws<5)return "HHHTT"[n-shuffleDraws]=='H'?.1:.9;return next.Next();}
    }
    private async Task AuditCombatV2(){
        string root=File.ReadAllText(ProjectSettings.GlobalizePath("res://../PrivateReview/current-v2-run.txt")).Trim();string folder=Path.Combine(root,"runtime-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff"));Directory.CreateDirectory(folder);var checks=new List<string>();
        void Need(bool ok,string text){if(!ok)throw new Exception(text);checks.Add(text);}
        async Task Frames(int n=1){for(int i=0;i<n;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);}
        async Task Shot(string name){await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);GetViewport().GetTexture().GetImage().SavePng(Path.Combine(folder,name+".png"));}
        async Task Click(Button b){var p=b.GetGlobalRect().GetCenter();GetViewport().PushInput(new InputEventMouseMotion{Position=p},true);GetViewport().PushInput(new InputEventMouseButton{Position=p,ButtonIndex=MouseButton.Left,Pressed=true},true);await Frames();GetViewport().PushInput(new InputEventMouseButton{Position=p,ButtonIndex=MouseButton.Left,Pressed=false},true);await Frames(2);}
        try{
            Need(Session.IsV2&&editorCharacter is not null&&enemyCharacter is not null,"Both actual saved catalog characters loaded in V2");
            int shuffle=Math.Max(0,catalog.Player.Deck.Count-1)+Math.Max(0,catalog.Enemy.Deck.Count-1);ResetDirector();Session=new DuelSession(catalog,771,new V2ProofRandom(shuffle));var reference=new DuelSession(catalog,771,new V2ProofRandom(shuffle));displayed=Session.Snapshot();shownIntent=Session.Intent;UpdateControls();
            foreach(var size in new[]{new Vector2I(1366,768),new Vector2I(1920,1080)}){GetWindow().Size=size;await Frames(12);var screen=new Rect2(Vector2.Zero,Size);Need(cardButtons.Where(b=>b.Visible).All(b=>screen.Encloses(b.GetGlobalRect())),size+": real cards inside viewport");Need(v2PassivePanel!.GetGlobalRect().Position.X>=arenaRect.End.X-1,"Passive column outside actual arena");await Shot("layout-"+size.X+"x"+size.Y);}
            GetWindow().Size=new(1366,768);await Frames(12);bool destroyedShot=false,sixthShot=false,tieShot=false;int rounds=0;
            while(Session.Phase=="Planning"){
                var hand=V2Hand();var indexes=Session.Player.CanAct(Session.Round)?Enumerable.Range(0,hand.Length).OrderByDescending(i=>catalog.Skill(hand[i].SkillId).Retain).Take(Session.ActionLimit).ToArray():[];
                foreach(int index in indexes)await Click(cardButtons[index]);Need(Session.PlayerV2.Selected.SequenceEqual(indexes.Select(i=>hand[i].Id)),"Actual card clicks select ordered round "+Session.Round);
                reference.SelectCards("player",Session.PlayerV2.Selected);var events=reference.ResolveSelected();if(rounds==0){await Shot("selected-first-clash");var result=events.Single(e=>e.Kind=="ClashWon");Need(result.PlayerPower==18&&result.EnemyPower==24,"Mandatory actual game example 18 vs 24");Need(events.Where(e=>e.Kind=="Hit").Select(e=>e.Damage!.Calculated).SequenceEqual(new[]{14,10}),"Actual Core generates two impacts 14 and 10");}
                await Click(confirm);Need(Busy,"Confirm starts real V2 playback");var impactShots=new HashSet<int>();
                for(int frame=0;Busy||cinema.Phase!="Normal";frame++){
                    if(frame>24000)throw new Exception("Real playback did not complete");await Frames();
                    if(!destroyedShot&&SharedExchange?.Destroyed is not null&&SharedRevealed){await Shot("destroyed-coin-and-reaction");destroyedShot=true;}
                    if(!tieShot&&SharedExchange is{} tie&&SharedRevealed&&tie.Result.Actor==""&&tie.Rolls.Length==2){Need(tie.Coins.All(c=>c.Variant=="victory"),"Actual tied comparison selects both attack slots");await Shot("tie-both-attacking");tieShot=true;}
                    if(!sixthShot&&V2Hand().Length==6){await Frames(2);if(V2Hand().Length==6){Need(cardButtons.Count(b=>b.Visible)==6,"Six distinct card Controls actually visible");await Shot("sixth-passive-card");sixthShot=true;}}
                    if(rounds==0&&shownDamage is not null&&stage=="Attack"&&impactShots.Add(displayed.Player.Hp))await Shot("impact-hp-"+displayed.Player.Hp);
                }
                Need(JsonSerializer.Serialize(Session.Journal,DuelCatalog.Json)==JsonSerializer.Serialize(reference.Journal,DuelCatalog.Json),"Full Core replay identical after round "+Session.Round);rounds++;
            }
            await Shot("complete-duel");Need(destroyedShot&&v2Visuals.Any(v=>v.Variant=="defeat"&&v.Key.EndsWith("/destroyed")),"Actual defeat/defense variant rendered, not just JSON read");
            Need(v2Visuals.Any(v=>v.Variant=="victory"&&v.Key.EndsWith("/victory")),"Actual victory/attack variants rendered in Clashes");
            var first=Session.Journal.Where(e=>e.State.Round==1).ToArray();var attacks=first.Where(e=>e.Kind=="CoinAction").ToArray();Need(attacks.Length==2&&attacks.All(e=>v2Visuals.Any(v=>v.Coin==e.CoinId&&v.Key.EndsWith(e.Roll!.Heads?"/heads":"/tails"))),"Both winner actions rendered corresponding coin and face");
            Need(first.Where(e=>e.Kind=="Hit").All(e=>animationTrace.Any(t=>t.EventSequence==e.Sequence&&t.Marker=="impact")),"Real 14/10 damage applied only at impact markers");
            foreach(var contact in coinSyncEvents.Where(e=>e.Kind=="WeaponContact"))Need(coinSyncEvents.Where(e=>e.Timeline==contact.Timeline&&e.Kind=="FaceRevealed").All(e=>e.Frame==contact.Frame),"Coin reveal/contact same actual frame "+contact.Timeline);
            Need(Session.Journal.Any(e=>e.State.V2?.Player.Cards.Count(c=>c.State is CardZone.HAND or CardZone.SELECTED or CardZone.RESOLVING)==6),"Passive sixth slot appears in real event snapshots");Need(sixthShot,"Six-card HUD actually captured");Need(tieShot,"Tie with both attacking actually captured");
            Need(Session.Journal.Any(e=>e.Kind=="SkillsPrepared"&&e.CardIndex==4),"Four-card round rendered");Need(Session.PassiveLog.Any(e=>e.PassiveId=="light"&&e.Event.Kind=="COIN_HEADS"),"Data-driven fire-head passive actually progressed");
            for(int i=0;i<animationTrace.Count;i++){var t=animationTrace[i];if(t.Kind=="SnapshotApplied"&&Session.Journal.Single(e=>e.Sequence==t.EventSequence).Kind=="Defeated")Need(!animationTrace.Skip(i+1).Any(x=>x.Epoch==t.Epoch&&x.Kind is "ClipStarted" or "FinisherStarted"),"No attacks continue after death");}
            File.WriteAllText(Path.Combine(folder,"results.json"),JsonSerializer.Serialize(new{passed=true,checks,rounds,phase=Session.Phase,rules=catalog.Policy,rngFixture=new{seed=771,initialShuffleDraws=shuffle,firstCoinFaces="HHHTT",continuation="DuelRandom(771)"},characters=new[]{PlayerCharacterId,EnemyCharacterId},journal=Session.Journal,passives=Session.PassiveLog,trace=animationTrace,sync=coinSyncEvents,visuals=v2Visuals},DuelCatalog.Json));GD.Print("COMBAT_V2_RUNTIME_PASS "+folder);GetTree().Quit();
        }catch(Exception ex){File.WriteAllText(Path.Combine(folder,"failure.txt"),ex.ToString());File.WriteAllText(Path.Combine(folder,"state-on-failure.json"),JsonSerializer.Serialize(new{state=Session.Snapshot(),journal=Session.Journal,trace=animationTrace,visuals=v2Visuals},DuelCatalog.Json));GD.PushError(ex.ToString());GetTree().Quit(9);}
    }
}
