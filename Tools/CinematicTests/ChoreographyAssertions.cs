using System.Text.Json;
using Threadbound.Core.Duel;
using Threadbound.Presentation;

public static class ChoreographyAssertions {
    public static void Run(Action<bool,string> need,string output){
        var p=ChoreographyRecipe.Create("player","hero","a",1,"victory","a_anim",.9,.6);
        var e=ChoreographyRecipe.Create("enemy","knight","b",1,"victory","b_anim",.65,.35);
        need(p.Markers.Count==11&&e.Markers.Count==11,"V6 preserves the eleven V5 semantics");
        need(p.Markers.Select(m=>m.Id).SequenceEqual(ChoreographySemantics.All.Select(m=>m.Id)),"V6 marker names come from the V5 authority");
        need(Math.Abs(Math.Max(p.Contact,e.Contact)-e.Contact-.25)<1e-9,"600/350 ms preparations produce 250 ms waiting");
        p.SetMarker("result",.55);p.Validate();need(p.Marker("contact").Time==.55&&p.Marker("result").Time==.55,"Clash result/contact stay linked when dragged");
        var attack=ChoreographyRecipe.Create("player","hero","a",1,"heads","a_anim",.8,.4);attack.SetMarker("impact",.5);attack.Validate();need(attack.Marker("contact").Time==.5,"Hit/contact share an offensive delivery anchor");
        string first=attack.Blocks[0].Id;attack.MoveBlock(first,.1,1.6,2);attack.Validate();need(Math.Abs(attack.Contact-.6)<1e-9,"Moving a clip translates linked event times without duplicate events");
        var copy=attack.Copy();need(copy.Id==attack.Id&&copy.Blocks[0].Id==first,"Copy/save keeps stable action and clip IDs");
        double oldEnd=attack.Blocks[0].End;var second=attack.Split(first,.5);attack.Validate();need(Math.Abs(second.End-oldEnd)<1e-9&&attack.Blocks[0].SourceTo==second.SourceFrom,"Split keeps timing and contiguous source-frame range");
        need(attack.Marker("impact").Block==second.Id,"Splitting transfers event ownership to its containing segment");
        var profile=new CombatCinemaProfile();profile.Choreography.Recipes.Add(attack);var roundtrip=profile.Copy();roundtrip.Validate();need(roundtrip.Choreography.Recipes[0].Marker("impact").Time==attack.Contact,"Old profile version 1 roundtrip supports optional V6 data");
        var old=JsonSerializer.Deserialize<CombatCinemaProfile>("{\"Version\":1}",CombatCinemaProfile.Json)!;old.Validate();need(old.Choreography.Recipes.Count==0,"Old presets do not acquire extra timing phases");
        void Reject(Action<ChoreographyRecipe> change,string why){var r=p.Copy();change(r);try{r.Validate();need(false,"Accepted invalid "+why);}catch(InvalidDataException){need(true,"Reject "+why);}}
        Reject(r=>r.Markers.RemoveAt(0),"missing canonical marker");Reject(r=>r.Marker("result").Time=.2,"independent contact/result");Reject(r=>r.Blocks[0].Speed=0,"zero clip speed");Reject(r=>r.Blocks[0].Duration=double.NaN,"nonfinite duration");Reject(r=>r.Marker("roll").Time=1,"roll after contact");Reject(r=>r.Blocks.Add(new(){Track="player",Start=.1,Duration=.2}),"overlap on same body");
        var overlay=p.Copy();overlay.Blocks.Add(new(){Track="camera",Duration=.4});overlay.Blocks.Add(new(){Track="fx",Duration=.2});overlay.Blocks.Add(new(){Track="hud",Duration=.3});overlay.Validate();need(true,"Camera, effects and HUD may overlap actor track");
        var origin=ChoreographyRecipe.Create("player","hero","a",1,"victory","a_anim",.6,.3);origin.Blocks[0].PivotX=.375;origin.Blocks[0].PivotY=.825;
        var originProfile=new CombatCinemaProfile();originProfile.Choreography.Recipes.Add(origin);
        var doc=System.Text.Json.Nodes.JsonNode.Parse("{\"id\":\"hero\",\"animations\":[{\"id\":\"a_anim\",\"origin\":[0.5,0.85],\"frames\":[{\"sprite\":\"res://placeholder.png\",\"duration_ms\":100}]}]}")!.AsObject();
        string originalDoc=doc.ToJsonString();var virtuals=new Dictionary<string,System.Text.Json.Nodes.JsonObject>();
        ChoreographyBindings.RegisterVisuals(originProfile.Copy(),doc,virtuals,"player");
        var bound=virtuals[ChoreographyBindings.VisualKey("player",origin.Id,origin.Blocks[0].Id)];
        need(bound["origin"]![0]!.GetValue<float>()==.375f&&bound["origin"]![1]!.GetValue<float>()==.825f,"Saved double precision pivots produce float-compatible runtime metadata");
        need(doc.ToJsonString()==originalDoc,"Choreography adapter preserves the original animation document");
        Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"v6-choreography-model.json"),JsonSerializer.Serialize(profile,CombatCinemaProfile.Json));
    }
}
