using System.Globalization;

namespace Threadbound.Core.Duel;

public enum CardZone { DRAW_PILE,HAND,SELECTED,RESOLVING,DISCARD_PILE,AVAILABLE,EXHAUSTED }
public sealed class DeckCardDefinition { public string Id {get;set;}=""; public string SkillId {get;set;}=""; }
public sealed class CardInstance { public required string Id {get;init;} public required string SkillId {get;init;} public CardZone State {get;internal set;} public string? SourcePassive {get;init;} public bool ExhaustAfterPlay {get;init;} public bool AutoTake {get;init;} }
public sealed record CardInstanceView(string Id,string SkillId,CardZone State,string? SourcePassive);
public sealed record ReactionWindowView(
    string Window,
    int CardIndex,
    int Exchange,
    string WinnerActor,
    string PlayerCoinId,
    string EnemyCoinId,
    string[] EligiblePlayerPassives);
public sealed record PassiveView(string Id,string Name,string Description,string Icon,int Progress,int Goal,string State,bool Manual,string Activation="Automatic",string ReactionTrigger="Any");
public sealed record FighterV2View(CardInstanceView[] Cards,string[] Selected,PassiveView[] Passives,string Transformation,int PowerModifier,double DamageReduction);
public sealed record CombatV2View(int ActionLimit,int CurrentClash,FighterV2View Player,FighterV2View Enemy,ReactionWindowView? PendingReaction=null);
public sealed class PassiveCondition {
    public string Mode {get;set;}="ALL";
    public string Field {get;set;}="";public string Operator {get;set;}="Eq";public string Value {get;set;}="";
    public List<PassiveCondition> All {get;set;}=[];public List<PassiveCondition> Any {get;set;}=[];
}
public sealed class PassiveAction {
    public string Operation {get;set;}="Shield";public string Target {get;set;}="Self";public double Amount {get;set;}
    public string CardId {get;set;}="";public string Value {get;set;}="";public bool ExhaustAfterPlay {get;set;}
    public string Duration {get;set;}="Clash";
}
public sealed class PassiveDefinition {
    public string Id {get;set;}="";public string Name {get;set;}="";public string Description {get;set;}="";public string Icon {get;set;}="";
    public bool Enabled {get;set;}=true;public List<string> Events {get;set;}=["COIN_HEADS"];public PassiveCondition Condition {get;set;}=new();
    public int Goal {get;set;}=1;public int Increment {get;set;}=1;public bool Repeatable {get;set;}
    public string Activation {get;set;}="Automatic";public string ReactionTrigger {get;set;}="Any";public int Consume {get;set;}=0;public string ConsumeOn {get;set;}="Activation";
    public string Reset {get;set;}="Never";public string Persistence {get;set;}="Battle";public List<PassiveAction> Actions {get;set;}=[];
}
public sealed class PassiveRuntime {public required PassiveDefinition Definition {get;init;}public int Progress {get;internal set;}public bool Available {get;internal set;}public bool Activated {get;internal set;}}
public sealed class FighterV2State {
    public List<CardInstance> Cards {get;}=[];public List<string> Selected {get;}=[];public List<PassiveRuntime> Passives {get;}=[];
    public string Transformation {get;internal set;}="";public string TransformationDuration {get;internal set;}="Battle";public int PowerModifier {get;internal set;}public string PowerDuration {get;internal set;}="Battle";public int PreDamagePowerBonus {get;internal set;}public string PreDamageBonusDuration {get;internal set;}="Clash";public string ProtectionDuration {get;internal set;}="Battle";
    public double DamageReduction {get;internal set;}public string ReductionDuration {get;internal set;}="Clash";public int DefeatProtection {get;internal set;}
}
public sealed record PassiveCombatEvent(string Kind,string Actor,string Target,string Element="",string Face="",string CoinState="",int CoinValue=0,int CoinIndex=0,int Survivors=0,string CardId="",string ClashOutcome="",int Amount=0);
public sealed record PassiveTriggerEvidence(int JournalSequence,string Owner,string PassiveId,PassiveCombatEvent Event,int Before,int Matched,int After,bool Activated);
public sealed record PassiveSavedReward(string Id,string SkillId,bool ExhaustAfterPlay,bool AutoTake);
public sealed record PassiveSavedState(int Progress,bool Available,bool Activated,PassiveSavedReward[]? Rewards=null);
public static class CombatV2Validation {
    public static readonly string[] Events=["COIN_ROLLED","COIN_HEADS","COIN_TAILS","COIN_DESTROYED","COIN_SURVIVED","CLASH_WON","CLASH_LOST","CLASH_TIED","DAMAGE_DEALT","DAMAGE_TAKEN","CARD_PLAYED","TURN_STARTED","TURN_ENDED","CHARACTER_DEFEATED"];
    public static readonly string[] Fields=["Actor","Target","Element","Face","CoinState","CoinValue","CoinIndex","Survivors","CardId","ClashOutcome","Amount","Round","Hp","Sp"];
    public static readonly string[] Operations=["UnlockCard","AddCardToHand","StoreCard","Shield","Sanity","ReduceIncomingDamage","PowerModifier","Transform","PreventDefeat","DestroyOpponentCoin"];
    public static readonly string[] ReactionTriggers=["Any","OnExchangeLost","OnExchangeWon","OnExchangeTie","OnClashWon","OnClashLost"];
    public static void Validate(DuelFighterDef fighter,DuelCatalog catalog){
        void Need(bool ok,string why){if(!ok)throw new InvalidDataException(why);}
        Need(fighter.Deck.Select(c=>c.Id).Distinct().Count()==fighter.Deck.Count,"IDs de instância duplicados no deck.");
        foreach(var c in fighter.Deck)Need(!string.IsNullOrWhiteSpace(c.Id)&&catalog.Skills.Any(s=>s.Id==c.SkillId),"Carta do deck inválida.");
        foreach(var s in catalog.Skills)Need((s.HeadsModifier??s.CoinPower) is >=-100 and <=100&&s.TailsModifier is >=-100 and <=100,"Modificador CARA/COROA inválido.");
        Need(fighter.Passives.Select(p=>p.Id).Distinct().Count()==fighter.Passives.Count,"IDs de passivas duplicados.");
        foreach(var p in fighter.Passives){
            Need(p.Id.Length>0&&p.Name.Length>0&&p.Goal>0&&p.Goal<=1000000&&p.Increment>0,"Passiva: ID, nome, objetivo ou incremento inválido.");
            Need(p.Events.Count>0&&p.Events.All(Events.Contains),"Evento de passiva não suportado.");
            Need(p.Activation is "Automatic" or "Manual" or "ClashReaction" or "PreDamageReaction"&&ReactionTriggers.Contains(p.ReactionTrigger)&&p.Consume>=0&&p.Consume<=p.Goal&&p.ConsumeOn is "Activation" or "CardPlayed" or "Never","Consumo/ativação inválidos.");
            Need(p.Reset is "Never" or "TurnStarted" or "TurnEnded" or "Activation" or "RewardPlayed"&&p.Persistence is "Battle" or "Campaign","Reset/persistência inválidos.");
            void Condition(PassiveCondition c,int depth){Need(c.Mode is "ALL" or "ANY" or "FIELD","Grupo de condição inválido.");Need(c.Mode!="ANY"||c.Any.Count>0,"ANY exige pelo menos uma condição.");Need(depth<16,"Condições aninhadas excessivamente.");Need(c.Field==""||Fields.Contains(c.Field),"Campo de condição não suportado.");Need(c.Operator is "Eq" or "NotEq" or "Gte" or "Lte","Comparação não suportada.");Need(c.All.Count==0||c.Any.Count==0,"Use um grupo ALL ou ANY por nó.");foreach(var child in c.All.Concat(c.Any))Condition(child,depth+1);}
            Condition(p.Condition,0);
            Need(p.Actions.Count>0,"Passiva sem ação executável.");
            foreach(var a in p.Actions){Need(Operations.Contains(a.Operation)&&a.Target is "Self" or "Enemy"&&double.IsFinite(a.Amount),"Ação de passiva não suportada.");Need(a.Duration is "Clash" or "Turn" or "Battle","Duração de efeito inválida.");
                if(a.Operation is "UnlockCard" or "StoreCard" or "AddCardToHand")Need(catalog.Skills.Any(s=>s.Id==a.CardId),"Carta de recompensa ausente.");
                if(a.Operation=="ReduceIncomingDamage")Need(a.Amount is >=0 and <=1,"Redução deve estar entre 0 e 1.");
                if(a.Operation is "Shield" or "PreventDefeat")Need(a.Amount is >=0 and <=10000,"Quantidade inválida.");
                if(a.Operation is "Sanity" or "PowerModifier")Need(a.Amount is >=-100 and <=100,"Modificador inválido.");
                if(a.Operation=="Transform")Need(a.Value.Length>0,"Transformação exige identificador visual.");
            }
        }
    }
}

// Lossless compatibility defaults. No files are rewritten and no extra copies are invented.
public static class CombatV2Catalog {
    public static void Enable(DuelCatalog catalog){
        catalog.Policy="threadbound-v2";
        foreach(var f in new[]{catalog.Player,catalog.Enemy}){
            if(f.Deck.Count==0)f.Deck=f.Skills.Select((s,i)=>new DeckCardDefinition{Id="card-"+(i+1),SkillId=s}).ToList();
            if(f.Passives.Count==0&&f.SpecialSkill is{} special){var sk=catalog.Skill(special);f.Passives.Add(new(){Id="migrated-special",Name=sk.Name,Description="Migração da passiva existente: 7 CARAS; recompensa guardada até haver espaço na mão.",Events=["COIN_HEADS"],Goal=7,Consume=7,ConsumeOn="CardPlayed",Repeatable=true,Actions=[new(){Operation="UnlockCard",CardId=special,ExhaustAfterPlay=true}]});}
        }
        catalog.Validate();
    }
}
