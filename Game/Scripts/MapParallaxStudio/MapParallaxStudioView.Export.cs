using System.Text.Json.Nodes;
using Godot;
using Threadbound.ArtStudio;
using Threadbound.Presentation;

namespace Threadbound.MapParallaxStudio;

internal sealed partial class MapParallaxStudioView
{
    private bool exporting;

    private void ChooseArenaFolder()
    {
        if (exporting) return;
        var picker = new FileDialog
        {
            Title = "Escolha onde criar a pasta da arena", UseNativeDialog = true,
            FileMode = FileDialog.FileModeEnum.OpenDir, Access = FileDialog.AccessEnum.Filesystem,
            CurrentDir = OS.GetSystemDir(OS.SystemDir.Documents)
        };
        AddChild(picker);
        picker.Canceled += picker.QueueFree;
        picker.DirSelected += folder =>
        {
            picker.QueueFree();
            _ = ExportWithDialog(folder);
        };
        picker.PopupCentered(new Vector2I(940, 620));
    }

    private async Task ExportWithDialog(string folder)
    {
        if (exporting) return;
        exporting = true;
        var dialog = new AcceptDialog { Title = "Exportando arena", DialogText = "Preparando imagens e clima…",
            DialogAutowrap = true, Unresizable = true };
        AddChild(dialog);
        dialog.GetOkButton().Disabled = true;
        dialog.PopupCentered(new Vector2I(644, 210));
        try
        {
            string path = await ExportParallaxArenaAsync(folder);
            dialog.Title = "Pacote exportado";
            dialog.DialogText = "Mapa pronto. O duelo atual permanece igual.\n" + path;
            dialog.AddButton("Abrir pasta", true, "open");
            var profile = dialog.AddButton("Criar perfil de prévia", true, "profile");
            profile.TooltipText = "Copia a configuração atual do encontro para esta pasta e aponta a cópia para o novo mapa.";
            dialog.CustomAction += action =>
            {
                if (action == "open") OS.ShellOpen(Path.GetDirectoryName(path)!);
                if (action != "profile") return;
                try
                {
                    string file = WritePreviewProfile(path);
                    profile.Disabled = true;
                    dialog.DialogText = "Perfil local pronto. Argumentos para iniciar uma prévia no Godot\n" +
                        "--duel \"--cinematic-profile=" + file + "\"";
                }
                catch (Exception ex) { dialog.DialogText = "Mapa exportado. Falha no perfil opcional. " + ex.Message; }
            };
            Say("Pacote pronto · " + path);
        }
        catch (Exception ex)
        {
            dialog.Title = "Não foi possível exportar";
            dialog.DialogText = ex.Message;
            Say(ex.Message);
        }
        finally
        {
            exporting = false;
            dialog.GetOkButton().Disabled = false;
            dialog.Confirmed += dialog.QueueFree;
            dialog.Canceled += dialog.QueueFree;
            if (!dialog.Visible) dialog.PopupCentered(new Vector2I(644, 210));
        }
    }

    // Optional local launch profile. Nothing in the portable map references this file.
    private static string WritePreviewProfile(string manifest)
    {
        string source = CombatCinemaStore.EncounterPath(ProjectSettings.GlobalizePath("res://"));
        var copy = JsonNode.Parse(File.ReadAllText(source))!.AsObject();
        copy["Background"] = Path.GetFullPath(manifest).Replace('\\', '/');
        var path = Path.Combine(Path.GetDirectoryName(manifest)!, "perfil_previa.json");
        using var writer = new StreamWriter(new FileStream(path, System.IO.FileMode.CreateNew, System.IO.FileAccess.Write));
        writer.Write(copy.ToJsonString(ArtDirectionCatalog.JsonOptions));
        return path;
    }

    private void ChooseClimateFile()
    {
        var picker = new FileDialog
        {
            Title = "Carregar clima do mapa", UseNativeDialog = true, Filters = ["*.json ; Clima do mapa"],
            FileMode = FileDialog.FileModeEnum.OpenFile, Access = FileDialog.AccessEnum.Filesystem
        };
        AddChild(picker);
        picker.Canceled += picker.QueueFree;
        picker.FileSelected += path => { picker.QueueFree(); ImportClimate(path); };
        picker.PopupCentered(new Vector2I(940, 620));
    }

    private JsonObject ClimateFile() => new()
    {
        ["type"] = "threadbound.map-climate", ["version"] = 1,
        ["period"] = period?.Key ?? "", ["lighting_preset"] = document.LightingPresetId,
        ["wind_right"] = rainDirection.Selected == 1,
        ["particles"] = document.BattleParticles?.Clone().ToJson()
    };

    private void ImportClimate(string path)
    {
        try
        {
            var preset = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            if ((string?)preset["type"] != "threadbound.map-climate" || (int?)preset["version"] != 1)
                throw new InvalidDataException("Escolha o arquivo clima.json de uma arena.");
            string key = (string?)preset["period"] ?? "";
            string light = (string?)preset["lighting_preset"] ?? "";
            var choice = Periods.FirstOrDefault(p => p.Key == key);
            if ((key != "" && choice == null) || (light != "" && !DuelLitAtmosphere.Presets.Any(x => x.Id == light)))
                throw new InvalidDataException("Período ou luz desconhecidos.");
            var particles = preset["particles"] == null ? null : BattleAtmosphereParticles.FromJson(preset["particles"]!.AsObject());
            bool right = (bool?)preset["wind_right"] ?? false;
            period = choice;
            document.LightingPresetId = choice?.Light ?? light;
            document.BattleParticles = particles;
            rainDirection.Select(right ? 1 : 0);
            RebuildStage();
            Say("Clima importado · As camadas originais foram preservadas.");
        }
        catch (Exception ex) { Say("Clima inválido · " + ex.Message); }
    }

    internal async Task<string> ExportParallaxArenaAsync(string parent)
    {
        // Resolve once, before any await. Packaging never changes the scene, F6 or default arena.
        var map = ClimateSnapshot();
        var selection = period;
        string project = document.ToProjectJson();
        string climate = ClimateFile().ToJsonString(ArtDirectionCatalog.JsonOptions);
        bool right = rainDirection.Selected == 1;
        var weather = map.BattleParticles;
        bool rain = weather != null && IsRain(weather.PresetId);
        if (rain) map.BattleParticles = BattleAtmosphereParticles.Preset("desligado");
        else if (weather?.PresetId == "dourada") weather.PresetId = "custom";

        string slug = ArtFilterShader.ToSafeSlug(map.ArenaId);
        map.ArenaId = slug;
        string name = slug + (period != null ? "_" + period.Key : "");
        string folder = Path.Combine(parent, name);
        for (int n = 2; Directory.Exists(folder) || File.Exists(folder); n++)
            folder = Path.Combine(parent, name + "_" + n);
        Directory.CreateDirectory(folder);
        var manifest = JsonNode.Parse(map.ToParallaxManifestJson("."))!.AsObject();
        var layers = manifest["layers"]!.AsArray();
        for (int i = 0; i < map.Layers.Count; i++)
        {
            var layer = map.Layers[i];
            layers[i]!["visible"] = layer.Visible;
            using var image = await ArtFilterShader.BakeCanvasToImageAsync(this, map.CanvasWidth, map.CanvasHeight,
                root => PopulateParallaxLayer(root, layer, selection), layer.LayerFilter);
            SaveLayer(image, layer.OutputFile);
        }
        if (rain && weather is { Enabled: true, Density: > .01f })
        {
            for (int i = 0; i < 2; i++)
            {
                string file = $"clima_chuva_{i}.png";
                using var sheet = RainSheet(weather, right, i == 1, map.CanvasWidth, map.CanvasHeight);
                SaveLayer(sheet, file);
                layers.Add(new JsonObject
                {
                    ["id"] = $"rain_{i}", ["file"] = "./" + file, ["pass"] = "background",
                    ["depth_x"] = .16f, ["depth_y"] = 0, ["zoom_weight"] = 0,
                    ["ambient_drift_x"] = RainSpeed(weather, right, i == 1),
                    ["tile_x"] = "repeat", ["bottom_extend"] = false, ["scale"] = 1.15f
                });
            }
        }
        File.WriteAllText(Path.Combine(folder, "project.map.json"), project);
        File.WriteAllText(Path.Combine(folder, "clima.json"), climate);
        string manifestPath = Path.Combine(folder, "parallax_manifest.json");
        File.WriteAllText(manifestPath, manifest.ToJsonString(ArtDirectionCatalog.JsonOptions));
        return manifestPath;

        void SaveLayer(Image image, string file)
        {
            if (Path.GetFileName(file) != file || image.SavePng(Path.Combine(folder, file)) != Error.Ok)
                throw new IOException("Não foi possível gravar " + file);
        }
    }
}
