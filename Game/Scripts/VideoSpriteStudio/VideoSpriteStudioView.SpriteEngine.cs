using Godot;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public partial class VideoSpriteStudioView {
    private InlineSpriteEngineEditor? inlineEngine;
    private TabContainer studioTabs=null!;
    private int maskSessionGeneration;
    private bool CropActive=>HasWorkbench ? poseRig!.WorkspaceStage==1&&!poseRig.WorkspaceParts : studioTabs is not null&&studioTabs.CurrentTab==2;
    private bool SequenceLocked=>inlineEngine?.InferenceRunning==true;
    private async Task LoadInitialStudioAsync(){
        string singleImageArg=OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--video-studio-image="))?["--video-studio-image=".Length..]??"";
        if(singleImageArg.Length>0)await Import([singleImageArg],singleImage:true);
        else if(InitialSession.Length>0)await LoadSessionAsync(InitialSession);else if(DemoSource.Length>0)await Import([DemoSource]);
        if(!disposed)OpenPoseRigFromArguments();
        if(!disposed&&OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--pose-workbench-audit=")) is{} workspaceAudit)
            _=RunWorkbenchAudit(workspaceAudit["--pose-workbench-audit=".Length..]);
        if(!disposed&&OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--single-image-audit=")) is{} singleImageAudit)
            _=RunSingleImageAudit(singleImageAudit["--single-image-audit=".Length..]);
        if(!disposed&&IsInsideTree()&&session is not null&&OS.GetCmdlineUserArgs().Contains("--sprite-engine")){
            GetWindow().Mode=Window.ModeEnum.Windowed;GetWindow().Title="Threadbound — Video to Sprite Studio";OpenSpriteEngine();
        }
    }
    private Control BuildInlineCropTab(TabContainer tabs){
        var sc=new ScrollContainer{Name="Recorte · IA",HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled};tabs.AddChild(sc);
        var margin=new MarginContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};foreach(string side in new[]{"left","right","top","bottom"})margin.AddThemeConstantOverride("margin_"+side,12);sc.AddChild(margin);
        var column=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};margin.AddChild(column);
        // Added once to its final context by BuildContextualWorkbench; no live controller is reparented.
        inlineEngine=new InlineSpriteEngineEditor{ProjectRoot=ProjectRoot};
        inlineEngine.DocumentChanged+=(document,pixels)=>{
            if(session is null)return;var merged=Settings["sprite_engine"]?.DeepClone().AsObject()??new();
            bool upgrade=merged["mode"]?.ToString()!=document["mode"]?.ToString();foreach(var(key,value) in document)merged[key]=value?.DeepClone();Settings["sprite_engine"]=merged;
            if(pixels||upgrade){Invalidate();if(Selected.Count>0)ShowInlineFallback();Say("Recorte atualizado na prévia RESULTADO · preparar sprites mantém o alinhamento e a exportação existentes.");}else if(CropActive)UpdateInlineOnion();UpdateMaskBadges();
        };
        inlineEngine.StateChanged+=UpdateMaskBadges;
        inlineEngine.PreviewReady+=(id,pixels)=>{
            if(disposed||session is null||Selected.Count==0||SInstance(Selected[slot])!=id||RigFrameFile(slot) is not null||(!CropActive&&result is not null))return;
            if(pixels is null){ShowInlineFallback();return;}using var image=Image.CreateFromData(pixels.Width,pixels.Height,false,Image.Format.Rgba8,pixels.Rgba);
            output.Frame=ImageTexture.CreateFromImage(image);output.SourceImage=Image.LoadFromFile(Frames[Selected[slot]!["source_index"]!.GetValue<int>()]!["file"]!.ToString());output.Mask?.Dispose();output.Mask=Image.CreateFromData(pixels.Width,pixels.Height,false,Image.Format.L8,pixels.Mask);output.UpdateMask();
            output.ContentOffset=Vector2.Zero;output.ContentScale=Vector2.One;output.Pivot=null;output.Region=null;resultTitle.Text=$"RESULTADO · RGBA · instância {slot+1}/{Selected.Count}";UpdateInlinePreviewOptions();
        };
        inlineEngine.BrushChanged+=(mode,radius)=>{output.Tool=mode;output.BrushRadius=radius;};
        inlineEngine.PreviewOptionsChanged+=(bg,mode,active)=>{output.BackgroundMode=bg;output.ShowMask=active&&mode==2;UpdateInlinePreviewOptions();};
        output.MaskChanged+=mask=>{if(CropActive)inlineEngine.Paint(mask);};
        var oldToggle=new CheckButton{Name="LegacyCutToggle",Text="Ferramentas anteriores / seleção automática"};column.AddChild(oldToggle);
        var legacy=new Control{Name="LegacyCutTools",Visible=false,CustomMinimumSize=new(550,620),SizeFlagsHorizontal=SizeFlags.ExpandFill};column.AddChild(legacy);oldToggle.Toggled+=v=>legacy.Visible=v;
        return legacy;
    }
    private void UpdateInlinePreviewOptions(){
        if(!CropActive||inlineEngine is null||output.Frame is null)return;int mode=inlineEngine.PreviewMode;
        if(mode==1&&output.Mask is not null){using var image=(Image)output.Mask.Duplicate();image.Convert(Image.Format.Rgba8);output.Frame=ImageTexture.CreateFromImage(image);output.ShowMask=false;}
        output.QueueRedraw();
    }
    private static string SInstance(JsonNode? frame)=>frame?["instance_id"]?.ToString()??"";
    private void EnsureSequenceInstances(){
        if(session is null)return;var seen=new HashSet<string>();foreach(var node in Selected){var frame=node!.AsObject();string old=SInstance(frame);if(old.Length==0||!seen.Add(old)){
            string id=Guid.NewGuid().ToString("N");frame["instance_id"]=id;seen.Add(id);
            if(old.Length>0&&Settings["sprite_engine"]?["instances"]?[old] is{} entry)Settings["sprite_engine"]!["instances"]![id]=entry.DeepClone();
        }}
    }
    private void SyncInlineSequence(){
        if(inlineEngine is null||session is null)return;EnsureSequenceInstances();var sources=new JsonArray();
        foreach(var selected in Selected.OfType<JsonObject>()){
            int index=selected["source_index"]!.GetValue<int>();var source=new JsonObject{["source_index"]=index,["instance_id"]=selected["instance_id"]!.DeepClone(),["file"]=Frames[index]!["file"]!.DeepClone(),["marked"]=selected["marked"]?.DeepClone()??JsonValue.Create(false)};
            if(selected["pose_rig"] is not null)source["pose_derived"]=true;
            if(Settings["mask_overrides"]?[index.ToString()] is{} mask)source["mask"]=mask.DeepClone();sources.Add(source);
            if(inlineEngine.Entry(SInstance(selected))?["mask_original"] is{} originalMask)source["mask"]=originalMask.DeepClone();
        }
        inlineEngine.SetSequence(sources,Settings["sprite_engine"] as JsonObject??new(),sessionPath+"#"+maskSessionGeneration,Selected.Count>0&&RigFrameFile(slot) is null?SInstance(Selected[Math.Clamp(slot,0,Selected.Count-1)]):"");UpdateMaskBadges();
    }
    private void ShowInlineFallback(){
        if(session is null||Selected.Count==0){output.SetFrame(null);return;}int index=Selected[slot]!["source_index"]!.GetValue<int>();output.SetFrame(SourcePreviewFile(index));
        if(CropActive&&!playOutput&&RigFrameFile(slot) is string rigFile&&File.Exists(rigFile))output.SourceImage=Image.LoadFromFile(rigFile);
        output.ContentOffset=Vector2.Zero;output.ContentScale=Vector2.One;output.Previous=output.Next=null;output.Pivot=null;output.Region=null;output.GhostLayers.Clear();if(CropActive&&output.Onion)UpdateInlineOnion();
        resultTitle.Text=$"RESULTADO · {slot+1}/{Selected.Count} · origem {index+1}";
    }
    private void UpdateMaskBadges(){
        if(disposed||session is null||inlineEngine is null)return;
        for(int i=0;i<Math.Min(chosenButtons.Count,Selected.Count);i++)if(chosenButtons[i] is SpriteTimelineButton button){button.ProcessingState=inlineEngine.State(SInstance(Selected[i]));string label=RigFrameFile(i) is not null?"pose RGBA":button.ProcessingState switch{"ready"=>"concluído","processing"=>"processando","error"=>"erro",_=>"não processado"};button.TooltipText=button.TooltipText.Split("\nRecorte:")[0]+"\nRecorte: "+label;}
    }
    public void OpenSpriteEngine(){if(HasWorkbench)poseRig!.SetWorkspaceParts(false);else studioTabs.CurrentTab=2;source.ShowMask=false;SyncInlineSequence();inlineEngine?.Activate(true);GD.Print($"SPRITE_ENGINE_INLINE · {session?["selected"]?.AsArray().Count??0} instâncias · mesmas prévias do Studio");}
    private string SourcePreviewFile(int index){
        return InstancePreviewFile(slot,index);
    }
    private string InstancePreviewFile(int position,int index){
        if(RigFrameFile(position) is {} rig&&File.Exists(rig))return rig;
        string id=session is not null&&Selected.Count>position?SInstance(Selected[position]):"";var entry=inlineEngine?.Entry(id)??Settings["sprite_engine"]?["instances"]?[id]??Settings["sprite_engine"]?["frames"]?[index.ToString()];
        foreach(string field in new[]{"rgba","rgba_original"})if(entry?[field]?.GetValue<string>() is{} path&&File.Exists(path))return path;
        return Frames[index]!["file"]!.GetValue<string>();
    }
    private string? InstanceCutoutFile(int position,int index){
        if(RigFrameFile(position) is {} rig&&File.Exists(rig))return rig;
        string id=session is not null&&Selected.Count>position?SInstance(Selected[position]):"";
        var entry=inlineEngine?.Entry(id)??Settings["sprite_engine"]?["instances"]?[id]??Settings["sprite_engine"]?["frames"]?[index.ToString()];
        foreach(string field in new[]{"rgba","rgba_original"})if(entry?[field]?.GetValue<string>() is{} path&&File.Exists(path))return path;
        return null;
    }
    private void UpdateInlineOnion(){
        if(session is null||Selected.Count==0)return;
        output.Previous=slot>0?Tex(InstancePreviewFile(slot-1,Selected[slot-1]!["source_index"]!.GetValue<int>())):null;
        output.Next=slot+1<Selected.Count?Tex(InstancePreviewFile(slot+1,Selected[slot+1]!["source_index"]!.GetValue<int>())):null;
        output.PreviousOffset=output.NextOffset=Vector2.Zero;output.PreviousScale=output.NextScale=Vector2.One;output.QueueRedraw();
    }
    public string GetSpriteStudioIntegrationDiagnostics()=>new JsonObject{["busy"]=busy||inlineEngine?.IsBusy==true||inlineEngine?.HasPendingChanges==true,["session"]=sessionPath,["selected"]=session?["selected"]?.DeepClone(),["settings"]=session?["settings"]?.DeepClone(),["cursor"]=cursor,["slot"]=slot,["result"]=result?.DeepClone(),["export"]=lastExport?.DeepClone(),["engine_open"]=CropActive,["inline_engine"]=inlineEngine is null?null:JsonNode.Parse(inlineEngine.Diagnostics())}.ToJsonString();
    public string SpriteStudioCommand(string request){
        if(busy)throw new InvalidOperationException("Aguarde o processamento do Studio.");var q=JsonNode.Parse(request)!.AsObject();if(session is null&&q["op"]!.ToString() is not("import" or "load_session" or "open_engine"))throw new InvalidOperationException("Importe uma mídia ou abra uma sessão primeiro.");
        switch(q["op"]!.ToString()){
            case "import":_=Import(q["sources"]!.AsArray().Select(n=>n!.GetValue<string>()).ToArray());break;
            case "load_session":_=LoadSessionAsync(q["path"]!.GetValue<string>());break;
            case "save_session":SaveSession();break;case "open_engine":OpenSpriteEngine();break;
            case "prepare":_=PrepareAsync();break;case "export":Export();break;case "save_ready":SaveReady();break;
            case "select_instance":SelectChosen(q["index"]!.GetValue<int>());break;
            case "mark_instance":if(SequenceLocked)throw new InvalidOperationException("Cancele o lote para editar a sequência.");Selected[q["index"]!.GetValue<int>()]!["marked"]=q["marked"]!.GetValue<bool>();FillChosen();break;
            case "duplicate":DuplicateCurrent();break;case "remove":RemoveCurrent();break;case "move":Move(q["step"]!.GetValue<int>());break;
            case "engine":inlineEngine!.Command(q["request"]!.ToJsonString());break;
            default:throw new ArgumentException("Operação Studio desconhecida.");
        }return GetSpriteStudioIntegrationDiagnostics();
    }
}
