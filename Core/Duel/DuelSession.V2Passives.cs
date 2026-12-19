using System.Globalization;

namespace Threadbound.Core.Duel;
public sealed partial class DuelSession {
    public List<PassiveTriggerEvidence> PassiveLog {get;}=[];
    private bool inPreDamageReaction;
    private static bool IsReactionEligible(string actor,PassiveRuntime p,string window,string winnerActor,bool opponentHasLiveCoin){
        var def=p.Definition;
        if(!def.Enabled||!p.Available)return false;
        if(window=="Exchange"){
            if(def.Activation!="ClashReaction")return false;
            bool triggerOk=def.ReactionTrigger switch{
                "OnExchangeLost"=>winnerActor!=""&&winnerActor!=actor,
                "OnExchangeWon"=>winnerActor==actor,
                "OnExchangeTie"=>winnerActor=="",
                "Any"=>true,
                _=>false
            };
            if(!triggerOk)return false;
            if(def.Actions.Any(a=>a.Operation=="DestroyOpponentCoin")&&!opponentHasLiveCoin)return false;
            return true;
        }
        if(window=="PreDamage"){
            if(def.Activation!="PreDamageReaction")return false;
            return def.ReactionTrigger switch{
                "OnClashWon"=>winnerActor==actor,
                "OnClashLost"=>winnerActor!=""&&winnerActor!=actor,
                "Any"=>true,
                _=>false
            };
        }
        return false;
    }
    private bool Matches(PassiveCondition c,PassiveCombatEvent ev,string owner){
        if(c.Mode=="ANY"&&c.Any.Count==0)return false;
        if(c.All.Count>0&&!c.All.All(x=>Matches(x,ev,owner)))return false;if(c.Any.Count>0&&!c.Any.Any(x=>Matches(x,ev,owner)))return false;if(c.Field=="")return true;
        string Actor(string a)=>a==owner?"Self":a is "player" or "enemy"?"Enemy":a;
        string value=c.Field switch{"Actor"=>Actor(ev.Actor),"Target"=>Actor(ev.Target),"Element"=>ev.Element,"Face"=>ev.Face,"CoinState"=>ev.CoinState,"CoinValue"=>ev.CoinValue.ToString(CultureInfo.InvariantCulture),"CoinIndex"=>ev.CoinIndex.ToString(),"Survivors"=>ev.Survivors.ToString(),"CardId"=>ev.CardId,"ClashOutcome"=>ev.ClashOutcome,"Amount"=>ev.Amount.ToString(),"Round"=>Round.ToString(),"Hp"=>Fighter(owner).Hp.ToString(),"Sp"=>Fighter(owner).Sp.ToString(),_=>throw new InvalidDataException("Campo não implementado.")};
        if(c.Operator is "Eq" or "NotEq")return string.Equals(value,c.Value,StringComparison.OrdinalIgnoreCase)==(c.Operator=="Eq");
        if(!double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out var a)||!double.TryParse(c.Value,NumberStyles.Float,CultureInfo.InvariantCulture,out var b))return false;return c.Operator=="Gte"?a>=b:a<=b;
    }
    private void Bus(PassiveCombatEvent ev){
        foreach(string actor in new[]{"player","enemy"})foreach(var p in V2State(actor).Passives){var def=p.Definition;
            // Each rule owns its event subscription. Ownership is a default filter,
            // overridable explicitly through an Actor condition.
            bool ActorCondition(PassiveCondition c)=>c.Field=="Actor"||c.All.Any(ActorCondition)||c.Any.Any(ActorCondition);
            if(!def.Events.Contains(ev.Kind)||!ActorCondition(def.Condition)&&ev.Actor!=actor||!Matches(def.Condition,ev,actor)||p.Activated&&!def.Repeatable)continue;
            int before=p.Progress;p.Progress=checked(Math.Min(1000000,p.Progress+def.Increment));int matched=p.Progress;passiveNotices.Add(("PassiveProgress",actor,"",def.Id,$"{def.Name}: {p.Progress}/{def.Goal} · {ev.Kind} · face {ev.Face} · estado {ev.CoinState}"));TryActivate(actor,p);PassiveLog.Add(new(Journal.Count,actor,def.Id,ev,before,matched,p.Progress,p.Activated));
        }
    }
    private static void ResetPassive(PassiveRuntime p){p.Progress=0;p.Available=false;p.Activated=false;}
    private void TryActivate(string actor,PassiveRuntime p){
        if(p.Progress<p.Definition.Goal||p.Activated)return;p.Available=true;
        if(p.Definition.Activation=="Automatic")ExecutePassive(actor,p);
    }
    public void ActivatePassive(string actor,string id){if(!IsV2||Phase!="Planning")throw new InvalidOperationException("Passiva manual somente no planejamento.");var p=V2State(actor).Passives.Single(p=>p.Definition.Id==id);if(p.Definition.Activation!="Manual")throw new InvalidOperationException("Passiva de reação só pode ser ativada na janela de combate.");if(!p.Available)throw new InvalidOperationException("Passiva bloqueada.");var command=PlanningCommand("Passive",actor,id);ExecutePassive(actor,p);replayCommands.Add(command);FlushPassiveNotices();}
    private void ExecuteReactionPassive(string actor,PassiveRuntime p,string window,DuelCoin? opponentCoin,string opponentSkillId){
        string oppActor=Other(Fighter(actor)).Id;
        bool destroysCoin=window=="Exchange"&&opponentCoin is{Destroyed:false}&&p.Definition.Actions.Any(a=>a.Operation=="DestroyOpponentCoin");
        Emit(window=="Exchange"?"ClashReaction":"PreDamageReaction",actor,oppActor,p.Definition.Id,destroysCoin?opponentCoin!.Id:"",text:$"{p.Definition.Name}: reação ativada.");
        bool prevPre=inPreDamageReaction;
        inPreDamageReaction=window=="PreDamage";
        try{ExecutePassive(actor,p);}
        finally{inPreDamageReaction=prevPre;}
        FlushPassiveNotices();
        if(destroysCoin){
            opponentCoin!.Destroyed=true;
            playerPower=playerCoins.Where(c=>!c.Destroyed).Sum(c=>c.History.LastOrDefault()?.PowerAfter??0);
            enemyPower=enemyCoins.Where(c=>!c.Destroyed).Sum(c=>c.History.LastOrDefault()?.PowerAfter??0);
            Emit("CoinDestroyed",oppActor,actor,opponentSkillId,opponentCoin.Id,text:$"Moeda {opponentCoin.Index} destruída pela reação {p.Definition.Name}.");
            if(opponentCoin.History.Count>0)CoinBus(oppActor,Catalog.Skill(opponentSkillId),opponentCoin,opponentCoin.History[^1],"COIN_DESTROYED","DESTROYED");
            FlushPassiveNotices();
        }
    }
    private void ExecutePassive(string actor,PassiveRuntime p){
        p.Available=false;p.Activated=true;var def=p.Definition;
        foreach(var action in def.Actions){string target=action.Target=="Self"?actor:Other(Fighter(actor)).Id;var f=Fighter(target);var s=V2State(target);
            switch(action.Operation){
                case "UnlockCard":case "StoreCard":case "AddCardToHand":
                    var zone=action.Operation=="AddCardToHand"&&s.Cards.Count(c=>c.State is CardZone.HAND or CardZone.SELECTED or CardZone.RESOLVING)<6?CardZone.HAND:CardZone.AVAILABLE;
                    s.Cards.Add(new(){Id=UniqueRewardId(target),SkillId=action.CardId,State=zone,SourcePassive=target==actor?def.Id:null,ExhaustAfterPlay=action.ExhaustAfterPlay,AutoTake=action.Operation=="AddCardToHand"});break;
                case "Shield":f.Shield=Math.Max(0,f.Shield+(int)action.Amount);break;
                case "Sanity":f.Sp=Math.Clamp(f.Sp+(int)action.Amount,-45,45);break;
                case "ReduceIncomingDamage":s.DamageReduction=Math.Clamp(action.Amount,0,1);s.ReductionDuration=action.Duration;break;
                case "PowerModifier":s.PowerModifier=(int)action.Amount;s.PowerDuration=action.Duration;if(inPreDamageReaction){s.PreDamagePowerBonus=(int)action.Amount;s.PreDamageBonusDuration=action.Duration;}break;
                case "Transform":s.Transformation=action.Value;s.TransformationDuration=action.Duration;break;
                case "PreventDefeat":s.DefeatProtection+=(int)action.Amount;s.ProtectionDuration=action.Duration;break;
                case "DestroyOpponentCoin":break;
                default:throw new InvalidDataException("Ação não suportada: "+action.Operation);
            }
        }
        passiveNotices.Add(("PassiveActivated",actor,Other(Fighter(actor)).Id,def.Id,$"{def.Name}: ativada · "+string.Join(", ",def.Actions.Select(a=>a.Operation))));
        if(def.ConsumeOn=="Activation")p.Progress=Math.Max(0,p.Progress-def.Consume);
        if(def.Reset=="Activation")p.Progress=0;
        if(def.Repeatable&&def.ConsumeOn!="CardPlayed"){p.Activated=false;p.Available=false;}
    }
    private string UniqueRewardId(string actor){string id;do{id=$"{actor}:reward-{++rewardSerial}";}while(V2State(actor).Cards.Any(c=>c.Id==id));return id;}
    public void TakeAvailableCard(string actor,string instanceId){
        if(!IsV2||Phase!="Planning")throw new InvalidOperationException("Recompensa somente no planejamento.");var s=V2State(actor);if(s.Cards.Count(c=>c.State is CardZone.HAND or CardZone.SELECTED)>=6)throw new InvalidOperationException("Os seis espaços estão ocupados: a recompensa permanece guardada.");var c=s.Cards.Single(c=>c.Id==instanceId&&c.State==CardZone.AVAILABLE);var command=PlanningCommand("Reward",actor,instanceId);c.State=CardZone.HAND;replayCommands.Add(command);Emit("RewardTaken",actor,skill:c.SkillId,text:c.Id);
    }
    private void FlushPassiveNotices(){foreach(var notice in passiveNotices)Emit(notice.Kind,notice.Actor,notice.Target,notice.Skill,text:notice.Text);passiveNotices.Clear();}
    public Dictionary<string,PassiveSavedState> ExportPassiveProgress(string actor)=>V2State(actor).Passives.Where(p=>p.Definition.Persistence=="Campaign").ToDictionary(p=>p.Definition.Id,p=>new PassiveSavedState(p.Progress,p.Available,p.Activated,V2State(actor).Cards.Where(c=>c.SourcePassive==p.Definition.Id&&c.State is CardZone.AVAILABLE or CardZone.HAND or CardZone.SELECTED).Select(c=>new PassiveSavedReward(c.Id,c.SkillId,c.ExhaustAfterPlay,c.AutoTake)).ToArray()));
    public void ImportPassiveProgress(string actor,IReadOnlyDictionary<string,PassiveSavedState> saved){
        if(!IsV2||Phase!="Planning"||Round!=1||CoinHistory.Count!=0)throw new InvalidOperationException("Carregamento de progresso somente antes do combate.");
        var command=checkpointReady?PlanningCommand("Import",actor,progress:CopyState(saved.ToDictionary(x=>x.Key,x=>x.Value))):null;
        foreach(var p in V2State(actor).Passives.Where(p=>p.Definition.Persistence=="Campaign"))if(saved.TryGetValue(p.Definition.Id,out var v)){if(v.Progress<0||v.Progress>1000000)throw new InvalidDataException("Contador salvo inválido.");p.Progress=v.Progress;p.Available=v.Available;p.Activated=v.Activated;foreach(var reward in v.Rewards??[]){if(!Catalog.Skills.Any(s=>s.Id==reward.SkillId)||V2State(actor).Cards.Any(c=>c.Id==reward.Id))throw new InvalidDataException("Recompensa persistida inválida/duplicada.");V2State(actor).Cards.Add(new(){Id=reward.Id,SkillId=reward.SkillId,State=CardZone.AVAILABLE,SourcePassive=p.Definition.Id,ExhaustAfterPlay=reward.ExhaustAfterPlay,AutoTake=reward.AutoTake});if(int.TryParse(reward.Id.Split("reward-").Last(),out int serial))rewardSerial=Math.Max(rewardSerial,serial);}}
        if(command is not null)replayCommands.Add(command);
    }
}
