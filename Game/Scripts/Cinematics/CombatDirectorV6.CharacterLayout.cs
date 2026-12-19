using Godot;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public partial class CombatDirectorV6 {
    private Button CharacterColumnButton(Node parent,string text,string help,Action callback,string name){var button=ToolButton(parent,text,help,callback,name);button.ClipText=true;button.SizeFlagsHorizontal=SizeFlags.ExpandFill;return button;}
    private void BuildCharacterLayout(){
        var workbench=CreateDirectorWorkbench();
        var margin=new MarginContainer{Name="CharacterDirectorMargins"};margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);foreach(var side in new[]{"left","right","top","bottom"})margin.AddThemeConstantOverride("margin_"+side,8);workbench.AddChild(margin);
        var root=new VBoxContainer{Name="CharacterDirectorWorkspace"};margin.AddChild(root);
        var header=IAPunkWorkshopTheme.Toolbar(root,"V6Toolbar");var heading=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};header.AddChild(heading);
        IAPunkWorkshopTheme.Heading(SingleLine(heading,"DIRECTOR DE PERSONAGEM",27,IAPunkTheme.Paper));characterHeading=SingleLine(heading,"",14,new("8ca9bb"));
        ToolButton(header,"Salvar ficha","Salva frames, ações, moedas, contatos e camadas na ficha, com backup.",SaveCharacterPresentation,"CDSave");
        ToolButton(header,"Salvar como…","Cria outra ficha com referências aos mesmos PNGs.",CharacterSaveAsDialog,"CDSaveAs");
        undoControl=ToolButton(header,"↶","Desfazer somente a edição deste personagem.",()=>CharacterHistory(false),"CDUndo");redoControl=ToolButton(header,"↷","Refazer a edição.",()=>CharacterHistory(true),"CDRedo");
        IAPunkWorkshopTheme.Emphasize(ToolButton(header,"Salvar e testar duelo","Usa as fichas salvas e o Core real; não exige preset de confronto.",TestCharacterDuel,"CDTestDuel"));ToolButton(header,ReturnToCharacterEditorOnClose?"Voltar ao Editor":"Fechar","Voltar sem perder alterações não salvas.",CloseCharacterDirector,"CDClose");
        DirectorWorkspaceNavigation(root);
        var body=new HSplitContainer{Name="CDMainSplit",SizeFlagsVertical=SizeFlags.ExpandFill};root.AddChild(body);
        var leftPanel=new VBoxContainer{Name="CDLibraryHost",CustomMinimumSize=new(302,0)};directorLibraryPanel=leftPanel;body.AddChild(leftPanel);characterDetails=Scroll(Panel(leftPanel,"CDCharacterPanel",IAPunkTile.Player),"CDCharacterScroll");
        var rightSplit=new HSplitContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};body.AddChild(rightSplit);var center=new VBoxContainer{CustomMinimumSize=new(450,0),SizeFlagsHorizontal=SizeFlags.ExpandFill};rightSplit.AddChild(center);
        var rightPanel=new VBoxContainer{Name="CDInspectorHost",CustomMinimumSize=new(374,0)};directorInspectorPanel=rightPanel;rightSplit.AddChild(rightPanel);characterInspector=Scroll(Panel(rightPanel,"CDPropertyPanel",IAPunkTile.Rival),"CDPropertyScroll");
        var split=new VSplitContainer{Name="CDCanvasTimelineSplit",SizeFlagsVertical=SizeFlags.ExpandFill};characterCanvasTimelineSplit=split;center.AddChild(split);split.DragStarted+=()=>characterDividerDragging=true;split.DragEnded+=FinishCharacterDividerDrag;split.Resized+=QueueCharacterLayout;split.SortChildren+=()=>{if(!applyingCharacterLayout)QueueCharacterLayout();};
        var live=Panel(split,"CDLiveArena",IAPunkTile.Clash);var arenaRow=new HFlowContainer();live.AddChild(arenaRow);IAPunkWorkshopTheme.Heading(SingleLine(arenaRow,"PRÉVIA DA AÇÃO SELECIONADA",19,IAPunkTheme.Paper));
        var mirror=new CheckBox{Name="CDMirror",Text="Espelhar"};arenaRow.AddChild(mirror);mirror.Toggled+=v=>{characterCanvas.Mirror=v;characterCanvas.QueueRedraw();};
        characterCanvas=new CharacterFrameCanvas{Name="CDSpriteCanvas",CustomMinimumSize=new(380,156),SizeFlagsVertical=SizeFlags.ExpandFill,Tool="view"};live.AddChild(characterCanvas);characterCanvas.ContactPlaced+=PlaceCharacterContact;
        var playback=new HFlowContainer();live.AddChild(playback);ToolButton(playback,"|◀","Primeiro frame.",()=>SelectCharacterFrame(0),"CDRestart");ToolButton(playback,"◀|","Frame anterior.",()=>StepCharacterFrame(-1),"CDPreviousFrame");
        ToolButton(playback,"▶ / Ⅱ","Reproduzir ou pausar só este clip.",PlayCharacterAnimation,"CDPlay");ToolButton(playback,"|▶","Próximo frame.",()=>StepCharacterFrame(1),"CDNextFrame");
        var rate=new OptionButton{Name="CDPreviewSpeed",CustomMinimumSize=new(78,36)};foreach(var s in new[]{"0,25×","0,5×","1×","2×"})rate.AddItem(s);rate.Select(2);playback.AddChild(rate);rate.ItemSelected+=i=>characterRate=new[]{.25,.5,1,2}[(int)i];
        var playbackInfo=new HBoxContainer();live.AddChild(playbackInfo);characterDuration=SingleLine(playbackInfo,"",14);characterState=SingleLine(playbackInfo,"SALVO",14,new("e5c58b"));characterState.CustomMinimumSize=new(70,0);playbackState=SingleLine(playbackInfo,"PAUSADA",14,new("71d2d8"));playbackState.CustomMinimumSize=new(65,0);
        var timelinePanel=Panel(split,"CDTimelinePanel",IAPunkTile.Player);directorTimelinePanel=timelinePanel.GetParent<Control>();var tools=new HFlowContainer();timelinePanel.AddChild(tools);IAPunkWorkshopTheme.Heading(SingleLine(tools,"FRAMES · UMA ANIMAÇÃO",18,IAPunkTheme.Paper));
        ToolButton(tools,"+ Sprites","Inserir frames por referência à biblioteca.",()=>OpenCharacterSprites(false),"CDAddSprites");ToolButton(tools,"Trocar","Substituir o sprite do frame sem mudar seu tempo.",()=>OpenCharacterSprites(true),"CDReplaceSprite");
        var edits=new HFlowContainer();timelinePanel.AddChild(edits);ToolButton(edits,"Duplicar frame","Copia tempo, contatos e camadas; cria outro ID de frame.",()=>CharacterEdit(()=>characterFrame=CharacterAnimationProfile.Duplicate(EditableAnimation(),characterFrame)),"CDDuplicateFrame");
        ToolButton(edits,"Remover","Remove somente o frame selecionado.",()=>CharacterEdit(()=>CharacterAnimationProfile.Remove(EditableAnimation(),characterFrame)),"CDRemoveFrame");
        ToolButton(edits,"+ Fantasma","Camada Afterimage do Studio, sem duplicar o PNG.",AddCharacterGhost,"CDAddGhost");
        var zoom=new HSlider{Name="CDTimelineZoom",MinValue=.05,MaxValue=10,Step=.05,Value=1,CustomMinimumSize=new(80,36),SizeFlagsHorizontal=SizeFlags.ExpandFill};edits.AddChild(zoom);zoom.ValueChanged+=v=>{framesTimeline.Zoom=v;framesTimeline.QueueRedraw();};
        var scroll=new ScrollContainer{Name="CDTimelineScroll",SizeFlagsVertical=SizeFlags.ExpandFill,HorizontalScrollMode=ScrollContainer.ScrollMode.Auto,VerticalScrollMode=ScrollContainer.ScrollMode.Auto,CustomMinimumSize=new(0,154)};timelinePanel.AddChild(scroll);characterTimelineScroll=scroll;
        framesTimeline=new CharacterFramesTimeline{Name="CDFramesTimeline",Texture=FullSprite,SizeFlagsVertical=SizeFlags.ExpandFill};scroll.AddChild(framesTimeline);scroll.Resized+=()=>framesTimeline.QueueRedraw();
        framesTimeline.FrameSelected+=SelectCharacterFrame;framesTimeline.FrameDurationPreview+=PreviewCharacterFrameDuration;framesTimeline.FrameDurationChanged+=(i,ms)=>CharacterEdit(()=>CharacterAnimationProfile.Duration(EditableAnimation(),i,ms));framesTimeline.FrameMoved+=(from,to)=>CharacterEdit(()=>{CharacterAnimationProfile.Move(EditableAnimation(),from,to);characterFrame=to;});
        framesTimeline.GhostSelected+=id=>{selectedGhost=id;selectedFrameEvent="";RefreshCharacterInspector();RefreshCharacterPreview();};
        framesTimeline.GhostChanged+=(id,start,length)=>CharacterEdit(()=>{EditableAnimation();var item=CharacterDirectorData.Ghosts(CharacterAnimation).Single(x=>S(x.Layer,"id")==id);item.Layer["start_offset_ms"]=start-(item.Start-CharacterAnimationProfile.Number(item.Layer,"start_offset_ms",0));item.Layer["duration_ms"]=Math.Round(length);});
        framesTimeline.EventSelected+=id=>{selectedFrameEvent=id;selectedGhost="";RefreshCharacterInspector();};framesTimeline.EventMoved+=(id,at)=>CharacterEdit(()=>CharacterAnimationProfile.SetEvent(EditableAnimation(),id,at));
        status=SingleLine(root,"Biblioteca → ficha/skill → frames e contatos → salvar → duelo automático",13,IAPunkTheme.Cyan);LoadCharacterLayout();PolishDirectorUi();
    }
    private OptionButton CharacterOption(Node parent,string name,IEnumerable<(string Id,string Label)> items,string selected,Action<string> change){
        var option=new OptionButton{Name=name,FitToLongestItem=false,ClipText=true,CustomMinimumSize=new(0,36),SizeFlagsHorizontal=SizeFlags.ExpandFill};var values=items.ToArray();foreach(var item in values){option.AddItem(item.Label);option.SetItemMetadata(option.ItemCount-1,item.Id);if(item.Id==selected)option.Select(option.ItemCount-1);}parent.AddChild(option);option.ItemSelected+=i=>{if(!characterFilling)change(values[(int)i].Id);};return option;
    }
    private void RefreshCharacterControls(){
        characterFilling=true;try{
            Clear(characterDetails);SingleLine(characterDetails,"01 · PERSONAGEM",18,new("e5c18b"));
            var roster=Directory.GetFiles(Root,"*.json").Order().Select(RosterEntry).ToArray();characterPicker=CharacterOption(characterDetails,"CDCharacterPicker",roster.Select(x=>(x.Id,x.Name)),S(characterDocument,"id"),SelectCharacter);characterPicker.Disabled=LockedRoster is not null;
            var portrait=new TextureRect{Texture=PortraitTexture(S(characterDocument,"portrait",S(CharacterCurrentFrame,"sprite"))),ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered,CustomMinimumSize=new(0,105)};characterDetails.AddChild(portrait);
            CharacterColumnButton(characterDetails,"Ficha / Skills","Editar atributos, passivas e quantidade de moedas.",()=>{if(CharacterDirty)SaveCharacterPresentation();EditCharacterRequested?.Invoke(S(characterDocument,"id"));},"CDEditCharacter");
            SingleLine(characterDetails,"02 · SKILL E AÇÃO",18,new("e5c18b"));characterSkills=CharacterOption(characterDetails,"CDSkillPicker",characterDocument["skills"]!.AsArray().Select(s=>(S(s,"id"),S(s,"name"))),S(CharacterSkill,"id"),id=>{characterPlaying=false;skillIndices["player"]=characterDocument["skills"]!.AsArray().Select((s,i)=>(s,i)).Single(x=>S(x.s,"id")==id).i;coinIndex=0;characterFrame=0;characterTime=0;RefreshCharacterControls();});
            SingleLine(characterDetails,"AÇÃO",13,new("e5c18b"));characterActions=CharacterOption(characterDetails,"CDActionPicker",new[]{("idle","Idle / respiração"),("dash","Dash / aproximação"),("coin","Moeda / variante"),("combo","Dano pós-Clash"),("hit","Receber dano"),("recovery","Recuperação")},action,ChangeCharacterAction);
            if(action is "coin" or "combo"){
                int count=CharacterSkill["coins"]!.AsArray().Count;coinIndex=Math.Clamp(coinIndex,0,count-1);characterCoins=CharacterOption(characterDetails,"CDCoinPicker",Enumerable.Range(1,count).Select(i=>(i.ToString(),"Moeda "+i)),(coinIndex+1).ToString(),id=>{characterPlaying=false;coinIndex=int.Parse(id)-1;characterFrame=0;characterTime=0;selectedGhost=selectedFrameEvent="";RefreshCharacterControls();});
                var faces=new[]{("heads","CARA"),("tails","COROA"),("victory","VITÓRIA · ataque do Clash"),("destroyed","DERROTA · defesa do Clash")};characterFaces=CharacterOption(characterDetails,"CDFacePicker",action=="combo"?faces.Take(2):faces,variant,id=>{characterPlaying=false;variant=id;characterFrame=0;characterTime=0;selectedGhost=selectedFrameEvent="";RefreshCharacterControls();});
            }
            var clips=DirectorFold(characterDetails,"Biblioteca de clips",true,"character_clips");
            CharacterColumnButton(clips,"Vincular clip pronto…","Seleciona um pacote existente; PNGs permanecem referências.",BindCharacterReadyDialog,"CDBindReady");
            CharacterColumnButton(clips,"Clips desta ficha…","Reutilizar uma animação já associada ao personagem.",BindExistingCharacterClipDialog,"CDBindExisting");
            var clip=CharacterAnimation;SingleLine(clips,"CLIP · "+S(clip,"name",S(clip,"id")),13).TooltipText=S(clip,"id");
            if(CharacterAnimationProfile.Binding(characterDocument,action,S(CharacterSkill,"id"),coinIndex,variant).Length==0)Label(clips,"AÇÃO SEM CLIP: prévia usa Idle como reserva. Vincule um clip para cadastrar esta ação.",13,new("edbe74"));
            var test=DirectorFold(characterDetails,"Teste de duelo · avançado",false,"character_test");var opponent=CharacterOption(test,"CDOpponentPicker",roster.Select(x=>(x.Id,x.Name)),Profile.Enemy.Character,id=>{Profile.Enemy.Character=id;skillIndices["enemy"]=0;});opponent.Disabled=LockedRoster is not null;
            faceScript=new LineEdit{Name="CDFaces",Text=faceScript?.Text??"",CustomMinimumSize=new(0,36),PlaceholderText="Faces de laboratório: HHHTT",TooltipText="Vazio usa o RNG do Core. Só o laboratório aceita amostras controladas."};test.AddChild(faceScript);
            characterHeading.Text=S(characterDocument,"name")+" / "+S(CharacterSkill,"name")+" / "+(action is "coin" or "combo"?$"moeda {coinIndex+1} · {variant}":action);
            RefreshCharacterPreview();RefreshCharacterInspector();RefreshCharacterSummary();
        }finally{characterFilling=false;PolishDirectorUi();}
    }
    private void CharacterSaveAsDialog(){
        var dialog=new AcceptDialog{Name="CDSaveAsDialog",Title="Salvar como outra ficha",OkButtonText="Criar ficha"};AddChild(dialog);var box=new VBoxContainer{CustomMinimumSize=new(420,0)};dialog.AddChild(box);SingleLine(box,"Nome do personagem",14);var name=new LineEdit{Name="CDNewCharacterName",Text=S(characterDocument,"name")+" · cópia"};box.AddChild(name);SingleLine(box,"Identificador estável (letras minúsculas, números, _)",13);var id=new LineEdit{Name="CDNewCharacterId",Text="personagem_"+DateTime.UtcNow.ToString("HHmmss")};box.AddChild(id);dialog.Confirmed+=()=>{try{SaveCharacterAs(id.Text,name.Text);dialog.QueueFree();}catch(Exception e){status.Text=e.Message;}};dialog.Canceled+=dialog.QueueFree;dialog.PopupCentered(new(470,230));
    }
    private void OpenEncounterWorkspace(){
        if(CharacterDirty){var dialog=new ConfirmationDialog{Title="Salvar a ficha antes do encontro?",DialogText="As animações editadas pertencem à ficha. Salve para usá-las na prévia do encontro.",OkButtonText="Salvar e abrir encontro",CancelButtonText="Continuar editando"};AddChild(dialog);dialog.Confirmed+=()=>{SaveCharacterPresentation();dialog.QueueFree();OpenEncounterWorkspace();};dialog.Canceled+=()=>{if(FindChild("CDModeCharacter",true,false) is Godot.Button b)b.SetPressedNoSignal(true);dialog.QueueFree();};dialog.PopupCentered(new(580,220));return;}SaveCharacterLayout();characterMode=false;Clear(this);saved=Serialize();BuildLayout();RecreateDuel(false);RefreshSelection();LoadLayout();
    }
    private void ReturnToCharacterWorkspace(){playing=false;rebuildDelay=-1;characterMode=true;Clear(this);InitializeCharacterDirector();}
}
