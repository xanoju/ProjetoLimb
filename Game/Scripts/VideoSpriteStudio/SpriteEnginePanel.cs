using Godot;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

/// <summary>On-demand local inference and independent, non-destructive mask editing.</summary>
public partial class SpriteEnginePanel:Control {
    public string ProjectRoot="";
    public JsonArray Sources=[];
    public JsonObject Existing=new();
    public int InitialSource;
    public event Action<JsonObject>? Applied;
    public event Action? Closed;
    private JsonObject entries=new(),discovery=new();
    private ItemList frames=null!;
    private OptionButton engine=null!,previewFrame=null!,background=null!,editScope=null!,brush=null!;
    private LineEdit address=null!,modelRoot=null!;
    private Label connection=null!,message=null!,metrics=null!,frameInfo=null!;
    private VideoSpriteCanvas before=null!,after=null!;
    private SpinBox expand=null!,feather=null!,threshold=null!,residue=null!,defringe=null!,outline=null!,quickTolerance=null!;
    private ColorPickerButton outlineColor=null!,backgroundColor=null!;
    private Button process=null!,cancel=null!,apply=null!,undoButton=null!,redoButton=null!,connect=null!;
    private ProgressBar progress=null!;
    private readonly Stack<string> undo=[],redo=[];
    private readonly CancellationTokenSource lifetime=new();
    private CancellationTokenSource? batch,previewCancel;
    private bool filling,busy,disposed,previewBusy;
    private int previewGeneration;
    private SpriteMaskPixels? rendered;
    private double lastRefinementMs;
    private int CurrentIndex=>Sources[Math.Clamp(previewFrame.Selected,0,Sources.Count-1)]!["source_index"]!.GetValue<int>();
    private JsonObject? Current=>entries[CurrentIndex.ToString()] as JsonObject;
    private static readonly JsonSerializerOptions Json=new(){PropertyNameCaseInsensitive=true};
    private static string S(JsonNode? n,string key,string fallback="")=>n?[key]?.ToString()??fallback;
    private Label Label(Node parent,string text,int size=16){var l=new Label{Text=text,AutowrapMode=TextServer.AutowrapMode.WordSmart,SizeFlagsHorizontal=SizeFlags.ExpandFill};l.AddThemeFontSizeOverride("font_size",size);parent.AddChild(l);return l;}
    private Button Button(Node parent,string text,string name,Action action){var b=new Button{Name=name,Text=text,CustomMinimumSize=new(0,38)};parent.AddChild(b);b.Pressed+=()=>{try{action();}catch(Exception e){Status(e.Message,true);}};return b;}
    private SpinBox Number(Node parent,string label,string name,double min,double max,double step=1){var row=new HBoxContainer();parent.AddChild(row);var l=Label(row,label,15);l.SizeFlagsHorizontal=SizeFlags.ExpandFill;var n=new SpinBox{Name=name,MinValue=min,MaxValue=max,Step=step,CustomMinimumSize=new(120,36)};row.AddChild(n);n.ValueChanged+=_=>Changed();return n;}
    private void Status(string text,bool error=false){if(disposed)return;message.Text=text.Length>320?text[..317]+"…":text;message.TooltipText=text;message.AddThemeColorOverride("font_color",new Color(error?"f3a397":"a8d5cc"));}
    private bool Alive=>!disposed&&IsInsideTree();
    private void Post(Action action){if(!disposed)Callable.From(()=>{if(Alive)action();}).CallDeferred();}
    private void Push(){string value=entries.ToJsonString();if(undo.Count==0||undo.Peek()!=value)undo.Push(value);redo.Clear();HistoryButtons();}
    private void HistoryButtons(){undoButton.Disabled=busy||undo.Count==0;redoButton.Disabled=busy||redo.Count==0;}
    private void Busy(bool value){busy=value;process.Disabled=connect.Disabled=apply.Disabled=value;cancel.Disabled=!value;engine.Disabled=value;frames.MouseFilter=value?MouseFilterEnum.Ignore:MouseFilterEnum.Stop;foreach(var node in FindChildren("*","SpinBox",true,false))((SpinBox)node).Editable=!value;brush.Disabled=value;outlineColor.Disabled=backgroundColor.Disabled=value;HistoryButtons();}
    public override void _Ready(){
        Theme = IAPunkWorkshopTheme.Shared;
        Name="SpriteEnginePanel";SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);MouseFilter=MouseFilterEnum.Stop;
        var ids=Sources.Select(f=>f!["source_index"]!.ToString()).ToHashSet();entries=new();
        if(Existing["frames"] is JsonObject saved)foreach(var (key,value) in saved)if(ids.Contains(key))entries[key]=value?.DeepClone();
        IAPunkWorkshopTheme.Backdrop(this);
        var margin=new MarginContainer();margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);foreach(string side in new[]{"left","top","right","bottom"})margin.AddThemeConstantOverride("margin_"+side,16);AddChild(margin);
        var root=new VBoxContainer();root.AddThemeConstantOverride("separation",9);margin.AddChild(root);
        var header=IAPunkWorkshopTheme.Toolbar(root,"SpriteEngineToolbar");var title=IAPunkWorkshopTheme.Heading(Label(header,"SPRITE ENGINE · MÁSCARAS E SPRITES RGBA",28));title.SizeFlagsHorizontal=SizeFlags.ExpandFill;
        Button(header,"Voltar ao Studio","SEClose",()=>{Closed?.Invoke();QueueFree();});
        var network=new HBoxContainer();root.AddChild(network);connection=Label(network,"Desconectado",17);connection.CustomMinimumSize=new(160,0);
        address=new LineEdit{Name="SEAddress",Text="http://127.0.0.1:8188",CustomMinimumSize=new(300,36),SizeFlagsHorizontal=SizeFlags.ExpandFill,TooltipText="Somente localhost/127.0.0.1, portas 8188–8192."};network.AddChild(address);
        connect=Button(network,"Detectar / reconectar","SEConnect",()=>_=ConnectAsync());Button(network,"Usar endereço manual","SEUseAddress",()=>_=ConnectAsync(false));
        var paths=new HBoxContainer();root.AddChild(paths);var pathLabel=Label(paths,"Pasta local do ComfyUI",14);pathLabel.SizeFlagsHorizontal=SizeFlags.Fill;pathLabel.CustomMinimumSize=new(195,0);pathLabel.AutowrapMode=TextServer.AutowrapMode.Off;
        modelRoot=new LineEdit{Name="SEComfyRoot",PlaceholderText="Pasta local para verificar pesos, sem downloads",CustomMinimumSize=new(0,36),SizeFlagsHorizontal=SizeFlags.ExpandFill};paths.AddChild(modelRoot);
        string config=Path.Combine(ProjectRoot,".tools/sprite-engine-local.json");if(File.Exists(config)){var c=JsonNode.Parse(File.ReadAllText(config));modelRoot.Text=S(c,"comfy_root");address.Text=S(c,"url",address.Text);}
        var split=new HSplitContainer{Name="SEMainSplit",SizeFlagsVertical=SizeFlags.ExpandFill};root.AddChild(split);
        var scroll=new ScrollContainer{CustomMinimumSize=new(390,0),HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled};split.AddChild(scroll);var controls=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};controls.AddThemeConstantOverride("separation",7);scroll.AddChild(controls);
        Label(controls,$"{Sources.Count} frames de origem · seleção preservada",18);
        Label(controls,"Ctrl/clique para escolher o lote. Cópias do mesmo frame de origem compartilham a máscara.",13);
        frames=new ItemList{Name="SEFrames",SelectMode=ItemList.SelectModeEnum.Multi,CustomMinimumSize=new(0,115)};controls.AddChild(frames);
        bool anyMarked=Sources.Any(s=>s?["marked"]?.GetValue<bool>()==true);
        for(int i=0;i<Sources.Count;i++){string key=Sources[i]!["source_index"]!.ToString();frames.AddItem((entries[key] is null?"":"✓ ")+"Frame "+(int.Parse(key)+1)+" · "+(entries[key] is null?Path.GetFileName(S(Sources[i],"file")):S(entries[key],"engine")));if(!anyMarked||Sources[i]?["marked"]?.GetValue<bool>()==true)frames.Select(i,false);}
        engine=new OptionButton{Name="SEEngine",FitToLongestItem=false,ClipText=true,CustomMinimumSize=new(0,38)};controls.AddChild(engine);
        quickTolerance=Number(controls,"Tolerância do fundo rápido","SEQuickTolerance",1,96);quickTolerance.Value=30;
        var tasks=new HBoxContainer();controls.AddChild(tasks);process=IAPunkWorkshopTheme.Emphasize(Button(tasks,"Processar / retomar selecionados","SEProcess",()=>_=ProcessAsync()));cancel=Button(tasks,"Cancelar","SECancel",()=>batch?.Cancel());cancel.Disabled=true;
        progress=new ProgressBar{Name="SEProgress",MinValue=0,MaxValue=100,ShowPercentage=true,CustomMinimumSize=new(0,20)};controls.AddChild(progress);
        Label(controls,"BORDAS · prévia local, sem repetir IA",18);
        expand=Number(controls,"Expandir / encolher (px)","SEExpand",-64,64);
        feather=Number(controls,"Feather / suavização (px)","SEFeather",0,32,.25);
        threshold=Number(controls,"Threshold de transparência","SEThreshold",0,254);
        residue=Number(controls,"Resíduos menores que (px; 0=off)","SEResidue",0,100000);
        defringe=Number(controls,"Limpar halo (0–1)","SEDefringe",0,1,.05);
        var colorRow=new HBoxContainer();controls.AddChild(colorRow);Label(colorRow,"Cor do fundo / cor do contorno",14);
        backgroundColor=new ColorPickerButton{Name="SEBackgroundColor",Color=Colors.White,CustomMinimumSize=new(60,32)};colorRow.AddChild(backgroundColor);backgroundColor.ColorChanged+=_=>Changed();
        outlineColor=new ColorPickerButton{Name="SEOutlineColor",Color=new("141014"),CustomMinimumSize=new(60,32)};colorRow.AddChild(outlineColor);outlineColor.ColorChanged+=_=>Changed();
        outline=Number(controls,"Contorno externo (px)","SEOutline",0,64);
        Label(controls,"O contorno não altera a máscara de recorte. O canvas, os pés e os offsets permanecem iguais.",13);
        editScope=new OptionButton{Name="SEScope"};foreach(string text in new[]{"Frame atual","Frames selecionados na lista","Todos os frames desta sequência"})editScope.AddItem(text);controls.AddChild(editScope);
        Button(controls,"Aplicar bordas ao escopo","SEApplyScope",ApplyScope);
        var history=new HBoxContainer();controls.AddChild(history);undoButton=Button(history,"Desfazer","SEUndo",()=>History(false));redoButton=Button(history,"Refazer","SERedo",()=>History(true));Button(controls,"Restaurar máscara original · escopo","SERestore",Restore);
        var previews=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};split.AddChild(previews);
        var previewControls=new HBoxContainer();previews.AddChild(previewControls);
        previewFrame=new OptionButton{Name="SEPreviewFrame",SizeFlagsHorizontal=SizeFlags.ExpandFill};foreach(var f in Sources)previewFrame.AddItem("Prévia · frame "+(f!["source_index"]!.GetValue<int>()+1));previewControls.AddChild(previewFrame);
        int initial=Enumerable.Range(0,Sources.Count).FirstOrDefault(i=>Sources[i]!["source_index"]!.GetValue<int>()==InitialSource);previewFrame.Select(initial);previewFrame.ItemSelected+=_=>ShowFrame();
        background=new OptionButton{Name="SEBackground"};foreach(string text in new[]{"Quadriculado","Fundo claro","Fundo escuro"})background.AddItem(text);previewControls.AddChild(background);background.ItemSelected+=i=>{before.BackgroundMode=after.BackgroundMode=(int)i;before.QueueRedraw();after.QueueRedraw();};
        var images=new HBoxContainer{SizeFlagsVertical=SizeFlags.ExpandFill};previews.AddChild(images);
        VideoSpriteCanvas Canvas(string name,string caption){var column=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};images.AddChild(column);Label(column,caption,18);var canvas=new VideoSpriteCanvas{Name=name,SizeFlagsHorizontal=SizeFlags.ExpandFill,SizeFlagsVertical=SizeFlags.ExpandFill,CustomMinimumSize=new(240,260)};column.AddChild(canvas);return canvas;}
        before=Canvas("SEBefore","ANTES · original / correção local");after=Canvas("SEAfter","DEPOIS · RGBA / contorno");
        var brushRow=new HBoxContainer();previews.AddChild(brushRow);brush=new OptionButton{Name="SEBrush"};foreach(string text in new[]{"Visualizar","Apagar máscara localmente","Restaurar / proteger detalhe"})brush.AddItem(text);brushRow.AddChild(brush);brush.ItemSelected+=i=>before.Tool=new[]{"view","erase","restore"}[(int)i];
        var radius=new SpinBox{Name="SEBrushRadius",MinValue=1,MaxValue=150,Value=8,CustomMinimumSize=new(100,36)};brushRow.AddChild(radius);radius.ValueChanged+=v=>before.BrushRadius=(float)v;before.BrushRadius=8;
        var overlay=new CheckBox{Name="SEMaskOverlay",Text="Mostrar máscara"};brushRow.AddChild(overlay);overlay.Toggled+=v=>{before.ShowMask=v;before.QueueRedraw();};
        before.MaskChanged+=LocalCorrection;
        frameInfo=Label(previews,"",15);metrics=Label(previews,"",14);
        Label(previews,"Ajustes locais usam a máscara original em cache. Aplicar ao Studio mantém seleção, timing, âncoras e transforms; Preparar sprites usa o alinhamento já configurado no Studio.",14);
        var footer=new HBoxContainer();root.AddChild(footer);message=Label(footer,"Pronto para detectar motores locais.",15);message.SizeFlagsHorizontal=SizeFlags.ExpandFill;apply=IAPunkWorkshopTheme.Emphasize(Button(footer,"Aplicar máscaras / RGBA ao Studio","SEApply",()=>_=ApplyAsync()),IAPunkTile.Player);
        HistoryButtons();ShowFrame();_=ConnectAsync();
    }
    private static int EngineOrder(JsonNode? b){
        if(b?["available"]?.GetValue<bool>()!=true)return 100;
        string id=S(b,"id"),low=id.ToLowerInvariant();
        if(low.StartsWith("comfy:ailab_rmbg3:",StringComparison.Ordinal))return 0;
        if(low.StartsWith("comfy:ailab_multimatte:",StringComparison.Ordinal))return 1;
        if(low.StartsWith("comfy:",StringComparison.Ordinal)&&low.Contains("lucida"))return 2;
        if(low.StartsWith("comfy:",StringComparison.Ordinal)&&low.Contains("birefnet"))return 3;
        if(low.StartsWith("comfy:",StringComparison.Ordinal))return 4;
        if(id=="u2net-local")return 5;
        if(id=="uniform")return 6;
        return 7;
    }
    private async Task ConnectAsync(bool autoDetect=true){
        if(busy)return;Busy(true);connection.Text="Conectando…";batch=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        try{var request=new JsonObject{["op"]="sprite-engine-discover",["comfy_root"]=modelRoot.Text};if(!autoDetect)request["url"]=address.Text.Trim();
            discovery=await VideoSpriteBackend.Run(ProjectRoot,request,cancellation:batch.Token);if(!Alive)return;
            connection.Text=discovery["connected"]?.GetValue<bool>()==true?(discovery["busy"]?.GetValue<bool>()==true?"Ocupado":"Conectado"):"Desconectado";
            if(discovery["connected"]?.GetValue<bool>()==true){address.Text=S(discovery,"url");if(S(discovery,"comfy_root").Length>0)modelRoot.Text=S(discovery,"comfy_root");}
            string old=engine.ItemCount>0?engine.GetItemMetadata(engine.Selected).AsString():"";engine.Clear();
            foreach(var b in discovery["engines"]!.AsArray().OrderBy(EngineOrder)){engine.AddItem(S(b,"name")+(b!["available"]!.GetValue<bool>()?"":" · indisponível"));int i=engine.ItemCount-1;engine.SetItemMetadata(i,S(b,"id"));engine.SetItemDisabled(i,!b["available"]!.GetValue<bool>());engine.SetItemTooltip(i,S(b,"reason"));}
            int choice=Enumerable.Range(0,engine.ItemCount).FirstOrDefault(i=>old.Length>0&&engine.GetItemMetadata(i).AsString()==old&&!engine.IsItemDisabled(i),-1);
            if(choice<0)choice=Enumerable.Range(0,engine.ItemCount).FirstOrDefault(i=>!engine.IsItemDisabled(i),0);
            if(engine.ItemCount>0)engine.Select(choice);
            string discError=S(discovery,"error");
            Status(discError.Length>0?discError:"Detectado. Pesos ausentes ficam bloqueados; nenhum download é executado.",discError.Length>0);
        }catch(OperationCanceledException){if(Alive){connection.Text="Desconectado";Status("Detecção cancelada. O ComfyUI existente não foi alterado.");}}catch(Exception e){if(Alive){connection.Text="Erro";Status(e.Message,true);}}
        finally{batch?.Dispose();batch=null;if(Alive)Busy(false);}
    }
    private void Accept(JsonObject entry){
        string key=entry["source_index"]!.ToString();var previous=entries[key];
        if(S(previous,"cache_key")==S(entry,"cache_key"))foreach(string field in new[]{"refinement","local_corrections","mask","rgba"})if(previous?[field] is{} value)entry[field]=value.DeepClone();
        entries[key]=entry.DeepClone();int row=Enumerable.Range(0,Sources.Count).FirstOrDefault(i=>Sources[i]!["source_index"]!.ToString()==key,-1);if(row>=0)frames.SetItemText(row,"✓ Frame "+(int.Parse(key)+1)+" · "+S(entry,"engine")+(entry["cached"]?.GetValue<bool>()==true?" · cache":""));if(int.Parse(key)==CurrentIndex)ShowFrame();
    }
    private async Task ProcessAsync(bool allowBusy=false){
        if(busy||engine.ItemCount==0)return;var selected=frames.GetSelectedItems();if(selected.Length==0){Status("Selecione frames na lista.",true);return;}
        string id=engine.GetItemMetadata(engine.Selected).AsString();Push();Busy(true);batch=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);progress.Value=0;
        try{var sources=new JsonArray(selected.Select(i=>Sources[i]!.DeepClone()).ToArray());var request=new JsonObject{["op"]="sprite-engine-process",["engine"]=id,["discovery"]=discovery.DeepClone(),["frames"]=sources,["parameters"]=id=="uniform"?new JsonObject{["tolerance"]=quickTolerance.Value}:new JsonObject(),["allow_busy"]=allowBusy};
            var result=await VideoSpriteBackend.Run(ProjectRoot,request,p=>Post(()=>Status(p)),batch.Token,p=>Post(()=>{if(p["entry"] is JsonObject entry)Accept(entry);if(p["done"] is not null&&p["total"] is not null)progress.Value=p["done"]!.GetValue<double>()/Math.Max(1,p["total"]!.GetValue<double>())*100;}));
            if(!Alive)return;foreach(var entry in result["entries"]!.AsArray())Accept(entry!.DeepClone().AsObject());
            if(result["queue_busy"]?.GetValue<bool>()==true){Busy(false);connection.Text="Ocupado";var confirm=new ConfirmationDialog{Title="Fila ocupada",DialogText=S(result,"message")+"\nDeseja permitir este lote mesmo com a fila ocupada? Nenhum job existente será interrompido.",OkButtonText="Permitir este lote",CancelButtonText="Aguardar"};AddChild(confirm);confirm.Confirmed+=()=>{confirm.QueueFree();_=ProcessAsync(true);};confirm.Canceled+=confirm.QueueFree;confirm.PopupCentered(new(550,230));}
            else{var errors=result["errors"]!.AsArray();if(errors.Any(e=>S(e,"type")=="ServerUnavailable"))connection.Text="Desconectado";else if(errors.Any(e=>S(e,"type")=="WorkflowError"))connection.Text="Erro";Status(errors.Count==0?$"{result["entries"]!.AsArray().Count} frame(s) prontos. Bordas agora são locais.":$"Concluídos preservados; {errors.Count} falha(s): "+S(errors[0],"error"),errors.Count>0);}
        }catch(OperationCanceledException){if(Alive)Status("Lote cancelado. Concluídos estão em cache; Processar / retomar reutiliza-os. O ComfyUI não foi interrompido.");}
        catch(Exception e){if(Alive)Status(e.Message,true);}
        finally{batch?.Dispose();batch=null;if(Alive)Busy(false);}
    }
    private SpriteMaskParameters Controls()=>new(){Expand=(int)expand.Value,Feather=feather.Value,Threshold=(int)threshold.Value,MinimumComponent=(int)residue.Value,Defringe=defringe.Value,Outline=(int)outline.Value,OutlineR=(byte)Math.Round(outlineColor.Color.R*255),OutlineG=(byte)Math.Round(outlineColor.Color.G*255),OutlineB=(byte)Math.Round(outlineColor.Color.B*255),OutlineA=(byte)Math.Round(outlineColor.Color.A*255),BackgroundR=(byte)Math.Round(backgroundColor.Color.R*255),BackgroundG=(byte)Math.Round(backgroundColor.Color.G*255),BackgroundB=(byte)Math.Round(backgroundColor.Color.B*255)};
    private static SpriteMaskParameters Parameters(JsonObject entry)=>SpriteMaskFrame.Parameters(entry);
    private static Dictionary<int,byte> Corrections(JsonObject entry)=>SpriteMaskFrame.Corrections(entry);
    private void Changed(){if(filling||busy||expand is null||Current is null)return;var p=Controls();string text=JsonSerializer.Serialize(p);if(Current["refinement"]?.ToJsonString()==text)return;Push();Current["refinement"]=JsonNode.Parse(text);_=PreviewAsync();}
    private void ShowFrame(){
        if(!Alive||Sources.Count==0)return;before.SetFrame(S(Sources[previewFrame.Selected],"file"));after.SetFrame(null);rendered=null;
        frameInfo.Text="Frame de origem "+(CurrentIndex+1)+" · "+(Current is null?"aguardando máscara":S(Current,"engine"))+" · canvas e coordenadas originais";
        var p=Current is{} entry?Parameters(entry):new();filling=true;expand.Value=p.Expand;feather.Value=p.Feather;threshold.Value=p.Threshold;residue.Value=p.MinimumComponent;defringe.Value=p.Defringe;outline.Value=p.Outline;outlineColor.Color=new(p.OutlineR/255f,p.OutlineG/255f,p.OutlineB/255f,p.OutlineA/255f);backgroundColor.Color=new(p.BackgroundR/255f,p.BackgroundG/255f,p.BackgroundB/255f);filling=false;
        if(Current is not null)_=PreviewAsync();else{metrics.Text="Ainda não processado. Para PNG transparente ou máscara existente, escolha o motor correspondente.";previewCancel?.Cancel();previewGeneration++;}
    }
    private static (byte[] Rgba,byte[] Mask,int W,int H) Pixels(JsonObject entry)=>SpriteMaskFrame.Pixels(entry);
    private async Task PreviewAsync(){
        previewCancel?.Cancel();previewCancel?.Dispose();previewCancel=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);var ct=previewCancel.Token;int generation=++previewGeneration;int index=CurrentIndex;var entry=Current?.DeepClone().AsObject();if(entry is null)return;previewBusy=true;
        try{await Task.Delay(100,ct);var pixels=Pixels(entry);var p=Parameters(entry);var corrections=Corrections(entry);var watch=Stopwatch.StartNew();
            var result=await Task.Run(()=>SpriteMaskRefinement.Apply(pixels.W,pixels.H,pixels.Rgba,pixels.Mask,p,corrections,ct),ct);watch.Stop();if(!Alive||ct.IsCancellationRequested||generation!=previewGeneration||CurrentIndex!=index)return;
            rendered=result;lastRefinementMs=watch.Elapsed.TotalMilliseconds;
            using var image=Image.CreateFromData(result.Width,result.Height,false,Image.Format.Rgba8,result.Rgba);after.Frame=ImageTexture.CreateFromImage(image);after.SourceImage=null;after.QueueRedraw();
            before.Mask?.Dispose();before.Mask=Image.CreateFromData(result.Width,result.Height,false,Image.Format.L8,result.Mask);before.UpdateMask();
            double Time(string key)=>double.TryParse(S(entry,key),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var v)?v:0;
            metrics.Text=$"{result.Width}×{result.Height} · decode {Time("decode_ms"):0.00} ms · inferência original {Time("inference_ms"):0.00} ms · bordas agora {lastRefinementMs:0.00} ms · "+(entry["cached"]?.GetValue<bool>()==true?"cache reutilizado":"máscara original preservada");
        }catch(OperationCanceledException){ }catch(Exception e){if(Alive)Status(e.Message,true);}finally{if(generation==previewGeneration)previewBusy=false;}
    }
    private IEnumerable<string> ScopeKeys()=>editScope.Selected switch{1=>frames.GetSelectedItems().Select(i=>Sources[i]!["source_index"]!.ToString()),2=>Sources.Select(f=>f!["source_index"]!.ToString()),_=>[CurrentIndex.ToString()]};
    private void ApplyScope(){if(busy||Current is null)return;var p=Controls();Push();foreach(string key in ScopeKeys())if(entries[key] is{} entry)entry["refinement"]=JsonSerializer.SerializeToNode(p);_=PreviewAsync();Status("Parâmetros aplicados ao escopo. Apenas máscaras locais foram alteradas.");}
    private void Restore(){if(busy)return;Push();foreach(string key in ScopeKeys())if(entries[key] is JsonObject entry){entry.Remove("refinement");entry.Remove("local_corrections");entry.Remove("mask");entry.Remove("rgba");}ShowFrame();Status("Máscara original restaurada no escopo, sem inferência.");}
    private void History(bool forward){if(busy)return;var from=forward?redo:undo;var to=forward?undo:redo;if(from.Count==0)return;to.Push(entries.ToJsonString());entries=JsonNode.Parse(from.Pop())!.AsObject();ShowFrame();HistoryButtons();}
    private void LocalCorrection(Image mask){if(busy||Current is null||rendered is null)return;mask.Convert(Image.Format.L8);var values=mask.GetData();if(values.Length!=rendered.Mask.Length)return;Push();Current["local_corrections"]??=new JsonObject();var c=Current["local_corrections"]!.AsObject();for(int i=0;i<values.Length;i++)if(values[i]!=rendered.Mask[i])c[i.ToString()]=values[i];_=PreviewAsync();}
    private async Task ApplyAsync(){
        if(busy||entries.Count==0){Status("Processe ao menos um frame primeiro.",true);return;}Busy(true);previewCancel?.Cancel();batch=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);var token=batch.Token;
        try{string directory=Path.Combine(ProjectRoot,"PrivateReview/SpriteEngineRefinements",DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")[..6]);Directory.CreateDirectory(directory);var output=entries.DeepClone().AsObject();
            foreach(var (key,node) in output){token.ThrowIfCancellationRequested();var entry=node!.AsObject();var data=Pixels(entry);var p=Parameters(entry);var correction=Corrections(entry);var watch=Stopwatch.StartNew();var image=await Task.Run(()=>SpriteMaskRefinement.Apply(data.W,data.H,data.Rgba,data.Mask,p,correction,token));watch.Stop();if(!Alive)return;
                string mask=Path.Combine(directory,"frame-"+key+"-mask.png"),rgba=Path.Combine(directory,"frame-"+key+"-rgba.png");
                using var a=Image.CreateFromData(image.Width,image.Height,false,Image.Format.L8,image.Mask);using var b=Image.CreateFromData(image.Width,image.Height,false,Image.Format.Rgba8,image.Rgba);
                if(a.SavePng(mask)!=Error.Ok||b.SavePng(rgba)!=Error.Ok)throw new IOException("Não foi possível salvar os PNGs refinados.");entry["mask"]=mask;entry["rgba"]=rgba;entry["refinement_ms"]=watch.Elapsed.TotalMilliseconds;
            }
            var document=new JsonObject{["version"]=1,["frames"]=output};File.WriteAllText(Path.Combine(directory,"sprite-engine.json"),document.ToJsonString(CharacterLibrary.Pretty));Applied?.Invoke(document);Status("Máscaras e RGBA aplicados ao Studio. Preparar sprites mantém o fluxo existente de alinhamento/exportação.");
        }catch(OperationCanceledException){if(Alive)Status("Refinamento cancelado; máscaras originais e seleção preservadas.");}catch(Exception e){if(Alive)Status(e.Message,true);}finally{batch?.Dispose();batch=null;if(Alive)Busy(false);}
    }
    public string GetSpriteEngineDiagnostics()=>JsonSerializer.Serialize(new{Busy=busy,PreviewBusy=previewBusy,Connected=discovery["connected"]?.GetValue<bool>()==true,Connection=connection.Text,SourceCount=Sources.Count,Selected=frames.GetSelectedItems().Select(i=>Sources[i]!["source_index"]!.GetValue<int>()).ToArray(),CurrentIndex,Engine=engine.ItemCount>0?engine.GetItemMetadata(engine.Selected).AsString():"",Entries=entries,RefinementMs=lastRefinementMs,Undo=undo.Count,Redo=redo.Count,Status=message.Text});
    // Stable automation API; these operations invoke the same handlers as the UI.
    // Busy-queue approval remains an explicit dialog and cannot be supplied here.
    public string SpriteEngineCommand(string request){
        var q=JsonNode.Parse(request)!.AsObject();string op=S(q,"op");
        if(busy&&op!="cancel")throw new InvalidOperationException("Aguarde ou cancele a operação atual.");
        switch(op){
            case "select_frames":frames.DeselectAll();foreach(var node in q["sources"]!.AsArray()){int id=node!.GetValue<int>();int i=Enumerable.Range(0,Sources.Count).FirstOrDefault(i=>Sources[i]!["source_index"]!.GetValue<int>()==id,-1);if(i<0)throw new ArgumentException("Frame fora da seleção do Studio.");frames.Select(i,false);}break;
            case "preview":int index=Enumerable.Range(0,Sources.Count).FirstOrDefault(i=>Sources[i]!["source_index"]!.GetValue<int>()==q["source_index"]!.GetValue<int>(),-1);if(index<0)throw new ArgumentException("Frame indisponível.");previewFrame.Select(index);ShowFrame();break;
            case "engine":int choice=Enumerable.Range(0,engine.ItemCount).FirstOrDefault(i=>engine.GetItemMetadata(i).AsString()==S(q,"id"),-1);if(choice<0||engine.IsItemDisabled(choice))throw new ArgumentException("Motor indisponível; confira os nós e os pesos locais.");engine.Select(choice);break;
            case "parameters":if(Current is null)throw new InvalidOperationException("Processe a máscara primeiro.");var p=q["parameters"]!.Deserialize<SpriteMaskParameters>(Json)!;p.Validate();Push();Current["refinement"]=JsonSerializer.SerializeToNode(p);ShowFrame();break;
            case "scope":editScope.Select(q["index"]!.GetValue<int>());ApplyScope();break;
            case "undo":History(false);break;
            case "redo":History(true);break;
            case "restore":Restore();break;
            case "process":_=ProcessAsync();break;
            case "cancel":batch?.Cancel();break;
            case "apply":_=ApplyAsync();break;
            case "connect":_=ConnectAsync();break;
            default:throw new ArgumentException("Operação Sprite Engine desconhecida.");
        }
        return GetSpriteEngineDiagnostics();
    }
    public override void _ExitTree(){disposed=true;batch?.Cancel();previewCancel?.Cancel();lifetime.Cancel();lifetime.Dispose();}
}
