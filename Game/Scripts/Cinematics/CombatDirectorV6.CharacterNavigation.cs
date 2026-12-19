using Godot;
using Threadbound.Presentation;

public partial class CombatDirectorV6 {
    public bool LastEditorReloadChanged {get;private set;}
    public string? InitialSkillId;
    public int InitialCoin;
    public string? InitialFace;
    public string AuthoringCharacterId=>characterMode?S(characterDocument,"id"):S(Doc(selectedActor),"id");
    public string AuthoringSkillId=>characterMode?S(CharacterSkill,"id"):S(SkillOrNull(selectedActor),"id");
    public int AuthoringCoin=>coinIndex+1;
    public string AuthoringFace=>variant;
    private CharacterWorkspacePreference? suspendedWorkspace,loadedWorkspace;
    private int workspaceRestoreGeneration;
    private CharacterWorkspacePreference CaptureCharacterWorkspace(){
        var animation=CharacterAnimation;
        return new(){PreviewFraction=characterPreviewFraction,TimelineZoom=framesTimeline.Zoom,PreviewZoom=characterCanvas.Zoom,PreviewRate=characterRate,Mirror=characterCanvas.Mirror,
            TimelineX=characterTimelineScroll!.ScrollHorizontal,TimelineY=characterTimelineScroll.ScrollVertical,DetailsY=((ScrollContainer)characterDetails.GetParent()).ScrollVertical,InspectorY=((ScrollContainer)characterInspector.GetParent()).ScrollVertical,
            SkillId=S(CharacterSkill,"id"),Action=action,Face=variant,Coin=coinIndex+1,Frame=characterFrame,FrameId=S(CharacterCurrentFrame,"id"),Sequence=sequenceIndex,
            FrameOffsetMs=Math.Max(0,characterTime-CharacterAnimationProfile.FrameStart(animation,characterFrame))};
    }
    private void ApplyCharacterWorkspace(CharacterWorkspacePreference preference){
        var p=preference.Normalized();var skills=characterDocument["skills"]!.AsArray();
        int skill=Enumerable.Range(0,skills.Count).FirstOrDefault(i=>S(skills[i],"id")==p.SkillId);skillIndices["player"]=skill;
        action=p.Action;variant=p.Face;coinIndex=Math.Clamp(p.Coin-1,0,CharacterSkill["coins"]!.AsArray().Count-1);sequenceIndex=p.Sequence;
        if(action=="combo"&&CharacterSkill["coins"]![coinIndex]?[variant+"_sequence"] is System.Text.Json.Nodes.JsonArray sequence)sequenceIndex=Math.Clamp(sequenceIndex,0,Math.Max(0,sequence.Count-1));
        var frames=CharacterAnimation["frames"]!.AsArray();int frame=p.FrameId.Length==0?-1:Enumerable.Range(0,frames.Count).FirstOrDefault(i=>S(frames[i],"id")==p.FrameId,-1);
        characterFrame=frame<0?Math.Clamp(p.Frame,0,frames.Count-1):frame;
        characterTime=CharacterAnimationProfile.FrameStart(CharacterAnimation,characterFrame)+Math.Min(p.FrameOffsetMs,Math.Max(0,CharacterAnimationProfile.Number(CharacterCurrentFrame,"duration_ms",120)-1));
        characterPreviewFraction=p.PreviewFraction;framesTimeline.Zoom=p.TimelineZoom;characterCanvas.Zoom=(float)p.PreviewZoom;characterCanvas.Mirror=p.Mirror;characterRate=p.PreviewRate;characterPlaying=false;
        if(FindChild("CDTimelineZoom",true,false) is HSlider zoom)zoom.SetValueNoSignal(p.TimelineZoom);
        if(FindChild("CDMirror",true,false) is CheckBox mirror)mirror.SetPressedNoSignal(p.Mirror);
        if(FindChild("CDPreviewSpeed",true,false) is OptionButton ratePicker){int rate=Array.IndexOf(new[]{.25,.5,1d,2},p.PreviewRate);ratePicker.Select(rate<0?2:rate);}
    }
    private async Task RestoreCharacterViewport(CharacterWorkspacePreference p){
        int generation=++workspaceRestoreGeneration;var tree=GetTree();
        // A refreshed clip may change the scroll range after the first container sort.
        for(int i=0;i<2;i++){await ToSignal(tree,SceneTree.SignalName.ProcessFrame);if(!IsInstanceValid(this)||!IsInsideTree()||generation!=workspaceRestoreGeneration)return;}
        if(!characterMode||!IsVisibleInTree()||!IsInstanceValid(characterTimelineScroll))return;
        QueueCharacterLayout();characterTimelineScroll!.ScrollHorizontal=p.TimelineX;characterTimelineScroll.ScrollVertical=p.TimelineY;
        ((ScrollContainer)characterDetails.GetParent()).ScrollVertical=p.DetailsY;((ScrollContainer)characterInspector.GetParent()).ScrollVertical=p.InspectorY;
    }
    private void InitializeCharacterWorkspace(){
        var p=loadedWorkspace??new CharacterWorkspacePreference();
        if(InitialSkillId is not null&&(p.SkillId!=InitialSkillId||InitialCoin>0&&p.Coin!=InitialCoin||InitialFace is not null&&p.Face!=InitialFace)){
            p.SkillId=InitialSkillId;p.Coin=Math.Max(1,InitialCoin);p.Face=InitialFace??"heads";p.Action="coin";p.Frame=p.Sequence=p.TimelineX=p.TimelineY=0;p.FrameId="";p.FrameOffsetMs=0;
        }
        InitialSkillId=InitialFace=null;InitialCoin=0;
        ApplyCharacterWorkspace(p);RefreshCharacterControls();_=RestoreCharacterViewport(p);
    }
    public bool ReloadAfterCharacterEditor(string character,string skill,int coin,string face,bool followSelection){
        try{
            LastEditorReloadChanged=false;var requested=CharacterLibrary.Read(Root,character);var errors=CharacterLibrary.Validate(requested,GameRoot);
            if(errors.Count>0||requested["skills"]!.AsArray().Count==0){status.Text="Crie e salve uma skill válida antes de voltar ao Director.";return false;}
            if(!characterMode){if(selectedActor=="player")Profile.Ally.Character=character;else Profile.Enemy.Character=character;documents.Clear();drafts.Clear();RecreateDuel(false);RefreshSelection();return true;}
            var previous=CaptureCharacterWorkspace();string oldId=S(characterDocument,"id"),old=characterDocument.ToJsonString();SaveCharacterLayout();
            characterDocument=requested;characterSaved=requested.ToJsonString();LastEditorReloadChanged=old!=characterSaved;characterDiskHash=DiskHash(CharacterLibrary.PathFor(Root,character));Profile.Ally.Character=character;documents.Clear();fittedAnimation="";
            if(oldId==character){if(old!=characterSaved){characterUndo.Add(old);characterRedo.Clear();}}
            else{characterUndo.Clear();characterRedo.Clear();LoadCharacterLayout();previous=loadedWorkspace??new();}
            if(followSelection&&(previous.SkillId!=skill||previous.Coin!=coin||previous.Face!=face)){
                previous.SkillId=skill;previous.Coin=coin;previous.Face=face;previous.Action="coin";previous.Frame=previous.Sequence=previous.TimelineX=previous.TimelineY=0;previous.FrameId="";previous.FrameOffsetMs=0;
            }
            selectedGhost=selectedFrameEvent="";ApplyCharacterWorkspace(previous);RefreshCharacterControls();suspendedWorkspace=previous;
            status.Text=old==characterSaved?"Contexto do Director restaurado.":"Dados salvos no Character Editor incorporados. Desfazer retorna à etapa anterior.";return true;
        }catch(Exception e){status.Text="Não foi possível retomar a ficha: "+e.Message;return false;}
    }
    public async void ResumeAfterCharacterEditor(bool test){
        ProcessMode=ProcessModeEnum.Inherit;GetWindow().ContentScaleMode=Window.ContentScaleModeEnum.Disabled;GetWindow().Title="Threadbound — Combat Animation Director V6";Show();
        if(characterMode){RefreshCharacterSummary();await RestoreCharacterViewport(suspendedWorkspace??CaptureCharacterWorkspace());}
        if(test&&IsInstanceValid(this)&&IsInsideTree()){
            if(characterMode)TestCharacterDuel();
            else{Profile.Validate();Applied?.Invoke(Profile.Copy());PlayRequested?.Invoke(Profile.Copy());}
        }
    }
}
