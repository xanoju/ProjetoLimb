using Godot;
using Threadbound.Presentation;

public partial class CombatDirectorV6 {
    private SpinBox? characterFrameDurationControl;
    private Label? characterClipLengthLabel;
    private VSplitContainer? characterCanvasTimelineSplit;
    private ScrollContainer? characterTimelineScroll;
    private double characterPreviewFraction=.50;
    private bool applyingCharacterLayout,characterLayoutQueued,characterDividerDragging;
    private string CharacterLayoutPath=>ProjectSettings.GlobalizePath("user://cad-character-layout.json");

    // Only lightweight feedback while dragging: the document and history are
    // changed once, by FrameDurationChanged on release.
    private void PreviewCharacterFrameDuration(int index,int milliseconds){
        if(index==characterFrame&&IsInstanceValid(characterFrameDurationControl))characterFrameDurationControl!.SetValueNoSignal(milliseconds);
        if(IsInstanceValid(characterClipLengthLabel))characterClipLengthLabel!.Text=$"Clip: {framesTimeline.DisplayDurationMs:0} ms. Alterar este frame preserva a duração dos demais.";
        characterDuration.Text=$"{characterTime:0} / {framesTimeline.DisplayDurationMs:0} ms · frame {characterFrame+1}/{CharacterAnimation["frames"]!.AsArray().Count}";
    }
    private void LoadCharacterLayout(){
        loadedWorkspace=null;try{loadedWorkspace=CharacterWorkspacePreferences.Load(CharacterLayoutPath,S(characterDocument,"id"));characterPreviewFraction=loadedWorkspace.PreviewFraction;}
        catch(Exception e){status.Text="Preferência de layout ignorada: "+e.Message;}
        QueueCharacterLayout();
    }
    private void QueueCharacterLayout(){
        if(characterLayoutQueued||characterDividerDragging)return;
        characterLayoutQueued=true;Callable.From(()=>{characterLayoutQueued=false;ApplyCharacterLayout();}).CallDeferred();
    }
    private void ApplyCharacterLayout(){
        if(!characterMode||characterDividerDragging||!IsInstanceValid(characterCanvasTimelineSplit)||!IsVisibleInTree())return;
        var split=characterCanvasTimelineSplit!;var preview=split.GetChild<Control>(0);
        // A collapsed timeline has no share of the divider. Trying to reach the old ratio
        // in that state creates a deferred sort/layout loop instead of changing its size.
        if(!preview.Visible||!split.GetChild<Control>(1).Visible)return;
        float minimum=preview.GetCombinedMinimumSize().Y,maximum=Math.Max(minimum,split.Size.Y-split.GetChild<Control>(1).GetCombinedMinimumSize().Y-split.GetDragAreaControls()[0].Size.Y);
        int adjustment=(int)Math.Round(Math.Clamp(split.Size.Y*characterPreviewFraction,minimum,maximum)-preview.Size.Y);
        if(Math.Abs(adjustment)<=1)return;
        applyingCharacterLayout=true;
        split.SplitOffsets=[split.SplitOffsets.FirstOrDefault()+adjustment];
        applyingCharacterLayout=false;framesTimeline.QueueRedraw();
    }
    private void FinishCharacterDividerDrag(){
        characterDividerDragging=false;
        if(characterCanvasTimelineSplit is{} split&&split.Size.Y>0)characterPreviewFraction=Math.Clamp(split.GetChild<Control>(0).Size.Y/split.Size.Y,.3,.8);
        SaveCharacterLayout();framesTimeline.QueueRedraw();
    }
    private void SaveCharacterLayout(){
        if(auditRoot is not null||!characterMode||!IsInstanceValid(characterCanvasTimelineSplit))return;
        try{CharacterWorkspacePreferences.Save(CharacterLayoutPath,S(characterDocument,"id"),CaptureCharacterWorkspace());}
        catch(Exception e){status.Text="Não foi possível salvar a divisão: "+e.Message;}
    }
    public void SuspendForDuelTest(){
        workspaceRestoreGeneration++;
        if(characterMode){framesTimeline.CancelInteraction();characterPlaying=false;suspendedWorkspace=CaptureCharacterWorkspace();SaveCharacterLayout();}
        else{playing=false;duel.SetToolPaused(true);SaveLayout();}
        GetViewport().GuiGetFocusOwner()?.ReleaseFocus();Hide();ProcessMode=ProcessModeEnum.Disabled;
    }
    public void ResumeAfterDuelTest()=>ResumeAfterCharacterEditor(false);
}
