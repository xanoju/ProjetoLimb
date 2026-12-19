namespace Threadbound.Core.Duel;

public sealed partial class DuelSession {
    public DuelCatalog Catalog { get; }
    public uint Seed { get; }
    public DuelFighter Player { get; }
    public DuelFighter Enemy { get; }
    public int Round { get; private set; } = 1;
    public string Phase { get; private set; } = "Planning";
    public DuelSkill Intent { get; private set; }
    public string IntentReason { get; private set; } = "";
    public List<DuelEvent> Journal { get; } = [];
    public List<DuelCoin> CoinHistory { get; } = [];
    public int Draws { get; private set; }
    private readonly IDuelRandom random;
    private List<DuelCoin> playerCoins = [], enemyCoins = [];
    private string activeSkill = "";
    private int exchange, playerPower, enemyPower;
    public DuelSession(DuelCatalog catalog, uint seed, IDuelRandom? random = null, IReadOnlyDictionary<string,PassiveSavedState>? playerProgress = null, IReadOnlyDictionary<string,PassiveSavedState>? enemyProgress = null, DuelContinuation? continuation = null) {
        catalog.Validate(); Catalog = catalog; Seed = seed; this.random = random ?? new DuelRandom(seed);
        Player = Create("player", catalog.Player); Enemy = Create("enemy", catalog.Enemy);
        initialContinuation=continuation;
        initialPlayerProgress=playerProgress is null?null:CopyState(playerProgress.ToDictionary(x=>x.Key,x=>x.Value));
        initialEnemyProgress=enemyProgress is null?null:CopyState(enemyProgress.ToDictionary(x=>x.Key,x=>x.Value));
        if(continuation is not null){
            if(continuation.Hp<1||continuation.Hp>Player.Def.MaxHp||continuation.Sanity is <-45 or >45)throw new InvalidDataException("Estado inicial de campanha inválido.");
            Player.Hp=continuation.Hp;Player.Sp=continuation.Sanity;
        }
        Intent = ChooseIntent();
        if(IsV2)InitializeV2(playerProgress,enemyProgress);else Emit("RoundPrepared", text: $"Rodada 1. {IntentReason}");
        checkpointReady=true;
    }
    private static DuelFighter Create(string id, DuelFighterDef def) => new() { Id = id, Def = def, Hp = def.MaxHp, Sp = def.Sanity };
    public DuelSnapshot Snapshot() {
        DuelFighterView View(DuelFighter f) => new(f.Id, f.Def.Name, f.Hp, f.Def.MaxHp, f.Sp, f.Shield, f.Burn, f.StaggerLevel, f.CanAct(Round), f.Heads, f.SpecialCharges);
        return new(Round, Phase, View(Player), View(Enemy),IsV2?V2Snapshot():null);
    }
    public DuelForecast Preview(string skillId) {
        if(IsV2)return PreviewV2(skillId);
        var skill = PlayerSkill(skillId);
        if (!Player.CanAct(Round) || !Enemy.CanAct(Round)) return new(false, 0, 0, 0, 0, 0, 0,
            !Player.CanAct(Round) ? "Você está incapacitado: não pode executar a carta nesta rodada." : "O adversário está incapacitado: ataque sem oposição.");
        if (!skill.Clashable || !Intent.Clashable) return new(false, 0, 0, 0, 0, 0, 0,
            Intent.Kind == "Guard" ? "Guarda: ataque sem Clash, com absorção por escudo." : "Regra Unclashable ou resposta não ofensiva: sem Clash.");
        return DuelMath.Forecast(skill, Player.Heads, Intent, Enemy.Heads, Catalog.MaxExchanges);
    }
    private DuelSkill PlayerSkill(string id) => (Player.Def.Skills.Contains(id) || id == Player.Def.SpecialSkill && Player.SpecialCharges >= 7) ? Catalog.Skill(id) : throw new ArgumentException("Carta não pertence ao jogador.");
    private DuelSkill ChooseIntent() {
        if (Enemy.Def.SpecialSkill is {} special && Enemy.SpecialCharges >= 7 && Enemy.CanAct(Round)) { IntentReason="Sete caras acumuladas: especial do Cavaleiro Negro!"; return Catalog.Skill(special); }
        int index = (Round - 1) % Enemy.Def.Skills.Count;
        if (Enemy.Hp * 100 < Enemy.Def.MaxHp * 40 && Round % 2 == 0) index = Math.Min(2,Enemy.Def.Skills.Count-1);
        var chosen = Catalog.Skill(Enemy.Def.Skills[index]);
        IntentReason = chosen.Kind == "Guard" ? "O Cavaleiro Negro protege a abertura; a guarda não inicia Clash." : $"O Cavaleiro Negro prepara {chosen.Name}: {chosen.BasePower} {(chosen.CoinPower >= 0 ? "+" : "−")}{Math.Abs(chosen.CoinPower)} × {chosen.CoinCount}.";
        if (!Enemy.CanAct(Round)) IntentReason = "O Cavaleiro Negro está em Stagger e não pode agir.";
        return chosen;
    }
    public IReadOnlyList<DuelEvent> Resolve(string skillId) {
        if(IsV2){if(!Player.CanAct(Round)){SelectCards("player",[]);return ResolveSelected();}var card=Cards("player").FirstOrDefault(c=>c.SkillId==skillId&&c.State==CardZone.HAND)??throw new ArgumentException("Carta não está na mão.");SelectCards("player",[card.Id]);return ResolveSelected();}
        if (Phase != "Planning") throw new InvalidOperationException("Duelo encerrado ou rodada em resolução.");
        var skill = PlayerSkill(skillId);
        // Capture the non-clash explanation while the selected special is still
        // eligible. Charging its cost below must not invalidate this round's pick.
        string unopposedReason = !Player.CanAct(Round) || !Enemy.CanAct(Round) || !skill.Clashable || !Intent.Clashable
            ? Preview(skillId).Reason : "";
        int start = Journal.Count; Phase = "Resolving"; exchange = playerPower = enemyPower = 0;
        if (skill.Id == Player.Def.SpecialSkill && Player.CanAct(Round)) Player.SpecialCharges -= 7;
        if (Intent.Id == Enemy.Def.SpecialSkill && Enemy.CanAct(Round)) Enemy.SpecialCharges -= 7;
        activeSkill = skill.Id; playerCoins = MakeCoins(Player, skill); enemyCoins = MakeCoins(Enemy, Intent);
        Emit("SkillsPrepared", "player", "enemy", skill.Id, text: $"{skill.Name} × {Intent.Name}");
        bool p = Player.CanAct(Round), e = Enemy.CanAct(Round);
        if (p && e && skill.Clashable && Intent.Clashable) ResolveClash(skill);
        else {
            Emit("Unopposed", text: unopposedReason);
            // Independent 1v1 policy: a guard activates before the incoming attack.
            if (p && skill.Kind == "Guard") Guard(Player, Enemy, skill, Intent, playerCoins);
            if (e && Intent.Kind == "Guard") Guard(Enemy, Player, Intent, skill, enemyCoins);
            if (p && skill.Offensive) Attack(Player, Enemy, skill, playerCoins, 0);
            if (e && Enemy.CanAct(Round) && Player.Hp > 0 && Intent.Offensive) Attack(Enemy, Player, Intent, enemyCoins, 0);
        }
        if (Player.Hp > 0 && Enemy.Hp > 0) {
            // Simultaneous end-of-round burn, including double knockout, is our explicit laboratory policy.
            foreach (var f in new[] { Player, Enemy }) {
                if (f.Burn <= 0) continue;
                int amount = Math.Min(f.Hp, f.Burn), before = f.Hp; f.Hp -= amount; f.Burn = 0;
                Emit("Burn", f.Id, f.Id, text: $"Queimadura: {amount} HP (ignora escudo). Potência consumida neste perfil.");
                CheckStagger(f, before);
            }
        }
        Emit("RoundEnded", text: $"Fim da rodada {Round}.");
        if (Player.Hp == 0 || Enemy.Hp == 0) {
            Phase = Player.Hp == 0 && Enemy.Hp == 0 ? "Draw" : Enemy.Hp == 0 ? "Won" : "Lost";
            Emit("BattleEnded", text: Phase == "Won" ? "VITÓRIA" : Phase == "Lost" ? "DERROTA" : "EMPATE");
        } else {
            Round++; Phase = "Planning";
            foreach (var f in new[] { Player, Enemy }) {
                f.Shield = 0;
                if (f.StaggerThroughRound < Round) f.StaggerLevel = 0;
            }
            Intent = ChooseIntent(); playerCoins = []; enemyCoins = []; exchange = playerPower = enemyPower = 0;
            Emit("RoundPrepared", text: $"Rodada {Round}. {IntentReason}");
        }
        return Journal.Skip(start).ToArray();
    }
    private List<DuelCoin> MakeCoins(DuelFighter f, DuelSkill s) {
        var coins = Enumerable.Range(1, s.CoinCount).Select(i => new DuelCoin { Id = $"r{Round}:{f.Id}:{s.Id}:c{i}", Index = i, Power = s.CoinPower }).ToList();
        CoinHistory.AddRange(coins); return coins;
    }
    private DuelRoll Roll(DuelFighter fighter, DuelSkill skill, DuelCoin coin, string phase, int before) {
        double sample = random.Next();
        if (!double.IsFinite(sample) || sample < 0 || sample >= 1) throw new InvalidOperationException("RNG fora de [0,1).");
        bool heads = sample < fighter.Heads;
        var roll = new DuelRoll(++Draws, phase, exchange, sample, fighter.Heads, heads, heads ? coin.Power : 0, before, before + (heads ? coin.Power : 0));
        if (heads && fighter.Def.SpecialSkill is not null) fighter.SpecialCharges++;
        coin.History.Add(roll);
        Emit("CoinRolled", fighter.Id, Other(fighter).Id, skill.Id, coin.Id, roll,
            text: $"Moeda {coin.Index}: {(heads ? "CARA" : "COROA")} · {before} {(roll.Contribution < 0 ? "−" : "+")} {Math.Abs(roll.Contribution)} = {roll.PowerAfter}");
        return roll;
    }
    private DuelFighter Other(DuelFighter f) => f == Player ? Enemy : Player;
    private int ClashRoll(DuelFighter fighter, DuelSkill skill, DuelSkill opposing, List<DuelCoin> coins) {
        int power = skill.BasePower + skill.FinalPowerModifier + DuelMath.ClashBonus(skill, opposing);
        foreach (var coin in coins.Where(c => !c.Destroyed)) power = Roll(fighter, skill, coin, "Clash", power).PowerAfter;
        return Math.Max(0, power);
    }
    private void ResolveClash(DuelSkill skill) {
        Emit("ClashStarted", "player", "enemy", skill.Id, text: "CLASH · os dois lados disputam com suas moedas restantes.");
        while (playerCoins.Any(c => !c.Destroyed) && enemyCoins.Any(c => !c.Destroyed) && exchange < Catalog.MaxExchanges) {
            exchange++; playerPower = enemyPower = 0;
            Emit("ExchangeStarted", text: $"TROCA {exchange}");
            playerPower = ClashRoll(Player, skill, Intent, playerCoins);
            enemyPower = ClashRoll(Enemy, Intent, skill, enemyCoins);
            string winner = playerPower == enemyPower ? "" : playerPower > enemyPower ? "player" : "enemy";
            Emit("ExchangeResolved", winner, text: $"{playerPower} × {enemyPower} · {(winner == "" ? "EMPATE: nenhuma moeda destruída" : winner == "player" ? "PALADINO VENCE A TROCA" : "CAVALEIRO NEGRO VENCE A TROCA")}");
            if (winner == "") continue;
            var lost = winner == "player" ? enemyCoins : playerCoins;
            var coin = lost.Last(c => !c.Destroyed); coin.Destroyed = true;
            Emit("CoinDestroyed", winner == "player" ? "enemy" : "player", coin: coin.Id, text: $"Moeda {coin.Index} destruída. As sobreviventes serão relançadas.");
        }
        if (playerCoins.All(c => c.Destroyed) || enemyCoins.All(c => c.Destroyed)) {
            bool playerWon = enemyCoins.All(c => c.Destroyed);
            var winner = playerWon ? Player : Enemy; var loser = Other(winner);
            var winnerSkill = playerWon ? skill : Intent; var loserSkill = playerWon ? Intent : skill;
            Emit("ClashWon", winner.Id, loser.Id, winnerSkill.Id, text: $"{winner.Def.Name} venceu o Clash em {exchange} trocas.");
            ChangeSanity(winner, 10 + 2 * (exchange - 1), "Vitória de Clash: perfil de laboratório 10 + 2×(trocas−1).");
            Effects(winner, loser, winnerSkill, "OnClashWin"); Effects(loser, winner, loserSkill, "OnClashLose");
            Attack(winner, loser, winnerSkill, playerWon ? playerCoins : enemyCoins, exchange);
        } else Emit("ClashDraw", text: $"Limite de {Catalog.MaxExchanges} trocas: empate técnico do laboratório, sem ataque.");
    }
    private void Guard(DuelFighter owner, DuelFighter target, DuelSkill skill, DuelSkill incoming, List<DuelCoin> coins) {
        int power = skill.BasePower + skill.FinalPowerModifier + RulesMath.ClashBonus(owner.Def.DefenseLevel - incoming.OffenseLevel);
        foreach (var coin in coins) {
            power = Roll(owner, skill, coin, "Guard", power).PowerAfter;
            owner.Shield += Math.Max(0, power);
            Emit("Guard", owner.Id, target.Id, skill.Id, text: $"GUARDA · escudo {owner.Shield}. Sem Clash.");
        }
        Effects(owner, target, skill, "SkillEnd");
    }
    private void Attack(DuelFighter owner, DuelFighter target, DuelSkill skill, List<DuelCoin> coins, int exchanges) {
        if (!owner.CanAct(Round) || target.Hp == 0) return;
        Emit("AttackStarted", owner.Id, target.Id, skill.Id, text: "ATAQUE · novos lançamentos, poder acumulado entre golpes.");
        int power = skill.BasePower + skill.FinalPowerModifier;
        foreach (var coin in coins.Where(c => !c.Destroyed)) {
            if (!owner.CanAct(Round) || target.Hp == 0) break;
            var roll = Roll(owner, skill, coin, "Attack", power); power = roll.PowerAfter;
            var damage = DuelMath.Damage(Math.Max(0, power), skill, target, exchanges);
            int before = target.Hp; target.Shield -= damage.Absorbed; target.Hp -= damage.HpLost;
            Emit("Hit", owner.Id, target.Id, skill.Id, coin.Id, damage: damage,
                text: $"Poder {damage.AttackPower} → dano {damage.Calculated} · escudo {damage.Absorbed} · HP −{damage.HpLost}" + (damage.Overkill > 0 ? $" · excedente {damage.Overkill}" : ""));
            CheckStagger(target, before);
            Effects(owner, target, skill, "OnHit", coin.Index);
            Effects(owner, target, skill, roll.Heads ? "OnHeadsHit" : "OnTailsHit", coin.Index);
            if (target.Hp == 0) Emit("Defeated", target.Id, text: $"{target.Def.Name} foi derrotado.");
        }
        Effects(owner, target, skill, "SkillEnd");
        Emit("SkillEnded", owner.Id, target.Id, skill.Id, text: "Sequência de ataque encerrada.");
    }
    private void CheckStagger(DuelFighter f, int before) {
        if (f.Hp <= 0) return;
        foreach (int threshold in f.Def.StaggerThresholds.OrderDescending()) {
            if (f.UsedThresholds.Contains(threshold) || before <= threshold || f.Hp > threshold) continue;
            f.UsedThresholds.Add(threshold); f.StaggerLevel = Math.Min(3, f.StaggerLevel + 1); f.StaggerThroughRound = Round + 1;
            Emit("Staggered", f.Id, text: $"STAGGER {f.StaggerLevel} · limiar {threshold}; sem ação até o fim da rodada {Round + 1}.");
        }
    }
    private void Effects(DuelFighter owner, DuelFighter other, DuelSkill skill, string trigger, int? coin = null) {
        foreach (var effect in skill.Effects.Where(e => e.Trigger == trigger && (e.Coin is null || e.Coin == coin))) {
            var target = effect.Target == "Self" ? owner : other;
            if (target.Hp <= 0) continue;
            if (effect.Operation == "Sanity") ChangeSanity(target, effect.Amount, $"{skill.Name} · {trigger}");
            else {
                if (effect.Operation == "Shield") target.Shield += effect.Amount;
                if (effect.Operation == "Burn") target.Burn += effect.Amount;
                Emit("Effect", owner.Id, target.Id, skill.Id, text: $"{trigger} · {target.Def.Name}: {effect.Operation} +{effect.Amount}");
            }
        }
    }
    private void ChangeSanity(DuelFighter f, int delta, string reason) {
        int before = f.Sp; f.Sp = Math.Clamp(f.Sp + delta, -45, 45);
        Emit("SanityChanged", f.Id, text: $"SP {before} → {f.Sp}. {reason}");
    }
    private void Emit(string kind, string actor = "", string target = "", string skill = "", string coin = "", DuelRoll? roll = null, DuelDamage? damage = null, string text = "") {
        DuelCoinView[] View(List<DuelCoin> coins) => coins.Select(c => {
            var last = c.History.LastOrDefault();
            bool hidePrevious = IsV2?kind=="ExchangeStarted"&&c.Index==exchange:kind == "ExchangeStarted" || kind == "CoinRolled" && roll?.Phase == "Clash" && (last?.Phase != "Clash" || last.Exchange != exchange);
            return new DuelCoinView(c.Id, c.Index, c.Power, c.Destroyed, hidePrevious ? null : last?.Heads,IsV2?last?.PowerAfter:null);
        }).ToArray();
        Journal.Add(new(Journal.Count + 1, kind, actor, target, skill.Length > 0 ? skill : activeSkill, exchange, playerPower, enemyPower,
            coin, roll, damage, text, Snapshot(), View(playerCoins), View(enemyCoins),IsV2?v2CardIndex:0,IsV2?V2ActiveCard(actor):"",IsV2?V2ActiveCard(actor=="player"?"enemy":"player"):"",Catalog.Policy));
    }
}
