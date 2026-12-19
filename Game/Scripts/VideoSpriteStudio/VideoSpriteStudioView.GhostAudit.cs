using Godot;
using System.Text.Json.Nodes;

public partial class VideoSpriteStudioView {
    private async Task AuditGhosting(){
        string dir=Path.Combine(ProjectRoot,"PrivateReview","AfterimageUI-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff"));Directory.CreateDirectory(dir);var checks=new List<string>();
        void Check(bool ok,string name){if(!ok)throw new Exception(name);checks.Add(name);}
        IEnumerable<Node> Walk(Node n){yield return n;foreach(var child in n.GetChildren())foreach(var item in Walk(child))yield return item;}
        void Press(string text)=>Walk(this).OfType<Button>().Single(b=>b.Text==text).EmitSignal(BaseButton.SignalName.Pressed);
        async Task Picture(string name){await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir,name+".png"));}
        try{
            if(session is null||result is null||Selected.Count<16)throw new Exception("Need prepared paladin fixture with 16+ frames");
            string sourceData=Frames.ToJsonString();var times=Selected.Select(f=>f!["duration_ms"]!.GetValue<int>()).ToArray();int count=Selected.Count;int mark=Settings["impact_index"]!.GetValue<int>();
            foreach(var f in Selected)f!["ghosts"]=new JsonArray();ghostTabHost.CurrentTab=1;slot=9;ShowOutput();ghostSource.Value=10;Press("CRIAR FANTASMA");ghostTarget.Value=11;Press("APLICAR FANTASMA");
            ghostOpacity.Value=35;ghostX.Value=-45;RefreshGhosts();
            Check(slot==10&&Ghosts.Count==1&&Math.Abs(T(Ghosts[0],"opacity",0)-.35)<.001,"Source pose applied as independent 35% layer to next frame");
            Check(output.GhostLayers.Count==1&&!output.Onion,"Afterimage visible without Onion Skin");Check(Selected[10]!["transform"] is null,"Main frame transform untouched");
            editGhost.ButtonPressed=true;await Picture("ghost-35-percent");
            double xBefore=ghostX.Value;output.AuditGhostPointer(false,new Vector2(12,-4));Check(Math.Abs(ghostX.Value-xBefore-12)<.01,"Ghost pointer drag updates layer only");
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);double widthBefore=ghostWidth.Value;output.AuditGhostPointer(true,new Vector2(15,8));Check(ghostWidth.Value>widthBefore,"Ghost corner handle resizes layer");
            Check(Selected[10]!["transform"] is null,"Pointer editing leaves main frame intact");
            double originalWidth=ghostWidth.Value;ghostWidth.Value=originalWidth+10;Check(ghostWidth.Value>originalWidth,"Numeric width control");ghostScale.Value=105;Check(Math.Abs(T(CurrentGhost,"sx",0)-1.05)<.001,"Scale control");
            Press("Duplicar fantasma");Check(Ghosts.Count==2,"Duplicate layer");Press("Remover fantasma");Check(Ghosts.Count==1,"Remove layer");GhostUndo(false);Check(Ghosts.Count==2,"Undo layer removal");GhostUndo(true);Check(Ghosts.Count==1,"Redo layer removal");
            Press("Aplicar ao próximo frame");Check(Selected[11]!["ghosts"]!.AsArray().Count==1,"Copy layer to next frame");
            Selected[12]!["marked"]=true;Press("Aplicar aos marcados");Check(Selected[12]!["ghosts"]!.AsArray().Count==1&&Selected[13]!["ghosts"]!.AsArray().Count==0,"Copy only to marked frames");
            SelectGhostFrame(15);trailCount.Value=3;trailInterval.Value=1;trailOpacity.Value=50;trailFade.Value=15;trailFrames.Value=1;Press("GERAR RASTRO AUTOMÁTICO");Check(Ghosts.Count==3&&Ghosts.Select(g=>T(g,"opacity",0)).SequenceEqual(new[]{.5,.35,.2}),"Automatic trail has three progressively faded layers");
            ghostIndex=2;RefreshGhosts();ghostX.Value=-85;ghostIndex=1;RefreshGhosts();ghostX.Value=-55;ghostIndex=0;RefreshGhosts();ghostX.Value=-25;ghostOrder.Value=2;ghostTint.Color=new Color("a2d5ff");ghostTint.EmitSignal(ColorPickerButton.SignalName.ColorChanged,ghostTint.Color);await Picture("three-ghosts");
            Check(Selected.Count==count&&Selected.Select(f=>f!["duration_ms"]!.GetValue<int>()).SequenceEqual(times)&&Settings["impact_index"]!.GetValue<int>()==mark&&Frames.ToJsonString()==sourceData,"Frame order/count, durations, impact and originals unchanged");
            Check(!output.Onion&&output.OnionAlpha==.25f,"Onion Skin remains independent");
            // Save through the actual toolbar handler, always into an isolated copy.
            sessionPath=Path.Combine(dir,"saved-session.json");File.WriteAllText(sessionPath,session.ToJsonString(CharacterLibrary.Pretty));
            Press("Salvar sessão");for(int i=0;i<1200&&(busy||transformDirty);i++)await ToSignal(GetTree().CreateTimer(.05),SceneTreeTimer.SignalName.Timeout);
            Check(!busy&&!transformDirty,"Save session automatically rebuilds pending layers");
            var reopened=await VideoSpriteBackend.Run(ProjectRoot,new JsonObject{["op"]="load",["session"]=sessionPath});
            Check(reopened["result"] is not null&&reopened["data"]!["selected"]![10]!["ghosts"]!.AsArray().Count>0&&reopened["data"]!["selected"]![15]!["ghosts"]!.AsArray().Count==3,"Saved session reopens with editable layers and a current prepared render");
            File.WriteAllText(Path.Combine(dir,"results.json"),new JsonObject{["passed"]=true,["checks"]=new JsonArray(checks.Select(x=>(JsonNode?)JsonValue.Create(x)).ToArray())}.ToJsonString(CharacterLibrary.Pretty));GD.Print("AFTERIMAGE_UI_PASS "+dir);GetTree().Quit();
        }catch(Exception e){File.WriteAllText(Path.Combine(dir,"failure.txt"),e.ToString());GD.PushError(e.ToString());GetTree().Quit(9);}
    }
}
