using Godot;
using System.Text.Json;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public partial class CombatDirectorV6:Control {
    public CombatCinemaProfile Profile=new(){Enabled=true};
    public int PlayerSkillIndex=>skillIndices["player"];public int EnemySkillIndex=>skillIndices["enemy"];public string TestFaces=>faceScript?.Text??"";
    public bool ReturnToCharacterEditorOnClose;
    public (string Player,string Enemy)? LockedRoster {get;init;}
    public event Action? Closed;
    public event Action<CombatCinemaProfile>? Applied,PlayRequested,LegacyRequested,MosaicEditorRequested;
    public event Action<string>? EditCharacterRequested;
    private string GameRoot=>ProjectSettings.GlobalizePath("res://");
    private string? auditRoot;private string StoreRoot=>auditRoot??GameRoot;
    private string Root=>uiEvidenceLibrary??Path.Combine(GameRoot,"CharacterLibrary");
    private readonly Dictionary<string,JsonObject> documents=[];
    private readonly Dictionary<string,ChoreographyRecipe> drafts=[];
    private readonly List<string> undo=[],redo=[];
    private string selectedActor="player",variant="victory",selectedBlock="",selectedMarker="",saved="";
    private readonly Dictionary<string,int> skillIndices=new(){["player"]=0,["enemy"]=0};
    private int coinIndex;
    private bool rebuilding,playing,started,arenaOnly=true,editCamera=true,grid=true,guides=true,fullScreen;
    private double rebuildDelay=-1,rate=1;
    private bool viewportDirty=true,overlayDirty=true,timelineDirty=true;
    private double lastShownPreviewTime=-1,lastTimelineCursor=-1,mosaicApplyDebounce=-1,playbackUiTimer;
    private CombatCinemaFraming editFrame=new(720,370,.9f);
    private VBoxContainer left=null!,inspector=null!;
    private HSplitContainer mainSplit=null!,inspectorSplit=null!;
    private VSplitContainer centerSplit=null!;
    private Control centerHost=null!,leftHost=null!,rightHost=null!;
    private ChoreographyTimelineView timeline=null!;
    private ChoreographyArenaOverlay overlay=null!;
    private DuelView duel=null!;
    private SubViewport viewport=null!;
    private SubViewportContainer viewportHost=null!;
    private Label status=null!,context=null!,timeLabel=null!,dirtyLabel=null!;
    private LineEdit faceScript=null!,presetName=null!;
    private OptionButton actionPicker=null!;
    private Window.ContentScaleModeEnum oldScale;
    private string oldTitle="";
    private string Serialize()=>JsonSerializer.Serialize(Profile,CombatCinemaProfile.Json);
    private JsonObject Doc(string actor){string id=actor=="player"?Profile.Ally.Character:Profile.Enemy.Character;if(!documents.TryGetValue(id,out var doc))documents[id]=doc=CharacterLibrary.Read(Root,id);return doc;}
    private JsonObject? SkillOrNull(string actor){var skills=Doc(actor)["skills"] as JsonArray;return skills is not null&&skills.Count>0?skills[Math.Clamp(skillIndices[actor],0,skills.Count-1)] as JsonObject:null;}
    private JsonObject Skill(string actor)=>SkillOrNull(actor)!;
    private string S(JsonNode? n,string field,string fallback="")=>n?[field]?.ToString()??fallback;
    public override void _EnterTree(){oldScale=GetWindow().ContentScaleMode;oldTitle=GetWindow().Title;GetWindow().ContentScaleMode=Window.ContentScaleModeEnum.Disabled;GetWindow().Title="Threadbound — Combat Animation Director V6";}
    public override void _ExitTree(){if(characterMode)SaveCharacterLayout();GetWindow().ContentScaleMode=oldScale;GetWindow().Title=oldTitle;}
    public override void _Ready(){
        Theme = IAPunkWorkshopTheme.Shared;
        AuthoringUiEvidence.CaptureLiveWhenRequested(this);
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);MouseFilter=MouseFilterEnum.Stop;
        if(LockedRoster is{} roster){Profile.Ally.Character=roster.Player;Profile.Enemy.Character=roster.Enemy;}
        Profile.Ally.Character=EnsureRosterCharacter(Profile.Ally.Character);
        Profile.Enemy.Character=EnsureRosterCharacter(Profile.Enemy.Character,Profile.Ally.Character);
        Profile.Enabled=true;characterMode=false;
        if(InitialSkillId is{Length:>0}){var skills=Doc("player")["skills"]!.AsArray();int idx=Enumerable.Range(0,skills.Count).FirstOrDefault(i=>S(skills[i],"id")==InitialSkillId,-1);if(idx>=0)skillIndices["player"]=idx;}
        if(InitialCoin>0&&SkillOrNull("player") is{} initSk)coinIndex=Math.Clamp(InitialCoin-1,0,Math.Max(0,(initSk["coins"] as JsonArray)?.Count-1??0));
        if(InitialFace is "heads" or "tails" or "victory" or "destroyed")variant=InitialFace;
        InitialSkillId=InitialFace=null;InitialCoin=0;
        saved=Serialize();BuildLayout();
        try{RecreateDuel(false);}catch(Exception e){GD.PushError("CombatDirectorV6 RecreateDuel: "+e);if(IsInstanceValid(status))status.Text="Aviso ao carregar prévia: "+e.Message;}
        RefreshSelection();LoadLayout();
        if(OS.GetCmdlineUserArgs().Contains("--cad-v6-audit"))Callable.From(()=>{_=AuditV6();}).CallDeferred();
    }
    private Label Label(Node parent,string text,int size=14,Color? color=null){var l=new Label{Text=text,AutowrapMode=TextServer.AutowrapMode.WordSmart,SizeFlagsHorizontal=SizeFlags.ExpandFill};l.AddThemeFontSizeOverride("font_size",size);l.AddThemeColorOverride("font_color",color??IAPunkTheme.Paper);parent.AddChild(l);return l;}
    private Button Button(Node parent,string text,Action action,string name=""){var b=new Button{Text=text,Name=name.Length>0?name:"V6Action",CustomMinimumSize=new(36,44),SizeFlagsVertical=SizeFlags.ShrinkCenter,MouseDefaultCursorShape=CursorShape.PointingHand,FocusMode=FocusModeEnum.All};b.Pressed+=()=>{try{action();}catch(Exception e){status.Text=e.Message;}};parent.AddChild(b);return b;}
    private VBoxContainer Panel(Node parent, string name, IAPunkTile tile = IAPunkTile.Tool)
    {
        var panel = new PanelContainer { Name = name, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        var frame=(StyleBox)IAPunkWorkshopTheme.Frame(tile,22,18).Duplicate();if(frame is StyleBoxTexture texture)texture.AxisStretchVertical=StyleBoxTexture.AxisStretchMode.Stretch;panel.AddThemeStyleboxOverride("panel",frame);
        parent.AddChild(panel);
        var content = new VBoxContainer();
        panel.AddChild(content);
        return content;
    }
    private VBoxContainer Scroll(Node parent,string name){var scroll=new ScrollContainer{Name=name,SizeFlagsVertical=SizeFlags.ExpandFill,HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled};parent.AddChild(scroll);var box=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};box.AddThemeConstantOverride("separation",7);scroll.AddChild(box);return box;}
    private void BuildLayout() => BuildProfessionalLayout();
    private void Check(Node parent,string text,bool value,Action<bool> change){var c=new CheckBox{Text=text,ButtonPressed=value,CustomMinimumSize=new(0,30)};parent.AddChild(c);c.Toggled+=v=>change(v);}
    private ChoreographyRecipe Recipe(string actor){
        var doc=Doc(actor);string id=S(doc,"id");
        var skill=SkillOrNull(actor);var coins=skill?["coins"] as JsonArray;
        if(skill is null||coins is null||coins.Count==0){
            string fallbackKey=actor+"/"+id+"/idle/0/"+variant;
            if(drafts.TryGetValue(fallbackKey,out var existingFallback))return existingFallback;
            return drafts[fallbackKey]=ChoreographyRecipe.Create(actor,id,"idle",1,variant,S(doc,"idle_animation"),0.5,0.25);
        }
        int index=Math.Min(coinIndex,coins.Count-1);string sid=S(skill,"id");
        var existing=Profile.Choreography.Recipes.FirstOrDefault(r=>r.Actor==actor&&r.Character==id&&r.Skill==sid&&r.Coin==index+1&&r.Variant==variant);if(existing is not null)return existing;
        string key=actor+"/"+id+"/"+sid+"/"+index+"/"+variant;if(drafts.TryGetValue(key,out var draft))return draft;
        var coin=coins[index]!;var animations=doc["animations"]!.AsArray().OfType<JsonObject>().ToArray();
        JsonObject? FindNonEmpty(string animId){if(string.IsNullOrEmpty(animId))return null;var found=animations.FirstOrDefault(n=>S(n,"id")==animId);return found?["frames"] is JsonArray fr&&fr.Count>0?found:null;}
        JsonObject? a=null;
        foreach(string candidate in new[]{S(coin,variant),S(coin,variant=="destroyed"?"tails":"heads"),S(coin,"tails"),S(coin,"heads"),S(coin,"destroyed"),S(doc,"idle_animation")}){
            a=FindNonEmpty(candidate);if(a is not null)break;
        }
        a??=animations.FirstOrDefault(n=>n["frames"] is JsonArray fr&&fr.Count>0)??animations.FirstOrDefault();
        string animIdResolved=a is not null?S(a,"id"):S(coin,variant,S(doc,"idle_animation"));
        double duration=0.5,contact=0.25,scale=1.0,offsetX=0.0,offsetY=0.0;
        if(a is not null&&a["frames"] is JsonArray af&&af.Count>0){
            try{
                var usage=new AnimationUsagePlan(a,coin[variant+"_timing"]);
                duration=usage.Length;contact=usage.Contact;scale=usage.Scale;offsetX=usage.OffsetX;offsetY=usage.OffsetY;
            }catch(Exception ex){GD.PushWarning($"CombatDirectorV6 AnimationUsagePlan fallback ({animIdResolved}): {ex.Message}");}
        }
        if(duel is not null){
            try{
                var fighter=actor=="player"?duel.PreviewCatalog.Player:duel.PreviewCatalog.Enemy;
                int sIdx=skillIndices[actor];
                if(sIdx>=0&&sIdx<fighter.Skills.Count){
                    var skDef=duel.PreviewAnimationDefinitions.Skill(fighter.Skills[sIdx]);
                    var mapping=skDef.Coins.FirstOrDefault(c=>c.OriginalIndex==index+1);
                    if(mapping is not null){
                        string clip=variant switch{"heads"=>mapping.Heads,"tails"=>mapping.Tails,"victory"=>mapping.Victory??mapping.Heads,_=>mapping.Destroyed??mapping.Tails};
                        var clipDef=duel.PreviewAnimationDefinitions.Clip(clip);
                        string secKey=variant is "victory" or "destroyed"?"Clash":"Attack";
                        string mKey=variant is "victory" or "destroyed"?"contact":"impact";
                        if(clipDef.Sections.TryGetValue(secKey,out var section)){
                            duration=Math.Max(0.05,section.End-section.Start);
                            if(section.Markers.TryGetValue(mKey,out double mTime))contact=Math.Clamp(mTime-section.Start,0.003,Math.Max(0.01,duration-0.003));
                        }
                    }
                }
            }catch(Exception ex){GD.PushWarning($"CombatDirectorV6 preview timing fallback ({sid}): {ex.Message}");}
        }
        var recipe=ChoreographyRecipe.Create(actor,id,sid,index+1,variant,animIdResolved,duration,contact);
        recipe.Blocks[0].Scale=scale;recipe.Blocks[0].OffsetX=offsetX;recipe.Blocks[0].OffsetY=offsetY;
        if(a is not null){
            recipe.Blocks[0].PivotX=EditorDuelCatalog.Number(a["origin"] is JsonArray o&&o.Count>0?new JsonObject{["v"]=o[0]!.DeepClone()}:null,"v",.5);
            recipe.Blocks[0].PivotY=a["origin"] is JsonArray org&&org.Count>1?org[1]!.GetValue<double>():.85;
        }
        return drafts[key]=recipe;
    }
    private ChoreographyRecipe EnsureRecipe(){var r=Recipe(selectedActor);if(!Profile.Choreography.Recipes.Contains(r))Profile.Choreography.Recipes.Add(r.Copy());return Profile.Choreography.Recipes.Single(x=>x.Id==r.Id);}
    private void SelectRecipeById(string id){var recipe=Profile.Choreography.Recipes.Concat(drafts.Values).First(r=>r.Id==id);selectedActor=recipe.Actor;variant=recipe.Variant;coinIndex=recipe.Coin-1;var skills=Doc(selectedActor)["skills"]!.AsArray();skillIndices[selectedActor]=Enumerable.Range(0,skills.Count).Single(i=>S(skills[i],"id")==recipe.Skill);}
    private int viewportPendingFrames = 2;
    private void RequestViewportRefresh(int frames = 2)
    {
        viewportPendingFrames = Math.Max(viewportPendingFrames, frames);
        viewportDirty = true;
        overlayDirty = true;
        timelineDirty = true;
        if (viewport is not null && viewport.RenderTargetUpdateMode != SubViewport.UpdateMode.Always)
            viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
    }
    private void FlushPendingMosaicApply()
    {
        if (mosaicApplyDebounce < 0) return;
        mosaicApplyDebounce = -1;
        Profile.Validate();
        Applied?.Invoke(Profile.Copy());
    }
    private void Edit(Action action,bool refresh=true){if(rebuilding)return;string before=Serialize();try{action();Profile.Validate();if(Serialize()!=before){undo.Add(before);if(undo.Count>64)undo.RemoveAt(0);redo.Clear();rebuildDelay=0.14;playing=false;duel?.SetToolPaused(true);RequestViewportRefresh();}if(refresh)RefreshSelection();else RefreshEditingSummary();}catch(Exception e){Profile=JsonSerializer.Deserialize<CombatCinemaProfile>(before,CombatCinemaProfile.Json)!;status.Text=e.Message;rebuildDelay=0.14;RequestViewportRefresh();RefreshSelection();}}
    private void Undo(){if(undo.Count==0)return;redo.Add(Serialize());if(redo.Count>64)redo.RemoveAt(0);Profile=JsonSerializer.Deserialize<CombatCinemaProfile>(undo[^1],CombatCinemaProfile.Json)!;undo.RemoveAt(undo.Count-1);RestoreHistoryPreview();}
    private void Redo(){if(redo.Count==0)return;undo.Add(Serialize());if(undo.Count>64)undo.RemoveAt(0);Profile=JsonSerializer.Deserialize<CombatCinemaProfile>(redo[^1],CombatCinemaProfile.Json)!;redo.RemoveAt(redo.Count-1);RestoreHistoryPreview();}
    private void RestoreHistoryPreview(){
        // Default recipes must be derived from the restored visual bindings, not
        // the previous duel's virtual clips. Otherwise Undo restores the data but
        // immediately caches the old contact time again in the timeline.
        drafts.Clear();rebuildDelay=-1;RecreateDuel(started);RefreshSelection();
    }
    private string EnsureRosterCharacter(string? preferred, params string?[] exclude)
    {
        var ids = RosterFiles().Select(p => Path.GetFileNameWithoutExtension(p)!).ToArray();
        if (ids.Length == 0) return preferred ?? "paladino_duelo";
        var excluded = new HashSet<string>(exclude.Where(x => !string.IsNullOrWhiteSpace(x))!, StringComparer.OrdinalIgnoreCase);

        bool HasValidIdle(string id)
        {
            if (!File.Exists(CharacterLibrary.PathFor(Root, id))) return false;
            try
            {
                var doc = CharacterLibrary.Read(Root, id);
                string idleId = doc["idle_animation"]?.ToString() ?? "";
                var anim = doc["animations"]?.AsArray().FirstOrDefault(a => a?["id"]?.ToString() == idleId);
                string sprite = anim?["frames"]?[0]?["sprite"]?.ToString() ?? "";
                return sprite.Length > 0 && File.Exists(ProjectSettings.GlobalizePath(sprite));
            }
            catch { return false; }
        }

        if (!string.IsNullOrWhiteSpace(preferred) && !excluded.Contains(preferred) && HasValidIdle(preferred))
            return preferred;
        foreach (string id in ids)
            if (!excluded.Contains(id) && HasValidIdle(id)) return id;
        foreach (string id in ids)
            if (HasValidIdle(id)) return id;
        if (!string.IsNullOrWhiteSpace(preferred) && File.Exists(CharacterLibrary.PathFor(Root, preferred)))
            return preferred;
        return ids[0];
    }

    private void RecreateDuel(bool simulate){
        Profile.Validate();
        Profile.Ally.Character=EnsureRosterCharacter(Profile.Ally.Character);
        Profile.Enemy.Character=EnsureRosterCharacter(Profile.Enemy.Character,Profile.Ally.Character);
        CombatActorVisuals.ValidateEncounter(Profile);
        bool reuse=duel is not null&&duel.PlayerCharacterId==Profile.Ally.Character&&duel.EnemyCharacterId==Profile.Enemy.Character;
        if(reuse)duel!.RefreshToolPresentation(Profile,skillIndices["player"],skillIndices["enemy"],faceScript?.Text??"",simulate);
        else {
            if(duel is not null){viewport.RemoveChild(duel);duel.QueueFree();}
            duel=new DuelView{IsToolPreview=true,CinematicOverride=Profile.Copy(),PlayerCharacterId=Profile.Ally.Character,EnemyCharacterId=Profile.Enemy.Character};viewport.AddChild(duel);
            drafts.Clear();
            if(simulate){duel.StartToolPreview(skillIndices["player"],skillIndices["enemy"],faceScript?.Text??"");duel.SetToolPaused(true);}
        }
        overlay.Duel=duel;overlay.Profile=Profile;duel!.ToolPlaybackRate=(float)rate;started=simulate;playing=false;UpdateView();
        InvalidatePhaseSchedule();if(simulate){PopulateActions();EnsurePhaseSchedule();}RefreshTimeline();RequestViewportRefresh(3);
    }
    private void UpdateView(){if(duel is null)return;duel.SetAuthoringView(arenaOnly,editCamera?editFrame:null);overlay.CameraEditing=editCamera;RequestViewportRefresh();}
    private void Restart(){RecreateDuel(true);duel.SetToolPaused(true);SyncPhaseScrubberUi();RequestViewportRefresh(3);}
    private void Play(){if(!started||!duel.Busy)Restart();playing=true;duel.PreviewPauseAfterAction=false;duel.SetToolPaused(false);SyncPhaseScrubberUi();RequestViewportRefresh();}
    private void Pause(){playing=false;duel.SetToolPaused(true);SyncPhaseScrubberUi();RequestViewportRefresh();}
    private void Step(){if(!started)Restart();Pause();duel.StepToolFrame();SyncPhaseScrubberUi();RequestViewportRefresh();}
    private void Seek(double time){if(!started)Restart();Pause();duel.SeekToolPreview(time);SyncPhaseScrubberUi();RequestViewportRefresh();}
    private void NextMarker(){
        if(!started||!duel.Busy)Restart();Pause();int count=duel.PreviewCues.Count;
        duel.PreviewPauseAfterAction=false;duel.SetToolPaused(false);
        duel.SeekNextToolCue(count);
        duel.SetToolPaused(true);status.Text=duel.PreviewCues.LastOrDefault() is{} cue?$"Evento: {cue.Marker} · {cue.Time*1000:0} ms":"Fim da sequência.";SyncPhaseScrubberUi();RequestViewportRefresh();
    }
    private void NextExchange(){if(!started||!duel.Busy)Restart();playing=true;duel.PreviewPauseAfterAction=true;duel.SetToolPaused(false);RequestViewportRefresh();}
    private void SeekLocal(double time){if(!started)Restart();Pause();var recipe=Recipe(selectedActor);duel.SeekAuthoringRecipe(recipe.Id,Math.Max(0,time-timeline.Offset(recipe)));RequestViewportRefresh();}
    private void ToggleFullScreen(){fullScreen=!fullScreen;leftHost.Visible=rightHost.Visible=!fullScreen;centerSplit.GetChild<Control>(1).Visible=!fullScreen;RequestViewportRefresh(3);}
    private void Capture(){string run=ProjectSettings.GlobalizePath("res://../PrivateReview/CAD-V6-Captures");Directory.CreateDirectory(run);string file=Path.Combine(run,"frame-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffffff")+".png");viewport.GetTexture().GetImage().SavePng(file);status.Text="Captura salva: "+file;}
    private void Save(){FlushPendingMosaicApply();Profile.Validate();CombatActorVisuals.ValidateEncounter(Profile);string name=System.Text.RegularExpressions.Regex.Replace(presetName.Text,"[^a-zA-Z0-9_-]","-");if(name.Length==0)throw new InvalidDataException("Informe um nome de preset.");CombatCinemaStore.Save(Path.Combine(CombatCinemaStore.Root(StoreRoot),"Presets",name+".json"),Profile);CombatCinemaStore.Save(CombatCinemaStore.EncounterPath(StoreRoot,Profile.Map,Profile.Encounter),Profile);saved=Serialize();Applied?.Invoke(Profile.Copy());SaveLayout();RefreshSelection();status.Text="Preset e encontro salvos, com histórico. Core preservado.";}
    private void BrowsePreset(){NativeFilePicker.Open(this,FileDialog.FileModeEnum.OpenFile,"Carregar preset de coreografia",["*.json ; Preset do Combat Director"],files=>{try{LoadChoreographyPreset(files[0]);}catch(Exception e){status.Text=e.Message;}},scope:"preset",fallbackDir:Path.Combine(CombatCinemaStore.Root(StoreRoot),"Presets"),size:new(1000,650));}
    private void Close(){FlushPendingMosaicApply();if(Serialize()!=saved){var confirm=new ConfirmationDialog{Title="Alterações não salvas",DialogText="Salvar o preset antes de sair?",OkButtonText="Salvar e sair",CancelButtonText="Continuar editando"};confirm.AddButton("Descartar",true,"discard");AddChild(confirm);confirm.Confirmed+=()=>{Save();Closed?.Invoke();};confirm.CustomAction+=_=>Closed?.Invoke();confirm.PopupCentered(new(430,180));return;}SaveLayout();Closed?.Invoke();}
    private string LayoutPath=>ProjectSettings.GlobalizePath("user://cad-v6-layout.json");
    private void SaveLayout(){if(auditRoot is not null)return;Directory.CreateDirectory(Path.GetDirectoryName(LayoutPath)!);string temp=LayoutPath+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllText(temp,JsonSerializer.Serialize(new[]{mainSplit.SplitOffsets.FirstOrDefault(),inspectorSplit.SplitOffsets.FirstOrDefault(),centerSplit.SplitOffsets.FirstOrDefault()}));File.Move(temp,LayoutPath,true);}finally{if(File.Exists(temp))File.Delete(temp);}}
    private void LoadLayout(){if(OS.GetCmdlineUserArgs().Contains("--cad-v6-audit"))return;try{if(File.Exists(LayoutPath)){var x=JsonSerializer.Deserialize<int[]>(File.ReadAllText(LayoutPath))!;if(x.Length==3){mainSplit.SplitOffsets=[x[0]];inspectorSplit.SplitOffsets=[x[1]];centerSplit.SplitOffsets=[x[2]];}}}catch(Exception e){status.Text=e.Message;}}
    public override void _Process(double delta){
        if(characterMode){ProcessCharacterDirector(delta);return;}
        if(duel is null)return;
        if(mosaicApplyDebounce>=0){
            mosaicApplyDebounce-=delta;
            if(mosaicApplyDebounce<0){
                try{Profile.Validate();Applied?.Invoke(Profile.Copy());}catch(Exception e){status.Text=e.Message;}
            }
        }
        if(rebuildDelay>=0){
            rebuildDelay-=delta;
            if(rebuildDelay<0){
                try{RecreateDuel(started);}catch(Exception e){status.Text=e.Message;}
            }
        }
        bool wasActivePlaying=started&&playing;
        if(wasActivePlaying){
            duel.AdvanceToolPreview(delta);
            if(!duel.Busy||duel.AnimationPaused)playing=false;
        }
        bool mosaicAnimating=duel?.ClashChoreographyDirector?.Overlay is{ } ov&&(ov.IsTransitioning||ov.CurrentSweep>0.001f||ov.CurrentGlow>0.001f||(ov.ActiveBlend>0.001f&&Profile.Mosaic.LineSpeed>0.001f));
        bool keepRendering=wasActivePlaying||mosaicAnimating;
        if(viewport is not null){
            if(keepRendering){
                viewport.RenderTargetUpdateMode=SubViewport.UpdateMode.Always;
            }else if(viewportPendingFrames>0){
                viewportPendingFrames--;
                viewport.RenderTargetUpdateMode=SubViewport.UpdateMode.Always;
                if(viewportPendingFrames==0){viewportDirty=false;viewport.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;}
            }else if(viewportDirty){
                viewportDirty=false;
                viewport.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
            }else if(viewport.RenderTargetUpdateMode==SubViewport.UpdateMode.Always){
                viewport.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
            }
        }
        if(wasActivePlaying||overlayDirty){
            overlay.QueueRedraw();
            overlayDirty=false;
        }
        if(wasActivePlaying||timelineDirty){
            var active=duel!.ActiveAuthoring(selectedActor);
            double nextCursor=active.Recipe is{} r&&r.Id==Recipe(selectedActor).Id?active.Time+timeline.Offset(r):duel.AuthoringCursor(selectedActor,coinIndex+1,variant is "victory" or "destroyed");
            if(timelineDirty||Math.Abs(nextCursor-lastTimelineCursor)>0.0001){
                lastTimelineCursor=nextCursor;
                timeline.Cursor=nextCursor;
                timeline.QueueRedraw();
            }
            timelineDirty=false;
        }
        if(Math.Abs(duel!.PreviewTime-lastShownPreviewTime)>0.0005){
            lastShownPreviewTime=duel.PreviewTime;
            timeLabel.Text=$"{duel.PreviewTime:0.000} s · quadro {Math.Round(duel.PreviewTime*60)}";
            SyncPhaseScrubberUi();
        }
        playbackUiTimer+=delta;
        if(wasActivePlaying||playbackUiTimer>=0.15){
            playbackUiTimer=0;
            UpdatePlaybackControls();
            SyncPhaseScrubberUi();
        }
    }
}
