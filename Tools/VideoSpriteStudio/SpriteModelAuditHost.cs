using Godot;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

/// <summary>Acceptance host copied only into a unique isolated Godot project.</summary>
public partial class SpriteModelAuditHost : Control {
    string folder = "", root = "", session = "";
    VideoSpriteStudioView studio = null!;
    readonly List<string> checks = new();
    JsonObject Studio() => JsonNode.Parse(studio.GetSpriteStudioIntegrationDiagnostics())!.AsObject();
    SpriteEnginePanel Panel() => GetTree().Root.FindChild("SpriteEnginePanel", true, false) as SpriteEnginePanel ?? throw new Exception("Missing panel");
    JsonObject Engine() => JsonNode.Parse(Panel().GetSpriteEngineDiagnostics())!.AsObject();
    void Data(string name, object value) => File.WriteAllText(Path.Combine(folder, name + ".json"), JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
    void Need(bool ok, string message) { if (!ok) throw new Exception(message); checks.Add(message); GD.Print("PASS " + message); }
    async Task Frames(int count = 3) { for (int i=0; i<count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task Wait(Func<bool> ready, string label) { var timer=Stopwatch.StartNew(); while (!ready()) { if (timer.Elapsed.TotalMinutes>10) throw new TimeoutException(label); await Frames(3); } }
    async Task Idle() { await Frames(8); await Wait(() => !Engine()["Busy"]!.GetValue<bool>() && !Engine()["PreviewBusy"]!.GetValue<bool>(), "Panel idle"); await Frames(5); }
    void Command(object request) => Panel().SpriteEngineCommand(JsonSerializer.Serialize(request));
    async Task Click(string name) {
        var control=GetTree().Root.FindChild(name,true,false) as Control ?? throw new Exception("Missing control: " + name);
        for (Node? p=control.GetParent(); p is not null; p=p.GetParent()) if (p is ScrollContainer scroll) scroll.EnsureControlVisible(control);
        await Frames(); Need(control.IsVisibleInTree(), "Native control visible: " + name);
        Vector2 point=GetViewport().GetFinalTransform()*(control.GetGlobalTransformWithCanvas()*(control.Size*.5f));
        Input.ParseInputEvent(new InputEventMouseMotion{Position=point,GlobalPosition=point}); await Frames();
        Input.ParseInputEvent(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Position=point,GlobalPosition=point,Pressed=true,ButtonMask=MouseButtonMask.Left}); await Frames();
        Input.ParseInputEvent(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Position=point,GlobalPosition=point,Pressed=false}); await Frames();
    }
    async Task Shot(string name) { await Frames(8); using var image=GetViewport().GetTexture().GetImage(); Need(image.SavePng(Path.Combine(folder,name+".png"))==Error.Ok,"Captured " + name); }
    public override void _Ready() { _=Run(); }
    async Task Run() {
        var config=JsonNode.Parse(File.ReadAllText(ProjectSettings.GlobalizePath("res://audit-config.json")))!;
        root=config["root"]!.ToString(); folder=config["folder"]!.ToString(); session=config["session"]!.ToString();
        try {
            GetWindow().Title="Threadbound — local Comfy model acceptance";
            studio=new VideoSpriteStudioView{ProjectRoot=root,InitialSession=session}; AddChild(studio);
            await Wait(()=>Studio()["selected"] is JsonArray && !Studio()["busy"]!.GetValue<bool>(),"Session loaded");
            Need(Studio()["selected"]!.AsArray().Count==3,"Prepared test session has three saved frames");
            string selected=Studio()["selected"]!.ToJsonString();
            await Click("OpenSpriteEngine"); await Idle();
            Data("connection",Engine());
            Need(Engine()["Connected"]!.GetValue<bool>(),"Godot Sprite Engine connected to active ComfyUI");
            foreach (string name in new[]{"Lucida","BiRefNet-general"}) {
                string id="comfy:BiRefNetRMBG:"+name;
                Command(new{op="engine",id}); Command(new{op="select_frames",sources=new[]{0,1,2}});
                await Click("SEProcess"); await Idle();
                var entries=Engine()["Entries"]!.AsObject();
                Need(entries.Count==3,"Three model results returned to Godot: " + name);
                foreach (var (index, entry) in entries) {
                    Need(entry!["engine"]!.ToString()==id,"Correct model on frame " + index + ": " + name);
                    Need(entry["cached"]!.GetValue<bool>(),"Reuse real Comfy inference cache: " + name + "/" + index);
                    using var image=Image.LoadFromFile(entry["rgba_original"]!.ToString());
                    Need(image.GetWidth()==512 && image.GetHeight()==512 && image.GetPixel(0,0).A<.01f,"Full RGBA canvas and transparent background: " + name + "/" + index);
                }
                Data(name+"-godot",Engine());
                for (int index=0; index<3; index++) { Command(new{op="preview",source_index=index}); await Idle(); await Shot(name+"-frame-"+index); }
            }
            // Leave the user's priority model in the newly created session.
            Command(new{op="engine",id="comfy:BiRefNetRMBG:Lucida"}); await Click("SEProcess"); await Idle();
            await Click("SEApply"); await Idle();
            Need(Studio()["selected"]!.ToJsonString()==selected,"Applying real masks preserves selection and timing");
            var canvas=GetTree().Root.FindChild("SEAfter",true,false) as VideoSpriteCanvas ?? throw new Exception("Missing RGBA canvas");
            int current=Engine()["CurrentIndex"]!.GetValue<int>();
            using(var texture=canvas.Frame!.GetImage()) {
                texture.Convert(Image.Format.Rgba8);
                using var output=Image.LoadFromFile(Studio()["settings"]!["sprite_engine"]!["frames"]![current.ToString()]!["rgba"]!.ToString());
                output.Convert(Image.Format.Rgba8); Need(texture.GetData().SequenceEqual(output.GetData()),"Godot preview RGBA equals applied PNG bytes");
            }
            await Click("SEClose");
            studio.SpriteStudioCommand("{\"op\":\"save_session\"}"); await Wait(()=>!Studio()["busy"]!.GetValue<bool>(),"Save session");
            studio.SpriteStudioCommand(JsonSerializer.Serialize(new{op="load_session",path=session})); await Wait(()=>!Studio()["busy"]!.GetValue<bool>(),"Reopen session");
            await Click("OpenSpriteEngine"); await Idle();
            Need(Engine()["Entries"]!.AsObject().Count==3,"Three real Comfy masks survive session reopen");
            Need(Engine()["Entries"]!.AsObject().All(p=>p.Value!["engine"]!.ToString()=="comfy:BiRefNetRMBG:Lucida"),"Lucida model metadata survives session reopen");
            Command(new{op="preview",source_index=0}); await Idle(); await Shot("ready-for-inspection");
            Data("results",new{passed=true,checks,session,final=Engine(),math_changed=false});
            GD.Print("SPRITE_MODEL_GODOT_PASS " + folder); GetTree().Quit();
        } catch(Exception error) {
            File.WriteAllText(Path.Combine(folder,"failure.txt"),error.ToString()); Data("failed-checks",checks);
            GD.PushError(error.ToString()); GD.Print("SPRITE_MODEL_GODOT_FAIL " + folder); GetTree().Quit(1);
        }
    }
}
