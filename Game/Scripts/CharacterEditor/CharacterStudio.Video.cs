using Godot;
using System.Text.Json.Nodes;

public partial class CharacterStudio {
    public void OpenVideoImporter()=>OpenVideoStudio(Idle,$"{S(doc,"name")} / Idle");
    private void OpenSelectedVideoStudio() {
        if(Skill is{} sk&&selectedCoin<sk["coins"]!.AsArray().Count)OpenVideoStudio(EditableCoinAnimation(),$"{S(doc,"name")} / {S(sk,"name")} / Moeda {selectedCoin+1} / {FaceLabel}");
        else if(ActiveAnimation is{} a)OpenVideoStudio(a,$"{S(doc,"name")} / {S(Skill!,"name")} / Moeda {selectedCoin+1} / {FaceLabel}");
        else OpenVideoStudio(Idle,$"{S(doc,"name")} / Idle");
    }
    private void OpenVideoStudio(JsonObject animation,string caption,Action? refreshed=null) {
        string animationId=S(animation,"id");
        string initial=OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--video-studio-session="))?["--video-studio-session=".Length..]??"";
        string manifest=S(animation,"import_manifest");
        if(manifest.StartsWith("res://"))manifest=ProjectSettings.GlobalizePath(manifest);
        if(initial.Length==0&&File.Exists(manifest)){var m=JsonNode.Parse(File.ReadAllText(manifest));var saved=m?["session"]?.GetValue<string>();if(File.Exists(saved))initial=saved!;}
        var studio=new VideoSpriteStudioView{ProjectRoot=ProjectSettings.GlobalizePath("res://../"),TargetCaption=caption,InitialSession=initial};
        // Isolate this tool from the sheet's fixed design canvas; the live draft stays open.
        var usable=DisplayServer.ScreenGetUsableRect().Size;
        var host=new Window{Name="PoseRigStudioWindow",Title="Threadbound — Pose & Rig Studio",
            Visible=false,ForceNative=DisplayServer.GetName()!="headless",Transient=true,Exclusive=true,
            ContentScaleMode=Window.ContentScaleModeEnum.Disabled,MinSize=new Vector2I(1080,680),
            Size=new Vector2I(Math.Min(1680,Math.Max(1080,usable.X-80)),Math.Min(960,Math.Max(680,usable.Y-80)))};
        AddChild(host);
        host.AddChild(studio);
        host.CloseRequested+=studio.CloseWorkbench;
        studio.Closed+=host.QueueFree;
        host.PopupCentered();
        studio.Applied+=manifest=>{
            CharacterAnimationImport.Apply(doc,animationId,manifest,GameRoot);
            Changed();RefreshIdle();RefreshSkillFrames();refreshed?.Invoke();
            Report("Sprites aplicados à animação selecionada · salve o personagem para gravar.");
        };
    }
}
