using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Threadbound.Core;

public sealed class AgentProgress { public int Level { get; set; }=5; public int Xp { get; set; } public int Hp { get; set; } public int Sanity { get; set; } }
public sealed class CampaignState {
    public int Version { get; set; }=1;
    public uint Seed { get; set; }=2048;
    public string CurrentNode { get; set; }="gate";
    public List<string> Visited { get; set; }=[];
    public List<string> Team { get; set; }=[];
    public Dictionary<string,AgentProgress> Agents { get; set; }=[];
    public Dictionary<string,int> Inventory { get; set; }=new(){{"tonic",2}};
    public Dictionary<Affinity,int> Resources { get; set; }=[];
    public Dictionary<string,int> SkillUpgrades { get; set; }=[];
    public int Money { get; set; }=30;
    public bool HasRelic { get; set; }
    public bool Completed { get; set; }
    public BattleState? ActiveBattle { get; set; }
    public int ClearedEncounters { get; set; }
}
public static class Campaign {
    public static CampaignState New(Database db,uint seed=2048) => new(){Seed=seed,Team=db.Characters.Take(3).Select(x=>x.Id).ToList(),Agents=db.Characters.ToDictionary(x=>x.Id,x=>new AgentProgress{Level=x.Level,Hp=x.MaxHp})};
    public static BattleSession BeginBattle(Database db,CampaignState campaign,string? encounter=null) {
        if(campaign.ActiveBattle is not null)return new(BattleData(db,campaign),campaign.ActiveBattle);
        var node=db.Nodes.First(x=>x.Id==campaign.CurrentNode);
        string id=encounter??(node.EncounterPool.Count==0?node.Encounter:node.EncounterPool[new SeededRandom(campaign.Seed+(uint)campaign.ClearedEncounters).Between(0,node.EncounterPool.Count-1)]);
        var battle=new BattleSession(BattleData(db,campaign),id,campaign.Team,campaign.Seed+(uint)campaign.ClearedEncounters*7919,campaign.Agents.ToDictionary(x=>x.Key,x=>x.Value.Level),campaign.Resources,true);
        foreach(var u in battle.State.Units.Where(x=>x.Ally)) {
            var progress=campaign.Agents[u.DefinitionId];u.Hp=Math.Clamp(progress.Hp,0,u.MaxHp);u.Sanity=progress.Sanity;
            if(campaign.HasRelic)battle.AddStatus(u,StatusKind.Poise,3,3);
        }
        if(!battle.State.Units.Any(x=>x.Ally&&x.Alive))throw new InvalidOperationException("Equipe sem agentes vivos; use descanso/tônico ou reinicie");
        battle.StartRound();campaign.ActiveBattle=battle.CloneState();return battle;
    }
    internal static Database BattleData(Database db,CampaignState campaign) {
        var copy=JsonSerializer.Deserialize<Database>(JsonSerializer.Serialize(db,Json.Options),Json.Options)!;
        foreach(var s in copy.Skills)s.BasePower+=campaign.SkillUpgrades.GetValueOrDefault(s.Id);
        return copy;
    }
    public static void CommitVictory(Database db,CampaignState c,BattleSession battle) {
        if(battle.State.Phase!=BattlePhase.Won)throw new InvalidOperationException("Encontro não vencido");
        if(c.Visited.Contains(c.CurrentNode))throw new InvalidOperationException("Recompensa já recebida");
        c.Resources=new(battle.State.Resources);c.ClearedEncounters++;c.Money+=db.Encounter(battle.State.EncounterId).Reward;
        foreach(var u in battle.State.Units.Where(x=>x.Ally)) {
            var p=c.Agents[u.DefinitionId];p.Hp=u.Hp;p.Sanity=u.Sanity;p.Xp+=20;
            if(p.Xp>=p.Level*4){p.Xp-=p.Level*4;p.Level++;if(p.Hp>0)p.Hp+=8;}
        }
        c.ActiveBattle=null;CompleteNode(db,c);
    }
    public static void CompleteNode(Database db,CampaignState c,string? next=null) {
        var node=db.Nodes.First(x=>x.Id==c.CurrentNode);
        if(c.Visited.Contains(node.Id))throw new InvalidOperationException("Nó já concluído");
        if(next is not null&&!node.Next.Contains(next))throw new ArgumentException("Aresta de mapa inválida");
        c.Visited.Add(node.Id);c.ActiveBattle=null;
        if(node.Next.Count==0){c.Completed=true;return;}
        c.CurrentNode=next??node.Next[0];
    }
    public static void Rest(Database db,CampaignState c) {
        foreach(var (id,p) in c.Agents){p.Hp=db.Unit(id).MaxHp+(p.Level-db.Unit(id).Level)*8;p.Sanity=0;}
    }
    public static bool BuyTonic(CampaignState c) {if(c.Money<15||c.ActiveBattle is not null)return false;c.Money-=15;c.Inventory["tonic"]=c.Inventory.GetValueOrDefault("tonic")+1;return true;}
    public static bool UseTonic(Database db,CampaignState c,string id) {
        if(c.ActiveBattle is not null||c.Inventory.GetValueOrDefault("tonic")<1)return false;
        var p=c.Agents[id];int max=db.Unit(id).MaxHp+(p.Level-db.Unit(id).Level)*8;if(p.Hp>=max)return false;
        c.Inventory["tonic"]--;p.Hp=Math.Min(max,p.Hp+40);return true;
    }
    public static bool Upgrade(Database db,CampaignState c,string agent) {
        if(c.Money<30||c.ActiveBattle is not null)return false;
        var s=db.Unit(agent).Skills.First(x=>db.Skill(x).Kind==SkillKind.Attack);
        if(c.SkillUpgrades.GetValueOrDefault(s)>=3)return false;
        c.Money-=30;c.SkillUpgrades[s]=c.SkillUpgrades.GetValueOrDefault(s)+1;return true;
    }
}
public sealed class SaveRepository(string path) {
    public string Path { get; }=System.IO.Path.GetFullPath(path);
    public void Save(CampaignState state) {
        var payload=JsonSerializer.Serialize(state,Json.Options);
        var envelope=new SaveEnvelope {Payload=payload,Sha256=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)))};
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        string temp=Path+".tmp";File.WriteAllText(temp,JsonSerializer.Serialize(envelope,Json.Options));File.Move(temp,Path,true);
    }
    public CampaignState Load(Database db) {
        var e=JsonSerializer.Deserialize<SaveEnvelope>(File.ReadAllText(Path),Json.Options)??throw new InvalidDataException("Save ausente");
        if(e.Version!=1||Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(e.Payload)))!=e.Sha256)throw new InvalidDataException("Save inválido ou corrompido");
        var c=JsonSerializer.Deserialize<CampaignState>(e.Payload,Json.Options)??throw new InvalidDataException("Payload inválido");
        if(c.Version!=1||c.Team.Count is <1 or >3||c.Team.Distinct().Count()!=c.Team.Count||c.Team.Any(x=>!db.Characters.Any(u=>u.Id==x))||!db.Nodes.Any(x=>x.Id==c.CurrentNode)||c.Money<0)throw new InvalidDataException("Schema do save inválido");
        foreach(var id in c.Team)if(!c.Agents.ContainsKey(id))throw new InvalidDataException("Agente ausente");
        if(c.Inventory.Values.Any(v=>v<0)||c.Resources.Values.Any(v=>v<0)||c.Visited.Distinct().Count()!=c.Visited.Count||c.Visited.Any(id=>!db.Nodes.Any(n=>n.Id==id))||c.SkillUpgrades.Any(x=>!db.Skills.Any(s=>s.Id==x.Key)||x.Value is <0 or >3))throw new InvalidDataException("Progresso inválido");
        foreach(var (id,p) in c.Agents){var d=db.Characters.FirstOrDefault(x=>x.Id==id)??throw new InvalidDataException("Agente desconhecido");if(p.Level is <1 or >100||p.Xp<0||p.Hp<0||p.Hp>d.MaxHp+(p.Level-d.Level)*8||p.Sanity is <-45 or >45)throw new InvalidDataException("Atributos salvos inválidos");}
        if(c.ActiveBattle is not null)_=new BattleSession(Campaign.BattleData(db,c),c.ActiveBattle);
        return c;
    }
    public bool Exists => File.Exists(Path);
    private sealed class SaveEnvelope {public int Version { get; set; }=1;public string Payload { get; set; }="";public string Sha256 { get; set; }="";}
}
