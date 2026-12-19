namespace Threadbound.Core.Duel;

public static class DuelMath {
    public static int ClashBonus(DuelSkill a, DuelSkill b) => a.ClashModifier + RulesMath.ClashBonus(a.OffenseLevel - b.OffenseLevel);
    public static Dictionary<int, double> Distribution(DuelSkill skill, int coins, double heads, int bonus = 0) {
        var d = new Dictionary<int, double> { [skill.BasePower + skill.FinalPowerModifier + bonus] = 1 };
        for (int i = 0; i < coins; i++) {
            var next = new Dictionary<int, double>();
            foreach (var (power, chance) in d) {
                next[power] = next.GetValueOrDefault(power) + chance * (1 - heads);
                next[power + skill.CoinPower] = next.GetValueOrDefault(power + skill.CoinPower) + chance * heads;
            }
            d = next;
        }
        return d.GroupBy(x => Math.Max(0, x.Key)).ToDictionary(g => g.Key, g => g.Sum(x => x.Value));
    }
    public static (double Win, double Tie, double Loss) Exchange(DuelSkill a, int n, double p, DuelSkill b, int m, double q) {
        double win = 0, tie = 0, loss = 0;
        foreach (var x in Distribution(a, n, p, ClashBonus(a, b)))
            foreach (var y in Distribution(b, m, q, ClashBonus(b, a))) {
                double v = x.Value * y.Value;
                if (x.Key > y.Key) win += v; else if (x.Key == y.Key) tie += v; else loss += v;
            }
        return (win, tie, loss);
    }
    public static DuelForecast Forecast(DuelSkill a, double p, DuelSkill b, double q, int maxExchanges) {
        var cache = new Dictionary<(int, int), (double Win, double Tie, double Loss)>();
        var states = new Dictionary<(int, int), double> { [(a.CoinCount, b.CoinCount)] = 1 };
        double win = 0, loss = 0;
        for (int step = 0; step < maxExchanges; step++) {
            var next = new Dictionary<(int, int), double>();
            foreach (var (key, chance) in states) {
                var (n, m) = key;
                if (!cache.TryGetValue(key, out var odds)) cache[key] = odds = Exchange(a, n, p, b, m, q);
                void Add((int, int) target, double probability) {
                    if (probability == 0) return;
                    if (target.Item1 == 0) loss += probability;
                    else if (target.Item2 == 0) win += probability;
                    else next[target] = next.GetValueOrDefault(target) + probability;
                }
                Add((n, m - 1), chance * odds.Win); Add((n - 1, m), chance * odds.Loss); Add(key, chance * odds.Tie);
            }
            states = next;
        }
        var first = Exchange(a, a.CoinCount, p, b, b.CoinCount, q);
        return new(true, first.Win, first.Tie, first.Loss, win, states.Values.Sum(), loss,
            $"Exata para moedas ordinárias deste modo; limite {maxExchanges} trocas. Não prevê os lançamentos.");
    }
    public static DuelDamage Damage(int power, DuelSkill skill, DuelFighter defender, int exchanges) {
        double physical = defender.StaggerLevel > 0 ? 1.5 + .5 * defender.StaggerLevel : defender.Def.Physical.GetValueOrDefault(skill.Physical, 1);
        double affinity = defender.Def.Affinities.GetValueOrDefault(skill.Affinity, 1);
        double level = RulesMath.LevelModifier(skill.OffenseLevel - defender.Def.DefenseLevel);
        double stat = RulesMath.Resistance(physical) + RulesMath.Resistance(affinity) + level + .03 * exchanges + skill.StaticDamageModifier;
        double raw = power * (1 + stat) * (1 + skill.DynamicDamageModifier);
        int calculated = (int)Math.Floor(Math.Max(raw, Math.Max(1, power * .05)));
        int absorbed = Math.Min(defender.Shield, calculated), hp = Math.Min(defender.Hp, calculated - absorbed);
        return new(power, skill.OffenseLevel, defender.Def.DefenseLevel, physical, affinity, level, exchanges, stat, skill.DynamicDamageModifier,
            raw, calculated, absorbed, hp, calculated - absorbed - hp, "floor(max(raw, 1, 0.05×power)); provisória/duel-lab-v1");
    }
}
