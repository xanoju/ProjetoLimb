using Godot;
using System.Text.Json.Nodes;

public partial class GameApp {
    private async Task FinishEditorReturnAudit(string output){
        try{
            await Frames(8);
            if(IsInstanceValid(characterStudio)||!IsInstanceValid(duelView)||!duelView!.Visible||duelView.Session.Draws!=0)throw new Exception("Returning from editor did not preserve the idle duel");
            if(GetWindow().ContentScaleSize!=GetWindow().Size)throw new Exception("Returning from editor did not restore the responsive duel viewport");
            resultsPath=output;await Screenshot("returned-duel-with-editor-buttons");
            var file=Path.Combine(output,"results.json");var result=JsonNode.Parse(File.ReadAllText(file))!;result["checks"]!.AsArray().Add("Returning to duel reloads visual library without advancing Core");File.WriteAllText(file,result.ToJsonString(CharacterLibrary.Pretty));
            GD.Print("EDITOR_DUEL_RETURN_PASS "+output);GetTree().Quit();
        }catch(Exception ex){File.WriteAllText(Path.Combine(output,"return-failure.txt"),ex.ToString());GD.PushError(ex.ToString());GetTree().Quit(9);}
    }
    private async Task EditorDuelAccessAudit(){
        ShowDuel();await Frames(8);await Click("DuelTools");await Click("DuelEditor");
        if(!IsInstanceValid(characterStudio)){GD.PushError("Duel editor button failed");GetTree().Quit(9);}
    }
}
public partial class CharacterStudio {
    public string? LinkAuditOutput;
    private async Task RunDuelLibraryAudit(){
        string output=ProjectSettings.GlobalizePath("res://../PrivateReview/EditorDuelLink-20261101/ui-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff"));Directory.CreateDirectory(output);
        LinkAuditOutput=output;
        var checks=new List<string>();
        void Check(bool ok,string name){if(!ok)throw new Exception(name);checks.Add(name);}
        try{
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            Check(IsVisibleInTree(),"Editor opened from actual DuelEditor button");
            foreach(string id in new[]{"paladino_duelo","brawler_robot"}){
                Load(id);Check(CharacterLibrary.Validate(doc,GameRoot).Count==0,id+" validates");
                Check(Skills.Count>=2&&Idle["frames"]!.AsArray().Count>0,id+" has cards and real idle frames");
                Check(Skills.All(s=>s!["coins"]!.AsArray().All(c=>new[]{"heads","tails"}.All(face=>FindAnimation(S(c!,face))!["frames"]!.AsArray().Count>0))),id+" has frames for all coins and both faces");
                await Capture(Path.Combine(output,id+".png"));
                selectedSkill=3;RefreshSkill();RefreshCards();await Capture(Path.Combine(output,id+"-special.png"));
            }
            Load("paladino_duelo");OpenAnimationLibrary();var gallery=canvas.GetChild<Control>(canvas.GetChildCount()-1);
            await Capture(Path.Combine(output,"all-animations.png"));CloseModal(gallery);
            ChooseReadyAnimation(Idle);var ready=canvas.GetChild<Control>(canvas.GetChildCount()-1);
            IEnumerable<Node> Walk(Node n){yield return n;foreach(var child in n.GetChildren())foreach(var item in Walk(child))yield return item;}
            var entries=Walk(ready).OfType<ItemList>().Single();Check(entries.ItemCount>0,"Ready GIF library lists an animation");entries.Select(0);entries.EmitSignal(ItemList.SignalName.ItemSelected,0L);
            await Capture(Path.Combine(output,"ready-library.png"));CloseModal(ready);
            var snapshot=doc.DeepClone().AsObject();selectedSkill=0;selectedCoin=0;side="heads";OpenCoinTiming();var timing=canvas.GetChild<Control>(canvas.GetChildCount()-1);
            var values=Walk(timing).OfType<SpinBox>().ToArray();Check(values.Length>=5,"Timing exposes five inputs");values[0].Value=1.5;values[1].Value=.6;values[4].Value=1;
            Check(Skill!["coins"]![0]!["heads_timing"]!["duration_seconds"]!.GetValue<double>()==.6,"Timing updates selected face");
            await Capture(Path.Combine(output,"coin-timing.png"));CloseModal(timing);doc=snapshot;dirty=false;RefreshAll();
            OpenVideoImporter();var studio=canvas.GetChildren().OfType<VideoSpriteStudioView>().Single();
            for(int i=0;i<100&&!studio.HasLoadedMedia;i++)await ToSignal(GetTree().CreateTimer(.1),SceneTreeTimer.SignalName.Timeout);
            Check(studio.HasLoadedMedia,"Video Studio reopens source session of the character animation");
            await Capture(Path.Combine(output,"video-to-sprite-studio.png"));
            Check(!dirty,"Read-only inspection did not dirty the character");
            File.WriteAllText(Path.Combine(output,"results.json"),new JsonObject{["passed"]=true,["checks"]=new JsonArray(checks.Select(c=>(JsonNode?)JsonValue.Create(c)).ToArray())}.ToJsonString(CharacterLibrary.Pretty));
            GD.Print("EDITOR_DUEL_LINK_PASS "+output);TestRequested?.Invoke();
        }catch(Exception ex){File.WriteAllText(Path.Combine(output,"failure.txt"),ex.ToString());GD.PushError(ex.ToString());GetTree().Quit(9);}
    }
}
