using Godot;
using Threadbound.Core.Duel;
using System.Text.Json;
public partial class DuelView {
    private void ConfigureAsymmetricAuditClips(){
        foreach(var (actor,skill,lead) in new[]{("player",catalog.Player.Skills[0],.60),("enemy",catalog.Enemy.Skills[0],.35)}){
            foreach(string face in new[]{"victory","destroyed","heads","tails"}){
                if(!editorVisuals!.TryGetValue($"{actor}/{skill}/1/{face}",out var clip))continue;
                var frames=clip["frames"]!.AsArray();
                int impact=Math.Max(1,frames.Count/2);
                double total=frames.Sum(f=>f!["duration_ms"]!.GetValue<int>()),before=frames.Take(impact).Sum(f=>f!["duration_ms"]!.GetValue<int>());
                clip["usage_timing"]=new System.Text.Json.Nodes.JsonObject{["start_frame"]=0,["end_frame"]=frames.Count-1,["impact_frame"]=impact,["duration_seconds"]=lead*total/before};
            }
        }
    }
    private async Task AuditCinemaHud(){
        string root=OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--capture-root="))?["--capture-root=".Length..] ?? File.ReadAllText(ProjectSettings.GlobalizePath("res://../PrivateReview/current-cinematic-hud-run.txt")).Trim();string folder=Path.Combine(root,"runtime-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff"));Directory.CreateDirectory(folder);var checks=new List<string>();var evidence=new List<object>();
        void Need(bool b,string why){if(!b)throw new Exception(why);checks.Add(why);}
        async Task Frames(int n=1){for(int i=0;i<n;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);}
        async Task Shot(string name)
        {
            // Capture the observed state even if the renderer delivers the image several frames later.
            bool wasPaused = paused;
            paused = true;
            try
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                var result = GetViewport().GetTexture().GetImage().SavePng(Path.Combine(folder, name + ".png"));
                Need(result == Error.Ok, "Captured " + name);
            }
            finally { paused = wasPaused; }
        }
        async Task Click(Button b){if(OS.GetCmdlineUserArgs().Contains("--cinematic-hud-video")){b.EmitSignal(BaseButton.SignalName.Pressed);await Frames(3);return;}var p=b.GetGlobalRect().GetCenter();GetViewport().PushInput(new InputEventMouseMotion{Position=p},true);GetViewport().PushInput(new InputEventMouseButton{Position=p,ButtonIndex=MouseButton.Left,Pressed=true},true);await Frames();GetViewport().PushInput(new InputEventMouseButton{Position=p,ButtonIndex=MouseButton.Left,Pressed=false},true);await Frames(2);}
        async Task Drag(Control from,Control to){var start=from.GetGlobalRect().GetCenter();var end=to.GetGlobalRect().GetCenter();Input.ParseInputEvent(new InputEventMouseMotion{Position=start});Input.ParseInputEvent(new InputEventMouseButton{Position=start,ButtonIndex=MouseButton.Left,Pressed=true});await Frames();Input.ParseInputEvent(new InputEventMouseMotion{Position=start+new Vector2(20,0),Relative=new(20,0),ButtonMask=MouseButtonMask.Left});await Frames(2);Input.ParseInputEvent(new InputEventMouseMotion{Position=end,Relative=end-start,ButtonMask=MouseButtonMask.Left});await Frames(2);Input.ParseInputEvent(new InputEventMouseButton{Position=end,ButtonIndex=MouseButton.Left,Pressed=false});await Frames(3);}
        bool video=OS.GetCmdlineUserArgs().Contains("--cinematic-hud-video");
        try{
            Need(CinemaHudEnabled,"V2 cinematic HUD active");int shuffle=catalog.Player.Deck.Count-1+catalog.Enemy.Deck.Count-1;ResetDirector();Session=new DuelSession(catalog,771,new V2ProofRandom(shuffle));var reference=new DuelSession(catalog,771,new V2ProofRandom(shuffle));displayed=Session.Snapshot();shownIntent=Session.Intent;UpdateControls();await Frames(12);await Shot("planning-before");
            bool speedAudit=OS.GetCmdlineUserArgs().Contains("--speed-selector-audit");
            if(speedAudit){
                Need(SpeedLevel==3 && PlaybackSpeed==.5f,"Normal starts at half the former playback speed");
                foreach(int level in Enumerable.Range(1,5)){
                    await Click(speed);Need(speedPanel.Visible,"Speed selector opens while planning");
                    await Click(speedLevels[level-1]);Need(SpeedLevel==level&&!speedPanel.Visible,"Planning speed "+level+" selected");
                }
                await Click(speed);await Click(speedLevels[2]);
            }
            foreach(var size in video?Array.Empty<Vector2I>():new[]{new Vector2I(1366,768),new Vector2I(1600,900),new Vector2I(1920,1080),new Vector2I(2560,1440),new Vector2I(2560,1080)}){GetWindow().Size=size;await Frames(10);Need(cardButtons.Where(b=>b.Visible).All(b=>new Rect2(Vector2.Zero,Size).Encloses(b.GetGlobalRect())),size+" planning cards inside viewport");Need(slotButtons.Count(b=>b.Visible)==1,"Round 1 one actual slot at "+size);await Shot("planning-"+size.X+"x"+size.Y);}
            if(!video)GetWindow().Size=new(1366,768);await Frames(10);await Drag(cardButtons[0],slotButtons[0]);Need(Session.PlayerV2.Selected.SequenceEqual(new[]{V2Hand()[0].Id}),"Native hand-to-slot drag assigns actual card instance");await Click(slotButtons[0]);Need(Session.PlayerV2.Selected.Count==0,"Native slot click removes card");int rounds=0;bool total14=false,total24=false,left=false,right=false,tie=false,destroy=false,multi=false;var totals=new HashSet<int>();
            while(Session.Phase=="Planning"){
                var hand=V2Hand();var picks=Session.Player.CanAct(Session.Round)?Enumerable.Range(0,hand.Length).OrderByDescending(i=>catalog.Skill(hand[i].SkillId).Retain).Take(Session.ActionLimit).ToArray():[];
                foreach(int i in picks){await Click(cardButtons[i]);evidence.Add(new{action="hand-click",index=i,position=cardButtons[i].GetGlobalRect().GetCenter().ToString(),selected=Session.PlayerV2.Selected.ToArray(),round=Session.Round});}Need(Session.PlayerV2.Selected.SequenceEqual(picks.Select(i=>hand[i].Id)),"Actual hand buttons select ordered round "+Session.Round+" expected="+string.Join(",",picks.Select(i=>hand[i].Id))+" actual="+string.Join(",",Session.PlayerV2.Selected));SyncSlots();
                if(picks.Length>1){string first=slotCards[0]!,second=slotCards[1]!;await Drag(slotButtons[0],slotButtons[1]);Need(slotCards[0]==second&&slotCards[1]==first,"Slot drop swaps two distinct instances");await Drag(slotButtons[1],slotButtons[0]);Need(slotCards[0]==first&&slotCards[1]==second,"Slot reorder restored");AssignSlot(0,"card:"+first);Need(slotCards.Where(s=>s!=null).Distinct().Count()==picks.Length,"No duplicate card instance in slots");}
                reference.SelectCards("player",Session.PlayerV2.Selected);var events=reference.ResolveSelected();if(rounds==0){var win=events.Single(e=>e.Kind=="ClashWon");Need(win.PlayerPower==18&&win.EnemyPower==24,"Mandatory 18 versus 24 remains unchanged");Need(events.Where(e=>e.Kind=="Hit").Select(e=>e.Damage!.HpLost).SequenceEqual(new[]{14,10}),"Actual HP loss 14 then 10");await Shot("selected");}
                await Click(confirm);Need(Busy,"Actual start button starts combat");int last=-1;float oldBlend=0;int previousClash=0;
                for(int frame=0;Busy||cinemaHud.Mode=="Exiting";frame++){
                    if(frame>24000)throw new Exception("Playback timeout mode="+cinemaHud.Mode+" phase="+cinema.Phase);await Frames();
                    if(speedAudit && SharedExchange is not null && cinematicSpeedButton?.IsVisibleInTree()==true){
                        speedAudit=false;
                        foreach(int level in Enumerable.Range(1,5)){
                            await Click(cinematicSpeedButton);Need(speedPanel.Visible,"Cinematic speed menu opens in combat");
                            await Shot("speed-menu-"+level);
                            await Click(speedLevels[level-1]);
                            Need(SpeedLevel==level && cinematicSpeedButton.Text==speed.Text,"Active fight speed caption and selector "+level);
                        }
                        await Click(cinematicSpeedButton);await Click(speedLevels[2]);
                        Need(PlaybackSpeed==.5f,"Normal restored in combat");
                    }
                    if(current!=null&&current.Sequence!=last){last=current.Sequence;evidence.Add(new{frame=Engine.GetProcessFrames(),round=displayed.Round,kind=current.Kind,current.Sequence,mode=cinemaHud.Mode,blend=cinemaHud.Blend,top=cinemaHud.TopDirection,bottom=cinemaHud.BottomDirection,total=cinemaHud.Total,target=cinemaHud.DamageTarget,hp=new[]{displayed.Player.Hp,displayed.Enemy.Hp},cards=new[]{hudPlayerCard?.Id,hudEnemyCard?.Id}});}
                    if(cinemaHud.Clash>previousClash&&previousClash>0){Need(oldBlend>.98f&&cinemaHud.Blend>.98f,"Frame remains open between card pairs R"+displayed.Round);multi=true;}previousClash=cinemaHud.Clash;oldBlend=cinemaHud.Blend;
                    if(cinemaHud.Blend>.99f&&cinemaHudView!.Data is{} packet){Need(packet.PlayerHp==displayed.Player.Hp&&packet.EnemyHp==displayed.Enemy.Hp,"HP from delivered snapshot frame "+frame);if(current?.Kind=="ExchangeResolved"){Need(cinemaHud.TopDirection==1&&cinemaHud.BottomDirection==-1,"Comparison keeps opposite border directions");}}
                    if(rounds==0&&cinemaHud.Total>0&&totals.Add(cinemaHud.Total)){if(cinemaHud.Total==14){Need(cinemaHudView!.Data!.EnemyCard!.CurrentPower==14,"Card shows actual first attack coin power 14");Need(cinemaHudView.Data.EnemyCoin!.Heads==true&&cinemaHudView.Data.EnemyCoin.Value==14&&cinemaHudView.Data.EnemyCoin.Modifier==4,"First attack HUD coin is actual coin 1/CARA 14");}if(cinemaHud.Total==24)Need(cinemaHudView!.Data!.EnemyCard!.CurrentPower==10,"Card shows actual second attack coin power 10");Need(cinemaHud.DamageTarget=="player","TOTAL follows actual damaged player");await Frames(5);await Shot("total-"+cinemaHud.Total);Need(cinemaHudView!.TotalRect.End.X<=cinemaHudView.PlayerCardRect.Position.X,"TOTAL outside card pair on left");total14|=cinemaHud.Total==14;total24|=cinemaHud.Total==24;left=true;}
                    if(cinemaHud.DamageTarget=="enemy"&&cinemaHud.Total>0&&!right){await Frames(5);await Shot("total-right");Need(cinemaHudView!.TotalRect.Position.X>=cinemaHudView.EnemyCardRect.End.X,"TOTAL outside card pair on right");right=true;}
                    if(!tie&&SharedExchange is{} block&&SharedRevealed&&block.Result.Actor==""&&block.Rolls.Length==2){await Shot("tie");Need(block.Coins.All(c=>c.Variant=="victory"),"Both tied participants keep configured attack animation");tie=true;
                    foreach(var size in video?Array.Empty<Vector2I>():new[]{new Vector2I(1366,768),new Vector2I(1600,900),new Vector2I(1920,1080),new Vector2I(2560,1440),new Vector2I(2560,1080)}){paused=true;GetWindow().Size=size;await Frames(12);var view=cinemaHudView!;Need(new Rect2(Vector2.Zero,Size).Encloses(view.PlayerCardRect)&&new Rect2(Vector2.Zero,Size).Encloses(view.EnemyCardRect),"Cinematic cards inside viewport "+size);Need(!view.PlayerCardRect.Intersects(view.EnemyCardRect),"Cinematic pair separated "+size);Need(view.CoinArea.Encloses(view.PlayerCoinRect)&&view.CoinArea.Encloses(view.EnemyCoinRect),"Coins inside the active HUD coin area "+size);Need(trackingFrame?.Fits==true,"Complete stable actor envelopes and sword fit "+size);await Shot("cinematic-"+size.X+"x"+size.Y);}if(!video)GetWindow().Size=new(1366,768);await Frames(12);paused=false;}

                    if(!destroy&&SharedExchange?.Destroyed!=null&&SharedRevealed){await Shot("destroyed");destroy=true;}
                }
                Need(JsonSerializer.Serialize(Session.Journal,DuelCatalog.Json)==JsonSerializer.Serialize(reference.Journal,DuelCatalog.Json),"Complete deterministic Core journal identical round "+(rounds+1));rounds++;
                if(sampleMovie){Need(total14&&total24&&tie&&destroy,"First round visual events");
                    if(OS.GetCmdlineUserArgs().Contains("--asymmetric-prep")){
                        var block=animationDirector.Build(events).First(step=>step.Clash!=null).Clash!;
                        var a=block.Action("player");var b=block.Action("enemy");
                        Need(Math.Abs(a.Begin)<.001&&Math.Abs(b.Begin-.25)<.001&&Math.Abs(a.End-.6)<.001&&Math.Abs(b.End-.6)<.001,"600/350 ms prep, 250 ms idle and simultaneous 600 ms contact");
                    }
                    File.WriteAllText(Path.Combine(folder,"sample.json"),JsonSerializer.Serialize(new{checks,sampledSprites,trace=animationTrace,journal=Session.Journal},DuelCatalog.Json));GetTree().Quit();return;}
                if(Session.Phase=="Planning"){Need(cinemaHud.Mode=="Planning","Planning restored only after all round pairs and return");await Shot("planning-round-"+Session.Round);}
            }
            Need(total14&&total24&&left&&right&&tie&&destroy&&multi,"Observed 14→24, both TOTAL sides, tie, destruction and multiple pairs");Need(cinemaHud.Mode=="Ended","Battle end stays cinematic without restored hand");await Shot("ended");
            File.WriteAllText(Path.Combine(folder,"results.json"),JsonSerializer.Serialize(new{passed=true,checks,rounds,evidence,trace=animationTrace,journal=Session.Journal},DuelCatalog.Json));GD.Print("CINEMATIC_HUD_RUNTIME_PASS "+folder);GetTree().Quit();
        }catch(Exception e){File.WriteAllText(Path.Combine(folder,"failure.txt"),e.ToString());File.WriteAllText(Path.Combine(folder,"partial.json"),JsonSerializer.Serialize(new{checks,evidence,drag= CinemaActionSlot.DragLog,selected=Session.PlayerV2.Selected,trace=animationTrace,journal=Session.Journal},DuelCatalog.Json));GD.PushError(e.ToString());GetTree().Quit(9);}
    }
}
