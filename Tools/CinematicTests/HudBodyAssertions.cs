using Threadbound.Presentation;
using System.Text.Json;
using System.Text.Json.Nodes;

public static class HudBodyAssertions {
    public static void Run(List<string> checks,Action<bool,string> need,string root,string game){
        var old=CharacterLibrary.Demo("body_fixture");need(CharacterBodySettings.Read(old).Factor==1,"Legacy character body calibration changed");
        old["presentation"]=new JsonObject{["body"]=new JsonObject{["scale"]=1.05,["visual_height"]=330,["reference_height"]=300,["offset_x"]=6,["offset_y"]=12,["foot_x"]=6,["foot_y"]=12,["framing"]=new JsonObject{["automatic"]=false,["left"]=-260,["top"]=-350,["width"]=600,["height"]=400}}};
        var expected=CharacterBodySettings.Read(old);need(Math.Abs(expected.Factor-1.155)<.00001,"Body height/scale calculation");need(CharacterLibrary.Validate(old,game).Count==0,"Body document rejected");CharacterLibrary.Save(Path.Combine(root,"body-library"),game,old);var reopened=CharacterLibrary.Read(Path.Combine(root,"body-library"),"body_fixture");need(CharacterBodySettings.Read(reopened)==expected,"Body properties lost on shared library roundtrip");
        reopened["presentation"]!["body"]!["framing"]!["width"]=0;need(CharacterLibrary.Validate(reopened,game).Any(e=>e.Contains("corpo")),"Invalid camera area accepted");reopened["presentation"]!["body"]!["scale"]="invalid";need(CharacterLibrary.Validate(reopened,game).Any(e=>e.Contains("corpo")),"Invalid body scale accepted");
        var p=CombatCinemaStore.Preset("Clash cinematográfico");p.Hud=new(){Scale=1.2f,CardScale=1.1f,CardSpacing=17,FontScale=1.15f,PanelOpacity=.84f,SecondaryVisible=false};var file=Path.Combine(root,"hud-profile.json");CombatCinemaStore.Save(file,p);var loaded=CombatCinemaStore.Load(file);need(JsonSerializer.Serialize(p.Hud)==JsonSerializer.Serialize(loaded.Hud),"Preset lost HUD controls");var legacy=JsonNode.Parse(JsonSerializer.Serialize(p,CombatCinemaProfile.Json))!.AsObject();legacy.Remove("Hud");var migrated=JsonSerializer.Deserialize<CombatCinemaProfile>(legacy.ToJsonString(),CombatCinemaProfile.Json)!;need(migrated.Hud.Scale==1&&migrated.Hud.SecondaryVisible,"Legacy preset HUD defaults");
        checks.Add("body_calibration_offsets_feet_framing_shared_document_roundtrip_validation_and_legacy_defaults");checks.Add("hud_scale_cards_spacing_fonts_opacity_visibility_preset_roundtrip_legacy_defaults");
    }
}
