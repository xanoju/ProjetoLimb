using Godot;

using Threadbound.Presentation;

using System.Text.RegularExpressions;

using System.Text.Json.Nodes;


public partial class CombatManagerView:Control {

    public event Action? Closed;public event Action<CombatCinemaProfile>? Applied,PlayRequested;

    public CombatCinemaProfile Profile=new(){Enabled=true};
    public (string Player,string Enemy)? LockedRoster {get;init;}

    private Control layout=null!;private CombatPlacementCanvas map=null!;private Label status=null!;private ItemList actors=null!;private VBoxContainer actorFields=null!;private bool loading,demoTracking;private float demoTime=-1;private int demoHit=-1;
    private SpinBox? actorXSpin,actorYSpin,actorScaleSpin;private CheckBox? actorFaceCheck;
    private static List<(string Id,string Name)>? cachedCharacterRoster;

    private string? auditStoreRoot;private string StorageRoot=>auditStoreRoot??GameRoot;private readonly CombatCinematicDirector preview=new();private string GameRoot=>ProjectSettings.GlobalizePath("res://");

    private Window.ContentScaleModeEnum previousScaleMode;
    public override void _EnterTree(){
        previousScaleMode=GetWindow().ContentScaleMode;
        GetWindow().ContentScaleMode=Window.ContentScaleModeEnum.Disabled;
    }
    public override void _ExitTree(){CloseMosaicFullscreenPreview();GetWindow().ContentScaleMode=previousScaleMode;}
    public override void _Ready(){Theme=IAPunkWorkshopTheme.Shared;if(OS.GetCmdlineUserArgs().Contains("--manual-clash-editor"))GetWindow().Title="Threadbound — Controle manual do Clash";SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);MouseFilter=MouseFilterEnum.Stop;Build();if(OS.GetCmdlineUserArgs().Contains("--manager-resize-audit"))Callable.From(()=>{_=AuditManagerResize();}).CallDeferred();if(OS.GetCmdlineUserArgs().Contains("--manual-clash-audit"))Callable.From(()=>{_=AuditManualClash();}).CallDeferred();if(OS.GetCmdlineUserArgs().Contains("--cinematic-hud-profile-audit"))Callable.From(()=>{_=AuditHudProfileReopen();}).CallDeferred();if(OS.GetCmdlineUserArgs().Contains("--cinematic-hud-manager-audit"))Callable.From(()=>{_=AuditHudManager();}).CallDeferred();if(OS.GetCmdlineUserArgs().Contains("--combat-manager-audit"))Callable.From(()=>{_=AuditManager();}).CallDeferred();}

    private Button Button(Control p,string text,Action action){var b=new Button{Text=text,CustomMinimumSize=new(0,34)};p.AddChild(b);b.Pressed+=()=>{try{action();}catch(Exception ex){status.Text=ex.Message;}};return b;}

    private void Label(Control p,string text,int size=16){var l=new Label{Text=text,AutowrapMode=TextServer.AutowrapMode.WordSmart};l.AddThemeFontSizeOverride("font_size",size);p.AddChild(l);}

    private void Number(VBoxContainer p,string name,Func<float> get,Action<float> set,float min,float max,float step=1)=>NumberSpin(p,name,get,set,min,max,step);
    private SpinBox NumberSpin(VBoxContainer p,string name,Func<float> get,Action<float> set,float min,float max,float step=1){var row=new HBoxContainer();p.AddChild(row);var label=new Label{Text=name,AutowrapMode=TextServer.AutowrapMode.WordSmart,CustomMinimumSize=new(120,0),SizeFlagsHorizontal=SizeFlags.ExpandFill};row.AddChild(label);var spin=new SpinBox{MinValue=min,MaxValue=max,Step=step,Value=get(),CustomMinimumSize=new(135,32)};row.AddChild(spin);spin.ValueChanged+=v=>{if(loading)return;set((float)v);Changed(debounceApply:true);};return spin;}

    private void Toggle(VBoxContainer p,string text,Func<bool> get,Action<bool> set)=>ToggleBox(p,text,get,set);
    private CheckBox ToggleBox(VBoxContainer p,string text,Func<bool> get,Action<bool> set){var c=new CheckBox{Text=text,ButtonPressed=get()};p.AddChild(c);c.Toggled+=v=>{if(loading)return;set(v);Changed(debounceApply:true);};return c;}

    private VBoxContainer Tab(TabContainer tabs,string name){var scroll=new ScrollContainer{Name=name,HorizontalScrollMode=ScrollContainer.ScrollMode.Auto};tabs.AddChild(scroll);var box=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};box.AddThemeConstantOverride("separation",7);scroll.AddChild(box);return box;}

    private void Build(){
        if(LockedRoster is{} roster){
            var ally=Profile.Ally;var enemy=Profile.Enemy;
            ally.Character=roster.Player;enemy.Character=roster.Enemy;
            Profile.Actors=[ally,enemy];
        }

        if(layout is not null){RemoveChild(layout);layout.QueueFree();}var panel=new PanelContainer();panel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);panel.AddThemeStyleboxOverride("panel",IAPunkWorkshopTheme.Frame(IAPunkTile.Tool,19,16));AddChild(panel);layout=panel;

        var box=new VBoxContainer();panel.AddChild(box);var head=IAPunkWorkshopTheme.Toolbar(box,"ManagerToolbar");var heading=IAPunkWorkshopTheme.Heading(new Label{Text="GERENCIADOR DE COMBATE",SizeFlagsHorizontal=SizeFlags.ExpandFill});heading.AddThemeFontSizeOverride("font_size",28);head.AddChild(heading);Button(head,"Fechar",()=>{FlushPendingMosaicApply();Closed?.Invoke();QueueFree();});

        var presets=new HFlowContainer();box.AddChild(presets);
        presets.AddChild(IAPunkArt.ArenaPicker(Profile.Background, path => { Profile.Background = path; Changed(); }));var picker=new OptionButton{CustomMinimumSize=new(270,34)};presets.AddChild(picker);var files=new List<string?>{null};picker.AddItem("Configuração atual");foreach(string name in new[]{"Clash normal","Clash cinematográfico","Ataque rápido","Ataque pesado","Ataque especial"}){picker.AddItem(name);files.Add(null);}string presetRoot=Path.Combine(CombatCinemaStore.Root(StorageRoot),"Presets");if(Directory.Exists(presetRoot))foreach(var f in Directory.EnumerateFiles(presetRoot,"*.json")){picker.AddItem(Path.GetFileNameWithoutExtension(f));files.Add(f);}

        picker.ItemSelected+=i=>{if(i==0)return;var positions=Profile.Actors;var chosen=files[(int)i] is{} file?CombatCinemaStore.Load(file):CombatCinemaStore.Preset(picker.GetItemText((int)i));chosen.Actors=positions;chosen.Map=Profile.Map;chosen.Encounter=Profile.Encounter;Profile=chosen;Build();};var presetName=new LineEdit{PlaceholderText="Nome do preset",CustomMinimumSize=new(220,34)};presets.AddChild(presetName);Button(presets,"Salvar preset",()=>{FlushPendingMosaicApply();string name=Regex.Replace(presetName.Text.Trim(),"[^a-zA-Z0-9_-]","-");if(string.IsNullOrWhiteSpace(name))throw new Exception("Digite o nome do preset.");CombatCinemaStore.Save(Path.Combine(presetRoot,name+".json"),Profile);status.Text="Preset salvo: "+name;});

        var row=new HSplitContainer{Name="ManagerColumns",SizeFlagsVertical=SizeFlags.ExpandFill};box.AddChild(row);
        var left=new VSplitContainer{Name="ManagerPreviewSplit",SizeFlagsHorizontal=SizeFlags.ExpandFill,SizeFlagsStretchRatio=2,CustomMinimumSize=new(340,260),SplitOffsets=[0]};row.AddChild(left);
        var manualScroll=new ScrollContainer{Name="ClashControlsScroll",CustomMinimumSize=new(0,110),SizeFlagsVertical=SizeFlags.ExpandFill};left.AddChild(manualScroll);
        var manualBox=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};manualScroll.AddChild(manualBox);BuildManualClash(manualBox);
        var previewBox=new VBoxContainer{CustomMinimumSize=new(0,140),SizeFlagsVertical=SizeFlags.ExpandFill};left.AddChild(previewBox);
        Label(previewBox,"PRÉVIA · arraste as divisórias para ajustar o espaço",13);
        map=new CombatPlacementCanvas{CustomMinimumSize=Vector2.Zero,SizeFlagsVertical=SizeFlags.ExpandFill,Profile=Profile,Preview=preview};
        var previewAspect=new AspectRatioContainer{Name="CombatPreviewAspect",Ratio=16f/9,SizeFlagsVertical=SizeFlags.ExpandFill,SizeFlagsHorizontal=SizeFlags.ExpandFill};var previewFrame=new PanelContainer{SizeFlagsVertical=SizeFlags.ExpandFill};previewFrame.AddThemeStyleboxOverride("panel",IAPunkWorkshopTheme.Frame(IAPunkTile.Clash,14,11,true));previewBox.AddChild(previewFrame);previewFrame.AddChild(previewAspect);previewAspect.AddChild(map);
        manualScroll.Resized+=()=>{manualGrid.Columns=manualScroll.Size.X<820?2:4;};var effects=new CinematicScreenEffects{Director=preview};effects.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);map.AddChild(effects);

        var tabs=managerTabs=new TabContainer{CustomMinimumSize=new(360,0),SizeFlagsHorizontal=SizeFlags.ExpandFill};row.AddChild(tabs);var position=Tab(tabs,"Mapa");var camera=Tab(tabs,"Câmera e movimento");var fx=Tab(tabs,"Efeitos visuais");BuildHudControls(Tab(tabs,"HUD"));BuildCinematicHudEditor(tabs);BuildMosaicTab(tabs);tabs.TabChanged+=i=>{if(i==MosaicTabIndex)SetMosaicPreviewActive(true);else SetMosaicPreviewActive(false);};

        Label(position,"Duelo: primeiro aliado × primeiro inimigo. Participantes extras aparecem no mapa e recuam visualmente do foco; o Core permanece 1×1.",13);Toggle(position,"Ativar cinematografia neste encontro",()=>Profile.Enabled,v=>Profile.Enabled=v);var mapId=new LineEdit{Text=Profile.Map,PlaceholderText="ID do mapa"};position.AddChild(mapId);mapId.TextChanged+=v=>Profile.Map=v;var encounterId=new LineEdit{Text=Profile.Encounter,PlaceholderText="ID do encontro"};position.AddChild(encounterId);encounterId.TextChanged+=v=>Profile.Encounter=v;

        actors=new ItemList{CustomMinimumSize=new(0,115)};position.AddChild(actors);for(int i=0;i<Profile.Actors.Count;i++)actors.AddItem(Profile.Actors[i].Team+" · "+Profile.Actors[i].Character);actors.ItemSelected+=i=>{map.Selected=(int)i;BuildActorFields();map.QueueRedraw();};

        var add=new HBoxContainer{Visible=LockedRoster is null};position.AddChild(add);Button(add,"+ Aliado",()=>AddActor("Ally"));Button(add,"+ Inimigo",()=>AddActor("Enemy"));Button(add,"Remover",()=>{var a=Profile.Actors[map.Selected];if(Profile.Actors.Count(x=>x.Team==a.Team)<=1)throw new Exception("Mantenha ao menos um participante por equipe.");Profile.Actors.RemoveAt(map.Selected);Build();});

        Toggle(position,"Grid / snap",()=>Profile.Snap,v=>Profile.Snap=v);Label(position,$"Arena ampla: X {Profile.ArenaLeft:0} a {Profile.ArenaRight:0}",13);Button(position,"Separar nas extremidades",()=>{Profile.Ally.X=Profile.ArenaLeft+600;Profile.Enemy.X=Profile.ArenaRight-600;Profile.ApproachDistance=Math.Max(Profile.ApproachDistance,Profile.ArenaRight-Profile.ArenaLeft);Build();});Number(position,"Passo do grid",()=>Profile.Grid,v=>Profile.Grid=(int)v,8,96,4);actorFields=new VBoxContainer();position.AddChild(actorFields);BuildActorFields();

        Label(camera,"O contato da skill limita a duração do dash. O enquadramento seguro pode reduzir o zoom solicitado.",13);Number(camera,"Velocidade do dash (px/s)",()=>Profile.DashSpeed,v=>Profile.DashSpeed=v,100,20000,50);Number(camera,"Aproximação máxima (px)",()=>Profile.ApproachDistance,v=>Profile.ApproachDistance=v,0,12000,10);Number(camera,"Ponto de encontro X",()=>Profile.MeetingX,v=>Profile.MeetingX=v,Profile.ArenaLeft+150,Profile.ArenaRight-150);Number(camera,"Ponto de encontro Y",()=>Profile.MeetingY,v=>Profile.MeetingY=v,300,590);Number(camera,"Distância final",()=>Profile.Separation,v=>Profile.Separation=v,100,800);Number(camera,"Aceleração",()=>Profile.Acceleration,v=>Profile.Acceleration=v,.2f,8,.1f);Number(camera,"Desaceleração",()=>Profile.Deceleration,v=>Profile.Deceleration=v,.2f,8,.1f);Number(camera,"Tempo de retorno (s)",()=>Profile.ReturnSeconds,v=>Profile.ReturnSeconds=v,.03f,5,.05f);

        BuildDynamicCameraControls(camera);Label(camera,"CÂMERA POR CLASH · usada quando a dinâmica está desligada",14);Number(camera,"Zoom normal",()=>Profile.NormalZoom,v=>Profile.NormalZoom=v,.3f,2,.05f);Number(camera,"Zoom de Clash",()=>Profile.ClashZoom,v=>Profile.ClashZoom=v,.3f,3,.05f);Number(camera,"Velocidade do zoom",()=>Profile.ZoomSpeed,v=>Profile.ZoomSpeed=v,.1f,60,.5f);Number(camera,"Transição (s)",()=>Profile.TransitionSeconds,v=>Profile.TransitionSeconds=v,.01f,3,.05f);Number(camera,"Suavização",()=>Profile.Smoothness,v=>Profile.Smoothness=v,.1f,60,.5f);Number(camera,"Offset câmera X",()=>Profile.OffsetX,v=>Profile.OffsetX=v,-500,500);Number(camera,"Offset câmera Y",()=>Profile.OffsetY,v=>Profile.OffsetY=v,-300,300);Number(camera,"Margem horizontal",()=>Profile.MarginX,v=>Profile.MarginX=v,0,300);Number(camera,"Margem vertical",()=>Profile.MarginY,v=>Profile.MarginY=v,0,150);

        BuildShadowControls(fx);Toggle(fx,"Moldura original procedural",()=>Profile.Frame,v=>Profile.Frame=v);Button(fx,"Importar moldura PNG transparente",ImportFrame);Button(fx,"Usar moldura demonstrativa",()=>{Profile.FramePng="";Profile.Frame=true;Changed();});Number(fx,"Opacidade da moldura",()=>Profile.FrameOpacity,v=>Profile.FrameOpacity=v,0,1,.05f);Number(fx,"Escala da moldura",()=>Profile.FrameScale,v=>Profile.FrameScale=v,.25f,3,.05f);Number(fx,"Posição X",()=>Profile.FrameX,v=>Profile.FrameX=v,-500,500);Number(fx,"Posição Y",()=>Profile.FrameY,v=>Profile.FrameY=v,-300,300);

        var activation=new OptionButton();foreach(string name in new[]{"Clash","Impact","Combat"})activation.AddItem(name);activation.Select(Array.IndexOf(new[]{"Clash","Impact","Combat"},Profile.Activation));fx.AddChild(activation);activation.ItemSelected+=i=>{Profile.Activation=activation.GetItemText((int)i);Changed();};Number(fx,"Atraso de ativação (s)",()=>Profile.Delay,v=>Profile.Delay=v,0,10,.05f);Number(fx,"Duração (0 = até fim da ação)",()=>Profile.EffectSeconds,v=>Profile.EffectSeconds=v,0,120,.1f);Number(fx,"Entrada (s)",()=>Profile.FadeIn,v=>Profile.FadeIn=v,0,3,.05f);Number(fx,"Saída (s)",()=>Profile.FadeOut,v=>Profile.FadeOut=v,.01f,3,.05f);Number(fx,"Vinheta",()=>Profile.Vignette,v=>Profile.Vignette=v,0,1,.05f);Number(fx,"Flash de impacto",()=>Profile.Flash,v=>Profile.Flash=v,0,1,.05f);Number(fx,"Linhas de velocidade",()=>Profile.SpeedLines,v=>Profile.SpeedLines=v,0,1,.05f);Toggle(fx,"Transição escura",()=>Profile.Transition,v=>Profile.Transition=v);Number(fx,"Tremor (0 = desligado)",()=>Profile.Shake,v=>Profile.Shake=v,0,30,.5f);Number(fx,"Duração do tremor",()=>Profile.ShakeSeconds,v=>Profile.ShakeSeconds=v,.01f,2,.01f);Number(fx,"Hitstop visual (s)",()=>Profile.HitstopSeconds,v=>Profile.HitstopSeconds=v,0,.3f,.01f);

        var actions=new HFlowContainer{Name="ManagerFooterActions"};box.AddChild(actions);IAPunkWorkshopTheme.Emphasize(Button(actions,"TESTAR CLASH",()=>OpenSharedCombatPreview()));Button(actions,"TESTAR ARREMESSOS",()=>{ResetManualPreview();map.PlayAttacks=true;map.LoopActions=false;Profile.Validate();CombatActorVisuals.ValidateEncounter(Profile);preview.Configure(Profile);demoTime=0;demoTracking=true;demoHit=-1;map.ResetTracking();map.Playing=true;});Button(actions,"DUEL REAL",()=>{FlushPendingMosaicApply();Profile.Validate();CombatActorVisuals.ValidateEncounter(Profile);var check=Threadbound.Core.Duel.DuelCatalog.Load(Path.Combine(GameRoot,"Resources/Data/Duel/duel.json"));EditorDuelCatalog.Register(check,GameRoot,Profile.Ally.Character);EditorDuelCatalog.RegisterEnemy(check,GameRoot,Profile.Enemy.Character);PlayRequested?.Invoke(Profile.Copy());});Button(actions,"SALVAR CONFIGURAÇÃO",()=>{FlushPendingMosaicApply();CombatActorVisuals.ValidateEncounter(Profile);CombatCinemaStore.Save(CombatCinemaStore.EncounterPath(StorageRoot,Profile.Map,Profile.Encounter),Profile);Applied?.Invoke(Profile.Copy());status.Text="Posições e cinematografia salvas por mapa/encontro.";});Button(actions,"CARREGAR CONFIGURAÇÃO",()=>{Profile=CombatCinemaStore.Load(CombatCinemaStore.EncounterPath(StorageRoot,Profile.Map,Profile.Encounter));Build();Applied?.Invoke(Profile.Copy());});Button(actions,"RESTAURAR PADRÃO",()=>{Profile=CombatCinemaStore.Preset("Clash cinematográfico");Build();});status=new Label{Text="Configuração em tempo real · Testar Clash = prévia visual; Duel Real = combate com o Core.",AutowrapMode=TextServer.AutowrapMode.WordSmart};box.AddChild(status);map.ActorSelected+=_=>BuildActorFields();map.Changed+=()=>{SyncActorFields();Changed(debounceApply:true);};Changed();

    }

    private List<(string Id,string Name)> CharacterRosterList(){
        if(cachedCharacterRoster is not null)return cachedCharacterRoster;
        var list=new List<(string Id,string Name)>();
        foreach(var file in Directory.EnumerateFiles(Path.Combine(GameRoot,"CharacterLibrary"),"*.json").Order()){
            try{var d=JsonNode.Parse(File.ReadAllText(file))!;list.Add((d["id"]!.GetValue<string>(),d["name"]!.GetValue<string>()));}catch(Exception ex){GD.PushWarning($"Ficha ignorada no CombatManager ({Path.GetFileName(file)}): {ex.Message}");}
        }
        return cachedCharacterRoster=list;
    }

    private void SyncActorFields(){
        if(map.Selected<0||map.Selected>=Profile.Actors.Count)return;
        var a=Profile.Actors[map.Selected];
        bool was=loading;loading=true;
        try{
            if(actorXSpin is not null&&IsInstanceValid(actorXSpin)&&Math.Abs(actorXSpin.Value-a.X)>.001)actorXSpin.Value=a.X;
            if(actorYSpin is not null&&IsInstanceValid(actorYSpin)&&Math.Abs(actorYSpin.Value-a.Y)>.001)actorYSpin.Value=a.Y;
            if(actorScaleSpin is not null&&IsInstanceValid(actorScaleSpin)&&Math.Abs(actorScaleSpin.Value-a.Scale)>.0001)actorScaleSpin.Value=a.Scale;
            if(actorFaceCheck is not null&&IsInstanceValid(actorFaceCheck))actorFaceCheck.SetPressedNoSignal(a.FaceRight);
        }finally{loading=was;}
    }

    private void BuildActorFields(){actorXSpin=actorYSpin=actorScaleSpin=null;actorFaceCheck=null;foreach(var n in actorFields.GetChildren()){actorFields.RemoveChild(n);n.QueueFree();}map.Selected=Math.Clamp(map.Selected,0,Profile.Actors.Count-1);actors.Select(map.Selected);var a=Profile.Actors[map.Selected];var picker=new OptionButton{Disabled=LockedRoster is not null,FitToLongestItem=false,ClipText=true};var roster=CharacterRosterList();foreach(var entry in roster){picker.AddItem(entry.Name+" · "+entry.Id);if(entry.Id==a.Character)picker.Select(picker.ItemCount-1);}actorFields.AddChild(picker);picker.ItemSelected+=i=>{a.Character=roster[(int)i].Id;actors.SetItemText(map.Selected,a.Team+" · "+a.Character);Changed();};actorXSpin=NumberSpin(actorFields,"Posição X",()=>a.X,v=>a.X=v,Profile.ArenaLeft+50,Profile.ArenaRight-50);actorYSpin=NumberSpin(actorFields,"Posição Y",()=>a.Y,v=>a.Y=v,300,590);actorScaleSpin=NumberSpin(actorFields,"Escala visual",()=>a.Scale,v=>a.Scale=v,.25f,3,.05f);actorFaceCheck=ToggleBox(actorFields,"Direção inicial: direita",()=>a.FaceRight,v=>a.FaceRight=v);}

    private void AddActor(string team){string ally=GameApp.ResolveAvailableCombatCharacter("paladino_duelo");string fallback=team=="Ally"?ally:GameApp.ResolveAvailableCombatCharacter("cavaleiro_negro_duelo",ally);Profile.Actors.Add(new(){Team=team,Character=fallback,X=team=="Ally"?180:1260,Y=556,FaceRight=team=="Ally"});Build();}

    private void Changed(bool debounceApply=false){InvalidateSharedPreview();ResetManualPreview();SyncSpatialFields();RefreshHudPreview();map.Profile=Profile;try{Profile.Validate();preview.Configure(Profile);if(debounceApply){mosaicApplyDirty=true;mosaicApplyDebounce=0.18f;}else{mosaicApplyDirty=false;mosaicApplyDebounce=0f;Applied?.Invoke(Profile.Copy());}status.Text="Alterações aplicadas à apresentação. O Core não é chamado na prévia.";}catch(Exception e){if(status is not null)status.Text=e.Message;}demoTime=-1;if(managerTabs?.CurrentTab!=MosaicTabIndex){map.Playing=false;map.ProbePlayer=map.ProbeEnemy=Vector2.Zero;map.ResetTracking();map.QueueRedraw();}else{UpdateMosaicPreviewVisuals();}}

    private void ImportFrame(){NativeFilePicker.Open(this,FileDialog.FileModeEnum.OpenFile,"Selecionar moldura transparente",["*.png ; Moldura PNG"],files=>{try{AcceptFrameFile(files[0]);}catch(Exception ex){status.Text=ex.Message;}},size:new Vector2I(1000,650));}

    private void AcceptFrameFile(string file){using var im=Image.LoadFromFile(file);if(im.DetectAlpha()==Image.AlphaMode.None)throw new Exception("A moldura precisa ter canal alpha.");string dir=Path.Combine(StorageRoot,"Art","Cinematics");Directory.CreateDirectory(dir);string name="frame-"+Guid.NewGuid().ToString("N")+".png";File.Copy(file,Path.Combine(dir,name),false);Profile.FramePng=auditStoreRoot is null?"res://Art/Cinematics/"+name:Path.Combine(dir,name);Profile.Frame=true;Changed();}
    public override void _Process(double delta){TickHudEditor((float)delta);TickMosaicPreview((float)delta);if(demoTime<0)return;if(demoTracking){TickTrackingPreview((float)delta);return;}demoTime+=(float)delta;bool busy=demoTime<2;preview.Tick((float)delta,busy,demoTime<1.5f);int hit=(int)((demoTime-.15f)/.3f);if(demoTime>.15f&&demoTime<1.5f&&hit!=demoHit){demoHit=hit;preview.Impact();}map.PreviewSeconds=demoTime;map.QueueRedraw();if(demoTime>2+Profile.ReturnSeconds+.4f){demoTime=-1;map.Playing=false;map.ProbePlayer=map.ProbeEnemy=Vector2.Zero;map.ResetTracking();map.QueueRedraw();}}

}

