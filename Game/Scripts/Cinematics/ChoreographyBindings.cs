using System.Text.Json;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

// Shared by tools and runtime. A recipe overrides presentation, never a DuelSkill.
public static class ChoreographyBindings {
    public static ChoreographyRecipe[] Effective(CombatCinemaProfile profile,JsonObject doc,string actor)=>(profile.Choreography.PreferEncounterOverrides?
        CharacterAnimationProfile.Recipes(doc,actor).Concat(profile.Choreography.Recipes.Where(r=>r.Enabled&&r.Actor==actor&&r.Character==doc["id"]!.ToString())):
        profile.Choreography.Recipes.Where(r=>r.Enabled&&r.Actor==actor&&r.Character==doc["id"]!.ToString()).Concat(CharacterAnimationProfile.Recipes(doc,actor)))
        .GroupBy(r=>(r.Skill,r.Coin,r.Variant)).Select(g=>g.Last()).ToArray();
    public static string VisualKey(string actor,string recipe,string block)=>actor+"/choreography/"+recipe+"/"+block;
    public static void RegisterVisuals(CombatCinemaProfile profile,JsonObject doc,Dictionary<string,JsonObject> visuals,string actor){
        var animations=doc["animations"]!.AsArray().OfType<JsonObject>().ToDictionary(a=>a["id"]!.GetValue<string>());
        if(profile.Choreography.DashAnimations.TryGetValue(actor,out var dash)&&animations.TryGetValue(dash,out var clip)&&(!CharacterAnimationProfile.Authored(visuals[actor+"_dash"])||profile.Choreography.PreferEncounterOverrides))visuals[actor+"_dash"]=clip;
        foreach(var recipe in Effective(profile,doc,actor))foreach(var block in recipe.Blocks.Where(b=>b.Track==actor&&b.Enabled&&b.Animation.Length>0)){
            if(!animations.TryGetValue(block.Animation,out var source))continue;
            if(recipe.ExactFrames){var skill=CharacterAnimationProfile.Skill(doc,recipe.Skill);if(CharacterAnimationProfile.Text(skill["coins"]![recipe.Coin-1],recipe.Variant)==block.Animation)source=CharacterAnimationProfile.CoinVisual(doc,skill,recipe.Coin-1,recipe.Variant);}
            var animation=source.DeepClone().AsObject();
            animation["usage_timing"]=null;
            animation["origin"]=new JsonArray((float)block.PivotX,(float)block.PivotY);
            visuals[VisualKey(actor,recipe.Id,block.Id)]=animation;
        }
    }
    public static void ApplyDefinitions(CombatCinemaProfile profile,JsonObject doc,AnimationDefinitions definitions,string actor,Action<string>? warning=null){
        foreach(var recipe in Effective(profile,doc,actor)){
            var skills=doc["skills"]!.AsArray();int index=Enumerable.Range(0,skills.Count).FirstOrDefault(i=>skills[i]!["id"]!.GetValue<string>()==recipe.Skill,-1);
            if(index<0){warning?.Invoke("Coreografia: skill removida da ficha: "+recipe.Skill);continue;}
            if(skills[index]!["type"]?.GetValue<string>()=="passive")continue;
            string runtime=doc["runtime_ids"]?[index]?.GetValue<string>()??CharacterCombatV2.RuntimeId(doc,skills[index]!);
            var skill=definitions.Skill(runtime);var coin=skill.Coins.FirstOrDefault(c=>c.OriginalIndex==recipe.Coin);
            if(coin is null){warning?.Invoke("Coreografia: moeda removida da skill: "+recipe.Coin);continue;}
            string original=recipe.Variant switch{"heads"=>coin.Heads,"tails"=>coin.Tails,"victory"=>coin.Victory??coin.Heads,_=>coin.Destroyed??coin.Tails};
            var clip=JsonSerializer.Deserialize<AnimationClipDefinition>(JsonSerializer.Serialize(definitions.Clip(original),AnimationDefinitions.Json),AnimationDefinitions.Json)!;
            clip.Id="v6_"+recipe.Id;clip.Choreography=recipe.Copy();
            double length=recipe.Duration;
            var clash=Section(0,"Clash");
            var attack=Section(length+.01,"Attack");
            clip.Sections=new(){["Clash"]=clash,["Attack"]=attack};
            clip.Keys=[new(){Time=clash.Start},new(){Time=clash.End},new(){Time=attack.Start},new(){Time=attack.End}];
            definitions.Clips.RemoveAll(c=>c.Id==clip.Id);definitions.Clips.Add(clip);
            switch(recipe.Variant){case "heads":coin.Heads=clip.Id;break;case "tails":coin.Tails=clip.Id;break;case "victory":coin.Victory=clip.Id;break;default:coin.Destroyed=clip.Id;break;}
            ClipSection Section(double start,string section){
                double At(double t)=>start+Math.Clamp(t,.001,length-.001);
                var markers=new Dictionary<string,double>{["reveal"]=At(recipe.Marker("roll").Time),[section=="Clash"?"contact":"impact"]=At(recipe.Contact),["transition"]=At(recipe.Marker("recovery").Time)};
                foreach(var m in recipe.Markers.Where(m=>m.Applicable))markers[m.Id.StartsWith("visual_")?m.Id:"v6_"+m.Id]=At(m.Time);
                return new(){Start=start,End=start+length,Markers=markers};
            }
        }
    }
}
