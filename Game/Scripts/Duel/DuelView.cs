using Godot;
using Threadbound.Core.Duel;
using System.Text.Json;

public partial class DuelView : Control {
    public event Action? ExitRequested;
    public bool IsDirectorTest {get;init;}
    public event Action<bool>? EditorRequested;
    public event Action<string?>? CharacterRequested;
    public string? PlayerCharacterId;
    public string? EnemyCharacterId;
    private System.Text.Json.Nodes.JsonObject? editorCharacter;
    private System.Text.Json.Nodes.JsonObject? enemyCharacter;
    private Dictionary<string,System.Text.Json.Nodes.JsonObject>? editorVisuals;
    private int cardPage;
    public DuelSession Session { get; private set; } = null!;
    public bool Busy { get; private set; }
    public int Selected { get; private set; } = -1;
    public bool ReducedMotion { get; private set; }
    public int SpeedLevel { get; private set; } = 3;
    public bool Muted { get; private set; }
    public string CurrentKind => activeStep is not null && lastMarker is "impact" or "transition" && activeStep.Markers.TryGetValue("impact", out var impactEvents) && impactEvents.Length > 0
        ? impactEvents[0].Kind : current?.Kind ?? "Planning";
    public int PresentedEvents { get; private set; }
    public bool ReviewVisible => journalPanel?.Visible == true;
    private DuelCatalog catalog = null!;
    private DuelSnapshot displayed = null!;
    private DuelSkill shownIntent = null!;
    private DuelEvent? current;
    
    private readonly List<DuelEvent> presented = [];
    private DuelCoinView[] leftCoins = [], rightCoins = [];
    private readonly Dictionary<string, double> breakTimes = [];
    private Control controls = null!;
    private readonly List<Button> cardButtons = [];
    private Button confirm = null!, speed = null!, motion = null!, mute = null!, retry = null!, journalButton = null!;
    private PanelContainer journalPanel = null!;
    private RichTextLabel journalText = null!;
    private AudioStreamPlayer frameAudioPlayer = null!;
    private readonly List<AudioStreamPlayer> frameAudioPool = [];
    private int frameAudioCursor;
    private double age, clock;
    private float viewportScale = 1;
    private Vector2 viewportOffset;
    private string headline = "LEIA A INTENÇÃO. ESCOLHA SUA RESPOSTA.";
    private string detail = "As cartas não gastam recursos. Escolha 1, 2 ou 3 e confirme.";
    private string notice = "";
    private const string PassWarning = "Sem cartas selecionadas. Confirme de novo para passar ou escolha uma carta.";
    private DuelForecast? forecast;
    private Texture2D backdrop = null!, sentinel = null!;
    private Texture2D knightReady = null!, knightOverhead = null!, knightLunge = null!, knightSlash = null!, knightGuard = null!;
    private int playerPower, enemyPower;
    private string stage = "Planning";
    private string attackingActor = "player";
    private DuelDamage? shownDamage;
    private Button intentInfo = null!;
    private int attackSide;
    private double impactTime = -100, attackTime = -100;
    private string lastAudio = "metal", lastAnimation = "slash", lastVfx = "gold";
    private bool focus;
    private float focusAmount;
    private uint seed;
    private bool suppressToolSeekRedraw;
    private Vector2I previousDuelScaleSize;
    private string previousDuelTitle="";
    private Window.ContentScaleAspectEnum previousDuelScaleAspect;

    public override void _Ready() {
        previousDuelTitle=GetWindow().Title;
        previousDuelScaleSize=GetWindow().ContentScaleSize;previousDuelScaleAspect=GetWindow().ContentScaleAspect;
        SyncDuelViewport();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        catalog = CampaignCheckpoint?.Catalog??DuelCatalog.Load(ProjectSettings.GlobalizePath("res://Resources/Data/Duel/duel.json"));
        if(IsToolPreview||!OS.GetCmdlineUserArgs().Contains("--legacy-duel")){catalog.Policy="threadbound-v2";if(!IsToolPreview)GetWindow().Title="Threadbound — Combat Engine V2";}
        PlayerCharacterId??=OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--duel-character="))?["--duel-character=".Length..];
        EnemyCharacterId??=OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--duel-enemy="))?["--duel-enemy=".Length..];
        var profile=ReadCinematicProfile();
        if(profile.Enabled){PlayerCharacterId??=profile.Ally.Character;EnemyCharacterId??=profile.Enemy.Character;}
        if(catalog.Policy=="threadbound-v2"){
            if(PlayerDocumentOverride is null)PlayerCharacterId=GameApp.ResolveAvailableCombatCharacter(PlayerCharacterId);
            if(EnemyDocumentOverride is null)EnemyCharacterId=GameApp.ResolveAvailableCombatCharacter(EnemyCharacterId,PlayerCharacterId);
        }
        CinematicOverride=profile;
        if(CampaignCheckpoint is not null){
            editorCharacter=PlayerDocumentOverride!.DeepClone().AsObject();enemyCharacter=EnemyDocumentOverride!.DeepClone().AsObject();
        }else{
            editorCharacter=EditorDuelCatalog.Register(catalog,ProjectSettings.GlobalizePath("res://"),PlayerCharacterId,PlayerDocumentOverride);
            if(EnemyCharacterId is{Length:>0}&&(EnemyCharacterId!="cavaleiro_negro_duelo"||catalog.Policy=="threadbound-v2"))enemyCharacter=EditorDuelCatalog.RegisterEnemy(catalog,ProjectSettings.GlobalizePath("res://"),EnemyCharacterId,EnemyDocumentOverride);
        }
        if(catalog.Policy=="threadbound-v2")CombatV2Catalog.Enable(catalog);
        LoadVideoClips();
        backdrop = (IAPunkArt.IsParallaxManifestPath(profile.Background)
            ? IAPunkArt.Texture(IsCampaignEncounter ? IAPunkArt.Cargo : IAPunkArt.Workshop)
            : IAPunkArt.Arena(profile.Background, IsCampaignEncounter)) ?? GD.Load<Texture2D>(profile.Background);
        InitializeLitStageEarly();
        controls = new Control { MouseFilter = MouseFilterEnum.Ignore, Size = new Vector2(1440, 900) }; AttachControlsToLayer();
        BuildControls(); BuildLitAtmosphereUi(); BuildJournal();InitializeCinematic();SyncArenaBackdrop();
        if(IsCampaignEncounter)foreach(string name in new[]{"DuelEditor","DuelVideoStudio","CombatManager"})ExistingButton(name).Disabled=true;
        specialButton=AddButton("DuelSpecial", "ESPECIAL · 0/7 CARAS", new(480,827,430,49),()=>Select(3));
        specialButton.TooltipText="Cada cara em Clash, ataque ou guarda soma uma carga. Ao juntar 7, selecione o especial com 4 e confirme. Consome 7; o excedente permanece.";
        frameAudioPlayer = new AudioStreamPlayer { VolumeDb = -6, MaxPolyphony = 8 }; AddChild(frameAudioPlayer);
        frameAudioPool.Add(frameAudioPlayer);
        for (int i = 0; i < 3; i++) { var p = new AudioStreamPlayer { VolumeDb = -6, MaxPolyphony = 4 }; AddChild(p); frameAudioPool.Add(p); }
        try { InitializeDirector(); BuildAnimationControls(); BuildResponsiveHud();BuildCinemaHud(); }
        catch (Exception ex) { ShowAnimationConfigurationError(ex); return; }
        foreach(var rig in motionRigs.Values)rig.Player.CallbackModeProcess=AnimationMixer.AnimationCallbackModeProcess.Manual;
        if(IsToolPreview){SetProcess(false);SetProcessInput(false);Muted=true;}
        StartNew(CampaignCheckpoint?.Seed??CampaignSeed??(OS.GetCmdlineUserArgs().Contains("--duel-smoke") ? 2048u : unchecked((uint)Time.GetTicksUsec())));
        if(PracticeSelection is{} practice)ConfigurePractice(practice.PlayerSkill,practice.EnemySkill,practice.Faces,false);
        if(OS.GetCmdlineUserArgs().Contains("--editor-runtime-audit"))Callable.From(()=>{_=AuditEditorDuel();}).CallDeferred();
        if(OS.GetCmdlineUserArgs().Contains("--cinematic-duel-audit"))Callable.From(()=>{_=AuditCinematicDuel();}).CallDeferred();
        if(OS.GetCmdlineUserArgs().Contains("--dynamic-camera-audit"))Callable.From(()=>{_=AuditDynamicCamera();}).CallDeferred();
        if(OS.GetCmdlineUserArgs().Contains("--manual-dash-duel-audit"))Callable.From(()=>{_=AuditManualDashDuel();}).CallDeferred();
        if(!IsToolPreview&&OS.GetCmdlineUserArgs().Contains("--cinematic-hud-audit"))Callable.From(()=>{_=AuditCinemaHud();}).CallDeferred();
        if(!IsToolPreview&&OS.GetCmdlineUserArgs().Any(a=>a.StartsWith("--battle-hud-card-audit=")))Callable.From(()=>{_=AuditBattleHudCards();}).CallDeferred();
        if(OS.GetCmdlineUserArgs().Contains("--combat-v2-audit"))Callable.From(()=>{_=AuditCombatV2();}).CallDeferred();
        if(OS.GetCmdlineUserArgs().Contains("--hud-ui-audit"))Callable.From(()=>{_=AuditResponsiveHud();}).CallDeferred();
        if(OS.GetCmdlineUserArgs().Contains("--hud-performance-audit"))Callable.From(()=>{_=AuditHudPerformance();}).CallDeferred();
    }
    private Button AddButton(string name, string text, Rect2 rect, Action action) {
        Button button = new CinemaActionSlot { Name = name, Text = text, Position = rect.Position, Size = rect.Size, MouseDefaultCursorShape = CursorShape.PointingHand, FocusMode = FocusModeEnum.All };
        button.AddThemeFontSizeOverride("font_size", 15);
        button.AddThemeColorOverride("font_color", new Color("e9d9b8"));
        button.AddThemeStyleboxOverride("normal", GameApp.Box("#141b25", "#495064"));
        button.AddThemeStyleboxOverride("hover", GameApp.Box("#263443", "#e2bd76"));
        button.AddThemeStyleboxOverride("pressed", GameApp.Box("#354253", "#f4dba1"));
        button.Pressed += () => { if (name != "DuelSpeed") speedPanel?.Hide(); action(); }; controls.AddChild(button); return button;
    }
    private void BuildControls() {
        var picker=new OptionButton{Name="DuelCharacterPicker",Position=new(40,600),Size=new(320,32)};controls.AddChild(picker);picker.AddItem("Personagens · padrão");var ids=new List<string?>{null};
        foreach(var file in Directory.EnumerateFiles(ProjectSettings.GlobalizePath("res://CharacterLibrary"),"*.json")){try{var doc=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!;string id=doc["id"]!.GetValue<string>();picker.AddItem(doc["name"]!.GetValue<string>()+" · "+id);ids.Add(id);if(id==PlayerCharacterId)picker.Select(ids.Count-1);}catch(Exception ex){GD.PushWarning($"Ficha ignorada no seletor ({Path.GetFileName(file)}): {ex.Message}");}}
        picker.Disabled=IsCampaignEncounter||IsDirectorTest;picker.TooltipText=IsCampaignEncounter?"Troque fichas no mapa, entre encontros.":"";picker.ItemSelected+=i=>{if(Busy)return;try{var check=DuelCatalog.Load(ProjectSettings.GlobalizePath("res://Resources/Data/Duel/duel.json"));check.Policy=catalog.Policy;EditorDuelCatalog.Register(check,ProjectSettings.GlobalizePath("res://"),ids[(int)i]);CharacterRequested?.Invoke(ids[(int)i]);}catch(Exception e){notice=e.Message;}};
        AddButton("DuelCardPage","Próximas skills",new(370,600,170,32),()=>{if(!Busy){cardPage=(cardPage+1)%Math.Max(1,(catalog.Player.Skills.Count+2)/3);Selected=-1;forecast=null;UpdateControls();}});
        AddButton("DuelEditor","Editor",new(300,20,100,38),()=>{if(!Busy)EditorRequested?.Invoke(false);else notice="Conclua a rodada para abrir o editor.";});
        AddButton("DuelVideoStudio","Vídeo / sprites",new(407,20,130,38),()=>{if(!Busy)EditorRequested?.Invoke(true);else notice="Conclua a rodada para extrair sprites.";});
        intentInfo = AddButton("DuelIntentInfo", "", new(910, 181, 490, 61), () => { if (!Busy) { headline = shownIntent.Name; detail = shownIntent.Description; } });
        foreach (string state in new[] { "normal", "hover", "pressed" }) intentInfo.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
        AddButton("DuelExit", IsDirectorTest?"Voltar ao Director":"ESC · Menu", new(1250, 20, 150, 38), () => { if (IsDirectorTest||!Busy) ExitRequested?.Invoke(); else notice = "Aguarde a resolução da rodada para voltar ao menu."; });
        speed = AddButton("DuelSpeed", "Vel. 3 · 0,5× · Normal", new(830, 20, 125, 38), () => { speedPanel.Visible = !speedPanel.Visible; });
        speed.TooltipText = "Escolher velocidade da luta de 1 a 5. A tecla R avança um nível.";
        motion = AddButton("DuelMotion", "M · Movimento", new(965, 20, 165, 38), () => { ReducedMotion = !ReducedMotion; motion.Text = ReducedMotion ? "M · Reduzido" : "M · Movimento"; });
        mute = AddButton("DuelSound", "Som on", new(1140, 20, 100, 38), () => { Muted = !Muted; mute.Text = Muted ? "Som off" : "Som on"; });
        for (int i = 0; i < (catalog.Policy=="threadbound-v2"?6:3); i++) {
            int index = i;
            var button = AddButton("DuelCard" + (i + 1), "", new(40 + i * 460, 647, 440, 158), () => Select(index));
            foreach (string state in new[] { "normal", "hover", "pressed", "disabled" }) button.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
            button.TooltipText = i<catalog.Player.Skills.Count?catalog.Skill(catalog.Player.Skills[i]).Description:"";
            cardButtons.Add(button);
        }
        confirm = AddButton("DuelConfirm", "ESCOLHA UMA CARTA", new(925, 827, 475, 49), ConfirmInput);
        journalButton = AddButton("DuelJournal", "J · Diário / fórmulas", new(40, 830, 220, 43), ToggleJournal);
        AddButton("DuelExport", "Exportar auditoria", new(270, 830, 195, 43), Export);
        retry = AddButton("DuelRetry", "NOVO DUELO", new(925, 827, 475, 49), () => {if(IsDirectorTest||IsCampaignEncounter)ExitRequested?.Invoke();else StartNew(unchecked((uint)Time.GetTicksUsec()));});
    }
    private void BuildJournal() {
        journalPanel = new PanelContainer { Name = "DuelJournalPanel", Position = new Vector2(115, 110), Size = new Vector2(1210, 675), Visible = false };
        journalPanel.AddThemeStyleboxOverride("panel", GameApp.Box("#101620", "#c3a573")); controls.AddChild(journalPanel);
        var box = new VBoxContainer(); journalPanel.AddChild(box);
        var close = new Button { Text = "J / ESC · Fechar diário", CustomMinimumSize = new Vector2(0, 40) }; close.Pressed += () => journalPanel.Hide(); box.AddChild(close);
        journalText = new RichTextLabel { BbcodeEnabled = false, ScrollFollowing = false, SizeFlagsVertical = SizeFlags.ExpandFill, SelectionEnabled = true };
        journalText.AddThemeFontSizeOverride("normal_font_size", 16); box.AddChild(journalText);
    }
    public void StartNew(uint newSeed) {
        if (Busy) return;
        cinemaHud.Reset();slotRound=-1;Array.Clear(slotCards);cardVisualCache.Clear();cinemaHudView?.ReferenceSnapEffects.Clear();
        seed = newSeed; cinema.Reset();ResetTrackingCamera();Session = CreateDuelSession(seed); displayed = Session.Snapshot(); shownIntent = Session.Intent;
        current = null; Selected = -1; forecast = null; stage = "Planning"; shownDamage = null; ResetDirector(); presented.Clear(); presented.AddRange(Session.Journal);
        leftCoins = []; rightCoins = []; breakTimes.Clear(); focus = false; playerPower = enemyPower = 0;
        headline = "LEIA A INTENÇÃO. ESCOLHA SUA RESPOSTA."; detail = Session.IntentReason;
        notice = ""; PresentedEvents = 0; journalPanel.Hide(); UpdateControls();
    }
    public void Select(int index) {
        if(Session.IsV2){SelectV2(index);return;}
        if (Busy || Session.Phase != "Planning" || !Session.Player.CanAct(Session.Round) || fixedFaces is not null && index != 0) return;
        if(index==3 && (Session.Player.SpecialCharges<7 || catalog.Player.SpecialSkill is null))return;
        if(index!=3&&cardPage*3+index>=catalog.Player.Skills.Count)return;
        Selected = index; forecast = Session.Preview(SelectedSkillId(index));
        headline = catalog.Skill(SelectedSkillId(index)).Name;
        detail = forecast.Reason; notice = ""; UpdateControls();
    }
    // Input can arrive before the return animation has restored the planning HUD.
    private bool PlanningInputReady => !Busy && Session.Phase == "Planning" && !ReviewVisible
        && !FaceLabVisible && (!CinemaHudEnabled || cinemaHud.Mode == "Planning");

    private void ConfirmInput()
    {
        if (Session.IsV2)
        {
            if (!PlanningInputReady || GetViewport().GuiIsDragging()) return;
            if (ReferenceHudActive && Session.PlayerV2.Selected.Count == 0 &&
                Session.Player.CanAct(Session.Round) && V2Hand().Length > 0 && notice != PassWarning)
            {
                notice = PassWarning;
                return;
            }
        }
        Confirm();
    }

    public void Confirm() {
        if(Session.IsV2){if(Busy||Session.Phase!="Planning"||ReviewVisible)return;StartDirectedPlayback(Session.StartResolveSelected(interactiveReactions:true));notice="";return;}
        if (Busy || Session.Phase != "Planning" || ReviewVisible || FaceLabVisible || fixedFaces is not null && Session.Round > 1) return;
        if (Selected < 0 && Session.Player.CanAct(Session.Round)) return;
        int index = Math.Max(0, Selected); shownIntent = Session.Intent;
        var events = Session.Resolve(SelectedSkillId(index));
        StartDirectedPlayback(events); notice = "";
    }
    private void UpdateControls() {
        if(Session.IsV2){UpdateV2Controls();return;}
        specialButton.Visible=catalog.Player.SpecialSkill is not null;
        specialButton.Disabled=Busy || Session.Phase!="Planning" || !Session.Player.CanAct(Session.Round) || Session.Player.SpecialCharges<7 || fixedFaces is not null;
        UpdateSpecialCaption();
        intentInfo.TooltipText = shownIntent.Description + $"\nOffense {shownIntent.OffenseLevel}; Clash {shownIntent.ClashModifier:+0;-0;0}; dano estático {shownIntent.StaticDamageModifier:P0}, dinâmico {shownIntent.DynamicDamageModifier:P0}.";
        bool ended = !Busy && Session.Phase != "Planning";
        confirm.Visible = !ended; retry.Visible = ended;
        confirm.Disabled = Busy || (Selected < 0 && Session.Player.CanAct(Session.Round)) || fixedFaces is not null && Session.Round > 1;
        confirm.Text = Busy ? "RESOLVENDO O DUELO…" : !Session.Player.CanAct(Session.Round) ? "ESPAÇO · AVANÇAR SOB STAGGER" : "ESPAÇO / ENTER · CONFIRMAR";
        for (int i=0;i<cardButtons.Count;i++){cardButtons[i].Visible=cardPage*3+i<catalog.Player.Skills.Count;cardButtons[i].Disabled = Busy || ended || !Session.Player.CanAct(Session.Round) || fixedFaces is not null && i != 0;}
        if (!Busy && fixedFaces is not null && Session.Round > 1) confirm.Text = "L · REPETIR / TROCAR FIXTURE";
        journalButton.Disabled = Busy;
    }
    private static bool ShowDebugDuelTools => OS.GetCmdlineUserArgs().Any(a => a is "--duel-smoke" or "--coin-director-smoke" or "--coin-director-video" or "--simultaneous-clash-smoke" or "--simultaneous-clash-video" or "--legacy-duel");
    public override void _Input(InputEvent input) {
        // Automated captures drive the actual buttons explicitly. Unrelated keyboard input
        // from the shared desktop must not skip or restart a recorded fixture.
        if (OS.GetCmdlineUserArgs().Any(x => x is "--simultaneous-clash-smoke" or "--simultaneous-clash-video")) return;
        if (input is InputEventMouseMotion mm) UpdateReferencePointer(mm.Position);
        if (input is InputEventMouseButton mouse && mouse.Pressed && speedPanel is { Visible: true }
            && !speedPanel.GetGlobalRect().HasPoint(mouse.Position) && !speed.GetGlobalRect().HasPoint(mouse.Position)) speedPanel.Hide();
        if (input is not InputEventKey key || !key.Pressed || key.Echo) return;
        if (key.Keycode == Key.Escape && Session.IsV2 && GetViewport().GuiIsDragging())
        {
            GetViewport().GuiCancelDrag();
            OnReferenceDragEnded();
            GetViewport().SetInputAsHandled();
            return;
        }
        bool handled = true;
        switch (key.Keycode) {
            case Key.Key6: if(Session.IsV2)Select(5); break; case Key.Key5: if(Session.IsV2)Select(4); break; case Key.Key4: Select(3); break; case Key.Key1: Select(0); break; case Key.Key2: Select(1); break; case Key.Key3: Select(2); break;
            case Key.T: ToggleStrikeMode(); break;
            case Key.Space when AtDecision: ContinueFromPause(null); break;
            case Key.Space: case Key.Enter: ConfirmInput(); break;
            case Key.R: SetSpeedLevel(SpeedLevel % 5 + 1); break;
            case Key.M: motion.EmitSignal(Button.SignalName.Pressed); break;
            case Key.J: if (!Busy) ToggleJournal(); break;
            case Key.P: PauseAnimation(); break; case Key.S: SkipAnimation(); break; case Key.L: if (!Busy && ShowDebugDuelTools) ToggleFaceLab(); break;
            case Key.F6: OpenLitAtmospherePanel(!(litAtmospherePanel?.Visible ?? false)); break;
            case Key.Escape: if (litAtmospherePanel is { Visible: true }) OpenLitAtmospherePanel(false); else if(toolsDrawer is{Visible:true})toolsDrawer.Hide();else if (speedPanel.Visible) speedPanel.Hide(); else if (FaceLabVisible) faceLab.Hide(); else if (ReviewVisible) journalPanel.Hide(); else if (notice == PassWarning) notice = ""; else if (IsDirectorTest||!Busy) ExitRequested?.Invoke(); break;
            default: handled = false; break;
        }
        if (handled) GetViewport().SetInputAsHandled();
    }
    public override void _Process(double delta) {
        SyncDuelViewport();
        if (!paused&&!CinematicHolding) { double presentationDelta = delta * (Busy ? PlaybackSpeed : 1); clock += presentationDelta; age += presentationDelta; }
        if (!paused) TickYellowCollisionVfx(delta * (Busy ? PlaybackSpeed : 1));
        TickCombatFeel(delta);
        TickDistantFlight(delta);
        viewportScale=1;viewportOffset=Vector2.Zero;controls.Scale=Vector2.One;controls.Position=Vector2.Zero;
        if (!paused) focusAmount = Mathf.Lerp(focusAmount, focus ? 1 : 0, (float)Math.Min(1, delta * 7));
        TickCinemaHud((float)delta);TickDirector(delta);TickCinematic(delta);if(!paused)TickSlashWipe(delta);long hudStarted=System.Diagnostics.Stopwatch.GetTimestamp();UpdateResponsiveHud();UpdateCinemaHud();if(IsToolPreview&&PreviewStopAfterDash&&cinema.Phase=="Combat"){PreviewStopAfterDash=false;paused=true;}hudUpdateMilliseconds=System.Diagnostics.Stopwatch.GetElapsedTime(hudStarted).TotalMilliseconds;
        if(!IsToolPreview)AdvancePresentationPlayers(delta);
        SyncFramePresentationBeforeLit();
        TickMotionTrails(delta);
        if(!suppressToolSeekRedraw)QueueRedraw();
    }
    private void SyncDuelViewport(){if(IsToolPreview||!IsVisibleInTree())return;var window=GetWindow();if(window.ContentScaleSize!=window.Size)window.ContentScaleSize=window.Size;window.ContentScaleAspect=Window.ContentScaleAspectEnum.Keep;}
    public override void _ExitTree(){
        DisposeDuelTextures();panelStyles.Clear();
        if(IsToolPreview)return;
        var window=GetWindow();window.Title=previousDuelTitle;window.ContentScaleSize=previousDuelScaleSize;window.ContentScaleAspect=previousDuelScaleAspect;
    }
    private void Present(DuelEvent ev) {
        current = ev; displayed = ev.State;CinemaHudEvent(ev); leftCoins = ev.PlayerCoins; rightCoins = ev.EnemyCoins;
        UpdateSpecialCaption();
        presented.Add(ev); PresentedEvents++; age = 0;
        if(Session.IsV2&&ev.Kind=="SkillsPrepared")v2ClashSummary="";
        if(Session.IsV2&&ev.Kind is "ClashWon" or "ClashDraw")v2ClashSummary=$"SOMA {ev.PlayerPower} × {ev.EnemyPower} · "+(ev.Kind=="ClashDraw"?"EMPATE":ev.Actor=="player"?"VOCÊ VENCE":"INIMIGO VENCE");
        if (ev.Kind == "SkillsPrepared") { stage = "Prepare"; shownDamage = null; }
        if (ev.Kind == "ClashStarted") { focus = true; stage = "Clash"; headline = "CLASH"; }
        if (ev.Kind == "ExchangeStarted") { headline = $"TROCA {ev.Exchange:00}"; playerPower = enemyPower = 0; }
        if (ev.Kind == "CoinRolled" && ev.Roll is not null) {
            if (ev.Actor == "player") playerPower = Math.Max(0, ev.Roll.PowerAfter); else enemyPower = Math.Max(0, ev.Roll.PowerAfter);
            if (ev.Roll.Phase == "Attack") { headline = "NOVO LANÇAMENTO · ATAQUE"; shownDamage = null; }
            if (ev.Roll.Phase == "Guard") { stage = "Guard"; attackingActor = ev.Actor; }
        }
        if (ev.Kind == "ExchangeResolved") { playerPower = ev.PlayerPower; enemyPower = ev.EnemyPower; headline = ev.Actor == "" ? (Session.IsV2?"EMPATE · MOEDAS PRESERVADAS":"EMPATE · RELANÇAR") : ev.Actor == "player" ? "TROCA VENCIDA" : "TROCA PERDIDA"; }
        if (ev.Kind == "CoinDestroyed") breakTimes[ev.CoinId] = clock;
        if (ev.Kind is "ClashReaction" or "PreDamageReaction") headline = "REAÇÃO · " + ev.Text.ToUpperInvariant();
        if (ev.Kind == "ClashWon") headline = ev.Actor == "player" ? "CLASH VENCIDO" : "CLASH PERDIDO";
        if (ev.Kind == "AttackStarted") { focus = true; stage = "Attack"; attackingActor = ev.Actor; playerPower = enemyPower = 0; headline = (ev.Actor=="player"?displayed.Player.Name:displayed.Enemy.Name).ToUpperInvariant()+" · ATAQUE"; }
        if (ev.Kind == "Unopposed") { focus = true; headline = "ATAQUE SEM CLASH"; }
        if (ev.Kind == "Guard") headline = "GUARDA · ABSORÇÃO POR ESCUDO";
        if (ev.Kind == "Hit") {
            shownDamage = ev.Damage;
            attackSide = ev.Actor == "player" ? 1 : -1; attackTime = impactTime = clock;
            var skill = catalog.Skill(ev.Skill); lastAudio = skill.Audio; lastAnimation = skill.Animation; lastVfx = skill.Vfx;
            headline = $"{ev.Damage!.HpLost} HP · IMPACTO";
        }
        if (ev.Kind == "Staggered") headline = "STAGGER · ABERTURA EXPOSTA";
        if (ev.Kind is "ClashDraw" or "BattleEnded") { headline = ev.Text; focus = false; }
        if (ev.Kind == "RoundPrepared") { stage = "Planning"; headline = $"RODADA {ev.State.Round:00} · SUA DECISÃO"; focus = false; }
        detail = ev.Text;
    }
    private void ToggleJournal() {
        if (Busy) return;
        if (journalPanel.Visible) { journalPanel.Hide(); return; }
        if(Session.IsV2){OpenV2Journal();return;}
        var lines = new List<string> {
            "DUEL MODE 2.0 — regras de laboratório / duel-lab-v1",
            "P(cara) = (50 + clamp(SP, −45, 45)) / 100. Chance exibida muda com os efeitos.",
            "Clash: base + modificador final + caras×coin power + modificador de Clash + floor(max(0, ΔOffense)/3).",
            "Ataque: novo lançamento para cada sobrevivente; poder acumulado. Bônus exclusivo de Clash não é reutilizado.",
            "Dano: floor(max(poder × (1 + S) × (1 + D), 1, poder×0,05)). Arredondamento é política provisória.",
            "S = R(físico) + R(afinidade) + Δ/(|Δ|+25) + 0,03×trocas + bônus estático. R(x<1)=(x−1)/2; senão x−1.",
            "HP perdido = min(HP, dano calculado − absorção). Excedente é registrado separado.",
            "Clash vencido: +10 +2×(trocas−1) SP, limitado a45. Perfil escolhido para este modo, não universal.",
            "Stagger: um limiar por duelista, dano seguinte usa físico2; cancela a ação nesta rodada e na seguinte.",
            "Queimadura desta demo: dano fixo no fim da rodada, ignora escudo e consome toda potência.",
            "IA compromete a intenção antes da seleção. Ciclo pressão/impacto/guarda; abaixo de40% HP prefere guarda em rodadas pares.",
            "Moedas ordinárias apenas. Limite64 trocas gera empate técnico sem ataque. Unclashable: jogador age antes; política própria.",
            "Os resultados são calculados no Core. Velocidade, movimento e áudio não consultam nem alteram o RNG.",
            $"Seed {seed} · {Session.Draws} amostras RNG próprias · nenhuma implementação nativa certificada.", "",
            "DIÁRIO COMPLETO"
        };
        foreach (var ev in presented) {
            lines.Add($"#{ev.Sequence} R{ev.State.Round} {ev.Kind}: {ev.Text}");
            if (ev.Roll is { } r) lines.Add($"  {ev.CoinId} / {r.Phase} / draw {r.Draw}: u={r.Sample:F9} < p={r.Probability:F3} → {(r.Heads ? "cara" : "coroa")}; {r.PowerBefore}+({r.Contribution})={r.PowerAfter}");
            if (ev.Damage is { } d) lines.Add($"  O/D {d.Offense}/{d.Defense}; físico={d.Physical}, afinidade={d.Affinity}; S={d.StaticGroup:F6}; D={d.DynamicGroup:F6}; raw={d.Raw:F6}; final={d.Calculated}; escudo={d.Absorbed}; HP={d.HpLost}; excedente={d.Overkill}");
        }
        lines.Add("\nANIMAÇÕES PROVISÓRIAS · somente apresentação");
        foreach (var item in animationTrace.Where(t => t.Kind is "ClipStarted" or "FinisherStarted" or "FinisherCompleted" or "Skip"))
            lines.Add($"Quadro {item.Frame}: {item.Kind} · {item.Actor} · {item.Clip}/{item.Section} · moeda original {item.OriginalIndex} · {item.CoinId}");
        journalText.Text = string.Join("\n", lines); journalPanel.Show();
    }
    private void Export() {
        if (Busy) { notice = "Conclua a animação para exportar a rodada completa."; return; }
        try {
            string folder = ProjectSettings.GlobalizePath("res://../PrivateReview/DuelMode2/Logs"); System.IO.Directory.CreateDirectory(folder);
            string path = System.IO.Path.Combine(folder, $"duel-{seed}-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}.json");
            System.IO.File.WriteAllText(path, JsonSerializer.Serialize(new { mode = "DUEL MODE 2.0", policy = catalog.Policy, seed, fixedFaces, animationTrace, coinSyncEvents, animationDefinitions = animationData, utc = DateTime.UtcNow, catalog, events = Session.Journal, coins = Session.CoinHistory, passives=Session.PassiveLog, state = Session.Snapshot() }, DuelCatalog.Json));
            notice = "Auditoria salva em PrivateReview/DuelMode2/Logs (JSON).";
        } catch (Exception ex) { notice = "Falha ao exportar: " + ex.Message; GD.PushError(ex.Message); }
    }
}



