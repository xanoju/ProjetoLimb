using Godot;
using System.Text.Json.Nodes;

public partial class CharacterStudio {
    private async Task RunVideoStudioAudit(string media) {
        try{
            await ToSignal(GetTree().CreateTimer(.5),SceneTreeTimer.SignalName.Timeout);
            if(libraryOverride is null||auditOutput is null)throw new InvalidOperationException("Requires an isolated editor audit library.");
            doc["name"]="Cavaleiro · teste Video to Sprite";RefreshAll();
            string animationId=S(ActiveAnimation!,"id");string skillsBefore=Skills.ToJsonString();
            var studio=new VideoSpriteStudioView{ProjectRoot=ProjectSettings.GlobalizePath("res://../"),TargetCaption="Teste isolado / Golpe Rúnico / Moeda 1 / CARA"};canvas.AddChild(studio);
            studio.Applied+=path=>{CharacterAnimationImport.Apply(doc,animationId,path,GameRoot);Changed();RefreshIdle();RefreshSkillFrames();};
            var report=await studio.AuditImport(media,auditOutput);
            if(FindAnimation(animationId)!["frames"]!.AsArray().Count!=8||Skills.ToJsonString()!=skillsBefore)throw new InvalidOperationException("Attachment changed the wrong data.");
            Save();if(dirty)throw new InvalidOperationException("Save failed: "+status.Text);Load(S(doc,"id"));
            await Capture(Path.Combine(auditOutput,"character-after-apply.png"));
            report["passed"]=true;report["skill_math_unchanged"]=true;report["library"]=Root;
            File.WriteAllText(Path.Combine(auditOutput,"video-studio-results.json"),report.ToJsonString(CharacterLibrary.Pretty));GD.Print("VIDEO_SPRITE_STUDIO_AUDIT_PASS");GetTree().Quit();
        }catch(Exception e){File.WriteAllText(Path.Combine(auditOutput!,"video-studio-failure.txt"),e.ToString());GD.PushError(e.ToString());GetTree().Quit(2);}
    }
}
