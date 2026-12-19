using Godot;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

/// <summary>Sequence-instance UI. Uses the existing transport, inference cache and mask operations.</summary>
public partial class InlineSpriteEngineEditor : VBoxContainer {
    public string ProjectRoot="";
    public event Action<JsonObject,bool>? DocumentChanged;
    public event Action<string,SpriteMaskPixels?>? PreviewReady;
    public event Action? StateChanged;
    public event Action<int,int,bool>? PreviewOptionsChanged;
    public event Action<string,float>? BrushChanged;
    private JsonArray sources=[];
    private JsonObject entries=new(),discovery=new();
    private readonly Dictionary<string,string> states=new();
    private readonly HashSet<string> dirty=new();
    private readonly Stack<string> undo=new(),redo=new();
    private readonly CancellationTokenSource lifetime=new();
    private CancellationTokenSource? operation,previewCancellation;
    private Task pendingCommit=Task.CompletedTask;
    private string current="",lastEngine="comfy:BiRefNetRMBG:Lucida",sessionIdentity="";
    private int revision;
    private bool filling,disposed,connecting,processing,previewBusy,active;
    private Label status=null!,connection=null!,sequenceInfo=null!;
    private LineEdit address=null!,modelRoot=null!;
    private OptionButton engine=null!,processScope=null!,refineScope=null!,previewMode=null!,background=null!,brush=null!;
    private SpinBox expand=null!,feather=null!,threshold=null!,halo=null!,residue=null!,outline=null!,tolerance=null!,radius=null!;
    private ColorPickerButton borderColor=null!,keyColor=null!;
    private Button process=null!,cancel=null!,reconnect=null!,undoButton=null!,redoButton=null!;
    private ProgressBar progress=null!;
    private SpriteMaskPixels? rendered;
    private string renderedKey="";
    private double renderMs;
    public bool IsBusy=>processing||connecting;
    public bool InferenceRunning=>processing;
    public int PreviewMode=>previewMode.Selected;
    public JsonNode? Entry(string id)=>entries[id];
    public bool HasPendingChanges=>dirty.Count>0||!pendingCommit.IsCompleted;
    public bool IsPreviewBusy=>previewBusy;
    public JsonObject Document=>new(){["version"]=2,["mode"]="sequence",["last_engine"]=lastEngine,["instances"]=entries.DeepClone()};
    private static string S(JsonNode? n,string key,string fallback="")=>n?[key]?.ToString()??fallback;
    private JsonObject? Current=>entries[current] as JsonObject;
    private JsonObject? Source(string id)=>sources.OfType<JsonObject>().FirstOrDefault(s=>S(s,"instance_id")==id);
    private bool Alive=>!disposed&&IsInsideTree();
    private Label Text(Node parent,string text,int size=14){var l=new Label{Text=text,AutowrapMode=TextServer.AutowrapMode.WordSmart,SizeFlagsHorizontal=SizeFlags.ExpandFill};l.AddThemeFontSizeOverride("font_size",size);parent.AddChild(l);return l;}
    private Button Button(Node parent,string label,string name,Action action){var b=new Button{Name=name,Text=label,CustomMinimumSize=new(0,32)};parent.AddChild(b);b.Pressed+=()=>{try{action();}catch(Exception error){Message(error.Message,true);}};return b;}
    private VBoxContainer Section(string title){var box=new VBoxContainer();box.AddThemeConstantOverride("separation",5);AddChild(box);var heading=Text(box,title,16);heading.AddThemeColorOverride("font_color",new Color("d2b786"));return box;}
    private SpinBox Number(Node parent,string label,string name,double min,double max,double step=1){var row=new HBoxContainer();parent.AddChild(row);Text(row,label);var n=new SpinBox{Name=name,MinValue=min,MaxValue=max,Step=step,CustomMinimumSize=new(112,30)};row.AddChild(n);n.ValueChanged+=_=>ParametersChanged();return n;}
    private void Message(string text,bool error=false){if(disposed)return;status.Text=text;status.AddThemeColorOverride("font_color",new Color(error?"ef9c91":"b3cfc1"));}
    private void Post(Action action){if(!disposed)Callable.From(()=>{if(Alive)action();}).CallDeferred();}
    private void Notify(bool pixels=true){DocumentChanged?.Invoke(Document,pixels);StateChanged?.Invoke();}
    private void Push(){string value=entries.ToJsonString();if(undo.Count==0||undo.Peek()!=value)undo.Push(value);redo.Clear();Buttons();}
    private void Buttons(){if(process is null)return;process.Disabled=IsBusy||sources.Count==0;cancel.Disabled=!IsBusy;reconnect.Disabled=IsBusy;engine.Disabled=IsBusy;processScope.Disabled=IsBusy;undoButton.Disabled=IsBusy||undo.Count==0;redoButton.Disabled=IsBusy||redo.Count==0;foreach(var number in new[]{expand,feather,threshold,halo,residue,outline})if(number is not null)number.Editable=!IsBusy&&Current is not null;if(brush is not null)brush.Disabled=IsBusy||Current is null;}
    public override void _Ready(){
        Name="InlineSpriteEngine";SizeFlagsHorizontal=SizeFlags.ExpandFill;AddThemeConstantOverride("separation",12);
        var network=Section("CONEXÃO");var row=new HBoxContainer();network.AddChild(row);connection=Text(row,"Não conectado");reconnect=Button(row,"Reconectar","InlineReconnect",()=>_=ConnectAsync());
        var advanced=new VBoxContainer{Visible=false};var show=new CheckButton{Text="Configurações avançadas",Name="InlineAdvanced"};network.AddChild(show);network.AddChild(advanced);show.Toggled+=v=>advanced.Visible=v;
        address=new LineEdit{Name="InlineAddress",Text="http://127.0.0.1:8188",CustomMinimumSize=new(0,30)};advanced.AddChild(address);
        modelRoot=new LineEdit{Name="InlineComfyRoot",PlaceholderText="Pasta da instância local",CustomMinimumSize=new(0,30)};advanced.AddChild(modelRoot);
        string config=Path.Combine(ProjectRoot,".tools/sprite-engine-local.json");if(File.Exists(config)){var c=JsonNode.Parse(File.ReadAllText(config));modelRoot.Text=S(c,"comfy_root");address.Text=S(c,"url",address.Text);}
        var removal=Section("REMOÇÃO DA SUA SEQUÊNCIA");sequenceInfo=Text(removal,"Arraste frames para a faixa inferior.");
        engine=new OptionButton{Name="InlineEngine",FitToLongestItem=false,ClipText=true,CustomMinimumSize=new(0,34)};removal.AddChild(engine);engine.ItemSelected+=_=>{if(filling)return;lastEngine=engine.GetItemMetadata(engine.Selected).AsString();((Control)tolerance.GetParent()).Visible=lastEngine=="uniform";Notify(false);};
        processScope=new OptionButton{Name="InlineProcessScope",CustomMinimumSize=new(0,32)};processScope.AddItem("Toda a sequência");processScope.AddItem("Apenas selecionados (marcados ✓)");removal.AddChild(processScope);
        tolerance=Number(removal,"Tolerância · modo rápido","InlineTolerance",1,96);tolerance.Value=30;((Control)tolerance.GetParent()).Visible=false;
        process=Button(removal,"REMOVER FUNDO DA SEQUÊNCIA","InlineRemoveBackground",()=>_=ProcessAsync());
        var tasks=new HBoxContainer();removal.AddChild(tasks);progress=new ProgressBar{Name="InlineProgress",MaxValue=100,CustomMinimumSize=new(0,18),SizeFlagsHorizontal=SizeFlags.ExpandFill};tasks.AddChild(progress);cancel=Button(tasks,"Cancelar","InlineCancel",()=>operation?.Cancel());
        status=Text(removal,"Pronto. Somente os frames da sequência inferior serão processados.",13);
        var refine=Section("REFINAMENTO · SEM REPETIR IA");
        expand=Number(refine,"Expandir / encolher (px)","InlineExpand",-64,64);feather=Number(refine,"Suavização (px)","InlineFeather",0,32,.25);threshold=Number(refine,"Threshold","InlineThreshold",0,254);halo=Number(refine,"Limpar halo","InlineHalo",0,1,.05);residue=Number(refine,"Remover resíduos < px","InlineResidue",0,100000);outline=Number(refine,"Contorno externo (px)","InlineOutline",0,64);
        var colors=new HBoxContainer();refine.AddChild(colors);Text(colors,"Fundo / contorno");keyColor=new ColorPickerButton{Name="InlineKeyColor",Color=Colors.White,CustomMinimumSize=new(60,28)};borderColor=new ColorPickerButton{Name="InlineOutlineColor",Color=new("141014"),CustomMinimumSize=new(60,28)};colors.AddChild(keyColor);colors.AddChild(borderColor);keyColor.ColorChanged+=_=>ParametersChanged();borderColor.ColorChanged+=_=>ParametersChanged();
        refineScope=new OptionButton{Name="InlineRefineScope",CustomMinimumSize=new(0,32)};foreach(string label in new[]{"Frame atual","Selecionados (marcados ✓)","Toda a sequência"})refineScope.AddItem(label);refine.AddChild(refineScope);Button(refine,"Aplicar ajustes ao escopo","InlineApplyScope",ApplyScope);
        var paint=new HBoxContainer();refine.AddChild(paint);brush=new OptionButton{Name="InlineBrush",SizeFlagsHorizontal=SizeFlags.ExpandFill};foreach(string label in new[]{"Visualizar","Pincel: remover","Pincel: restaurar"})brush.AddItem(label);paint.AddChild(brush);radius=new SpinBox{Name="InlineBrushRadius",MinValue=1,MaxValue=150,Value=8,CustomMinimumSize=new(95,30)};paint.AddChild(radius);brush.ItemSelected+=_=>UpdateBrush();radius.ValueChanged+=_=>UpdateBrush();
        var history=new HBoxContainer();refine.AddChild(history);undoButton=Button(history,"Desfazer","InlineUndo",()=>History(false));redoButton=Button(history,"Refazer","InlineRedo",()=>History(true));Button(refine,"Restaurar máscara original · escopo","InlineRestore",Restore);
        var preview=Section("PRÉVIA RESULTADO");var options=new HBoxContainer();preview.AddChild(options);background=new OptionButton{Name="InlineBackground"};foreach(string label in new[]{"Quadriculado","Fundo claro","Fundo escuro"})background.AddItem(label);options.AddChild(background);previewMode=new OptionButton{Name="InlinePreviewMode",SizeFlagsHorizontal=SizeFlags.ExpandFill};foreach(string label in new[]{"RGBA","Máscara alfa","Sobreposição"})previewMode.AddItem(label);options.AddChild(previewMode);background.ItemSelected+=_=>UpdateOptions();previewMode.ItemSelected+=_=>{UpdateOptions();RequestPreview();};
        Text(preview,"Pinte na prévia RESULTADO. A origem, o canvas e os offsets são preservados.",12);
        Buttons();
    }
    public void Activate(bool value){active=value;if(!value){BrushChanged?.Invoke("move",(float)radius.Value);return;}UpdateBrush();UpdateOptions();if(engine.ItemCount==0&&!IsBusy)_=ConnectAsync();RequestPreview();}
    private void UpdateBrush()=>BrushChanged?.Invoke(active?new[]{"view","erase","restore"}[brush.Selected]:"move",(float)radius.Value);
    private void UpdateOptions()=>PreviewOptionsChanged?.Invoke(background.Selected,previewMode.Selected,active);
    public void SetSequence(JsonArray data,JsonObject document,string identity,string currentId){
        bool reload=sessionIdentity!=identity;bool previewChanged=reload||current!=currentId;bool membershipChanged=false;sessionIdentity=identity;sources=data.DeepClone().AsArray();
        if(reload){revision++;previewCancellation?.Cancel();entries=new();dirty.Clear();undo.Clear();redo.Clear();lastEngine=S(document,"last_engine",lastEngine);}
        var valid=sources.Select(s=>S(s,"instance_id")).ToHashSet();
        foreach(string key in entries.Select(p=>p.Key).Where(k=>!valid.Contains(k)).ToArray()){entries.Remove(key);membershipChanged=true;}
        foreach(string key in states.Keys.Where(k=>!valid.Contains(k)).ToArray())states.Remove(key);
        foreach(var source in sources.OfType<JsonObject>()){
            string id=S(source,"instance_id"),index=S(source,"source_index");
            if(entries[id] is JsonObject existing&&S(existing,"source_index")!=index){entries.Remove(id);membershipChanged=true;}
            if(entries[id] is null){var saved=document["instances"]?[id]??document["frames"]?[index];if(saved is JsonObject entry&&S(entry,"source_index")==index){entries[id]=entry.DeepClone();entries[id]!["instance_id"]=id;entries[id]!["source"]=source["file"]!.DeepClone();membershipChanged=true;}}
        }
        current=currentId;sequenceInfo.Text=$"{sources.Count} instâncias · {sources.Select(s=>S(s,"source_index")).Distinct().Count()} origens · {sources.Count(s=>s?["marked"]?.GetValue<bool>()==true)} marcadas";
        Buttons();FillParameters();if(active&&previewChanged)RequestPreview();
        if(!reload&&document["mode"]?.ToString()=="sequence"&&membershipChanged)Notify(false);
    }
    public void CloneInstance(string from,string to){if(entries[from] is JsonObject entry){entries[to]=entry.DeepClone();entries[to]!["instance_id"]=to;Notify();}}
    public string State(string id)=>states.TryGetValue(id,out string? state)?state:entries[id] is null?"none":"ready";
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
    private async Task ConnectAsync(){
        if(IsBusy)return;connecting=true;operation=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);connection.Text="Conectando…";Buttons();
        try{discovery=await VideoSpriteBackend.Run(ProjectRoot,new(){["op"]="sprite-engine-discover",["url"]=address.Text.Trim(),["comfy_root"]=modelRoot.Text},cancellation:operation.Token);if(!Alive)return;
            connection.Text=discovery["connected"]?.GetValue<bool>()==true?(discovery["busy"]?.GetValue<bool>()==true?"Ocupado · ":"Conectado · ")+S(discovery,"url"):"Desconectado · motores locais disponíveis";
            if(discovery["connected"]?.GetValue<bool>()==true&&S(discovery,"comfy_root").Length>0)modelRoot.Text=S(discovery,"comfy_root");
            filling=true;engine.Clear();foreach(var b in discovery["engines"]!.AsArray().OrderBy(EngineOrder)){
                engine.AddItem(S(b,"name")+(b!["available"]!.GetValue<bool>()?"":" · indisponível"));int i=engine.ItemCount-1;engine.SetItemMetadata(i,S(b,"id"));engine.SetItemDisabled(i,!b["available"]!.GetValue<bool>());engine.SetItemTooltip(i,S(b,"reason"));}
            int choice=Enumerable.Range(0,engine.ItemCount).FirstOrDefault(i=>engine.GetItemMetadata(i).AsString()==lastEngine&&!engine.IsItemDisabled(i),-1);if(choice<0)choice=Enumerable.Range(0,engine.ItemCount).First(i=>!engine.IsItemDisabled(i));engine.Select(choice);lastEngine=engine.GetItemMetadata(choice).AsString();filling=false;((Control)tolerance.GetParent()).Visible=lastEngine=="uniform";
            string discError=S(discovery,"error");
            if(discError.Length>0)Message(discError,true);else Message("Motor pronto. Somente a sequência inferior será processada.");
        }catch(OperationCanceledException){if(Alive)Message("Conexão cancelada. O ComfyUI não foi alterado.");}catch(Exception error){if(Alive){connection.Text="Erro de conexão";Message(error.Message,true);}}
        finally{operation?.Dispose();operation=null;connecting=false;if(Alive){Buttons();StateChanged?.Invoke();}}
    }
    private IEnumerable<JsonObject> Targets(int scope)=>sources.OfType<JsonObject>().Where(s=>s["pose_derived"]?.GetValue<bool>()!=true&&(scope==2||scope==0&&S(s,"instance_id")==current||scope==1&&s["marked"]?.GetValue<bool>()==true));
    private async Task ProcessAsync(bool allowBusy=false){
        if(IsBusy||engine.ItemCount==0)return;var targets=Targets(processScope.Selected==0?2:1).Select(s=>s.DeepClone().AsObject()).ToArray();if(targets.Length==0){Message("Marque frames na sequência inferior ou escolha Toda a sequência.",true);return;}
        Push();processing=true;revision++;operation=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);progress.Value=0;foreach(var target in targets)states[S(target,"instance_id")]="processing";Buttons();StateChanged?.Invoke();
        try{
            var grouped=targets.GroupBy(s=>S(s,"source_index")+(lastEngine=="alpha"?"|"+S(s,"mask"):"")).ToArray();
            async Task<JsonObject> Execute(JsonObject[] groupTargets){
                var unique=new JsonArray(groupTargets.GroupBy(s=>S(s,"source_index")).Select(g=>g.First().DeepClone()).ToArray());
                return await VideoSpriteBackend.Run(ProjectRoot,new(){["op"]="sprite-engine-process",["engine"]=lastEngine,["discovery"]=discovery.DeepClone(),["frames"]=unique,["parameters"]=lastEngine=="uniform"?new JsonObject{["tolerance"]=tolerance.Value}:new(),["allow_busy"]=allowBusy},p=>Post(()=>Message(p)),operation.Token,p=>Post(()=>{if(p["entry"] is JsonObject entry)Accept(entry,groupTargets);if(p["done"] is not null&&p["total"] is not null)progress.Value=p["done"]!.GetValue<double>()/Math.Max(1,p["total"]!.GetValue<double>())*100;}));
            }
            var batches=lastEngine=="alpha"?grouped.Select(g=>g.ToArray()).ToArray():new[]{targets};
            foreach(var batchTargets in batches){var result=await Execute(batchTargets);if(!Alive)return;
                foreach(var entry in result["entries"]!.AsArray().OfType<JsonObject>())Accept(entry,batchTargets);
                if(result["queue_busy"]?.GetValue<bool>()==true){connection.Text="Ocupado · "+address.Text;var dialog=new ConfirmationDialog{Title="ComfyUI ocupado",DialogText=S(result,"message")+"\nAdicionar este lote sem interromper os jobs existentes?",OkButtonText="Permitir lote",CancelButtonText="Aguardar"};AddChild(dialog);dialog.Confirmed+=()=>{dialog.QueueFree();_=ProcessAsync(true);};dialog.Canceled+=dialog.QueueFree;dialog.PopupCentered(new(520,210));Message("Fila ocupada. Nenhum novo job foi enviado.");break;}
                foreach(var error in result["errors"]!.AsArray().OfType<JsonObject>()){foreach(var t in batchTargets.Where(t=>S(t,"source_index")==S(error,"source_index")))states[S(t,"instance_id")]="error";if(S(error,"type")=="ServerUnavailable"){connection.Text="Desconectado";discovery["connected"]=false;}else if(S(error,"type")=="WorkflowError")connection.Text="Erro no workflow";Message(S(error,"error"),true);}
            }
        }catch(OperationCanceledException){if(Alive)Message("Cancelado. Resultados concluídos e cache preservados; o ComfyUI não foi interrompido.");}catch(Exception error){if(Alive){foreach(var t in targets.Where(t=>State(S(t,"instance_id"))=="processing"))states[S(t,"instance_id")]="error";if(lastEngine.StartsWith("comfy:",StringComparison.Ordinal))connection.Text="Erro na solicitação · reconecte";Message(error.Message,true);}}
        finally{operation?.Dispose();operation=null;processing=false;foreach(var t in targets)if(State(S(t,"instance_id"))=="processing")states.Remove(S(t,"instance_id"));if(Alive){Buttons();StateChanged?.Invoke();try{await FlushAsync();RequestPreview();}catch(Exception error){if(Alive)Message("Falha ao gravar o refinamento: "+error.Message,true);}}}
    }
    private void Accept(JsonObject raw,IEnumerable<JsonObject> targets){
        foreach(var target in targets.Where(t=>S(t,"source_index")==S(raw,"source_index"))){string id=S(target,"instance_id");if(Source(id) is null)continue;var entry=raw.DeepClone().AsObject();var previous=entries[id];
            if(S(previous,"source_sha256")==S(entry,"source_sha256"))foreach(string field in new[]{"refinement","local_corrections"})if(previous?[field] is{} value)entry[field]=value.DeepClone();
            entry["instance_id"]=id;entry["source"]=target["file"]!.DeepClone();entries[id]=entry;dirty.Add(id);states[id]="ready";
        }Notify();if(active){FillParameters();RequestPreview();}
    }
    private SpriteMaskParameters Controls()=>new(){Expand=(int)expand.Value,Feather=feather.Value,Threshold=(int)threshold.Value,Defringe=halo.Value,MinimumComponent=(int)residue.Value,Outline=(int)outline.Value,OutlineR=(byte)Math.Round(borderColor.Color.R*255),OutlineG=(byte)Math.Round(borderColor.Color.G*255),OutlineB=(byte)Math.Round(borderColor.Color.B*255),OutlineA=(byte)Math.Round(borderColor.Color.A*255),BackgroundR=(byte)Math.Round(keyColor.Color.R*255),BackgroundG=(byte)Math.Round(keyColor.Color.G*255),BackgroundB=(byte)Math.Round(keyColor.Color.B*255)};
    private void FillParameters(){if(expand is null)return;var p=Current is{} entry?SpriteMaskFrame.Parameters(entry):new();filling=true;expand.Value=p.Expand;feather.Value=p.Feather;threshold.Value=p.Threshold;halo.Value=p.Defringe;residue.Value=p.MinimumComponent;outline.Value=p.Outline;borderColor.Color=new(p.OutlineR/255f,p.OutlineG/255f,p.OutlineB/255f,p.OutlineA/255f);keyColor.Color=new(p.BackgroundR/255f,p.BackgroundG/255f,p.BackgroundB/255f);filling=false;}
    private void ParametersChanged(){if(filling||IsBusy||Current is null||borderColor is null)return;Push();Current["refinement"]=JsonSerializer.SerializeToNode(Controls());Edited([current]);}
    private void Edited(IEnumerable<string> keys){revision++;foreach(string key in keys)dirty.Add(key);Notify();RequestPreview();ScheduleCommit();}
    private void ApplyScope(){if(IsBusy||Current is null)return;Push();var p=Controls();var ids=Targets(refineScope.Selected).Select(s=>S(s,"instance_id")).ToArray();foreach(string id in ids)if(entries[id] is JsonObject entry)entry["refinement"]=JsonSerializer.SerializeToNode(p);Edited(ids);}
    private void Restore(){if(IsBusy)return;Push();var ids=Targets(refineScope.Selected).Select(s=>S(s,"instance_id")).ToArray();foreach(string id in ids)if(entries[id] is JsonObject entry){entry.Remove("refinement");entry.Remove("local_corrections");}FillParameters();Edited(ids);}
    private void History(bool forward){if(IsBusy)return;var from=forward?redo:undo;var to=forward?undo:redo;if(from.Count==0)return;to.Push(entries.ToJsonString());var restored=JsonNode.Parse(from.Pop())!.AsObject();var valid=sources.Select(s=>S(s,"instance_id")).ToHashSet();foreach(string id in restored.Select(p=>p.Key).Where(k=>!valid.Contains(k)).ToArray())restored.Remove(id);foreach(var(id,entry) in entries)if(valid.Contains(id)&&restored[id] is null)restored[id]=entry?.DeepClone();entries=restored;states.Clear();FillParameters();Edited(entries.Select(p=>p.Key).ToArray());Buttons();}
    public void Paint(Image mask){if(IsBusy||Current is null||rendered is null||renderedKey!=current)return;mask.Convert(Image.Format.L8);var values=mask.GetData();if(values.Length!=rendered.Mask.Length)return;Push();Current["local_corrections"]??=new JsonObject();var corrections=Current["local_corrections"]!.AsObject();for(int i=0;i<values.Length;i++)if(values[i]!=rendered.Mask[i])corrections[i.ToString()]=values[i];Edited([current]);}
    public void RequestPreview(){if(!Alive||!active)return;previewCancellation?.Cancel();previewCancellation?.Dispose();previewCancellation=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);_=PreviewAsync(previewCancellation.Token);}
    private async Task PreviewAsync(CancellationToken token){string id=current;var snapshot=Current?.DeepClone().AsObject();previewBusy=true;
        try{await Task.Delay(80,token);if(snapshot is null){rendered=null;renderedKey=id;PreviewReady?.Invoke(id,null);return;}var watch=Stopwatch.StartNew();var pixels=await SpriteMaskFrame.RenderAsync(snapshot,token);watch.Stop();if(!Alive||token.IsCancellationRequested||current!=id)return;rendered=pixels;renderedKey=id;renderMs=watch.Elapsed.TotalMilliseconds;PreviewReady?.Invoke(id,pixels);}
        catch(OperationCanceledException){}catch(Exception error){if(Alive)Message(error.Message,true);}finally{if(!token.IsCancellationRequested)previewBusy=false;}
    }
    private void ScheduleCommit(){int generation=revision;pendingCommit=CommitAfterDelay(generation);}
    private async Task CommitAfterDelay(int generation){try{await Task.Delay(180,lifetime.Token);if(generation==revision&&!processing)await PersistAsync();}catch(OperationCanceledException){}catch(Exception error){if(Alive)Message(error.Message,true);}}
    private async Task PersistAsync(){
        int generation=revision;foreach(string id in dirty.ToArray()){
            if(entries[id] is not JsonObject original){dirty.Remove(id);continue;}var snapshot=original.DeepClone().AsObject();var watch=Stopwatch.StartNew();var pixels=await SpriteMaskFrame.RenderAsync(snapshot,lifetime.Token);watch.Stop();if(!Alive||generation!=revision)return;
            string shortId=id.Length>6?id[..6]:id;string directory=Path.Combine(ProjectRoot,"PrivateReview/SpriteEngineRefinements",DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+shortId);Directory.CreateDirectory(directory);
            string mask=Path.Combine(directory,"mask.png"),rgba=Path.Combine(directory,"rgba.png");using var a=Image.CreateFromData(pixels.Width,pixels.Height,false,Image.Format.L8,pixels.Mask);using var b=Image.CreateFromData(pixels.Width,pixels.Height,false,Image.Format.Rgba8,pixels.Rgba);
            if(a.SavePng(mask)!=Error.Ok||b.SavePng(rgba)!=Error.Ok)throw new IOException("Não foi possível gravar as máscaras refinadas.");original["mask"]=mask;original["rgba"]=rgba;original["refinement_ms"]=watch.Elapsed.TotalMilliseconds;dirty.Remove(id);
        }if(Alive&&generation==revision)Notify(false);
    }
    public async Task FlushAsync(){await pendingCommit;if(dirty.Count>0)await PersistAsync();}
    public string Diagnostics()=>JsonSerializer.Serialize(new{Busy=IsBusy,Processing=processing,PreviewBusy=previewBusy,Pending=HasPendingChanges,Connected=discovery["connected"]?.GetValue<bool>()==true,Connection=connection.Text,CurrentInstance=current,SourceCount=sources.Count,UniqueSources=sources.Select(s=>S(s,"source_index")).Distinct().Count(),Engine=lastEngine,Entries=entries,States=states,Undo=undo.Count,Redo=redo.Count,Status=status.Text});
    public string Command(string json){var q=JsonNode.Parse(json)!.AsObject();string op=S(q,"op");if(IsBusy&&op!="cancel")throw new InvalidOperationException("Cancele ou aguarde o processamento.");switch(op){
        case "connect":_=ConnectAsync();break;case "process":_=ProcessAsync();break;case "cancel":operation?.Cancel();break;
        case "engine":int index=Enumerable.Range(0,engine.ItemCount).FirstOrDefault(i=>engine.GetItemMetadata(i).AsString()==S(q,"id")&&!engine.IsItemDisabled(i),-1);if(index<0)throw new ArgumentException("Motor indisponível.");engine.Select(index);engine.EmitSignal(OptionButton.SignalName.ItemSelected,(long)index);break;
        case "process_scope":processScope.Select(q["index"]!.GetValue<int>());break;
        case "parameters":if(Current is null)throw new InvalidOperationException("Processe o frame primeiro.");var p=q["parameters"]!.Deserialize<SpriteMaskParameters>()!;p.Validate();Push();Current["refinement"]=JsonSerializer.SerializeToNode(p);FillParameters();Edited([current]);break;
        case "scope":refineScope.Select(q["index"]!.GetValue<int>());ApplyScope();break;
        case "undo":History(false);break;case "redo":History(true);break;case "restore":Restore();break;
        case "apply":_=FlushAsync();break;default:throw new ArgumentException("Operação integrada desconhecida.");}return Diagnostics();}
    public override void _ExitTree(){disposed=true;operation?.Cancel();previewCancellation?.Cancel();lifetime.Cancel();lifetime.Dispose();}
}
