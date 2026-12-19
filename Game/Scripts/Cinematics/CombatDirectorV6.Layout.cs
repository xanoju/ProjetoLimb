using Godot;
using Threadbound.Presentation;

public partial class CombatDirectorV6 {
    private Button playControl=null!,pauseControl=null!,undoControl=null!,redoControl=null!;
    private Label playbackState=null!;
    private readonly Dictionary<string,bool> expandedSections=[];
    private readonly Dictionary<string,int> inspectorScrolls=[];
    private int inspectorPage;
    private readonly List<Label> durationLabels=[];
    private MenuButton markerMenu=null!;

    private Theme DirectorTheme() => StudioWorkbenchUi.Theme();
    private Label SingleLine(Node parent,string text,int size=14,Color? color=null){
        var label=Label(parent,text,size,color);label.AutowrapMode=TextServer.AutowrapMode.Off;
        label.TextOverrunBehavior=TextServer.OverrunBehavior.TrimEllipsis;return label;
    }
    private Button ToolButton(Node parent,string text,string help,Action action,string name){
        var button=Button(parent,text,action,name);button.TooltipText=help;return button;
    }
    private void BuildProfessionalLayout(){
        var workbench=CreateDirectorWorkbench();
        var margin=new MarginContainer{Name="V6Margins"};margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        foreach(string side in new[]{"left","right","top","bottom"})margin.AddThemeConstantOverride("margin_"+side,8);workbench.AddChild(margin);
        var root=new VBoxContainer{Name="V6Workspace"};margin.AddChild(root);

        var header=IAPunkWorkshopTheme.Toolbar(root,"V6Toolbar");
        var titles=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};header.AddChild(titles);
        IAPunkWorkshopTheme.Heading(SingleLine(titles,"COMBAT DIRECTOR · EFEITOS DE CENA",27,IAPunkTheme.Paper));
        context=SingleLine(titles,"Efeitos de cena, câmera, arena e coreografia · Duelo 1×1",12,new("8ca9bb"));
        presetName=new LineEdit{Name="V6PresetName",Text="duel-v6",PlaceholderText="Nome do preset",CustomMinimumSize=new(130,36)};header.AddChild(presetName);
        IAPunkWorkshopTheme.Emphasize(ToolButton(header,"Salvar preset","Salvar preset e encontro com histórico. Ctrl+S.",Save,"V6Save"),IAPunkTile.Clash);
        ToolButton(header,"Carregar","Abrir a biblioteca de presets salvos ou importar um arquivo.",LoadPreset,"V6Load");
        undoControl=ToolButton(header,"↶","Desfazer alteração visual. Ctrl+Z.",Undo,"V6Undo");
        redoControl=ToolButton(header,"↷","Refazer alteração visual. Ctrl+Y.",Redo,"V6Redo");
        IAPunkWorkshopTheme.Emphasize(ToolButton(header,"Testar duelo","Usar estas fichas, skills e configurações no combate real.",()=>{FlushPendingMosaicApply();Profile.Validate();Applied?.Invoke(Profile.Copy());PlayRequested?.Invoke(Profile.Copy());},"V6TestDuel"),IAPunkTile.Player);
        ToolButton(header,ReturnToCharacterEditorOnClose?"Voltar ao Editor":"Fechar","Voltar. Alterações não salvas pedem uma decisão.",Close,"V6Close");

        DirectorWorkspaceNavigation(root);
        var playback=new HFlowContainer{Name="V6Playback"};root.AddChild(playback);
        ToolButton(playback,"|◀","Reiniciar a prévia com as mesmas condições do Core.",Restart,"V6Restart");
        ToolButton(playback,"◀|","Voltar um quadro de apresentação.",()=>Seek(Math.Max(0,duel.PreviewTime-1.0/60)),"V6PreviousFrame");
        playControl=IAPunkWorkshopTheme.Emphasize(ToolButton(playback,"▶ Reproduzir","Reproduzir a sequência. Espaço alterna reprodução e pausa.",Play,"V6Play"),IAPunkTile.Clash);
        pauseControl=ToolButton(playback,"Ⅱ","Pausar a apresentação.",Pause,"V6Pause");
        ToolButton(playback,"|▶","Avançar exatamente um quadro.",Step,"V6NextFrame");
        ToolButton(playback,"Evento ›","Avançar até o próximo evento real da apresentação.",NextMarker,"V6NextMarker");
        ToolButton(playback,"Troca ›","Reproduzir até o fim da ação atual: troca de moedas ou golpe ofensivo.",NextExchange,"V6NextExchange");
        var rates=new OptionButton{Name="V6PlaybackRate",CustomMinimumSize=new(80,36),TooltipText="Velocidade da prévia; não muda RNG, moedas ou dano."};
        foreach(string text in new[]{"0,25×","0,5×","1×","2×"})rates.AddItem(text);rates.Select(2);playback.AddChild(rates);
        rates.ItemSelected+=i=>{rate=new[]{.25,.5,1,2}[(int)i];duel.ToolPlaybackRate=(float)rate;};
        timeLabel=SingleLine(playback,"0.000 s · quadro 0",13);timeLabel.CustomMinimumSize=new(115,0);
        playbackState=SingleLine(playback,"PARADA",12,IAPunkTheme.Cyan);playbackState.SizeFlagsHorizontal=SizeFlags.ShrinkEnd;playbackState.CustomMinimumSize=new(92,0);
        playbackState.AddThemeStyleboxOverride("normal",IAPunkTheme.InkedWell(horizontal:8,vertical:3,border:2));
        dirtyLabel=SingleLine(playback,"SALVO",12,IAPunkTheme.Hazard);dirtyLabel.SizeFlagsHorizontal=SizeFlags.ShrinkEnd;dirtyLabel.CustomMinimumSize=new(78,0);
        dirtyLabel.AddThemeStyleboxOverride("normal",IAPunkTheme.InkedWell(horizontal:8,vertical:3,border:2));
        ToolButton(playback,"▣","Capturar a arena em um arquivo novo, preservando as capturas anteriores.",Capture,"V6Capture");

        mainSplit=new HSplitContainer{Name="V6MainSplit",SizeFlagsVertical=SizeFlags.ExpandFill,SizeFlagsHorizontal=SizeFlags.ExpandFill};root.AddChild(mainSplit);
        leftHost=new VBoxContainer{Name="V6Characters",CustomMinimumSize=new(290,0)};mainSplit.AddChild(leftHost);directorLibraryPanel=leftHost;
        left=Scroll(Panel(leftHost,"Personagens",IAPunkTile.Player),"V6CharacterScroll");
        inspectorSplit=new HSplitContainer{Name="V6InspectorSplit",SizeFlagsHorizontal=SizeFlags.ExpandFill};mainSplit.AddChild(inspectorSplit);
        centerHost=new VBoxContainer{Name="V6Center",CustomMinimumSize=new(420,0),SizeFlagsHorizontal=SizeFlags.ExpandFill};inspectorSplit.AddChild(centerHost);
        rightHost=new VBoxContainer{Name="V6Properties",CustomMinimumSize=new(352,0)};inspectorSplit.AddChild(rightHost);directorInspectorPanel=rightHost;
        inspector=Panel(rightHost,"Propriedades",IAPunkTile.Rival);
        centerSplit=new VSplitContainer{Name="V6CenterSplit",SizeFlagsVertical=SizeFlags.ExpandFill};centerHost.AddChild(centerSplit);

        var live=Panel(centerSplit,"V6LiveArena",IAPunkTile.Clash);var arenaTools=new HFlowContainer{Name="V6ArenaToolbar"};live.AddChild(arenaTools);
        IAPunkWorkshopTheme.Caption(SingleLine(arenaTools,"ARENA · PRÉVIA AO VIVO",19,IAPunkTheme.InkText));
        var display=new MenuButton{Name="V6ViewOptions",Text="Exibir ▾",CustomMinimumSize=new(76,32)};arenaTools.AddChild(display);
        var displayMenu=display.GetPopup();foreach(string option in new[]{"Grade","Guias e pivôs","Câmera de edição","HUD do combate"})displayMenu.AddCheckItem(option);
        displayMenu.AboutToPopup+=()=>{bool[] values=[grid,guides,editCamera,!arenaOnly];for(int i=0;i<values.Length;i++)displayMenu.SetItemChecked(i,values[i]);};
        displayMenu.IdPressed+=id=>{switch(id){case 0:grid=!grid;overlay.Grid=grid;break;case 1:guides=!guides;overlay.Guides=guides;break;case 2:editCamera=!editCamera;break;case 3:arenaOnly=!arenaOnly;if(duel is not null)duel.ToolShowReferenceHud=!arenaOnly;break;}UpdateView();};
        ToolButton(arenaTools,"⛶","Ampliar a arena. Clique novamente para restaurar os painéis.",ToggleFullScreen,"V6ArenaFull");
        viewportHost=new SubViewportContainer{Name="V6ArenaViewport",Stretch=true,CustomMinimumSize=new(390,130),SizeFlagsVertical=SizeFlags.ExpandFill,SizeFlagsHorizontal=SizeFlags.ExpandFill};live.AddChild(viewportHost);
        viewportHost.Resized+=()=>RequestViewportRefresh(2);
        viewport=new SubViewport{Name="V6Arena",Size=new(1280,720),RenderTargetUpdateMode=SubViewport.UpdateMode.Always,GuiDisableInput=true};viewportHost.AddChild(viewport);
        overlay=new ChoreographyArenaOverlay{Name="V6PositioningOverlay"};viewportHost.AddChild(overlay);
        overlay.ActorSelected+=actor=>{selectedActor=actor;selectedBlock=selectedMarker="";RefreshSelection();};
        overlay.ActorActivated+=OpenSpriteEditorForActor;
        overlay.ActorMoved+=(actor,point)=>Edit(()=>{var spawn=actor=="player"?Profile.Ally:Profile.Enemy;spawn.X=CombatMapGrid.Position(point.X,Profile.Grid,Profile.Snap,Profile.ArenaLeft+50,Profile.ArenaRight-50);spawn.Y=CombatMapGrid.Position(point.Y,Profile.Grid,Profile.Snap,300,590);});
        overlay.MeetingMoved+=point=>Edit(()=>{Profile.MeetingX=CombatMapGrid.Position(point.X,Profile.Grid,Profile.Snap,Profile.ArenaLeft+150,Profile.ArenaRight-150);Profile.MeetingY=CombatMapGrid.Position(point.Y,Profile.Grid,Profile.Snap,300,590);});
        overlay.CameraChanged+=(zoom,delta)=>{editCamera=true;editFrame=editFrame with{X=editFrame.X+delta.X/Math.Max(.1f,editFrame.Zoom),Y=editFrame.Y+delta.Y/Math.Max(.1f,editFrame.Zoom),Zoom=Math.Clamp(editFrame.Zoom*zoom,.15f,3)};UpdateView();};
        combatStatusStrip=new CombatDirectorStatusStrip{Name="V6LiveCombatHud"};live.AddChild(combatStatusStrip);
        combatStatusStrip.ActorSelected+=actor=>{selectedActor=actor;selectedBlock=selectedMarker="";RefreshSelection();};
        BuildPhaseScrubberBar(live);
        SingleLine(live,"Clique no personagem p/ editar sprite · arraste p/ mover · +0 (±5) marcos por largura média · roda: zoom",11,new("86a3b6"));

        var chrono=Panel(centerSplit,"V6Choreography",IAPunkTile.Player);directorTimelinePanel=chrono.GetParent<Control>();var timelineTools=new HFlowContainer{Name="V6TimelineToolbar"};chrono.AddChild(timelineTools);
        IAPunkWorkshopTheme.Caption(SingleLine(timelineTools,"COREOGRAFIA",16,IAPunkTheme.InkText));
        ToolButton(timelineTools,"+ Clipe","Adicionar um trecho à trilha do personagem selecionado.",AddBlock,"V6AddClip");
        var edit=new MenuButton{Name="V6TimelineEdit",Text="Editar ▾",CustomMinimumSize=new(76,36)};timelineTools.AddChild(edit);
        var menu=edit.GetPopup();foreach(string text in new[]{"Dividir clipe","Vincular evento ao clipe","Remover seleção","Adicionar evento visual"})menu.AddItem(text);
        menu.IdPressed+=id=>{try{switch(id){case 0:SplitBlock();break;case 1:LinkMarker();break;case 2:RemoveSelection();break;case 3:AddMarker();break;}}catch(Exception error){status.Text=error.Message;}};
        var zoom=new HSlider{Name="V6TimelineZoom",MinValue=.5,MaxValue=8,Value=1,CustomMinimumSize=new(78,28),TooltipText="Zoom horizontal da timeline. Ctrl + roda também funciona."};timelineTools.AddChild(zoom);
        zoom.ValueChanged+=v=>{timeline.Zoom=v;timeline.QueueRedraw();};
        var actions=new HFlowContainer();chrono.AddChild(actions);
        actionPicker=new OptionButton{Name="V6ResolvedActions",CustomMinimumSize=new(170,32),SizeFlagsHorizontal=SizeFlags.ExpandFill,FitToLongestItem=false,ClipText=true};actions.AddChild(actionPicker);actionPicker.ItemSelected+=SelectResolvedAction;
        markerMenu=new MenuButton{Name="V6MarkerMenu",Text="11 eventos ▾",CustomMinimumSize=new(96,32)};actions.AddChild(markerMenu);
        markerMenu.GetPopup().AboutToPopup+=()=>{var menu=markerMenu.GetPopup();menu.Clear();var r=Recipe(selectedActor);for(int i=0;i<r.Markers.Count;i++){var m=r.Markers[i];menu.AddItem($"{i+1:00} · {m.Name} · {m.Time*1000:0} ms"+(m.Applicable?"":" · N/A"),i);}};
        markerMenu.GetPopup().IdPressed+=i=>{selectedMarker=Recipe(selectedActor).Markers[(int)i].Id;selectedBlock="";ShowAnimationInspector();RefreshTimeline();};
        ToolButton(actions,"Ajustar","Ajustar a ação inteira à largura da timeline.",()=>{zoom.Value=1;timeline.Zoom=1;timeline.QueueRedraw();},"V6TimelineFit");
        var scroll=new ScrollContainer{Name="V6TimelineScroll",SizeFlagsVertical=SizeFlags.ExpandFill,HorizontalScrollMode=ScrollContainer.ScrollMode.Auto,CustomMinimumSize=new(0,120)};chrono.AddChild(scroll);
        timeline=new ChoreographyTimelineView{Name="V6Timeline"};scroll.AddChild(timeline);
        timeline.MarkerSelected+=id=>{selectedMarker=id;selectedBlock="";ShowAnimationInspector();RefreshTimeline();};
        timeline.BlockSelected+=key=>{SelectRecipeById(key.Split('|')[0]);selectedBlock=key.Split('|')[1];selectedMarker="";ShowAnimationInspector();RefreshTimeline();};
        timeline.MarkerMoved+=(id,at)=>Edit(()=>EnsureRecipe().SetMarker(id,at));
        timeline.BlockMoved+=(key,start,length)=>{SelectRecipeById(key.Split('|')[0]);Edit(()=>{var recipe=EnsureRecipe();var block=recipe.Blocks.Single(b=>b.Id==key.Split('|')[1]);recipe.MoveBlock(block.Id,start,length,block.Speed);});};
        timeline.Seek+=SeekLocal;
        status=SingleLine(root,"Prévia parada · selecione um personagem, uma skill e uma moeda.",12,new("7fcbd3"));
        PolishDirectorUi();
        Callable.From(()=>{ClampWorkspace();playControl.GrabFocus();}).CallDeferred();
    }
    private void ShowAnimationInspector(){var tabs=inspector.GetNodeOrNull<TabContainer>("V6InspectorTabs");if(tabs is not null)tabs.CurrentTab=4;inspectorPage=4;RefreshInspector();}

    private void ClampWorkspace(){
        if(!IsInstanceValid(mainSplit)||!IsInstanceValid(centerSplit))return;
        // Native containers own child rectangles; only constrain splitter offsets.
        int width=(int)directorWorkbench.Size.X;
        mainSplit.SplitOffsets=[Math.Clamp(mainSplit.SplitOffsets.FirstOrDefault(),-40,Math.Max(0,width-900))];
        inspectorSplit.SplitOffsets=[Math.Clamp(inspectorSplit.SplitOffsets.FirstOrDefault(),-Math.Max(0,width-1000),Math.Max(0,width-900))];
        centerSplit.SplitOffsets=[Math.Clamp(centerSplit.SplitOffsets.FirstOrDefault(),-60,Math.Max(0,(int)directorWorkbench.Size.Y-650))];
    }
    private void RefreshEditingSummary(){
        dirtyLabel.Text=Serialize()==saved?"SALVO":"ALTERADO";
        UpdatePlaybackControls();
        RefreshTimeline();
        foreach(var label in durationLabels.Where(IsInstanceValid)){
            var b=Recipe(selectedActor).Blocks.FirstOrDefault(b=>b.Id==selectedBlock)??Recipe(selectedActor).Blocks[0];
            label.Text=$"Duração: {(b.End-b.Start)*1000:0} ms · {Math.Round((b.End-b.Start)*60)} quadros";
        }
    }
    private void UpdatePlaybackControls(){
        if(!IsInstanceValid(playControl))return;
        pauseControl.Disabled=!playing;undoControl.Disabled=undo.Count==0;redoControl.Disabled=redo.Count==0;
        playbackState.Text=playing?"RODANDO":started&&duel.Busy?"PAUSADA":started?"CONCLUÍDA":"PARADA";
        actionPicker.Disabled=resolvedActions.Count==0;
        if(actionPicker.ItemCount==0){actionPicker.AddItem("Reproduza ou avance para inspecionar as trocas");actionPicker.Select(0);}
        markerMenu.Text=Recipe(selectedActor).Markers.Count+" eventos ▾";
        foreach(var pair in animationLabels){if(duel.RenderedSprites.TryGetValue(pair.Key,out var sprite)&&IsInstanceValid(pair.Value)){pair.Value.Text="Prévia · quadro "+(sprite.Frame+1);pair.Value.TooltipText=sprite.Path;}}
    }
    public override void _Input(InputEvent input){
        if(IsInstanceValid(inlineSpriteStudio))return;
        if(characterMode&&input is InputEventMouseButton{Pressed:true,ButtonIndex:MouseButton.Right}&&framesTimeline.CancelInteraction()){GetViewport().SetInputAsHandled();return;}
        if(input is not InputEventKey{Pressed:true,Echo:false} key)return;
        if(characterMode&&key.Keycode==Key.Escape&&framesTimeline.CancelInteraction()){GetViewport().SetInputAsHandled();return;}
        bool typing=GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit;
        if(key.Keycode==Key.Space&&!key.CtrlPressed&&!typing){if(characterMode)PlayCharacterAnimation();else if(playing)Pause();else Play();GetViewport().SetInputAsHandled();}
    }
    public override void _ShortcutInput(InputEvent input){
        if(IsInstanceValid(inlineSpriteStudio))return;
        if(input is not InputEventKey{Pressed:true,Echo:false,CtrlPressed:true} key)return;
        try{
            if(characterMode){if(key.Keycode==Key.S)SaveCharacterPresentation();else if(key.Keycode==Key.Z)CharacterHistory(key.ShiftPressed);else if(key.Keycode==Key.Y)CharacterHistory(true);else return;GetViewport().SetInputAsHandled();return;}
            if(key.Keycode==Key.S){GetViewport().GuiGetFocusOwner()?.ReleaseFocus();Save();}
            else if(GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit)return;
            else if(key.Keycode==Key.Z){if(key.ShiftPressed)Redo();else Undo();}
            else if(key.Keycode==Key.Y)Redo();else return;
            GetViewport().SetInputAsHandled();
        }catch(Exception error){status.Text=error.Message;}
    }
}
