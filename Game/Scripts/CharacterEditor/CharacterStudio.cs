using Godot;
using System.Text.Json.Nodes;

/// <summary>One shared CharacterLibrary document, edited visually or by the documented CLI.</summary>
public partial class CharacterStudio : Control {
    public event Action? ExitRequested;
    public event Action? TestRequested;
    public event Action? DirectorRequested;
    public bool OpenImporterOnReady;
    public string? InitialCharacterId;
    public bool InlineSpriteModalOnly;
    public string? InlineAnimationId;
    public int InlineFrameIndex;
    public string InlineCaption = "";
    public string InlineMannequinRole = "idle";
    public Action<JsonObject>? InlineLiveChanged, InlineConcluded;
    public Action? InlineCancelled;
    public string? LibraryRootOverride { get => libraryOverride; set => libraryOverride = value; }
    public string? CurrentCharacterId=>doc?["id"]?.GetValue<string>();

    public static CharacterStudio OpenInlineSpriteModal(
        Node parent,
        string libraryRoot,
        string characterId,
        string animationId,
        int frameIndex,
        string caption,
        string mannequinRole,
        Action<JsonObject>? onLiveChanged,
        Action<JsonObject> onConcluded,
        Action onCancelled)
    {
        var studio = new CharacterStudio
        {
            Name = "CDInlineSpriteStudio",
            InlineSpriteModalOnly = true,
            LibraryRootOverride = libraryRoot,
            InitialCharacterId = characterId,
            InlineAnimationId = animationId,
            InlineFrameIndex = frameIndex,
            InlineCaption = caption,
            InlineMannequinRole = mannequinRole,
            InlineLiveChanged = onLiveChanged,
            InlineConcluded = onConcluded,
            InlineCancelled = onCancelled
        };
        parent.AddChild(studio);
        return studio;
    }
    private static readonly Color Gold = new("d2b786"), Paper = new("e7e1d5"), Dim = new("a39782");
    private readonly Dictionary<string,Texture2D> textures = new();
    private readonly SystemFont serif = new() { FontNames = ["Georgia", "Times New Roman"] };
    private readonly SystemFont sans = new() { FontNames = ["Segoe UI", "Arial"] };
    private Control canvas = null!, cardRow = null!, idleStrip = null!, skillStrip = null!;
    private TextureRect portrait = null!, idlePreview = null!;
    private MannequinBackdropControl? idleMannequinBackdrop;
    private AudioStreamPlayer? studioAudioPlayer;
    private CharacterFrameCanvas? modalShakeCanvas;
    private double modalShakeAge = 10;
    private double idleElapsed; private int idleFrame;
    private Label status = null!, loreCount = null!, skillHeading = null!, faceHint = null!;
    private Label? coinSummaryLabel;
    private Label currentCharacterLabel = null!, bodyPageHint = null!, bodyInspectorHeading = null!;
    private OptionButton coinPicker = null!;
    private LineEdit characterName = null!, skillName = null!;
    private TextEdit lore = null!, description = null!;
    private SpinBox idleCount = null!, coinCount = null!, basePower = null!, skillFrameCount = null!;
    private Button headsButton = null!, tailsButton = null!;
    private Button? duplicateSkillButton, deleteSkillButton, cardDataButton, cardVisualButton;
    private readonly List<Button> typeButtons = [];
    private readonly List<(string Role, Button Button)> bodyRoleButtons = [];
    private readonly Dictionary<string, Button> coinFaceTabButtons = [];
    private JsonObject doc = null!;
    private int selectedSkill, selectedCoin;
    private string side = "heads", bodyRole = "idle";
    private bool filling, dirty;
    private string? libraryOverride;
    private string? auditOutput;
    private Vector2I previousScaleSize;
    private string previousWindowTitle="";
    private Window.ContentScaleAspectEnum previousScaleAspect;
    private string Root => libraryOverride ?? ProjectSettings.GlobalizePath("res://CharacterLibrary");
    private string GameRoot => ProjectSettings.GlobalizePath("res://");
    private JsonArray Animations => doc["animations"]!.AsArray();
    private JsonArray Skills => doc["skills"]!.AsArray();
    private JsonObject? Skill => selectedSkill < Skills.Count ? Skills[selectedSkill]?.AsObject() : null;
    private JsonObject Idle => FindAnimation(doc["idle_animation"]!.GetValue<string>())!;
    private JsonObject? FindAnimation(string id) => Animations.OfType<JsonObject>().FirstOrDefault(a => S(a,"id")==id);
    private JsonObject? ActiveAnimation => Skill is { } sk && selectedCoin < sk["coins"]!.AsArray().Count
        ? FindAnimation(S(sk["coins"]![selectedCoin]!,side)) : null;
    private static string S(JsonNode n,string key,string fallback="") => n[key]?.GetValue<string>() ?? fallback;
    private static string Id(string prefix) => prefix+"_"+Guid.NewGuid().ToString("N")[..12];

    public override void _Ready() {
        if(InlineSpriteModalOnly){
            SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            MouseFilter = MouseFilterEnum.Stop;
            canvas = new Control { Size = new Vector2(1680,945) }; AddChild(canvas);
            studioAudioPlayer = new AudioStreamPlayer { VolumeDb = -6, MaxPolyphony = 8 };
            AddChild(studioAudioPlayer);
            Theme = canvas.Theme = IAPunkWorkshopTheme.Build(17);
            status = new Label { Visible = false }; canvas.AddChild(status);
            Directory.CreateDirectory(Root);
            doc = CharacterLibrary.Read(Root, InitialCharacterId!);
            lastSavedCharacterId = CurrentCharacterId;
            Fit(); Resized += Fit;
            var targetAnim = FindAnimation(InlineAnimationId ?? "") ?? Idle;
            OpenAnimation(
                targetAnim,
                string.IsNullOrWhiteSpace(InlineCaption) ? S(targetAnim, "name", S(targetAnim, "id")) : InlineCaption,
                InlineMannequinRole,
                isCoin: true,
                inlineSaveMode: true,
                initialFrame: InlineFrameIndex,
                onInlineConclude: () => {
                    try {
                        PreserveDocument(CharacterLibrary.PathFor(Root, S(doc, "id")));
                        CharacterLibrary.SaveDraft(Root, doc);
                        lastSavedCharacterId = CurrentCharacterId;
                        dirty = false;
                        var savedDoc = doc;
                        QueueFree();
                        InlineConcluded?.Invoke(savedDoc);
                    } catch (Exception e) { Report(e.Message, true); GD.PushError(e.ToString()); }
                },
                onInlineCancel: () => {
                    QueueFree();
                    InlineCancelled?.Invoke();
                });
            return;
        }
        var window=GetTree().Root;previousScaleMode=window.ContentScaleMode;window.ContentScaleMode=Window.ContentScaleModeEnum.Disabled;previousScaleSize=window.ContentScaleSize;previousScaleAspect=window.ContentScaleAspect;
        previousWindowTitle=window.Title;window.Title="Threadbound — Editor de Personagens e Skills";
        window.ContentScaleSize=new Vector2I(1680,945);window.ContentScaleAspect=Window.ContentScaleAspectEnum.Expand;
        var audit=OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--editor-smoke="));
        if(audit is not null) {
            string run=audit["--editor-smoke=".Length..];
            if(!System.Text.RegularExpressions.Regex.IsMatch(run,@"^Editor[A-Za-z0-9-]+$"))throw new ArgumentException("Invalid editor audit run");
            libraryOverride=ProjectSettings.GlobalizePath("res://CharacterLibrary/.audits/"+run);
            auditOutput=ProjectSettings.GlobalizePath("res://../PrivateReview/"+run);
            if(Directory.Exists(libraryOverride)||Directory.Exists(auditOutput))throw new IOException("Audit directory already exists; use a new run name.");
            Directory.CreateDirectory(auditOutput);
        }
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        var bg = new ColorRect { Color = new Color("080807"), MouseFilter = MouseFilterEnum.Ignore };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); AddChild(bg);
        canvas = new Control { Size = new Vector2(1680,945) }; AddChild(canvas);
        studioAudioPlayer = new AudioStreamPlayer { VolumeDb = -6, MaxPolyphony = 8 };
        AddChild(studioAudioPlayer);
        BuildTheme(); BuildLayout();
        Directory.CreateDirectory(Root);
        var preferred=(string.IsNullOrWhiteSpace(InitialCharacterId)?null:InitialCharacterId)??OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--editor-character="))?["--editor-character=".Length..]??"paladino_duelo";
        var preferredPath=CharacterLibrary.PathFor(Root,preferred);
        var first = File.Exists(preferredPath)?preferredPath:Directory.GetFiles(Root,"*.json").Order().FirstOrDefault();
        doc = first is null ? CharacterLibrary.Demo() : CharacterLibrary.Read(Root,System.IO.Path.GetFileNameWithoutExtension(first));
        lastSavedCharacterId=CurrentCharacterId;SelectNavigationContext(InitialSkillId,InitialCoin,InitialFace);RefreshAll();if(!string.IsNullOrWhiteSpace(InitialSkillId))SelectSheetPage(2); Fit(); Resized += Fit;
        if(OpenImporterOnReady)Callable.From(OpenVideoImporter).CallDeferred();
        if(OS.GetCmdlineUserArgs().Contains("--editor-v2-reopen"))_=AuditV2EditorReopen();
        if(OS.GetCmdlineUserArgs().Contains("--editor-v2-audit"))_=AuditV2Editor();
        if(OS.GetCmdlineUserArgs().Contains("--editor-duel-audit"))_=RunDuelLibraryAudit();
        var capture = OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--editor-capture="));
        if(capture is not null) _=Capture(capture["--editor-capture=".Length..]);
        if(audit is not null){var video=OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--video-studio-media="));if(video is not null)_=RunVideoStudioAudit(video["--video-studio-media=".Length..]);else if(OS.GetCmdlineUserArgs().Contains("--editor-body-audit"))_=RunBodyAudit();else if(OS.GetCmdlineUserArgs().Contains("--editor-shadow-audit"))_=RunShadowAudit();else _=RunEditorSmoke();}
    }
    public override void _ExitTree() {foreach(var t in textures.Values)if(GodotObject.IsInstanceValid(t))t.Dispose();textures.Clear();if(InlineSpriteModalOnly)return;GetTree().Root.ContentScaleMode=previousScaleMode;GetTree().Root.ContentScaleSize=previousScaleSize;GetTree().Root.ContentScaleAspect=previousScaleAspect;GetTree().Root.Title=previousWindowTitle;}
    private void Fit() { float scale = Math.Min(Size.X/1680,Size.Y/945);canvas.Scale=Vector2.One*scale;canvas.Position=(Size-canvas.Size*scale)/2; }
    private async Task Capture(string path) {
        await ToSignal(GetTree().CreateTimer(1.5),SceneTreeTimer.SignalName.Timeout);
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        if(File.Exists(path)) { GD.PushWarning("Capture exists; not overwritten: "+path); return; }
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        GetViewport().GetTexture().GetImage().SavePng(path);
        GD.Print("EDITOR_CAPTURE: "+path);
    }
    private void BuildTheme() => Theme = canvas.Theme = IAPunkWorkshopTheme.Build(17);
    private T Place<T>(T node,Control parent,float x,float y,float w,float h) where T:Control {
        node.Position=new Vector2(x,y);node.Size=new Vector2(w,h);parent.AddChild(node);return node;
    }
    private Label Label(Control p,string text,float x,float y,float w,float h=28,int size=17,Color? color=null) {
        var l=Place(new Label { Text=text,VerticalAlignment=VerticalAlignment.Center,MouseFilter=MouseFilterEnum.Ignore,ClipText=true },p,x,y,w,h);
        l.AddThemeFontSizeOverride("font_size",size);l.AddThemeColorOverride("font_color",color??Paper);return l;
    }
    private Button Btn(Control p,string text,float x,float y,float w,float h,Action act,bool primary=false) {
        var b=Place(new Button{Text=text,ClipText=true,MouseDefaultCursorShape=CursorShape.PointingHand},p,x,y,w,h);
        if (primary) IAPunkWorkshopTheme.Emphasize(b);
        b.Pressed+=()=>{try{act();}catch(Exception e){Report(e.Message,true);GD.PushError(e.ToString());}};return b;
    }
    private Control Panel(Control parent, float x, float y, float width, float height, IAPunkTile tile = IAPunkTile.Tool)
    {
        var panel = Place(new Panel { MouseFilter = MouseFilterEnum.Ignore }, parent, x, y, width, height);
        panel.AddThemeStyleboxOverride("panel", IAPunkWorkshopTheme.Frame(tile, 0, 0, height <= 72));
        return panel;
    }
    private void Rule(Control p,float x,float y,float w) => Place(new ColorRect { Color=IAPunkTheme.Steel,MouseFilter=MouseFilterEnum.Ignore },p,x,y,w,1);
    private Texture2D? Texture(string path) {
        if(string.IsNullOrWhiteSpace(path))return null;
        if(textures.TryGetValue(path,out var t)&&GodotObject.IsInstanceValid(t))return t;
        var full=ProjectSettings.GlobalizePath(path);if(!File.Exists(full))return null;
        using var im=Image.LoadFromFile(full);if(im is null||im.IsEmpty())return null;
        return textures[path]=ImageTexture.CreateFromImage(im);
    }
    private Rect2I UsedRectOf(string path,Texture2D tex) {
        var full=string.IsNullOrWhiteSpace(path)?"":ProjectSettings.GlobalizePath(path);
        if(full.Length>0&&File.Exists(full)){try{return SpriteSourceMetadata.Read(path).Used;}catch{}}
        using var img=tex.GetImage();return img is not null&&!img.IsEmpty()?img.GetUsedRect():default;
    }
    private TextureRect Picture(Control p,string path,float x,float y,float w,float h,bool cover=false) => Place(new TextureRect {
        Texture=Texture(path),ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,StretchMode=cover?TextureRect.StretchModeEnum.KeepAspectCovered:TextureRect.StretchModeEnum.KeepAspectCentered,
        MouseFilter=MouseFilterEnum.Ignore },p,x,y,w,h);
    private TextureRect SpritePicture(Control p,string path,float x,float y,float w,float h) {
        var picture=Picture(p,path,x,y,w,h);
        if(picture.Texture is{} tex){var region=UsedRectOf(path,tex);if(region.HasArea())picture.Texture=new AtlasTexture{Atlas=tex,Region=region};}
        return picture;
    }
    private SpinBox Spin(Control p,float x,float y,float w,int min,int max,Action<int> change) {
        var spin=Place(new SpinBox {MinValue=min,MaxValue=max,Step=1,UpdateOnTextChanged=false},p,x,y,w,36);
        spin.ValueChanged+=v=>{if(!filling)change((int)v);};return spin;
    }
    private void ClearChildren(Control n) { foreach(var c in n.GetChildren()) { n.RemoveChild(c);c.QueueFree(); } }
    private void Report(string message,bool error=false) {if(IsInstanceValid(status)){status.Text=message;status.TooltipText=message;status.AddThemeColorOverride("font_color",new Color(error?"f3a294":"c8b991"));}}
    private void Changed(bool rebuildCards=false) { dirty=true;if(InlineSpriteModalOnly){InlineLiveChanged?.Invoke(doc);return;}Report("Alterações pendentes  ·  salve a ficha para gravar.");if(rebuildCards)RefreshCards(); }

    private void BuildLayout() => BuildContextualSheet();
    private Control FrameScroller(Control parent,float x,float y,float w,float h) {
        var s=Place(new ScrollContainer {HorizontalScrollMode=ScrollContainer.ScrollMode.Auto,VerticalScrollMode=ScrollContainer.ScrollMode.Disabled},parent,x,y,w,h);
        var row=new HBoxContainer();row.AddThemeConstantOverride("separation",7);s.AddChild(row);return row;
    }
    private void RefreshAll() {
        filling=true;characterName.Text=S(doc,"name");lore.Text=S(doc,"lore");loreCount.Text=$"{lore.Text.Length} caracteres";
        if(IsInstanceValid(currentCharacterLabel))currentCharacterLabel.Text=$"{S(doc,"name","Sem nome")}\n{S(doc,"id")}.json";
        var path=S(doc,"portrait");
        var resolvedPortraitPath=path.Length>0?path:S(Idle["frames"]!.AsArray().FirstOrDefault()??new JsonObject(),"sprite");
        portrait.Texture=Texture(resolvedPortraitPath);
        portrait.StretchMode=path.Length>0?TextureRect.StretchModeEnum.KeepAspectCovered:TextureRect.StretchModeEnum.KeepAspectCentered;
        if(doc["duel_visuals"] is not null&&portrait.Texture is{} tex){var region=UsedRectOf(resolvedPortraitPath,tex);if(region.HasArea())portrait.Texture=new AtlasTexture{Atlas=tex,Region=region};portrait.StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered;}
        filling=false;RefreshIdle();RefreshSkill();RefreshCards();RefreshSheetSummary();Report(dirty?"Alterações pendentes  ·  salve a ficha para gravar.":"Ficha carregada  ·  clique nas moedas e cartões para editar.");
    }
    private static string BodyRoleTitle(string role)=>role switch{"dash"=>"Dash / aproximação","hit"=>"Receber dano","recovery"=>"Recuperação",_=>"Idle (respiração)"};
    private JsonObject? FindBodyRoleAnimation(string role){
        if(role=="idle")return Idle;
        string id=Threadbound.Presentation.CharacterAnimationProfile.Binding(doc,role,"",0,"");
        return id.Length>0?FindAnimation(id):null;
    }
    private JsonObject EnsureBodyRoleAnimation(string role){
        if(role=="idle")return Idle;
        var existing=FindBodyRoleAnimation(role);
        if(existing is not null){
            if(Threadbound.Presentation.CharacterAnimationProfile.References(doc,S(existing,"id"))>1){
                var copy=existing.DeepClone().AsObject();copy["id"]=Id(role);copy["name"]=BodyRoleTitle(role);Animations.Add(copy);
                doc["animation_roles"]??=new JsonObject();doc["animation_roles"]![role]=S(copy,"id");
                return copy;
            }
            return existing;
        }
        var created=new JsonObject{["id"]=Id(role),["name"]=BodyRoleTitle(role),["frames"]=new JsonArray(),["impact_frame"]=-1,["speed"]=1.0};
        Animations.Add(created);
        doc["animation_roles"]??=new JsonObject();doc["animation_roles"]![role]=S(created,"id");
        return created;
    }
    private void SelectBodyRole(string role){
        bodyRole=role is "dash" or "hit" or "recovery"?role:"idle";
        idleFrame=0;idleElapsed=0;
        if(sheetPage!=1)SelectSheetPage(1);
        else RefreshIdle();
    }
    private void TriggerModalShake(CharacterFrameCanvas? target)
    {
        if (!IsInstanceValid(target)) return;
        modalShakeCanvas = target;
        modalShakeAge = 0;
    }
    private void ProcessModalPreviewShake(double delta)
    {
        if (!IsInstanceValid(modalShakeCanvas) || modalShakeAge >= 0.24) return;
        modalShakeAge += delta;
        if (modalShakeAge >= 0.24) modalShakeCanvas!.ShakeOffset = Vector2.Zero;
        else
        {
            float t = (float)Math.Clamp(modalShakeAge / 0.24, 0, 1);
            float decay = (1 - t) * (1 - t);
            float age = (float)modalShakeAge;
            modalShakeCanvas!.ShakeOffset = new Vector2(MathF.Sin(age * 92f + 1.1f) * 14f * decay, MathF.Cos(age * 127f) * 9f * decay);
        }
        modalShakeCanvas.QueueRedraw();
    }
    private void PlayStudioSound(string? cue)
    {
        if (string.IsNullOrWhiteSpace(cue) || !IsInstanceValid(studioAudioPlayer)) return;
        if (MotionSoundSynth.Resolve(cue) is not { } stream) return;
        studioAudioPlayer!.Stream = stream;
        studioAudioPlayer.Play();
    }
    private string CopyAudioCue(string source)
    {
        string ext = System.IO.Path.GetExtension(source).ToLowerInvariant();
        if (ext is not (".wav" or ".ogg" or ".mp3")) throw new InvalidDataException("Escolha um arquivo WAV, OGG ou MP3.");
        string folder = System.IO.Path.Combine(Root, "assets");
        Directory.CreateDirectory(folder);
        string destination = System.IO.Path.Combine(folder, Guid.NewGuid().ToString("N") + ext);
        File.Copy(source, destination, false);
        return "res://" + System.IO.Path.GetRelativePath(GameRoot, destination).Replace('\\', '/');
    }
    private void RefreshIdle() {
        if(InlineSpriteModalOnly)return;
        var current=FindBodyRoleAnimation(bodyRole);
        filling=true;idleCount.Value=current?["frames"]?.AsArray().Count??0;filling=false;idleFrame=0;UpdateIdlePreview();
        if(IsInstanceValid(idleMannequinBackdrop)){idleMannequinBackdrop!.Role=bodyRole;idleMannequinBackdrop.QueueRedraw();}
        FillFrames(idleStrip,current,96,RefreshIdle,()=>EnsureBodyRoleAnimation(bodyRole),bodyRole);
        foreach(var item in bodyRoleButtons)IAPunkWorkshopTheme.StyleChoice(item.Button,item.Role==bodyRole,item.Role=="idle"?IAPunkTile.Tool:IAPunkTile.Player);
        if(IsInstanceValid(bodyInspectorHeading))bodyInspectorHeading.Text="ANIMAÇÃO · "+BodyRoleTitle(bodyRole).ToUpperInvariant();
        if(IsInstanceValid(bodyPageHint))bodyPageHint.Text=bodyRole=="idle"
            ?"Parado / respiração · clique em um frame para trocar seu PNG ou em + ADICIONAR SPRITE para importar."
            :$"{BodyRoleTitle(bodyRole)} · funciona igual ao Idle: ajuste a quantidade, clique em + ADICIONAR SPRITE ou troque qualquer frame.";
    }
    private void UpdateIdlePreview(){var fs=FindBodyRoleAnimation(bodyRole)?["frames"]?.AsArray();idlePreview.Texture=fs is null||fs.Count==0?null:Texture(S(fs[Math.Clamp(idleFrame,0,fs.Count-1)]!,"sprite"));}
    public override void _Process(double delta){if(doc is null||!IsVisibleInTree())return;activeModalProcessCallback?.Invoke(delta);ProcessModalPreviewShake(delta);if(InlineSpriteModalOnly)return;ProcessCoinAnimationPreview(delta);var fs=FindBodyRoleAnimation(bodyRole)?["frames"]?.AsArray();if(fs is null||fs.Count<2)return;idleFrame=Math.Clamp(idleFrame,0,fs.Count-1);idleElapsed+=delta;double duration=Math.Max(1,fs[idleFrame]!["duration_ms"]?.GetValue<int>()??120)/1000.0;if(idleElapsed>=duration){idleElapsed=0;idleFrame=(idleFrame+1)%fs.Count;UpdateIdlePreview();}}
    private void RefreshSkill() {
        filling=true;selectedSkill=Math.Clamp(selectedSkill,0,Math.Max(0,Skills.Count-1));
        var sk=Skill;skillName.Editable=sk is not null;description.Editable=sk is not null;
        skillName.Text=sk is null?"":S(sk,"name");description.Text=sk is null?"":S(sk,"description");
        var cc=sk?["coins"] as JsonArray;coinCount.Value=cc?.Count??1;basePower.Value=sk?["base_power"]?.GetValue<int>()??0;
        bool bound=false;
        coinCount.Editable=basePower.Editable=!bound;
        coinCount.TooltipText=basePower.TooltipText=bound?"Valor do Core usado no duelo. Esta integração edita sprites; não altera as regras de combate.":"";
        for(int i=0;i<typeButtons.Count;i++){typeButtons[i].Disabled=bound||i>=3;if(i>=3)typeButtons[i].TooltipText="Esquiva e contra-ataque ainda não têm regras executáveis na V2.";}
        coinPicker.Clear();for(int i=0;i<(cc?.Count??0);i++)coinPicker.AddItem($"Moeda {i+1}");selectedCoin=Math.Clamp(selectedCoin,0,Math.Max(0,(cc?.Count??0)-1));if(coinPicker.ItemCount>0)coinPicker.Select(selectedCoin);
        string kind=sk is null?"attack":S(sk,"type");var kinds=new[]{"attack","defense","passive","evade","counter"};
        for(int i=0;i<typeButtons.Count;i++)IAPunkWorkshopTheme.StyleChoice(typeButtons[i],kinds[i]==kind,kinds[i]=="passive"?IAPunkTile.Player:IAPunkTile.Clash);
        if(IsInstanceValid(cardDataButton))cardDataButton!.Text=kind=="passive"?"Regra da passiva":"Regras da carta";
        skillHeading.Text=kind=="passive"
            ?"SPRITES DA PASSIVA (LATERAL) · ANIMAÇÕES QUANDO ACIONAR"
            :"MOEDAS DA SKILL · "+KindLabel(kind).ToUpperInvariant()+" (clique na moeda para editar frames e eventos)";
        filling=false;RefreshSkillFrames();
    }
    private static string KindLabel(string type) => type switch {"defense"=>"Defesa","passive"=>"Passiva (Lateral)","evade"=>"Esquiva","counter"=>"Contra-ataque",_=>"Ataque"};
    private void RefreshSkillFrames() {
        if(InlineSpriteModalOnly)return;
        if(side=="destroyed")side="heads";
        if(side=="victory"&&Skill is{} winSkill&&selectedCoin<winSkill["coins"]!.AsArray().Count)EnsureVictory(winSkill["coins"]![selectedCoin]!.AsObject());
        var a=ActiveAnimation;filling=true;skillFrameCount.Value=a?["frames"]?.AsArray().Count??0;filling=false;
        IAPunkWorkshopTheme.StyleChoice(headsButton,side=="heads",IAPunkTile.Clash);
        IAPunkWorkshopTheme.StyleChoice(tailsButton,side=="tails",IAPunkTile.Clash);
        IAPunkWorkshopTheme.StyleChoice(victoryButton,side=="victory",IAPunkTile.Clash);
        foreach(var kv in coinFaceTabButtons)IAPunkWorkshopTheme.StyleChoice(kv.Value,side==kv.Key,IAPunkTile.Clash);
        string kindText=KindLabel(Skill is null?"attack":S(Skill,"type")).ToUpperInvariant();
        faceHint.Text=a is null?"Sem animação"
            :kindText=="PASSIVA (LATERAL)"
                ?$"PASSIVA (LATERAL) · {FaceLabel} · fica na lateral do combate; clique em uma moeda para editar sprites"
                :$"{kindText} · {FaceLabel} · clique em qualquer moeda acima para abrir a janela de frames, loop e barra de eventos";
        ClearChildren(skillStrip);if(Skill is{} skill){var coins=skill["coins"]!.AsArray();for(int i=0;i<coins.Count;i++){
            int index=i;var cell=new Control{CustomMinimumSize=new Vector2(118,136)};skillStrip.AddChild(cell);
            var coin=Btn(cell,"",0,0,114,130,()=>{ResetCoinEditorSelection();selectedCoin=index;coinPicker.Select(index);RefreshSkillFrames();OpenCoinAnimationModal();});coin.Name="CECoinThumbnail"+i;
            bool activeCoin=index==selectedCoin;
            IAPunkWorkshopTheme.StyleChoice(coin,activeCoin,IAPunkTile.Clash);
            Place(new MannequinBackdropControl{Role="idle",Opacity=0.26f,BottomMargin=4f},coin,10,6,94,64);
            var clip=FindAnimation(S(coins[i]!,side));var first=clip?["frames"]?.AsArray().FirstOrDefault();
            if(first is not null)SpritePicture(coin,S(first,"sprite"),10,6,94,64);
            var coinTitle=Label(coin,"Moeda "+(i+1),4,72,106,24,15,activeCoin?IAPunkTheme.InkText:IAPunkTheme.Paper);coinTitle.AddThemeFontOverride("font",IAPunkTheme.Title);coinTitle.HorizontalAlignment=HorizontalAlignment.Center;coinTitle.SetMeta("authoring_styled",true);
            var meta=Label(coin,"",4,96,106,22,12,activeCoin?new Color("382F22"):Dim);meta.Name="CoinMetaLabel";meta.HorizontalAlignment=HorizontalAlignment.Center;meta.SetMeta("authoring_styled",true);
            coin.TooltipText=$"{FaceLabel} · moeda {i+1}\n{clip?["name"]} · {clip?["frames"]?.AsArray().Count??0} frames\nClique para abrir Frames, Timing e Barra de Eventos";
        }}
        if(IsInstanceValid(coinSummaryLabel)){
            var fs=a?["frames"] as JsonArray;
            int count=fs?.Count??0;
            double ms=a is null?0:Threadbound.Presentation.CharacterAnimationProfile.Milliseconds(a);
            var imps=a is null?new List<int>():Threadbound.Presentation.CharacterAnimationProfile.ImpactFrames(a);
            string impText=imps.Count==0?"auto":string.Join(", ",imps.Select(ix=>$"f{ix+1}"));
            int sounds=fs?.Count(f=>Threadbound.Presentation.CharacterAnimationProfile.HasAnyFrameSound(f))??0;
            int vfxs=fs?.Sum(f=>(f?["vfx"] as JsonArray)?.Count??0)??0;
            int yellow=fs?.Count(f=>f?["contacts"]?["offense"] is not null)??0;
            int red=fs?.Count(f=>f?["contacts"]?["receiver"] is not null)??0;
            coinSummaryLabel!.Text=$"Moeda {selectedCoin+1} · {FaceLabel}\n{count} frames ({ms:0} ms) · impacto(s): {impText}\nSons: {sounds} · VFX: {vfxs} · Amarelo: {yellow} · Vermelho: {red}";
        }
        RefreshCoinAnimationEditor();
    }
    private void FillFrames(Control row,JsonObject? animation,int size,Action refresh,Func<JsonObject>? ensureAnimation=null,string mannequinRole="idle") {
        ClearChildren(row);var frames=animation?["frames"] as JsonArray;
        var thumbNormal=IAPunkTheme.InkedWell(new Color("1D2129"),IAPunkTheme.Ink,4,4,3,4);
        var thumbHover=IAPunkTheme.InkedPlate(IAPunkTheme.PlateSteelHover,4,4,3,1,4,IAPunkTheme.Hazard);
        Func<JsonObject> target=ensureAnimation??(()=>animation!);
        if(frames is not null)for(int i=0;i<frames.Count;i++) {
            int index=i;var cell=new Control{CustomMinimumSize=new Vector2(size,size+10)};row.AddChild(cell);
            string path=S(frames[i]!,"sprite");var b=Btn(cell,"",0,0,size,size-13,()=>ImportFrames(target,index,refresh));
            b.AddThemeStyleboxOverride("normal",thumbNormal);b.AddThemeStyleboxOverride("hover",thumbHover);
            Place(new MannequinBackdropControl{Role=mannequinRole,Opacity=0.25f,BottomMargin=3f},b,5,5,size-10,size-23);
            if(Texture(path) is{} tex){var img=SpritePicture(b,path,5,5,size-10,size-23);img.TooltipText="";}else Label(b,"+",0,0,size,size-13,30,Dim).HorizontalAlignment=HorizontalAlignment.Center;
            b.TooltipText=$"Frame {i+1} · {frames[i]?["duration_ms"]} ms\nClique para substituir o sprite";
            Label(cell,(i+1).ToString(),0,size-11,size,22,12,Dim).HorizontalAlignment=HorizontalAlignment.Center;
        }
        var add=new Control{CustomMinimumSize=new Vector2(size,size+10)};row.AddChild(add);
        var plus=Btn(add,"",0,0,size,size-13,()=>ImportFrames(target,-1,refresh));
        plus.AddThemeStyleboxOverride("normal",thumbNormal);plus.AddThemeStyleboxOverride("hover",thumbHover);
        Place(new MannequinBackdropControl{Role=mannequinRole,Opacity=0.22f,BottomMargin=3f},plus,5,5,size-10,size-23);
        Label(plus,"+",0,0,size,32,29,Dim).HorizontalAlignment=HorizontalAlignment.Center;
        Label(plus,"ADICIONAR\nSPRITE",0,30,size,29,9,Dim).HorizontalAlignment=HorizontalAlignment.Center;
    }
    private void RefreshCards()
    {
        if (IsInstanceValid(duplicateSkillButton)) duplicateSkillButton!.Disabled = Skills.Count == 0;
        if (IsInstanceValid(deleteSkillButton)) deleteSkillButton!.Disabled = Skills.Count == 0;
        ClearChildren(cardRow);
        Button MountCard(IAPunkWorkshopCard artwork, string help, Action pressed)
        {
            var card = new Button
            {
                Name = artwork.NewSkill ? "CEAddSkillCard" : artwork.NewPassive ? "CEAddPassiveCard" : $"CESkillCard{artwork.Number}",
                CustomMinimumSize = new Vector2(188, 155),
                TooltipText = help,
                MouseDefaultCursorShape = CursorShape.PointingHand
            };
            var empty = new StyleBoxEmpty();
            foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
                card.AddThemeStyleboxOverride(state, empty);
            cardRow.AddChild(card);
            card.AddChild(artwork);
            artwork.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            card.Pressed += pressed;
            return card;
        }

        for (int i = 0; i < Skills.Count; i++)
        {
            int index = i;
            var skill = Skills[i]!.AsObject();
            string name = S(skill, "name");
            int coins = skill["coins"]!.AsArray().Count;
            int power = skill["base_power"]?.GetValue<int>() ?? 0;
            string kind = KindLabel(S(skill, "type"));
            bool isPassive = S(skill, "type") == "passive";
            var visualStyle = Threadbound.Presentation.CardVisualStyle.ReadFromSkill(skill, doc);
            string artSpritePath = CharacterCombatV2.ResolvePassiveCardIcon(doc, skill);
            var artwork = new IAPunkWorkshopCard
            {
                Number = i + 1,
                Caption = name,
                Coins = coins,
                Power = isPassive ? null : power,
                Selected = i == selectedSkill,
                Passive = isPassive,
                Visual = visualStyle,
                SkillArt = string.IsNullOrWhiteSpace(artSpritePath) ? null : Texture(artSpritePath)
            };
            string cardTip = isPassive
                ? $"{name} · PASSIVA LATERAL · {coins} slot(s) de sprite\nVai automaticamente para a barra lateral no combate.\n{S(skill, "description")}"
                : $"{name} · {kind} · {coins} moedas\n{S(skill, "description")}";
            var card = MountCard(artwork, cardTip,
                () => { ResetCoinEditorSelection(); selectedSkill = index; selectedCoin = 0; RefreshSkill(); RefreshCards(); SelectSheetPage(2); });
            var remove = new Button
            {
                Name = $"CEDeleteSkillCard{i + 1}",
                Text = "×",
                TooltipText = $"Excluir card \"{name}\"",
                Position = new Vector2(146, 4),
                Size = new Vector2(38, 38),
                CustomMinimumSize = new Vector2(38, 38),
                MouseFilter = MouseFilterEnum.Stop,
                MouseDefaultCursorShape = CursorShape.PointingHand
            };
            remove.AddThemeFontSizeOverride("font_size", 18);
            remove.AddThemeStyleboxOverride("normal", IAPunkTheme.InkedPlate(new Color("6e2323"), 4, 2, 1, 1, 2, new Color("f3a294")));
            remove.AddThemeStyleboxOverride("hover", IAPunkTheme.InkedPlate(new Color("942e2e"), 4, 2, 1, 1, 2, Gold));
            remove.SetMeta("authoring_styled", true);
            remove.Pressed += () => DeleteSkillAt(index);
            card.AddChild(remove);
        }
        MountCard(new IAPunkWorkshopCard { Number = Skills.Count + 1, Caption = "NOVA SKILL", NewSkill = true },
            "Clique para construir uma carta de habilidade de combate", AddSkill);
        MountCard(new IAPunkWorkshopCard { Number = Skills.Count + 2, Caption = "NOVA PASSIVA", NewPassive = true },
            "Clique para criar uma carta PASSIVA que fica na lateral do combate", AddPassiveCard);
    }
}
