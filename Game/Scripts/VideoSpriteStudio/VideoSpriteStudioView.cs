using Godot;
using System.Text.Json.Nodes;

public partial class VideoSpriteStudioView : Control {
    public string ProjectRoot="",TargetCaption="",DemoSource="",InitialSession="";
    public bool AllowApplyToAnimation=true;
    public event Action<string>? Applied;
    public event Action? Closed;
    public bool HasLoadedMedia=>session is not null;
    private JsonObject? session,result,lastExport;
    private string sessionPath="",manifestPath="";
    private JsonObject Settings=>session!["settings"]!.AsObject();
    private JsonArray Frames=>session!["frames"]!.AsArray();
    private JsonArray Selected=>session!["selected"]!.AsArray();
    private VideoSpriteCanvas source=null!,output=null!;
    private Control sourceStrip=null!,chosenStrip=null!;
    private HSlider seek=null!,chosenSeek=null!;
    private Label message=null!,metadata=null!,frameText=null!,target=null!,resultTitle=null!;
    private TextEdit review=null!;
    private SpinBox rangeStart=null!,rangeEnd=null!,want=null!,frameDuration=null!,width=null!,height=null!,fps=null!,originX=null!,originY=null!,scale=null!,padding=null!,logic=null!,colors=null!,tolerance=null!,feather=null!;
    private OptionButton segmentation=null!,alignment=null!,tool=null!;
    private CheckBox lockY=null!,pixel=null!,dither=null!,outline=null!,onion=null!,maskVisible=null!,suppressKey=null!;
    private ColorPickerButton key=null!;
    private LineEdit palette=null!;
    private Button apply=null!;
    private int cursor,slot,sourcePage=-1;
    private bool busy,loading,playSource,playOutput,disposed;
    private double elapsed;
    private readonly CancellationTokenSource cancellation=new();
    private readonly Dictionary<string,Texture2D> thumbs=new();
    private readonly Dictionary<int,string> preparedMasks=new();
    private readonly List<Button> chosenButtons=new();
    private static readonly Color Gold=new("d2b786"),Dim=new("a39782");
    private static readonly string[] ImageExtensions=[".png",".jpg",".jpeg",".webp",".bmp"];

    private T At<T>(T c,Control parent,float x,float y,float w,float h) where T:Control {c.Position=new(x,y);c.Size=new(w,h);parent.AddChild(c);return c;}
    private Label L(Control p,string text,float x,float y,float w,float h=26,int size=15){var l=At(new Label{Text=text,ClipText=true,VerticalAlignment=VerticalAlignment.Center,MouseFilter=MouseFilterEnum.Ignore},p,x,y,w,h);l.AddThemeFontSizeOverride("font_size",size);return l;}
    private Button B(Control p,string text,float x,float y,float w,Action action,float h=34){var b=At(new Button{Text=text,MouseDefaultCursorShape=CursorShape.PointingHand},p,x,y,w,h);b.AddThemeFontSizeOverride("font_size",14);b.Pressed+=()=>{if(busy&&text!="×")return;try{action();}catch(Exception e){Say(e.Message,true);}};return b;}
    private SpinBox N(Control p,float x,float y,float w,double min,double max,double value,double step,Action<double>? changed=null){var n=At(new SpinBox{MinValue=min,MaxValue=max,Step=step,Value=value},p,x,y,w,32);n.ValueChanged+=v=>{if(!loading&&!busy)changed?.Invoke(v);};return n;}
    private CheckBox C(Control p,string text,float x,float y,float w,Action<bool> changed){var c=At(new CheckBox{Text=text},p,x,y,w,32);c.AddThemeFontSizeOverride("font_size",14);c.Toggled+=v=>{if(!loading&&!busy)changed(v);};return c;}
    private Control P(float x, float y, float width, float height, IAPunkTile tile = IAPunkTile.Tool)
    {
        var panel = At(new Panel { MouseFilter = MouseFilterEnum.Ignore }, this, x, y, width, height);
        panel.AddThemeStyleboxOverride("panel", IAPunkWorkshopTheme.Frame(tile, 0, 0, height <= 90));
        return panel;
    }
    private Control Strip(float x,float y,float w,float h){var sc=At(new ScrollContainer{HorizontalScrollMode=ScrollContainer.ScrollMode.Auto,VerticalScrollMode=ScrollContainer.ScrollMode.Disabled},this,x,y,w,h);var row=new HBoxContainer();row.AddThemeConstantOverride("separation",6);sc.AddChild(row);return row;}
    private void Say(string text,bool error=false){message.Text=text;message.TooltipText=text;message.AddThemeColorOverride("font_color",new Color(error?"ef9c91":"d0c29f"));}
    private sealed record SequenceHistoryEntry(string Label,string SelectedJson,string SettingsJson,string? ResultJson,string ManifestPath,int Slot,int Cursor,bool TransformDirty);
    private readonly Stack<SequenceHistoryEntry> sequenceUndo=new();
    private Button? undoSequenceTopBtn,undoSequenceExportBtn,useOriginalSizeBtn;
    private Label? sequenceSizeSummary;
    private OptionButton? sizePresetDropdown;

    private void PushSequenceUndo(string label){
        if(session is null||loading)return;
        var entry=new SequenceHistoryEntry(label,Selected.ToJsonString(),Settings.ToJsonString(),result?.ToJsonString(),manifestPath,slot,cursor,transformDirty);
        if(sequenceUndo.TryPeek(out var top)&&top.SelectedJson==entry.SelectedJson&&top.SettingsJson==entry.SettingsJson&&top.ResultJson==entry.ResultJson&&top.ManifestPath==entry.ManifestPath)return;
        sequenceUndo.Push(entry);
        UpdateSequenceUiStatus();
    }
    private void UndoSequenceAction(){
        if(session is null||busy||sequenceUndo.Count==0)return;
        playSource=playOutput=false;
        var entry=sequenceUndo.Pop();
        string prevEngine=Settings["sprite_engine"]?.ToJsonString()??"";
        session["selected"]=JsonNode.Parse(entry.SelectedJson)!.AsArray();
        session["settings"]=JsonNode.Parse(entry.SettingsJson)!.AsObject();
        string nextEngine=Settings["sprite_engine"]?.ToJsonString()??"";
        if(prevEngine!=nextEngine)maskSessionGeneration++;
        result=string.IsNullOrEmpty(entry.ResultJson)?null:JsonNode.Parse(entry.ResultJson)!.AsObject();
        manifestPath=entry.ManifestPath;
        slot=Math.Clamp(entry.Slot,0,Math.Max(0,Selected.Count-1));
        cursor=Math.Clamp(entry.Cursor,0,Math.Max(0,Frames.Count-1));
        transformDirty=entry.TransformDirty;
        apply.Disabled=result is null||transformDirty;
        RememberMasks();LoadSettings();ShowSource();FillChosen();ShowOutput();UpdateSequenceUiStatus();
        Say($"Ação desfeita ({entry.Label}) · estado anterior restaurado.");
    }
    private void UseOriginalResolution(){
        if(session is null||busy)return;
        var src=session["source"]!;
        int sw=Math.Clamp(src["width"]!.GetValue<int>(),8,4096),sh=Math.Clamp(src["height"]!.GetValue<int>(),8,4096);
        loading=true;width.Value=sw;height.Value=sh;loading=false;
        Set("output_size",new JsonArray(sw,sh));
        Say($"Resolução de saída ajustada para o original da mídia: {sw} × {sh} px.");
    }
    private void UpdateSequenceUiStatus(){
        bool canUndo=session is not null&&!busy&&sequenceUndo.Count>0;
        string? topLabel=sequenceUndo.TryPeek(out var top)?top.Label:null;
        if(undoSequenceTopBtn is not null){
            undoSequenceTopBtn.Disabled=!canUndo;
            undoSequenceTopBtn.Text=canUndo?$"↩ Voltar ({sequenceUndo.Count})":"↩ Voltar";
            undoSequenceTopBtn.TooltipText=canUndo?$"Desfazer: {topLabel}":"Nenhuma ação recente para desfazer.";
        }
        if(undoSequenceExportBtn is not null){
            undoSequenceExportBtn.Disabled=!canUndo;
            undoSequenceExportBtn.Text=canUndo?$"↩ Desfazer ({topLabel})":"↩ Voltar ação";
            undoSequenceExportBtn.TooltipText=undoSequenceTopBtn?.TooltipText??"";
        }
        if(useOriginalSizeBtn is not null)useOriginalSizeBtn.Disabled=session is null||busy;
        if(session is null){
            if(sequenceSizeSummary is not null)sequenceSizeSummary.Text="Abra uma imagem ou vídeo para ver a resolução.";
            return;
        }
        var src=session["source"]!;
        int sw=src["width"]!.GetValue<int>(),sh=src["height"]!.GetValue<int>();
        int ow=Settings["output_size"]![0]!.GetValue<int>(),oh=Settings["output_size"]![1]!.GetValue<int>();
        if(sequenceSizeSummary is not null){
            bool downscaled=(ow<sw||oh<sh)&&(ow<=256||oh<=256);
            sequenceSizeSummary.Text=downscaled
                ?$"⚠ Saída reduzida: {ow} × {oh} px (mídia: {sw} × {sh} px)"
                :$"Resolução de saída: {ow} × {oh} px (mídia: {sw} × {sh} px)";
            sequenceSizeSummary.AddThemeColorOverride("font_color",new Color(downscaled?"ffca61":"d0c29f"));
        }
        if(sizePresetDropdown is not null&&!loading){
            int[] presets=[512,768,1024,256,128,96,64];
            int idx=ow==Math.Clamp(sw,8,4096)&&oh==Math.Clamp(sh,8,4096)?0
                :ow==oh&&Array.IndexOf(presets,ow) is int p&&p>=0?p+1:8;
            sizePresetDropdown.Select(idx);
        }
    }
    private void Invalidate(){if(loading)return;result=null;manifestPath="";apply.Disabled=true;playOutput=false;output.SetFrame(null);Say("Configuração alterada · clique Preparar sprites para atualizar o resultado.");}
    private void Set(string name,JsonNode? value){if(session is null)return;PushSequenceUndo("Alterar "+name);Settings[name]=value;if(name is "segmentation" or "roi" or "key_color" or "tolerance" or "feather")preparedMasks.Clear();Invalidate();UpdateSequenceUiStatus();}
    private void Pixel(string name,JsonNode? value){if(session is null)return;PushSequenceUndo("Alterar pixel art");Settings["pixel"]![name]=value;Invalidate();}
    private void LockControls(bool locked){
        IEnumerable<Node> Walk(Node n){yield return n;foreach(var c in n.GetChildren())foreach(var child in Walk(c))yield return child;}
        foreach(var n in Walk(this)){if(n is Button b&&b.Text!="×")b.Disabled=locked;if(n is SpinBox spin)spin.Editable=!locked;if(n is LineEdit line)line.Editable=!locked;}
        seek.Editable=!locked;chosenSeek.Editable=!locked;source.MouseFilter=locked?MouseFilterEnum.Ignore:MouseFilterEnum.Stop;
        if(!locked){apply.Disabled=result is null||transformDirty;UpdateSequenceUiStatus();}
    }
    private async Task Run(JsonObject request,Action<JsonObject> done){if(busy)return;if(SequenceLocked){Say("Cancele ou aguarde a remoção de fundo antes de alterar a sessão.",true);return;}busy=true;LockControls(true);playSource=playOutput=false;Say("Processando localmente…");
        try{var r=await VideoSpriteBackend.Run(ProjectRoot,request,p=>{if(!disposed)Callable.From(()=>{if(!disposed)Say(p);}).CallDeferred();},cancellation.Token);if(disposed)return;done(r);}
        catch(OperationCanceledException){ }
        catch(Exception e){if(!disposed)Say(e.Message,true);}
        finally{busy=false;if(!disposed)LockControls(false);}
    }
    private JsonObject Request(string op)=>new(){["op"]=op,["session"]=sessionPath,["settings"]=Settings.DeepClone(),["selected"]=Selected.DeepClone(),["editor"]=session?["editor"]?.DeepClone()??new JsonObject()};
    public override void _Ready(){Theme=IAPunkWorkshopTheme.Shared;SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);MouseFilter=MouseFilterEnum.Stop;
        GetWindow().FilesDropped+=OnFilesDropped;
        IAPunkWorkshopTheme.Backdrop(this);
        P(16, 9, 1648, 80, IAPunkTile.Player);
        At(IAPunkWorkshopTheme.Decal(new Vector2(42, 49)), this, 35, 23, 42, 49);
        IAPunkWorkshopTheme.Heading(L(this,"VIDEO TO SPRITE STUDIO",93,16,680,43,35));
        target=L(this,"DESTINO · "+TargetCaption,95,58,722,23,14);target.AddThemeColorOverride("font_color",Gold);

        P(16, 423, 1042, 260);
        P(16, 684, 1042, 201, IAPunkTile.Player);
        P(1051, 88, 615, 667, IAPunkTile.Rival);
        P(1051, 757, 615, 128, IAPunkTile.Clash);
        P(16, 893, 1650, 43);

        var openSingle=B(this,"Abrir imagem (PNG/JPG/WEBP)",400,25,232,ChooseImage);openSingle.Name="OpenSingleImage";IAPunkWorkshopTheme.Emphasize(openSingle,IAPunkTile.Player);
        var appendBtn=B(this,"+ Adicionar imagem à sessão",400,60,232,ChooseAppendImages);appendBtn.Name="AppendSessionImages";
        IAPunkWorkshopTheme.Emphasize(B(this,"Importar vídeo/GIF",850,25,210,()=>Choose(false)));B(this,"Sequência PNG",1070,25,175,()=>Choose(true));B(this,"Abrir sessão",1255,25,150,OpenSession);B(this,"Salvar sessão",1415,25,150,SaveSession);B(this,"×",1600,25,45,()=>{cancellation.Cancel();Closed?.Invoke();QueueFree();});
        var sp=P(16,96,596,323,IAPunkTile.Tool);source=At(new VideoSpriteCanvas{Name="OriginalPreview"},sp,17,36,562,272);IAPunkWorkshopTheme.Caption(L(sp,"ORIGINAL · REGIÃO / MÁSCARA / ORIGEM",24,7,355,27,17));
        var rp=P(622,96,425,323,IAPunkTile.Clash);output=At(new VideoSpriteCanvas{Name="ResultPreview"},rp,17,36,391,272);resultTitle=IAPunkWorkshopTheme.Caption(L(rp,"RESULTADO · TRANSPARÊNCIA REAL",24,7,366,27,17));
        source.RegionChanged+=r=>{if(session is null||busy)return;Set("roi",new JsonArray((int)r.Position.X,(int)r.Position.Y,(int)r.Size.X,(int)r.Size.Y));};
        output.Tool="move";output.ContentDragged+=d=>ShiftTransform(d.X,d.Y);
        source.AnchorChanged+=p=>{if(session is null||busy)return;Settings["anchors"]![cursor.ToString()]=new JsonArray(p.X,p.Y);Invalidate();};
        source.MaskChanged+=image=>{if(session is null||busy)return;var folder=Path.Combine(Path.GetDirectoryName(sessionPath)!,"manual-masks");Directory.CreateDirectory(folder);string file=Path.Combine(folder,$"frame-{cursor}-{Guid.NewGuid():N}.png");image.SavePng(file);Settings["mask_overrides"]![cursor.ToString()]=file;Invalidate();};
        metadata=L(this,"Arraste uma imagem (PNG/JPG/WEBP), vídeo/GIF ou sequência, ou use Abrir.",38,443,995,22,14);
        seek=At(new HSlider{Step=1,MinValue=0,MaxValue=1},this,39,466,997,22);seek.ValueChanged+=v=>{if(!loading&&session is not null){playSource=playOutput=false;cursor=(int)v;ShowSource();}};
        B(this,"▶",30,494,45,()=>{if(session is not null){playSource=true;playOutput=false;elapsed=0;}});B(this,"Ⅱ",80,494,45,()=>playSource=false);B(this,"■",130,494,45,()=>{playSource=false;cursor=0;ShowSource();});
        B(this,"◀ frame",185,494,95,()=>Step(-1));B(this,"frame ▶",290,494,95,()=>Step(1));frameText=L(this,"",400,495,185,30,13);
        L(this,"Trecho",595,495,60);rangeStart=N(this,658,494,105,1,1,1,1,v=>Set("range_start",(int)v-1));rangeEnd=N(this,775,494,105,1,1,1,1,v=>Set("range_end",(int)v-1));
        B(this,"Adicionar trecho",892,494,153,AddRange);
        sourceStrip=Strip(30,540,1015,103);sourceStrip.Name="SourceFrameStrip";B(this,"← Página",30,650,100,()=>GoPage(-1),28);B(this,"Página →",140,650,100,()=>GoPage(1),28);
        B(this,"+ Adicionar frame",250,650,164,AddCurrent,28);B(this,"Remover",424,650,104,RemoveCurrent,28);B(this,"← Ordem",538,650,95,()=>Move(-1),28);B(this,"Ordem →",643,650,95,()=>Move(1),28);
        B(this,"Marcar impacto",748,650,150,()=>{if(session is not null&&Selected.Count>0){Set("impact_index",slot);FillChosen();}},28);B(this,"Sem impacto",908,650,137,()=>{Set("impact_index",-1);FillChosen();},28);
        IAPunkWorkshopTheme.Caption(L(this,"SUA SEQUÊNCIA · ARRASTE OU REORDENE",35,685,305,27,17));
        B(this,"Recorte · IA",345,686,205,OpenSpriteEngine,25).Name="OpenSpriteEngine";
        B(this,"Duplicar frame",560,686,190,DuplicateCurrent,25).Name="DuplicateChosenFrame";
        B(this,"Substituir pelo frame atual",760,686,285,ReplaceCurrent,25);
        chosenStrip=Strip(30,717,1015,100);chosenStrip.Name="ChosenFrameStrip";
        SetupChosenTimeline();
        B(this,"▶ Resultado",30,841,145,()=>{if(session is not null&&Selected.Count>0){playOutput=true;playSource=false;elapsed=0;slot=0;ShowOutput();}});B(this,"Ⅱ",185,841,40,()=>playOutput=false);
        L(this,"ms/frame",236,843,90);frameDuration=N(this,330,841,110,1,60000,120,1,v=>{if(session is not null&&slot<Selected.Count){playOutput=false;Selected[slot]!["duration_ms"]=(int)v;Invalidate();}});
        L(this,"FPS",454,843,45);fps=N(this,501,841,100,1,240,12,1);B(this,"Aplicar FPS",613,841,125,()=>{if(session is null)return;PushSequenceUndo("Aplicar FPS");foreach(var f in Selected)f!["duration_ms"]=(int)Math.Round(1000/fps.Value);Invalidate();LoadDuration();});
        onion=C(this,"Onion skin",753,841,133,v=>{output.Onion=v;output.QueueRedraw();});L(this,"Zoom",897,843,50);N(this,951,841,94,.5,8,1,.5,v=>{output.Zoom=(float)v;output.QueueRedraw();});
        frameDuration.Name="SequenceFrameDuration";BuildSettings();message=L(this,"Pronto · processamento local, sem serviços pagos.",36,899,1600,30,14);
        BuildContextualWorkbench();
        apply.Visible=AllowApplyToAnimation;
        if(!AllowApplyToAnimation&&FindChild("CloseWorkbench",true,false) is Button back)
        {
            back.Text="Voltar";
            back.TooltipText="Voltar à tela anterior.";
        }
        _=LoadInitialStudioAsync();
    }
    private void BuildSettings(){var tabs=studioTabs=At(new TabContainer{Name="StudioSettingsTabs"},this,1065,101,585,644);tabs.AddThemeFontSizeOverride("font_size",14);
        BuildTransformTab(tabs);BuildGhostTab(tabs);var cut=BuildInlineCropTab(tabs);var geometry=new Control{Name="Canvas · pixel"};tabs.AddChild(geometry);var notes=new Control{Name="Revisão"};tabs.AddChild(notes);
        L(cut,"SELEÇÃO AUTOMÁTICA",16,18,540,30,18).AddThemeColorOverride("font_color",Gold);
        L(cut,"Sprites desejados",16,59,190);want=N(cut,212,56,113,1,10000,8,1);
        B(cut,"Por movimento",16,103,245,()=>AutoSelect(false));B(cut,"Por IA + movimento",273,103,277,()=>AutoSelect(true));
        L(cut,"IA: silhuetas locais. Não reconhece anatomia nem impactos.",16,145,540,38,12);
        L(cut,"FUNDO E PERSONAGEM",16,194,540,30,18).AddThemeColorOverride("font_color",Gold);
        segmentation=At(new OptionButton(),cut,16,233,534,36);foreach(string name in new[]{"IA local · U²-Net","Chroma key · cor sólida","Preservar alpha original","GrabCut · região do sujeito"})segmentation.AddItem(name);
        segmentation.ItemSelected+=i=>{if(!loading&&!busy)Set("segmentation",new[]{"u2net","chroma","alpha","grabcut"}[(int)i]);};
        L(cut,"Cor do fundo",16,284,160);key=At(new ColorPickerButton{Color=new Color("00ff00")},cut,178,282,80,32);key.ColorChanged+=c=>{if(!loading&&!busy)Set("key_color","#"+c.ToHtml(false));};
        L(cut,"Tolerância",281,284,130);tolerance=N(cut,422,282,128,0,440,55,1,v=>Set("tolerance",v));
        L(cut,"Borda suave",16,327,160);feather=N(cut,178,325,128,1,100,12,1,v=>Set("feather",v));
        B(cut,"Limpar região",326,325,224,()=>{Set("roi",null);source.Region=null;source.QueueRedraw();});
        tool=At(new OptionButton(),cut,16,378,534,36);foreach(string name in new[]{"Visualizar","Selecionar personagem · arraste uma região","Marcar origem/pés · clique por frame","Pincel · apagar fundo","Pincel · restaurar pixels"})tool.AddItem(name);
        tool.ItemSelected+=i=>{source.Tool=new[]{"view","roi","anchor","erase","restore"}[(int)i];};
        L(cut,"Raio do pincel (px da origem)",16,427,330);N(cut,386,424,164,1,150,10,1,v=>source.BrushRadius=(float)v);
        maskVisible=C(cut,"Mostrar máscara",16,470,230,v=>{source.ShowMask=v;source.QueueRedraw();});
        B(cut,"Limpar correção do frame",265,470,285,()=>{if(session is null)return;Settings["mask_overrides"]!.AsObject().Remove(cursor.ToString());Settings["anchors"]!.AsObject().Remove(cursor.ToString());Invalidate();ShowSource();});
        suppressKey=C(cut,"Suprimir cor do fundo (altera cores semelhantes)",16,513,534,v=>Set("despill",v));
        var note=L(cut,"Gere os sprites para revisar a máscara. Arraste uma região que contenha apenas o personagem desejado. Pincel e origem corrigem o frame atual.",16,553,534,52,12);note.AutowrapMode=TextServer.AutowrapMode.WordSmart;
        L(geometry,"CANVAS UNIFORME",16,18,530,30,18).AddThemeColorOverride("font_color",Gold);
        var sizes=sizePresetDropdown=At(new OptionButton(),geometry,16,61,210,33);foreach(string s in new[]{"Original (da mídia)","512 × 512","768 × 768","1024 × 1024","256 × 256","128 × 128","96 × 96","64 × 64","Personalizado"})sizes.AddItem(s);sizes.Select(0);sizes.ItemSelected+=i=>{int idx=(int)i;if(idx==0)UseOriginalResolution();else if(idx<=7){int n=new[]{512,768,1024,256,128,96,64}[idx-1];loading=true;width.Value=height.Value=n;loading=false;Set("output_size",new JsonArray(n,n));}};
        width=N(geometry,239,61,140,8,4096,512,1,_=>SizeChanged());height=N(geometry,395,61,155,8,4096,512,1,_=>SizeChanged());
        alignment=At(new OptionButton(),geometry,16,113,534,34);alignment.AddItem("A · Animação no lugar (estabilizar X)");alignment.AddItem("B · Preservar deslocamento");alignment.ItemSelected+=i=>{if(!loading&&!busy)Set("mode",(int)i==0?"in_place":"preserve");};
        lockY=C(geometry,"Alinhar também Y (pode remover saltos)",16,156,534,v=>Set("lock_y",v));
        L(geometry,"Origem X / Y (0–1)",16,206,240);originX=N(geometry,264,203,132,.01,.99,.5,.01,_=>OriginChanged());originY=N(geometry,410,203,140,.01,.99,.85,.01,_=>OriginChanged());
        L(geometry,"Escala × encaixe",16,253,240);scale=N(geometry,264,250,132,.05,1,1,.05,v=>Set("scale",v));L(geometry,"Margem",410,253,75);padding=N(geometry,485,250,65,0,200,4,1,v=>Set("padding",(int)v));
        pixel=C(geometry,"Converter para pixel art",16,310,530,v=>Pixel("enabled",v));
        L(geometry,"Largura lógica",16,357,210);logic=N(geometry,236,354,130,8,4096,64,1,v=>Pixel("logical_width",(int)v));L(geometry,"Cores",382,357,65);colors=N(geometry,450,354,100,2,255,24,1,v=>Pixel("colors",(int)v));
        dither=C(geometry,"Dithering",16,401,240,v=>Pixel("dither",v));outline=C(geometry,"Contorno de 1 pixel",269,401,280,v=>Pixel("outline",v));
        L(geometry,"Paleta HEX opcional · cores separadas por vírgula",16,447,534,28,13);
        palette=At(new LineEdit{PlaceholderText="#14141c, #933c48, #d7b58b"},geometry,16,480,534,35);palette.TextChanged+=v=>{if(!loading&&!busy)Pixel("palette",new JsonArray(v.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Select(x=>(JsonNode?)JsonValue.Create(x)).ToArray()));};
        B(geometry,"Usar origem X do frame anterior",16,520,534,MatchPreviousX,28);
        var txt=L(geometry,"Uma escala e uma paleta para toda a sequência. A origem pode ser corrigida por frame, sem esticar o personagem.",16,553,534,43,13);txt.AutowrapMode=TextServer.AutowrapMode.WordSmart;
        review=At(new TextEdit{Editable=false,WrapMode=TextEdit.LineWrappingMode.Boundary,Text="Os avisos de segmentação, escala e consistência temporal aparecerão aqui. São sinais para revisão, não garantias de qualidade."},notes,14,16,540,580);review.AddThemeFontSizeOverride("font_size",14);
        IAPunkWorkshopTheme.Emphasize(B(this,"PREPARAR SPRITES",1065,765,285,Prepare,44));IAPunkWorkshopTheme.Emphasize(B(this,"SALVAR ANIMAÇÃO PRONTA",1362,765,288,SaveReady,44),IAPunkTile.Player);B(this,"Exportar PNG / sheet / GIF / Godot",1065,822,285,ExportInteractive,45);apply=B(this,"APLICAR À ANIMAÇÃO",1362,822,288,()=>{if(result is not null&&manifestPath.Length>0){Applied?.Invoke(manifestPath);Closed?.Invoke();QueueFree();}},45);IAPunkWorkshopTheme.Emphasize(apply,IAPunkTile.Player);apply.Disabled=true;
        BuildPoseRigTab(tabs);
        tabs.TabChanged+=_=>{RefreshPoseRigTab();inlineEngine?.Activate(CropActive);output.ShowMask=false;if(session is not null)ShowOutput();};
    }
    private void SizeChanged(){if(session is not null&&!loading)Set("output_size",new JsonArray((int)width.Value,(int)height.Value));}
    private void OriginChanged(){if(session is not null&&!loading)Set("origin",new JsonArray(originX.Value,originY.Value));}
    private void ChooseImage(){NativeFilePicker.Open(this,FileDialog.FileModeEnum.OpenFile,"Abrir imagem para manipular e extrair sprites",["*.png,*.jpg,*.jpeg,*.webp,*.bmp ; Imagens (PNG, JPG, WEBP, BMP)"],files=>_=Import(files,singleImage:true));}
    private void ChooseAppendImages(){NativeFilePicker.Open(this,FileDialog.FileModeEnum.OpenFiles,"Adicionar imagem(ns) à sessão para comparar ou remover fundo",["*.png,*.jpg,*.jpeg,*.webp,*.bmp ; Imagens (PNG, JPG, WEBP, BMP)"],files=>{Array.Sort(files,StringComparer.OrdinalIgnoreCase);_=AppendImages(files);});}
    private async Task AppendImages(string[] files){
        if(files.Length==0)return;
        if(session is null){await Import(files,singleImage:files.Length==1);return;}
        if(inlineEngine is not null)await inlineEngine.FlushAsync();
        PushSequenceUndo("Adicionar imagem");
        var req=Request("append-images");
        req["sources"]=new JsonArray(files.Select(f=>(JsonNode?)JsonValue.Create(f)).ToArray());
        bool appended=false;
        await Run(req,r=>{
            appended=true;
            session=r["data"]!.AsObject();
            var added=r["added_indices"]!.AsArray().Select(n=>n!.GetValue<int>()).ToArray();
            foreach(int idx in added)Selected.Add(new JsonObject{["source_index"]=idx,["instance_id"]=Guid.NewGuid().ToString("N"),["duration_ms"]=100});
            if(added.Length>0){cursor=added[^1];slot=Selected.Count-1;}
            sourcePage=-1;output.SetFrame(null);result=null;manifestPath="";apply.Disabled=true;
            LoadSettings();ShowSource();FillChosen();
            Say(added.Length==1?$"Imagem adicionada (frame {Selected.Count}) · remova o fundo ou compare em Comparar / Manequim.":$"{added.Length} imagens adicionadas à sessão.");
        });
        if(!disposed&&appended)SyncContextualWorkbench();
    }
    private void Choose(bool sequence){NativeFilePicker.Open(this,sequence?FileDialog.FileModeEnum.OpenFiles:FileDialog.FileModeEnum.OpenFile,sequence?"Selecionar sequência de imagens (ordem dos arquivos)":"Importar animação de vídeo/GIF",sequence?["*.png,*.jpg,*.jpeg,*.webp,*.bmp ; Sequência de imagens"]:["*.mp4,*.gif,*.avi,*.webm ; Vídeos e GIFs"],files=>_=Import(files,singleImage:sequence&&files.Length==1));}
    private void OnFilesDropped(string[] files){
        if(busy){Say("Aguarde o processamento antes de importar outro arquivo.",true);return;}
        if(files.Length==0)return;
        bool images=files.All(f=>File.Exists(f)&&ImageExtensions.Contains(Path.GetExtension(f),StringComparer.OrdinalIgnoreCase));
        bool video=files.Length==1&&File.Exists(files[0])&&new[]{".mp4",".gif",".avi",".webm"}.Contains(Path.GetExtension(files[0]),StringComparer.OrdinalIgnoreCase);
        if(!images&&!video){Say("Solte uma imagem (PNG, JPG, WEBP, BMP), uma sequência de imagens ou um vídeo/GIF.",true);return;}
        if(images)Array.Sort(files,StringComparer.OrdinalIgnoreCase);
        NativeFilePicker.RememberPath(files[0]);
        _=Import(files,singleImage:images&&files.Length==1);
    }
    private async Task Import(string[] files,bool singleImage=false){
        bool imported=false;
        await Run(new JsonObject{["op"]="import",["sources"]=new JsonArray(files.Select(f=>(JsonNode?)JsonValue.Create(f)).ToArray())},r=>{
            imported=true;
            sessionPath=r["session"]!.GetValue<string>();session=r["data"]!.AsObject();maskSessionGeneration++;sequenceUndo.Clear();ResetGhostHistory();cursor=slot=0;sourcePage=-1;preparedMasks.Clear();output.SetFrame(null);result=null;manifestPath="";apply.Disabled=true;
            if(singleImage&&Frames.Count==1){
                Selected.Clear();
                Selected.Add(new JsonObject{["source_index"]=0,["instance_id"]=Guid.NewGuid().ToString("N"),["duration_ms"]=100});
            }
            LoadSettings();ShowSource();FillChosen();
            Say(singleImage&&Frames.Count==1?"Imagem carregada no manipulador · use SAM 3.1 ou mude para Fundo para recortar o fundo.":"Importado · selecione o trecho e escolha os frames.");
        });
        if(!disposed&&imported&&singleImage&&session is not null&&Frames.Count==1&&Selected.Count>0&&poseRig is not null){
            poseRig.LoadSingleImageIntoWorkspace();
            SyncContextualWorkbench();
        }
    }
    private void OpenSession(){var sessionsDir=Path.Combine(ProjectRoot,"PrivateReview","VideoSpriteSessions");NativeFilePicker.Open(this,FileDialog.FileModeEnum.OpenFile,"Abrir sessão salva",["*.json ; Sessão do Studio"],files=>_=LoadSessionAsync(files[0]),scope:"session",fallbackDir:sessionsDir);}
    public Task LoadSessionAsync(string file)=>Run(new JsonObject{["op"]="load",["session"]=file},r=>{sessionPath=file;session=r["data"]!.AsObject();maskSessionGeneration++;sequenceUndo.Clear();ResetGhostHistory();result=r["result"] as JsonObject;manifestPath=r["manifest"]?.GetValue<string>()??"";apply.Disabled=result is null;cursor=slot=0;sourcePage=-1;RememberMasks();output.SetFrame(null);LoadSettings();ShowSource();FillChosen();ShowOutput();if(result is not null)review.Text=string.Join("\n\n",result["warnings"]!.AsArray().Select(x=>x!.GetValue<string>()));Say(result is not null&&result["frames"]!.AsArray().Any(f=>f?["base_file"] is null)?"Render antigo: prepare novamente antes de editar; pixels já cortados podem não ser recuperáveis.":"Sessão reaberta.");if(OS.GetCmdlineUserArgs().Contains("--afterimage-demo")){ghostTabHost.CurrentTab=1;SelectChosen(Math.Min(10,Selected.Count-1));editGhost.ButtonPressed=true;}if(OS.GetCmdlineUserArgs().Contains("--afterimage-audit"))Callable.From(()=>{_=AuditGhosting();}).CallDeferred();if(OS.GetCmdlineUserArgs().Contains("--sprite-duplicate-audit"))Callable.From(()=>{_=AuditDuplicate();}).CallDeferred();if(OS.GetCmdlineUserArgs().Contains("--result-transform-audit"))Callable.From(()=>{_=AuditResultTransform();}).CallDeferred();if(OS.GetCmdlineUserArgs().Contains("--sprite-timeline-audit"))Callable.From(()=>{_=AuditTimeline();}).CallDeferred();});
    private void RememberMasks(){preparedMasks.Clear();if(result is null)return;for(int i=0;i<result["frames"]!.AsArray().Count;i++)preparedMasks[result["frames"]![i]!["source_index"]!.GetValue<int>()]=result["masks"]![i]!.GetValue<string>();}
    private async void SaveSession(){if(session is null||SequenceLocked)return;try{if(inlineEngine is not null)await inlineEngine.FlushAsync();if(transformDirty){_=PrepareThen(SaveSession);return;}await Run(Request("save"),r=>Say("Sessão salva com histórico · "+sessionPath));}catch(Exception error){Say(error.Message,true);}}
    private void LoadSettings(){if(session is null)return;loading=true;var st=Settings;lockAspect.ButtonPressed=session["editor"]?["lock_aspect"]?.GetValue<bool>()??true;var src=session["source"]!;seek.MaxValue=Frames.Count-1;rangeStart.MaxValue=rangeEnd.MaxValue=Frames.Count;rangeStart.Value=st["range_start"]!.GetValue<int>()+1;rangeEnd.Value=st["range_end"]!.GetValue<int>()+1;want.MaxValue=Frames.Count;want.Value=Math.Min(8,Frames.Count);
        metadata.Text=$"{src["width"]} × {src["height"]}  ·  {src["fps"]!.GetValue<double>():0.###} FPS  ·  {src["duration_ms"]!.GetValue<double>()/1000:0.###} s  ·  {Frames.Count} frames  ·  {src["timing"]}";
        segmentation.Select(Array.IndexOf(new[]{"u2net","chroma","alpha","grabcut"},st["segmentation"]!.GetValue<string>()));key.Color=new Color(st["key_color"]!.GetValue<string>());suppressKey.ButtonPressed=st["despill"]?.GetValue<bool>()??false;tolerance.Value=st["tolerance"]!.GetValue<double>();feather.Value=st["feather"]!.GetValue<double>();width.Value=st["output_size"]![0]!.GetValue<int>();height.Value=st["output_size"]![1]!.GetValue<int>();originX.Value=st["origin"]![0]!.GetValue<double>();originY.Value=st["origin"]![1]!.GetValue<double>();alignment.Select(st["mode"]!.GetValue<string>()=="in_place"?0:1);lockY.ButtonPressed=st["lock_y"]!.GetValue<bool>();scale.Value=st["scale"]!.GetValue<double>();padding.Value=st["padding"]!.GetValue<int>();var px=st["pixel"]!;pixel.ButtonPressed=px["enabled"]!.GetValue<bool>();logic.Value=px["logical_width"]!.GetValue<int>();colors.Value=px["colors"]!.GetValue<int>();dither.ButtonPressed=px["dither"]!.GetValue<bool>();outline.ButtonPressed=px["outline"]!.GetValue<bool>();palette.Text=string.Join(", ",px["palette"]!.AsArray().Select(x=>x!.GetValue<string>()));loading=false;
        UpdateSequenceUiStatus();
    }
    private Texture2D? Tex(string file){if(thumbs.TryGetValue(file,out var t))return t;if(!File.Exists(file))return null;if(thumbs.Count>500)thumbs.Clear();var im=Image.LoadFromFile(file);return thumbs[file]=ImageTexture.CreateFromImage(im);}
    private void Empty(Control p){foreach(var c in p.GetChildren()){p.RemoveChild(c);c.QueueFree();}}
    private Button Thumbnail(Control row,string file,string caption,Action clicked,bool marked=false){var box=new VBoxContainer{CustomMinimumSize=new Vector2(88,0)};row.AddChild(box);var b=new SpriteTimelineButton{CustomMinimumSize=new Vector2(88,69),TooltipText=caption,MouseDefaultCursorShape=CursorShape.PointingHand};box.AddChild(b);if(marked)b.AddThemeStyleboxOverride("normal",new StyleBoxFlat{BgColor=new Color("562325"),BorderColor=Gold,BorderWidthBottom=2});var img=At(new TextureRect{Texture=Tex(file),ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered,MouseFilter=MouseFilterEnum.Ignore},b,4,4,80,61);box.AddChild(new Label{Text=caption,HorizontalAlignment=HorizontalAlignment.Center});b.Pressed+=()=>{if(!busy){playSource=playOutput=false;clicked();}};return b;}
    private void FillSource(){if(session is null)return;Empty(sourceStrip);sourcePage=cursor/24;for(int i=sourcePage*24;i<Math.Min(Frames.Count,(sourcePage+1)*24);i++){int index=i;Thumbnail(sourceStrip,Frames[i]!["thumbnail"]!.GetValue<string>(),$"{i+1} · {Frames[i]!["pts_ms"]!.GetValue<double>()/1000:0.00}s",()=>{cursor=index;ShowSource();},i==cursor);ConfigureDrag((SpriteTimelineButton)sourceStrip.GetChild(i-sourcePage*24).GetChild(0),false,index);}}
    private void ShowSource(){if(session is null)return;cursor=Math.Clamp(cursor,0,Frames.Count-1);loading=true;seek.Value=cursor;loading=false;string? mask=Settings["mask_overrides"]?[cursor.ToString()]?.GetValue<string>();if(mask is null&&preparedMasks.TryGetValue(cursor,out var cachedMask))mask=cachedMask;source.SetFrame(Frames[cursor]!["file"]!.GetValue<string>(),mask);if(Settings["roi"] is JsonArray roi)source.Region=new Rect2(roi[0]!.GetValue<float>(),roi[1]!.GetValue<float>(),roi[2]!.GetValue<float>(),roi[3]!.GetValue<float>());else source.Region=null;if(Settings["anchors"]?[cursor.ToString()] is JsonArray a)source.Pivot=new Vector2(a[0]!.GetValue<float>(),a[1]!.GetValue<float>());else source.Pivot=null;frameText.Text=$"Frame {cursor+1}/{Frames.Count}";if(sourcePage!=cursor/24)FillSource();}
    private void Step(int delta){playSource=playOutput=false;cursor+=delta;ShowSource();}
    private void GoPage(int d){if(session is null)return;cursor=Math.Clamp((cursor/24+d)*24,0,Frames.Count-1);ShowSource();}
    private void AddCurrent(){if(SequenceLocked){Say("Cancele o lote para editar a sequência.");return;}if(session is null)return;int existing=Selected.Select((f,i)=>(f,i)).Where(x=>x.f!["pose_rig"] is null&&x.f["source_index"]!.GetValue<int>()==cursor).Select(x=>x.i).DefaultIfEmpty(-1).First();if(existing>=0){slot=existing;FillChosen();return;}PushSequenceUndo("Adicionar frame");Selected.Add(new JsonObject{["source_index"]=cursor,["duration_ms"]=(int)Math.Max(1,Math.Round(Frames[cursor]!["duration_ms"]!.GetValue<double>()))});slot=Selected.Count-1;Invalidate();FillChosen();}
    private void AddRange(){if(SequenceLocked){Say("Cancele o lote para editar a sequência.");return;}if(session is null)return;int start=(int)rangeStart.Value-1,end=(int)rangeEnd.Value-1;if(end<start)throw new InvalidDataException("Trecho inválido.");PushSequenceUndo("Adicionar trecho");for(int i=start;i<=end;i++)if(!Selected.Any(f=>f!["pose_rig"] is null&&f["source_index"]!.GetValue<int>()==i))Selected.Add(new JsonObject{["source_index"]=i,["duration_ms"]=(int)Math.Max(1,Math.Round(Frames[i]!["duration_ms"]!.GetValue<double>()))});Invalidate();FillChosen();}
    private void ReplaceCurrent(){if(SequenceLocked){Say("Cancele o lote para editar a sequência.");return;}if(session is null||Selected.Count==0)return;PushSequenceUndo("Substituir frame");Selected[slot]!["source_index"]=cursor;Selected[slot]!.AsObject().Remove("pose_rig");Invalidate();FillChosen();Say("Frame selecionado substituído; duração e posição na sequência preservadas.");}
    private void RemoveCurrent(){if(SequenceLocked){Say("Cancele o lote para editar a sequência.");return;}if(session is null||Selected.Count==0)return;PushSequenceUndo("Remover frame");int impact=Settings["impact_index"]!.GetValue<int>();Selected.RemoveAt(slot);if(impact==slot)Settings["impact_index"]=-1;else if(impact>slot)Settings["impact_index"]=impact-1;slot=Math.Clamp(slot,0,Math.Max(0,Selected.Count-1));Invalidate();FillChosen();}
    private void Move(int step){if(SequenceLocked){Say("Cancele o lote para editar a sequência.");return;}if(session is null)return;int next=slot+step;if(next<0||next>=Selected.Count)return;PushSequenceUndo("Reordenar frame");int impact=Settings["impact_index"]!.GetValue<int>();var f=Selected[slot]!.DeepClone();Selected.RemoveAt(slot);Selected.Insert(next,f);if(impact==slot)Settings["impact_index"]=next;else if(impact==next)Settings["impact_index"]=slot;slot=next;Invalidate();FillChosen();}
    private void FillChosen(){EnsureSequenceInstances();SyncInlineSequence();Empty(chosenStrip);chosenButtons.Clear();if(session is null)return;for(int i=0;i<Selected.Count;i++){int position=i,index=Selected[i]!["source_index"]!.GetValue<int>();bool impact=Settings["impact_index"]!.GetValue<int>()==i;chosenButtons.Add(Thumbnail(chosenStrip,RigFrameFile(i)??Frames[index]!["thumbnail"]!.GetValue<string>(),$"{i+1} ← {index+1}"+RigFrameCaption(i)+(impact?" ⚡":""),()=>{slot=position;cursor=index;ShowSource();LoadDuration();ShowOutput();HighlightChosen();poseRig?.SyncSelectedInstance();},impact));ConfigureDrag((SpriteTimelineButton)chosenButtons[^1],true,position);var marker=new CheckBox{Text="",ButtonPressed=Selected[position]?["marked"]?.GetValue<bool>()==true,Position=new Vector2(56,0),Size=new Vector2(32,32),CustomMinimumSize=new Vector2(32,32),TooltipText="Marcar frame para edição em lote"};chosenButtons[^1].AddChild(marker);marker.Toggled+=v=>{if(session is null||position>=Selected.Count)return;if(SequenceLocked){marker.SetPressedNoSignal(Selected[position]?["marked"]?.GetValue<bool>()==true);return;}Selected[position]!["marked"]=v;UpdateAffected();SyncInlineSequence();};}AddTimelineEnd();LoadDuration();HighlightChosen();UpdateMaskBadges();ShowOutput();}
    private void HighlightChosen(){SyncChosenSeek();for(int i=0;i<chosenButtons.Count;i++)chosenButtons[i].SelfModulate=i==slot?new Color("f0cb7e"):Colors.White;}
    private void LoadDuration(){if(session is null||Selected.Count==0)return;slot=Math.Clamp(slot,0,Selected.Count-1);loading=true;frameDuration.Value=Selected[slot]!["duration_ms"]!.GetValue<int>();loading=false;}
    private void AutoSelect(bool ai)=>_=AnalyzeAsync(ai);
    private Task AnalyzeAsync(bool ai){if(session is null)return Task.CompletedTask;PushSequenceUndo("Seleção automática");var r=Request("analyze");r["count"]=(int)want.Value;r["method"]=ai?"ai":"motion";return Run(r,res=>{session=res["data"]!.AsObject();result=null;manifestPath="";apply.Disabled=true;slot=0;FillChosen();review.Text=string.Join("\n\n",res["analysis"]!["notes"]!.AsArray().Select(n=>n!.GetValue<string>()));Say($"{Selected.Count} frames escolhidos · seleção editável.");});}
    private void Prepare()=>_=PrepareAsync();
    private async Task PrepareAsync(){if(session is null||SequenceLocked)return;if(inlineEngine is not null)await inlineEngine.FlushAsync();PushSequenceUndo("Preparar sprites");if(Selected.Count==0)AddCurrent();await Run(Request("process"),r=>{session=r["data"]!.AsObject();result=r["result"]!.AsObject();manifestPath=r["manifest"]!.GetValue<string>();transformDirty=false;undoTransforms.Clear();redoTransforms.Clear();apply.Disabled=false;RememberMasks();slot=Math.Clamp(slot,0,Math.Max(0,Selected.Count-1));ShowSource();ShowOutput();review.Text=string.Join("\n\n",result["warnings"]!.AsArray().Select(x=>x!.GetValue<string>()));Say($"{Selected.Count} sprites RGBA preparados · confira a máscara e os avisos antes de aplicar.");});}
    private void ShowOutput(){
        if(session is null||Selected.Count==0){output.SetFrame(null);SyncChosenSeek();return;}
        bool playing=playOutput;
        if(!playing)SyncInlineSequence();
        if(CropActive){
            LoadDuration();HighlightChosen();ShowInlineFallback();
            if(!playing)inlineEngine?.RequestPreview();
            if(playing&&source.IsVisibleInTree()){cursor=Selected[slot]!["source_index"]!.GetValue<int>();ShowSource();}
            return;
        }
        if(result is null){
            LoadDuration();HighlightChosen();int index=Selected[slot]!["source_index"]!.GetValue<int>();
            output.SetFrame(SourcePreviewFile(index));output.Previous=output.Next=null;output.Pivot=null;output.GhostLayers.Clear();
            bool rig=RigFrameFile(slot) is not null;
            RefreshTransform();resultTitle.Text=$"{(rig?"PRÉVIA DO RIG":"PRÉVIA ORIGINAL")} · {slot+1}/{Selected.Count} · frame {index+1}";
            if(playing&&source.IsVisibleInTree()){cursor=index;ShowSource();}
            return;
        }
        var fs=result["frames"]!.AsArray();slot=Math.Clamp(slot,0,fs.Count-1);LoadDuration();HighlightChosen();
        resultTitle.Text=$"RESULTADO · {slot+1}/{fs.Count} · {fs[slot]!["duration_ms"]} ms";
        if(playing&&source.IsVisibleInTree()){cursor=Selected[slot]!["source_index"]!.GetValue<int>();ShowSource();}
        string PreviewFile(int i)=>fs[i]!["base_file"]?.GetValue<string>()??fs[i]!["file"]!.GetValue<string>();
        output.SetFrame(PreviewFile(slot));
        output.Previous=output.Onion&&output.OnionPrevious&&slot>0?Tex(PreviewFile(slot-1)):null;
        output.Next=output.Onion&&output.OnionNext&&slot+1<fs.Count?Tex(PreviewFile(slot+1)):null;
        output.Pivot=new Vector2(result["origin"]![0]!.GetValue<float>()*result["sprite_size"]![0]!.GetValue<int>(),result["origin"]![1]!.GetValue<float>()*result["sprite_size"]![1]!.GetValue<int>());
        RefreshTransform();RefreshGhosts();output.QueueRedraw();
    }
    private void Export()=>ExportTo(null);
    private void ExportInteractive(){
        if(session is null||Selected.Count==0){Say("Abra e processe a sequência primeiro.",true);return;}
        if(result is null&&!transformDirty){Say("Prepare os sprites primeiro.",true);return;}
        NativeFilePicker.Open(this,FileDialog.FileModeEnum.OpenDir,"Escolher pasta para exportar sprites (PNG / sheet / GIF / Godot)",[],dirs=>{if(dirs.Length>0)ExportTo(dirs[0]);},scope:"export",size:new Vector2I(900,590));
    }
    private void ExportTo(string? destination){
        if(transformDirty){_=PrepareThen(()=>ExportTo(destination));return;}
        if(result is null){Say("Prepare os sprites primeiro.",true);return;}
        var req=new JsonObject{["op"]="export",["manifest"]=manifestPath};
        if(!string.IsNullOrWhiteSpace(destination)){req["destination"]=destination;req["allow_existing"]=true;}
        _=Run(req,r=>{lastExport=r.DeepClone().AsObject();review.Text="Exportado para:\n"+r["directory"]+"\n\nPNG RGBA, sprite sheet, GIF, SpriteFrames .tres e manifesto JSON.\n"+string.Join("\n",r["warnings"]!.AsArray().Select(x=>x!.GetValue<string>()));Say("Exportação concluída · "+r["directory"]);});
    }
    private void SaveReady(){if(transformDirty){_=PrepareThen(SaveReady);return;}if(result is null){Say("Prepare os sprites antes de salvar.",true);return;}_=Run(new JsonObject{["op"]="save-ready",["manifest"]=manifestPath,["name"]=TargetCaption},r=>Say("Animação salva na biblioteca: "+r["id"]));}
    public override void _Process(double delta){ScrollDragging(delta);if(session is null||busy||(!playSource&&!playOutput))return;elapsed+=delta;
        if(playSource){bool changed=false;for(int i=0;i<Frames.Count;i++){double sec=Math.Max(0.01,Frames[cursor]!["duration_ms"]!.GetValue<double>()/1000.0);if(elapsed<sec)break;elapsed-=sec;cursor=(cursor+1)%Frames.Count;changed=true;}if(changed)ShowSource();}
        if(playOutput&&Selected.Count>0){bool changed=false;for(int i=0;i<Selected.Count;i++){double sec=Math.Max(0.01,Selected[slot]!["duration_ms"]!.GetValue<double>()/1000.0);if(elapsed<sec)break;elapsed-=sec;slot=(slot+1)%Selected.Count;changed=true;}if(changed)ShowOutput();}}

    public override void _ExitTree(){GetWindow().FilesDropped-=OnFilesDropped;disposed=true;cancellation.Cancel();cancellation.Dispose();}
}

