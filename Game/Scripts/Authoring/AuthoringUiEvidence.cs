using Godot;
using System.Text.Json;
using System.Text.Json.Nodes;

/// <summary>Opt-in, isolated evidence capture for the real authoring controls.</summary>
internal static class AuthoringUiEvidence
{
    internal static IEnumerable<Node> Walk(Node node)
    {
        yield return node;
        foreach (var child in node.GetChildren()) foreach (var item in Walk(child)) yield return item;
    }
    internal static string CopyLibrary(string directory)
    {
        Directory.CreateDirectory(directory);
        var target=Path.Combine(directory,"CharacterLibrary");
        if(Directory.Exists(target))throw new IOException("Use a fresh evidence directory.");
        Directory.CreateDirectory(target);
        foreach(var file in Directory.GetFiles(ProjectSettings.GlobalizePath("res://CharacterLibrary"),"*.json"))
            File.Copy(file,Path.Combine(target,Path.GetFileName(file)),false);
        return target;
    }
    internal static async Task Settle(Node owner,int frames=8)
    {
        for(int i=0;i<frames;i++)await owner.ToSignal(owner.GetTree(),SceneTree.SignalName.ProcessFrame);
        await owner.ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
    }
    internal static async Task Click(Node owner,Control target)
    {
        for(Node? p=target.GetParent();p is not null;p=p.GetParent())
            if(p is ScrollContainer scroll)scroll.EnsureControlVisible(target);
        await Settle(owner);
        var at=target.GetGlobalTransformWithCanvas()*(target.Size/2);
        owner.GetViewport().PushInput(new InputEventMouseMotion{Position=at,GlobalPosition=at});
        owner.GetViewport().PushInput(new InputEventMouseButton{Position=at,GlobalPosition=at,ButtonIndex=MouseButton.Left,Pressed=true});
        owner.GetViewport().PushInput(new InputEventMouseButton{Position=at,GlobalPosition=at,ButtonIndex=MouseButton.Left,Pressed=false});
        await Settle(owner);
    }
    internal static async Task Number(Node owner,SpinBox spin,double value)
    {
        await Click(owner,spin.GetLineEdit());
        spin.GetLineEdit().Text=value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        owner.GetViewport().PushInput(new InputEventKey{Keycode=Key.Enter,Pressed=true});
        owner.GetViewport().PushInput(new InputEventKey{Keycode=Key.Enter,Pressed=false});
        await Settle(owner);
    }
    internal static async Task DragDivider(Node owner,SplitContainer split,float distance)
    {
        var grip=split.GetDragAreaControls()[0];await Settle(owner);
        var from=grip.GetGlobalTransformWithCanvas()*(grip.Size/2);var to=from+new Vector2(distance,0);
        owner.GetViewport().PushInput(new InputEventMouseMotion{Position=from,GlobalPosition=from});
        owner.GetViewport().PushInput(new InputEventMouseButton{Position=from,GlobalPosition=from,ButtonIndex=MouseButton.Left,Pressed=true});
        owner.GetViewport().PushInput(new InputEventMouseMotion{Position=to,GlobalPosition=to,Relative=to-from,ButtonMask=MouseButtonMask.Left});
        owner.GetViewport().PushInput(new InputEventMouseButton{Position=to,GlobalPosition=to,ButtonIndex=MouseButton.Left,Pressed=false});
        await Settle(owner);
    }
    internal static List<string> LayoutIssues(Control owner)
    {
        var issues=new List<string>();var view=owner.GetViewport().GetVisibleRect();
        foreach(var c in Walk(owner).OfType<Godot.Button>().Where(c=>c.IsVisibleInTree()&&c.GetWindow()==owner.GetWindow()))
        {
            var tr=c.GetGlobalTransformWithCanvas();var rect=new Rect2(tr*Vector2.Zero,tr*c.Size-tr*Vector2.Zero);
            bool clipped=false;
            for(Node? parent=c.GetParent();parent is not null;parent=parent.GetParent())
                if(parent is ScrollContainer sc){var st=sc.GetGlobalTransformWithCanvas();var sr=new Rect2(st*Vector2.Zero,st*sc.Size-st*Vector2.Zero);if(!sr.Grow(3).Encloses(rect))clipped=true;}
            if(clipped||!rect.HasArea())continue;
            if(!view.Grow(3).Encloses(rect))issues.Add(c.Name+" outside viewport");
            if(rect.Size.Y<30)issues.Add(c.Name+" target smaller than 30 px");
        }
        return issues;
    }
    internal static async Task Capture(Control owner,string directory,string name)
    {
        await Settle(owner);
        var file=Path.Combine(directory,name+".png");
        if(File.Exists(file))throw new IOException("Evidence exists: "+file);
        owner.GetViewport().GetTexture().GetImage().SavePng(file);
        var inventory=new JsonArray();
        foreach(var c in Walk(owner).OfType<Control>().Where(c=>c.IsVisibleInTree()))
        {
            var rect=c.GetGlobalRect();var p=c.GetGlobalTransformWithCanvas()*Vector2.Zero;
            string text=c switch{Godot.Button b=>b.Text,Godot.Label l=>l.Text,LineEdit l=>l.Text,TextEdit t=>t.Text,_=>""};
            inventory.Add(new JsonObject{["name"]=c.Name.ToString(),["type"]=c.GetClass(),["text"]=text,["path"]=c.GetPath().ToString(),
                ["x"]=p.X,["y"]=p.Y,["width"]=rect.Size.X,["height"]=rect.Size.Y,["font"]=c.GetThemeFontSize("font_size"),["help"]=c.TooltipText});
        }
        File.WriteAllText(Path.Combine(directory,name+".json"),inventory.ToJsonString(new JsonSerializerOptions{WriteIndented=true}));
    }
    internal static async Task Matrix(Control owner,string directory)
    {
        foreach(var size in new[]{new Vector2I(1366,768),new Vector2I(1920,1080),new Vector2I(2560,1440),new Vector2I(3840,2160)})
        {
            owner.GetWindow().Size=size;
            await Capture(owner,directory,$"real-{size.X}x{size.Y}");
        }
        GD.Print("AUTHORING_CAPTURE_OK "+directory);
        owner.GetTree().Quit();
    }
    internal static async void CaptureLiveWhenRequested(Control owner)
    {
        string? file=OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--authoring-live-capture="))?["--authoring-live-capture=".Length..];
        if(file is null)return;
        try{
            await owner.ToSignal(owner.GetTree().CreateTimer(1.5),SceneTreeTimer.SignalName.Timeout);
            await Settle(owner);if(File.Exists(file))throw new IOException("Capture already exists.");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);owner.GetViewport().GetTexture().GetImage().SavePng(file);GD.Print("LIVE_AUTHORING_CAPTURE "+file);
        }catch(Exception e){GD.PushWarning("Live authoring capture: "+e.Message);}
    }
}
