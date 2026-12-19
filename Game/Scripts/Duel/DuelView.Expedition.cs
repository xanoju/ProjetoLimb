using Godot;
using System.Text.Json.Nodes;
using Threadbound.Core.Duel;
using Threadbound.Presentation;

public partial class DuelView {
    public bool IsCampaignEncounter {get;init;}
    public uint? CampaignSeed {get;init;}
    public DuelCheckpoint? CampaignCheckpoint {get;init;}
    public DuelContinuation? CampaignContinuation {get;init;}
    public IReadOnlyDictionary<string,PassiveSavedState>? CampaignPassives {get;init;}
    public event Action<DuelSession>? PlaybackCompleted;
    public JsonObject PlayerDocumentSnapshot=>editorCharacter!.DeepClone().AsObject();
    public JsonObject EnemyDocumentSnapshot=>enemyCharacter!.DeepClone().AsObject();
    internal object VerifyCampaignVisualEvidence(){
        var hits=Session.Journal.Where(e=>e.Kind=="Hit"&&e.Actor=="player").ToArray();
        if(hits.Length!=3)throw new Exception("Esperados três golpes renderizados da ficha do catálogo.");
        foreach(var hit in hits){
            var roll=Session.Journal.Single(e=>e.Kind=="CoinRolled"&&e.CoinId==hit.CoinId&&e.Roll?.Phase=="Attack");
            int ordinal=int.Parse(hit.CoinId.Split(":c").Last());
            string key=DuelVisualLibrary.CoinKey("player",hit.Skill,ordinal,roll.Roll!.Heads);
            var samples=editorRenderedVisuals.Where(f=>f.Coin==hit.CoinId).ToArray();
            if(samples.Length==0||samples.Any(f=>f.Key!=key)||!samples.Any(f=>f.Sprite.StartsWith("res://Animations/Ready/")))
                throw new Exception("A moeda não renderizou a animação CARA/COROA salva no catálogo.");
            var impact=animationTrace.Single(t=>t.Kind=="Marker"&&t.Marker=="impact"&&t.CoinId==hit.CoinId);
            if(!samples.Any(f=>f.Frame==impact.Frame&&f.SpriteFrame==1))throw new Exception("Impacto não coincidiu com o frame configurado na campanha.");
        }
        return new{hits,rendered=editorRenderedVisuals,trace=animationTrace,journal=Session.Journal};
    }
}
