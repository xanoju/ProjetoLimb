using Godot;

namespace Threadbound.PoseRig;

/// <summary>Window-local presentation sizes. Artistic documents and viewport coordinates stay unchanged.</summary>
internal sealed partial class PoseRigEditor
{
    private Window? sizingWindow;
    private SceneTree? sizingTree;
    private bool sizingQueued;
    private Vector2I previousSizingWindow;
    private float workspaceUiScale=1;

    private void InitializeWorkbenchSizing()
    {
        sizingWindow=GetWindow();sizingTree=GetTree();
        sizingWindow.SizeChanged+=QueueWorkbenchSizing;
        sizingTree.NodeAdded+=WorkbenchControlAdded;
        QueueWorkbenchSizing();
    }

    private void WorkbenchControlAdded(Node node)
    {
        if(node is Control&&IsAncestorOf(node))QueueWorkbenchSizing();
    }

    private void QueueWorkbenchSizing()
    {
        if(sizingQueued||!IsInsideTree())return;
        sizingQueued=true;
        Callable.From(()=>
        {
            sizingQueued=false;
            if(GodotObject.IsInstanceValid(this)&&IsInsideTree()&&!IsQueuedForDeletion())ApplyWorkbenchSizing();
        }).CallDeferred();
    }

    private void DetachWorkbenchSizing()
    {
        if(sizingWindow is not null&&GodotObject.IsInstanceValid(sizingWindow))sizingWindow.SizeChanged-=QueueWorkbenchSizing;
        if(sizingTree is not null&&GodotObject.IsInstanceValid(sizingTree))sizingTree.NodeAdded-=WorkbenchControlAdded;
    }

    private int UiSize(float pixels)=>Math.Max(1,Mathf.RoundToInt(pixels*workspaceUiScale));

    private static int LabelReferenceSize(Control control)
    {
        int old=control.HasThemeFontSizeOverride("font_size")?control.GetThemeFontSize("font_size"):16;
        return old switch{<=13=>16,14=>18,15=>18,16=>20,18=>22,20=>26,22=>28,>=29=>36,_=>old+3};
    }

    private void ApplyWorkbenchSizing()
    {
        if(sizingWindow is null||workspaceSteps.Length==0)return;
        var size=sizingWindow.Size;
        workspaceUiScale=Math.Max(.88f,Math.Min(size.X/1920f,size.Y/1080f));
        bool compact=size.X<1600;
        foreach(var control in StudioWorkbenchUi.Walk(this).OfType<Control>().ToArray())
        {
            // Modal windows own their layout; embedded completion panels use this workbench's window.
            if(control.GetWindow()!=sizingWindow)continue;
            ScaleWorkbenchStyles(control);
            if(control.Name=="WorkbenchMark")control.CustomMinimumSize=new Vector2(UiSize(52),UiSize(60));
            if(control.Name=="WorkbenchInsets")
                foreach(string side in new[]{"left","right","top","bottom"})control.AddThemeConstantOverride("margin_"+side,UiSize(10));
            if(control is Godot.Label or Godot.Button or LineEdit or TextEdit)
            {
                if(!control.HasMeta("workbench_reference_font"))
                {
                    int reference=control switch
                    {
                        CheckBox or CheckButton=>18,
                        Button b when b.Text.StartsWith("▸")||b.Text.StartsWith("▾")=>18,
                        Godot.Button=>20,
                        LineEdit or TextEdit=>20,
                        _=>LabelReferenceSize(control)
                    };
                    control.SetMeta("workbench_reference_font",reference);
                }
                control.AddThemeFontSizeOverride("font_size",UiSize(control.GetMeta("workbench_reference_font").AsInt32()));
            }
            if(control is Button button)
            {
                if(button.Name.ToString().StartsWith("Stage")&&button.Name.ToString().Length==6)
                {
                    button.CustomMinimumSize=new Vector2(0,UiSize(76));
                    continue;
                }
                if(button is CheckBox&&button.Text.Length==0)continue; // frame-selection markers keep their fixed thumbnail slot
                if(!button.HasMeta("workbench_reference_minimum"))button.SetMeta("workbench_reference_minimum",button.CustomMinimumSize);
                var original=button.GetMeta("workbench_reference_minimum").AsVector2();
                float minimumHeight=UiSize(Math.Max(46,original.Y));
                float minimumWidth=original.X;
                if(button.Name.ToString().StartsWith("Layer_"))minimumHeight=UiSize(68);
                else if(button.Name.ToString().StartsWith("LayerVisibility_"))minimumWidth=UiSize(40);
                else if(button.GetParent() is HBoxContainer or HFlowContainer)
                {
                    minimumWidth=button is CheckBox or CheckButton?0:
                        Math.Max(UiSize(original.X),button.GetThemeFont("font").GetStringSize(button.Text,HorizontalAlignment.Left,-1,button.GetThemeFontSize("font_size")).X+UiSize(28));
                }
                button.CustomMinimumSize=new Vector2(minimumWidth,minimumHeight);
                if(button.GetParent() is VBoxContainer&&button is not (OptionButton or MenuButton or CheckBox or CheckButton))
                    FitWorkbenchCaption(button,minimumHeight);
            }
            else if(control is SpinBox spin)
            {
                spin.CustomMinimumSize=new Vector2(spin.CustomMinimumSize.X,UiSize(50));
                // SpinBox's LineEdit is an internal child and is not returned by the regular node walk.
                spin.GetLineEdit().AddThemeFontSizeOverride("font_size",UiSize(22));
                ScaleWorkbenchStyles(spin.GetLineEdit());
            }
            else if(control is LineEdit line&&line.GetParent() is not SpinBox)line.CustomMinimumSize=new Vector2(line.CustomMinimumSize.X,UiSize(48));
            if(control is VBoxContainer column&&!control.HasMeta("workbench_reference_spacing"))
                control.SetMeta("workbench_reference_spacing",column.GetThemeConstant("separation"));
            if(control is VBoxContainer spacing&&control.HasMeta("workbench_reference_spacing"))
                spacing.AddThemeConstantOverride("separation",UiSize(Math.Max(7,spacing.GetMeta("workbench_reference_spacing").AsInt32())));
        }
        // More presence at 1080p/1440p; compact windows retain usable font sizes and scroll their lists.
        workspaceLayers.CustomMinimumSize=new Vector2(compact?276:UiSize(340),0);
        workspaceProperties.CustomMinimumSize=new Vector2(compact?344:UiSize(400),0);
        if(previousSizingWindow!=size)
        {
            previousSizingWindow=size;
            // Existing offsets still let the user enlarge a panel; minimums follow the readable design size.
            workspaceSplit.QueueSort();workspaceRightSplit.QueueSort();
        }
        foreach(var row in layerRows.GetChildren().OfType<HBoxContainer>())
        {
            row.CustomMinimumSize=new Vector2(0,UiSize(68));
            foreach(var thumbnail in row.GetChildren().OfType<TextureRect>())thumbnail.CustomMinimumSize=new Vector2(UiSize(52),UiSize(60));
        }
        layerRows.AddThemeConstantOverride("separation",UiSize(7));
        help.Visible=size.Y>=800; // tooltips and ? remain available in compact windows
        foreach(var stage in workspaceSteps)
            if(stage.GetNodeOrNull<MarginContainer>("StageContent") is{} inset)
                foreach(string side in new[]{"left","right"})inset.AddThemeConstantOverride("margin_"+side,UiSize(15));
        // Use the existing title font for stronger button labels, scoped to this tool only.
        foreach(string type in new[]{"Button","MenuButton","OptionButton"})Theme.SetFont("font",type,IAPunkTheme.Title);
        Theme.DefaultFontSize=UiSize(18);
        Theme.SetConstant("separation","HBoxContainer",UiSize(6));
        foreach(string type in new[]{"GridContainer","HFlowContainer"})
            foreach(string axis in new[]{"h_separation","v_separation"})Theme.SetConstant(axis,type,UiSize(6));
    }

    private void RefreshScaledStyles(Control control)
    {
        control.RemoveMeta("workbench_styles_at_scale");
        foreach(string name in new[]{"panel","normal","hover","pressed","hover_pressed","disabled","focus","read_only","scroll","scroll_focus","grabber","grabber_highlight","grabber_pressed"})
        {
            control.RemoveMeta("workbench_original_style_"+name);
            control.RemoveMeta("workbench_style_scale_"+name);
        }
        if(GodotObject.IsInstanceValid(this)&&IsInsideTree())ScaleWorkbenchStyles(control);
    }

    private void ScaleWorkbenchStyles(Control control)
    {
        if(control.HasMeta("workbench_styles_at_scale")&&Math.Abs(control.GetMeta("workbench_styles_at_scale").AsDouble()-workspaceUiScale)<.0001)return;
        foreach(string name in new[]{"panel","normal","hover","pressed","hover_pressed","disabled","focus","read_only","scroll","scroll_focus","grabber","grabber_highlight","grabber_pressed"})
        {
            if(!control.HasThemeStylebox(name))continue;
            string originalKey="workbench_original_style_"+name,scaleKey="workbench_style_scale_"+name;
            if(control.HasMeta(scaleKey)&&Math.Abs(control.GetMeta(scaleKey).AsDouble()-workspaceUiScale)<.0001)continue;
            if(!control.HasMeta(originalKey))control.SetMeta(originalKey,control.GetThemeStylebox(name).Duplicate());
            var original=(StyleBox)control.GetMeta(originalKey).AsGodotObject();
            var scaled=(StyleBox)original.Duplicate();
            foreach(Side side in new[]{Side.Left,Side.Top,Side.Right,Side.Bottom})
            {
                scaled.SetContentMargin(side,Math.Max(0,original.GetContentMargin(side))*workspaceUiScale);
                if(scaled is StyleBoxTexture texture&&original is StyleBoxTexture sourceTexture)
                    texture.SetTextureMargin(side,sourceTexture.GetTextureMargin(side)*workspaceUiScale);
                if(scaled is StyleBoxFlat flat&&original is StyleBoxFlat sourceFlat)
                    flat.SetBorderWidth(side,Mathf.RoundToInt(sourceFlat.GetBorderWidth(side)*workspaceUiScale));
            }
            control.AddThemeStyleboxOverride(name,scaled);control.SetMeta(scaleKey,workspaceUiScale);
        }
        control.SetMeta("workbench_styles_at_scale",workspaceUiScale);
    }

    private void FitWorkbenchCaption(Button button,float minimumHeight)
    {
        var label=button.GetNodeOrNull<Godot.Label>("WorkbenchCaption");
        if(label is null)
        {
            label=new Godot.Label{Name="WorkbenchCaption",MouseFilter=MouseFilterEnum.Ignore,
                AutowrapMode=TextServer.AutowrapMode.WordSmart,HorizontalAlignment=button.Alignment,VerticalAlignment=VerticalAlignment.Center};
            label.SetMeta("workbench_reference_font",button.GetMeta("workbench_reference_font"));
            label.AddThemeFontOverride("font",IAPunkTheme.Title);
            button.AddChild(label);label.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            foreach(string color in new[]{"font_color","font_hover_color","font_pressed_color","font_focus_color","font_disabled_color"})
                button.AddThemeColorOverride(color,Colors.Transparent);
            var caption=label;
            button.Draw+=()=>
            {
                if(caption.Text!=button.Text)caption.Text=button.Text;
                bool isAccordion=button.HasMeta("iapunk_accordion")&&button.GetMeta("iapunk_accordion").AsBool();
                bool darkInk=(button.HasMeta("iapunk_dark_ink")&&button.GetMeta("iapunk_dark_ink").AsBool())
                    ||(button.ToggleMode&&button.ButtonPressed&&!isAccordion)
                    ||(!button.HasMeta("iapunk_dark_ink")&&button.ButtonPressed&&!isAccordion);
                caption.Modulate=button.Disabled?new Color("a5a9ac")
                    :button.HasMeta("iapunk_custom_tint")?button.GetMeta("iapunk_custom_tint").AsColor()
                    :darkInk?IAPunkTheme.InkText:IAPunkTheme.Paper;
            };
        }
        int font=button.GetThemeFontSize("font_size");
        label.Text=button.Text;label.AddThemeFontSizeOverride("font_size",font);
        label.OffsetLeft=UiSize(12);label.OffsetRight=-UiSize(12);
        label.OffsetTop=UiSize(6);label.OffsetBottom=-UiSize(6);
        float width=Math.Max(UiSize(80),button.Size.X-UiSize(24));
        int lines=1;string line="";
        foreach(string word in button.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries))
        {
            string candidate=line.Length==0?word:line+" "+word;
            if(line.Length>0&&IAPunkTheme.Title.GetStringSize(candidate,HorizontalAlignment.Left,-1,font).X>width){lines++;line=word;}
            else line=candidate;
        }
        button.CustomMinimumSize=new Vector2(button.CustomMinimumSize.X,Math.Max(minimumHeight,lines*IAPunkTheme.Title.GetHeight(font)+UiSize(14)));
    }

    private void AddStageCaption(Button button,int index,string title,string caption)
    {
        foreach(string state in new[]{"font_color","font_hover_color","font_pressed_color","font_focus_color","font_disabled_color"})
            button.AddThemeColorOverride(state,Colors.Transparent);
        var inset=new MarginContainer{Name="StageContent",MouseFilter=MouseFilterEnum.Ignore};
        button.AddChild(inset);inset.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        inset.AddThemeConstantOverride("margin_top",10);inset.AddThemeConstantOverride("margin_bottom",10);
        var row=StudioWorkbenchUi.Row(inset);row.MouseFilter=MouseFilterEnum.Ignore;row.AddThemeConstantOverride("separation",12);
        var number=StudioWorkbenchUi.Heading(row,$"{index+1:00}",30);number.Name="StageIndex"+index;
        number.SetMeta("workbench_reference_font",30);number.VerticalAlignment=VerticalAlignment.Center;
        var text=StudioWorkbenchUi.Column(row);text.MouseFilter=MouseFilterEnum.Ignore;text.SizeFlagsVertical=SizeFlags.ShrinkCenter;
        text.AddThemeConstantOverride("separation",2);text.SetMeta("workbench_reference_spacing",2);
        var name=StudioWorkbenchUi.Text(text,title,22);name.Name="StageName"+index;
        name.AddThemeFontOverride("font",IAPunkTheme.Title);name.SetMeta("workbench_reference_font",22);name.ClipText=true;
        var hint=StudioWorkbenchUi.Text(text,caption,14);hint.Name="StageHint"+index;hint.SetMeta("workbench_reference_font",14);hint.ClipText=true;
        hint.AddThemeColorOverride("font_color",new Color("b8c4ca"));
    }
}
