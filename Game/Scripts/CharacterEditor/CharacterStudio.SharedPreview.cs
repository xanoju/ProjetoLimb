using Godot;
using Threadbound.Presentation;
public partial class CharacterStudio {
    public CombatCinemaProfile? PreviewProfile;
    private void OpenSharedCombatPreview(){
        if(Skill is null)return;
        var errors=CharacterLibrary.Validate(doc,GameRoot);
        if(errors.Count>0){ShowValidation(errors);return;}
        var modal=Modal("PRÉVIA INTEGRADA · MESMO MOTOR E SPRITES DO DUELO",1580,885,out var body);
        string path=CombatCinemaStore.EncounterPath(GameRoot);
        var profile=PreviewProfile?.Copy()??(File.Exists(path)?CombatCinemaStore.Load(path):CombatCinemaStore.Preset("Clash cinematográfico"));
        profile.Ally.Character=S(doc,"id");
        var view=Place(new SharedCombatPreview{Profile=profile,PlayerDocument=doc.DeepClone().AsObject(),PlayerSkill=selectedSkill},body,20,76,1540,785);
        view.Closed+=()=>{PreviewProfile=view.Profile.Copy();CloseModal(modal);};
    }
}
