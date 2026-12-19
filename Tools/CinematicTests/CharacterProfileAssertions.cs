using System.Text.Json.Nodes;
using Threadbound.Presentation;

public static class CharacterProfileAssertions {
    public static void Run(Action<bool,string> need,string output){
        var doc=CharacterLibrary.Demo("director_profile_contract");var skill=doc["skills"]![0]!.AsObject();
        var original=CharacterAnimationProfile.Animation(doc,"coin1_heads");
        original["frames"]=new JsonArray(new JsonObject{["sprite"]="res://Art/Direction/knight-sheet/ready.png",["duration_ms"]=71},new JsonObject{["sprite"]="res://Art/Direction/knight-sheet/slash.png",["duration_ms"]=143},new JsonObject{["sprite"]="res://Art/Direction/knight-sheet/lunge.png",["duration_ms"]=86});original["impact_frame"]=1;
        var a=CharacterAnimationProfile.Editable(doc,"coin","golpe_runico",0,"heads");
        CharacterAnimationProfile.SetEvent(a,"impact",103);var plan=new AnimationUsagePlan(a);
        need(Math.Abs(plan.Length-.3)<1e-9&&Math.Abs(plan.Contact-.103)<1e-9,"Character frame sum and impact offset are exact");
        need(Math.Abs(plan.FrameSeconds(0)-.071)<1e-9&&Math.Abs(plan.FrameSeconds(1)-.143)<1e-9&&plan.FrameAtTime(.075)==1,"Authored per-frame timings are never redistributed around impact");
        a["frames"]![1]!["contacts"]=new JsonObject{["offense"]=new JsonObject{["x"]=210,["y"]=90,["radius"]=8}};
        a["frames"]![1]!["ghosts"]=new JsonArray(AfterimageDefinition.Create("res://Art/Direction/knight-sheet/slash.png",2,550,380,.5,.85));
        string contact=a["frames"]![1]!["contacts"]!.ToJsonString(),ghost=CharacterAnimationProfile.Text(a["frames"]![1]!["ghosts"]![0],"id"),frame=CharacterAnimationProfile.Text(a["frames"]![1],"id");
        int duplicate=CharacterAnimationProfile.Duplicate(a,1);
        need(duplicate==2&&a["frames"]![2]!["contacts"]!.ToJsonString()==contact,"Frame duplication preserves pixel contacts");
        need(CharacterAnimationProfile.Text(a["frames"]![2],"id")!=frame&&CharacterAnimationProfile.Text(a["frames"]![2]!["ghosts"]![0],"id")!=ghost,"Duplicate frame and ghost receive distinct stable IDs");
        CharacterAnimationProfile.Duration(a,2,211);need(CharacterAnimationProfile.Number(a["frames"]![1],"duration_ms",0)==143&&CharacterAnimationProfile.Milliseconds(a)==511,"Only edited frame duration changes");
        CharacterAnimationProfile.Move(a,2,0);need(CharacterAnimationProfile.Text(a["frames"]![2],"id")==frame&&CharacterAnimationProfile.EventTime(a,"impact")==314,"Event stays attached to frame while reordered");
        CharacterAnimationProfile.Remove(a,0);need(CharacterAnimationProfile.EventTime(a,"impact")==103,"Removing another frame preserves impact anchor");
        var recipe=CharacterAnimationProfile.Recipes(doc,"player").Single();need(recipe.ExactFrames&&Math.Abs(recipe.Duration-.3)<1e-9&&Math.Abs(recipe.Contact-.103)<1e-9,"Runtime recipe uses exact same duration and contact");
        need(recipe.Markers.Count==11,"All eleven cinematic events survive character authoring");
        string originalId=CharacterAnimationProfile.Text(skill["coins"]![0],"heads");skill["coins"]![1]!["heads"]=originalId;
        var isolated=CharacterAnimationProfile.Editable(doc,"coin","golpe_runico",1,"heads");CharacterAnimationProfile.Duration(isolated,0,222);
        need(CharacterAnimationProfile.Text(isolated,"id")!=originalId&&CharacterAnimationProfile.Number(a["frames"]![0],"duration_ms",0)==71,"Editing a reused clip isolates metadata without duplicating PNGs");
        skill["coins"]![0]!["heads_sequence"]=new JsonArray(new JsonObject{["id"]="s1",["animation"]=originalId,["impact"]=true,["gap_ms"]=0,["transition_ms"]=0},new JsonObject{["id"]="s2",["animation"]="coin1_tails",["impact"]=false,["gap_ms"]=25,["transition_ms"]=20});
        var sequence=CharacterAnimationProfile.CoinVisual(doc,skill,0,"heads");
        need(CharacterAnimationProfile.Milliseconds(sequence)==445&&sequence["frames"]!.AsArray().Count==5,"Post-Clash references expand with explicit interval and source timings");
        need(Math.Abs(CharacterAnimationProfile.EventTime(sequence,"impact")-103)<1e-8,"A referenced clip retains its exact impact offset within the source frame");
        need(CharacterAnimationProfile.Text(sequence["frames"]![4],"sprite")==CharacterAnimationProfile.Text(CharacterAnimationProfile.Animation(doc,"coin1_tails")["frames"]![0],"sprite"),"Sequence uses original PNG references");
        need(CharacterAnimationProfile.Validate(doc).Count==0,"Valid authored data and referenced sequence pass shared validation");
        var aliasDoc=doc.DeepClone().AsObject();var edited=CharacterAnimationProfile.Editable(aliasDoc,"coin","golpe_runico",0,"heads");CharacterAnimationProfile.Duration(edited,0,80);
        var aliasCoin=CharacterAnimationProfile.Skill(aliasDoc,"golpe_runico")["coins"]![0]!;
        need(CharacterAnimationProfile.Text(aliasCoin["heads_sequence"]![0],"animation")==CharacterAnimationProfile.Text(aliasCoin,"heads"),"Editing a coin keeps its own post-Clash reference attached");
        need(CharacterAnimationProfile.Milliseconds(CharacterAnimationProfile.CoinVisual(aliasDoc,CharacterAnimationProfile.Skill(aliasDoc,"golpe_runico"),0,"heads"))==454,"Edited coin frame timing reaches the reused post-Clash sequence");
        var reloaded=JsonNode.Parse(doc.ToJsonString())!.AsObject();need(CharacterAnimationProfile.CoinVisual(reloaded,CharacterAnimationProfile.Skill(reloaded,"golpe_runico"),0,"heads").ToJsonString()==sequence.ToJsonString(),"Save/reopen preserves sequence, contacts, ghosts and timing");
        var normal=VisualContactAlignment.Local(new(20,40,4),new(10,20,110,220),.5f,1,2,false);
        var mirror=VisualContactAlignment.Local(new(20,40,4),new(10,20,110,220),.5f,1,2,true);
        need(normal.X==-80&&mirror.X==80&&normal.Y==mirror.Y&&normal.Radius==8,"Contact pixels follow crop, pivot, scale and mirror");
        var shift=VisualContactAlignment.Solve(new(10,20,5),new(110,20,5),true);need(shift.PlayerX==45&&shift.EnemyX==-45,"Automatic shared contact closes gap only to contact radii");
        var cinema=new CombatCinematicDirector();cinema.Configure(CombatCinemaStore.Preset("Clash cinematográfico"));cinema.AuthoredDashSeconds=.8f;cinema.Tick(.4f,true,true);need(cinema.Phase=="Dash"&&Math.Abs(cinema.DashDuration-.8)<1e-6,"Authored dash cannot be compressed to old travel floor");cinema.Tick(.4f,true,true);need(cinema.Phase=="Combat","Authored dash reaches encounter on final authored frame");
        File.WriteAllText(Path.Combine(output,"character-profile-contract.json"),doc.ToJsonString(CharacterLibrary.Pretty));
    }
}
