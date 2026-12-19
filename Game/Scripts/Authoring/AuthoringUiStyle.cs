using Godot;

/// <summary>Readable controls for the scaled authoring surface; never styles a combat SubViewport.</summary>
internal static class AuthoringUiStyle
{
    private static IEnumerable<Control> Controls(Node n)
    {
        if(n is SubViewport)return [];
        return (n is Control c?new[]{c}:Array.Empty<Control>()).Concat(n.GetChildren().SelectMany(Controls));
    }
    internal static void Apply(Control root)
    {
        foreach(var control in Controls(root).ToArray())
        {
            if(control.HasMeta("authoring_styled"))continue;
            control.SetMeta("authoring_styled",true);
            if(control is Godot.Label label)
            {
                int size=label.GetThemeFontSize("font_size");label.AddThemeFontSizeOverride("font_size",size switch{<=13=>16,14=>18,15=>18,16=>20,18=>20,_=>size});
                if(label.AutowrapMode==TextServer.AutowrapMode.Off)label.TooltipText=label.Text;
            }
            if(control is Godot.Button button)
            {
                button.AddThemeFontSizeOverride("font_size",button is OptionButton or CheckBox?18:20);
                button.CustomMinimumSize=new(button.CustomMinimumSize.X,Math.Max(44,button.CustomMinimumSize.Y));
                if(button.GetParent() is VBoxContainer&&button is not (OptionButton or MenuButton or CheckBox or CheckButton))WrapButton(button);
            }
            if(control is LineEdit or TextEdit)control.AddThemeFontSizeOverride("font_size",20);
            if(control is SpinBox spin){spin.CustomMinimumSize=new(Math.Max(112,spin.CustomMinimumSize.X),46);spin.GetLineEdit().AddThemeFontSizeOverride("font_size",21);}
            if(control is LineEdit line&&line.GetParent() is not SpinBox)line.CustomMinimumSize=new(line.CustomMinimumSize.X,44);
            if(control is VBoxContainer or HBoxContainer)control.AddThemeConstantOverride("separation",8);
            if(control is HFlowContainer){control.AddThemeConstantOverride("h_separation",8);control.AddThemeConstantOverride("v_separation",7);}
        }
    }
    private static void WrapButton(Godot.Button button)
    {
        button.ClipText=true;
        button.AddThemeColorOverride("font_color",Colors.Transparent);button.AddThemeColorOverride("font_hover_color",Colors.Transparent);
        button.AddThemeColorOverride("font_pressed_color",Colors.Transparent);button.AddThemeColorOverride("font_hover_pressed_color",Colors.Transparent);
        button.AddThemeColorOverride("font_focus_color",Colors.Transparent);button.AddThemeColorOverride("font_disabled_color",Colors.Transparent);
        var caption=new Label{Name="AuthoringCaption",Text=button.Text,AutowrapMode=TextServer.AutowrapMode.WordSmart,HorizontalAlignment=button.Alignment,VerticalAlignment=VerticalAlignment.Center,MouseFilter=Control.MouseFilterEnum.Ignore};
        caption.AddThemeFontOverride("font",IAPunkTheme.Title);
        caption.AddThemeFontSizeOverride("font_size",20);button.AddChild(caption);caption.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);caption.OffsetLeft=12;caption.OffsetRight=-12;caption.OffsetTop=5;caption.OffsetBottom=-5;
        string lastText="";
        float lastWidth=-1f,lastMinH=-1f;
        Color lastInk=new(-1f,-1f,-1f,-1f);
        void Fit(){
            if(!GodotObject.IsInstanceValid(button)||button.IsQueuedForDeletion())return;
            bool textChanged=button.Text!=lastText;
            if(textChanged){lastText=button.Text;caption.Text=lastText;}
            bool isAccordion=button.HasMeta("iapunk_accordion")&&button.GetMeta("iapunk_accordion").AsBool();
            bool darkInk=(button.HasMeta("iapunk_dark_ink")&&button.GetMeta("iapunk_dark_ink").AsBool())
                ||(button.ToggleMode&&button.ButtonPressed&&!isAccordion)
                ||(!button.HasMeta("iapunk_dark_ink")&&button.ButtonPressed&&!isAccordion);
            Color ink=button.Disabled?new Color("868D96")
                :button.HasMeta("iapunk_custom_tint")?button.GetMeta("iapunk_custom_tint").AsColor()
                :darkInk?IAPunkTheme.InkText:IAPunkTheme.Paper;
            if(ink!=lastInk){lastInk=ink;caption.Modulate=ink;}
            float width=Math.Max(100,button.Size.X-24);
            if(textChanged||MathF.Abs(width-lastWidth)>1f){
                lastWidth=width;
                var measured=caption.GetThemeFont("font").GetMultilineStringSize(lastText,HorizontalAlignment.Left,width,20);
                float targetH=Math.Max(46,measured.Y+16);
                if(MathF.Abs(targetH-lastMinH)>0.5f){lastMinH=targetH;button.CustomMinimumSize=new(button.CustomMinimumSize.X,targetH);}
            }
        }
        button.Resized+=Fit;button.Draw+=Fit;Fit();
    }
}
