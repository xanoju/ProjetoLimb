using Godot;
using Threadbound.Presentation;

public partial class GameApp {
    private CombatManagerView? combatManager;
    private CombatCinemaProfile? selectedCinema;
    private void ShowLegacyCombatManager(bool openMosaicTab = false){
        if(IsInstanceValid(combatManager)||duelView?.Busy==true)return;
        var expedition=IsInstanceValid(duelView)?null:duelExpedition;
        if(expedition is not null&&(expedition.Battle is not null||expedition.Defeated||expedition.Completed||db.Nodes.Single(n=>n.Id==expedition.CurrentNode).Kind!="Battle")){
            Notice("Configure a cinematografia em um nó de batalha antes de iniciar o encontro salvo.");return;
        }
        string path=CombatCinemaStore.EncounterPath(ProjectSettings.GlobalizePath("res://"));
        string? overridePath=OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--cinematic-profile="))?["--cinematic-profile=".Length..];
        var profile=overridePath is not null?CombatCinemaStore.Load(overridePath):
            duelView?.CinematicState.Profile.Copy()??expedition?.Profiles.GetValueOrDefault(expedition.CurrentNode)?.Copy()??
            selectedCinema?.Copy()??(File.Exists(path)?CombatCinemaStore.Load(path):CombatCinemaStore.Preset("Clash cinematográfico"));
        if(overridePath is null&&!File.Exists(path)&&selectedCinema is null)profile.Enabled=true;
        if(duelView?.PlayerCharacterId is{Length:>0} character)profile.Ally.Character=character;
        if(expedition is not null){profile.Ally.Character=expedition.Player;profile.Enemy.Character=expedition.Opponents[expedition.CurrentNode];}
        else{
            profile.Ally.Character=ResolveAvailableCombatCharacter(profile.Ally.Character);
            profile.Enemy.Character=ResolveAvailableCombatCharacter(profile.Enemy.Character,profile.Ally.Character);
        }
        combatManager=new CombatManagerView{Profile=profile,LockedRoster=expedition is null?null:(expedition.Player,expedition.Opponents[expedition.CurrentNode])};
        AddChild(combatManager);
        if(openMosaicTab)combatManager.OpenMosaicTab();
        if(IsInstanceValid(duelView))duelView!.SetSuspendedForOverlay(true);
        void Close(){
            var old=combatManager;combatManager=null;
            if(IsInstanceValid(old)){RemoveChild(old!);old!.QueueFree();}
            if(IsInstanceValid(duelView))duelView!.SetSuspendedForOverlay(false);
        }
        combatManager.Closed+=Close;
        combatManager.Applied+=p=>{
            selectedCinema=p;
            if(expedition is not null){expedition.Profiles[expedition.CurrentNode]=p.Copy();SaveDuelExpedition();}
            if(IsInstanceValid(duelView))duelView!.ApplyCinematic(p);
        };
        combatManager.PlayRequested+=p=>{
            selectedCinema=p;selectedDuelCharacter=p.Ally.Character;Close();
            if(expedition is not null){LaunchDuelExpedition();return;}
            if(IsInstanceValid(duelView)){var old=duelView;duelView=null;RemoveChild(old!);old!.QueueFree();}
            ShowDuel();
        };
    }
}
