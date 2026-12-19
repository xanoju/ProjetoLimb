using Godot;
using Threadbound.Presentation;
using System.Text.Json.Nodes;

public partial class CharacterStudio {
    private async Task RunShadowAudit(){
        var checks=new List<string>();void Need(bool ok,string text){if(!ok)throw new Exception(text);checks.Add(text);}
        try{
            if(libraryOverride is null||auditOutput is null)throw new Exception("Isolated audit library required");
            doc=CharacterLibrary.Read(ProjectSettings.GlobalizePath("res://CharacterLibrary"),"paladino_duelo").DeepClone().AsObject();doc["id"]="shadow_ui_fixture";RefreshAll();OpenShadowSettings();
            var preview=canvas.FindChildren("*","",true,false).OfType<CharacterShadowPreview>().Single();var body=preview.GetParent<Control>();
            SpinBox SpinAt(int row)=>body.GetChildren().OfType<SpinBox>().Single(s=>Math.Abs(s.Position.Y-(169+row*52))<.1);
            var enabled=body.GetChildren().OfType<CheckBox>().Single(c=>c.Text=="Ativar sombra");enabled.ButtonPressed=false;Need(!CharacterShadowSettings.Read(doc).Enabled,"Character shadow toggle");enabled.ButtonPressed=true;
            SpinAt(0).Value=320;SpinAt(1).Value=140;SpinAt(2).Value=26;var inherit=body.GetChildren().OfType<CheckBox>().Single(c=>c.Text=="Usar opacidade do encontro");inherit.ButtonPressed=false;SpinAt(4).Value=.42;SpinAt(5).Value=7;SpinAt(6).Value=4;
            var expected=CharacterShadowSettings.Read(doc);Need(expected.Width==140&&expected.Height==26&&Math.Abs(expected.Opacity!.Value-.42)<.0001&&expected.OffsetX==7&&expected.OffsetY==4,"Width/height/opacity/offset controls update shared character data");
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(auditOutput,"shadow-editor.png"));
            body.GetChildren().OfType<Button>().Single(b=>b.Text=="Concluir edição").EmitSignal(BaseButton.SignalName.Pressed);Save();Need(File.Exists(CharacterLibrary.PathFor(Root,"shadow_ui_fixture")),"Actual editor save handler");Load("shadow_ui_fixture");OpenShadowSettings();Need(CharacterShadowSettings.Read(doc)==expected,"Close/save/reopen preserves all shadow metadata");
            Need(CharacterLibrary.Validate(doc,GameRoot).Count==0,"Existing cards/animations remain valid");File.WriteAllText(System.IO.Path.Combine(auditOutput,"results.json"),new JsonObject{["passed"]=true,["checks"]=new JsonArray(checks.Select(c=>(JsonNode?)JsonValue.Create(c)).ToArray())}.ToJsonString(CharacterLibrary.Pretty));GD.Print("SHADOW_EDITOR_PASS "+auditOutput);GetTree().Quit();
        }catch(Exception ex){File.WriteAllText(System.IO.Path.Combine(auditOutput!,"failure.txt"),ex.ToString());GD.PushError(ex.ToString());GetTree().Quit(9);}
    }
}
