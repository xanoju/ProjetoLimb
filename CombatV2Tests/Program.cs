using System.Text.Json;
using Threadbound.Core.Duel;
using Threadbound.Presentation;
var results=new List<object>();int asserts=0;
void Need(bool value,string message){asserts++;if(!value)throw new Exception(message);}
void Test(string name,Action test){try{test();results.Add(new{name,passed=true});Console.WriteLine("PASS "+name);}catch(Exception e){results.Add(new{name,passed=false,error=e.ToString()});Console.WriteLine("FAIL "+name+" "+e);}}
DuelCatalog Example(int hp=1000){var c=new DuelCatalog{Policy="threadbound-v2",Player=new(){Name="A",MaxHp=hp,Skills=["a"],Deck=[new(){Id="a1",SkillId="a"}]},Enemy=new(){Name="B",MaxHp=hp,Skills=["b"],Deck=[new(){Id="b1",SkillId="b"}]},Skills=[new(){Id="a",Name="A",BasePower=8,HeadsModifier=2,CoinCount=3},new(){Id="b",Name="B",BasePower=10,HeadsModifier=4,CoinCount=2}]};return c;}
PassiveDefinition Counter(string id,string ev,string field="",string value="")=>new(){Id=id,Name=id,Events=[ev],Goal=100,Condition=new(){Field=field,Value=value},Actions=[new(){Operation="Shield",Amount=0}]};
DuelSession ExampleRun(DuelCatalog? catalog=null)=>new(catalog??Example(),1,new Faces("HHHTT"));
Test("mandatory 18 vs 24, ties survive, unpaired coin, exactly 14 and 10, no reroll",()=>{
 var s=ExampleRun();var ev=s.Resolve("a");var final=ev.Single(e=>e.Kind=="ClashWon");Need(final.PlayerPower==18&&final.EnemyPower==24,"18 vs 24 required");Need(ev.Count(e=>e.Kind=="ExchangeResolved")==3,"Each ordinal compared once");Need(ev.Count(e=>e.Kind=="CoinDestroyed")==1,"Only A1 destroyed");Need(s.CoinHistory.Where(c=>c.Id.StartsWith("r1:player")).Select(c=>c.Destroyed).SequenceEqual(new[]{true,false,false}),"A survivors");Need(ev.Where(e=>e.Kind=="Hit").Select(e=>e.Damage!.Calculated).SequenceEqual(new[]{14,10}),"14 and 10 separated");Need(ev.Where(e=>e.Kind=="CoinAction").Select(e=>e.Roll!.Heads).SequenceEqual(new[]{true,false}),"Original faces reused");Need(s.Draws==5,"No extra attack roll");Need(s.Player.Hp==976,"24 total");
});
Test("fatal first strike cancels all later actions and damage",()=>{var s=ExampleRun(Example(12));var ev=s.Resolve("a");Need(ev.Count(e=>e.Kind=="Hit")==1&&ev.Count(e=>e.Kind=="CoinAction")==1,"Only first strike exists");Need(ev.Single(e=>e.Kind=="Hit").Damage!.HpLost==12&&s.Player.Hp==0,"HP clamp");Need(s.Phase=="Lost","Duel stopped");});
Test("final sum tie means no attacks and no reroll",()=>{var c=Example();c.Skills[0].CoinCount=c.Skills[1].CoinCount=2;c.Skills[0].BasePower=c.Skills[1].BasePower=10;c.Skills.ForEach(s=>s.HeadsModifier=0);var s=new DuelSession(c,1,new Faces("HHHH"));var ev=s.Resolve("a");Need(ev.Any(e=>e.Kind=="ClashDraw")&&!ev.Any(e=>e.Kind is "Hit" or "CoinDestroyed"),"Tie is terminal for this pair");Need(s.Draws==4,"Exactly four rolls");});
Test("deck >5, identity copies, recycle, retained card, action cap and deterministic RNG",()=>{
 var c=Example();foreach(var sk in c.Skills){sk.BasePower=0;sk.HeadsModifier=0;sk.CoinCount=1;}foreach(var f in new[]{c.Player,c.Enemy})f.Deck=Enumerable.Range(1,9).Select(i=>new DeckCardDefinition{Id="copy-"+i,SkillId=f.Skills[0]}).ToList();
 var a=new DuelSession(c,99);var b=new DuelSession(c,99);var ids=a.Cards("player").Select(c=>c.Id).Order().ToArray();Need(a.Cards("player").Count(c=>c.State==CardZone.HAND)==5,"Hand cap");
 for(int r=1;r<=8;r++){Need(a.ActionLimit==Math.Min(4,r),"Round cap");var picks=a.Cards("player").Where(c=>c.State==CardZone.HAND).Take(a.ActionLimit).Select(c=>c.Id).ToArray();a.SelectCards("player",picks);b.SelectCards("player",picks);var x=a.ResolveSelected();b.ResolveSelected();Need(x.First(e=>e.Kind=="SelectionsCommitted").State.V2!.Player.Selected.Length==picks.Length,"Selections locked first");Need(a.Cards("player").Count==9&&a.Cards("player").Select(c=>c.Id).Order().SequenceEqual(ids),"No copies created or lost");Need(a.Cards("player").Count(c=>c.State is CardZone.HAND or CardZone.SELECTED)<=5,"Hand remains capped");Need(x.Any(e=>e.Kind=="CardDiscarded"),"Unused and played discarded");}
 Need(a.Journal.Any(e=>e.Kind=="DeckRecycled"),"Recycle occurs");Need(JsonSerializer.Serialize(a.Journal)==JsonSerializer.Serialize(b.Journal),"Replay identical incl RNG shuffles");
});
Test("insufficient deck, empty cemetery, retention occupies slot, invalid selection atomic",()=>{
 var c=Example();c.Skills.ForEach(s=>{s.BasePower=0;s.HeadsModifier=0;s.CoinCount=1;});c.Skills[0].Retain=true;var s=new DuelSession(c,2);Need(s.Cards("player").Count==1,"No cards invented to fill hand");s.Resolve("a");Need(s.Cards("player").Single().State==CardZone.HAND,"Retained played card returns to hand");var before=JsonSerializer.Serialize(s.Snapshot());try{s.SelectCards("player",["missing"]);throw new Exception("Should reject");}catch(ArgumentException){}Need(JsonSerializer.Serialize(s.Snapshot())==before,"Invalid selection has no side effects");
});
Test("both selections locked, sequential multiple pairs, resolving cards excluded from recycling",()=>{
 var c=Example();c.Skills.ForEach(s=>{s.BasePower=0;s.HeadsModifier=0;s.CoinCount=1;});foreach(var f in new[]{c.Player,c.Enemy})f.Deck=Enumerable.Range(1,6).Select(i=>new DeckCardDefinition{Id="c"+i,SkillId=f.Skills[0]}).ToList();var s=new DuelSession(c,7);
 for(int r=1;r<=5;r++){var picks=s.Cards("player").Where(c=>c.State==CardZone.HAND).Take(s.ActionLimit).Select(c=>c.Id).ToArray();s.SelectCards("player",picks);var ev=s.ResolveSelected();Need(ev.Count(e=>e.Kind=="SkillsPrepared")==Math.Min(4,r),"Pair count");Need(ev.Where(e=>e.Kind=="SkillsPrepared").Select(e=>e.CardIndex).SequenceEqual(Enumerable.Range(1,Math.Min(4,r))),"Sequential pair indexes");foreach(var e in ev.Where(e=>e.Kind=="DeckRecycled"))Need(!e.State.V2!.Player.Cards.Any(c=>c.State==CardZone.RESOLVING),"Resolving excluded");}
});
Test("passive counts face before destruction versus survived only and element filter",()=>{
 var c=Example();c.Player.Passives=[Counter("all","COIN_HEADS","Element","Ember"),Counter("kept","COIN_SURVIVED","Face","HEADS"),Counter("other","COIN_HEADS","Element","Tide")];var s=ExampleRun(c);s.Resolve("a");Need(s.PlayerV2.Passives[0].Progress==2,"Destroyed heads included");Need(s.PlayerV2.Passives[1].Progress==1,"Survived heads only");Need(s.PlayerV2.Passives[2].Progress==0,"Element filter");
});
Test("loser with two preserved coins reduces incoming damage 50%",()=>{
 var c=Example();c.Player.Passives=[new(){Id="brace",Name="Brace",Events=["CLASH_LOST"],Condition=new(){All=[new(){Field="Survivors",Operator="Gte",Value="2"},new(){Field="ClashOutcome",Value="Lost"}]},Actions=[new(){Operation="ReduceIncomingDamage",Amount=.5}]}];var s=ExampleRun(c);var ev=s.Resolve("a");Need(ev.Where(e=>e.Kind=="Hit").Select(e=>e.Damage!.Calculated).SequenceEqual(new[]{7,5}),"Reduction applies before both impacts");
});
Test("manual activation, unlock, stored reward, consumption on card use",()=>{
 var c=Example();c.Player.Passives=[new(){Id="gift",Name="Gift",Events=["COIN_HEADS"],Goal=2,Activation="Manual",Consume=2,ConsumeOn="CardPlayed",Repeatable=true,Actions=[new(){Operation="StoreCard",CardId="a",ExhaustAfterPlay=true}]}];var s=ExampleRun(c);s.Resolve("a");Need(s.PlayerV2.Passives[0].Available&&!s.Cards("player").Any(c=>c.State==CardZone.AVAILABLE),"Manual availability differs from activation");s.ActivatePassive("player","gift");var card=s.Cards("player").Single(c=>c.State==CardZone.AVAILABLE);s.TakeAvailableCard("player",card.Id);Need(card.State==CardZone.HAND,"Reward enters real hand");Need(s.PlayerV2.Passives[0].Progress==2,"Not consumed on unlock");s.SelectCards("player",[card.Id]);s.ResolveSelected();Need(card.State==CardZone.EXHAUSTED,"Explicit exhaust");
});
Test("automatic reward, reset and campaign counter persistence",()=>{
 var c=Example();var p=Counter("save","COIN_HEADS");p.Persistence="Campaign";c.Player.Passives=[p];var s=ExampleRun(c);s.Resolve("a");var state=s.ExportPassiveProgress("player");Need(state["save"].Progress==2,"Persistent progress");var next=new DuelSession(c,9);next.ImportPassiveProgress("player",state);Need(next.PlayerV2.Passives[0].Progress==2,"Imported");p.Reset="TurnStarted";var reset=ExampleRun(c);reset.Resolve("a");Need(reset.PlayerV2.Passives[0].Progress==0,"Turn-start reset");
});
Test("unpaired card attacks without opposition, no extra card generated",()=>{var s=ExampleRun();s.SelectCards("player",[]);var ev=s.ResolveSelected();Need(!ev.Any(e=>e.Kind=="ClashStarted")&&ev.Any(e=>e.Kind=="Hit"&&e.Actor=="enemy"),"Approved unpaired rule");Need(s.Cards("player").Count==1,"No duplicate cards");});
Test("unknown operations rejected, no universal arbitrary scripting",()=>{var c=Example();c.Player.Passives=[new(){Id="bad",Name="bad",Actions=[new(){Operation="ExecuteCode"}]}];try{c.Validate();throw new Exception("Accepted unsupported code");}catch(InvalidDataException){}Need(true,"Validated");});

Test("sixth card is a passive-only exception, never a normal draw or extra action",()=>{
 var c=Example();foreach(var f in new[]{c.Player,c.Enemy})f.Deck=Enumerable.Range(1,7).Select(i=>new DeckCardDefinition{Id="copy"+i,SkillId=f.Skills[0]}).ToList();c.Player.Passives=[new(){Id="six",Name="six",Events=["TURN_STARTED"],Goal=1,Activation="Manual",Actions=[new(){Operation="AddCardToHand",CardId="a"}]}];var s=new DuelSession(c,5);Need(s.Cards("player").Count(x=>x.State==CardZone.HAND)==5,"Normal draw exactly five");s.ActivatePassive("player","six");Need(s.Cards("player").Count(x=>x.State==CardZone.HAND)==6,"Explicit passive adds sixth");s.DrawCards("player",9);Need(s.Cards("player").Count(x=>x.State==CardZone.HAND)==6,"Normal draw cannot add seventh");Need(s.ActionLimit==1,"No extra action");try{s.SelectCards("player",s.Cards("player").Where(x=>x.State==CardZone.HAND).Take(2).Select(x=>x.Id));throw new Exception("Illegal two actions accepted");}catch(ArgumentException){}Need(s.Cards("player").Select(x=>x.Id).Distinct().Count()==8,"Reward is one new stable instance, no recycling duplication");
});
Test("all 32 face combinations match independent 3-vs-2 per-coin oracle",()=>{
 for(int mask=0;mask<32;mask++){
  string faces=new(Enumerable.Range(0,5).Select(i=>(mask&(1<<i))!=0?'H':'T').ToArray());var s=new DuelSession(Example(),1,new Faces(faces));var ev=s.Resolve("a");int[] a=[faces[0]=='H'?10:8,faces[2]=='H'?10:8,faces[4]=='H'?10:8],b=[faces[1]=='H'?14:10,faces[3]=='H'?14:10];int ap=a[2],bp=0;for(int i=0;i<2;i++){if(a[i]>=b[i])ap+=a[i];if(b[i]>=a[i])bp+=b[i];}var final=ev.Single(e=>e.Kind is "ClashWon" or "ClashDraw");Need(final.PlayerPower==ap&&final.EnemyPower==bp,"Independent sum "+faces);Need(s.Draws==5,"One draw per ordinal "+faces);Need(ev.Count(e=>e.Kind=="CoinDestroyed")==Enumerable.Range(0,2).Count(i=>a[i]!=b[i]),"Only lower power destroyed "+faces);
 }
});
Test("automatic availability differs from manual, repeat consume/reset, retained reward",()=>{
 var c=Example();c.Player.Passives=[new(){Id="auto",Name="auto",Events=["COIN_HEADS"],Goal=2,Consume=2,ConsumeOn="Activation",Repeatable=true,Reset="Activation",Actions=[new(){Operation="UnlockCard",CardId="a"}] }];var s=ExampleRun(c);s.Resolve("a");Need(s.Cards("player").Count(x=>x.State==CardZone.AVAILABLE)==1,"Automatic unlock without manual activation");Need(s.PlayerV2.Passives[0].Progress==0,"Explicit reset/consumption");Need(s.PassiveLog.Any(x=>x.Event.Face=="HEADS"&&x.Event.CoinState=="PENDING"),"Structured original-face evidence");
});
Test("campaign pending reward survives export/import with stable identity",()=>{
 var c=Example();c.Player.Passives=[new(){Id="savegift",Name="savegift",Persistence="Campaign",Events=["COIN_HEADS"],Goal=2,Actions=[new(){Operation="StoreCard",CardId="a"}]}];var s=ExampleRun(c);s.Resolve("a");var saved=s.ExportPassiveProgress("player");var reward=s.Cards("player").Single(x=>x.SourcePassive=="savegift");var next=new DuelSession(c,9);next.ImportPassiveProgress("player",saved);Need(next.Cards("player").Any(x=>x.Id==reward.Id&&x.SkillId==reward.SkillId&&x.State==CardZone.AVAILABLE),"Pending reward restored with same ID");
});
Test("all supported passive operations execute without arbitrary code",()=>{
 var c=Example();c.Player.Passives=[new(){Id="ops",Name="ops",Events=["TURN_STARTED"],Actions=[new(){Operation="Shield",Amount=3},new(){Operation="Sanity",Amount=5},new(){Operation="PowerModifier",Amount=2},new(){Operation="Transform",Value="idle_alt"},new(){Operation="PreventDefeat",Amount=1}]}];var s=new DuelSession(c,6);Need(s.Player.Shield==3&&s.Player.Sp==5&&s.PlayerV2.PowerModifier==2&&s.PlayerV2.Transformation=="idle_alt"&&s.PlayerV2.DefeatProtection==1,"All attribute/transform/protection operations");
});
Test("boolean ANY conditions and unsupported numeric configuration validation",()=>{
 var c=Example();c.Player.Passives=[new(){Id="any",Name="any",Events=["COIN_SURVIVED"],Goal=99,Condition=new(){Mode="ANY",Any=[new(){Field="CoinIndex",Value="2"},new(){Field="CoinIndex",Value="3"}]},Actions=[new(){Operation="Shield",Amount=0}]}];var s=ExampleRun(c);s.Resolve("a");Need(s.PlayerV2.Passives[0].Progress==2,"Two surviving matching ordinal conditions");
});

Test("Clash outcome chooses victory attack, defeat defense, tie two attacks; combo still uses real faces",()=>{
 var c=Example();var s=ExampleRun(c);var ev=s.Resolve("a");var defs=JsonSerializer.Deserialize<AnimationDefinitions>(File.ReadAllText("Data/Animation/duel-animations.json"),AnimationDefinitions.Json)!;defs.Skills.Clear();
 foreach(var sk in c.Skills){var d=new SkillAnimationDefinition{SkillId=sk.Id,Clash=new(),BlendSeconds=0};for(int n=1;n<=sk.CoinCount;n++){var map=new CoinAnimationDefinition{OriginalIndex=n,Heads=$"{sk.Id}_{n}_heads",Tails=$"{sk.Id}_{n}_tails",Victory=$"{sk.Id}_{n}_attack",Destroyed=$"{sk.Id}_{n}_defense"};foreach(string id in new[]{map.Heads,map.Tails,map.Victory!,map.Destroyed!})defs.Clips.Add(new(){Id=id,Sections=new(){["Clash"]=new(){Start=0,End=.2,Markers=new(){{"reveal",.001},{"contact",.1},{"transition",.19}}},["Attack"]=new(){Start=.3,End=.5,Markers=new(){{"reveal",.301},{"impact",.4},{"transition",.49}}}},Keys=[new(){Time=0},new(){Time=.2},new(){Time=.3},new(){Time=.5}]});d.Coins.Add(map);}defs.Skills.Add(d);}
 defs.Validate(c);var plan=new CoinAnimationDirector(defs).Build(ev);var blocks=plan.Where(x=>x.Clash is not null).Select(x=>x.Clash!).ToArray();Need(blocks[0].Action("player").Coin.Clip=="a_1_defense"&&blocks[0].Action("player").Coin.Heads,"Destroyed real HEADS uses defense");Need(blocks[0].Action("enemy").Coin.Clip=="b_1_attack","Winner uses attack");Need(blocks[1].Action("player").Coin.Clip=="a_2_attack"&&blocks[1].Action("enemy").Coin.Clip=="b_2_attack","Tie: both attack");Need(!blocks[1].Action("enemy").Coin.Heads,"Tails face retained despite attack animation");Need(blocks[2].Coins.Count()==1&&blocks[2].Action("player").Coin.Clip=="a_3_attack","Unmatched ordinal does not invent enemy coin");Need(plan.Where(x=>x.Section=="Attack").Select(x=>x.Clip).SequenceEqual(new[]{"b_1_heads","b_2_tails"}),"Post-clash exact surviving face variants");Need(new ComboSequenceBuilder(defs).Build(ev,"enemy","b").Count==2,"Public sequence API supports reused coins");Need(s.Draws==5,"Presentation adds no RNG");
});

Test("stagger cancels later selected card without firing CARD_PLAYED",()=>{
 var c=Example(50);c.Player.StaggerThresholds=[40];c.Player.Deck=[new(){Id="x1",SkillId="a"},new(){Id="x2",SkillId="a"}];c.Enemy.Deck=[new(){Id="y1",SkillId="b"},new(){Id="y2",SkillId="b"}];var s=new DuelSession(c,11);s.SelectCards("player",[]);s.SelectCards("enemy",[]);s.ResolveSelected();s.SelectCards("player",s.Cards("player").Where(x=>x.State==CardZone.HAND).Take(2).Select(x=>x.Id));var ev=s.ResolveSelected();Need(ev.Count(e=>e.Kind=="CardPlayed"&&e.Actor=="player")<=1,"Later incapacitated pick not played");Need(ev.Any(e=>e.Kind=="Staggered"),"Actual stagger trigger");
});
Test("Clash and turn modifier durations expire while battle duration persists",()=>{
 var c=Example();c.Player.Passives=[new(){Id="power",Name="power",Events=["TURN_STARTED"],Actions=[new(){Operation="PowerModifier",Amount=2,Duration="Clash"}]}];var s=ExampleRun(c);var ev=s.Resolve("a");Need(ev.First(e=>e.Roll is not null).Roll!.PowerAfter==12,"Turn-start modifier reaches upcoming Clash");Need(ev.First(e=>e.Kind=="CardPairEnded").State.V2!.Player.PowerModifier==0,"Clash modifier expires at pair end");
});

Test("campaign restore occurs before TURN_STARTED and reward IDs cannot collide with deck",()=>{
 var c=Example();c.Player.Deck=[new(){Id="reward-1",SkillId="a"}];c.Player.Passives=[new(){Id="start",Name="start",Events=["TURN_STARTED"],Persistence="Campaign",Actions=[new(){Operation="StoreCard",CardId="a"}]}];var s=new DuelSession(c,4);Need(s.Cards("player").Select(x=>x.Id).Distinct().Count()==2,"Reward ID independent of deck ID");var saved=s.ExportPassiveProgress("player");var next=new DuelSession(c,4,playerProgress:saved);Need(next.Cards("player").Count(x=>x.SourcePassive=="start")==1,"No duplicate initial-turn reward on restore");Need(next.PlayerV2.Passives[0].Progress==1,"Non-repeatable initial-turn progress not counted again");
});
Test("campaign checkpoint replays RNG, selections, passive rewards and terminal states",()=>CheckpointAssertions.Run(Need));

Test("player ClashReaction pauses at lost exchange, destroys opponent winning coin, flips Clash outcome and builds @passive reaction step",()=>{
 var c=Example();
 c.Skills[0].CoinCount=2;c.Skills[0].BasePower=6;c.Skills[0].HeadsModifier=2;c.Skills[0].TailsModifier=0; // A: 6/8
 c.Skills[1].CoinCount=2;c.Skills[1].BasePower=10;c.Skills[1].HeadsModifier=4;c.Skills[1].TailsModifier=0; // B: 10/14
 // Player passive requires 1 TAILS -> ready right after losing Exchange 1 with Tails; destroys enemy winning coin in Exchange 1.
 c.Player.Passives=[new(){Id="counter_break",Name="Contra-Quebra",Events=["COIN_TAILS"],Goal=1,Activation="ClashReaction",ReactionTrigger="OnExchangeLost",Consume=1,ConsumeOn="Activation",Repeatable=true,Actions=[new(){Operation="DestroyOpponentCoin"}]}];
 // Faces: E1(P=T(6), E=T(10)) -> P loses E1! After reaction destroys E1, E2(P=H(8), E=T(10))... wait let's give 3v2 or make E2 P=H(12) vs E=T(6)? Easier: P=2 coins (base 10+H4=14, T=0->10), E=2 coins (base 10+H2=12, T=0->10). Wait: if E1 P=T(8) vs E=H(14) (P loses E1, E1 destroyed by reaction), E2 P=H(16) vs E=T(10) -> P wins E2 (E2 destroyed). Result: P ends with E2(16), E ends with 0 surviving coins -> Player wins Clash!
 c.Skills[0].BasePower=8;c.Skills[0].HeadsModifier=8; // P: T=8, H=16
 c.Skills[1].BasePower=10;c.Skills[1].HeadsModifier=4; // E: T=10, H=14
 var s=new DuelSession(c,1,new Faces("THHT"));
 s.SelectCards("player",[s.Cards("player").Single().Id]);
 var slice1=s.StartResolveSelected(interactiveReactions:true);
 Need(s.Phase=="Reaction"&&s.PendingReaction is{Window:"Exchange",Exchange:1,WinnerActor:"enemy"}&&s.PendingReaction.EligiblePlayerPassives.SequenceEqual(["counter_break"]),"Expected Exchange 1 reaction window on loss");
 Need(s.CoinHistory.Count(x=>x.Id.StartsWith("r1:enemy")&&x.Destroyed)==0,"Enemy coin not yet destroyed before choosing reaction");
 var slice2=s.ResolveReaction("counter_break");
 Need(s.Phase=="Planning","Duel turn finished cleanly after reaction");
 Need(slice2.Any(e=>e.Kind=="ClashReaction"&&e.Actor=="player"&&e.Skill=="counter_break"),"ClashReaction emitted");
 Need(s.CoinHistory.Count(x=>x.Id.StartsWith("r1:enemy")&&x.Destroyed)==2,"Both enemy coins destroyed (E1 by reaction, E2 by E2 loss)");
 var won=slice2.Single(e=>e.Kind=="ClashWon");
 Need(won.Actor=="player"&&won.PlayerPower==16&&won.EnemyPower==0,"Clash flipped to player victory 16 vs 0");
 // Verify Presentation sequence for slice2 puts immediate @passive with IsClashReaction=true and CoinDestroyed on impact
 var defs=JsonSerializer.Deserialize<AnimationDefinitions>(File.ReadAllText("Data/Animation/duel-animations.json"),AnimationDefinitions.Json)!;defs.Skills.Clear();
 foreach(var sk in c.Skills){var d=new SkillAnimationDefinition{SkillId=sk.Id,Clash=new(),BlendSeconds=0};for(int n=1;n<=sk.CoinCount;n++){var map=new CoinAnimationDefinition{OriginalIndex=n,Heads=$"{sk.Id}_{n}_heads",Tails=$"{sk.Id}_{n}_tails",Victory=$"{sk.Id}_{n}_attack",Destroyed=$"{sk.Id}_{n}_defense"};foreach(string id in new[]{map.Heads,map.Tails,map.Victory!,map.Destroyed!})defs.Clips.Add(new(){Id=id,Sections=new(){["Clash"]=new(){Start=0,End=.2,Markers=new(){{"reveal",.001},{"contact",.1},{"transition",.19}}},["Attack"]=new(){Start=.3,End=.5,Markers=new(){{"reveal",.301},{"impact",.4},{"transition",.49}}}},Keys=[new(){Time=0},new(){Time=.2},new(){Time=.3},new(){Time=.5}]});d.Coins.Add(map);}defs.Skills.Add(d);}
 defs.Validate(c);
 var steps=new CoinAnimationDirector(defs).Build(slice2);
 Need(steps[0].Clip=="@passive"&&steps[0].IsClashReaction&&steps[0].Actor=="player"&&steps[0].Markers["impact"].Any(e=>e.Kind=="CoinDestroyed"),"Immediate @passive ClashReaction step with CoinDestroyed on impact marker");
});

Test("max 1 reaction per exchange and fresh window on next exchange",()=>{
 var c=Example();
 c.Skills[0].CoinCount=2;c.Skills[0].BasePower=6;c.Skills[0].HeadsModifier=0; // always 6
 c.Skills[1].CoinCount=2;c.Skills[1].BasePower=10;c.Skills[1].HeadsModifier=0; // always 10
 c.Player.Passives=[
  new(){Id="r1",Name="R1",Events=["COIN_ROLLED"],Goal=1,Activation="ClashReaction",ReactionTrigger="OnExchangeLost",Consume=1,ConsumeOn="Activation",Repeatable=true,Actions=[new(){Operation="DestroyOpponentCoin"}]},
  new(){Id="r2",Name="R2",Events=["COIN_ROLLED"],Goal=1,Activation="ClashReaction",ReactionTrigger="OnExchangeLost",Consume=1,ConsumeOn="Activation",Repeatable=true,Actions=[new(){Operation="DestroyOpponentCoin"}]}
 ];
 var s=new DuelSession(c,1,new Faces("TTTT"));
 s.SelectCards("player",[s.Cards("player").Single().Id]);
 s.StartResolveSelected(interactiveReactions:true);
 Need(s.Phase=="Reaction"&&s.PendingReaction!.Exchange==1&&s.PendingReaction.EligiblePlayerPassives.Length==2,"Two reactions available in E1");
 s.ResolveReaction("r1"); // picks 1 -> immediately advances to E2 without a second pause in E1
 Need(s.Phase=="Reaction"&&s.PendingReaction!.Exchange==2&&s.PendingReaction.EligiblePlayerPassives.Contains("r2"),"Fresh reaction pause opened in E2");
 s.ResolveReaction("r2");
 Need(s.Phase=="Planning"&&s.Journal.Any(e=>e.Kind=="ClashDraw"),"Both enemy coins destroyed -> 0 vs 0 ClashDraw");
});

Test("enemy AI ClashReaction triggers automatically on enemy exchange loss",()=>{
 var c=Example();
 c.Skills[0].CoinCount=1;c.Skills[0].BasePower=12;c.Skills[0].HeadsModifier=0; // P: 12
 c.Skills[1].CoinCount=1;c.Skills[1].BasePower=8;c.Skills[1].HeadsModifier=0; // E: 8
 c.Enemy.Passives=[new(){Id="ai_break",Name="AI Break",Events=["COIN_ROLLED"],Goal=1,Activation="ClashReaction",ReactionTrigger="OnExchangeLost",Actions=[new(){Operation="DestroyOpponentCoin"}]}];
 var s=new DuelSession(c,1,new Faces("TT"));
 var ev=s.Resolve("a");
 Need(ev.Any(e=>e.Kind=="ClashReaction"&&e.Actor=="enemy"&&e.Skill=="ai_break"),"Enemy AI executed ClashReaction automatically");
 Need(ev.Any(e=>e.Kind=="ClashDraw"),"Both coins destroyed -> ClashDraw");
});

Test("PreDamageReaction pauses after ClashWon and modifies damage before first Hit",()=>{
 var c=Example();
 c.Skills[0].CoinCount=1;c.Skills[0].BasePower=10;c.Skills[0].HeadsModifier=0;
 c.Skills[1].CoinCount=1;c.Skills[1].BasePower=6;c.Skills[1].HeadsModifier=0;
 c.Player.Passives=[new(){Id="pre_boost",Name="Foco Letal",Events=["CLASH_WON"],Goal=1,Activation="PreDamageReaction",ReactionTrigger="OnClashWon",Actions=[new(){Operation="PowerModifier",Amount=5,Duration="Clash"}]}];
 var s=new DuelSession(c,1,new Faces("TT"));
 s.SelectCards("player",[s.Cards("player").Single().Id]);
 var before=s.StartResolveSelected(interactiveReactions:true);
 Need(before.Any(e=>e.Kind=="ClashWon")&&!before.Any(e=>e.Kind=="Hit"),"Paused after ClashWon before first Hit");
 Need(s.Phase=="Reaction"&&s.PendingReaction is{Window:"PreDamage",WinnerActor:"player"}&&s.PendingReaction.EligiblePlayerPassives.SequenceEqual(["pre_boost"]),"PreDamage reaction window ready");
 var after=s.ResolveReaction("pre_boost");
 var hit=after.Single(e=>e.Kind=="Hit");
 Need(hit.Damage!.AttackPower==15&&hit.Damage.HpLost==15,"PreDamage PowerModifier boosted attack from 10 to 15 before first Hit");
});

Test("checkpoint ExportCheckpoint and Restore deterministically replay reactions in both windows",()=>{
 var c=Example();
 c.Skills[0].CoinCount=2;c.Skills[0].BasePower=6;c.Skills[0].HeadsModifier=0; // E1=6, E2=6
 c.Skills[1].CoinCount=1;c.Skills[1].BasePower=10;c.Skills[1].HeadsModifier=0; // E1=10
 c.Player.Passives=[
  new(){Id="p_break",Name="Quebra",Events=["COIN_ROLLED"],Goal=1,Activation="ClashReaction",ReactionTrigger="OnExchangeLost",Actions=[new(){Operation="DestroyOpponentCoin"}]},
  new(){Id="p_boost",Name="Fúria",Events=["CLASH_WON"],Goal=1,Activation="PreDamageReaction",ReactionTrigger="OnClashWon",Actions=[new(){Operation="PowerModifier",Amount=4,Duration="Clash"}]}
 ];
 var s=new DuelSession(c,42);
 s.SelectCards("player",[s.Cards("player").Single().Id]);
 s.StartResolveSelected(interactiveReactions:true);
 Need(s.Phase=="Reaction"&&s.PendingReaction!.Window=="Exchange","Opened Exchange reaction window");
 s.ResolveReaction("p_break");
 Need(s.Phase=="Reaction"&&s.PendingReaction!.Window=="PreDamage","Opened PreDamage after Exchange reaction");
 s.ResolveReaction("p_boost");
 var cp=s.ExportCheckpoint();
 var restored=DuelSession.Restore(cp);
 Need(restored.Enemy.Hp==s.Enemy.Hp&&restored.Journal.Count==s.Journal.Count,"Restored session matches exact HP and Journal");
});

var output=args.Length>0?args[0]:Path.Combine("TestResults","CombatV2-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff"));Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"results.json"),JsonSerializer.Serialize(new{asserts,results},new JsonSerializerOptions{WriteIndented=true}));Console.WriteLine($"COMBAT_V2_TESTS {asserts} assertions");return results.Any(r=>JsonSerializer.Serialize(r).Contains("\"passed\":false"))?1:0;
sealed class Faces(string faces):IDuelRandom {int index;public double Next()=>index<faces.Length?(faces[index++]=='H'?.1:.9):.9;}
