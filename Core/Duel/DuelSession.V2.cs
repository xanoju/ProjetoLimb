namespace Threadbound.Core.Duel;

public sealed partial class DuelSession {
    public bool IsV2=>Catalog.Policy=="threadbound-v2";
    public int ActionLimit=>Math.Min(4,Round);
    public FighterV2State PlayerV2 {get;}=new();public FighterV2State EnemyV2 {get;}=new();
    private int v2CardIndex,rewardSerial;private CardInstance? activePlayerCard,activeEnemyCard;
    private readonly Dictionary<string,List<string>> drawQueues=new(){["player"]=[],["enemy"]=[]};
    private readonly List<(string Kind,string Actor,string Target,string Skill,string Text)> passiveNotices=[];
    private DuelFighter Fighter(string actor)=>actor=="player"?Player:actor=="enemy"?Enemy:throw new ArgumentException("Ator inválido.");
    public FighterV2State V2State(string actor)=>actor=="player"?PlayerV2:actor=="enemy"?EnemyV2:throw new ArgumentException("Ator inválido.");
    public IReadOnlyList<CardInstance> Cards(string actor)=>V2State(actor).Cards;
    public ReactionWindowView? PendingReaction {get;private set;}
    private sealed class V2ResolveCursor{
        public required CardInstance[] PlayerCards {get;init;}
        public required CardInstance[] EnemyCards {get;init;}
        public int PairIndex {get;set;}
        public DuelSkill? PlayerSkill {get;set;}
        public DuelSkill? EnemySkill {get;set;}
        public int ExchangeIndex {get;set;}
        public string LastExchangeWinner {get;set;}="";
        public bool PlayerReactedThisExchange {get;set;}
        public bool EnemyReactedThisExchange {get;set;}
        public bool PlayerReactedPreDamage {get;set;}
        public bool EnemyReactedPreDamage {get;set;}
        public string ClashWinnerActor {get;set;}="";
        public string ClashLoserActor {get;set;}="";
        public DuelSkill? ClashWinnerSkill {get;set;}
        public DuelSkill? ClashLoserSkill {get;set;}
        public string Stage {get;set;}="Pair";
        public bool InteractiveReactions {get;init;}
    }
    private V2ResolveCursor? v2Cursor;
    private string V2ActiveCard(string actor)=>actor=="player"?activePlayerCard?.Id??"":actor=="enemy"?activeEnemyCard?.Id??"":"";
    private CombatV2View V2Snapshot(){
        FighterV2View View(FighterV2State s)=>new(s.Cards.Select(c=>new CardInstanceView(c.Id,c.SkillId,c.State,c.SourcePassive)).ToArray(),s.Selected.ToArray(),s.Passives.Select(p=>new PassiveView(p.Definition.Id,p.Definition.Name,p.Definition.Description,p.Definition.Icon,p.Progress,p.Definition.Goal,p.Available?"AVAILABLE":p.Activated?"ACTIVATED":"LOCKED",p.Definition.Activation=="Manual",p.Definition.Activation,p.Definition.ReactionTrigger)).ToArray(),s.Transformation,s.PowerModifier,s.DamageReduction);
        return new(ActionLimit,v2CardIndex,View(PlayerV2),View(EnemyV2),PendingReaction);
    }
    private void InitializeV2(IReadOnlyDictionary<string,PassiveSavedState>? playerProgress,IReadOnlyDictionary<string,PassiveSavedState>? enemyProgress){
        foreach(string actor in new[]{"player","enemy"}){
            var f=Fighter(actor);var state=V2State(actor);
            var deck=f.Def.Deck.Count>0?f.Def.Deck:f.Def.Skills.Select((id,i)=>new DeckCardDefinition{Id="card-"+(i+1),SkillId=id}).ToList();
            state.Cards.AddRange(deck.Select(c=>new CardInstance{Id=actor+":"+c.Id,SkillId=c.SkillId,State=CardZone.DRAW_PILE}));
            state.Passives.AddRange(f.Def.Passives.Where(p=>p.Enabled).Select(p=>new PassiveRuntime{Definition=p}));
            var queue=drawQueues[actor];queue.AddRange(state.Cards.Select(c=>c.Id));ShuffleV2(queue);Emit("DeckShuffled",actor,text:$"{queue.Count} instâncias embaralhadas pelo Core.");
        }
        if(playerProgress is not null)ImportPassiveProgress("player",playerProgress);if(enemyProgress is not null)ImportPassiveProgress("enemy",enemyProgress);
        BeginV2Turn();
    }
    private double NextV2(){double n=random.Next();if(!double.IsFinite(n)||n<0||n>=1)throw new InvalidOperationException("RNG fora de [0,1).");Draws++;return n;}
    private void ShuffleV2(List<string> cards){for(int i=cards.Count-1;i>0;i--){int j=(int)(NextV2()*(i+1));(cards[i],cards[j])=(cards[j],cards[i]);}}
    public void DrawCards(string actor,int amount){
        var command=PlanningCommand("Draw",actor,amount:amount);
        DrawV2Cards(actor,amount);if(checkpointReady)replayCommands.Add(command);
    }
    private void DrawV2Cards(string actor,int amount){
        if(!IsV2||amount<0)throw new ArgumentException("Compra inválida.");var s=V2State(actor);var queue=drawQueues[actor];
        for(int i=0;i<amount&&s.Cards.Count(c=>c.State is CardZone.HAND or CardZone.SELECTED)<5;i++){
            if(queue.Count==0){var recycled=s.Cards.Where(c=>c.State==CardZone.DISCARD_PILE).ToArray();if(recycled.Length==0)break;foreach(var c in recycled)c.State=CardZone.DRAW_PILE;queue.AddRange(recycled.Select(c=>c.Id));ShuffleV2(queue);Emit("DeckRecycled",actor,text:$"{recycled.Length} cartas do cemitério recicladas; nenhuma em resolução.");}
            string id=queue[0];queue.RemoveAt(0);var card=s.Cards.Single(c=>c.Id==id);if(card.State!=CardZone.DRAW_PILE)throw new InvalidOperationException("Fila de compras corrompida.");card.State=CardZone.HAND;Emit("CardDrawn",actor,skill:card.SkillId,text:id);
        }
    }
    public void SelectCards(string actor,IEnumerable<string> ids){
        if(!IsV2||Phase!="Planning")throw new InvalidOperationException("Seleção fora do planejamento.");var s=V2State(actor);var list=ids.ToArray();
        if(list.Length>ActionLimit||list.Distinct().Count()!=list.Length||(!Fighter(actor).CanAct(Round)&&list.Length>0))throw new ArgumentException("Limite de ações ou seleção inválida.");
        foreach(string id in list)if(!s.Cards.Any(c=>c.Id==id&&c.State is CardZone.HAND or CardZone.SELECTED))throw new ArgumentException("Instância fora da mão: "+id);
        foreach(var c in s.Cards.Where(c=>c.State==CardZone.SELECTED))c.State=CardZone.HAND;s.Selected.Clear();s.Selected.AddRange(list);foreach(var c in s.Cards.Where(c=>list.Contains(c.Id)))c.State=CardZone.SELECTED;
    }
    private void BeginV2Turn(){
        activePlayerCard=activeEnemyCard=null;v2CardIndex=0;playerCoins=[];enemyCoins=[];exchange=playerPower=enemyPower=0;
        foreach(string actor in new[]{"player","enemy"}){
            var s=V2State(actor);s.Selected.Clear();ClearTimedModifiers(s,"Turn");
            foreach(var p in s.Passives.Where(p=>p.Definition.Reset=="TurnStarted"))ResetPassive(p);
            foreach(var card in s.Cards.Where(c=>c.State==CardZone.AVAILABLE&&(c.AutoTake||actor=="enemy")).ToArray()){if(s.Cards.Count(c=>c.State is CardZone.HAND or CardZone.SELECTED)>=6)break;card.State=CardZone.HAND;Emit("RewardTaken",actor,skill:card.SkillId,text:card.Id);}
            DrawV2Cards(actor,5);Bus(new("TURN_STARTED",actor,actor));if(actor=="enemy")foreach(var p in s.Passives.Where(p=>p.Available).ToArray())ExecutePassive(actor,p);
        }
        var enemyPicks=Enemy.CanAct(Round)?EnemyV2.Cards.Where(c=>c.State==CardZone.HAND).OrderByDescending(c=>c.SourcePassive is not null).Take(ActionLimit).Select(c=>c.Id).ToArray():[];SelectCards("enemy",enemyPicks);
        Intent=Catalog.Skill(enemyPicks.Length>0?EnemyV2.Cards.Single(c=>c.Id==enemyPicks[0]).SkillId:Enemy.Def.Skills[0]);IntentReason=$"{EnemyV2.Selected.Count} carta(s) selecionada(s) antes da resolução.";FlushPassiveNotices();Emit("RoundPrepared",text:$"Rodada {Round} · até {ActionLimit} carta(s). {IntentReason}");
    }
    private DuelForecast PreviewV2(string id){_ = Catalog.Skill(id);return new(false,0,0,0,0,0,0,"V2: comparações por moeda; prévia não consome RNG. Consulte poderes de CARA/COROA nos cards.");}
    public IReadOnlyList<DuelEvent> ResolveSelected()=>StartResolveSelected(interactiveReactions:false);
    public IReadOnlyList<DuelEvent> StartResolveSelected(bool interactiveReactions=true){
        if(!IsV2||Phase!="Planning")throw new InvalidOperationException("Rodada indisponível.");
        // Freeze BOTH ordered selections before any rolls or passive actions.
        var pa=PlayerV2.Selected.Select(id=>PlayerV2.Cards.Single(c=>c.Id==id)).ToArray();var ea=EnemyV2.Selected.Select(id=>EnemyV2.Cards.Single(c=>c.Id==id)).ToArray();
        replayCommands.Add(new("Resolve",PlayerCards:pa.Select(c=>c.Id).ToArray(),EnemyCards:ea.Select(c=>c.Id).ToArray()));
        int start=Journal.Count;Phase="Resolving";PendingReaction=null;
        Emit("SelectionsCommitted",text:string.Join(",",pa.Select(c=>c.Id))+" × "+string.Join(",",ea.Select(c=>c.Id)));
        v2Cursor=new(){PlayerCards=pa,EnemyCards=ea,InteractiveReactions=interactiveReactions};
        return AdvanceV2Resolution(start);
    }
    public IReadOnlyList<DuelEvent> ResolveReaction(string? passiveId){
        if(!IsV2||Phase!="Reaction"||v2Cursor is null||PendingReaction is null)throw new InvalidOperationException("Nenhuma janela de reação pendente.");
        int start=Journal.Count;
        replayCommands.Add(new("Reaction","player",passiveId??""));
        if(!string.IsNullOrEmpty(passiveId)){
            if(!PendingReaction.EligiblePlayerPassives.Contains(passiveId))throw new InvalidOperationException("Passiva não elegível nesta janela de reação.");
            var p=PlayerV2.Passives.Single(x=>x.Definition.Id==passiveId);
            if(PendingReaction.Window=="Exchange"){
                v2Cursor.PlayerReactedThisExchange=true;
                var oppCoin=v2Cursor.ExchangeIndex<enemyCoins.Count?enemyCoins[v2Cursor.ExchangeIndex]:null;
                ExecuteReactionPassive("player",p,"Exchange",oppCoin,v2Cursor.EnemySkill!.Id);
            }else{
                v2Cursor.PlayerReactedPreDamage=true;
                ExecuteReactionPassive("player",p,"PreDamage",null,v2Cursor.EnemySkill?.Id??"");
            }
        }
        PendingReaction=null;Phase="Resolving";
        if(v2Cursor.Stage=="AfterExchange"){v2Cursor.ExchangeIndex++;v2Cursor.Stage="Exchange";}
        else if(v2Cursor.Stage=="PreDamage"){v2Cursor.Stage="AfterPreDamage";}
        return AdvanceV2Resolution(start);
    }
    public IReadOnlyList<DuelEvent> ResolveRemainingWithoutReactions(){
        if(!IsV2||Phase!="Reaction")return [];
        int start=Journal.Count;
        while(Phase=="Reaction")ResolveReaction(null);
        return Journal.Skip(start).ToArray();
    }
    private IReadOnlyList<DuelEvent> AdvanceV2Resolution(int start){
        var cur=v2Cursor!;
        while(true){
            if(cur.Stage=="Pair"){
                if(cur.PairIndex>=Math.Max(cur.PlayerCards.Length,cur.EnemyCards.Length)||Player.Hp<=0||Enemy.Hp<=0)break;
                v2CardIndex=cur.PairIndex+1;
                activePlayerCard=cur.PairIndex<cur.PlayerCards.Length?cur.PlayerCards[cur.PairIndex]:null;
                activeEnemyCard=cur.PairIndex<cur.EnemyCards.Length?cur.EnemyCards[cur.PairIndex]:null;
                if(activePlayerCard is{} p&&Player.CanAct(Round))p.State=CardZone.RESOLVING;if(activeEnemyCard is{} e&&Enemy.CanAct(Round))e.State=CardZone.RESOLVING;
                var ps=activePlayerCard is{} pc?Catalog.Skill(pc.SkillId):null;var es=activeEnemyCard is{} ec?Catalog.Skill(ec.SkillId):null;
                cur.PlayerSkill=ps;cur.EnemySkill=es;
                activeSkill=ps?.Id??es?.Id??"";if(es is not null)Intent=es;exchange=playerPower=enemyPower=0;
                playerCoins=ps is null?[]:MakeV2Coins("player",ps,activePlayerCard!);enemyCoins=es is null?[]:MakeV2Coins("enemy",es,activeEnemyCard!);
                Emit("SkillsPrepared","player","enemy",ps?.Id??"",text:$"Clash {v2CardIndex}: {ps?.Name??"sem carta"} × {es?.Name??"sem carta"}");
                bool pact=ps is not null&&Player.CanAct(Round),eact=es is not null&&Enemy.CanAct(Round);
                if(pact)CardPlayed("player",ps!);else if(ps is not null)Emit("CardSkipped","player",skill:ps.Id,text:"Selecionada previamente, mas incapaz de agir.");
                if(eact)CardPlayed("enemy",es!);else if(es is not null)Emit("CardSkipped","enemy",skill:es.Id,text:"Selecionada previamente, mas incapaz de agir.");
                FlushPassiveNotices();
                if(pact&&eact&&ps!.Clashable&&es!.Clashable){
                    Emit("ClashStarted","player","enemy",ps.Id,text:"V2 · moedas correspondentes lançadas uma vez; poder base em cada moeda.");
                    cur.ExchangeIndex=0;cur.Stage="Exchange";
                }else{
                    Emit("Unopposed",text:"Carta sem par, guarda, condição explícita ou incapacidade: resolução sem oposição.");
                    if(pact&&ps!.Kind=="Guard")V2Guard("player",ps,playerCoins);if(eact&&es!.Kind=="Guard")V2Guard("enemy",es,enemyCoins);
                    if(pact&&ps!.Offensive)V2Attack("player",ps,playerCoins,false);if(eact&&es!.Offensive&&Enemy.CanAct(Round)&&Player.Hp>0)V2Attack("enemy",es,enemyCoins,false);
                    foreach(var state in new[]{PlayerV2,EnemyV2})ClearTimedModifiers(state,"Clash");
                    Emit("CardPairEnded",text:$"Clash/carta {v2CardIndex} concluído; próximo par já está selecionado.");
                    cur.PairIndex++;
                }
            }else if(cur.Stage=="Exchange"){
                var ps=cur.PlayerSkill!;var es=cur.EnemySkill!;
                int totalExchanges=Math.Max(playerCoins.Count,enemyCoins.Count);
                if(cur.ExchangeIndex<totalExchanges){
                    exchange=cur.ExchangeIndex+1;Emit("ExchangeStarted",text:$"TROCA {exchange}");
                    var p=cur.ExchangeIndex<playerCoins.Count?playerCoins[cur.ExchangeIndex]:null;var e=cur.ExchangeIndex<enemyCoins.Count?enemyCoins[cur.ExchangeIndex]:null;
                    var pr=p is null?null:RollV2("player",ps,p,"Clash");var er=e is null?null:RollV2("enemy",es,e,"Clash");
                    playerPower=pr?.PowerAfter??0;enemyPower=er?.PowerAfter??0;
                    string winner=p is null||e is null||playerPower==enemyPower?"":playerPower>enemyPower?"player":"enemy";
                    Emit("ExchangeResolved",winner,text:$"{(p is null?"—":playerPower)} × {(e is null?"—":enemyPower)} · "+(p is null||e is null?"moeda sem par preservada":winner==""?"EMPATE · ambas sobrevivem":winner+" vence a comparação"));
                    if(winner!=""){var lost=winner=="player"?e!:p!;lost.Destroyed=true;string actor=winner=="player"?"enemy":"player";Emit("CoinDestroyed",actor,Other(Fighter(actor)).Id,actor=="player"?ps.Id:es.Id,lost.Id,text:$"Moeda {lost.Index} destruída com face e valor preservados.");}
                    void Finish(string actor,DuelSkill sk,DuelCoin? c,DuelRoll? r){if(c is null||r is null)return;CoinBus(actor,sk,c,r,"COIN_ROLLED","PENDING");CoinBus(actor,sk,c,r,r.Heads?"COIN_HEADS":"COIN_TAILS","PENDING");CoinBus(actor,sk,c,r,c.Destroyed?"COIN_DESTROYED":"COIN_SURVIVED",c.Destroyed?"DESTROYED":"SURVIVED");if(!c.Destroyed)Emit("CoinSurvived",actor,Other(Fighter(actor)).Id,sk.Id,c.Id,text:$"Moeda {c.Index} preservada: {r.PowerAfter}");}
                    Finish("player",ps,p,pr);Finish("enemy",es,e,er);FlushPassiveNotices();
                    cur.LastExchangeWinner=winner;cur.PlayerReactedThisExchange=cur.EnemyReactedThisExchange=false;
                    cur.Stage="AfterExchange";
                }else{
                    playerPower=playerCoins.Where(c=>!c.Destroyed).Sum(c=>c.History[^1].PowerAfter);enemyPower=enemyCoins.Where(c=>!c.Destroyed).Sum(c=>c.History[^1].PowerAfter);
                    if(playerPower==enemyPower){
                        Emit("ClashDraw",text:$"Soma final {playerPower} × {enemyPower}: empate, sem ataques.");
                        Bus(new("CLASH_TIED","player","enemy",ps.Affinity,Survivors:playerCoins.Count(c=>!c.Destroyed),CardId:ps.Id,ClashOutcome:"Tied"));
                        Bus(new("CLASH_TIED","enemy","player",es.Affinity,Survivors:enemyCoins.Count(c=>!c.Destroyed),CardId:es.Id,ClashOutcome:"Tied"));
                        FlushPassiveNotices();
                        foreach(var state in new[]{PlayerV2,EnemyV2})ClearTimedModifiers(state,"Clash");
                        Emit("CardPairEnded",text:$"Clash/carta {v2CardIndex} concluído; próximo par já está selecionado.");
                        cur.PairIndex++;cur.Stage="Pair";
                    }else{
                        bool won=playerPower>enemyPower;string wa=won?"player":"enemy",la=won?"enemy":"player";var ws=won?ps:es;var ls=won?es:ps;
                        cur.ClashWinnerActor=wa;cur.ClashLoserActor=la;cur.ClashWinnerSkill=ws;cur.ClashLoserSkill=ls;
                        Emit("ClashWon",wa,la,ws.Id,text:$"Soma sobrevivente: {playerPower} × {enemyPower}; {wa} venceu.");
                        Bus(new("CLASH_WON",wa,la,ws.Affinity,Survivors:(won?playerCoins:enemyCoins).Count(c=>!c.Destroyed),CardId:ws.Id,ClashOutcome:"Won"));
                        Bus(new("CLASH_LOST",la,wa,ls.Affinity,Survivors:(won?enemyCoins:playerCoins).Count(c=>!c.Destroyed),CardId:ls.Id,ClashOutcome:"Lost"));
                        Effects(Fighter(wa),Fighter(la),ws,"OnClashWin");Effects(Fighter(la),Fighter(wa),ls,"OnClashLose");FlushPassiveNotices();
                        cur.PlayerReactedPreDamage=cur.EnemyReactedPreDamage=false;
                        cur.Stage="PreDamage";
                    }
                }
            }else if(cur.Stage=="AfterExchange"){
                var pCoin=cur.ExchangeIndex<playerCoins.Count?playerCoins[cur.ExchangeIndex]:null;
                var eCoin=cur.ExchangeIndex<enemyCoins.Count?enemyCoins[cur.ExchangeIndex]:null;
                if(!cur.EnemyReactedThisExchange){
                    var enemyReaction=EnemyV2.Passives.FirstOrDefault(p=>IsReactionEligible("enemy",p,"Exchange",cur.LastExchangeWinner,pCoin is{Destroyed:false}));
                    if(enemyReaction is not null){cur.EnemyReactedThisExchange=true;ExecuteReactionPassive("enemy",enemyReaction,"Exchange",pCoin,cur.PlayerSkill!.Id);}
                }
                if(cur.InteractiveReactions&&!cur.PlayerReactedThisExchange){
                    var eligible=PlayerV2.Passives.Where(p=>IsReactionEligible("player",p,"Exchange",cur.LastExchangeWinner,eCoin is{Destroyed:false})).Select(p=>p.Definition.Id).ToArray();
                    if(eligible.Length>0){
                        Phase="Reaction";
                        PendingReaction=new("Exchange",v2CardIndex,exchange,cur.LastExchangeWinner,pCoin?.Id??"",eCoin?.Id??"",eligible);
                        return Journal.Skip(start).ToArray();
                    }
                }
                cur.ExchangeIndex++;cur.Stage="Exchange";
            }else if(cur.Stage=="PreDamage"){
                if(!cur.EnemyReactedPreDamage){
                    var enemyReaction=EnemyV2.Passives.FirstOrDefault(p=>IsReactionEligible("enemy",p,"PreDamage",cur.ClashWinnerActor,false));
                    if(enemyReaction is not null){cur.EnemyReactedPreDamage=true;ExecuteReactionPassive("enemy",enemyReaction,"PreDamage",null,cur.PlayerSkill!.Id);}
                }
                if(cur.InteractiveReactions&&!cur.PlayerReactedPreDamage){
                    var eligible=PlayerV2.Passives.Where(p=>IsReactionEligible("player",p,"PreDamage",cur.ClashWinnerActor,false)).Select(p=>p.Definition.Id).ToArray();
                    if(eligible.Length>0){
                        Phase="Reaction";
                        PendingReaction=new("PreDamage",v2CardIndex,exchange,cur.ClashWinnerActor,"","",eligible);
                        return Journal.Skip(start).ToArray();
                    }
                }
                cur.Stage="AfterPreDamage";
            }else if(cur.Stage=="AfterPreDamage"){
                V2Attack(cur.ClashWinnerActor,cur.ClashWinnerSkill!,cur.ClashWinnerActor=="player"?playerCoins:enemyCoins,true);
                foreach(var state in new[]{PlayerV2,EnemyV2})ClearTimedModifiers(state,"Clash");
                Emit("CardPairEnded",text:$"Clash/carta {v2CardIndex} concluído; próximo par já está selecionado.");
                cur.PairIndex++;cur.Stage="Pair";
            }
        }
        v2Cursor=null;PendingReaction=null;
        EndV2Turn();return Journal.Skip(start).ToArray();
    }
    private List<DuelCoin> MakeV2Coins(string actor,DuelSkill skill,CardInstance card){var coins=Enumerable.Range(1,skill.CoinCount).Select(i=>new DuelCoin{Id=$"r{Round}:{card.Id}:c{i}",Index=i,Power=skill.HeadsModifier??skill.CoinPower}).ToList();CoinHistory.AddRange(coins);return coins;}
    private DuelRoll RollV2(string actor,DuelSkill skill,DuelCoin coin,string phase){
        double sample=NextV2();var f=Fighter(actor);bool heads=sample<f.Heads;int mod=heads?skill.HeadsModifier??skill.CoinPower:skill.TailsModifier;int value=skill.BasePower+mod+V2State(actor).PowerModifier;
        var roll=new DuelRoll(Draws,phase,exchange,sample,f.Heads,heads,mod,skill.BasePower,value);coin.History.Add(roll);
        Emit("CoinRolled",actor,Other(f).Id,skill.Id,coin.Id,roll,text:$"Moeda {coin.Index}: {(heads?"CARA":"COROA")} = {skill.BasePower} + {mod} = {value}");return roll;
    }
    private void CoinBus(string actor,DuelSkill sk,DuelCoin coin,DuelRoll roll,string kind,string state){Bus(new(kind,actor,Other(Fighter(actor)).Id,sk.Affinity,roll.Heads?"HEADS":"TAILS",state,roll.PowerAfter,coin.Index,CardId:sk.Id));}
    private void ResolveV2Clash(DuelSkill ps,DuelSkill es){
        Emit("ClashStarted","player","enemy",ps.Id,text:"V2 · moedas correspondentes lançadas uma vez; poder base em cada moeda.");
        for(int i=0;i<Math.Max(playerCoins.Count,enemyCoins.Count);i++){
            exchange=i+1;Emit("ExchangeStarted",text:$"TROCA {exchange}");var p=i<playerCoins.Count?playerCoins[i]:null;var e=i<enemyCoins.Count?enemyCoins[i]:null;
            var pr=p is null?null:RollV2("player",ps,p,"Clash");var er=e is null?null:RollV2("enemy",es,e,"Clash");playerPower=pr?.PowerAfter??0;enemyPower=er?.PowerAfter??0;
            string winner=p is null||e is null||playerPower==enemyPower?"":playerPower>enemyPower?"player":"enemy";
            Emit("ExchangeResolved",winner,text:$"{(p is null?"—":playerPower)} × {(e is null?"—":enemyPower)} · "+(p is null||e is null?"moeda sem par preservada":winner==""?"EMPATE · ambas sobrevivem":winner+" vence a comparação"));
            if(winner!=""){var lost=winner=="player"?e!:p!;lost.Destroyed=true;string actor=winner=="player"?"enemy":"player";Emit("CoinDestroyed",actor,Other(Fighter(actor)).Id,actor=="player"?ps.Id:es.Id,lost.Id,text:$"Moeda {lost.Index} destruída com face e valor preservados.");}
            void Finish(string actor,DuelSkill sk,DuelCoin? c,DuelRoll? r){if(c is null||r is null)return;CoinBus(actor,sk,c,r,"COIN_ROLLED","PENDING");CoinBus(actor,sk,c,r,r.Heads?"COIN_HEADS":"COIN_TAILS","PENDING");CoinBus(actor,sk,c,r,c.Destroyed?"COIN_DESTROYED":"COIN_SURVIVED",c.Destroyed?"DESTROYED":"SURVIVED");if(!c.Destroyed)Emit("CoinSurvived",actor,Other(Fighter(actor)).Id,sk.Id,c.Id,text:$"Moeda {c.Index} preservada: {r.PowerAfter}");}
            Finish("player",ps,p,pr);Finish("enemy",es,e,er);FlushPassiveNotices();
        }
        playerPower=playerCoins.Where(c=>!c.Destroyed).Sum(c=>c.History[^1].PowerAfter);enemyPower=enemyCoins.Where(c=>!c.Destroyed).Sum(c=>c.History[^1].PowerAfter);
        if(playerPower==enemyPower){Emit("ClashDraw",text:$"Soma final {playerPower} × {enemyPower}: empate, sem ataques.");Bus(new("CLASH_TIED","player","enemy",ps.Affinity,Survivors:playerCoins.Count(c=>!c.Destroyed),CardId:ps.Id,ClashOutcome:"Tied"));Bus(new("CLASH_TIED","enemy","player",es.Affinity,Survivors:enemyCoins.Count(c=>!c.Destroyed),CardId:es.Id,ClashOutcome:"Tied"));FlushPassiveNotices();return;}
        bool won=playerPower>enemyPower;string wa=won?"player":"enemy",la=won?"enemy":"player";var ws=won?ps:es;var ls=won?es:ps;
        Emit("ClashWon",wa,la,ws.Id,text:$"Soma sobrevivente: {playerPower} × {enemyPower}; {wa} venceu.");
        Bus(new("CLASH_WON",wa,la,ws.Affinity,Survivors:(won?playerCoins:enemyCoins).Count(c=>!c.Destroyed),CardId:ws.Id,ClashOutcome:"Won"));
        Bus(new("CLASH_LOST",la,wa,ls.Affinity,Survivors:(won?enemyCoins:playerCoins).Count(c=>!c.Destroyed),CardId:ls.Id,ClashOutcome:"Lost"));
        Effects(Fighter(wa),Fighter(la),ws,"OnClashWin");Effects(Fighter(la),Fighter(wa),ls,"OnClashLose");FlushPassiveNotices();V2Attack(wa,ws,won?playerCoins:enemyCoins,true);
    }
    private void V2Guard(string actor,DuelSkill skill,List<DuelCoin> coins){foreach(var c in coins){var r=RollV2(actor,skill,c,"Guard");Fighter(actor).Shield+=Math.Max(0,r.PowerAfter);Emit("Guard",actor,Other(Fighter(actor)).Id,skill.Id,c.Id,text:$"Guarda: +{Math.Max(0,r.PowerAfter)} escudo.");CoinBus(actor,skill,c,r,"COIN_ROLLED","PENDING");CoinBus(actor,skill,c,r,r.Heads?"COIN_HEADS":"COIN_TAILS","PENDING");CoinBus(actor,skill,c,r,"COIN_SURVIVED","SURVIVED");FlushPassiveNotices();}Effects(Fighter(actor),Other(Fighter(actor)),skill,"SkillEnd");Emit("SkillEnded",actor,Other(Fighter(actor)).Id,skill.Id,text:"Guarda concluída.");}
    private void V2Attack(string actor,DuelSkill skill,List<DuelCoin> coins,bool reuse){
        var owner=Fighter(actor);var target=Other(owner);if(!owner.CanAct(Round)||target.Hp==0)return;Emit("AttackStarted",actor,target.Id,skill.Id,text:"Um golpe por moeda sobrevivente; faces e valores do Clash preservados.");
        foreach(var coin in coins.Where(c=>!c.Destroyed)){
            if(target.Hp==0||!owner.CanAct(Round))break;DuelRoll roll;
            if(reuse){int bonus=V2State(actor).PreDamagePowerBonus;roll=coin.History[^1] with{Phase="Attack",PowerAfter=Math.Max(0,coin.History[^1].PowerAfter+bonus)};Emit("CoinAction",actor,target.Id,skill.Id,coin.Id,roll,text:$"Golpe da moeda {coin.Index}: {(roll.Heads?"CARA":"COROA")} · {roll.PowerAfter}; sem novo sorteio.");}
            else roll=RollV2(actor,skill,coin,"Attack");
            var damage=CombatV2Damage(roll.PowerAfter,skill,target,V2State(target.Id).DamageReduction);int before=target.Hp;target.Shield-=damage.Absorbed;target.Hp-=damage.HpLost;
            var ts=V2State(target.Id);if(target.Hp==0&&ts.DefeatProtection>0){ts.DefeatProtection--;target.Hp=1;damage=damage with{HpLost=Math.Max(0,before-1)};}
            Emit("Hit",actor,target.Id,skill.Id,coin.Id,damage:damage,text:$"Moeda {coin.Index} · poder {roll.PowerAfter} → HP −{damage.HpLost} · HP {target.Hp}");
            if(!reuse){CoinBus(actor,skill,coin,roll,"COIN_ROLLED","PENDING");CoinBus(actor,skill,coin,roll,roll.Heads?"COIN_HEADS":"COIN_TAILS","PENDING");CoinBus(actor,skill,coin,roll,"COIN_SURVIVED","SURVIVED");}
            Bus(new("DAMAGE_DEALT",actor,target.Id,skill.Affinity,roll.Heads?"HEADS":"TAILS","SURVIVED",roll.PowerAfter,coin.Index,CardId:skill.Id,Amount:damage.HpLost));Bus(new("DAMAGE_TAKEN",target.Id,actor,skill.Affinity,Amount:damage.HpLost));
            CheckStagger(target,before);Effects(owner,target,skill,"OnHit",coin.Index);Effects(owner,target,skill,roll.Heads?"OnHeadsHit":"OnTailsHit",coin.Index);FlushPassiveNotices();
            if(target.Hp==0){Emit("Defeated",target.Id,actor,text:$"{target.Def.Name} derrotado; ofensiva interrompida imediatamente.");Bus(new("CHARACTER_DEFEATED",target.Id,actor));FlushPassiveNotices();break;}
        }
        if(target.Hp>0)Effects(owner,target,skill,"SkillEnd");Emit("SkillEnded",actor,target.Id,skill.Id,text:"Sequência encerrada.");
    }
    public static DuelDamage CombatV2Damage(int power,DuelSkill skill,DuelFighter defender,double reduction=0){
        double physical=defender.StaggerLevel>0?1.5+.5*defender.StaggerLevel:defender.Def.Physical.GetValueOrDefault(skill.Physical,1),affinity=defender.Def.Affinities.GetValueOrDefault(skill.Affinity,1),level=RulesMath.LevelModifier(skill.OffenseLevel-defender.Def.DefenseLevel);
        double stat=RulesMath.Resistance(physical)+RulesMath.Resistance(affinity)+level+skill.StaticDamageModifier;double raw=Math.Max(0,power)*Math.Max(0,1+stat)*Math.Max(0,1+skill.DynamicDamageModifier)*(1-Math.Clamp(reduction,0,1));int calculated=(int)Math.Floor(raw),absorbed=Math.Min(defender.Shield,calculated),hp=Math.Min(defender.Hp,calculated-absorbed);
        return new(power,skill.OffenseLevel,defender.Def.DefenseLevel,physical,affinity,level,0,stat,skill.DynamicDamageModifier,raw,calculated,absorbed,hp,calculated-absorbed-hp,"threadbound-v2: per-coin; floor(nonnegative raw); no exchange bonus or minimum damage");
    }
    private void CardPlayed(string actor,DuelSkill skill){Emit("CardPlayed",actor,Other(Fighter(actor)).Id,skill.Id,text:"Instância em resolução, seleção previamente comprometida.");var card=actor=="player"?activePlayerCard:activeEnemyCard;Bus(new("CARD_PLAYED",actor,Other(Fighter(actor)).Id,skill.Affinity,CardId:skill.Id));if(card?.SourcePassive is{} id){var p=V2State(actor).Passives.Single(p=>p.Definition.Id==id);if(p.Definition.ConsumeOn=="CardPlayed")p.Progress=Math.Max(0,p.Progress-p.Definition.Consume);if(p.Definition.Reset=="RewardPlayed")ResetPassive(p);else if(p.Definition.Repeatable)p.Activated=false;TryActivate(actor,p);}}
    private static void ClearTimedModifiers(FighterV2State s,string duration){if(s.ReductionDuration==duration)s.DamageReduction=0;if(s.PowerDuration==duration)s.PowerModifier=0;if(s.PreDamageBonusDuration==duration)s.PreDamagePowerBonus=0;if(s.TransformationDuration==duration)s.Transformation="";if(s.ProtectionDuration==duration)s.DefeatProtection=0;}
    private void EndV2Turn(){
        if(Player.Hp>0&&Enemy.Hp>0)foreach(var f in new[]{Player,Enemy})if(f.Burn>0){int before=f.Hp,amount=Math.Min(f.Hp,f.Burn);f.Hp-=amount;f.Burn=0;Emit("Burn",f.Id,f.Id,text:$"Queimadura: {amount} HP.");CheckStagger(f,before);if(f.Hp==0){Emit("Defeated",f.Id);Bus(new("CHARACTER_DEFEATED",f.Id,Other(f).Id));}}
        foreach(string actor in new[]{"player","enemy"}){Bus(new("TURN_ENDED",actor,actor));var s=V2State(actor);foreach(var c in s.Cards.Where(c=>c.State is CardZone.HAND or CardZone.SELECTED or CardZone.RESOLVING)){c.State=c.ExhaustAfterPlay&&c.State==CardZone.RESOLVING?CardZone.EXHAUSTED:Catalog.Skill(c.SkillId).Retain?CardZone.HAND:CardZone.DISCARD_PILE;Emit(c.State==CardZone.HAND?"CardRetained":"CardDiscarded",actor,skill:c.SkillId,text:c.Id);}s.Selected.Clear();foreach(var p in s.Passives.Where(p=>p.Definition.Reset=="TurnEnded"))ResetPassive(p);}
        FlushPassiveNotices();Emit("RoundEnded",text:$"Fim da rodada {Round}.");
        if(Player.Hp==0||Enemy.Hp==0){Phase=Player.Hp==0&&Enemy.Hp==0?"Draw":Enemy.Hp==0?"Won":"Lost";Emit("BattleEnded",text:Phase);}
        else{Round++;Phase="Planning";foreach(var f in new[]{Player,Enemy}){f.Shield=0;if(f.StaggerThroughRound<Round)f.StaggerLevel=0;}BeginV2Turn();}
    }
}
