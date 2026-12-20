using Godot;
using System.Text.Json;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public partial class CombatDirectorV6 {
    private bool characterMode;
    private JsonObject characterDocument=null!;
    private string characterSaved="",characterDiskHash="",action="coin",selectedGhost="",selectedFrameEvent="";
    private int characterFrame,sequenceIndex;
    private double characterTime,characterRate=1;
    private bool characterPlaying,characterFilling;
    private readonly List<string> characterUndo=[],characterRedo=[];
    private CharacterFrameCanvas characterCanvas=null!;
    private CharacterFramesTimeline framesTimeline=null!;
    private VBoxContainer characterDetails=null!,characterInspector=null!;
    private OptionButton characterPicker=null!,characterSkills=null!,characterCoins=null!,characterFaces=null!,characterActions=null!;
    private Label characterHeading=null!,characterState=null!,characterDuration=null!;
    private readonly Dictionary<string,(long Stamp,long Length,Texture2D Texture)> fullSprites=new();
    private string fittedAnimation="";
    private JsonObject CharacterSkill=>characterDocument["skills"]![Math.Clamp(skillIndices["player"],0,characterDocument["skills"]!.AsArray().Count-1)]!.AsObject();
    private JsonObject CharacterAnimation {
        get {
            if(action=="combo"&&CharacterSkill["coins"]![coinIndex]?[variant+"_sequence"] is JsonArray sequence&&sequence.Count>0)return CharacterAnimationProfile.Animation(characterDocument,S(sequence[Math.Clamp(sequenceIndex,0,sequence.Count-1)],"animation"));
            string id=CharacterAnimationProfile.Binding(characterDocument,action,S(CharacterSkill,"id"),coinIndex,variant);
            if(id.Length==0)id=action is "coin" or "combo"?S(CharacterSkill["coins"]![coinIndex],variant=="destroyed"?"tails":"heads"):S(characterDocument,"idle_animation");
            return CharacterAnimationProfile.Animation(characterDocument,id);
        }
    }
    private JsonObject EditableAnimation(){
        if(action!="combo"||CharacterSkill["coins"]![coinIndex]?[variant+"_sequence"] is not JsonArray sequence||sequence.Count==0)return CharacterAnimationProfile.Editable(characterDocument,action,S(CharacterSkill,"id"),coinIndex,variant);
        var source=CharacterAnimation;string id=S(source,"id");
        if(S(CharacterSkill["coins"]![coinIndex],variant)==id)return CharacterAnimationProfile.Editable(characterDocument,"coin",S(CharacterSkill,"id"),coinIndex,variant);
        if(CharacterAnimationProfile.References(characterDocument,id)>1){source=source.DeepClone().AsObject();source["id"]=CharacterAnimationProfile.NewId("director");source["source_animation_id"]=id;characterDocument["animations"]!.AsArray().Add(source);sequence[Math.Clamp(sequenceIndex,0,sequence.Count-1)]!["animation"]=S(source,"id");}
        CharacterAnimationProfile.Configure(source);return source;
    }
    private JsonObject CharacterCurrentFrame=>CharacterAnimation["frames"]![Math.Clamp(characterFrame,0,CharacterAnimation["frames"]!.AsArray().Count-1)]!.AsObject();
    private bool CharacterDirty=>characterDocument.ToJsonString()!=characterSaved;
    private static string DiskHash(string file)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)));
    private void InitializeCharacterDirector(){
        characterDocument=CharacterLibrary.Read(Root,Profile.Ally.Character);characterSaved=characterDocument.ToJsonString();characterDiskHash=DiskHash(CharacterLibrary.PathFor(Root,S(characterDocument,"id")));selectedActor="player";variant="heads";coinIndex=0;
        if(characterDocument["skills"]!.AsArray().Count==0){Callable.From(()=>EditCharacterRequested?.Invoke(S(characterDocument,"id"))).CallDeferred();return;}
        BuildCharacterLayout();InitializeCharacterWorkspace();
    }
    private Texture2D? FullSprite(string resource){
        if(!resource.StartsWith("res://",StringComparison.Ordinal))return null;
        var metadata=SpriteSourceMetadata.Read(resource);if(fullSprites.TryGetValue(resource,out var known)&&known.Stamp==metadata.Modified&&known.Length==metadata.Length)return known.Texture;
        using var image=Image.LoadFromFile(ProjectSettings.GlobalizePath(resource));var texture=ImageTexture.CreateFromImage(image);fullSprites[resource]=(metadata.Modified,metadata.Length,texture);return texture;
    }
    private void CharacterEdit(Action change,bool refreshInspector=true){
        if(characterFilling)return;string before=characterDocument.ToJsonString();int beforeFrame=characterFrame;
        try {characterPlaying=false;change();var errors=CharacterAnimationProfile.Validate(characterDocument);if(errors.Count>0)throw new InvalidDataException(string.Join("\n",errors));
            if(characterDocument.ToJsonString()!=before){characterUndo.Add(before);if(characterUndo.Count>64)characterUndo.RemoveAt(0);characterRedo.Clear();}
            characterTime=CharacterAnimationProfile.FrameStart(CharacterAnimation,Math.Clamp(characterFrame,0,CharacterAnimation["frames"]!.AsArray().Count-1));RefreshCharacterPreview();if(refreshInspector)RefreshCharacterInspector();RefreshCharacterSummary();
        }catch(Exception e){characterDocument=JsonNode.Parse(before)!.AsObject();characterFrame=beforeFrame;status.Text=e.Message;RefreshCharacterPreview();RefreshCharacterInspector();}
    }
    private void CharacterHistory(bool redo){framesTimeline.CancelInteraction();var from=redo?characterRedo:characterUndo;var to=redo?characterUndo:characterRedo;if(from.Count==0)return;to.Add(characterDocument.ToJsonString());characterDocument=JsonNode.Parse(from[^1])!.AsObject();from.RemoveAt(from.Count-1);selectedGhost=selectedFrameEvent="";characterPlaying=false;RefreshCharacterControls();}
    private void SelectCharacter(string id){
        void Load(){var requested=CharacterLibrary.Read(Root,id);if(requested["skills"]!.AsArray().Count==0){status.Text="Esta ficha ainda não possui skills. Crie uma skill no Character Editor antes de dirigir suas moedas.";RefreshCharacterControls();return;}SaveCharacterLayout();characterDocument=requested;Profile.Ally.Character=id;characterSaved=characterDocument.ToJsonString();characterDiskHash=DiskHash(CharacterLibrary.PathFor(Root,id));characterUndo.Clear();characterRedo.Clear();characterFrame=coinIndex=skillIndices["player"]=0;characterTime=0;characterPlaying=false;selectedGhost=selectedFrameEvent="";LoadCharacterLayout();InitializeCharacterWorkspace();}
        if(!CharacterDirty){Load();return;}var dialog=new ConfirmationDialog{Title="Ficha alterada",DialogText="Salvar as animações antes de trocar de personagem?",OkButtonText="Salvar e trocar",CancelButtonText="Continuar editando"};AddChild(dialog);dialog.Confirmed+=()=>{try{SaveCharacterPresentation();Load();dialog.QueueFree();}catch(Exception e){status.Text=e.Message;}};dialog.AddButton("Descartar alterações locais",true,"discard");dialog.CustomAction+=_=>{Load();dialog.QueueFree();};dialog.PopupCentered(new(490,180));
    }
    private void ChangeCharacterAction(string value){action=value;selectedGhost=selectedFrameEvent="";characterFrame=0;characterTime=0;characterPlaying=false;if(action=="combo"&&variant is not("heads" or "tails"))variant="heads";RefreshCharacterControls();}
    private void SelectCharacterFrame(int index){characterPlaying=false;characterFrame=Math.Clamp(index,0,CharacterAnimation["frames"]!.AsArray().Count-1);characterTime=CharacterAnimationProfile.FrameStart(CharacterAnimation,characterFrame);selectedGhost=selectedFrameEvent="";RefreshCharacterPreview();RefreshCharacterInspector();RefreshCharacterSummary();}
    private void StepCharacterFrame(int direction){SelectCharacterFrame(Math.Clamp(characterFrame+direction,0,CharacterAnimation["frames"]!.AsArray().Count-1));}
    private void PlayCharacterAnimation(){characterPlaying=!characterPlaying;if(characterPlaying&&characterTime>=CharacterAnimationProfile.Milliseconds(CharacterAnimation)-1){characterTime=0;characterFrame=0;}RefreshCharacterSummary();}
    private void ProcessCharacterDirector(double delta){
        TickCharacterSequencePreview(delta);
        if(characterPlaying){var animation=CharacterAnimation;characterTime+=delta*1000*characterRate;double duration=CharacterAnimationProfile.Milliseconds(animation);
            if(characterTime>=duration){if(S(animation["director"],"loop",action=="idle"?"true":"false")=="true")characterTime%=duration;else {characterTime=duration;characterPlaying=false;}}
            int frame=CharacterAnimationProfile.FrameAt(animation,characterTime);if(frame!=characterFrame){characterFrame=frame;RefreshCharacterPreview();}else RefreshCharacterGhostPreview();
            framesTimeline.CursorMs=characterTime;framesTimeline.QueueRedraw();RefreshCharacterSummary();
        }
    }
    private void RefreshCharacterPreview(){
        var animation=CharacterAnimation;var frames=animation["frames"]!.AsArray();characterFrame=Math.Clamp(characterFrame,0,frames.Count-1);var frame=frames[characterFrame]!.AsObject();
        characterCanvas.FitArea=CharacterFrameCanvas.SingleFrameFitArea(S(frame,"sprite"));
        characterCanvas.Frame=FullSprite(S(frame,"sprite"));characterCanvas.FrameData=frame;characterCanvas.Pivot=characterCanvas.Frame!.GetSize()*new Vector2((float)ArrayNumber(animation["origin"],0,.5),(float)ArrayNumber(animation["origin"],1,.85));
        framesTimeline.Animation=animation;framesTimeline.SelectedFrame=characterFrame;framesTimeline.SelectedGhost=selectedGhost;framesTimeline.CursorMs=characterTime;framesTimeline.QueueRedraw();RefreshCharacterGhostPreview();characterCanvas.QueueRedraw();
    }
    private static double ArrayNumber(JsonNode? node,int index,double fallback)=>node is JsonArray a&&a.Count>index&&double.TryParse(a[index]?.ToString(),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var n)?n:fallback;
    private void RefreshCharacterGhostPreview(){
        characterCanvas.GhostLayers.Clear();var size=characterCanvas.Frame?.GetSize()??Vector2.One;var origin=characterCanvas.Pivot??size/2;
        foreach(var item in CharacterDirectorData.Ghosts(CharacterAnimation)){
            double length=CharacterAnimationProfile.Number(item.Layer,"duration_ms",CharacterAnimationProfile.Number(item.Frame,"duration_ms",120));if(characterTime<item.Start||characterTime>=item.Start+length)continue;
            if(FullSprite(S(item.Layer,"sprite")) is not{} tex)continue;var info=SpriteSourceMetadata.Read(S(item.Layer,"sprite"));characterCanvas.GhostLayers.Add(AfterimageDrawing.Layer(item.Layer,tex,new(info.Used.Position,info.Used.Size),size,origin,S(item.Layer,"id")==selectedGhost));
        }characterCanvas.QueueRedraw();
    }
    private void RefreshCharacterSummary(){
        characterState.Text=CharacterDirty?"ALTERADO":"SALVO";playbackState.Text=characterPlaying?"RODANDO":"PAUSADA";characterDuration.Text=$"{characterTime:0} / {CharacterAnimationProfile.Milliseconds(CharacterAnimation):0} ms · frame {characterFrame+1}/{CharacterAnimation["frames"]!.AsArray().Count}";
        undoControl.Disabled=characterUndo.Count==0;redoControl.Disabled=characterRedo.Count==0;
    }
    private void AddCharacterGhost(){CharacterEdit(()=>{
        var animation=EditableAnimation();var frame=animation["frames"]![characterFrame]!.AsObject();var sprite=S(frame,"sprite");var info=SpriteSourceMetadata.Read(sprite);var ghost=AfterimageDefinition.Create(sprite,characterFrame+1,info.Width,info.Height,ArrayNumber(animation["origin"],0,.5),ArrayNumber(animation["origin"],1,.85));ghost["duration_ms"]=CharacterAnimationProfile.Number(frame,"duration_ms",120);ghost["start_offset_ms"]=0;frame["ghosts"]??=new JsonArray();frame["ghosts"]!.AsArray().Add(ghost);selectedGhost=S(ghost,"id");selectedFrameEvent="";});}
    private CharacterDirectorData.Ghost SelectedCharacterGhost()=>CharacterDirectorData.Ghosts(CharacterAnimation).Single(g=>S(g.Layer,"id")==selectedGhost);
    private void PlaceCharacterContact(string kind,Vector2 point){CharacterEdit(()=>{var frame=EditableAnimation()["frames"]![characterFrame]!;frame["contacts"]??=new JsonObject();frame["contacts"]![kind]=new JsonObject{["x"]=point.X,["y"]=point.Y,["radius"]=CharacterAnimationProfile.Number(frame["contacts"]?[kind],"radius",8)};});}
    private void SaveCharacterPresentation(){
        framesTimeline.CancelInteraction();
        string id=S(characterDocument,"id"),path=CharacterLibrary.PathFor(Root,id);if(File.Exists(path)&&characterDiskHash.Length>0&&DiskHash(path)!=characterDiskHash)throw new InvalidDataException("A ficha mudou em outra ferramenta. Reabra a versão atual antes de salvar; os dados externos foram preservados.");
        var errors=CharacterLibrary.Validate(characterDocument,GameRoot);if(errors.Count>0)throw new InvalidDataException(string.Join("\n",errors));
        if(!CharacterDirty&&File.Exists(path)){status.Text="Ficha já salva; nenhuma alteração pendente.";RefreshCharacterSummary();return;}
        characterDocument["combat_director"]=new JsonObject{["version"]=1,["revision"]=DateTime.UtcNow.ToString("O")};
        if(File.Exists(path)){string history=Path.Combine(Root,".history");Directory.CreateDirectory(history);File.Copy(path,Path.Combine(history,id+"-director-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffffff")+".json"),false);}
        CharacterLibrary.Save(Root,GameRoot,characterDocument);Threadbound.Loading.CharacterLoadManifests.Refresh(Root,id);characterSaved=characterDocument.ToJsonString();characterDiskHash=DiskHash(path);documents.Remove(id);status.Text="Ficha e animações salvas. Qualquer adversário compatível usa este perfil.";RefreshCharacterSummary();
    }
    private void SaveCharacterAs(string id,string name){
        SaveCharacterLayout();string path=CharacterLibrary.PathFor(Root,id);if(File.Exists(path))throw new InvalidDataException("Este identificador já existe.");characterDocument=characterDocument.DeepClone().AsObject();characterDocument["id"]=id;characterDocument["name"]=name;Profile.Ally.Character=id;characterDiskHash="";characterUndo.Clear();characterRedo.Clear();SaveCharacterPresentation();RefreshCharacterControls();SaveCharacterLayout();
    }
    private void TestCharacterDuel(){SaveCharacterPresentation();Profile.Ally.Character=S(characterDocument,"id");Applied?.Invoke(Profile.Copy());PlayRequested?.Invoke(Profile.Copy());}
    private void CloseCharacterDirector(){
        if(!CharacterDirty){Closed?.Invoke();return;}var dialog=new ConfirmationDialog{Title="Animações não salvas",DialogText="Salvar as alterações na ficha do personagem?",OkButtonText="Salvar e sair",CancelButtonText="Continuar editando"};AddChild(dialog);dialog.AddButton("Descartar alterações locais",true,"discard");dialog.Confirmed+=()=>{try{SaveCharacterPresentation();Closed?.Invoke();}catch(Exception e){status.Text=e.Message;}};dialog.CustomAction+=_=>Closed?.Invoke();dialog.PopupCentered(new(460,180));
    }
    public string GetCharacterDirectorDiagnostics()=>JsonSerializer.Serialize(new{Mode="character",LayoutVersion=2,LayoutCharacter=S(characterDocument,"id"),Instance=GetInstanceId(),UndoCount=characterUndo.Count,RedoCount=characterRedo.Count,Timeline=framesTimeline.GetInteractionDiagnostics(),Zoom=framesTimeline.Zoom,TimelineScrollX=characterTimelineScroll?.ScrollHorizontal,TimelineScrollY=characterTimelineScroll?.ScrollVertical,PreviewFraction=characterPreviewFraction,Document=characterDocument,Action=action,Skill=S(CharacterSkill,"id"),Coin=coinIndex+1,Face=variant,Animation=S(CharacterAnimation,"id"),Frame=characterFrame,TimeMs=characterTime,DurationMs=CharacterAnimationProfile.Milliseconds(CharacterAnimation),Playing=characterPlaying,Dirty=CharacterDirty,Opponent=Profile.Enemy.Character,Ghost=selectedGhost,Event=selectedFrameEvent,Profile},CombatCinemaProfile.Json);
}
