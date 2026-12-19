using Godot;
using System.Text.Json;

public partial class CharacterStudio {
    public string? InitialSkillId;
    public int InitialCoin=1;
    public string InitialFace="heads";
    public bool ReturnToDirectorOnExit;
    public string CurrentSkillId=>Skill is{} skill?S(skill,"id"):"";
    public int CurrentCoin=>selectedCoin+1;
    public string CurrentFace=>side;
    private string? lastSavedCharacterId;
    private Window.ContentScaleModeEnum previousScaleMode;
    private void SelectNavigationContext(string? skill,int coin,string face){
        selectedSkill=Enumerable.Range(0,Skills.Count).FirstOrDefault(i=>S(Skills[i]!,"id")==skill);
        selectedCoin=Skill is{} sk?Math.Clamp(coin-1,0,Math.Max(0,sk["coins"]!.AsArray().Count-1)):0;
        side=face is "heads" or "tails" or "victory"?face:"heads";
        ResetCoinEditorSelection();
    }
    // Called only after ConfirmLeave accepted save/discard, or while resuming a
    // suspended editor. Reload disk so a discarded draft cannot overwrite it later.
    public bool ReloadSavedForNavigation(string fallback,string skill,int coin,string face,bool requireSkills,bool preferFallback=false){
        try{
            string id=preferFallback&&fallback.Length>0?fallback:CurrentCharacterId??"";
            if(id.Length==0||!File.Exists(CharacterLibrary.PathFor(Root,id)))id=fallback.Length>0?fallback:lastSavedCharacterId??"";
            if(id.Length==0||!File.Exists(CharacterLibrary.PathFor(Root,id))){Report("Salve a ficha antes de abrir o Director.",true);return false;}
            var saved=CharacterLibrary.Read(Root,id);
            if(requireSkills&&(saved["skills"]!.AsArray().Count==0||CharacterLibrary.Validate(saved,GameRoot).Count>0)){Report("Crie e salve uma skill válida antes de abrir o Director.",true);return false;}
            doc=saved;dirty=false;lastSavedCharacterId=id;SelectNavigationContext(skill,coin,face);RefreshAll();return true;
        }catch(Exception e){Report("Não foi possível retomar a ficha: "+e.Message,true);return false;}
    }
    public void SuspendForDirector(){GetViewport().GuiGetFocusOwner()?.ReleaseFocus();Hide();ProcessMode=ProcessModeEnum.Disabled;}
    public void ResumeAfterDirector(){
        ProcessMode=ProcessModeEnum.Inherit;var window=GetWindow();window.ContentScaleMode=Window.ContentScaleModeEnum.CanvasItems;window.ContentScaleSize=new(1680,945);window.ContentScaleAspect=Window.ContentScaleAspectEnum.Expand;window.Title="Threadbound — Editor de Personagens e Skills";Show();Fit();
        Report("Dados salvos no Director incorporados à ficha.");
    }
    public string GetAuthoringNavigationDiagnostics()=>JsonSerializer.Serialize(new{Instance=GetInstanceId(),Character=CurrentCharacterId,Skill=CurrentSkillId,Coin=CurrentCoin,Face=CurrentFace,Dirty=dirty,Visible=IsVisibleInTree(),ReturnToDirectorOnExit});
}
