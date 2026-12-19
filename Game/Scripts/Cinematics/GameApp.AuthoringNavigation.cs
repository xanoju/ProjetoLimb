using Godot;

public partial class GameApp {
    private CombatDirectorV6? characterEditorParentDirector;
    private CharacterStudio? directorParentStudio;
    private (string Skill,int Coin,string Face)? pendingStudioSelection,pendingDirectorSelection;
    private bool directorRefreshesDuelOnClose;

    private void ReturnEditorToDirector(bool test,bool followSelection){
        var parent=characterEditorParentDirector;var closing=characterStudio;
        if(!IsInstanceValid(parent)||!IsInstanceValid(closing))return;
        if(!closing!.ReloadSavedForNavigation(parent!.AuthoringCharacterId,closing.CurrentSkillId,closing.CurrentCoin,closing.CurrentFace,true))return;
        if(!parent.ReloadAfterCharacterEditor(closing.CurrentCharacterId!,closing.CurrentSkillId,closing.CurrentCoin,closing.CurrentFace,followSelection||test))return;
        directorRefreshesDuelOnClose|=parent.LastEditorReloadChanged;
        selectedCinema=parent.Profile.Copy();selectedDuelCharacter=parent.AuthoringCharacterId;
        characterStudio=null;characterEditorParentDirector=null;RemoveChild(closing);closing.QueueFree();
        parent.ResumeAfterCharacterEditor(test);
    }
    private bool ReturnToCharacterStudio(){
        var parent=directorParentStudio;var closing=directorV6;
        if(!IsInstanceValid(parent))return false;
        if(!IsInstanceValid(closing))return true;
        if(!parent!.ReloadSavedForNavigation(closing!.AuthoringCharacterId,closing.AuthoringSkillId,closing.AuthoringCoin,closing.AuthoringFace,false,true))return true;
        selectedCinema=closing.Profile.Copy();parent.PreviewProfile=selectedCinema.Copy();
        directorV6=null;directorParentStudio=null;RemoveChild(closing);closing.QueueFree();parent.ResumeAfterDirector();return true;
    }
    private void OpenDirectorFromStudio(){
        var source=characterStudio;if(!IsInstanceValid(source))return;
        if(IsInstanceValid(characterEditorParentDirector)){ReturnEditorToDirector(false,true);return;}
        if(!source!.ReloadSavedForNavigation("",source.CurrentSkillId,source.CurrentCoin,source.CurrentFace,true))return;
        selectedCinema=source.PreviewProfile?.Copy()??selectedCinema??CombatCinemaStore.Preset("Clash cinematográfico");
        selectedCinema.Ally.Character=source.CurrentCharacterId!;pendingDirectorCharacter=source.CurrentCharacterId;
        pendingDirectorSelection=(source.CurrentSkillId,source.CurrentCoin,source.CurrentFace);directorParentStudio=source;source.SuspendForDirector();
        try{ShowCombatManager();}
        finally{if(!IsInstanceValid(directorV6)){directorParentStudio=null;pendingDirectorSelection=null;pendingDirectorCharacter=null;source.ResumeAfterDirector();}}
    }
}
