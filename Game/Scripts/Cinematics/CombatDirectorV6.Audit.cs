using Godot;
using System.Text.Json;
using Threadbound.Presentation;

public partial class CombatDirectorV6 {
    internal (double ElapsedMs, int Cues, string AllyId) RunInteractiveResponsivenessStress()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Restart();
        NextMarker();
        NextMarker();
        NextMarker();
        int cuesAfterNextMarker = duel?.PreviewCues.Count ?? 0;
        Seek(0.6);
        SeekLocal(0.3);
        if (resolvedActions.Count > 0)
            SelectResolvedAction(0);
        if (FindChild("V6MosaicSpeed", true, false) is SpinBox speedSpin)
        {
            speedSpin.Value = 2.4;
            speedSpin.Value = 1.6;
        }
        if (FindChild("V6MosaicBlur", true, false) is SpinBox blurSpin)
        {
            blurSpin.Value = 3.2;
            blurSpin.Value = 1.8;
        }
        FlushPendingMosaicApply();
        Pause();
        sw.Stop();
        return (sw.Elapsed.TotalMilliseconds, cuesAfterNextMarker, Profile.Ally.Character);
    }

    private async Task AuditV6(){
        string? destination=OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--cad-v6-audit-root="))?["--cad-v6-audit-root=".Length..];
        string root=destination??File.ReadAllText(ProjectSettings.GlobalizePath("res://../PrivateReview/current-cad-v6.txt")).Trim();string folder=Path.Combine(root,"ui-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff"));Directory.CreateDirectory(folder);auditRoot=Path.Combine(folder,"isolated-store");
        var checks=new List<string>();void Need(bool ok,string why){if(!ok)throw new Exception(why);checks.Add(why);}
        async Task Frames(int n=8){for(int i=0;i<n;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);}
        async Task Shot(string name){await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);GetViewport().GetTexture().GetImage().SavePng(Path.Combine(folder,name+".png"));}
        try{
            Profile.Ally.Character="v2_paladin_20261103064516811";Profile.Enemy.Character="v2_knight_20261103064516811";drafts.Clear();RecreateDuel(false);RefreshSelection();await Frames();
            Need(!started&&!duel.Busy,"Opening V6 stays idle without resolving the battle");
            foreach(var size in new[]{new Vector2I(1280,720),new(1600,900),new(1920,1080),new(2560,1440)}){
                GetWindow().Size=size;await Frames(15);var viewportRect=new Rect2(Vector2.Zero,Size);
                Need(viewportRect.Encloses(viewportHost.GetGlobalRect()),"Live arena inside viewport "+size);
                Need(viewportHost.Size.X>300&&viewportHost.Size.Y>100,"Usable live arena "+size);
                Need(viewportRect.Encloses(rightHost.GetGlobalRect()),"Inspector inside viewport "+size);
                Need(viewportRect.Encloses(centerSplit.GetChild<Control>(1).GetGlobalRect()),"Timeline inside viewport "+size);
                await Shot("layout-"+size.X+"x"+size.Y);
            }
            faceScript.Text="HHHTT";Restart();var result=duel.Session.Journal.Single(e=>e.Kind=="ClashWon");Need(result.PlayerPower==18&&result.EnemyPower==24,"Actual V2 example remains 18 against 24");Need(duel.Session.Journal.Where(e=>e.Kind=="Hit").Select(e=>e.Damage!.HpLost).SequenceEqual(new[]{14,10}),"Exactly two real hits 14 and 10, no third hit");
            Need(Recipe("player").Markers.Count==11&&Recipe("enemy").Markers.Count==11,"Eleven V5 semantic markers on each default action");
            Play();for(int i=0;duel.Busy;i++){await Frames(1);if(i==20)await Shot("real-dash");if(i>4000)throw new Exception("V6 preview stalled");}await Shot("preview-completed");
            File.WriteAllText(Path.Combine(folder,"results.json"),JsonSerializer.Serialize(new{passed=true,checks,profile=Profile,journal=duel.Session.Journal},CombatCinemaProfile.Json));GD.Print("CAD_V6_AUDIT_PASS "+folder);GetTree().Quit();
        }catch(Exception e){File.WriteAllText(Path.Combine(folder,"failure.txt"),e.ToString());await Shot("failure");GD.PushError(e.ToString());GetTree().Quit(9);}
    }
}
