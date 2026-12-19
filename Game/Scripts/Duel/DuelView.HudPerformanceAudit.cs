using Godot;
using System.Text.Json;

public partial class DuelView {
    // Opt-in runtime measurement; no screenshots, viewport resizing or movie encoding in the sample.
    private async Task AuditHudPerformance(){
        string dir=ProjectSettings.GlobalizePath("res://../PrivateReview/HudPerformance-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff"));Directory.CreateDirectory(dir);
        try{
            StartNew(1);
            for(int i=0;i<120;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            Select(0);Confirm();var frames=new List<double>();var hud=new List<double>();var process=new List<double>();ulong previous=Time.GetTicksUsec();
            for(int i=0;i<600;i++){
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);ulong now=Time.GetTicksUsec();frames.Add((now-previous)/1000d);previous=now;hud.Add(hudUpdateMilliseconds);process.Add(Performance.GetMonitor(Performance.Monitor.TimeProcess)*1000);
                if(!Busy&&cinema.Phase=="Normal"&&Session.Phase=="Planning"){Select(0);Confirm();}
            }
            object Summary(List<double> values){var v=values.Order().ToArray();return new{average=v.Average(),p50=v[v.Length/2],p95=v[(int)(v.Length*.95)],maximum=v[^1]};}
            File.WriteAllText(Path.Combine(dir,"results.json"),JsonSerializer.Serialize(new{completed=true,frames=frames.Count,resolution=new[]{Size.X,Size.Y},fps=1000/frames.Average(),wallFrameMilliseconds=Summary(frames),hudMilliseconds=Summary(hud),processMilliseconds=Summary(process),round=Session.Round,phase=Session.Phase},new JsonSerializerOptions{WriteIndented=true}));GD.Print("HUD_PERFORMANCE_COMPLETE "+dir);GetTree().Quit();
        }catch(Exception ex){File.WriteAllText(Path.Combine(dir,"failure.txt"),ex.ToString());GD.PushError(ex.ToString());GetTree().Quit(9);}
    }
}
