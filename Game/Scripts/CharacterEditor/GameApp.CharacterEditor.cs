using Godot;

public partial class GameApp {
    private CharacterStudio? characterStudio;
    private void ShowCharacterEditor()=>OpenCharacterEditor(false);
    private void OpenCharacterEditor(bool video)=>OpenCharacterEditor(video,null);
    private void OpenCharacterEditor(bool video,string? characterId) {
        if (IsInstanceValid(characterStudio)) return;
        bool returnToDuel=IsInstanceValid(duelView);
        if(returnToDuel){if(duelView!.Busy)return;duelView.Hide();duelView.SetProcess(false);duelView.SetProcessInput(false);}
        characterStudio = new CharacterStudio{OpenImporterOnReady=video,InitialCharacterId=characterId??duelView?.PlayerCharacterId??duelExpedition?.Player,PreviewProfile=duelView?.CinematicState.Profile.Copy()??selectedCinema?.Copy(),InitialSkillId=pendingStudioSelection?.Skill,InitialCoin=pendingStudioSelection?.Coin??1,InitialFace=pendingStudioSelection?.Face??"heads",ReturnToDirectorOnExit=IsInstanceValid(characterEditorParentDirector)};pendingStudioSelection=null;
        string? workbenchAudit=OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--character-workbench-audit="))?["--character-workbench-audit=".Length..];
        string? frameXyAudit=OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--frame-xy-audit="))?["--frame-xy-audit=".Length..];
        string? multiVfxSoundAudit=OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--multi-vfx-sound-audit="))?["--multi-vfx-sound-audit=".Length..];
        if(workbenchAudit is not null)characterStudio.PrepareUiEvidence(workbenchAudit);
        else if(frameXyAudit is not null)characterStudio.PrepareUiEvidence(frameXyAudit);
        else if(multiVfxSoundAudit is not null)characterStudio.PrepareUiEvidence(multiVfxSoundAudit);
        AddChild(characterStudio);
        if(workbenchAudit is not null){var studio=characterStudio;Callable.From(()=>studio.RunUiWorkbenchAudit(workbenchAudit)).CallDeferred();}
        if(frameXyAudit is not null){var studio=characterStudio;Callable.From(()=>studio.RunFrameXyAudit(frameXyAudit)).CallDeferred();}
        if(multiVfxSoundAudit is not null){var studio=characterStudio;Callable.From(()=>studio.RunMultiVfxSoundAudit(multiVfxSoundAudit)).CallDeferred();}
        void Close(bool test){
            if(IsInstanceValid(characterEditorParentDirector)){ReturnEditorToDirector(test,false);return;}
            var closing = characterStudio;
            if(test){selectedDuelCharacter=closing?.CurrentCharacterId;if(closing?.PreviewProfile is{} profile)selectedCinema=profile.Copy();}
            characterStudio = null;
            if (IsInstanceValid(closing)) { RemoveChild(closing!); closing!.QueueFree(); }
            if(returnToDuel&&test&&selectedDuelCharacter!=duelView!.PlayerCharacterId){var old=duelView;duelView=null;RemoveChild(old!);old!.QueueFree();ShowDuel();}
            else if(returnToDuel){duelView!.RefreshEditedVisuals();duelView.Show();duelView.SetProcess(true);duelView.SetProcessInput(true);}
            else if(duelExpedition is{} expedition){
                ShowDuelExpedition();
                if(test){
                    if(selectedDuelCharacter==expedition.Player&&db.Nodes.Single(n=>n.Id==expedition.CurrentNode).Kind=="Battle"&&!expedition.Defeated&&!expedition.Completed)LaunchDuelExpedition();
                    else ShowDuel();
                }
            }
            else {ShowMain();if(test)ShowDuel();}
            if(closing?.LinkAuditOutput is{} audit)_=FinishEditorReturnAudit(audit);
        }
        characterStudio.ExitRequested +=()=>Close(false);
        characterStudio.TestRequested +=()=>Close(true);
        characterStudio.DirectorRequested+=OpenDirectorFromStudio;
    }
}

