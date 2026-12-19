using System.Text.Json;

namespace Threadbound.Presentation;

// Versioned presentation data. None of these types reference the combat session or RNG.
public sealed record ChoreographySemantic(string Id,string Name,string Meaning);
public static class ChoreographySemantics {
    // Authority: V5 mission §6. These are not the fictional captions in the V6 design image.
    public static readonly ChoreographySemantic[] All=[
        new("anticipation","Antecipação","Visual: intenção antes do movimento."),
        new("preparation","Preparação","Visual: início da preparação individual."),
        new("approach","Aproximação","Visual: início do movimento/clip de aproximação."),
        new("roll","Rolagem","Lançamento do Core; ainda pode ocultar a face."),
        new("result","Resultado","Clash: ligado ao contato; ataque: revelação da face já calculada."),
        new("contact","Contato","Contato comum das armas. Não cria dano."),
        new("defense","Defesa / reação","Visual da defesa; não transforma o resultado do Core."),
        new("destruction","Destruição","Apresenta CoinDestroyed existente, quando aplicável."),
        new("offense","Início ofensivo","Visual: início do golpe posterior ao Clash."),
        new("impact","Impacto individual","Entrega Hit/Guard existente uma única vez; não cria novo dano."),
        new("recovery","Recuperação / transição","Fim da ação e transição para a próxima ação.")];
}
public sealed class ChoreographyMarker {
    public string Id {get;set;}="";
    public string Name {get;set;}="";
    public double Time {get;set;}
    public bool Applicable {get;set;}=true;
    public string Kind {get;set;}="Visual";
    public string Block {get;set;}="";
    public double Fraction {get;set;}
}
public sealed class ChoreographyBlock {
    public string Id {get;set;}="block_"+Guid.NewGuid().ToString("N");
    public string Track {get;set;}="player";
    public string Stage {get;set;}="offense";
    public string Animation {get;set;}="";
    public double Start {get;set;}
    public double Duration {get;set;}=.5;
    public double Speed {get;set;}=1;
    public double SourceFrom {get;set;}
    public double SourceTo {get;set;}=1;
    public double Scale {get;set;}=1;
    public double OffsetX {get;set;}
    public double OffsetY {get;set;}
    public double PivotX {get;set;}=.5;
    public double PivotY {get;set;}=1;
    public bool Flip {get;set;}
    public bool Loop {get;set;}
    public bool Enabled {get;set;}=true;
    public double Intensity {get;set;}=1;
    public string Effect {get;set;}="Flash";
    public double End=>Start+Duration/Speed;
}
public sealed class ChoreographyRecipe {
    public string Id {get;set;}="choreo_"+Guid.NewGuid().ToString("N");
    public string Actor {get;set;}="player";
    public string Character {get;set;}="";
    public string Skill {get;set;}="";
    public int Coin {get;set;}=1;
    public string Variant {get;set;}="victory";
    public bool Enabled {get;set;}=true;
    public List<ChoreographyMarker> Markers {get;set;}=[];
    public List<ChoreographyBlock> Blocks {get;set;}=[];
    public bool ExactFrames {get;set;}
    public double Duration=>ExactFrames?Math.Max(.01,Blocks.Where(b=>b.Enabled).Select(b=>b.End).DefaultIfEmpty(.01).Max()):Math.Max(.05,Math.Max(Blocks.Where(b=>b.Enabled).Select(b=>b.End).DefaultIfEmpty(.05).Max(),Markers.Select(m=>m.Time).DefaultIfEmpty(.05).Max()+.003));
    public bool IsClash=>Variant is "victory" or "destroyed";
    public ChoreographyMarker Marker(string id)=>Markers.Single(m=>m.Id==id);
    public double Contact=>Marker(IsClash?"contact":"impact").Time;
    public ChoreographyRecipe Copy()=>JsonSerializer.Deserialize<ChoreographyRecipe>(JsonSerializer.Serialize(this))!;
    public static ChoreographyRecipe Create(string actor,string character,string skill,int coin,string variant,string animation,double duration,double contact,bool exactFrames=false){
        duration=Math.Max(exactFrames?.01:.05,duration);contact=Math.Clamp(contact,.003,duration-(exactFrames?.003:.006));
        var r=new ChoreographyRecipe{Actor=actor,Character=character,Skill=skill,Coin=coin,Variant=variant,ExactFrames=exactFrames};
        var body=new ChoreographyBlock{Track=actor,Stage=variant=="destroyed"?"defense":variant=="victory"?"preparation":"offense",Animation=animation,Duration=duration};r.Blocks.Add(body);
        foreach(var semantic in ChoreographySemantics.All){
            bool clash=r.IsClash;
            double time=semantic.Id switch{"roll"=>.001,"result"=>clash?contact:.001,"contact" or "impact" or "defense"=>contact,"destruction"=>Math.Min(duration-.004,contact+.012),"recovery"=>duration-.003,_=>0};
            bool applies=semantic.Id switch{"defense" or "destruction"=>clash&&variant=="destroyed","impact" or "offense"=>!clash,_=>true};
            string kind=semantic.Id is "roll" or "result" or "contact" or "destruction" or "impact"?"Logical":"Visual";
            r.Markers.Add(new(){Id=semantic.Id,Name=semantic.Name,Time=time,Applicable=applies,Kind=kind,Block=body.Id,Fraction=time/duration});
        }
        r.Validate();return r;
    }
    public void SetMarker(string id,double time){
        var m=Marker(id);if(!m.Applicable)throw new InvalidDataException("Marcador não aplicável a esta ação.");
        string[] ids=IsClash&&(id is "contact" or "result")?["contact","result"]:!IsClash&&(id is "contact" or "impact")?["contact","impact"]:[id];
        foreach(var linked in Markers.Where(x=>ids.Contains(x.Id))){
            linked.Time=time;
            var b=Blocks.FirstOrDefault(b=>b.Id==linked.Block);if(b is not null)linked.Fraction=(linked.Time-b.Start)/(b.End-b.Start);
        }
    }
    public void MoveBlock(string id,double start,double duration,double speed){
        var b=Blocks.Single(b=>b.Id==id);b.Start=start;b.Duration=duration;b.Speed=speed;
        foreach(var m in Markers.Where(m=>m.Block==id))m.Time=b.Start+(b.End-b.Start)*m.Fraction;
    }
    public ChoreographyBlock Split(string id,double at){
        var block=Blocks.Single(b=>b.Id==id);if(at<=block.Start+.005||at>=block.End-.005)throw new InvalidDataException("Divida no interior do clip.");
        double fraction=(at-block.Start)/(block.End-block.Start),source=block.SourceFrom+(block.SourceTo-block.SourceFrom)*fraction;
        var next=JsonSerializer.Deserialize<ChoreographyBlock>(JsonSerializer.Serialize(block))!;
        next.Id="block_"+Guid.NewGuid().ToString("N");next.Start=at;next.Duration=block.Duration*(1-fraction);next.SourceFrom=source;
        block.Duration*=fraction;block.SourceTo=source;Blocks.Add(next);
        foreach(var marker in Markers.Where(m=>m.Block==id)){
            if(marker.Time>=at){marker.Block=next.Id;marker.Fraction=(marker.Time-next.Start)/(next.End-next.Start);}
            else marker.Fraction=(marker.Time-block.Start)/(block.End-block.Start);
        }
        return next;
    }
    public void Validate(){
        void Need(bool ok,string text){if(!ok)throw new InvalidDataException(text);}
        Need(Actor is "player" or "enemy"&&Character.Length>0&&Skill.Length>0&&Coin is >=1 and <=12&&Variant is "heads" or "tails" or "victory" or "destroyed","Vínculo da coreografia inválido.");
        Need(Markers.Select(m=>m.Id).Distinct().Count()==Markers.Count&&ChoreographySemantics.All.All(s=>Markers.Any(m=>m.Id==s.Id)),"A coreografia precisa preservar os onze marcadores V5.");
        Need(Blocks.Select(b=>b.Id).Distinct().Count()==Blocks.Count,"Blocos duplicados.");
        foreach(var b in Blocks){
            Need(b.Track is "player" or "enemy" or "camera" or "fx" or "hud","Trilha incompatível com o participante.");
            Need(new[]{b.Start,b.Duration,b.Speed,b.SourceFrom,b.SourceTo,b.Scale,b.OffsetX,b.OffsetY,b.PivotX,b.PivotY,b.Intensity}.All(double.IsFinite)&&b.Start>=0&&b.Duration is >=.01 and <=120&&b.Speed is >=.05 and <=10&&b.End<=120,"Tempo/velocidade do clip inválido.");
            Need(b.SourceFrom>=0&&b.SourceTo<=1&&b.SourceFrom<b.SourceTo&&b.Scale is >=.05 and <=5&&Math.Abs(b.OffsetX)<=500&&Math.Abs(b.OffsetY)<=500&&b.PivotX is >=0 and <=1&&b.PivotY is >=0 and <=1&&b.Intensity is >=0 and <=3,"Transformação/trecho do clip inválido.");
        }
        foreach(string actor in new[]{"player","enemy"}){var bodies=Blocks.Where(b=>b.Enabled&&b.Track==actor).OrderBy(b=>b.Start).ToArray();
        for(int i=1;i<bodies.Length;i++)Need(bodies[i].Start>=bodies[i-1].End-.00001,"Dois clips do mesmo corpo não podem ocupar o mesmo tempo. Outras trilhas podem se sobrepor.");}
        foreach(var marker in Markers)Need(double.IsFinite(marker.Time)&&marker.Time>=0&&marker.Time<=120,"Tempo de marcador inválido.");
        Need(Contact>=.003&&Marker("roll").Time<=Contact&&Contact<Duration-.001,"Rolagem/contato fora de ordem.");
        Need(Marker("anticipation").Time<=Marker("preparation").Time&&Marker("preparation").Time<=Marker("approach").Time&&Marker("approach").Time<=Contact,"Preparação e aproximação devem preceder o contato.");
        Need(Marker("recovery").Time>=Contact,"Recuperação deve suceder contato/impacto.");
        if(IsClash){Need(Math.Abs(Marker("result").Time-Marker("contact").Time)<.00001,"Resultado e contato são o mesmo instante lógico do Clash.");if(Variant=="destroyed")Need(Marker("destruction").Time>=Contact&&Marker("destruction").Time<=Marker("recovery").Time,"Destruição deve ocorrer entre contato e recuperação.");}
        else Need(Math.Abs(Marker("contact").Time-Marker("impact").Time)<.00001,"Contato e Hit/Guard usam o mesmo impacto ofensivo.");
    }
}
public sealed class ChoreographySettings {
    public bool PreferEncounterOverrides {get;set;}
    public int Version {get;set;}=1;
    public List<ChoreographyRecipe> Recipes {get;set;}=[];
    public Dictionary<string,string> DashAnimations {get;set;}=[];
    public void Validate(){if(Version!=1)throw new InvalidDataException("Versão de coreografia incompatível.");foreach(var r in Recipes)r.Validate();if(Recipes.Select(r=>(r.Actor,r.Character,r.Skill,r.Coin,r.Variant)).Distinct().Count()!=Recipes.Count)throw new InvalidDataException("Coreografias duplicadas para o mesmo slot.");}
}
