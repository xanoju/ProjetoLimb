using Godot;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public partial class CombatDirectorV6 {
    private void BindExistingCharacterClip(string id){CharacterEdit(()=>{if(action=="combo"&&CharacterSkill["coins"]![coinIndex]?[variant+"_sequence"] is JsonArray sequence){_ = CharacterAnimationProfile.Animation(characterDocument,id);sequence[Math.Clamp(sequenceIndex,0,sequence.Count-1)]!["animation"]=id;}else CharacterAnimationProfile.Bind(characterDocument,action,S(CharacterSkill,"id"),coinIndex,variant,id);characterFrame=0;characterTime=0;selectedGhost=selectedFrameEvent="";});RefreshCharacterControls();}
    private void BindExistingCharacterClipDialog(){
        var animations=characterDocument["animations"]!.AsArray().OfType<JsonObject>().ToArray();var dialog=new AcceptDialog{Name="CDExistingClipDialog",Title="Clips já vinculados à ficha",OkButtonText="Vincular clip"};AddChild(dialog);var list=new ItemList{Name="CDExistingClips",CustomMinimumSize=new(560,260)};dialog.AddChild(list);foreach(var a in animations)list.AddItem(S(a,"name",S(a,"id"))+" · "+a["frames"]!.AsArray().Count+" frames");int selected=-1;list.ItemSelected+=i=>selected=(int)i;dialog.Confirmed+=()=>{if(selected>=0){BindExistingCharacterClip(S(animations[selected],"id"));dialog.QueueFree();}};dialog.Canceled+=dialog.QueueFree;dialog.PopupCentered(new(600,340));
    }
    private (string Name,string File)[] ReadyCharacterClips()=>Directory.Exists(Path.Combine(GameRoot,"Animations/Ready"))?Directory.EnumerateFiles(Path.Combine(GameRoot,"Animations/Ready"),"animation.json",SearchOption.AllDirectories).Order().Select(f=>(S(CharacterAnimationImport.ReadValidated(f,GameRoot),"name",Path.GetFileName(Path.GetDirectoryName(f))!),f)).ToArray():[];
    private void BindCharacterReady(string file){CharacterEdit(()=>{
        var source=CharacterAnimation.DeepClone().AsObject();string id=CharacterAnimationProfile.NewId("director");source["id"]=id;characterDocument["animations"]!.AsArray().Add(source);
        CharacterAnimationImport.Apply(characterDocument,id,file,GameRoot);var manifest=CharacterAnimationImport.ReadValidated(file,GameRoot);source["name"]=S(manifest,"name",id);CharacterAnimationProfile.Configure(source);if(action=="idle")source["director"]!["loop"]=true;
        if(action=="combo"&&CharacterSkill["coins"]![coinIndex]?[variant+"_sequence"] is JsonArray sequence)sequence[Math.Clamp(sequenceIndex,0,sequence.Count-1)]!["animation"]=id;
        else CharacterAnimationProfile.Bind(characterDocument,action,S(CharacterSkill,"id"),coinIndex,variant,id);characterFrame=0;characterTime=0;selectedGhost=selectedFrameEvent="";
    });RefreshCharacterControls();}
    private void BindCharacterReadyDialog(){
        var entries=ReadyCharacterClips();var dialog=new AcceptDialog{Name="CDReadyDialog",Title="Biblioteca existente · vincular clip",OkButtonText="Vincular à ação selecionada"};AddChild(dialog);var box=new VBoxContainer{CustomMinimumSize=new(560,0)};dialog.AddChild(box);SingleLine(box,"Os PNGs permanecem na biblioteca. A ficha salva referências e seus próprios tempos.",13);
        var list=new ItemList{Name="CDReadyClips",CustomMinimumSize=new(560,260)};box.AddChild(list);foreach(var item in entries)list.AddItem(item.Name);int selected=-1;list.ItemSelected+=i=>selected=(int)i;dialog.Confirmed+=()=>{if(selected<0)return;try{BindCharacterReady(entries[selected].File);dialog.QueueFree();}catch(Exception e){status.Text=e.Message;}};dialog.Canceled+=dialog.QueueFree;dialog.PopupCentered(new(600,370));
    }
    private void OpenCharacterSprites(bool replace,bool ghostSource=false){
        var ready=ReadyCharacterClips();var sources=new List<(string Label,JsonArray Frames)>();
        foreach(var a in characterDocument["animations"]!.AsArray())sources.Add(("Ficha · "+S(a,"name",S(a,"id")),a!["frames"]!.AsArray()));
        foreach(var entry in ready){var frames=CharacterAnimationImport.ReadValidated(entry.File,GameRoot)["frames"]!.DeepClone().AsArray();foreach(var f in frames)f!.AsObject().Remove("ghosts");sources.Add(("Ready · "+entry.Name,frames));}
        var dialog=new AcceptDialog{Name="CDSpritesDialog",Title=ghostSource?"Sprite de origem do fantasma":replace?"Substituir sprite":"Adicionar sprites da biblioteca",OkButtonText=replace?"Substituir":"Usar frames selecionados"};AddChild(dialog);var box=new VBoxContainer{CustomMinimumSize=new(620,0)};dialog.AddChild(box);
        var source=new OptionButton{Name="CDSpriteSource",FitToLongestItem=false,ClipText=true,CustomMinimumSize=new(0,36)};box.AddChild(source);foreach(var s in sources)source.AddItem(s.Label);
        var row=new HBoxContainer();box.AddChild(row);var list=new ItemList{Name="CDSourceFrames",SelectMode=replace||ghostSource?ItemList.SelectModeEnum.Single:ItemList.SelectModeEnum.Multi,CustomMinimumSize=new(350,240),SizeFlagsHorizontal=SizeFlags.ExpandFill};row.AddChild(list);
        var preview=new TextureRect{CustomMinimumSize=new(220,220),ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered};row.AddChild(preview);
        void Fill(){list.Clear();if(sources.Count==0)return;int n=0;foreach(var f in sources[source.Selected].Frames)list.AddItem($"{++n:000} · {f!["duration_ms"]} ms · {Path.GetFileName(S(f,"sprite"))}");}
        source.ItemSelected+=_=>Fill();list.ItemSelected+=i=>preview.Texture=FullSprite(S(sources[source.Selected].Frames[(int)i],"sprite"));
        dialog.Confirmed+=()=>{var indices=list.GetSelectedItems();if(indices.Length==0)return;var frames=indices.Select(i=>sources[source.Selected].Frames[i]!.DeepClone().AsObject()).ToArray();CharacterEdit(()=>{
            var animation=EditableAnimation();if(ghostSource){SelectedCharacterGhost().Layer["sprite"]=S(frames[0],"sprite");var info=SpriteSourceMetadata.Read(S(frames[0],"sprite"));SelectedCharacterGhost().Layer["source_size"]=new JsonArray(info.Width,info.Height);}
            else if(replace){CharacterAnimationProfile.Replace(animation,characterFrame,frames[0]);fittedAnimation="";}else CharacterAnimationProfile.Insert(animation,characterFrame+1,frames);
        });dialog.QueueFree();};dialog.Canceled+=dialog.QueueFree;Fill();dialog.PopupCentered(new(680,380));
    }
    // Stable automation entry point. UI handlers above use the same operations.
    public string CharacterDirectorCommand(string request){
        if(!characterMode)throw new InvalidOperationException("Abra o modo Personagem.");var q=JsonNode.Parse(request)!.AsObject();string op=S(q,"op");int index=(int)CharacterAnimationProfile.Number(q,"frame",characterFrame+1)-1;
        switch(op){
            case "select":if(q["character"] is not null&&S(q,"character")!=S(characterDocument,"id")){if(CharacterDirty)throw new InvalidDataException("Salve a ficha atual antes de selecionar outra pela automação.");SelectCharacter(S(q,"character"));}
                if(q["skill"] is not null)skillIndices["player"]=characterDocument["skills"]!.AsArray().Select((s,i)=>(s,i)).Single(x=>S(x.s,"id")==S(q,"skill")).i;
                if(q["action"] is not null)action=S(q,"action");if(q["coin"] is not null)coinIndex=(int)CharacterAnimationProfile.Number(q,"coin",1)-1;if(q["face"] is not null)variant=S(q,"face");characterFrame=0;characterTime=0;selectedGhost=selectedFrameEvent="";RefreshCharacterControls();break;
            case "frame":SelectCharacterFrame(index);break;
            case "duration":CharacterEdit(()=>CharacterAnimationProfile.Duration(EditableAnimation(),index,(int)CharacterAnimationProfile.Number(q,"milliseconds",120)));break;
            case "duplicate":CharacterEdit(()=>characterFrame=CharacterAnimationProfile.Duplicate(EditableAnimation(),index));break;
            case "remove":CharacterEdit(()=>CharacterAnimationProfile.Remove(EditableAnimation(),index));break;
            case "move":CharacterEdit(()=>{int to=(int)CharacterAnimationProfile.Number(q,"to",1)-1;CharacterAnimationProfile.Move(EditableAnimation(),index,to);characterFrame=to;});break;
            case "contact":characterFrame=index;PlaceCharacterContact(S(q,"kind","offense"),new((float)CharacterAnimationProfile.Number(q,"x",0),(float)CharacterAnimationProfile.Number(q,"y",0)));break;
            case "ghost":characterFrame=index;AddCharacterGhost();break;
            case "bind_ready":BindCharacterReady(S(q,"manifest"));break;
            case "bind_animation":BindExistingCharacterClip(S(q,"animation"));break;
            case "save":SaveCharacterPresentation();break;
            case "save_as":SaveCharacterAs(S(q,"id"),S(q,"name"));break;
            case "restore_document":
                var draft=q["document"]?.DeepClone().AsObject()??throw new InvalidDataException("Documento de recuperação ausente.");
                if(S(draft,"id")!=S(characterDocument,"id"))throw new InvalidDataException("Abra a ficha correspondente antes de restaurar o rascunho.");
                var errors=CharacterLibrary.Validate(draft,GameRoot);if(errors.Count>0)throw new InvalidDataException(string.Join("\n",errors));
                CharacterEdit(()=>characterDocument=draft);RefreshCharacterControls();break;
            case "undo":CharacterHistory(false);break;
            case "redo":CharacterHistory(true);break;
            default:throw new InvalidDataException("Operação de Director desconhecida: "+op);
        }return GetCharacterDirectorDiagnostics();
    }
}
