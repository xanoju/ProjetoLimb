using Godot;
using System.Text.Json;

public partial class CombatManagerView {
    private async Task AuditManagerResize(){
        string dir=ProjectSettings.GlobalizePath("res://../PrivateReview/ManagerResize-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff"));
        Directory.CreateDirectory(dir);
        var checks=new List<string>();
        IEnumerable<Node> Walk(Node node){yield return node;foreach(var child in node.GetChildren())foreach(var n in Walk(child))yield return n;}
        void Need(bool ok,string text){if(!ok)throw new Exception(text);checks.Add(text);}
        async Task Settle(){for(int i=0;i<12;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);}
        async Task Shot(string name){await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir,name+".png"));}
        async Task Drag(Vector2 from,Vector2 to){
            GetViewport().PushInput(new InputEventMouseMotion{Position=from},true);
            GetViewport().PushInput(new InputEventMouseButton{Position=from,ButtonIndex=MouseButton.Left,Pressed=true},true);
            await Settle();
            GetViewport().PushInput(new InputEventMouseMotion{Position=to,Relative=to-from,ButtonMask=MouseButtonMask.Left},true);
            await Settle();
            GetViewport().PushInput(new InputEventMouseButton{Position=to,ButtonIndex=MouseButton.Left,Pressed=false},true);
            await Settle();
        }
        try{
            auditStoreRoot=Path.Combine(dir,"isolated-store");Build();await Settle();
            var save=Walk(layout).OfType<Button>().Single(b=>b.Text=="SALVAR CONFIGURAÇÃO");
            var manual=Walk(layout).OfType<ScrollContainer>().Single(c=>c.Name=="ClashControlsScroll");
            var aspect=Walk(layout).OfType<AspectRatioContainer>().Single(c=>c.Name=="CombatPreviewAspect");
            foreach(var size in new[]{new Vector2I(960,540),new(1280,720),new(1366,768),new(1920,1080),new(1100,900)}){
                GetWindow().Size=size;await Settle();var viewport=new Rect2(Vector2.Zero,Size);
                Need(viewport.Encloses(layout.GetGlobalRect()),"Manager fits "+size);
                Need(viewport.Encloses(save.GetGlobalRect()),"Save footer remains visible "+size);
                Need(viewport.Encloses(map.GetGlobalRect())&&map.Size.Y>60,"Preview fits and stays usable "+size);
                Need(Math.Abs(map.Size.X/map.Size.Y-16f/9)<.03,"Preview preserves 16:9 "+size);
                Need(!map.Playing&&!map.PlayAttacks,"Resizing does not start attacks "+size);
                manual.ScrollVertical=int.MaxValue;await Settle();
                Need(manual.GetChild<Control>(0).Size.Y<=manual.Size.Y || manual.ScrollVertical>0,"Control list fits or scrolls "+size);
                var last=manualStatus!.GetGlobalRect();
                Need(manual.GetGlobalRect().Encloses(last),"Last manual control reachable "+size);
                await Shot("manager-"+size.X+"x"+size.Y);
                manual.ScrollVertical=0;
            }
            var split=Walk(layout).OfType<HSplitContainer>().Single();
            var vertical=Walk(layout).OfType<VSplitContainer>().Single();
            var left=split.GetChild<Control>(0);var right=split.GetChild<Control>(1);
            Vector2 previous=left.Size;
            var divider=new Vector2((left.GetGlobalRect().End.X+right.GlobalPosition.X)*.5f,split.GlobalPosition.Y+split.Size.Y*.5f);
            await Drag(divider,divider-new Vector2(100,0));
            Need(left.Size!=previous,"Mouse drag changes column widths");
            var top=vertical.GetChild<Control>(0);var bottom=vertical.GetChild<Control>(1);
            var from=new Vector2(vertical.GlobalPosition.X+vertical.Size.X*.5f,(top.GetGlobalRect().End.Y+bottom.GlobalPosition.Y)*.5f);
            previous=map.Size;
            await Drag(from,from+new Vector2(0,150));
            Need(map.Size!=previous,"Mouse drag resizes the preview height");
            Need(new Rect2(Vector2.Zero,Size).Encloses(save.GetGlobalRect()),"Dragging divider keeps save reachable");
            await Shot("resized-preview");
            save.EmitSignal(BaseButton.SignalName.Pressed);
            Need(File.Exists(CombatCinemaStore.EncounterPath(StorageRoot,Profile.Map,Profile.Encounter)),"Footer Save button persists profile in isolated store");
            File.WriteAllText(Path.Combine(dir,"results.json"),JsonSerializer.Serialize(new{passed=true,checks},new JsonSerializerOptions{WriteIndented=true}));
            GD.Print("MANAGER_RESIZE_PASS "+dir);GetTree().Quit();
        }catch(Exception e){File.WriteAllText(Path.Combine(dir,"failure.txt"),e.ToString());await Shot("failure");GD.PushError(e.ToString());GetTree().Quit(9);}
    }
}
