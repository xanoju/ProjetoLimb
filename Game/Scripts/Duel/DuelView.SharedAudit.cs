using Godot;
using Threadbound.Core.Duel;
using System.Text.Json.Nodes;

public partial class DuelView {
    internal void BeginSharedIntegrationRound(){
        if(!OS.GetCmdlineUserArgs().Contains("--shared-authoring-audit"))throw new InvalidOperationException("Audit fixture disabled.");
        Busy=false;StartNew(771);Session=new DuelSession(catalog,771,new IntegrationFaces());
        displayed=Session.Snapshot();shownIntent=Session.Intent;presented.Clear();presented.AddRange(Session.Journal);
        Session.SelectCards("player",[Session.Cards("player").First(c=>c.State==CardZone.HAND).Id]);
        var events=Session.ResolveSelected();StartDirectedPlayback(events);
    }
    private sealed class IntegrationFaces:IDuelRandom{
        private int index;private readonly DuelRandom rest=new(771);
        public double Next()=>index<4?("THTH"[index++]=='H'?.0001:.9999):rest.Next();
    }
    internal object VerifySharedIntegrationImpacts(JsonObject fixture){
        var hits=Session.Journal.Where(e=>e.Kind=="Hit"&&e.Actor=="player").ToArray();
        if(hits.Length!=3)throw new Exception("Esperados três golpes reais.");
        var actions=new List<object>();var expected=new[]{true,false,true};
        for(int i=0;i<hits.Length;i++){
            var hit=hits[i];var action=Session.Journal.Single(e=>e.Kind=="CoinRolled"&&e.CoinId==hit.CoinId&&e.Roll?.Phase=="Attack");
            if(action.Roll!.Heads!=expected[i])throw new Exception("Face real fora de HTH.");
            string variant=expected[i]?"heads":"tails";
            string key=DuelVisualLibrary.CoinKey("player",hit.Skill,i+1,expected[i]);
            var saved=fixture["bindings"]!.AsArray().Single(b=>b!["coin"]!.GetValue<int>()==i+1&&b["variant"]!.GetValue<string>()==variant)!;
            string path=saved["first_sprite"]!.GetValue<string>();
            var samples=editorRenderedVisuals.Where(f=>f.Coin==hit.CoinId).ToArray();
            if(samples.Length==0||samples.Any(f=>f.Key!=key))throw new Exception("Variante visual diferente do resultado.");
            if(editorVisuals![key]["frames"]![0]!["sprite"]!.GetValue<string>()!=path)throw new Exception("A associação não veio da ficha salva.");
            var marker=animationTrace.Single(t=>t.Kind=="Marker"&&t.Marker=="impact"&&t.CoinId==hit.CoinId);
            if(!samples.Any(f=>f.Frame==marker.Frame&&f.SpriteFrame==1))throw new Exception("Frame real de impacto não coincide com o dano.");
            actions.Add(new{coin=i+1,variant,key,path,frame=marker.Frame,damage=hit.Damage!.HpLost});
        }
        return new{actions,rendered=editorRenderedVisuals,trace=animationTrace,journal=Session.Journal};
    }
}
