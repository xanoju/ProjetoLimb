using Godot;
using Threadbound.Presentation;
using System.Text.Json;
using Threadbound.Core.Duel;

public partial class GameApp {
    private async Task AuditSharedCombat(){
        string run=File.ReadAllText(ProjectSettings.GlobalizePath("res://../PrivateReview/current-shared-combat.txt")).Trim();
        string dir=Path.Combine(run,"runtime-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff"));Directory.CreateDirectory(dir);
        var checks=new List<string>();
        void Need(bool ok,string text){if(!ok)throw new Exception(text);checks.Add(text);}
        async Task Frames(int count=3){for(int i=0;i<count;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);}
        async Task Shot(string name){await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir,name+".png"));}
        try{
            var profile=CombatCinemaStore.Preset("Clash cinematográfico");
            profile.Ally.Character="v2_paladin_20261103064516811";profile.Enemy.Character="v2_knight_20261103064516811";
            var panel=new PanelContainer();panel.AddThemeStyleboxOverride("panel",Box("#080b11"));panel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);AddChild(panel);
            var preview=new SharedCombatPreview{Profile=profile};panel.AddChild(preview);await Frames(12);
            Need(preview.Duel.IsToolPreview,"Editor embeds the actual DuelView");
            var title=GetWindow().Title;var size=GetWindow().ContentScaleSize;
            preview.Duel.StartToolPreview(0,0,"HHHTT");
            var reference=new DuelSession(preview.Duel.PreviewCatalog,771,new SharedProofRandom("HHHTT"));
            reference.SelectCards("player",[reference.Cards("player").First(c=>c.State==CardZone.HAND).Id]);reference.ResolveSelected();
            Need(JsonSerializer.Serialize(reference.Journal)==JsonSerializer.Serialize(preview.Duel.Session.Journal),"Preview and standalone Core journals identical");
            preview.Duel.SetToolPaused(false);
            int frames=0;
            while(preview.Duel.Busy){
                preview.Duel.AdvanceToolPreview(1.0/60);await Frames(1);
                if(frames++>10000)throw new Exception("Preview stalled "+preview.Duel.CinematicState.Phase+" "+preview.Duel.ActiveSection);
            }
            Need(preview.Duel.DisplayedEvents.Any(e=>e.Kind=="Hit"&&e.Damage?.HpLost==14)&&preview.Duel.DisplayedEvents.Any(e=>e.Kind=="Hit"&&e.Damage?.HpLost==10),"Actual preview delivers 14 and 10 at impacts");
            string StableTitle(string value)=>System.Text.RegularExpressions.Regex.Replace(value,@"^MovieWriter: Frame \d+ \(time: [^)]+\) - ","");
            bool movie=title.StartsWith("MovieWriter: Frame ");
            File.WriteAllText(Path.Combine(dir,"host-window.json"),JsonSerializer.Serialize(new{movie,beforeTitle=title,afterTitle=GetWindow().Title,beforeSize=size.ToString(),afterSize=GetWindow().ContentScaleSize.ToString()},new JsonSerializerOptions{WriteIndented=true}));
            Need(GetWindow().ContentScaleSize==size&&StableTitle(GetWindow().Title)==StableTitle(title),"Embedded duel preserves host scaling and stable title (engine MovieWriter frame counter excluded)");
            await Shot("shared-preview");
            double duration=preview.Duel.PreviewTime;
            preview.Duel.SeekToolPreview(duration*.5);await Frames(2);
            Need(preview.Duel.AnimationPaused&&preview.Duel.PreviewTime<duration,"Timeline replays deterministically and pauses at sought time");
            await Shot("shared-seek");
            File.WriteAllText(Path.Combine(dir,"results.json"),JsonSerializer.Serialize(new{passed=true,checks,duration,cues=preview.Duel.PreviewCues,journal=preview.Duel.Session.Journal},new JsonSerializerOptions{WriteIndented=true}));
            RemoveChild(panel);panel.QueueFree();await Frames(3);
            ShowCombatManager();await Frames(4);
            await combatManager!.VerifySharedManager(dir);
            GD.Print("SHARED_COMBAT_PASS "+dir);GetTree().Quit();
        }catch(Exception e){File.WriteAllText(Path.Combine(dir,"failure.txt"),e.ToString());await Shot("failure");GD.PushError(e.ToString());GetTree().Quit(9);}
    }
    private sealed class SharedProofRandom(string faces):IDuelRandom{
        private int index;private readonly DuelRandom random=new(771);
        public double Next()=>index<faces.Length?(faces[index++]=='H'?.0001:.9999):random.Next();
    }
}
