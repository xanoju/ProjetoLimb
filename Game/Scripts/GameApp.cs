using Godot;
using Threadbound.Core;

public partial class GameApp : Control {
    private Database db=null!;
    private VBoxContainer content=null!;
    private ScrollContainer scroll=null!;
    private Label title=null!,subtitle=null!;
    private DuelView? duelView;
    private Control navigation=null!;
    private string resultsPath="";
    private static readonly Color Ink=IAPunkTheme.Paper, Muted=IAPunkTheme.Muted, Accent=IAPunkTheme.Cyan;
    public override void _Ready() {
        try {
            resultsPath=ProjectSettings.GlobalizePath("res://../TestResults");
            if (FastClashAuditRoot() is { } auditRoot) resultsPath = auditRoot;
            db=Database.Load(ProjectSettings.GlobalizePath("res://Resources/Data"));
            bool directorTest=OS.GetCmdlineUserArgs().Any(x=>x is "--coin-director-smoke" or "--coin-director-video");
            bool simultaneousTest=OS.GetCmdlineUserArgs().Any(x=>x is "--simultaneous-clash-smoke" or "--simultaneous-clash-video");
            BuildShell();ShowMain();GD.Print("THREADBOUND_READY");
            if(OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--main-menu-capture=")) is{} menuShot)
                _=CaptureMainMenu(menuShot["--main-menu-capture=".Length..]);
            if(OS.GetCmdlineUserArgs().Contains("--duel-expedition-audit"))_=AuditDuelExpedition();if(OS.GetCmdlineUserArgs().Contains("--shared-authoring-audit"))_=AuditSharedAuthoring();if(OS.GetCmdlineUserArgs().Contains("--shared-combat-audit"))_=AuditSharedCombat();
            if(OS.GetCmdlineUserArgs().Any(a=>a=="--duel"||a.StartsWith("--battle-hud-card-audit=")))ShowDuel();if(OS.GetCmdlineUserArgs().Any(a=>a is "--combat-manager" or "--combat-manager-audit" or "--cinematic-hud-editor" or "--cinematic-hud-manager-audit" or "--cinematic-hud-profile-audit" or "--manual-clash-audit" or "--manual-clash-editor"))ShowCombatManager();
            if(OS.GetCmdlineUserArgs().Contains("--video-duel-audit"))_=VideoDuelAudit();
            if(OS.GetCmdlineUserArgs().Any(a=>a=="--character-editor"||a.StartsWith("--frame-xy-audit=")||a.StartsWith("--multi-vfx-sound-audit=")))ShowCharacterEditor();
            if(OS.GetCmdlineUserArgs().Any(a=>a=="--video-sprite-studio"||a.StartsWith("--video-studio-image=")))ShowVideoSpriteStudio();
            if(OS.GetCmdlineUserArgs().Contains("--vfx-studio"))ShowVfxStudio();
            if(OS.GetCmdlineUserArgs().Contains("--shader-library"))ShowShaderLibrary();
            if(OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--shader-library-render=")) is{} shaderRender){ShowShaderLibrary();_=shaderLibrary!.RunRender(shaderRender["--shader-library-render=".Length..]);}
            if(OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--vfx-studio-audit=")) is{} vfxAudit){ShowVfxStudio();_=vfxStudio!.RunAudit(vfxAudit["--vfx-studio-audit=".Length..]);}
            if(OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--battle-wind-preview=")) is{} windAudit){ShowVfxStudio();_=vfxStudio!.RunBattleWindPreviewAudit(windAudit["--battle-wind-preview=".Length..]);}
            if(OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--aura-preview=")) is{} auraAudit){ShowVfxStudio();_=vfxStudio!.RunAuraPreviewAudit(auraAudit["--aura-preview=".Length..]);}
            if(OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--battle-loading-audit=")) is{} loadingAudit)_=BattleLoadingAudit(loadingAudit["--battle-loading-audit=".Length..]);
            if(OS.GetCmdlineUserArgs().Contains("--hud-kit-studio"))ShowHudKitStudio();
            if(OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--hud-kit-studio-audit=")) is{} hudKitAudit){ShowHudKitStudio();_=hudKitStudio!.RunAudit(hudKitAudit["--hud-kit-studio-audit=".Length..]);}
            if(OS.GetCmdlineUserArgs().Contains("--map-parallax-studio"))ShowMapParallaxStudio();
            if(OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--map-parallax-studio-audit=")) is{} mapAudit){ShowMapParallaxStudio();_=mapParallaxStudio!.RunAudit(mapAudit["--map-parallax-studio-audit=".Length..]);}
            if(OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--lit-skills-audit=")) is{} litAudit)_=RunLitSkillsAudit(litAudit["--lit-skills-audit=".Length..]);
            if(OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--mosaic-transition-audit=")) is{} mosaicAudit)_=RunMosaicTransitionAudit(mosaicAudit["--mosaic-transition-audit=".Length..]);
            if(OS.GetCmdlineUserArgs().Contains("--editor-duel-audit"))_=EditorDuelAccessAudit();
            if(OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--brawler-matchup-audit=")) is{} brawlerAudit)
                _=BrawlerMatchupAudit(brawlerAudit["--brawler-matchup-audit=".Length..]);
            if(OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--clash-choreography-audit=")) is{} clashAudit)
                _=ClashChoreographyAudit(clashAudit["--clash-choreography-audit=".Length..]);
            if(OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--passive-vfx-audit=")) is{} passiveAudit)
                _=PassiveVfxAudit(passiveAudit["--passive-vfx-audit=".Length..]);
            if(OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--dash-slash-audit=")) is{} dashSlashAudit)
                _=DashSlashAudit(dashSlashAudit["--dash-slash-audit=".Length..]);
            if(directorTest)_=CoinDirectorSmokeTest();
            if(simultaneousTest)_=SimultaneousClashSmokeTest();
            if(OS.GetCmdlineUserArgs().Contains("--simultaneous-demo")){ShowDuel();duelView!.StartFaceFixture("SINCRONO");}
        } catch(Exception e){GD.PushError(e.ToString());GetTree().Quit(2);}
    }
    private async System.Threading.Tasks.Task Frames(int n=3){for(int i=0;i<n;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);}
    private Button FindButton(string name)=>FindChildren("*","Button",true,false).OfType<Button>().FirstOrDefault(b=>b.Name==name&&b.IsVisibleInTree())??throw new Exception("Botão ausente: "+name);
    private async System.Threading.Tasks.Task Click(string name){var button=FindButton(name);if(button.Disabled)throw new Exception("Botão desabilitado: "+name);if(scroll.IsAncestorOf(button))scroll.EnsureControlVisible(button);await Frames();var pos=button.GetGlobalRect().GetCenter();GetViewport().PushInput(new InputEventMouseMotion{Position=pos,GlobalPosition=pos},true);GetViewport().PushInput(new InputEventMouseButton{Position=pos,GlobalPosition=pos,ButtonIndex=MouseButton.Left,Pressed=true},true);await Frames(1);GetViewport().PushInput(new InputEventMouseButton{Position=pos,GlobalPosition=pos,ButtonIndex=MouseButton.Left,Pressed=false},true);await Frames();while(IsInstanceValid(battleLoading))await Frames();}
    private async System.Threading.Tasks.Task Screenshot(string name){await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);var error=GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(resultsPath,name+".png"));if(error!=Error.Ok)throw new Exception("Screenshot: "+error);}
    private async System.Threading.Tasks.Task CaptureMainMenu(string path){
        GetWindow().Size=new Vector2I(1920,1080);await Frames(10);await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        GetViewport().GetTexture().GetImage().SavePng(path);GD.Print("MAIN_MENU_CAPTURE "+path);GetTree().Quit();
    }
    private static string? FastClashAuditRoot() {
        string? argument = OS.GetCmdlineUserArgs().FirstOrDefault(x => x.StartsWith("--audit-run=", StringComparison.Ordinal));
        if (argument is null) return null;
        string run = argument["--audit-run=".Length..];
        if (!System.Text.RegularExpressions.Regex.IsMatch(run, @"^FastClash-[A-Za-z0-9-]+$")) throw new ArgumentException("Invalid audit run");
        return ProjectSettings.GlobalizePath("res://../PrivateReview/" + run);
    }
    public override void _Input(InputEvent e) {
        if(IsInstanceValid(characterStudio)||IsInstanceValid(spriteStudio)||IsInstanceValid(vfxStudio)||IsInstanceValid(hudKitStudio)||IsInstanceValid(mapParallaxStudio)||IsInstanceValid(directorV6)||IsInstanceValid(combatManager))return;
        if(IsInstanceValid(duelView)||IsInstanceValid(battleLoading))return;
        if(e is not InputEventKey key||!key.Pressed||key.Echo)return;
        if(key.Keycode==Key.Escape){Save();ShowMain();}
    }
    internal static StyleBoxFlat Box(string color,string border="#535d68") {
        Color fill = color is "#090f1d" or "#0b1018" or "#17243b" ? IAPunkTheme.Graphite : new Color(color);
        return IAPunkTheme.Flat(fill, new Color(border), 12, 7);
    }
    internal static Label Text(string value,int size=18,Color? color=null){var l=new Label{Text=value,AutowrapMode=TextServer.AutowrapMode.WordSmart,SizeFlagsHorizontal=SizeFlags.ExpandFill};l.AddThemeFontSizeOverride("font_size",size);l.AddThemeColorOverride("font_color",color??Ink);return l;}
    private Button Button(Node parent,string label,Action action,string name="",bool disabled=false) {
        var b=new Button{Text=label,Name=string.IsNullOrEmpty(name)?"Action":name,CustomMinimumSize=new Vector2(0,42),Disabled=disabled,MouseDefaultCursorShape=CursorShape.PointingHand,SizeFlagsHorizontal=SizeFlags.ExpandFill};
        b.AddThemeFontSizeOverride("font_size",16);
        b.Pressed+=()=>{try{action();}catch(Exception e){GD.PushError(e.ToString());Notice(e.Message);}};parent.AddChild(b);return b;
    }
    private void BuildShell() {
        Theme = IAPunkWorkshopTheme.Shared;
        var bg = new ColorRect { Color = IAPunkTheme.Coal, MouseFilter = MouseFilterEnum.Ignore };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(bg);
        var shellArt = new TextureRect
        {
            Texture = IAPunkArt.Texture(IAPunkArt.Cargo),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            Modulate = new Color(.36f, .38f, .42f, .92f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        shellArt.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(shellArt);
        var margin=new MarginContainer();margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);foreach(var side in new[]{"left","right","top","bottom"})margin.AddThemeConstantOverride("margin_"+side,18);AddChild(margin);
        var row=new HBoxContainer();row.AddThemeConstantOverride("separation",22);margin.AddChild(row);
        var navFrame = new PanelContainer { Name = "Navigation", SizeFlagsVertical = SizeFlags.ExpandFill };
        navFrame.AddThemeStyleboxOverride("panel", IAPunkWorkshopTheme.Frame(IAPunkTile.Player, 18, 16));
        row.AddChild(navFrame);
        navigation = navFrame;
        var navScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(246, 0),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        navFrame.AddChild(navScroll);
        var nav = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        nav.AddThemeConstantOverride("separation", 8);
        navScroll.AddChild(nav);
        var mark=IAPunkWorkshopTheme.Caption(Text("THREADBOUND",28,IAPunkTheme.InkText));nav.AddChild(mark);
        var subMark=Text("EXPEDIÇÃO ZERO",14,IAPunkTheme.Hazard);subMark.AddThemeFontOverride("font",IAPunkTheme.Title);nav.AddChild(subMark);
        nav.AddChild(new HSeparator());
        IAPunkWorkshopTheme.Emphasize(Button(nav,"DUEL MODE 2.0",OpenDuelMode,"DuelMode"),IAPunkTile.Clash);Button(nav,"GERENCIADOR DE COMBATE",ShowCombatManager,"CombatManager");
        Button(nav,"Editor de personagens",ShowCharacterEditor,"CharacterEditor");
        Button(nav,"Imagem / Sprites",ShowVideoSpriteStudio,"VideoSpriteStudio");
        Button(nav,"VFX Studio",ShowVfxStudio,"VfxStudio");
        Button(nav,"Biblioteca de Efeitos",ShowShaderLibrary,"ShaderLibrary");
        Button(nav,"Sprites & HUD (SAM)",ShowHudKitStudio,"HudKitStudio");
        Button(nav,"Mapas Parallax",ShowMapParallaxStudio,"MapParallaxStudio");
        nav.AddChild(new Control{SizeFlagsVertical=SizeFlags.ExpandFill});
        var hintsPanel=new PanelContainer();hintsPanel.AddThemeStyleboxOverride("panel",IAPunkTheme.InkedWell(horizontal:10,vertical:8));nav.AddChild(hintsPanel);
        var hintsCol=new VBoxContainer();hintsCol.AddThemeConstantOverride("separation",4);hintsPanel.AddChild(hintsCol);
        hintsCol.AddChild(Text("ESPAÇO  confirmar\nS  pular animações\nESC  menu",13,Muted));
        hintsCol.AddChild(Text("Offline · C# + Godot\nPersonagens e arte próprios",12,Muted));
        Button(nav,"Sair",()=>{Save();GetTree().Quit();},"Quit");
        scroll=new ScrollContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill,SizeFlagsVertical=SizeFlags.ExpandFill,HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled};row.AddChild(scroll);
        content=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};content.AddThemeConstantOverride("separation",12);scroll.AddChild(content);
    }
    private void Clear(string heading,string sub="") {navigation.Visible=true;foreach(var child in content.GetChildren()){content.RemoveChild(child);child.QueueFree();}title=IAPunkWorkshopTheme.Heading(Text(heading,32));subtitle=Text(sub,16,Muted);IAPunkWorkshopTheme.Toolbar(content,"ScreenTitle").AddChild(title);content.AddChild(subtitle);scroll.ScrollVertical=0;}
    private void Notice(string message){if(IsInstanceValid(subtitle))subtitle.Text=message;}
    private const string BrawlerGirlId="brawler_robot",BrawlerReplicantId="paladino_duelo";
    private string? selectedDuelCharacter,selectedDuelEnemy;
    private static string? PairedDuelEnemy(string? playerId)=>playerId==BrawlerGirlId?BrawlerReplicantId:playerId==BrawlerReplicantId?BrawlerGirlId:null;
    private void OpenDuelMode(){
        if(IsInstanceValid(duelView))return;
        bool automated=OS.GetCmdlineUserArgs().Any(a=>a is "--duel" or "--duel-smoke" or "--coin-director-smoke" or "--coin-director-video" or "--simultaneous-clash-smoke" or "--simultaneous-clash-video" or "--editor-duel-audit" or "--video-duel-audit" or "--shared-authoring-audit" or "--shared-combat-audit" or "--duel-expedition-audit"||a.StartsWith("--duel-character=",StringComparison.Ordinal));
        if(automated){ShowDuel();return;}
        ShowDuelCharacterSelect();
    }
    private void ShowDuelCharacterSelect(){
        Clear("DUEL MODE 2.0 · Escolha seu lutador","Selecione BRAWLER ROBOT ou BRAWLER Replicant — o outro será automaticamente o adversário.");
        string library=ProjectSettings.GlobalizePath("res://CharacterLibrary");
        var pair=(File.Exists(CharacterLibrary.PathFor(library,BrawlerGirlId))&&File.Exists(CharacterLibrary.PathFor(library,BrawlerReplicantId)));
        if(!pair){ShowDuelWithLoading();return;}
        var row=new HBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill,SizeFlagsVertical=SizeFlags.ExpandFill};
        row.AddThemeConstantOverride("separation",20);content.AddChild(row);
        Texture2D? PortraitTex(System.Text.Json.Nodes.JsonObject doc){
            string rel=doc["portrait"]?.GetValue<string>()??"";
            if(rel.Length==0||!rel.StartsWith("res://",StringComparison.Ordinal))rel=doc["animations"]?.AsArray().FirstOrDefault()?["frames"]?.AsArray().FirstOrDefault()?["sprite"]?.GetValue<string>()??"";
            string full=rel.StartsWith("res://",StringComparison.Ordinal)?ProjectSettings.GlobalizePath(rel):"";
            if(full.Length==0||!File.Exists(full))return null;
            using var im=Image.LoadFromFile(full);
            return im is null||im.IsEmpty()?null:ImageTexture.CreateFromImage(im);
        }
        void FighterCard(string id,string enemyId,string btnName,IAPunkTile accent){
            var doc=CharacterLibrary.Read(library,id);var opp=CharacterLibrary.Read(library,enemyId);
            string name=doc["name"]?.GetValue<string>()??id,oppName=opp["name"]?.GetValue<string>()??enemyId;
            int hp=doc["stats"]?["hp"]?.GetValue<int>()??120;
            var skills=string.Join(" · ",doc["skills"]!.AsArray().Select(s=>s!["name"]!.GetValue<string>()));
            var panel=new PanelContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill,CustomMinimumSize=new(360,460)};
            panel.AddThemeStyleboxOverride("panel",IAPunkWorkshopTheme.Frame(accent,20,18));
            row.AddChild(panel);
            var col=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill,SizeFlagsVertical=SizeFlags.ExpandFill};
            col.AddThemeConstantOverride("separation",10);panel.AddChild(col);
            var well=new PanelContainer{CustomMinimumSize=new(0,250),SizeFlagsVertical=SizeFlags.ExpandFill};
            well.AddThemeStyleboxOverride("panel",IAPunkTheme.InkedWell(horizontal:8,vertical:8));col.AddChild(well);
            var pic=new TextureRect{Texture=PortraitTex(doc),ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered,SizeFlagsHorizontal=SizeFlags.ExpandFill,SizeFlagsVertical=SizeFlags.ExpandFill};
            well.AddChild(pic);
            col.AddChild(IAPunkWorkshopTheme.Heading(Text(name.ToUpperInvariant(),26,IAPunkTheme.Bone)));
            col.AddChild(Text($"HP {hp}  ·  Inimigo: {oppName}",16,new Color("d2b786")));
            col.AddChild(Text($"Skills: {skills}",15,Muted));
            var play=IAPunkWorkshopTheme.Emphasize(Button(col,$"LUTAR COM {name.ToUpperInvariant()}  →",()=>{selectedDuelCharacter=id;selectedDuelEnemy=enemyId;ShowDuelWithLoading();},btnName),accent);
            play.CustomMinimumSize=new(0,48);
        }
        FighterCard(BrawlerGirlId,BrawlerReplicantId,"DuelPickBrawlerGirl",IAPunkTile.Player);
        FighterCard(BrawlerReplicantId,BrawlerGirlId,"DuelPickBrawlerReplicant",IAPunkTile.Clash);
        Button(content,"Voltar ao menu",ShowMain,"DuelSelectBack");
    }
    private void ShowDuel(){if(IsInstanceValid(duelView))return;string? enemyId=selectedDuelEnemy??PairedDuelEnemy(selectedDuelCharacter);duelView=new DuelView{Name="DuelMode2",PlayerCharacterId=selectedDuelCharacter,EnemyCharacterId=enemyId,CinematicOverride=selectedCinema,PracticeSelection=pendingAuthoringPractice,IsDirectorTest=directorTest is not null};pendingAuthoringPractice=null;AddChild(duelView);duelView.CombatManagerRequested+=ShowCombatManager;duelView.CharacterRequested+=id=>{var old=duelView;duelView=null;if(IsInstanceValid(old)){RemoveChild(old!);old!.QueueFree();}selectedDuelCharacter=string.IsNullOrEmpty(id)?null:id;selectedDuelEnemy=PairedDuelEnemy(selectedDuelCharacter);ShowDuelWithLoading();};duelView.EditorRequested+=OpenCharacterEditor;duelView.ExitRequested+=()=>{if(ReturnToCombatDirector())return;var closing=duelView;duelView=null;if(IsInstanceValid(closing)){RemoveChild(closing!);closing!.QueueFree();}if(duelExpedition is not null)ShowDuelExpedition();else ShowMain();};}
    private void Save(){if(duelExpedition is not null)SaveDuelExpedition();}
    private void ShowMain()
    {
        Clear("Threadbound","Crie personagens, monte skills e animações, ajuste a coreografia e execute batalhas 1×1.");
        content.AddChild(new Control{CustomMinimumSize=new Vector2(0,16)});
        var heroPanel=new PanelContainer{Name="MainHeroCard",SizeFlagsHorizontal=SizeFlags.ExpandFill};
        heroPanel.AddThemeStyleboxOverride("panel",IAPunkWorkshopTheme.Frame(IAPunkTile.Clash,28,24));
        content.AddChild(heroPanel);
        var hero=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};hero.AddThemeConstantOverride("separation",14);heroPanel.AddChild(hero);
        var badge=IAPunkWorkshopTheme.Caption(Text("OFICINA DE COMBATE · DUELO 1×1",16));badge.AutowrapMode=TextServer.AutowrapMode.Off;badge.SizeFlagsHorizontal=SizeFlags.ShrinkBegin;hero.AddChild(badge);
        var headline=IAPunkWorkshopTheme.Heading(Text("CRIE PERSONAGENS.\nGERENCIE A BATALHA.",48,IAPunkTheme.Bone));headline.AddThemeConstantOverride("outline_size",7);hero.AddChild(headline);
        hero.AddChild(Text("Extraia sprites, edite fichas e skills por moeda, ajuste o impacto no Gerenciador de Combate e teste tudo em duelos 1×1.",20,IAPunkTheme.Paper));
        var start=IAPunkWorkshopTheme.Emphasize(Button(hero,"INICIAR BATALHA (DUEL MODE 2.0)  →",OpenDuelMode,"MainDuel"),IAPunkTile.Player);
        start.CustomMinimumSize=new Vector2(0,56);start.AddThemeFontSizeOverride("font_size",22);
        var toolsRow=new HBoxContainer();toolsRow.AddThemeConstantOverride("separation",12);hero.AddChild(toolsRow);
        foreach(var tool in new[]{
            Button(toolsRow,"Editor de personagens",ShowCharacterEditor,"MainCharacterEditor"),
            Button(toolsRow,"Gerenciador de combate",ShowCombatManager,"MainCombatManager"),
            Button(toolsRow,"Imagem / Sprites (SAM)",ShowVideoSpriteStudio,"MainVideoSpriteStudio")
        }){tool.CustomMinimumSize=new Vector2(0,50);tool.AddThemeFontSizeOverride("font_size",18);}
        hero.AddChild(Text("Modo focado em criação de personagens, skills e combate 1×1.",15,Muted));
    }
}
