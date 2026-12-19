namespace Threadbound.Core;

public static class RulesMath {
    public static double Heads(int sanity) => (50+Math.Clamp(sanity,-45,45))/100.0;
    public static double Critical(int potency) => Math.Clamp(potency/20.0,0,1);
    public static double Resistance(double value) => value<0?-.5:value<1?(value-1)/2:value-1;
    public static double LevelModifier(int delta) => delta/(Math.Abs((double)delta)+25);
    public static int ClashBonus(int advantage) => Math.Max(0,advantage)/3;
    public static int NormalResonance(int position) => position<2?0:2*((position-1)/2)+1;
    public static int AbsoluteResonance(int length) => length<3?0:2*(length/2)+1;
    public static int[] Resonance(IReadOnlyList<Affinity?> chain) {
        var seen=new Dictionary<Affinity,int>(); var result=new int[chain.Count];
        for(int i=0;i<chain.Count;i++) {
            if(chain[i] is not Affinity a) continue;
            seen[a]=seen.GetValueOrDefault(a)+1;
            int start=i,end=i;
            while(start>0&&chain[start-1]==a) start--;
            while(end+1<chain.Count&&chain[end+1]==a) end++;
            result[i]=Math.Max(NormalResonance(seen[a]),AbsoluteResonance(end-start+1));
        } return result;
    }
    public static DamageBreakdown Damage(int roll,double physical,double affinity,int levelDelta,int clashCount,bool critical,double dynamic=0,int stagger=0) {
        double p=stagger>0?.5*Math.Clamp(stagger,1,3)+.5:Resistance(physical);
        double s=p+Resistance(affinity)+LevelModifier(levelDelta)+(critical?.2:0)+.03*clashCount;
        double raw=roll*(1+s)*(1+dynamic);
        // Explicit prototype policy for the unresolved ordering of minimum and rounding.
        int damage=Math.Max(1,(int)Math.Floor(Math.Max(raw,Math.Max(1,roll*.05))));
        return new(damage,s,dynamic,raw,critical);
    }
    public static double ExchangeOdds(SkillDef a,int spA,SkillDef b,int spB,int bonusA=0,int bonusB=0) {
        Dictionary<int,double> Dist(SkillDef s,int sp,int bonus) {
            var d=new Dictionary<int,double>{{s.BasePower+bonus,1}};
            foreach(var c in s.Coins) { var next=new Dictionary<int,double>(); foreach(var (v,p) in d){ next[v]=next.GetValueOrDefault(v)+p*(1-Heads(sp)); next[v+c.Power]=next.GetValueOrDefault(v+c.Power)+p*Heads(sp); } d=next; } return d;
        }
        var da=Dist(a,spA,bonusA);var db=Dist(b,spB,bonusB);
        return da.Sum(x=>db.Where(y=>x.Key>y.Key).Sum(y=>x.Value*y.Value));
    }
}
