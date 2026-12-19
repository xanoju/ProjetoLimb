using Godot;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

// Both authoring tools embed the same duel renderer, event bridge and AnimationPlayer.
public partial class SharedCombatPreview : VBoxContainer {
    public CombatCinemaProfile Profile=new(){Enabled=true};
    public JsonObject? PlayerDocument,EnemyDocument;
    public int PlayerSkill,EnemySkill;
    public bool AllowOpponentSelection=true;
    public DuelView Duel {get;private set;}=null!;
    public event Action? Closed;
    private OptionButton playerSkills=null!,enemySkills=null!,pace=null!;
    private LineEdit faces=null!;
    private HSlider position=null!;
    private Label state=null!,bindings=null!;
    private bool seeking,started,wasPlaying;
    private int pendingViewportFrames=2;
    private SubViewport viewport=null!;
    private readonly List<(double Time,string Text)> cues=[];
    private int cueCount;
    private ItemList cueList=null!;
    public override void _Ready(){
        SizeFlagsVertical=SizeFlagsHorizontal=SizeFlags.ExpandFill;
        var root=ProjectSettings.GlobalizePath("res://CharacterLibrary");
        PlayerDocument??=CharacterLibrary.Read(root,Profile.Ally.Character);
        EnemyDocument??=CharacterLibrary.Read(root,Profile.Enemy.Character);
        var select=new HFlowContainer();AddChild(select);
        select.AddChild(new Label{Text="Skills"});
        playerSkills=new OptionButton{Name="SharedPreviewPlayerSkill",CustomMinimumSize=new(220,32)};
        enemySkills=new OptionButton{Name="SharedPreviewEnemySkill",CustomMinimumSize=new(220,32)};
        foreach(var sk in PlayerDocument["skills"]!.AsArray())playerSkills.AddItem(sk!["name"]!.GetValue<string>());
        foreach(var sk in EnemyDocument["skills"]!.AsArray())enemySkills.AddItem(sk!["name"]!.GetValue<string>());
        playerSkills.Select(Math.Clamp(PlayerSkill,0,playerSkills.ItemCount-1));
        enemySkills.Select(Math.Clamp(EnemySkill,0,enemySkills.ItemCount-1));
        select.AddChild(playerSkills);select.AddChild(enemySkills);
        faces=new LineEdit{Name="SharedPreviewFaces",PlaceholderText="Faces H/T opcionais · exemplo HHHTT",CustomMinimumSize=new(300,32),TooltipText="Simulação isolada. Faces intercaladas por ator conforme a ordem real do Core. Vazio usa a seed fixa 771."};
        select.AddChild(faces);
        var enemyPicker=new OptionButton{Name="SharedPreviewEnemy",Disabled=!AllowOpponentSelection,CustomMinimumSize=new(230,32),FitToLongestItem=false,ClipText=true};
        foreach(var file in Directory.EnumerateFiles(root,"*.json").Order()){
            var character=CharacterLibrary.Read(root,Path.GetFileNameWithoutExtension(file));
            enemyPicker.AddItem(character["name"]!.GetValue<string>());
            int item=enemyPicker.ItemCount-1;enemyPicker.SetItemMetadata(item,character["id"]!.GetValue<string>());
            if(character["id"]!.GetValue<string>()==Profile.Enemy.Character)enemyPicker.Select(item);
        }
        select.AddChild(enemyPicker);enemyPicker.ItemSelected+=i=>{
            string id=enemyPicker.GetItemMetadata((int)i).AsString();
            EnemyDocument=CharacterLibrary.Read(root,id);Profile.Enemy.Character=id;
            enemySkills.Clear();foreach(var sk in EnemyDocument["skills"]!.AsArray())enemySkills.AddItem(sk!["name"]!.GetValue<string>());
            enemySkills.Select(0);CreateDuel();started=false;cueCount=0;cues.Clear();cueList.Clear();UpdateCaption();
        };
        var controls=new HFlowContainer();AddChild(controls);
        void Button(string text,Action action){var b=new Button{Text=text};controls.AddChild(b);b.Pressed+=()=>{try{action();}catch(Exception e){state.Text=e.Message;}};}
        Button("Reproduzir",Play);
        Button("Pausar",()=>{Duel.SetToolPaused(true);RequestViewportRefresh();UpdateCaption();});
        Button("Próxima troca / golpe",NextAction);
        Button("◀ Quadro",()=>Seek(Math.Max(0,Duel.PreviewTime-1.0/60)));
        Button("Quadro ▶",()=>{EnsureStarted();Duel.StepToolFrame();RequestViewportRefresh();UpdateCaption();});
        Button("Reiniciar",()=>{Restart();Duel.SetToolPaused(true);});
        pace=new OptionButton();
        foreach(string speed in new[]{"1 · muito lenta","2 · lenta","3 · Normal (0,5×)","4 · rápida","5 · muito rápida"})pace.AddItem(speed);
        pace.Select(2);controls.AddChild(pace);pace.ItemSelected+=i=>Duel.SetToolSpeed((int)i+1);
        Button("Voltar ao editor",()=>{Duel.SetToolPaused(true);Closed?.Invoke();});
        position=new HSlider{MinValue=0,MaxValue=10,Step=1.0/60,CustomMinimumSize=new(0,24)};AddChild(position);
        position.ValueChanged+=t=>{if(!seeking)Seek(t);};
        state=new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart};AddChild(state);
        var stage=new HSplitContainer{SizeFlagsVertical=SizeFlags.ExpandFill};AddChild(stage);
        var screen=new SubViewportContainer{Stretch=true,SizeFlagsHorizontal=SizeFlags.ExpandFill,SizeFlagsVertical=SizeFlags.ExpandFill,CustomMinimumSize=new(440,240),SizeFlagsStretchRatio=4};
        screen.Resized+=()=>RequestViewportRefresh();
        stage.AddChild(screen);
        viewport=new SubViewport{Size=new(1280,720),RenderTargetUpdateMode=SubViewport.UpdateMode.Once,GuiDisableInput=true};
        screen.AddChild(viewport);
        CreateDuel();
        cueList=new ItemList{CustomMinimumSize=new(240,0),TooltipText="Marcadores emitidos pelo próprio duelo. Clique para voltar ao instante."};
        stage.AddChild(cueList);
        cueList.ItemSelected+=i=>Seek(cues[(int)i].Time);
        bindings=new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart};AddChild(bindings);
        playerSkills.ItemSelected+=_=>{started=false;Restart();Duel.SetToolPaused(true);};
        enemySkills.ItemSelected+=_=>{started=false;Restart();Duel.SetToolPaused(true);};
        faces.TextSubmitted+=_=>{Restart();Duel.SetToolPaused(true);};
        UpdateCaption();
    }
    private void RequestViewportRefresh(int frames=2){
        pendingViewportFrames=Math.Max(pendingViewportFrames,frames);
        if(viewport is not null)viewport.RenderTargetUpdateMode=SubViewport.UpdateMode.Always;
    }
    private void CreateDuel(){
        if(Duel is not null){viewport.RemoveChild(Duel);Duel.QueueFree();}
        Duel=new DuelView{IsToolPreview=true,PlayerCharacterId=PlayerDocument!["id"]!.GetValue<string>(),EnemyCharacterId=EnemyDocument!["id"]!.GetValue<string>(),PlayerDocumentOverride=PlayerDocument,EnemyDocumentOverride=EnemyDocument,CinematicOverride=Profile.Copy()};
        viewport.AddChild(Duel);
        RequestViewportRefresh();
    }
    public void Play(){if(started&&!Duel.Busy)Restart();EnsureStarted();Duel.PreviewPauseAfterAction=false;Duel.SetToolPaused(false);RequestViewportRefresh();}
    public void NextAction(){EnsureStarted();Duel.PreviewPauseAfterAction=true;Duel.SetToolPaused(false);RequestViewportRefresh();}
    public void DashOnly(){EnsureStarted();Duel.PreviewPauseAfterAction=true;Duel.PreviewStopAfterDash=true;Duel.SetToolPaused(false);RequestViewportRefresh();}
    public void Restart(){
        string script=new(faces.Text.ToUpperInvariant().Where(c=>c is 'H' or 'T').ToArray());
        Duel.StartToolPreview(playerSkills.Selected,enemySkills.Selected,script);
        Duel.SetToolSpeed(pace.Selected+1);started=true;cueCount=0;cues.Clear();cueList.Clear();RequestViewportRefresh();UpdateCaption();
    }
    private void EnsureStarted(){if(!started)Restart();}
    public void Seek(double time){EnsureStarted();Duel.SeekToolPreview(time);RequestViewportRefresh();UpdateCaption();}
    public override void _Process(double delta){
        if(!IsVisibleInTree())return;
        bool active=started&&!Duel.AnimationPaused&&Duel.Busy;
        if(active){
            Duel.AdvanceToolPreview(delta);
            UpdateCaption();
            if(viewport.RenderTargetUpdateMode!=SubViewport.UpdateMode.Always)
                viewport.RenderTargetUpdateMode=SubViewport.UpdateMode.Always;
        }else{
            if(wasPlaying)UpdateCaption();
            if(pendingViewportFrames>0){
                pendingViewportFrames--;
                viewport.RenderTargetUpdateMode=SubViewport.UpdateMode.Always;
                if(pendingViewportFrames==0)viewport.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
            }else if(viewport.RenderTargetUpdateMode==SubViewport.UpdateMode.Always){
                viewport.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
            }
        }
        wasPlaying=active;
    }
    private void UpdateCaption(){
        if(Duel is null)return;
        seeking=true;position.MaxValue=Math.Max(position.MaxValue,Duel.PreviewTime+1);position.Value=Duel.PreviewTime;seeking=false;
        state.Text=$"PRÉVIA DO DUELO · sessão isolada · {Duel.PreviewTime:0.000} s · {Duel.CinematicState.Phase} · {Duel.ActiveSection} · "+(Duel.AnimationPaused?"PAUSADO":"")+" · dano/face/resultado calculados pelo Core";
        bindings.Text=string.Join("    ",Duel.RenderedSprites.Select(p=>$"{p.Key}: {p.Value.Key} · frame {p.Value.Frame+1} · {p.Value.Path}"));
        if(Duel.PreviewCues.Count<cueCount){cueCount=0;cueList.Clear();cues.Clear();}
        while(cueCount<Duel.PreviewCues.Count){
            var c=Duel.PreviewCues[cueCount++];string text=$"{c.Time:0.000} · {c.Marker} · {c.Actor} · moeda {c.Coin}";
            cues.Add((c.Time,text));cueList.AddItem(text);
        }
    }
}
