using Godot;
using System.Text.Json;
public partial class CombatManagerView {
    internal async Task VerifySharedManager(string folder){
        var checks=new List<string>();
        void Need(bool b,string why){if(!b)throw new Exception(why);checks.Add(why);}
        IEnumerable<Node> Walk(Node node){yield return node;foreach(var c in node.GetChildren())foreach(var n in Walk(c))yield return n;}
        void Press(Node parent,string caption)=>Walk(parent).OfType<Button>().Single(b=>b.Text==caption).EmitSignal(BaseButton.SignalName.Pressed);
        async Task Frame(){await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);}
        async Task Shot(string name){await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);GetViewport().GetTexture().GetImage().SavePng(Path.Combine(folder,name+".png"));}
        auditStoreRoot=Path.Combine(folder,"manager-isolated-store");Build();
        Press(layout,"2 · Testar dash");var view=sharedPreview!;
        Need(view.Duel.IsToolPreview,"Test dash opens the shared DuelView");
        for(int i=0;!view.Duel.AnimationPaused;i++){await Frame();if(i>10000)throw new Exception("Dash preview stalled.");}
        Need(view.Duel.CinematicState.Phase=="Combat","Dash reaches the actual configured encounter");
        Need(!view.Duel.DisplayedEvents.Any(e=>e.Kind=="ExchangeResolved"),"Dash-only command pauses before coin contact");
        await Shot("manager-dash-arrival");
        Press(view,"Próxima troca / golpe");
        for(int i=0;!view.Duel.AnimationPaused;i++){await Frame();if(i>10000)throw new Exception("Exchange preview stalled.");}
        Need(view.Duel.DisplayedEvents.Count(e=>e.Kind=="ExchangeResolved")==1,"Next command performs exactly one actual comparison");
        int events=view.Duel.DisplayedEvents.Count;double at=view.Duel.PreviewTime;
        for(int i=0;i<30;i++)await Frame();
        Need(view.Duel.PreviewTime==at&&view.Duel.DisplayedEvents.Count==events,"Waiting preserves the encounter and does not repeat attacks");
        await Shot("manager-one-comparison");
        Press(view,"Voltar ao editor");await Frame();
        Profile.Enemy.Character=Profile.Ally.Character;Build();OpenSharedCombatPreview();
        var mirror=sharedPreview!;var enemy=Walk(mirror).OfType<OptionButton>().Single(o=>o.Name=="SharedPreviewEnemySkill");
        enemy.Select(1);enemy.EmitSignal(OptionButton.SignalName.ItemSelected,1);mirror.NextAction();await Frame();
        Need(mirror.Duel.Session.Intent.Id==mirror.Duel.PreviewCatalog.Enemy.Skills[1],"Mirror match keeps enemy skill independent of ally skill");
        await Shot("manager-mirror-independent");
        File.WriteAllText(Path.Combine(folder,"manager-results.json"),JsonSerializer.Serialize(new{passed=true,checks},new JsonSerializerOptions{WriteIndented=true}));
    }
}
