using Godot;

/// <summary>Local presentation components for the contextual workbench. No shared theme is mutated.</summary>
internal static class StudioWorkbenchUi
{
    internal static readonly Color Cyan = new("67dfe9"), Paper = new("f0e3c8");
    internal static Theme Theme() => IAPunkWorkshopTheme.Build(16);

    internal static PanelContainer Panel(Node parent, string name, IAPunkTile tile, int margin = 17)
    {
        var p = new PanelContainer { Name = name, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        var style = (StyleBox)IAPunkWorkshopTheme.Frame(tile, margin, margin).Duplicate();
        if(style is StyleBoxTexture texture)texture.AxisStretchVertical = StyleBoxTexture.AxisStretchMode.Stretch;
        p.AddThemeStyleboxOverride("panel", style);
        parent.AddChild(p);
        return p;
    }

    internal static VBoxContainer Column(Node parent, string name = "")
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        if (name.Length > 0) box.Name = name;
        parent.AddChild(box);
        return box;
    }

    internal static HBoxContainer Row(Node parent)
    {
        var box = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        parent.AddChild(box);
        return box;
    }

    internal static HFlowContainer Flow(Node parent)
    {
        var box = new HFlowContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        parent.AddChild(box);
        return box;
    }

    internal static Label Text(Node parent, string text, int size = 16, bool wrap = false)
    {
        var label = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", size);
        if (wrap) { label.AutowrapMode = TextServer.AutowrapMode.WordSmart; label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; }
        parent.AddChild(label);
        return label;
    }

    internal static Label Heading(Node parent, string text, int size = 22) => IAPunkWorkshopTheme.Heading(Text(parent, text, size));

    internal static Label Banner(Node parent, string text, int size = 21) => IAPunkWorkshopTheme.Caption(Text(parent, text, size));

    internal static VBoxContainer Scroll(Node parent, string name)
    {
        var sc = new ScrollContainer { Name = name, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        parent.AddChild(sc);
        var box = Column(sc);
        box.AddThemeConstantOverride("separation", 10);
        return box;
    }

    internal static VBoxContainer Fold(Node parent, string text, bool expanded = false)
    {
        var wrap = Column(parent);
        var toggle = new Button { Text = (expanded ? "▾  " : "▸  ") + text, ToggleMode = true, ButtonPressed = expanded,
            Alignment = HorizontalAlignment.Left, CustomMinimumSize = new Vector2(0, 38) };
        IAPunkWorkshopTheme.StyleAccordion(toggle);
        wrap.AddChild(toggle);
        var content = Column(wrap);
        content.Visible = expanded;
        toggle.Toggled += value =>
        {
            if (!value && content.GetViewport().GuiGetFocusOwner() is Control focused && content.IsAncestorOf(focused)) toggle.GrabFocus();
            content.Visible = value;
            toggle.Text = (value ? "▾  " : "▸  ") + text;
        };
        return content;
    }

    internal static Button Action(Node parent, string text, Action action, string name = "", string hint = "")
    {
        var button = new Button { Text = text, TooltipText = hint, CustomMinimumSize = new Vector2(0, 36),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseDefaultCursorShape = Control.CursorShape.PointingHand };
        if (name.Length > 0) button.Name = name;
        parent.AddChild(button);
        button.Pressed += action;
        return button;
    }

    internal static void Adopt(Control control, Node parent, float height = 0)
    {
        control.Reparent(parent, false);
        control.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopLeft);
        control.Position = Vector2.Zero;
        control.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        control.SizeFlagsVertical = Control.SizeFlags.Fill;
        control.CustomMinimumSize = new Vector2(0, height);
        control.Show();
    }

    internal static IEnumerable<Node> Walk(Node n)
    {
        yield return n;
        foreach (Node child in n.GetChildren())
            foreach (Node item in Walk(child)) yield return item;
    }
}
