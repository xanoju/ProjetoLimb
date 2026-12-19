using Godot;

/// <summary>The Oficina plates at tool scale, with independent native controls over the artwork.</summary>
internal static class IAPunkWorkshopTheme
{
    private static readonly Dictionary<(IAPunkTile, int, int, bool, Color), StyleBox> Frames = [];
    private static readonly Dictionary<(IAPunkTile, bool), Texture2D> Plates = [];
    private static Theme? shared;
    private static AtlasTexture? decal;
    private static readonly StyleBox CaptionPlate = IAPunkTheme.InkedPlate(IAPunkTheme.Bone, 10, 4, 3, 2, 4);

    internal static Theme Shared => shared ??= Build(16);

    private static Texture2D PlateTexture(IAPunkTile tile, bool compact)
    {
        var key = (tile, compact);
        if (Plates.TryGetValue(key, out var cached)) return cached;

        int s = compact ? 96 : 128;
        using var image = Image.CreateEmpty(s, s, false, Image.Format.Rgba8);
        var (rimColor, rimLight, rimDark) = tile switch
        {
            IAPunkTile.Player => (IAPunkTheme.Coral, new Color("EE876B"), new Color("A6412B")),
            IAPunkTile.Rival => (IAPunkTheme.Plum, new Color("D688BC"), new Color("873F6D")),
            IAPunkTile.Clash => (new Color("EBAC3C"), new Color("F9CF72"), new Color("B57C1E")),
            _ => (new Color("59626E"), new Color("7A8594"), new Color("3B424B"))
        };

        float cut = compact ? 5f : 7f;
        float inkOuter = compact ? 3f : 4f;
        float rim = compact ? 4f : 5f;
        float inkInner = 2f;
        float rivetPos = compact ? 12f : 14.5f;
        float rivetRadius = compact ? 1.8f : 2.2f;
        Vector2[] rivets =
        [
            new(rivetPos, rivetPos),
            new(s - 1 - rivetPos, rivetPos),
            new(rivetPos, s - 1 - rivetPos),
            new(s - 1 - rivetPos, s - 1 - rivetPos)
        ];

        for (int y = 0; y < s; y++)
        {
            int ty = y, by = s - 1 - y;
            for (int x = 0; x < s; x++)
            {
                int lx = x, rx = s - 1 - x;
                float edge = Math.Min(Math.Min(lx, rx), Math.Min(ty, by));
                float corner = Math.Min(Math.Min(lx + ty, rx + ty), Math.Min(lx + by, rx + by));
                float dist = Math.Min(edge, (corner - cut) * 0.70710678f);

                if (dist < 0f)
                {
                    image.SetPixel(x, y, Colors.Transparent);
                    continue;
                }
                if (dist < inkOuter)
                {
                    image.SetPixel(x, y, IAPunkTheme.Ink);
                    continue;
                }
                if (dist < inkOuter + rim)
                {
                    float tlDist = Math.Min(Math.Min(lx, ty), (lx + ty - cut) * 0.70710678f);
                    float brDist = Math.Min(Math.Min(rx, by), (rx + by - cut) * 0.70710678f);
                    Color color = tlDist < inkOuter + 1.6f ? rimLight : brDist < inkOuter + 1.6f ? rimDark : rimColor;
                    image.SetPixel(x, y, color);
                    continue;
                }
                if (dist < inkOuter + rim + inkInner)
                {
                    image.SetPixel(x, y, IAPunkTheme.Ink);
                    continue;
                }

                Color fill = ty < inkOuter + rim + inkInner + 1.6f ? new Color("333944") : IAPunkTheme.PlateDark;
                foreach (var rivet in rivets)
                {
                    float d = new Vector2(x, y).DistanceTo(rivet);
                    if (d <= rivetRadius + 1.0f)
                    {
                        fill = d <= rivetRadius * 0.55f ? new Color("7E8794") : IAPunkTheme.Ink;
                        break;
                    }
                }
                image.SetPixel(x, y, fill);
            }
        }

        return Plates[key] = ImageTexture.CreateFromImage(image);
    }

    internal static StyleBox Frame(IAPunkTile tile, int horizontal = 19, int vertical = 16, bool compact = false, Color? tint = null)
    {
        Color shade = tint ?? Colors.White;
        var key = (tile, horizontal, vertical, compact, shade);
        if (Frames.TryGetValue(key, out var cached)) return cached;

        if (tile is IAPunkTile.Player or IAPunkTile.Rival or IAPunkTile.Clash or IAPunkTile.Tool)
        {
            var plate = new StyleBoxTexture
            {
                Texture = PlateTexture(tile, compact),
                ModulateColor = shade,
                AxisStretchHorizontal = StyleBoxTexture.AxisStretchMode.Stretch,
                AxisStretchVertical = StyleBoxTexture.AxisStretchMode.Stretch
            };
            float margin = compact ? 15 : 19;
            plate.SetTextureMargin(Side.Left, margin);
            plate.SetTextureMargin(Side.Right, margin);
            plate.SetTextureMargin(Side.Top, margin);
            plate.SetTextureMargin(Side.Bottom, margin);
            float hContent = horizontal > 0 ? Math.Max(horizontal, compact ? 13 : 16) : 0;
            float vContent = vertical > 0 ? Math.Max(vertical, compact ? 10 : 14) : 0;
            plate.SetContentMargin(Side.Left, hContent);
            plate.SetContentMargin(Side.Right, hContent);
            plate.SetContentMargin(Side.Top, vContent);
            plate.SetContentMargin(Side.Bottom, vContent);
            return Frames[key] = plate;
        }

        var texture = IAPunkArt.Tile(tile, compact ? new Vector2I(276, 52) : new Vector2I(394, 132));
        if (texture is null) return Frames[key] = IAPunkTheme.Frame(tile, horizontal, vertical, shade);

        var box = new StyleBoxTexture
        {
            Texture = texture,
            ModulateColor = shade,
            AxisStretchVertical = compact ? StyleBoxTexture.AxisStretchMode.Stretch : StyleBoxTexture.AxisStretchMode.TileFit
        };
        float side = compact ? 20 : 38;
        float cap = compact ? 13 : 34;
        box.SetTextureMargin(Side.Left, side);
        box.SetTextureMargin(Side.Right, side);
        box.SetTextureMargin(Side.Top, cap);
        box.SetTextureMargin(Side.Bottom, cap);
        box.SetContentMargin(Side.Left, horizontal);
        box.SetContentMargin(Side.Right, horizontal);
        box.SetContentMargin(Side.Top, vertical);
        box.SetContentMargin(Side.Bottom, vertical);
        return Frames[key] = box;
    }

    internal static Theme Build(int fontSize)
    {
        var theme = IAPunkTheme.Build(fontSize);
        var normal = IAPunkTheme.InkedPlate(IAPunkTheme.PlateSteel, 12, 7);
        var hover = IAPunkTheme.InkedPlate(IAPunkTheme.PlateSteelHover, 12, 7, outline: IAPunkTheme.Hazard);
        var pressed = IAPunkTheme.InkedPressed(IAPunkTheme.Bone, 12, 7);
        var disabled = IAPunkTheme.InkedPlate(new Color("252930"), 12, 7, outline: new Color("181B20"));
        var focus = IAPunkTheme.InkedFocus(IAPunkTheme.Hazard);
        foreach (var type in new[] { "Button", "OptionButton", "MenuButton" })
        {
            theme.SetFont("font", type, IAPunkTheme.Title);
            theme.SetStylebox("normal", type, normal);
            theme.SetStylebox("hover", type, hover);
            theme.SetStylebox("pressed", type, pressed);
            theme.SetStylebox("hover_pressed", type, pressed);
            theme.SetStylebox("disabled", type, disabled);
            theme.SetStylebox("focus", type, focus);
            theme.SetColor("font_color", type, IAPunkTheme.Paper);
            theme.SetColor("font_hover_color", type, Colors.White);
            theme.SetColor("font_pressed_color", type, IAPunkTheme.InkText);
            theme.SetColor("font_hover_pressed_color", type, IAPunkTheme.InkText);
            theme.SetColor("font_focus_color", type, IAPunkTheme.Paper);
            theme.SetColor("font_disabled_color", type, new Color("868D96"));
        }
        // A checkbox stays a compact indicator inside a panel.
        var clear = new StyleBoxEmpty();
        foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
            theme.SetStylebox(state, "CheckBox", clear);
        foreach (var type in new[] { "CheckBox", "CheckButton" })
        {
            theme.SetColor("font_color", type, IAPunkTheme.Paper);
            theme.SetColor("font_hover_color", type, IAPunkTheme.Hazard);
            theme.SetColor("font_pressed_color", type, IAPunkTheme.Paper);
        }

        foreach (var type in new[] { "TabContainer", "TabBar" })
        {
            theme.SetStylebox("tab_unselected", type, IAPunkTheme.InkedPlate(new Color("2E343D"), 11, 6));
            theme.SetStylebox("tab_hovered", type, IAPunkTheme.InkedPlate(IAPunkTheme.PlateSteelHover, 11, 6, outline: IAPunkTheme.Hazard));
            theme.SetStylebox("tab_selected", type, IAPunkTheme.InkedPlate(IAPunkTheme.Bone, 11, 6));
            theme.SetStylebox("tab_disabled", type, disabled);
            theme.SetStylebox("tab_focus", type, focus);
            theme.SetColor("font_selected_color", type, IAPunkTheme.InkText);
            theme.SetColor("font_unselected_color", type, IAPunkTheme.Paper);
            theme.SetColor("font_hovered_color", type, Colors.White);
        }
        theme.SetStylebox("panel", "TabContainer", IAPunkTheme.InkedWell(new Color("1E2128"), IAPunkTheme.Ink, 10, 10, 3, 5));
        foreach (var type in new[] { "PanelContainer", "PopupPanel", "PopupMenu", "TooltipPanel" })
            theme.SetStylebox("panel", type, Frame(IAPunkTile.Tool, 14, 11, true));
        theme.SetStylebox("hover", "PopupMenu", IAPunkTheme.InkedPlate(IAPunkTheme.Hazard, 10, 5, 2, 1, 3));
        theme.SetColor("font_hover_color", "PopupMenu", IAPunkTheme.InkText);
        theme.SetStylebox("embedded_border", "Window", Frame(IAPunkTile.Player, 16, 11, true));
        theme.SetStylebox("embedded_unfocused_border", "Window", Frame(IAPunkTile.Tool, 16, 11, true));
        theme.SetFont("title_font", "Window", IAPunkBattleArt.Lettering);
        theme.SetColor("title_color", "Window", IAPunkTheme.Bone);

        var lineFocus = IAPunkTheme.InkedWell(new Color("1E222A"), IAPunkTheme.Hazard, 10, 6, 3, 4);
        foreach (var type in new[] { "LineEdit", "TextEdit", "CodeEdit" })
        {
            theme.SetStylebox("normal", type, IAPunkTheme.InkedWell(IAPunkTheme.Well, IAPunkTheme.Ink, 10, 6, 3, 4));
            theme.SetStylebox("read_only", type, IAPunkTheme.InkedWell(new Color("21252C"), new Color("16191F"), 10, 6, 3, 4));
            theme.SetStylebox("focus", type, lineFocus);
            theme.SetColor("caret_color", type, IAPunkTheme.Hazard);
            theme.SetColor("selection_color", type, new Color("8F4634"));
        }

        foreach (var type in new[] { "ItemList", "Tree" })
        {
            theme.SetStylebox("panel", type, IAPunkTheme.InkedWell(IAPunkTheme.Well, IAPunkTheme.Ink, 8, 8, 3, 4));
            theme.SetStylebox("selected", type, IAPunkTheme.InkedPlate(IAPunkTheme.Hazard, 8, 5, 2, 1, 3));
            theme.SetStylebox("selected_focus", type, IAPunkTheme.InkedPlate(IAPunkTheme.Hazard, 8, 5, 2, 1, 3));
            theme.SetColor("font_selected_color", type, IAPunkTheme.InkText);
        }

        foreach (var type in new[] { "HSlider", "VSlider" })
        {
            theme.SetStylebox("slider", type, IAPunkTheme.InkedWell(IAPunkTheme.Well, IAPunkTheme.Ink, 3, 4, 2, 3));
            theme.SetStylebox("grabber_area", type, IAPunkTheme.InkedPlate(IAPunkTheme.Coral, 2, 2, 2, 0, 3));
            theme.SetStylebox("grabber_area_highlight", type, IAPunkTheme.InkedPlate(IAPunkTheme.Hazard, 2, 2, 2, 0, 3));
        }

        foreach (var type in new[] { "HScrollBar", "VScrollBar" })
        {
            theme.SetStylebox("scroll", type, IAPunkTheme.InkedWell(new Color("171A20"), IAPunkTheme.Ink, 4, 4, 2, 3));
            theme.SetStylebox("grabber", type, IAPunkTheme.InkedPlate(new Color("4D5663"), 4, 4, 2, 0, 3));
            theme.SetStylebox("grabber_highlight", type, IAPunkTheme.InkedPlate(IAPunkTheme.Coral, 4, 4, 2, 0, 3));
            theme.SetStylebox("grabber_pressed", type, IAPunkTheme.InkedPlate(IAPunkTheme.Hazard, 4, 4, 2, 0, 3));
        }

        theme.SetStylebox("separator", "HSeparator", new StyleBoxLine { Color = IAPunkTheme.Ink, Thickness = 3 });
        theme.SetStylebox("separator", "VSeparator", new StyleBoxLine { Color = IAPunkTheme.Ink, Thickness = 3, Vertical = true });
        theme.SetConstant("separation", "HBoxContainer", 6);
        theme.SetConstant("separation", "VBoxContainer", 7);
        return theme;
    }

    private static Button ApplyButtonPlate(Button button, Color fill, Color hover, Color pressed, Color fontColor,
        Color pressedFontColor, bool darkInk, Font? font = null, Color? hoverOutline = null)
    {
        button.AddThemeStyleboxOverride("normal", IAPunkTheme.InkedPlate(fill, 12, 7));
        button.AddThemeStyleboxOverride("hover", IAPunkTheme.InkedPlate(hover, 12, 7, outline: hoverOutline ?? IAPunkTheme.Ink));
        var pressedBox = IAPunkTheme.InkedPressed(pressed, 12, 7);
        button.AddThemeStyleboxOverride("pressed", pressedBox);
        button.AddThemeStyleboxOverride("hover_pressed", pressedBox);
        button.AddThemeStyleboxOverride("disabled", IAPunkTheme.InkedPlate(new Color("252930"), 12, 7, outline: new Color("181B20")));
        button.AddThemeStyleboxOverride("focus", IAPunkTheme.InkedFocus(IAPunkTheme.Hazard));
        button.AddThemeFontOverride("font", font ?? IAPunkTheme.Title);
        button.AddThemeColorOverride("font_color", fontColor);
        button.AddThemeColorOverride("font_hover_color", darkInk ? IAPunkTheme.InkText : Colors.White);
        button.AddThemeColorOverride("font_pressed_color", pressedFontColor);
        button.AddThemeColorOverride("font_hover_pressed_color", pressedFontColor);
        button.AddThemeColorOverride("font_focus_color", fontColor);
        button.AddThemeColorOverride("font_disabled_color", new Color("868D96"));
        button.SetMeta("iapunk_dark_ink", darkInk);
        button.RemoveMeta("iapunk_accordion");
        return button;
    }

    internal static Button Emphasize(Button button, IAPunkTile tile = IAPunkTile.Clash)
    {
        return tile switch
        {
            IAPunkTile.Player => ApplyButtonPlate(button, IAPunkTheme.Coral, IAPunkTheme.CoralHover, IAPunkTheme.Coral.Darkened(.12f), new Color("FFF8EA"), new Color("FFF8EA"), false),
            IAPunkTile.Rival => ApplyButtonPlate(button, IAPunkTheme.Plum, IAPunkTheme.PlumHover, IAPunkTheme.Plum.Darkened(.12f), new Color("FFF8EA"), new Color("FFF8EA"), false),
            _ => ApplyButtonPlate(button, IAPunkTheme.Hazard, IAPunkTheme.HazardHover, IAPunkTheme.Bone, IAPunkTheme.InkText, IAPunkTheme.InkText, true)
        };
    }

    internal static Button StyleTab(Button button, bool active)
    {
        return active
            ? ApplyButtonPlate(button, IAPunkTheme.Bone, IAPunkTheme.BoneHover, IAPunkTheme.Hazard, IAPunkTheme.InkText, IAPunkTheme.InkText, true, IAPunkBattleArt.Lettering)
            : ApplyButtonPlate(button, new Color("303640"), IAPunkTheme.PlateSteelHover, IAPunkTheme.Bone, IAPunkTheme.Paper, IAPunkTheme.InkText, false, IAPunkBattleArt.Lettering, IAPunkTheme.Hazard);
    }

    internal static Button StyleChoice(Button button, bool selected, IAPunkTile accent = IAPunkTile.Clash)
    {
        if (selected) return Emphasize(button, accent);
        return ApplyButtonPlate(button, new Color("303640"), IAPunkTheme.PlateSteelHover, IAPunkTheme.Bone, IAPunkTheme.Paper, IAPunkTheme.InkText, false, IAPunkTheme.Title, IAPunkTheme.Hazard);
    }

    internal static Button StyleAccordion(Button toggle)
    {
        toggle.AddThemeStyleboxOverride("normal", IAPunkTheme.InkedPlate(new Color("2B3038"), 12, 7, 3, 1, 4));
        toggle.AddThemeStyleboxOverride("hover", IAPunkTheme.InkedPlate(new Color("39404B"), 12, 7, 3, 1, 4, IAPunkTheme.Hazard));
        var openBox = IAPunkTheme.InkedPlate(new Color("3E352B"), 12, 7, 3, 1, 4, IAPunkTheme.Hazard);
        toggle.AddThemeStyleboxOverride("pressed", openBox);
        toggle.AddThemeStyleboxOverride("hover_pressed", openBox);
        toggle.AddThemeStyleboxOverride("focus", IAPunkTheme.InkedFocus(IAPunkTheme.Hazard));
        toggle.AddThemeFontOverride("font", IAPunkTheme.Title);
        toggle.AddThemeColorOverride("font_color", IAPunkTheme.Paper);
        toggle.AddThemeColorOverride("font_hover_color", Colors.White);
        toggle.AddThemeColorOverride("font_pressed_color", IAPunkTheme.BoneHover);
        toggle.AddThemeColorOverride("font_hover_pressed_color", IAPunkTheme.BoneHover);
        toggle.AddThemeColorOverride("font_focus_color", IAPunkTheme.Paper);
        toggle.SetMeta("iapunk_dark_ink", false);
        toggle.SetMeta("iapunk_accordion", true);
        return toggle;
    }

    internal static Label Heading(Label label)
    {
        label.AddThemeFontOverride("font", IAPunkBattleArt.Lettering);
        label.AddThemeColorOverride("font_outline_color", IAPunkTheme.Ink);
        label.AddThemeConstantOverride("outline_size", 5);
        label.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, .48f));
        label.AddThemeConstantOverride("shadow_offset_x", 0);
        label.AddThemeConstantOverride("shadow_offset_y", 2);
        if (!label.HasThemeColorOverride("font_color"))
            label.AddThemeColorOverride("font_color", IAPunkBattleArt.Cream);
        return label;
    }

    internal static Label Caption(Label label)
    {
        Heading(label);
        label.AddThemeStyleboxOverride("normal", CaptionPlate);
        label.AddThemeColorOverride("font_color", IAPunkTheme.InkText);
        label.AddThemeConstantOverride("outline_size", 0);
        label.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
        label.AddThemeConstantOverride("shadow_offset_y", 0);
        return label;
    }

    internal static TextureRect Decal(Vector2 size)
    {
        if (decal is null && IAPunkArt.Texture(IAPunkBattleArt.AtlasPath) is { } atlas)
            decal = new AtlasTexture { Atlas = atlas, Region = new Rect2(12, 58, 113, 154), FilterClip = true };
        return new TextureRect
        {
            Texture = decal, CustomMinimumSize = size, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, MouseFilter = Control.MouseFilterEnum.Ignore
        };
    }

    internal static void Backdrop(Control parent)
    {
        var texture = IAPunkArt.Texture(IAPunkArt.Workshop);
        if (texture is null)
        {
            var fallback = new ColorRect { Color = IAPunkTheme.Coal, MouseFilter = Control.MouseFilterEnum.Ignore };
            parent.AddChild(fallback);
            fallback.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            return;
        }
        var background = new TextureRect
        {
            Texture = texture, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, Modulate = new Color(.42f, .40f, .42f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        parent.AddChild(background);
        background.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
    }

    internal static HBoxContainer Toolbar(Container parent, string name, IAPunkTile tile = IAPunkTile.Player)
    {
        var shell = new PanelContainer();
        shell.AddThemeStyleboxOverride("panel", Frame(tile, 18, 8, true));
        parent.AddChild(shell);
        var row = new HBoxContainer { Name = name };
        shell.AddChild(row);
        row.AddChild(Decal(new Vector2(34, 41)));
        return row;
    }
}

