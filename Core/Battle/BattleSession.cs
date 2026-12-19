namespace Threadbound.Core;

/// <summary>Owned prototype rules. Rendering consumes snapshots and cannot advance this engine.</summary>
public sealed class BattleSession {
    public Database Data { get; }
    public BattleState State { get; }
    public RulesProfile Rules { get; }
    private SeededRandom rng;
    private readonly List<BattleEvent> events=[];
    private readonly Dictionary<string,int> resonance=[];
    private readonly Dictionary<string,ActionPlan> roundPlans=[];
    private int sequence;
    public IReadOnlyList<BattleEvent> Events => events;
    public UnitState Unit(string id) => State.Units.First(x=>x.Id==id);
    public UnitDef Definition(UnitState u) => Data.Unit(u.DefinitionId);
    public bool CanAct(UnitState u) => u.Alive && u.StaggerLevel==0 && u.PanicThroughRound<State.Round;
    public BattleSession(Database data,string encounter,IEnumerable<string> team,uint seed,Dictionary<string,int>? levels=null,Dictionary<Affinity,int>? resources=null,bool deferStart=false) {
        Data=data;Rules=new();rng=new(seed); State=new(){EncounterId=encounter,RngState=rng.State,Resources=resources is null?[]:new(resources)};
        int n=0; foreach(var id in team) State.Units.Add(Create(id,true,n++,levels?.GetValueOrDefault(id)??data.Unit(id).Level));
        if(State.Units.Count is <1 or >3) throw new ArgumentException("Selecione de 1 a 3 agentes");
        SpawnWave(); if(!deferStart)StartRound();
    }
    public BattleSession(Database data,BattleState saved,RulesProfile? rules=null) {
        Data=data;Rules=rules??new();State=System.Text.Json.JsonSerializer.Deserialize<BattleState>(System.Text.Json.JsonSerializer.Serialize(saved,Json.Options),Json.Options)!;
        rng=new(State.RngState);
        if(State.Phase is not (BattlePhase.Planning or BattlePhase.Won or BattlePhase.Lost)) throw new InvalidDataException("Não carregar resolução parcial");
        foreach(var u in State.Units) _=Definition(u);
        if(State.Round<1||State.RngState==0||State.Wave<0||State.Wave>=Data.Encounter(State.EncounterId).Waves.Count||State.Units.Select(u=>u.Id).Distinct().Count()!=State.Units.Count||State.Units.Count(u=>u.Ally) is <1 or >3||State.Resources.Values.Any(v=>v<0))throw new InvalidDataException("Estado de batalha inválido");
        foreach(var u in State.Units){if(u.MaxHp<1||u.Hp<0||u.Hp>u.MaxHp||u.Level is <1 or >100||u.Sanity is <-45 or >45||u.StaggerLevel is <0 or >3||u.Statuses.Values.Any(s=>s.Count<0||s.Potency<0))throw new InvalidDataException("Unidade salva inválida");foreach(var id in u.Hand.Concat(u.Deck))if(!Definition(u).Skills.Contains(id))throw new InvalidDataException("Carta salva inválida");}
        foreach(var p in State.EnemyPlans){if(!State.Units.Any(u=>u.Id==p.ActorId&&!u.Ally)||!State.Units.Any(u=>u.Id==p.TargetId&&u.Ally)||!Definition(Unit(p.ActorId)).Skills.Contains(p.SkillId))throw new InvalidDataException("Intenção salva inválida");}
    }
    private UnitState Create(string id,bool ally,int order,int level) {
        var d=Data.Unit(id);int max=d.MaxHp+(level-d.Level)*8;
        return new(){Id=ally?"a_"+id:$"e{State.Wave}_{order}_{id}",DefinitionId=id,Ally=ally,Order=order,Level=level,Hp=max,MaxHp=max};
    }
    private void SpawnWave() {
        State.Units.RemoveAll(x=>!x.Ally);
        var wave=Data.Encounter(State.EncounterId).Waves[State.Wave];int n=0;
        foreach(var id in wave) State.Units.Add(Create(id,false,n++,Data.Unit(id).Level));
        Emit("WaveStarted","","",$"ONDA {State.Wave+1} · {wave.Count} oponentes");
    }
    public UnitView[] Snapshot() => State.Units.Select(u=>new UnitView(u.Id,u.DefinitionId,u.Ally,u.Hp,u.MaxHp,u.Sanity,u.Speed,u.Shield,u.StaggerLevel,!CanAct(u),string.Join(" · ",u.Statuses.Select(s=>$"{s.Key} {s.Value.Potency}/{s.Value.Count}")))).ToArray();
    private void Emit(string kind,string actor,string target,string text,int amount=0) => events.Add(new(++sequence,State.Round,kind,actor,target,text,amount,Snapshot()));
    private void SyncRng() => State.RngState=rng.State;
    public void StartRound() {
        if(State.Phase is BattlePhase.Won or BattlePhase.Lost) return;
        State.Phase=BattlePhase.Preparing;State.Round++;
        foreach(var u in State.Units.Where(u=>u.Alive)) {
            if(u.StaggerLevel>0 && State.Round>u.StaggerThroughRound) {u.StaggerLevel=0;Emit("StaggerRecovered",u.Id,"",$"{Definition(u).Name} se recompõe");}
            if(u.PanicThroughRound>0 && State.Round>u.PanicThroughRound){u.PanicThroughRound=0;u.Sanity=0;}
            if(Definition(u).HasSanity && u.Sanity<=-45 && u.PanicThroughRound==0)u.PanicThroughRound=State.Round;
            u.Shield=0;
            var d=Definition(u);
            u.Speed=Math.Max(1,rng.Between(d.MinSpeed,d.MaxSpeed)+u.Potency(StatusKind.Haste)-u.Potency(StatusKind.Bind));
            if(u.Ally) FillHand(u);
            if(!u.Ally&&!u.PhaseTwo&&u.Hp*2<=u.MaxHp){u.PhaseTwo=true;Emit("EnemyPhaseChanged",u.Id,"",$"{d.Name} muda de postura",2);}
            foreach(var p in d.Passives.Where(p=>p.Trigger=="RoundStart")) ApplyEffect(p,u,u);
        }
        State.EnemyPlans=[];
        var allies=State.Units.Where(x=>x.Ally&&x.Alive).ToArray();
        foreach(var enemy in State.Units.Where(x=>!x.Ally&&CanAct(x))) {
            var d=Definition(enemy);
            for(int slot=0;slot<d.ActionSlots;slot++) {
                string id=d.Pattern.Count>0?d.Pattern[(State.Round-1+slot+(enemy.PhaseTwo?1:0))%d.Pattern.Count]:d.Skills[(State.Round+slot-1)%d.Skills.Count];
                if(d.Ai=="bulwark"&&enemy.Hp<enemy.MaxHp/3)id=d.Skills.FirstOrDefault(s=>Data.Skill(s).Kind==SkillKind.Guard)??id;
                var target=d.Ai=="hunter"?allies.OrderByDescending(u=>u.Count(StatusKind.Rupture)+u.Count(StatusKind.Sinking)).ThenBy(u=>u.Hp).First():allies[rng.Between(0,allies.Length-1)];
                State.EnemyPlans.Add(new(){Id=$"{enemy.Id}:s{slot}",ActorId=enemy.Id,SkillId=id,TargetId=target.Id});
            }
        }
        State.Phase=BattlePhase.Planning;SyncRng();Emit("RoundStarted","","",$"RODADA {State.Round} · planeje suas ações");
    }
    private void FillHand(UnitState u) {
        while(u.Hand.Count<2) {
            if(u.Deck.Count==0) {
                var attacks=Definition(u).Skills.Select(Data.Skill).Where(s=>s.Kind==SkillKind.Attack).ToList();
                foreach(var s in attacks) for(int i=0;i<Math.Max(1,4-s.Rank);i++)u.Deck.Add(s.Id);
                for(int i=u.Deck.Count-1;i>0;i--){int j=rng.Between(0,i);(u.Deck[i],u.Deck[j])=(u.Deck[j],u.Deck[i]);}
            }
            if(u.Deck.Count==0) throw new InvalidDataException("Unidade aliada sem ataques base");
            u.Hand.Add(u.Deck[0]);u.Deck.RemoveAt(0);
        }
    }
    public List<SkillDef> Available(UnitState u) => u.Hand.Select(Data.Skill).Concat(Definition(u).Skills.Select(Data.Skill).Where(s=>s.Kind!=SkillKind.Attack)).Where(s=>u.Level>=s.RequiredLevel).ToList();
    public bool CanAfford(UnitState u,SkillDef skill) => skill.Kind!=SkillKind.Limit||State.Resources.GetValueOrDefault(skill.Affinity)>=skill.ResourceCost;
    public IReadOnlyList<BattleEvent> ResolveRound(IEnumerable<ActionPlan> submitted) {
        if(State.Phase!=BattlePhase.Planning)throw new InvalidOperationException("Fora de planejamento");
        events.Clear();roundPlans.Clear();resonance.Clear();
        var player=submitted.ToList();
        if(player.Any(a=>!State.Units.Any(u=>u.Id==a.ActorId&&u.Ally&&CanAct(u))))throw new ArgumentException("Ator inválido");
        var budget=new Dictionary<Affinity,int>(State.Resources);
        foreach(var u in State.Units.Where(u=>u.Ally&&CanAct(u))) {
            var a=player.SingleOrDefault(p=>p.ActorId==u.Id)??throw new ArgumentException("Falta ação: "+u.Id);
            var skill=Data.Skill(a.SkillId);
            if(!Available(u).Any(s=>s.Id==skill.Id)||!CanAfford(u,skill))throw new ArgumentException("Habilidade indisponível");
            if(skill.Kind==SkillKind.Limit){budget[skill.Affinity]=budget.GetValueOrDefault(skill.Affinity)-skill.ResourceCost;if(budget[skill.Affinity]<0)throw new ArgumentException("Recursos compartilhados insuficientes");}
            if(!State.Units.Any(x=>x.Id==a.TargetId&&!x.Ally&&x.Alive))throw new ArgumentException("Alvo inválido");
            a.Id=u.Id+":s0";a.Used=false;
        }
        if(player.Select(x=>x.ActorId).Distinct().Count()!=player.Count)throw new ArgumentException("Ações duplicadas");
        var all=player.Concat(State.EnemyPlans).ToList();
        foreach(var a in all){a.Used=false;a.ResourceGranted=false;roundPlans[a.Id]=a;}
        var chain=player.OrderBy(a=>Unit(a.ActorId).Order).ToList();
        var bonuses=RulesMath.Resonance(chain.Select(a=>CanAct(Unit(a.ActorId))?(Affinity?)Data.Skill(a.SkillId).Affinity:null).ToArray());
        for(int i=0;i<chain.Count;i++)resonance[chain[i].Id]=bonuses[i];
        State.Phase=BattlePhase.Resolving;
        foreach(var a in player)Emit("SkillSelected",a.ActorId,a.TargetId,$"{Definition(Unit(a.ActorId)).Name} → {Data.Skill(a.SkillId).Name}");
        foreach(var a in player)Emit("TargetSelected",a.ActorId,a.TargetId,"Alvo: "+Definition(Unit(a.TargetId)).Name);
        var pairs=new Dictionary<string,string>();
        foreach(var a in player.OrderByDescending(a=>Unit(a.ActorId).Speed).ThenBy(a=>Unit(a.ActorId).Order)) {
            var e=State.EnemyPlans.FirstOrDefault(x=>x.Id==a.TargetActionId)??State.EnemyPlans.FirstOrDefault(x=>x.ActorId==a.TargetId);
            if(e is null||pairs.ContainsKey(e.Id)||!Data.Skill(a.SkillId).IsOffensive||!Data.Skill(e.SkillId).IsOffensive)continue;
            if(e.TargetId==a.ActorId || Unit(a.ActorId).Speed>Unit(e.ActorId).Speed) {
                if(e.TargetId!=a.ActorId) {e.TargetId=a.ActorId;Emit("TargetRedirected",a.ActorId,e.ActorId,"Redirecionamento: velocidade superior");}
                pairs[a.Id]=e.Id;pairs[e.Id]=a.Id;
            }
        }
        var done=new HashSet<string>();
        foreach(var a in all.OrderByDescending(a=>Unit(a.ActorId).Speed).ThenBy(a=>Unit(a.ActorId).Ally?0:1).ThenBy(a=>Unit(a.ActorId).Order).ThenBy(a=>a.Id)) {
            if(done.Contains(a.Id))continue;
            var actor=Unit(a.ActorId);var skill=Data.Skill(a.SkillId);
            if(!CanAct(actor)){done.Add(a.Id);Emit("ActionCancelled",a.ActorId,"","Ação cancelada: inativo");continue;}
            if(!skill.IsOffensive)continue; // Defensive skills activate only when attacked.
            if(pairs.TryGetValue(a.Id,out var otherId) && !done.Contains(otherId)&&CanAct(Unit(roundPlans[otherId].ActorId))) {
                var b=roundPlans[otherId];done.Add(a.Id);done.Add(b.Id);Clash(a,b);
            } else {done.Add(a.Id);var target=State.Units.FirstOrDefault(x=>x.Id==a.TargetId&&x.Alive);if(target is not null)Attack(a,target,0);}
            if(!State.Units.Any(x=>x.Ally&&x.Alive)||!State.Units.Any(x=>!x.Ally&&x.Alive))break;
        }
        foreach(var u in State.Units.Where(x=>x.Alive).ToArray()){EndStatuses(u);foreach(var effect in Definition(u).Passives.Where(p=>p.Trigger=="RoundEnd"))ApplyEffect(effect,u,u);}
        foreach(var a in player.Where(x=>x.Used)) {var u=Unit(a.ActorId);if(Data.Skill(a.SkillId).Kind==SkillKind.Attack)u.Hand.Remove(a.SkillId);}
        Emit("RoundFinished","","",$"Fim da rodada {State.Round}");SyncRng();
        if(!State.Units.Any(x=>x.Ally&&x.Alive)){State.Phase=BattlePhase.Lost;Emit("BattleLost","","","A expedição recua. Tente outra formação.");}
        else if(!State.Units.Any(x=>!x.Ally&&x.Alive)) {
            if(State.Wave+1<Data.Encounter(State.EncounterId).Waves.Count){State.Wave++;SpawnWave();State.Phase=BattlePhase.Preparing;StartRound();}
            else{State.Phase=BattlePhase.Won;Emit("BattleWon","","","VITÓRIA · encontro concluído");}
        } else {State.Phase=BattlePhase.Preparing;StartRound();}
        return events.ToArray();
    }
    private int Offense(ActionPlan a) => Math.Max(1,Unit(a.ActorId).Level+Data.Skill(a.SkillId).LevelModifier+resonance.GetValueOrDefault(a.Id));
    private void Use(ActionPlan a,UnitState target) {
        if(a.Used)return;a.Used=true;var u=Unit(a.ActorId);var s=Data.Skill(a.SkillId);
        Emit("BeforeUse",u.Id,target.Id,$"Preparar {s.Name}");
        Effects(s,"BeforeUse",u,target);
        if(s.Kind==SkillKind.Limit){State.Resources[s.Affinity]=Math.Max(0,State.Resources.GetValueOrDefault(s.Affinity)-s.ResourceCost);ChangeSanity(u,-s.SanityCost);}
        else if(s.Kind!=SkillKind.Evade)GrantResource(a);
        Emit("SkillUsed",u.Id,target.Id,$"{Definition(u).Name} usa {s.Name}");Effects(s,"OnUse",u,target);
    }
    private void GrantResource(ActionPlan a) {if(a.ResourceGranted||!Unit(a.ActorId).Ally)return;a.ResourceGranted=true;var s=Data.Skill(a.SkillId);State.Resources[s.Affinity]=State.Resources.GetValueOrDefault(s.Affinity)+1;}
    private sealed class CoinState(CoinDef source,int index) {public CoinDef Def=source;public int Index=index;public bool Destroyed;public bool Cracked;}
    private List<CoinState> Coins(SkillDef s)=>s.Coins.Select((c,i)=>new CoinState(c,i)).ToList();
    private int Roll(UnitState u,SkillDef skill,IEnumerable<CoinState> coins,bool clash,UnitState? target=null) {
        Emit("BeforeRoll",u.Id,target?.Id??"",$"Antes do lançamento · {skill.Name}");Effects(skill,"BeforeRoll",u,target??u);
        int power=skill.BasePower+u.Potency(StatusKind.Power);
        foreach(var c in coins.Where(c=>!c.Destroyed&&(!clash||!c.Cracked))) {
            int value=c.Cracked?Math.Sign(c.Def.Power):c.Def.Power;
            if(u.Count(StatusKind.Paralyze)>0){value=0;Consume(u,StatusKind.Paralyze);}
            bool head=rng.Next()<Heads(u);
            power+=head?value:0;
            Emit("CoinRolled",u.Id,"",$"{(head?"CARA":"COROA")} · moeda {c.Index+1} · poder {power} · chance {Heads(u):P0}",power);
        } return Math.Max(0,power);
    }
    private double Heads(UnitState u) => Definition(u).HasSanity?RulesMath.Heads(u.Sanity):.5;
    private void Clash(ActionPlan a,ActionPlan b) {
        var ua=Unit(a.ActorId);var ub=Unit(b.ActorId);var sa=Data.Skill(a.SkillId);var sb=Data.Skill(b.SkillId);
        Use(a,ub);Use(b,ua);var ca=Coins(sa);var cb=Coins(sb);Emit("ClashStarted",ua.Id,ub.Id,$"CLASH · {sa.Name} × {sb.Name}");
        int exchanges=0;Effects(sa,"ClashStart",ua,ub);Effects(sb,"ClashStart",ub,ua);
        while(ca.Any(c=>!c.Destroyed&&!c.Cracked)&&cb.Any(c=>!c.Destroyed&&!c.Cracked)&&CanAct(ua)&&CanAct(ub)) {
            if(exchanges>=Rules.MaxClashExchanges){Emit("ClashDraw",ua.Id,ub.Id,"Limite de empate: ambas as ações encerradas");return;}
            Bleed(ua);Bleed(ub);if(!ua.Alive||!ub.Alive)break;
            exchanges++;
            int pa=Roll(ua,sa,ca,true,ub)+RulesMath.ClashBonus(Offense(a)-Offense(b));
            int pb=Roll(ub,sb,cb,true,ua)+RulesMath.ClashBonus(Offense(b)-Offense(a));
            if(pa==pb){Emit("ClashRoundResolved",ua.Id,ub.Id,$"Troca {exchanges}: {pa} = {pb} · EMPATE");continue;}
            var loser=pa<pb?ca:cb;var winner=pa<pb?cb:ca;
            var coin=loser.Last(c=>!c.Destroyed&&!c.Cracked);
            if(coin.Def.Unbreakable&&!winner.Any(c=>!c.Destroyed&&c.Def.Excision))coin.Cracked=true;else coin.Destroyed=true;
            Emit("ClashRoundResolved",pa>pb?ua.Id:ub.Id,pa>pb?ub.Id:ua.Id,$"Troca {exchanges}: {pa} × {pb} · {(pa>pb?Definition(ua).Name:Definition(ub).Name)} vence · moeda {(coin.Cracked?"rachada":"removida")}");
        }
        bool aWins=ca.Any(c=>!c.Destroyed&&!c.Cracked)&&CanAct(ua);
        var win=aWins?a:b;var lose=aWins?b:a;var wc=aWins?ca:cb;var lc=aWins?cb:ca;
        var wu=Unit(win.ActorId);var lu=Unit(lose.ActorId);
        if(CanAct(wu)&&lu.Alive){ChangeSanity(wu,Rules.ClashWinSanity);Emit("ClashWon",wu.Id,lu.Id,$"{Definition(wu).Name} vence o confronto",exchanges);Effects(Data.Skill(win.SkillId),"OnClashWin",wu,lu);Attack(win,lu,exchanges,wc);}
        if(CanAct(lu)&&wu.Alive&&lc.Any(c=>c.Cracked&&!c.Destroyed)){Emit("UnbreakableRetaliation",lu.Id,wu.Id,"Retaliação das moedas rachadas");Attack(lose,wu,0,lc.Where(c=>c.Cracked).ToList(),true);}
    }
    private void Attack(ActionPlan a,UnitState target,int clashes,List<CoinState>? coins=null,bool retaliation=false) {
        var u=Unit(a.ActorId);if(!CanAct(u)||!target.Alive)return;
        var s=Data.Skill(a.SkillId);Use(a,target);coins??=Coins(s);
        var defense=roundPlans.Values.FirstOrDefault(p=>p.ActorId==target.Id&&!Data.Skill(p.SkillId).IsOffensive);
        bool evadeFailed=false;
        if(defense is not null&&CanAct(target)&&Data.Skill(defense.SkillId).Kind==SkillKind.Guard&&!defense.Used) {
            Use(defense,u);var guard=Data.Skill(defense.SkillId);int power=guard.BasePower,shield=0;
            foreach(var c in guard.Coins){bool h=rng.Next()<Heads(target);power+=h?c.Power:0;shield+=Math.Max(0,power);Emit("GuardCoin",target.Id,u.Id,$"Guarda: {(h?"cara":"coroa")} · {power}",power);}
            target.Shield+=shield;Emit("ShieldGained",target.Id,"",$"Escudo +{shield}",shield);
        }
        int accumulated=s.BasePower+u.Potency(StatusKind.Power);Effects(s,"BeforeAttack",u,target);
        foreach(var coin in coins.Where(c=>!c.Destroyed)) {
            if(!CanAct(u)||!target.Alive)break;
            Bleed(u);if(!u.Alive)break;
            Emit("CoinStarted",u.Id,target.Id,$"Moeda {coin.Index+1}");
            Effects(s,"CoinStart",u,target);Effects(s,"BeforeRoll",u,target);
            int cp=coin.Cracked?Math.Sign(coin.Def.Power):coin.Def.Power;
            if(u.Count(StatusKind.Paralyze)>0){cp=0;Consume(u,StatusKind.Paralyze);}
            bool head=rng.Next()<Heads(u);accumulated=Math.Max(0,accumulated+(head?cp:0));
            Emit("CoinRolled",u.Id,target.Id,$"{(head?"CARA":"COROA")} · {accumulated} poder · {Heads(u):P0}",accumulated);
            if(defense is not null&&CanAct(target)&&Data.Skill(defense.SkillId).Kind==SkillKind.Evade&&!evadeFailed) {
                Use(defense,u);int dodge=Roll(target,Data.Skill(defense.SkillId),Coins(Data.Skill(defense.SkillId)),false,u);
                if(dodge>=accumulated){GrantResource(defense);Emit("Evaded",target.Id,u.Id,$"ESQUIVA · {dodge} ≥ {accumulated}");Effects(Data.Skill(defense.SkillId),"OnEvade",target,u);continue;}evadeFailed=true;
            }
            bool crit=u.Count(StatusKind.Poise)>0&&rng.Next()<RulesMath.Critical(u.Potency(StatusKind.Poise));
            var td=Definition(target);int defenseLevel=target.Level+td.DefenseModifier;
            if(defense is not null&&defense.Used&&Data.Skill(defense.SkillId).Kind is SkillKind.Guard or SkillKind.Evade)defenseLevel=target.Level+Data.Skill(defense.SkillId).LevelModifier;
            double dynamic=.1*(target.Potency(StatusKind.Vulnerable)-target.Potency(StatusKind.Protection));
            var damage=RulesMath.Damage(accumulated,td.Physical.GetValueOrDefault(s.AttackType,1),td.Resistances.GetValueOrDefault(s.Affinity,1),Offense(a)-defenseLevel,clashes,crit,dynamic,target.StaggerLevel);
            HpDamage(target,damage.Damage,u.Id,crit?"CRÍTICO":"Acerto",true);
            Emit("DamageApplied",u.Id,target.Id,$"{(crit?"CRÍTICO · ":"")}{damage.Damage} dano · estático {damage.Static:+0.00;-0.00;0} / dinâmico {damage.Dynamic:+0.00;-0.00;0}",damage.Damage);
            if(crit)Consume(u,StatusKind.Poise);
            Effects(s,"OnDamage",u,target);
            if(target.Alive)TriggerHitStatuses(target,u);
            Effects(s,"OnHit",u,target);if(head)Effects(s,"OnHeadsHit",u,target);
            if(!target.Alive){ChangeSanity(u,10);Effects(s,"OnKill",u,target);}
        }
        Emit("SkillEnded",u.Id,target.Id,$"{s.Name} concluída");
        Effects(s,"SkillEnd",u,target);
        if(!retaliation&&defense is not null&&!defense.Used&&CanAct(target)&&u.Alive&&Data.Skill(defense.SkillId).Kind==SkillKind.Counter) {
            Use(defense,u);Attack(defense,u,0,null,true);
        }
    }
    public void AddStatus(UnitState u,StatusKind kind,int potency,int count) {
        if(!u.Alive)return;
        if(!u.Statuses.TryGetValue(kind,out var s))u.Statuses[kind]=s=new();
        s.Potency=Math.Clamp(s.Potency+potency,0,99);s.Count=Math.Clamp(s.Count+count,0,kind==StatusKind.Charge?20:99);
        Emit("StatusApplied",u.Id,"",$"{Definition(u).Name}: {kind} {s.Potency}/{s.Count}");
    }
    private void Consume(UnitState u,StatusKind kind,int n=1) {
        if(!u.Statuses.TryGetValue(kind,out var s))return;s.Count=Math.Max(0,s.Count-n);
        if(s.Count==0&&!(kind==StatusKind.Charge&&s.Potency>=2))u.Statuses.Remove(kind);
    }
    private void Bleed(UnitState u) {if(u.Count(StatusKind.Bleed)>0){int p=u.Potency(StatusKind.Bleed);HpDamage(u,p,"","Bleed",false);Consume(u,StatusKind.Bleed);}}
    private void TriggerHitStatuses(UnitState u,UnitState source) {
        if(u.Count(StatusKind.Rupture)>0){HpDamage(u,u.Potency(StatusKind.Rupture),source.Id,"Rupture",false);Consume(u,StatusKind.Rupture);}
        if(u.Count(StatusKind.Sinking)>0){int p=u.Potency(StatusKind.Sinking);if(Definition(u).HasSanity)ChangeSanity(u,-p);else HpDamage(u,Math.Max(1,(int)Math.Floor(p*(1+RulesMath.Resistance(Definition(u).Resistances.GetValueOrDefault(Affinity.Gloom,1))))),source.Id,"Sinking / Gloom",false);Consume(u,StatusKind.Sinking);}
    }
    private void EndStatuses(UnitState u) {
        if(u.Count(StatusKind.Burn)>0){HpDamage(u,u.Potency(StatusKind.Burn),"","Burn",false);Consume(u,StatusKind.Burn);}
        foreach(var k in new[]{StatusKind.Tremor,StatusKind.Poise,StatusKind.Charge,StatusKind.Haste,StatusKind.Bind,StatusKind.Power,StatusKind.Protection,StatusKind.Vulnerable})Consume(u,k);
        u.Statuses.Remove(StatusKind.Paralyze);
    }
    private void Effects(SkillDef s,string trigger,UnitState actor,UnitState target) {foreach(var e in s.Effects.Concat(Definition(actor).Passives).Where(e=>e.Trigger==trigger))ApplyEffect(e,actor,e.Target=="Self"?actor:target);}
    private void ApplyEffect(EffectDef e,UnitState actor,UnitState target) {
        switch(e.Operation) {
            case "Status":AddStatus(target,e.Status,e.Potency,e.Count);break;
            case "Heal":target.Hp=Math.Min(target.MaxHp,target.Hp+e.Potency);Emit("Healed",target.Id,"",$"Recuperou {e.Potency} HP",e.Potency);break;
            case "Sanity":ChangeSanity(target,e.Potency);break;
            case "Burst":if(target.Alive&&target.Count(StatusKind.Tremor)>0){int p=target.Potency(StatusKind.Tremor);int next=Enumerable.Range(0,3).FirstOrDefault(i=>!target.BrokenThresholds.Contains(i),-1);if(next>=0){target.ThresholdBonuses[next]=target.ThresholdBonuses.GetValueOrDefault(next)+p;CheckStagger(target,int.MaxValue,target.Hp);}Emit("TremorBurst",actor.Id,target.Id,$"TREMOR BURST · limiar +{p}",p);}break;
        }
    }
    private void ChangeSanity(UnitState u,int delta) {
        if(!Definition(u).HasSanity)return;
        if(u.PanicThroughRound>=State.Round&&u.PanicThroughRound>0)return;
        int previous=u.Sanity;u.Sanity=Math.Clamp(u.Sanity+delta,-45,45);
        Emit("SanityChanged",u.Id,"",$"SP {previous} → {u.Sanity}",u.Sanity-previous);
    }
    private void HpDamage(UnitState target,int amount,string source,string reason,bool useShield) {
        if(!target.Alive)return;int before=target.Hp;int dealt=Math.Max(0,amount);
        if(useShield){int absorbed=Math.Min(target.Shield,dealt);target.Shield-=absorbed;dealt-=absorbed;}
        target.Hp=Math.Max(0,target.Hp-dealt);
        if(reason is not "Acerto" and not "CRÍTICO")Emit("StatusDamage",source,target.Id,$"{reason}: {dealt} dano",dealt);
        CheckStagger(target,before,target.Hp);
        if(!target.Alive&&!target.DefeatLogged){target.DefeatLogged=true;Emit("UnitDefeated",source,target.Id,$"{Definition(target).Name} foi derrotado");foreach(var u in State.Units.Where(x=>x.Alive&&x.Ally==target.Ally))ChangeSanity(u,-10);}
    }
    private void CheckStagger(UnitState target,int before,int after) {
        if(!target.Alive)return;
        int crossed=0;double[] fractions=[.65,.35,.15];
        for(int i=0;i<fractions.Length;i++){double threshold=target.MaxHp*fractions[i]+target.ThresholdBonuses.GetValueOrDefault(i);if(!target.BrokenThresholds.Contains(i)&&before>threshold&&(Rules.ThresholdEqualityStaggers?after<=threshold:after<threshold)){target.BrokenThresholds.Add(i);crossed++;}}
        if(crossed>0){target.StaggerLevel=Math.Min(3,target.StaggerLevel+crossed);target.StaggerThroughRound=State.Round+1;Emit("UnitStaggered",target.Id,"",$"STAGGER {target.StaggerLevel} · até rodada {target.StaggerThroughRound}",crossed);}
    }
    public BattleState CloneState() {SyncRng();return System.Text.Json.JsonSerializer.Deserialize<BattleState>(System.Text.Json.JsonSerializer.Serialize(State,Json.Options),Json.Options)!;}
    public IReadOnlyList<ActionPlan> AutoPlan() => State.Units.Where(u=>u.Ally&&CanAct(u)).Select(u=>{
        var skill=Available(u).Where(s=>s.IsOffensive&&CanAfford(u,s)).OrderByDescending(s=>s.BasePower+s.Coins.Sum(c=>Math.Max(c.Power,0))+.2*s.Coins.Count).First();
        var enemy=State.EnemyPlans.OrderBy(e=>Unit(e.ActorId).Hp).FirstOrDefault(e=>Unit(e.ActorId).Alive);
        var target=enemy is null?State.Units.First(t=>!t.Ally&&t.Alive).Id:enemy.ActorId;
        return new ActionPlan{ActorId=u.Id,SkillId=skill.Id,TargetId=target,TargetActionId=enemy?.Id??""};
    }).ToArray();
}



