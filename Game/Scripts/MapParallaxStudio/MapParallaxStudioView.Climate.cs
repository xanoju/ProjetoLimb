using Godot;
using Threadbound.ArtStudio;
using Threadbound.Presentation;

namespace Threadbound.MapParallaxStudio;

internal sealed partial class MapParallaxStudioView
{
    // Editor recipes only. Each one resolves to a lighting ID already supported by the duel.
    private sealed record Period(string Key, string Title, string Light, string Air,
        string Sky, string Horizon, string Sun, string Tint, float SunX = 0, float SunY = 0);

    private static readonly Period[] Periods =
    [
        new("amanhecer", "Amanhecer", "oficina_padrao", "dourada", "758FC7", "FFBD95", "FFF0BC", "FFE1DB", .22f, .104f),
        new("dia", "Dia", "sol_da_manha", "dourada", "4499E1", "FFF0BC", "FFF5C8", "FFFFFF"),
        new("tarde", "Tarde", "sol_da_manha", "brasas_quentes", "C18169", "FFB042", "FFDF8A", "FFCC99"),
        new("entardecer", "Entardecer", "oficina_padrao", "brasas_quentes", "543779", "FF744A", "FFB855", "FCABB1", .31f, .117f),
        new("noite", "Noite", "luar_prateado", "luar_frio", "153459", "7B99C6", "C2EEFF", "FFFFFF"),
        new("eclipse", "Eclipse", "oficina_padrao", "neve_prateada", "281936", "CE4D7F", "FFC9B4", "BB98DE", .265f, .099f),
        new("tempestade", "Tempestade", "oficina_padrao", "chuva_intensa", "34455F", "95ADB7", "AECCD4", "B1CADF")
    ];

    private static readonly string[] ParticleChoices =
        ["", .. BattleAtmosphereParticles.Presets.Select(p => p.Id), "dourada", "chuva_leve", "chuva_intensa", "custom"];
    private Period? period;
    private TabContainer inspectorTabs = null!;
    private readonly List<Button> periodButtons = [];
    private OptionButton rainDirection = null!;
    private Label climateSummary = null!;
    private bool ClimateActive => inspectorTabs.CurrentTab == 1;
    private bool RainActive => IsRain(document.BattleParticles?.PresetId ?? period?.Air ?? "");
    private static bool IsRain(string id) => id is "chuva_leve" or "chuva_intensa";

    private VBoxContainer BuildClimateTab()
    {
        var scroll = new ScrollContainer { Name = "Clima e luz", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        inspectorTabs.AddChild(scroll);
        var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 7);
        scroll.AddChild(col);
        col.AddChild(SectionHeader("PERÍODO E CLIMA"));
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 7);
        grid.AddThemeConstantOverride("v_separation", 6);
        col.AddChild(grid);
        foreach (var option in Periods.Append<Period?>(null))
        {
            var button = new Button
            {
                Name = "MapPeriod_" + (option?.Key ?? "original"),
                Text = option?.Title ?? "Padrão",
                Icon = PeriodIcon(option),
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new(0, 48), SizeFlagsHorizontal = SizeFlags.ExpandFill,
                ToggleMode = true
            };
            button.AddThemeFontSizeOverride("font_size", 14);
            button.AddThemeConstantOverride("h_separation", 8);
            button.AddThemeStyleboxOverride("pressed", IAPunkTheme.Flat(new Color("34333b"), IAPunkTheme.Hazard, 6, 4));
            button.AddThemeColorOverride("font_pressed_color", IAPunkTheme.Hazard);
            button.Pressed += () =>
            {
                period = option;
                document.LightingPresetId = option?.Light ?? "";
                SyncBattleAtmosphereUi();
                RebuildStage();
                Say(option is null ? "Luz original. A camada continua intacta." : $"{option.Title} · Prévia na arena. Exporte para usar no duelo.");
            };
            periodButtons.Add(button);
            grid.AddChild(button);
        }
        climateSummary = new Label { ClipText = true };
        climateSummary.AddThemeColorOverride("font_color", IAPunkTheme.Cyan);
        climateSummary.AddThemeFontSizeOverride("font_size", 14);
        col.AddChild(climateSummary);
        return col;
    }

    private static ImageTexture PeriodIcon(Period? p)
    {
        using var img = Image.CreateEmpty(44, 30, false, Image.Format.Rgba8);
        var top = new Color(p?.Sky ?? "485561");
        var edge = new Color(p?.Horizon ?? "BCC0C3");
        var light = new Color(p?.Sun ?? "FFFFFF");
        for (int y = 0; y < 30; y++)
        for (int x = 0; x < 44; x++)
        {
            Color c = top.Lerp(edge, Mathf.SmoothStep(0, 25, y));
            float d = new Vector2(x - (p?.SunX > .5f ? 30 : 14), y - (p?.SunY > .09f ? 17 : 11)).Length();
            if (p?.Key == "tempestade")
            {
                if ((x + y / 3) % 7 == 0 && y % 13 > 3) c = light;
            }
            else if (p != null)
            {
                c = c.Lerp(light, Math.Clamp((11f - d) * .055f, 0, .5f));
                if (d <= 5) c = p.Key == "eclipse" && d < 4 ? new Color("160F28") : light;
            }
            if (y > 24 - ((x / 5 * 7 + 3) % 8)) c = top.Darkened(.57f);
            if (y > 27 - ((x / 7 * 3) % 5)) c = new Color("121723");
            img.SetPixel(x, y, c);
        }
        return ImageTexture.CreateFromImage(img);
    }

    private void AddRainControls(VBoxContainer col)
    {
        rainDirection = new OptionButton { Name = "MapRainWind", CustomMinimumSize = new(0, 34) };
        rainDirection.AddItem("Chuva com vento para a esquerda");
        rainDirection.AddItem("Chuva com vento para a direita");
        rainDirection.ItemSelected += _ => RefreshClimateAir();
        col.AddChild(rainDirection);
    }

    private void FinishClimateTab(VBoxContainer col)
    {
        var load = new Button { Text = "Carregar clima de outro mapa…", CustomMinimumSize = new(0, 36) };
        load.Pressed += ChooseClimateFile;
        col.AddChild(load);
        var tip = new Label
        {
            Text = "A aba Camada mostra a arte original. Exportar Arena cria uma pasta independente com o mapa e o clima.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        tip.AddThemeFontSizeOverride("font_size", 13);
        col.AddChild(tip);
        inspectorTabs.TabChanged += _ =>
        {
            draggingPiece = false;
            RebuildStage();
            Say(ClimateActive ? "Prévia de clima · Pan e zoom disponíveis." : "Editando a arte original. O clima será aplicado ao exportar.");
        };
    }

    private DuelLitAtmosphere PreviewLighting()
    {
        defaultMapLighting ??= DuelLitAtmosphere.Load(ProjectSettings.GlobalizePath("res://Resources/Data/Duel/lit_atmosphere.json"));
        return defaultMapLighting.ForMap(document.LightingPresetId, null);
    }

    private static BattleAtmosphereParticles ParticlePreset(string id) => id switch
    {
        "dourada" => new() { PresetId = id, PrimaryColorHex = "#FFAF32", SecondaryColorHex = "#FFE6A3",
            DustColorHex = "#FFDF99", Speed = .7f, Density = 1.1f },
        "chuva_leve" or "chuva_intensa" => new() { PresetId = id, PrimaryColorHex = "#B0CCE3",
            SecondaryColorHex = "#DAF4FF", DustColorHex = "#8FB4D8",
            Density = id == "chuva_leve" ? .6f : 1.7f, Speed = id == "chuva_leve" ? .8f : 1.5f },
        _ => BattleAtmosphereParticles.Preset(id)
    };

    private void ChooseParticles(int index)
    {
        var id = ParticleChoices[index];
        if (id == "custom")
        {
            var copy = document.BattleParticles?.Clone() ?? InheritedMapParticles();
            copy.PresetId = "custom";
            document.BattleParticles = copy;
        }
        else document.BattleParticles = id == "" ? null : ParticlePreset(id);
        SyncBattleAtmosphereUi();
        RefreshClimateAir();
        Say(id == "" ? "As partículas acompanham o clima." : "Partículas independentes do período.");
    }

    private void SyncClimateControls(BattleAtmosphereParticles particles)
    {
        for (int i = 0; i < periodButtons.Count; i++)
            periodButtons[i].SetPressedNoSignal(i < Periods.Length ? period == Periods[i] : period == null && document.LightingPresetId == "");
        int index = Array.IndexOf(ParticleChoices, particles.PresetId);
        mapParticlesPresetOpt.Select(document.BattleParticles is null ? 0 : index < 1 ? ParticleChoices.Length - 1 : index);
        rainDirection.Visible = IsRain(particles.PresetId);
        string air = index > 0 ? mapParticlesPresetOpt.GetItemText(index).Split('(')[0].Trim() : "Personalizadas";
        climateSummary.Text = (period?.Title ?? "Base") + "   /   " + air;
    }

    // Paint above imported sky artwork too. Only the exported sky receives this treatment.
    private static void PaintSky(Control root, Period p)
    {
        if (p.Key is "dia" or "noite") return;
        var tint = new GradientTexture2D
        {
            Width = 4, Height = 256, FillTo = new Vector2(0, 1),
            Gradient = new Gradient
            {
                Offsets = [0f, .18f, .44f, 1f],
                Colors = [new Color(new Color(p.Sky), .76f), new Color(new Color(p.Horizon), .58f),
                    new Color(new Color(p.Horizon), .82f), new Color(new Color(p.Horizon), .18f)]
            }
        };
        root.AddChild(new TextureRect { Texture = tint, Size = root.Size, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize });
        if (p.SunY <= 0) return;
        var key = new Color(p.Sun);
        bool eclipse = p.Key == "eclipse";
        var disc = new GradientTexture2D
        {
            Width = 512, Height = 512, Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new(.5f, .5f), FillTo = new(1f, .5f),
            Gradient = new Gradient
            {
                Offsets = [0f, .088f, .094f, .103f, .14f, .35f, 1f],
                Colors = [eclipse ? new Color("100A21") : Colors.White, eclipse ? new Color("21102C") : Colors.White,
                    Colors.White, key, new Color(key, .72f), new Color(key, .36f), new Color(key, 0f)]
            }
        };
        var size = Vector2.One * root.Size.Y * .75f;
        root.AddChild(new TextureRect { Texture = disc, Size = size, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            Position = new Vector2(p.SunX, p.SunY) * root.Size - size * .5f });
    }

    // The composition stays editable. Only the preview and the export receive this copy.
    private MapCompositionDocument ClimateSnapshot()
    {
        var map = MapCompositionDocument.FromProjectJson(document.ToProjectJson());
        var skyLayer = map.Layers.FirstOrDefault(l => l.Id == "sky");
        if (skyLayer is null) return map;
        var sky = skyLayer.Atmosphere;
        if (period != null)
        {
            map.BattleParticles ??= ParticlePreset(period.Air);
            sky.EnableSkyGradient = true;
            sky.SkyTopHex = "#" + period.Sky;
            sky.SkyBottomHex = "#" + period.Horizon;
            sky.HorizonGlowHex = "#" + period.Horizon;
            sky.HorizonGlowStrength = .7f;
            sky.LightHaloEnabled = false;
            if (period.SunY > 0) skyLayer.AmbientDriftX = 0;
            sky.FogColorHex = "#" + period.Horizon;
            sky.ParticleCount = 0;
            foreach (var l in map.Layers)
            {
                if (l == skyLayer) continue;
                var tint = ArtFilterShader.ParseColor(l.TintHex, Colors.White) * new Color(period.Tint);
                l.TintHex = "#" + tint.ToHtml(false);
            }
        }
        else if (map.LightingPresetId is "sol_da_manha" or "luar_prateado")
            sky.LightHaloEnabled = false;
        if (map.BattleParticles != null) sky.ParticleCount = 0;
        return map;
    }
}
