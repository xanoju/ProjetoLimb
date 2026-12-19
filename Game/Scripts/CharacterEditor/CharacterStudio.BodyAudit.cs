using Godot;
using Threadbound.Presentation;
using System.Text.Json.Nodes;

public partial class CharacterStudio {
    private async Task RunBodyAudit(){
        var checks=new List<string>();void Need(bool ok,string text){if(!ok)throw new Exception(text);checks.Add(text);}
        IEnumerable<Node> Walk(Node n){yield return n;foreach(var c in n.GetChildren())foreach(var item in Walk(c))yield return item;}
        try{
            if(libraryOverride is null||auditOutput is null)throw new Exception("Isolated audit required");doc=CharacterLibrary.Read(ProjectSettings.GlobalizePath("res://CharacterLibrary"),"paladino_duelo").DeepClone().AsObject();doc["id"]="body_ui_fixture";RefreshAll();OpenBodySettings();
            var preview=Walk(canvas).OfType<BodyPresentationPreview>().Single();var panel=preview.GetParent<Control>();SpinBox Field(string label)=>Walk(panel).OfType<Label>().Single(l=>l.Text==label).GetParent().GetChildren().OfType<SpinBox>().Single();
            Field("Escala corporal padrão").Value=1.05;Field("Altura visual desejada").Value=330;Field("Altura corporal na calibração").Value=300;Field("Offset visual X").Value=6;Field("Offset visual Y").Value=12;Field("Posição dos pés X").Value=6;Field("Posição dos pés Y").Value=12;
            var automatic=Walk(panel).OfType<CheckBox>().Single();automatic.ButtonPressed=false;Field("Área mínima · esquerda").Value=-260;Field("Área mínima · topo").Value=-350;Field("Área mínima · largura").Value=600;Field("Área mínima · altura").Value=400;
            var expected=CharacterBodySettings.Read(doc);Need(Math.Abs(expected.Factor-1.155)<.001&&expected.FootY==12&&!expected.AutomaticFrame,"Body scale/height/offset/feet/framing controls update shared data");
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(auditOutput,"body-editor.png"));panel.GetChildren().OfType<Button>().Single(b=>b.Text=="Concluir edição").EmitSignal(BaseButton.SignalName.Pressed);Save();Load("body_ui_fixture");Need(CharacterBodySettings.Read(doc)==expected,"Body configuration survives editor save/reopen");OpenBodySettings();panel=Walk(canvas).OfType<BodyPresentationPreview>().Single().GetParent<Control>();Need(Math.Abs(Field("Altura visual desejada").Value-330)<.001&&Math.Abs(Field("Escala corporal padrão").Value-1.05)<.001,"Reopened visual controls display the persisted height and scale");
            Need(CharacterLibrary.Validate(doc,GameRoot).Count==0,"Skills/frames remain valid with body metadata");var visual=CombatActorVisuals.Prepare(doc);Need(visual.Body==expected&&visual.Area.Top< -300,"Runtime framing consumes edited body configuration");
            File.WriteAllText(System.IO.Path.Combine(auditOutput,"results.json"),new JsonObject{["passed"]=true,["checks"]=new JsonArray(checks.Select(c=>(JsonNode?)JsonValue.Create(c)).ToArray()),["document"]=doc.DeepClone()}.ToJsonString(CharacterLibrary.Pretty));GD.Print("BODY_EDITOR_PASS "+auditOutput);GetTree().Quit();
        }catch(Exception ex){File.WriteAllText(System.IO.Path.Combine(auditOutput!,"failure.txt"),ex.ToString());GD.PushError(ex.ToString());GetTree().Quit(9);}
    }
}
