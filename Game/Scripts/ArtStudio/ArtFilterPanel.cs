using Godot;
using Threadbound.Presentation;

namespace Threadbound.ArtStudio;

/// <summary>
/// Reusable Art-Director-guided slider panel for non-destructive IAPunk filters and style compliance checks.
/// </summary>
internal sealed partial class ArtFilterPanel : VBoxContainer
{
    private readonly ArtDirectionCatalog catalog;
    private readonly OptionButton presetPicker = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 40) };
    private readonly Label complianceBadge = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    private readonly PanelContainer compliancePanel = new();
    private readonly ColorPickerButton tintPicker = new() { CustomMinimumSize = new(52, 36) };
    private readonly SpinBox seedBox = new() { MinValue = 0, MaxValue = 9999, Step = 1, Rounded = true, CustomMinimumSize = new(96, 36) };
    private readonly Dictionary<string, (HSlider Slider, Label ValueLabel, Func<float, string> Format)> sliders = new();

    private ArtFilterSettings current = new();
    private string activeCategory = "hud_frame";
    private bool updatingUi;

    internal event Action<ArtFilterSettings>? Changed;
    internal event Action<ArtStylePreset>? PresetApplied;

    internal ArtFilterPanel(ArtDirectionCatalog catalog)
    {
        this.catalog = catalog;
        AddThemeConstantOverride("separation", 8);
        BuildUi();
    }

    internal ArtFilterSettings Current => current.Clone();

    internal void SetCategory(string category)
    {
        activeCategory = string.IsNullOrWhiteSpace(category) ? "hud_frame" : category;
        RefreshCompliance();
    }

    internal void LoadSettings(ArtFilterSettings settings, string? category = null)
    {
        if (!string.IsNullOrWhiteSpace(category))
            activeCategory = category;

        current = settings.Clone();
        current.Clamp();
        updatingUi = true;
        try
        {
            SetSlider("inkOutline", current.InkOutline);
            SetSlider("inkThickness", current.InkThickness);
            SetSlider("weathering", current.Weathering);
            SetSlider("saturation", current.Saturation);
            SetSlider("contrast", current.Contrast);
            SetSlider("warmth", current.Warmth);
            SetSlider("tintStrength", current.TintStrength);
            SetSlider("posterize", current.Posterize);
            SetSlider("halftone", current.Halftone);
            tintPicker.Color = ArtFilterShader.ParseColor(current.TintHex, Colors.White);
            seedBox.Value = current.Seed;
            SyncPresetPickerToCurrent();
        }
        finally
        {
            updatingUi = false;
        }
        RefreshCompliance();
    }

    internal void ApplyPresetById(string presetId, bool notify = true)
    {
        var preset = catalog.FindPreset(presetId);
        if (preset is null) return;
        LoadSettings(preset.Filter, preset.Category);
        SyncPresetPickerToCurrent();
        if (notify)
        {
            PresetApplied?.Invoke(preset);
            Changed?.Invoke(Current);
        }
    }

    private void BuildUi()
    {
        var dirTitle = new Label { Text = "AGENTE DE ARTE · ESTILO IAPUNK" };
        dirTitle.AddThemeFontSizeOverride("font_size", 15);
        dirTitle.AddThemeColorOverride("font_color", IAPunkTheme.Hazard);
        AddChild(dirTitle);

        var presetRow = new HBoxContainer();
        presetRow.AddThemeConstantOverride("separation", 6);
        AddChild(presetRow);

        presetPicker.AddThemeFontSizeOverride("font_size", 15);
        presetPicker.AddItem("Personalizado");
        foreach (var preset in catalog.Presets)
            presetPicker.AddItem(preset.Name);
        presetRow.AddChild(presetPicker);

        var applyBtn = new Button { Text = "Aplicar", CustomMinimumSize = new(92, 40) };
        applyBtn.AddThemeFontSizeOverride("font_size", 15);
        applyBtn.Pressed += () =>
        {
            int idx = presetPicker.Selected - 1;
            if (idx >= 0 && idx < catalog.Presets.Count)
                ApplyPresetById(catalog.Presets[idx].Id, notify: true);
        };
        presetRow.AddChild(applyBtn);

        var resetBtn = new Button { Text = "Limpo", CustomMinimumSize = new(74, 40) };
        resetBtn.AddThemeFontSizeOverride("font_size", 15);
        resetBtn.Pressed += () =>
        {
            LoadSettings(new ArtFilterSettings(), activeCategory);
            Changed?.Invoke(Current);
        };
        presetRow.AddChild(resetBtn);

        compliancePanel.AddThemeStyleboxOverride("panel", IAPunkTheme.Flat(IAPunkTheme.Well, IAPunkTheme.Steel, 10, 8));
        AddChild(compliancePanel);
        complianceBadge.AddThemeFontSizeOverride("font_size", 14);
        compliancePanel.AddChild(complianceBadge);

        AddSlider("inkOutline", "Contorno Ink", 0f, 1f, 0.01f, v => $"{MathF.Round(v * 100f)}%");
        AddSlider("inkThickness", "Espessura Linha", 0f, 1f, 0.01f, v => $"{MathF.Round(v * 100f)}%");
        AddSlider("weathering", "Envelhecimento", 0f, 1f, 0.01f, v => $"{MathF.Round(v * 100f)}%");
        AddSlider("saturation", "Saturação", 0f, 2f, 0.02f, v => $"{MathF.Round(v * 100f)}%");
        AddSlider("contrast", "Contraste", 0.5f, 1.8f, 0.02f, v => $"{MathF.Round(v * 100f)}%");
        AddSlider("warmth", "Temperatura", -1f, 1f, 0.02f, v => $"{(v >= 0 ? "+" : "")}{MathF.Round(v * 100f)}%");
        AddSlider("posterize", "Posterização HQ", 0f, 1f, 0.01f, v => $"{MathF.Round(v * 100f)}%");
        AddSlider("halftone", "Meio-tom / Grão", 0f, 1f, 0.01f, v => $"{MathF.Round(v * 100f)}%");
        AddSlider("tintStrength", "Força Tint", 0f, 1f, 0.01f, v => $"{MathF.Round(v * 100f)}%");

        var tintRow = new HFlowContainer();
        tintRow.AddThemeConstantOverride("h_separation", 6);
        tintRow.AddThemeConstantOverride("v_separation", 6);
        AddChild(tintRow);
        var tintLbl = new Label { Text = "Tint / Seed:", CustomMinimumSize = new(98, 36), VerticalAlignment = VerticalAlignment.Center };
        tintLbl.AddThemeFontSizeOverride("font_size", 14);
        tintRow.AddChild(tintLbl);
        tintPicker.ColorChanged += c =>
        {
            if (updatingUi) return;
            current.TintHex = ArtFilterShader.FormatHex(c);
            EmitChange();
        };
        tintRow.AddChild(tintPicker);

        // Quick IAPunk swatches
        foreach (var hex in new[] { "#EAE0C8", "#F2B63D", "#D96144", "#7DD2E8", "#535D68", "#252B32" })
        {
            var swatch = new Button { Text = "", CustomMinimumSize = new(30, 34), TooltipText = hex };
            Color sc = ArtFilterShader.ParseColor(hex, Colors.White);
            swatch.AddThemeStyleboxOverride("normal", IAPunkTheme.Flat(sc, IAPunkTheme.Ink, 2, 2, 2));
            swatch.Pressed += () =>
            {
                current.TintHex = hex;
                tintPicker.Color = sc;
                if (current.TintStrength < 0.05f)
                {
                    current.TintStrength = 0.16f;
                    SetSlider("tintStrength", 0.16f);
                }
                EmitChange();
            };
            tintRow.AddChild(swatch);
        }

        seedBox.ValueChanged += v =>
        {
            if (updatingUi) return;
            current.Seed = (int)v;
            EmitChange();
        };
        tintRow.AddChild(seedBox);

        LoadSettings(current, activeCategory);
    }

    private void AddSlider(string key, string labelText, float min, float max, float step, Func<float, string> format)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        AddChild(row);

        var lbl = new Label { Text = labelText, CustomMinimumSize = new(138, 32), VerticalAlignment = VerticalAlignment.Center };
        lbl.AddThemeFontSizeOverride("font_size", 15);
        row.AddChild(lbl);

        var slider = new HSlider
        {
            MinValue = min,
            MaxValue = max,
            Step = step,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new(100, 32)
        };
        row.AddChild(slider);

        var valLbl = new Label { CustomMinimumSize = new(56, 32), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        valLbl.AddThemeFontSizeOverride("font_size", 15);
        valLbl.AddThemeColorOverride("font_color", IAPunkTheme.Cyan);
        row.AddChild(valLbl);

        sliders[key] = (slider, valLbl, format);
        slider.ValueChanged += v =>
        {
            if (updatingUi) return;
            float fv = (float)v;
            valLbl.Text = format(fv);
            AssignField(key, fv);
            EmitChange();
        };
    }

    private void SetSlider(string key, float value)
    {
        if (!sliders.TryGetValue(key, out var item)) return;
        item.Slider.Value = value;
        item.ValueLabel.Text = item.Format(value);
    }

    private void AssignField(string key, float value)
    {
        switch (key)
        {
            case "inkOutline": current.InkOutline = value; break;
            case "inkThickness": current.InkThickness = value; break;
            case "weathering": current.Weathering = value; break;
            case "saturation": current.Saturation = value; break;
            case "contrast": current.Contrast = value; break;
            case "warmth": current.Warmth = value; break;
            case "tintStrength": current.TintStrength = value; break;
            case "posterize": current.Posterize = value; break;
            case "halftone": current.Halftone = value; break;
        }
    }

    private void EmitChange()
    {
        SyncPresetPickerToCurrent();
        RefreshCompliance();
        Changed?.Invoke(Current);
    }

    private void SyncPresetPickerToCurrent()
    {
        int matched = 0;
        for (int i = 0; i < catalog.Presets.Count; i++)
        {
            if (MatchesPreset(current, catalog.Presets[i].Filter))
            {
                matched = i + 1;
                break;
            }
        }
        presetPicker.Select(matched);
    }

    private static bool MatchesPreset(ArtFilterSettings a, ArtFilterSettings b) =>
        MathF.Abs(a.InkOutline - b.InkOutline) < 0.01f &&
        MathF.Abs(a.InkThickness - b.InkThickness) < 0.01f &&
        MathF.Abs(a.Weathering - b.Weathering) < 0.01f &&
        MathF.Abs(a.Saturation - b.Saturation) < 0.02f &&
        MathF.Abs(a.Contrast - b.Contrast) < 0.02f &&
        MathF.Abs(a.Warmth - b.Warmth) < 0.02f &&
        MathF.Abs(a.Posterize - b.Posterize) < 0.01f &&
        MathF.Abs(a.Halftone - b.Halftone) < 0.01f &&
        MathF.Abs(a.TintStrength - b.TintStrength) < 0.01f;

    private void RefreshCompliance()
    {
        var report = catalog.EvaluateCompliance(current, activeCategory);
        if (report.IsConsistent)
        {
            compliancePanel.AddThemeStyleboxOverride("panel", IAPunkTheme.Flat(new Color("192A22"), IAPunkTheme.Health, 8, 6));
            complianceBadge.AddThemeColorOverride("font_color", IAPunkTheme.Health);
            complianceBadge.Text = $"✓ Direção de Arte OK ({report.CategoryLabel})";
        }
        else
        {
            compliancePanel.AddThemeStyleboxOverride("panel", IAPunkTheme.Flat(new Color("2D2216"), IAPunkTheme.Hazard, 8, 6));
            complianceBadge.AddThemeColorOverride("font_color", IAPunkTheme.Hazard);
            complianceBadge.Text = $"⚠ {report.CategoryLabel}:\n• " + string.Join("\n• ", report.Warnings.Take(3));
        }
    }
}
