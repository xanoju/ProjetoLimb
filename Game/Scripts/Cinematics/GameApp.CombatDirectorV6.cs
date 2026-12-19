using Godot;
using Threadbound.Presentation;

public partial class GameApp {
    private CombatDirectorV6? directorV6;
    private string? pendingDirectorCharacter;
    private sealed record DirectorTestContext(CombatDirectorV6 Director,DuelView? PreviousDuel,StringName PreviousName,Node.ProcessModeEnum PreviousProcessMode);
    private DirectorTestContext? directorTest;
    private void ShowCombatManager(){
        if(directorTest is not null){ReturnToCombatDirector();return;}
        if(OS.GetCmdlineUserArgs().Any(a=>a is "--shared-combat-audit" or "--combat-manager-audit" or "--manager-resize-audit" or "--manual-clash-audit" or "--cinematic-hud-manager-audit" or "--cinematic-hud-profile-audit" or "--legacy-combat-manager")){ShowLegacyCombatManager();return;}
        if(IsInstanceValid(directorV6)||duelView?.Busy==true)return;
        var expedition=IsInstanceValid(duelView)?null:duelExpedition;
        if(expedition is not null&&(expedition.Battle is not null||expedition.Defeated||expedition.Completed||db.Nodes.Single(n=>n.Id==expedition.CurrentNode).Kind!="Battle")){Notice("Configure o encontro antes de iniciar a batalha salva.");return;}
        string path=CombatCinemaStore.EncounterPath(ProjectSettings.GlobalizePath("res://"));
        var profile=duelView?.CinematicState.Profile.Copy()??expedition?.Profiles.GetValueOrDefault(expedition.CurrentNode)?.Copy()??selectedCinema?.Copy()??(File.Exists(path)?CombatCinemaStore.Load(path):CombatCinemaStore.Preset("Clash cinematográfico"));
        if(duelView?.PlayerCharacterId is{Length:>0} id)profile.Ally.Character=id;
        if(duelView?.EnemyCharacterId is{Length:>0} eid)profile.Enemy.Character=eid;
        if(pendingDirectorCharacter is{} requested){profile.Ally.Character=requested;pendingDirectorCharacter=null;}
        if(expedition is not null){profile.Ally.Character=expedition.Player;profile.Enemy.Character=expedition.Opponents[expedition.CurrentNode];}
        else{
            profile.Ally.Character=ResolveAvailableCombatCharacter(profile.Ally.Character);
            profile.Enemy.Character=ResolveAvailableCombatCharacter(profile.Enemy.Character,profile.Ally.Character);
        }
        directorRefreshesDuelOnClose=false;directorV6=new CombatDirectorV6{Profile=profile,LockedRoster=expedition is null?null:(expedition.Player,expedition.Opponents[expedition.CurrentNode])};
        if(pendingDirectorSelection is{} initial){directorV6.InitialSkillId=initial.Skill;directorV6.InitialCoin=initial.Coin;directorV6.InitialFace=initial.Face;pendingDirectorSelection=null;}
        directorV6.ReturnToCharacterEditorOnClose=IsInstanceValid(directorParentStudio);
        string? directorWorkbenchAudit=OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--director-workbench-audit="))?["--director-workbench-audit=".Length..];
        if(directorWorkbenchAudit is not null)directorV6.PrepareUiEvidence(directorWorkbenchAudit);
        AddChild(directorV6);if(IsInstanceValid(duelView))duelView!.SetSuspendedForOverlay(true);
        if(directorWorkbenchAudit is not null){var director=directorV6;Callable.From(()=>director.RunUiWorkbenchAudit(directorWorkbenchAudit)).CallDeferred();}
        void Close(){if(ReturnToCharacterStudio())return;var previous=directorV6;directorV6=null;if(IsInstanceValid(previous)){RemoveChild(previous!);previous!.QueueFree();}if(IsInstanceValid(duelView)){if(directorRefreshesDuelOnClose)duelView!.RefreshEditedVisuals();duelView!.SetSuspendedForOverlay(false);}}
        directorV6.Closed+=Close;
        directorV6.Applied+=p=>{selectedCinema=p.Copy();if(expedition is not null){expedition.Profiles[expedition.CurrentNode]=p.Copy();SaveDuelExpedition();}if(IsInstanceValid(duelView))duelView!.ApplyCinematic(p);};
        directorV6.PlayRequested+=p=>{
            selectedCinema=p.Copy();selectedDuelCharacter=p.Ally.Character;
            var source=directorV6;
            pendingAuthoringPractice=new DuelView.AuthoringPractice(source.PlayerSkillIndex,source.EnemySkillIndex,source.TestFaces);
            var previous=IsInstanceValid(duelView)?duelView:null;
            directorTest=new(source,previous,previous?.Name??"DuelMode2",previous?.ProcessMode??Node.ProcessModeEnum.Inherit);
            source.SuspendForDuelTest();
            if(previous is not null){previous.Name="DirectorPreviousDuel";previous.SetSuspendedForOverlay(true);previous.ProcessMode=Node.ProcessModeEnum.Disabled;}
            duelView=null;ShowDuel();
        };
        directorV6.LegacyRequested+=p=>{selectedCinema=p.Copy();Close();ShowLegacyCombatManager();};
        directorV6.MosaicEditorRequested+=p=>{selectedCinema=p.Copy();Close();ShowLegacyCombatManager(openMosaicTab: true);};
        directorV6.EditCharacterRequested+=id=>{if(IsInstanceValid(directorParentStudio)){Close();return;}selectedCinema=directorV6.Profile.Copy();characterEditorParentDirector=directorV6;pendingStudioSelection=(directorV6.AuthoringSkillId,directorV6.AuthoringCoin,directorV6.AuthoringFace);directorV6.SuspendForDuelTest();OpenCharacterEditor(false,id);};
    }
    private bool ReturnToCombatDirector(){
        if(directorTest is not{} test)return false;
        var closing=duelView;duelView=null;
        if(IsInstanceValid(closing)){RemoveChild(closing!);closing!.QueueFree();}
        directorTest=null;
        if(IsInstanceValid(test.PreviousDuel)){duelView=test.PreviousDuel;duelView!.Name=test.PreviousName;duelView.ProcessMode=test.PreviousProcessMode;duelView.SetSuspendedForOverlay(true);}
        if(IsInstanceValid(test.Director))test.Director.ResumeAfterDuelTest();
        return true;
    }
    private DuelView.AuthoringPractice? pendingAuthoringPractice;

    internal static string ResolveAvailableCombatCharacter(string? preferred, params string?[] exclude)
    {
        var excluded = new HashSet<string>(exclude.Where(x => !string.IsNullOrWhiteSpace(x))!, StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(preferred) && !excluded.Contains(preferred) && CombatActorVisualsHaveValidIdle(preferred))
            return preferred;

        string lib = ProjectSettings.GlobalizePath("res://CharacterLibrary");
        string[] seededOrder = ["paladino_duelo", "brawler_robot"];
        IEnumerable<string> DiskIds() => Directory.Exists(lib)
            ? Directory.GetFiles(lib, "*.json").Order().Select(p => Path.GetFileNameWithoutExtension(p)!)
            : [];

        var candidates = seededOrder.Concat(DiskIds()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        foreach (string id in candidates)
        {
            if (!excluded.Contains(id) && CombatActorVisualsHaveValidIdle(id))
                return id;
        }
        foreach (string id in candidates)
        {
            if (CombatActorVisualsHaveValidIdle(id))
                return id;
        }
        return candidates.FirstOrDefault(id => File.Exists(CharacterLibrary.PathFor(lib, id))) ?? preferred ?? "paladino_duelo";
    }

    private static bool CombatActorVisualsHaveValidIdle(string? characterId)
    {
        if (string.IsNullOrWhiteSpace(characterId)) return false;
        try
        {
            string lib = ProjectSettings.GlobalizePath("res://CharacterLibrary");
            var doc = CharacterLibrary.Read(lib, characterId);
            string idleId = doc["idle_animation"]?.ToString() ?? "";
            var anim = doc["animations"]?.AsArray().FirstOrDefault(a => a?["id"]?.ToString() == idleId);
            string sprite = anim?["frames"]?[0]?["sprite"]?.ToString() ?? "";
            return sprite.Length > 0 && File.Exists(ProjectSettings.GlobalizePath(sprite));
        }
        catch { return false; }
    }
}
