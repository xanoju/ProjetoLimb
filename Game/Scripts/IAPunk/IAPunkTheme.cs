using Godot;

/// <summary>Shared theme for game, editors and the cinematic renderer.</summary>
public static class IAPunkTheme
{
    public static readonly Color Coal = new("16191f");
    public static readonly Color Graphite = new("252b32");
    public static readonly Color Steel = new("535d68");
    public static readonly Color Ink = new("111318");
    public static readonly Color Paper = new("f1e5ca");
    public static readonly Color Muted = new("bbc0c3");
    public static readonly Color Player = new("f0856e");
    public static readonly Color Rival = new("dc82be");
    public static readonly Color Cyan = new("7dd2e8");
    public static readonly Color Amber = new("f3bc54");
    public static readonly Color Health = new("96d39a");
    public static readonly Color Well = new("1A1D22");
    public static readonly Color PlateDark = new("242830");
    public static readonly Color PlateSteel = new("39404A");
    public static readonly Color PlateSteelHover = new("4B5461");
    public static readonly Color Bone = new("EAE0C8");
    public static readonly Color BoneHover = new("F6EEDB");
    public static readonly Color Coral = new("D96144");
    public static readonly Color CoralHover = new("EB7355");
    public static readonly Color Plum = new("B86299");
    public static readonly Color PlumHover = new("CC74AC");
    public static readonly Color Hazard = new("F2B63D");
    public static readonly Color HazardHover = new("FAC85C");
    public static readonly Color InkText = new("16181D");
    public static readonly SystemFont Body = new() { FontNames = ["Bahnschrift", "Segoe UI", "Arial"] };
    public static readonly SystemFont Title = new() { FontNames = ["Bahnschrift", "Segoe UI", "Arial"], FontWeight = 650 };

    private static readonly Dictionary<(IAPunkTile, Color, int, int), StyleBox> boxes = new();
    private static Theme? shared;
    public static Theme Shared => shared ??= Build(16);

    public static StyleBoxFlat Flat(Color fill, Color edge, int horizontal = 8, int vertical = 4,
        int border = 1, bool fillCenter = true)
    {
        var box = new StyleBoxFlat
        {
            BgColor = fill, BorderColor = edge, DrawCenter = fillCenter,
            ContentMarginLeft = horizontal, ContentMarginRight = horizontal,
            ContentMarginTop = vertical, ContentMarginBottom = vertical,
            CornerRadiusTopLeft = 2, CornerRadiusTopRight = 2,
            CornerRadiusBottomLeft = 2, CornerRadiusBottomRight = 2
        };
        box.SetBorderWidthAll(border);
        return box;
    }

    public static StyleBoxFlat InkedPlate(Color fill, int horizontal = 12, int vertical = 7, int border = 3,
        int bottomExtra = 2, int radius = 5, Color? outline = null)
    {
        return new StyleBoxFlat
        {
            BgColor = fill,
            BorderColor = outline ?? Ink,
            BorderWidthLeft = border,
            BorderWidthTop = border,
            BorderWidthRight = border + 1,
            BorderWidthBottom = border + bottomExtra,
            CornerRadiusTopLeft = radius,
            CornerRadiusTopRight = radius,
            CornerRadiusBottomLeft = radius,
            CornerRadiusBottomRight = radius,
            ContentMarginLeft = horizontal,
            ContentMarginRight = horizontal,
            ContentMarginTop = vertical,
            ContentMarginBottom = vertical,
            ShadowColor = new Color(0, 0, 0, .42f),
            ShadowSize = 1,
            ShadowOffset = new Vector2(0, 2),
            AntiAliasing = true,
            AntiAliasingSize = 1f
        };
    }

    public static StyleBoxFlat InkedPressed(Color fill, int horizontal = 12, int vertical = 7, int border = 3,
        int radius = 5, Color? outline = null)
    {
        return new StyleBoxFlat
        {
            BgColor = fill,
            BorderColor = outline ?? Ink,
            BorderWidthLeft = border,
            BorderWidthTop = border + 1,
            BorderWidthRight = border,
            BorderWidthBottom = border,
            CornerRadiusTopLeft = radius,
            CornerRadiusTopRight = radius,
            CornerRadiusBottomLeft = radius,
            CornerRadiusBottomRight = radius,
            ContentMarginLeft = horizontal,
            ContentMarginRight = horizontal,
            ContentMarginTop = vertical,
            ContentMarginBottom = vertical,
            AntiAliasing = true,
            AntiAliasingSize = 1f
        };
    }

    public static StyleBoxFlat InkedWell(Color? fill = null, Color? outline = null, int horizontal = 10,
        int vertical = 6, int border = 3, int radius = 4)
    {
        return new StyleBoxFlat
        {
            BgColor = fill ?? Well,
            BorderColor = outline ?? Ink,
            BorderWidthLeft = border,
            BorderWidthTop = border + 1,
            BorderWidthRight = border,
            BorderWidthBottom = border,
            CornerRadiusTopLeft = radius,
            CornerRadiusTopRight = radius,
            CornerRadiusBottomLeft = radius,
            CornerRadiusBottomRight = radius,
            ContentMarginLeft = horizontal,
            ContentMarginRight = horizontal,
            ContentMarginTop = vertical,
            ContentMarginBottom = vertical,
            AntiAliasing = true,
            AntiAliasingSize = 1f
        };
    }

    public static StyleBoxFlat InkedFocus(Color? accent = null, int border = 3, int radius = 5)
    {
        var box = new StyleBoxFlat
        {
            DrawCenter = false,
            BorderColor = accent ?? Hazard,
            CornerRadiusTopLeft = radius,
            CornerRadiusTopRight = radius,
            CornerRadiusBottomLeft = radius,
            CornerRadiusBottomRight = radius,
            AntiAliasing = true,
            AntiAliasingSize = 1f
        };
        box.SetBorderWidthAll(border);
        return box;
    }

    public static StyleBox Frame(IAPunkTile tile, int horizontal = 14, int vertical = 8, Color? tint = null)
    {
        Color shade = tint ?? Colors.White;
        var key = (tile, shade, horizontal, vertical);
        if (boxes.TryGetValue(key, out var cached)) return cached;
        var texture = IAPunkArt.Tile(tile);
        if (texture is null)
        {
            Color border = tile switch
            {
                IAPunkTile.Player => Player, IAPunkTile.Rival => Rival,
                IAPunkTile.Clash or IAPunkTile.Selected => Amber, _ => Steel
            };
            return boxes[key] = Flat(new Color(Graphite, shade.A), new Color(border, shade.A), horizontal, vertical, 2);
        }

        bool card = tile is IAPunkTile.Card or IAPunkTile.Selected;
        var box = new StyleBoxTexture { Texture = texture, ModulateColor = shade };
        float side = card ? 14 : 12;
        float cap = card ? 14 : tile == IAPunkTile.Tool ? 7 : 9;
        box.SetTextureMargin(Side.Left, side);
        box.SetTextureMargin(Side.Right, side);
        box.SetTextureMargin(Side.Top, cap);
        box.SetTextureMargin(Side.Bottom, cap);
        box.SetContentMargin(Side.Left, horizontal);
        box.SetContentMargin(Side.Right, horizontal);
        box.SetContentMargin(Side.Top, vertical);
        box.SetContentMargin(Side.Bottom, vertical);
        return boxes[key] = box;
    }

    public static void DrawFrame(CanvasItem canvas, IAPunkTile tile, Rect2 bounds, float opacity)
    {
        if (!bounds.HasArea() || opacity <= 0) return;
        float stepped = Mathf.Round(Mathf.Clamp(opacity, 0, 1) * 32f) / 32f;
        canvas.DrawStyleBox(Frame(tile, 0, 0, new Color(1, 1, 1, stepped)), bounds);
    }

    public static StyleBox Card(bool selected) => Frame(selected ? IAPunkTile.Selected : IAPunkTile.Card, 14, 12);

    public static void ApplyPrimary(Button button)
    {
        button.AddThemeStyleboxOverride("normal", Frame(IAPunkTile.Clash, 14, 7));
        button.AddThemeStyleboxOverride("hover", Frame(IAPunkTile.Clash, 14, 7, new Color(1.12f, 1.12f, 1.08f)));
        button.AddThemeStyleboxOverride("pressed", Frame(IAPunkTile.Player, 14, 7));
    }

    public static Theme Build(int fontSize, float opacity = 1)
    {
        var theme = new Theme { DefaultFont = Body, DefaultFontSize = fontSize };
        var normal = Frame(IAPunkTile.Tool, 12, 6, new Color(1, 1, 1, opacity));
        var hover = Frame(IAPunkTile.Tool, 12, 6, new Color(1.15f, 1.21f, 1.27f, opacity));
        var pressed = Frame(IAPunkTile.Clash, 12, 6, new Color(1, 1, 1, opacity));
        var disabled = Frame(IAPunkTile.Tool, 12, 6, new Color(.72f, .74f, .76f, opacity));
        var focus = Flat(Colors.Transparent, Amber, 0, 0, 2, false);
        foreach (var type in new[] { "Button", "OptionButton", "MenuButton" })
        {
            theme.SetStylebox("normal", type, normal);
            theme.SetStylebox("hover", type, hover);
            theme.SetStylebox("pressed", type, pressed);
            theme.SetStylebox("hover_pressed", type, pressed);
            theme.SetStylebox("disabled", type, disabled);
            theme.SetStylebox("focus", type, focus);
            theme.SetColor("font_color", type, Paper);
            theme.SetColor("font_hover_color", type, Colors.White);
            theme.SetColor("font_pressed_color", type, Paper);
            theme.SetColor("font_focus_color", type, Paper);
            theme.SetColor("font_disabled_color", type, Muted);
        }

        var panel = Frame(IAPunkTile.Tool, 13, 9, new Color(1, 1, 1, opacity));
        foreach (var type in new[] { "Panel", "PanelContainer", "PopupPanel", "PopupMenu", "TooltipPanel" })
            theme.SetStylebox("panel", type, panel);

        theme.SetStylebox("embedded_border", "Window", panel);
        theme.SetStylebox("embedded_unfocused_border", "Window", panel);
        theme.SetColor("title_color", "Window", Paper);
        theme.SetFont("title_font", "Window", Title);
        theme.SetColor("font_color", "Label", Paper);
        theme.SetColor("default_color", "RichTextLabel", Paper);
        theme.SetColor("font_color", "TooltipLabel", Paper);
        theme.SetColor("font_color", "PopupMenu", Paper);
        theme.SetColor("font_hover_color", "PopupMenu", Colors.White);
        theme.SetStylebox("hover", "PopupMenu", Flat(new Color("3b3440"), Amber));

        foreach (var type in new[] { "LineEdit", "TextEdit", "CodeEdit" })
        {
            theme.SetStylebox("normal", type, Flat(Coal, Steel));
            theme.SetStylebox("read_only", type, Flat(new Color("202329"), Steel));
            theme.SetStylebox("focus", type, focus);
            theme.SetColor("font_color", type, Paper);
            theme.SetColor("font_placeholder_color", type, Muted);
            theme.SetColor("caret_color", type, Cyan);
            theme.SetColor("selection_color", type, new Color("325568"));
        }

        foreach (var type in new[] { "ItemList", "Tree" })
        {
            theme.SetStylebox("panel", type, Flat(Coal, Steel));
            theme.SetStylebox("selected", type, Flat(new Color("403526"), Amber));
            theme.SetStylebox("selected_focus", type, Flat(new Color("51432d"), Amber));
            theme.SetStylebox("focus", type, focus);
            theme.SetColor("font_color", type, Paper);
            theme.SetColor("font_selected_color", type, Paper);
        }

        foreach (var type in new[] { "CheckBox", "CheckButton" })
        {
            theme.SetColor("font_color", type, Paper);
            theme.SetColor("font_hover_color", type, Cyan);
            theme.SetColor("font_pressed_color", type, Paper);
            theme.SetColor("font_disabled_color", type, Muted);
            theme.SetStylebox("focus", type, focus);
        }
        foreach (var type in new[] { "TabContainer", "TabBar" })
        {
            theme.SetStylebox("tab_unselected", type, normal);
            theme.SetStylebox("tab_hovered", type, hover);
            theme.SetStylebox("tab_selected", type, pressed);
            theme.SetStylebox("tab_disabled", type, disabled);
            theme.SetStylebox("tab_focus", type, focus);
            theme.SetColor("font_selected_color", type, Paper);
            theme.SetColor("font_unselected_color", type, Muted);
            theme.SetColor("font_hovered_color", type, Colors.White);
        }
        theme.SetStylebox("panel", "TabContainer", Flat(new Color("20242b"), Steel, 8, 8));

        foreach (var type in new[] { "HSlider", "VSlider" })
        {
            theme.SetStylebox("slider", type, Flat(Coal, Steel, 2, 2));
            theme.SetStylebox("grabber_area", type, Flat(Cyan.Darkened(.35f), Steel, 2, 2));
            theme.SetStylebox("grabber_area_highlight", type, Flat(Cyan, Steel, 2, 2));
        }
        foreach (var type in new[] { "HScrollBar", "VScrollBar" })
        {
            theme.SetStylebox("scroll", type, Flat(Coal, Ink, 4, 4));
            theme.SetStylebox("grabber", type, Flat(Steel, Ink, 4, 4));
            theme.SetStylebox("grabber_highlight", type, Flat(Cyan.Darkened(.35f), Ink, 4, 4));
            theme.SetStylebox("grabber_pressed", type, Flat(Amber, Ink, 4, 4));
        }

        theme.SetStylebox("background", "ProgressBar", Flat(Ink, Steel, 0, 0));
        theme.SetStylebox("fill", "ProgressBar", Flat(Health, Health, 0, 0));
        theme.SetColor("font_color", "ProgressBar", Paper);
        return theme;
    }
}

