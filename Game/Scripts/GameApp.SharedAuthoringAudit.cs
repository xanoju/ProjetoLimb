using Godot;
using System.Text.Json;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public partial class GameApp {
    private async Task AuditSharedAuthoring(){
        string root=File.ReadAllText(ProjectSettings.GlobalizePath("res://../PrivateReview/current-shared-combat.txt")).Trim();
        string dir=Path.Combine(root,"authoring-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff"));Directory.CreateDirectory(dir);
        var checks=new List<string>();
        void Need(bool ok,string why){if(!ok)throw new Exception(why);checks.Add(why);}
        async Task Frames(int count=3){for(int i=0;i<count;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);}
        async Task Shot(string name){await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir,name+".png"));}
        IEnumerable<Node> Walk(Node n){yield return n;foreach(var c in n.GetChildren())foreach(var d in Walk(c))yield return d;}
        try{
            string? replay=OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--shared-authoring-replay="))?["--shared-authoring-replay=".Length..];
            var savedFixture=replay is null?null:JsonNode.Parse(File.ReadAllText(replay))!.AsObject();
            OpenCharacterEditor(false,savedFixture?["player"]?.GetValue<string>());await Frames(6);
            var fixture=savedFixture??await characterStudio!.CreateSharedAuthoringFixture(dir);
            File.WriteAllText(Path.Combine(dir,"fixture.json"),fixture.ToJsonString(CharacterLibrary.Pretty));
            await Shot("saved-character");
            characterStudio!.CloseSharedAudit();await Frames(5);
            OpenCharacterEditor(false,fixture["player"]!.GetValue<string>());await Frames(5);
            characterStudio!.VerifySharedAuthoringFixture(fixture);
            Need(true,"Visual editor saved, closed and reopened all twelve bindings and individual timings");
            await Shot("reopened-character");
            var shared=characterStudio.OpenSharedAuditPreview();await Frames(6);
            var picker=Walk(shared).OfType<OptionButton>().Single(o=>o.Name=="SharedPreviewEnemy");
            int index=Enumerable.Range(0,picker.ItemCount).Single(i=>picker.GetItemMetadata(i).AsString()==fixture["enemy"]!.GetValue<string>());
            picker.Select(index);picker.EmitSignal(OptionButton.SignalName.ItemSelected,index);await Frames(3);
            var script=Walk(shared).OfType<LineEdit>().Single(e=>e.Name=="SharedPreviewFaces");script.Text="THTH";
            shared.Restart();shared.Play();await Shot("preview-begins");
            int count=0;while(shared.Duel.Busy){await Frames(1);if(count++>16000)throw new Exception("Authoring preview stalled.");}
            await Frames(3);
            var previewEvidence=shared.Duel.VerifySharedIntegrationImpacts(fixture);
            string journal=JsonSerializer.Serialize(shared.Duel.Session.Journal);var sharedProfile=shared.Profile.Copy();
            var firstPreviewFrame=shared.Duel.AnimationTraceLog[0].Frame;
            var previewMarkers=shared.Duel.AnimationTraceLog.Where(t=>t.Kind=="Marker").Select(t=>(t.Marker,t.CoinId,Frame:t.Frame-firstPreviewFrame)).ToArray();
            File.WriteAllText(Path.Combine(dir,"preview.json"),JsonSerializer.Serialize(previewEvidence, new JsonSerializerOptions{WriteIndented=true}));
            Need(true,"Editor preview rendered A, D, E for actual HTH, each at its damage marker");
            await Shot("preview-finished");
            characterStudio!.CloseSharedAudit();await Frames(5);
            selectedDuelCharacter=fixture["player"]!.GetValue<string>();selectedCinema=sharedProfile;
            selectedCinema.Ally.Character=selectedDuelCharacter;selectedCinema.Enemy.Character=fixture["enemy"]!.GetValue<string>();
            ShowDuel();await Frames(12);duelView!.BeginSharedIntegrationRound();
            count=0;while(duelView.Busy){await Frames(1);if(count++>16000)throw new Exception("Normal duel stalled.");}
            await Frames(3);
            var runtime=duelView.VerifySharedIntegrationImpacts(fixture);
            Need(JsonSerializer.Serialize(duelView.Session.Journal)==journal,"Normal duel and editor preview have identical complete mathematical journals");
            var firstRuntimeFrame=duelView.AnimationTraceLog[0].Frame;
            var runtimeMarkers=duelView.AnimationTraceLog.Where(t=>t.Kind=="Marker").Select(t=>(t.Marker,t.CoinId,Frame:t.Frame-firstRuntimeFrame)).ToArray();
            Need(previewMarkers.SequenceEqual(runtimeMarkers),"Every animation marker occurs on the identical relative frame in preview and normal duel");
            await Shot("normal-duel-finished");
            File.WriteAllText(Path.Combine(dir,"duel.json"),JsonSerializer.Serialize(runtime,new JsonSerializerOptions{WriteIndented=true}));
            File.WriteAllText(Path.Combine(dir,"results.json"),JsonSerializer.Serialize(new{passed=true,checks,fixture},new JsonSerializerOptions{WriteIndented=true}));
            GD.Print("SHARED_AUTHORING_PASS "+dir);GetTree().Quit();
        }catch(Exception e){File.WriteAllText(Path.Combine(dir,"failure.txt"),e.ToString());await Shot("failure");GD.PushError(e.ToString());GetTree().Quit(9);}
    }
}
