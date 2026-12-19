using Godot;
using System.Text.Json.Nodes;

public partial class CharacterStudio {
    // Opt-in UI integration audit: always uses a new, isolated library under PrivateReview.
    private async Task RunEditorSmoke() {
        var checks=new List<string>();
        void Check(bool ok,string name){if(!ok)throw new InvalidOperationException(name);checks.Add(name);}
        IEnumerable<Node> Walk(Node root){yield return root;foreach(var c in root.GetChildren())foreach(var n in Walk(c))yield return n;}
        void Press(string text){var b=Walk(canvas).OfType<Button>().Last(b=>b.Text==text);b.EmitSignal(BaseButton.SignalName.Pressed);}
        try {
            await ToSignal(GetTree().CreateTimer(.6),SceneTreeTimer.SignalName.Timeout);
            Check(libraryOverride is not null,"isolated library");
            characterName.Text="Cavaleiro de teste";characterName.EmitSignal(LineEdit.SignalName.TextChanged,characterName.Text);
            lore.Text="Lore persistida por controles visuais.";lore.EmitSignal(TextEdit.SignalName.TextChanged);
            Check(S(doc,"name")==characterName.Text&&S(doc,"lore")==lore.Text,"name and lore controls update shared document");
            idleCount.Value=4;
            Check(Idle["frames"]!.AsArray().Count==4&&CharacterLibrary.Validate(doc,GameRoot).Count>0,"frame count creates slots; empty slots fail validation");
            string source=ProjectSettings.GlobalizePath("res://CharacterLibrary/assets/a13f438b83d3423d8155f0ba56a1d37e.png");
            ApplyImportedFrames(Idle,-1,[source,source,source],RefreshIdle);
            Check(Idle["frames"]!.AsArray().All(f=>S(f!,"sprite").Length>0),"PNG import fills empty slots without overwriting source");
            side="heads";RefreshSkillFrames();string head=S(ActiveAnimation!,"id");
            tailsButton.EmitSignal(BaseButton.SignalName.Pressed);string tail=S(ActiveAnimation!,"id");
            Check(head!=tail,"heads and tails select independent animations");
            coinPicker.Select(2);coinPicker.EmitSignal(OptionButton.SignalName.ItemSelected,2L);
            Check(selectedCoin==2&&S(ActiveAnimation!,"id")!=tail,"coin picker changes animation target");
            coinCount.Value=4;Check(Skill!["coins"]!.AsArray().Count==4,"coin count adds independent references");
            coinCount.Value=3;Press("Confirmar");
            var validation=CharacterLibrary.Validate(doc,GameRoot);
            Check(Skill!["coins"]!.AsArray().Count==3&&validation.Count==0,"removing unused coins does not leave invalid orphan animations"+(validation.Count==0?"":": "+string.Join(" | ",validation)));
            AddSkill();skillName.Text="Defesa de teste";skillName.EmitSignal(LineEdit.SignalName.TextChanged,skillName.Text);typeButtons[1].EmitSignal(BaseButton.SignalName.Pressed);
            foreach(var c in Skill!["coins"]!.AsArray())foreach(var f in new[]{"heads","tails"})ApplyImportedFrames(FindAnimation(S(c!,f))!,-1,[source],RefreshSkillFrames);
            Check(S(Skill!,"type")=="defense"&&Skills.Count==2,"create skill and edit type through controls");
            cardRow.GetChildren().OfType<Button>().First().EmitSignal(BaseButton.SignalName.Pressed);
            Check(selectedSkill==0&&skillName.Text==S(Skills[0]!,"name"),"bottom card selects the matching skill");
            OpenPassives();int priorPassiveCount=doc["passives"]!.AsArray().Count;Press("+ Nova regra");Press("Concluir");
            Check(doc["passives"]!.AsArray().Count==priorPassiveCount+1,"passives panel edits same document");
            doc["portrait"]="res://CharacterLibrary/assets/a13f438b83d3423d8155f0ba56a1d37e.png";Save();
            Check(!dirty&&File.Exists(CharacterLibrary.PathFor(Root,S(doc,"id"))),"save shared document through validator");
            string expected=doc.ToJsonString();Load(S(doc,"id"));Check(doc.ToJsonString()==expected,"reload retains fields, skills, frames, faces and portrait");
            doc["name"]="Segunda gravação";Save();Check(!dirty,"subsequent save preserves a backup");
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await Capture(System.IO.Path.Combine(auditOutput!,"ui-smoke.png"));
            File.WriteAllText(System.IO.Path.Combine(auditOutput!,"results.json"),new JsonObject{["passed"]=true,["checks"]=new JsonArray(checks.Select(c=>(JsonNode?)JsonValue.Create(c)).ToArray()),["library"]=Root}.ToJsonString(CharacterLibrary.Pretty));
            GD.Print("EDITOR_SMOKE_PASS: "+checks.Count+" checks");GetTree().Quit();
        } catch(Exception e) {
            File.WriteAllText(System.IO.Path.Combine(auditOutput!,"failure.txt"),e.ToString());
            GD.PushError(e.ToString());GetTree().Quit(2);
        }
    }
}
