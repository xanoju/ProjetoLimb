using Godot;
using System.Text.Json.Nodes;
using Threadbound.Core.Duel;
using Threadbound.Presentation;

// Tool previews execute the normal DuelView and Core in an isolated session.
public partial class DuelView {
    // Read-only diagnostics shared by real combat and tool previews.
    public string GetCombatDiagnostics()=>System.Text.Json.JsonSerializer.Serialize(new{
        PlayerCharacterId,EnemyCharacterId,IsDirectorTest,Busy,Paused=paused,Time=PreviewTime,
        Phase=Session.Phase,Round=Session.Round,Journal=Session.Journal,
        Presented=presented,Display=displayed,Cues=PreviewCues,RenderedSprites,Contacts=visualContactTrace,Warnings=presentationWarnings,AnimationFrames=characterPresentationFrames,
        Camera=new{cinema.Phase,cinema.PlayerX,cinema.EnemyX,cinema.PlayerY,cinema.EnemyY}
    },Threadbound.Presentation.CombatCinemaProfile.Json);
    public sealed record AuthoringPractice(int PlayerSkill,int EnemySkill,string Faces);
    public AuthoringPractice? PracticeSelection {get;init;}
    public bool IsToolPreview { get; init; }
    public JsonObject? PlayerDocumentOverride { get; init; }
    public JsonObject? EnemyDocumentOverride { get; init; }
    public bool PreviewStopAfterDash {get;set;}
    public bool PreviewPauseAfterAction { get; set; }
    public double PreviewTime { get; private set; }
    public DuelCatalog PreviewCatalog => catalog;
    public sealed record PreviewCue(double Time,string Marker,string Actor,int Coin,string Clip);
    public readonly List<PreviewCue> PreviewCues=[];
    public sealed record SpriteProbe(string Key,int Frame,string Path);
    public readonly Dictionary<string,SpriteProbe> RenderedSprites=[];
    private int previewPlayerSkill,previewEnemySkill;
    private string previewFaces="";
    private DeckCardDefinition[]? practicePlayerDeck,practiceEnemyDeck;
    private void RestorePracticeDecks(){
        static DeckCardDefinition Copy(DeckCardDefinition card)=>new(){Id=card.Id,SkillId=card.SkillId};
        practicePlayerDeck??=catalog.Player.Deck.Select(Copy).ToArray();
        practiceEnemyDeck??=catalog.Enemy.Deck.Select(Copy).ToArray();
        catalog.Player.Deck=practicePlayerDeck.Select(Copy).ToList();
        catalog.Enemy.Deck=practiceEnemyDeck.Select(Copy).ToList();
    }
    private sealed class PreviewRandom(string faces):IDuelRandom {
        private readonly DuelRandom fallback=new(771);private int next;
        public double Next()=>next<faces.Length?(faces[next++]=='H'?.0001:.9999):fallback.Next();
    }
    public void StartToolPreview(int playerSkill,int enemySkill,string faces=""){
        if(!IsToolPreview)throw new InvalidOperationException("Esta operação pertence à prévia.");
        ConfigurePractice(playerSkill,enemySkill,faces,true);
    }
    public void RefreshToolPresentation(CombatCinemaProfile profile,int playerSkill,int enemySkill,string faces,bool simulate){
        if(!IsToolPreview)throw new InvalidOperationException("Atualização incremental somente na prévia.");
        Busy=false;ApplyCinematic(profile);
        backdrop=IAPunkArt.Arena(profile.Background, IsCampaignEncounter) ?? GD.Load<Texture2D>(profile.Background);
        if(simulate)StartToolPreview(playerSkill,enemySkill,faces);
        else {RestorePracticeDecks();StartNew(771);PreviewTime=0;PreviewCues.Clear();RenderedSprites.Clear();}
        SetToolPaused(true);
    }
    private void ConfigurePractice(int playerSkill,int enemySkill,string faces,bool resolve){
        previewPlayerSkill=playerSkill;previewEnemySkill=enemySkill;previewFaces=faces;
        RestorePracticeDecks();
        catalog.Player.Deck=[new(){Id=catalog.Player.Deck.FirstOrDefault(c=>c.SkillId==catalog.Player.Skills[playerSkill])?.Id??"preview-card",SkillId=catalog.Player.Skills[playerSkill]}];
        catalog.Enemy.Deck=[new(){Id=catalog.Enemy.Deck.FirstOrDefault(c=>c.SkillId==catalog.Enemy.Skills[enemySkill])?.Id??"preview-card",SkillId=catalog.Enemy.Skills[enemySkill]}];
        Busy=false;StartNew(771);clock=age=0;contactAt=impactTime=attackTime=-100;
        ResetRulerChoreography();
        Session=new DuelSession(catalog,771,new PreviewRandom(faces));
        displayed=Session.Snapshot();shownIntent=Session.Intent;
        presented.Clear();presented.AddRange(Session.Journal);
        Session.SelectCards("player",[Session.Cards("player").First(c=>c.State==CardZone.HAND).Id]);
        displayed=Session.Snapshot();
        PreviewTime=0;PreviewCues.Clear();RenderedSprites.Clear();
        if(resolve)StartDirectedPlayback(Session.ResolveSelected());UpdateControls();
    }
    public void SetToolPaused(bool value){paused=value;}
    public void SetToolSpeed(int level)=>SetSpeedLevel(level);
    public void AdvanceToolPreview(double delta){
        if(!IsToolPreview)throw new InvalidOperationException("Relógio externo somente na prévia.");
        if(!paused&&Busy)PreviewTime+=delta;
        clashDirector?.StepToolClock(delta);
        _Process(delta);
        AdvancePresentationPlayers(delta);
        UpdateRulerPositions();
    }
    private void AdvancePresentationPlayers(double delta){foreach(var rig in motionRigs.Values)AdvanceCoinResult(rig,delta);}
    public void StepToolFrame(){
        bool stop=PreviewPauseAfterAction;PreviewPauseAfterAction=false;paused=false;
        AdvanceToolPreview(1.0/60);paused=true;PreviewPauseAfterAction=stop;
        if(hudRoot is not null&&displayed is not null)PrepareArenaRender();
    }
    private void RunToolSeek(Action body){
        suppressToolSeekRedraw=true;
        if(clashDirector is not null)clashDirector.SuppressVfxSpawn=true;
        try{body();if(hudRoot is not null&&displayed is not null)PrepareArenaRender();}
        finally{suppressToolSeekRedraw=false;if(clashDirector is not null)clashDirector.SuppressVfxSpawn=false;}
        preparedRenderProcessFrame=ulong.MaxValue;
        QueueRedraw();
    }
    public void SeekToolPreview(double time){
        bool stop=PreviewPauseAfterAction;PreviewPauseAfterAction=false;
        StartToolPreview(previewPlayerSkill,previewEnemySkill,previewFaces);
        double left=Math.Max(0,time);
        int maxSteps=Math.Min(3600,(int)Math.Ceiling(left*60)+120),steps=0;
        RunToolSeek(()=>{while(left>0&&Busy&&steps++<maxSteps){double dt=Math.Min(1.0/60,left);AdvanceToolPreview(dt);left-=dt;}});
        paused=true;PreviewPauseAfterAction=stop;
    }
    public void SeekNextToolCue(int count){
        RunToolSeek(()=>{int steps=0;while(Busy&&PreviewCues.Count==count&&steps++<3600)AdvanceToolPreview(1.0/60);});
    }
    private void CaptureSpriteProbe(string key,int index){
        if(editorVisuals?.TryGetValue(key,out var clip)!=true)return;
        RenderedSprites[key.StartsWith("enemy",StringComparison.Ordinal)?"enemy":"player"]=
            new(key,index,clip!["frames"]![index]!["sprite"]!.GetValue<string>());
    }
}
