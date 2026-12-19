using Godot;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using System.Net.Http;

/// <summary>Native acceptance test; run only from its uniquely generated isolated project.</summary>
public partial class InlineStudioAuditHost:Control {
    string root="",folder="",video="";VideoSpriteStudioView studio=null!;
    readonly List<string> checks=new();
    JsonObject State()=>JsonNode.Parse(studio.GetSpriteStudioIntegrationDiagnostics())!.AsObject();
    JsonObject Engine()=>State()["inline_engine"]!.AsObject();
    JsonArray Selected()=>State()["selected"]!.AsArray();
    JsonObject Entries()=>Engine()["Entries"]!.AsObject();
    string Id(int index)=>Selected()[index]!["instance_id"]!.ToString();
    void Command(object q)=>studio.SpriteStudioCommand(JsonSerializer.Serialize(q));
    void EngineCommand(object q)=>Command(new{op="engine",request=q});
    T Find<T>(string name) where T:Node=>GetTree().Root.FindChild(name,true,false) as T??throw new Exception("Node missing: "+name);
    void Need(bool yes,string label){if(!yes)throw new Exception(label);checks.Add(label);GD.Print("PASS "+label);}
    void Data(string name,object data)=>File.WriteAllText(Path.Combine(folder,name+".json"),JsonSerializer.Serialize(data,new JsonSerializerOptions{WriteIndented=true}));
    static string Hash(string path){using var file=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(file));}
    async Task Frames(int n=3){for(int i=0;i<n;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);}
    async Task Wait(Func<bool> yes,string label){var timer=Stopwatch.StartNew();while(!yes()){if(timer.Elapsed.TotalMinutes>10)throw new TimeoutException(label+" · "+State().ToJsonString());await Frames(3);}}
    async Task Idle(){await Frames(6);await Wait(()=>State()["busy"]?.GetValue<bool>()!=true&&Engine()["PreviewBusy"]?.GetValue<bool>()!=true,"Studio idle");await Frames(4);}
    Vector2 Point(Control c)=>GetViewport().GetFinalTransform()*(c.GetGlobalTransformWithCanvas()*(c.Size*.5f));
    async Task EnsureVisible(Control c){for(Node? n=c.GetParent();n is not null;n=n.GetParent())if(n is ScrollContainer scroll)scroll.EnsureControlVisible(c);await Frames();Need(c.IsVisibleInTree(),"Visible native control: "+c.Name);}
    async Task Click(Control c){await EnsureVisible(c);Vector2 p=Point(c);Input.ParseInputEvent(new InputEventMouseMotion{Position=p,GlobalPosition=p});await Frames(1);Input.ParseInputEvent(new InputEventMouseButton{Position=p,GlobalPosition=p,ButtonIndex=MouseButton.Left,Pressed=true,ButtonMask=MouseButtonMask.Left});await Frames(2);Input.ParseInputEvent(new InputEventMouseButton{Position=p,GlobalPosition=p,ButtonIndex=MouseButton.Left,Pressed=false});await Frames();}
    async Task Click(string name)=>await Click(Find<Control>(name));
    async Task Drag(Control from,Control to){await EnsureVisible(from);await EnsureVisible(to);Vector2 a=Point(from),b=Point(to);Input.ParseInputEvent(new InputEventMouseMotion{Position=a,GlobalPosition=a});await Frames();Input.ParseInputEvent(new InputEventMouseButton{Position=a,GlobalPosition=a,ButtonIndex=MouseButton.Left,Pressed=true,ButtonMask=MouseButtonMask.Left});await Frames();Vector2 previous=a;for(int i=1;i<=12;i++){Vector2 p=a.Lerp(b,i/12f);Input.ParseInputEvent(new InputEventMouseMotion{Position=p,GlobalPosition=p,Relative=p-previous,ButtonMask=MouseButtonMask.Left});previous=p;await Frames(2);}Input.ParseInputEvent(new InputEventMouseButton{Position=b,GlobalPosition=b,ButtonIndex=MouseButton.Left,Pressed=false});await Frames(6);}
    Control SourceButton(int i)=>(Control)Find<Control>("SourceFrameStrip").GetChild(i).GetChild(0);
    Control ChosenButton(int i)=>(Control)Find<Control>("ChosenFrameStrip").GetChild(i).GetChild(0);
    async Task Shot(string name){await Frames(10);using var image=GetViewport().GetTexture().GetImage();Need(image.SavePng(Path.Combine(folder,name+".png"))==Error.Ok,"Captured "+name);}
    IEnumerable<Node> Walk(Node n){yield return n;foreach(var child in n.GetChildren())foreach(var descendant in Walk(child))yield return descendant;}
    async Task Resize(int w,int h){GetWindow().Size=new(w,h);await Frames(12);Need(GetWindow().Size==new Vector2I(w,h),$"Native window {w}x{h}");}
    public override void _Ready(){_=Run();}
    async Task Run(){
        var config=JsonNode.Parse(File.ReadAllText(ProjectSettings.GlobalizePath("res://audit-config.json")))!;root=config["root"]!.ToString();folder=config["folder"]!.ToString();video=config["video"]!.ToString();
        try{
            studio=new VideoSpriteStudioView{ProjectRoot=root};AddChild(studio);GetWindow().Title="Threadbound — integrated Studio acceptance";
            Command(new{op="import",sources=new[]{video}});await Wait(()=>State()["selected"] is JsonArray&&State()["busy"]!.GetValue<bool>()==false,"MP4 imported");
            string session=State()["session"]!.ToString();var initial=JsonNode.Parse(File.ReadAllText(session))!;var hashes=initial["frames"]!.AsArray().ToDictionary(f=>f!["file"]!.ToString(),f=>Hash(f!["file"]!.ToString()));
            Need(hashes.Count==4,"Real extractor imported four MP4 frames");
            await Drag(SourceButton(0),Find<Control>("TimelineInsertEnd"));Need(Selected().Count==1,"Native source drag inserts first sequence frame");
            await Drag(SourceButton(2),Find<Control>("TimelineInsertEnd"));Need(Selected().Count==2,"Native source drag inserts chosen second origin");
            Command(new{op="select_instance",index=0});await Click("DuplicateChosenFrame");Need(Selected().Count==3&&Id(0)!=Id(1),"Duplicate has independent stable identity");string duplicate=Id(1);
            await Drag(ChosenButton(1),Find<Control>("TimelineInsertEnd"));Need(Id(2)==duplicate&&Selected()[1]!["source_index"]!.GetValue<int>()==2,"Native lower drag preserves identity and reorders duplicate");
            await Drag(SourceButton(1),Find<Control>("TimelineInsertEnd"));Need(Selected().Count==4,"Temporary source inserted before removal");
            Command(new{op="select_instance",index=3});Command(new{op="remove"});Need(Selected().Count==3&&!Selected().Any(f=>f!["source_index"]!.GetValue<int>()==1),"Removed source is absent from processing sequence");
            string a=Id(0),c=Id(1),b=Id(2);var ids=new[]{a,c,b};
            for(int i=0;i<3;i++){Command(new{op="select_instance",index=i});Find<SpinBox>("SequenceFrameDuration").Value=new[]{90,150,210}[i];}
            string selectedBefore=Selected().ToJsonString(),anchors=State()["settings"]!["anchors"]!.ToJsonString();
            await Click("OpenSpriteEngine");await Idle();Need(Walk(studio).OfType<VideoSpriteCanvas>().Count()==2,"Only original/result canvases exist in main Studio");Need(!Walk(studio).OfType<SpriteEnginePanel>().Any(),"Normal flow creates no separate Sprite Engine panel");
            Find<CheckButton>("InlineAdvanced").ButtonPressed=true;Find<LineEdit>("InlineAddress").Text="http://127.0.0.1:8192";await Click("InlineReconnect");await Idle();Need(!Engine()["Connected"]!.GetValue<bool>(),"Unused local port is reported disconnected without touching ComfyUI");Find<LineEdit>("InlineAddress").Text="http://127.0.0.1:8188";await Click("InlineReconnect");await Idle();Need(Engine()["Connected"]!.GetValue<bool>(),"Reconnect restores the active local instance");Find<CheckButton>("InlineAdvanced").ButtonPressed=false;
            await Resize(1280,800);await Shot("01-inline-1280x800");await Resize(1920,1080);await Shot("02-inline-1920x1080");await Resize(2048,1024);await Shot("03-inline-2048x1024");await Resize(1280,800);
            EngineCommand(new{op="engine",id="uniform"});Command(new{op="mark_instance",index=2,marked=true});EngineCommand(new{op="process_scope",index=1});await Click("InlineRemoveBackground");await Idle();
            Need(Entries().Count==1&&Entries()[b] is not null,"Marked-only scope changes only the selected duplicate");
            EngineCommand(new{op="process_scope",index=0});await Click("InlineRemoveBackground");await Idle();
            Need(Entries().Count==3,"Whole-sequence scope produces three instance results");Need(Entries()[a]!["cache_key"]!.ToString()==Entries()[b]!["cache_key"]!.ToString()&&Entries()[a]!["mask_original"]!.ToString()==Entries()[b]!["mask_original"]!.ToString(),"Duplicates reuse exactly one raw mask/cache identity");
            Need(Entries().All(p=>p.Value!["source_index"]!.GetValue<int>() is 0 or 2),"Unchosen and removed video frames were not processed");
            Command(new{op="select_instance",index=2});Find<SpinBox>("InlineExpand").Value=-2;await Idle();
            Need(Entries()[b]!["refinement"]!["Expand"]!.GetValue<int>()==-2&&Entries()[a]?["refinement"]?["Expand"]?.GetValue<int>() is not -2,"Duplicate refinement is independent");
            string changed=Entries()[b]!["mask"]!.ToString();Need(Hash(changed)!=Hash(Entries()[a]!["mask"]!.ToString()),"Independent duplicate alpha is written to different pixels");
            await Click("InlineUndo");await Idle();Need(Entries()[b]?["refinement"] is null,"Mask undo restores original parameters");await Click("InlineRedo");await Idle();Need(Entries()[b]!["refinement"]!["Expand"]!.GetValue<int>()==-2,"Mask redo restores refinement");
            var canvas=Find<VideoSpriteCanvas>("ResultPreview");var brush=Find<OptionButton>("InlineBrush");brush.Select(1);brush.EmitSignal(OptionButton.SignalName.ItemSelected,1L);Find<SpinBox>("InlineBrushRadius").Value=4;await Idle();
            Vector2 pixel=new(256,300);var rect=canvas.FrameRect;Vector2 p=GetViewport().GetFinalTransform()*(canvas.GetGlobalTransformWithCanvas()*(rect.Position+pixel/512*rect.Size));Input.ParseInputEvent(new InputEventMouseMotion{Position=p,GlobalPosition=p});await Frames();Input.ParseInputEvent(new InputEventMouseButton{Position=p,GlobalPosition=p,ButtonIndex=MouseButton.Left,Pressed=true,ButtonMask=MouseButtonMask.Left});await Frames();Input.ParseInputEvent(new InputEventMouseButton{Position=p,GlobalPosition=p,ButtonIndex=MouseButton.Left,Pressed=false});await Idle();
            Need(Entries()[b]?["local_corrections"] is JsonObject corrections&&corrections.Count>0,"Native result-canvas brush stores local corrections");Need(Entries()[a]?["local_corrections"] is null,"Brush does not affect the sibling duplicate");
            using(var erased=Image.LoadFromFile(Entries()[b]!["mask"]!.ToString()))Need(erased.GetPixel(256,300).R<.01f,"Remove brush clears the exact source-coordinate pixel");
            brush.Select(2);brush.EmitSignal(OptionButton.SignalName.ItemSelected,2L);Input.ParseInputEvent(new InputEventMouseMotion{Position=p,GlobalPosition=p});await Frames();Input.ParseInputEvent(new InputEventMouseButton{Position=p,GlobalPosition=p,ButtonIndex=MouseButton.Left,Pressed=true,ButtonMask=MouseButtonMask.Left});await Frames();Input.ParseInputEvent(new InputEventMouseButton{Position=p,GlobalPosition=p,ButtonIndex=MouseButton.Left,Pressed=false});await Idle();
            using(var restored=Image.LoadFromFile(Entries()[b]!["mask"]!.ToString()))Need(restored.GetPixel(256,300).R>.95f,"Restore brush reads original alpha and restores the pixel");
            await Click("InlineUndo");await Idle();using(var undone=Image.LoadFromFile(Entries()[b]!["mask"]!.ToString()))Need(undone.GetPixel(256,300).R<.01f,"Brush undo restores the erased pixel");await Click("InlineRedo");await Idle();using(var redone=Image.LoadFromFile(Entries()[b]!["mask"]!.ToString()))Need(redone.GetPixel(256,300).R>.95f,"Brush redo restores protected detail");brush.Select(0);brush.EmitSignal(OptionButton.SignalName.ItemSelected,0L);
            Command(new{op="select_instance",index=0});Find<SpinBox>("InlineOutline").Value=2;var tint=Find<ColorPickerButton>("InlineOutlineColor");tint.Color=new Color(.1f,.2f,.8f,1);tint.EmitSignal(ColorPickerButton.SignalName.ColorChanged,tint.Color);await Idle();
            using(var cut=Image.LoadFromFile(Entries()[a]!["mask"]!.ToString()))using(var rgba=Image.LoadFromFile(Entries()[a]!["rgba"]!.ToString())){bool outside=false;for(int yy=0;yy<cut.GetHeight()&&!outside;yy++)for(int xx=0;xx<cut.GetWidth()&&!outside;xx++)outside=rgba.GetPixel(xx,yy).A>.05f&&cut.GetPixel(xx,yy).R<.01f;Need(outside,"External outline is independent from cutout mask");}Need(Entries()[a]!["refinement"]!["OutlineB"]!.GetValue<int>()==204,"Outline color comes from the visual control");
            Command(new{op="mark_instance",index=0,marked=true});Command(new{op="mark_instance",index=1,marked=true});Command(new{op="mark_instance",index=2,marked=false});Command(new{op="select_instance",index=0});Find<SpinBox>("InlineThreshold").Value=75;EngineCommand(new{op="scope",index=1});await Idle();Need(Entries()[c]!["refinement"]!["Threshold"]!.GetValue<int>()==75&&Entries()[b]!["refinement"]!["Threshold"]!.GetValue<int>()!=75,"Marked batch refinement preserves unmarked instance");
            EngineCommand(new{op="scope",index=2});await Idle();Need(Entries().All(e=>e.Value!["refinement"]!["Threshold"]!.GetValue<int>()==75),"All-sequence refinement reaches each instance");await Click("InlineUndo");await Idle();Need(Entries()[b]!["refinement"]!["Threshold"]!.GetValue<int>()!=75,"Batch undo restores independent parameters");
            await Click("InlineRestore");await Idle();Need(Entries().All(e=>e.Value?["refinement"] is null&&e.Value?["local_corrections"] is null),"Restore original mask respects whole-sequence scope");await Click("InlineUndo");await Idle();Need(Entries()[b]?["local_corrections"] is not null,"Undo original-mask reset restores local corrections");
            var bg=Find<OptionButton>("InlineBackground");bg.Select(1);bg.EmitSignal(OptionButton.SignalName.ItemSelected,1L);await Shot("04-light-result");bg.Select(2);bg.EmitSignal(OptionButton.SignalName.ItemSelected,2L);await Shot("04-dark-result");
            var mode=Find<OptionButton>("InlinePreviewMode");mode.Select(1);mode.EmitSignal(OptionButton.SignalName.ItemSelected,1L);await Idle();await Shot("05-alpha-view");mode.Select(2);mode.EmitSignal(OptionButton.SignalName.ItemSelected,2L);await Idle();Need(canvas.ShowMask,"Mask overlay uses existing result viewport");await Shot("06-mask-overlay");mode.Select(0);mode.EmitSignal(OptionButton.SignalName.ItemSelected,0L);bg.Select(0);bg.EmitSignal(OptionButton.SignalName.ItemSelected,0L);await Idle();
            Command(new{op="select_instance",index=1});await Idle();var onion=Walk(studio).OfType<CheckBox>().Single(box=>box.Text=="Onion skin");onion.ButtonPressed=true;await Frames();Need(canvas.Onion&&canvas.Previous is not null&&canvas.Next is not null,"Onion Skin keeps both sequence neighbors in the integrated preview");await Shot("06-onion-preserved");onion.ButtonPressed=false;
            using(var http=new System.Net.Http.HttpClient()){var queue=JsonNode.Parse(await http.GetStringAsync("http://127.0.0.1:8188/queue"))!;bool free=queue["queue_running"]!.AsArray().Count==0&&queue["queue_pending"]!.AsArray().Count==0;
                if(free&&Engine()["Connected"]!.GetValue<bool>()){
                    foreach(string name in new[]{"Lucida","BiRefNet-general"}){EngineCommand(new{op="engine",id="comfy:BiRefNetRMBG:"+name});EngineCommand(new{op="process_scope",index=0});await Click("InlineRemoveBackground");await Idle();Need(Entries().Count==3&&Entries().All(e=>e.Value!["engine"]!.ToString()=="comfy:BiRefNetRMBG:"+name),"Real integration from inline UI: "+name);Data(name+"-real",Engine());Command(new{op="select_instance",index=0});await Idle();await Shot("07-"+name+"-inline");}
                }else Data("real-ai-skipped",new{reason="ComfyUI busy or unavailable; no heavy submission made"});
            }
            Need(Selected().Select(f=>f!["instance_id"]!.ToString()).SequenceEqual(ids),"Processing preserves order and stable IDs");Need(Selected().Select(f=>f!["duration_ms"]!.GetValue<int>()).SequenceEqual(new[]{90,150,210}),"Processing preserves individual timing");Need(State()["settings"]!["anchors"]!.ToJsonString()==anchors,"Processing preserves configured source anchors");
            Command(new{op="save_session"});await Idle();Command(new{op="load_session",path=session});await Idle();Need(Entries().Count==3&&Id(0)==a&&Id(2)==b,"Session reopen preserves instance associations");Need(Entries()[b]?["local_corrections"] is not null,"Session reopen preserves independent brush corrections");
            Command(new{op="select_instance",index=0});await Idle();using(var preview=Find<VideoSpriteCanvas>("ResultPreview").Frame!.GetImage()){preview.Convert(Image.Format.Rgba8);using var written=Image.LoadFromFile(Entries()[a]!["rgba"]!.ToString());written.Convert(Image.Format.Rgba8);Need(preview.GetData().SequenceEqual(written.GetData()),"Result viewport bytes equal persisted RGBA");}
            Find<TabContainer>("StudioSettingsTabs").CurrentTab=0;Command(new{op="prepare"});await Idle();Need(State()["result"] is JsonObject result&&result["frames"]!.AsArray().Count==3,"Existing alignment prepares all three instances");Find<TabContainer>("StudioSettingsTabs").CurrentTab=1;Command(new{op="select_instance",index=0});await Click(Walk(studio).OfType<Button>().Single(button=>button.Text=="CRIAR FANTASMA"));await Click(Walk(studio).OfType<Button>().Single(button=>button.Text=="APLICAR FANTASMA"));Need(Selected()[0]?["ghosts"] is JsonArray ghosts&&ghosts.Count==1,"Existing Afterimage controls create a ghost without changing coin data");Need(canvas.GhostLayers.Count>0,"Existing Afterimage layer is rendered in RESULTADO");await Shot("08-afterimage-preserved");Command(new{op="save_session"});await Idle();Command(new{op="export"});await Idle();Need(State()["export"] is JsonObject export&&Directory.Exists(export["directory"]!.ToString()),"Existing RGBA/GIF/Godot export succeeds");Data("export",State()["export"]!);Data("prepared",State()["result"]!);
            foreach(var(path,hash) in hashes)Need(Hash(path)==hash,"Original decoded PNG preserved: "+Path.GetFileName(path));
            Command(new{op="open_engine"});Command(new{op="select_instance",index=0});await Idle();await Shot("08-ready-for-inspection");Data("results",new{passed=true,checks,session,final=State()});GD.Print("INLINE_STUDIO_NATIVE_PASS "+folder);GetTree().Quit();
        }catch(Exception error){File.WriteAllText(Path.Combine(folder,"failure.txt"),error.ToString());if(studio is not null)Data("failure-state",State());Data("failed-checks",checks);GD.PushError(error.ToString());GD.Print("INLINE_STUDIO_NATIVE_FAIL "+folder);GetTree().Quit(1);}
    }
}
