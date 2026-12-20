using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Godot;

namespace Threadbound.Loading;

/// <summary>
/// <c>CharacterLibrary/Loading/&lt;id&gt;.json</c>: the images a character needs in memory before a battle.
/// <para><c>mode</c> = <c>"sprites"</c> (today's frame sprites) or <c>"rig"</c> (rigid-body parts from
/// <c>rig.folder</c>). <c>sprites</c> is regenerated from the character sheet whenever the sheet changes
/// (<c>source_hash</c>); <c>mode</c>, <c>rig</c> and <c>extra</c> are yours and are never overwritten.</para>
/// </summary>
internal sealed class CharacterLoadManifest
{
    public const string SpritesMode = "sprites", RigMode = "rig";

    [JsonPropertyName("version")] public int Version { get; set; } = 1;
    [JsonPropertyName("character")] public string Character { get; set; } = "";
    [JsonPropertyName("mode")] public string Mode { get; set; } = SpritesMode;
    [JsonPropertyName("source_hash")] public string SourceHash { get; set; } = "";
    [JsonPropertyName("sprites")] public List<string> Sprites { get; set; } = [];
    [JsonPropertyName("extra")] public List<string> Extra { get; set; } = [];
    [JsonPropertyName("rig")] public RigSection? Rig { get; set; }

    internal sealed class RigSection
    {
        [JsonPropertyName("folder")] public string Folder { get; set; } = "";
        /// <summary>Optional explicit part list; empty = every PNG in the folder.</summary>
        [JsonPropertyName("images")] public List<string> Images { get; set; } = [];
    }

    /// <summary>
    /// What the loading screen must read. Rig mode also keeps the sprites: the duel still draws frame sprites
    /// until it learns to draw rigs.
    /// </summary>
    public IReadOnlyList<string> Resources(string gameRoot)
    {
        var list = new List<string>(Sprites);
        list.AddRange(Extra);
        if (Mode == RigMode && Rig is { Folder.Length: > 0 } rig)
        {
            if (rig.Images.Count > 0) list.AddRange(rig.Images.Select(i => i.Contains("://") ? i : rig.Folder.TrimEnd('/') + "/" + i));
            else
            {
                string folder = ToDisk(rig.Folder, gameRoot);
                if (Directory.Exists(folder))
                    list.AddRange(Directory.GetFiles(folder, "*.png").Order(StringComparer.OrdinalIgnoreCase)
                        .Select(f => rig.Folder.TrimEnd('/') + "/" + Path.GetFileName(f)));
                else GD.PushWarning($"Loading: pasta do rig ausente para {Character}: {rig.Folder}");
            }
        }
        return list.Where(r => r.EndsWith(".png", StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    internal static string ToDisk(string resource, string gameRoot) =>
        resource.StartsWith("res://", StringComparison.Ordinal) ? Path.Combine(gameRoot, resource[6..]) : resource;
}

internal static class CharacterLoadManifests
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string Folder(string libraryRoot) => Path.Combine(libraryRoot, "Loading");
    public static string PathFor(string libraryRoot, string id) => Path.Combine(Folder(libraryRoot), id + ".json");

    /// <summary>
    /// Returns the manifest for a character, (re)writing it when missing or when the character sheet changed.
    /// User-owned fields (mode, rig, extra) survive regeneration.
    /// </summary>
    public static CharacterLoadManifest Ensure(string libraryRoot, string id)
    {
        string sheetPath = CharacterLibrary.PathFor(libraryRoot, id);
        string sheetText = File.ReadAllText(sheetPath);
        string hash = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(sheetText)))[..16].ToLowerInvariant();
        string path = PathFor(libraryRoot, id);
        CharacterLoadManifest? manifest = null;
        if (File.Exists(path))
        {
            try { manifest = JsonSerializer.Deserialize<CharacterLoadManifest>(File.ReadAllText(path), Json); }
            catch (Exception ex) { GD.PushWarning($"Loading: {Path.GetFileName(path)} inválido, regenerando ({ex.Message})"); }
        }
        if (manifest is not null && manifest.SourceHash == hash && manifest.Character == id) return manifest;

        manifest ??= new CharacterLoadManifest();
        manifest.Character = id;
        manifest.SourceHash = hash;
        manifest.Sprites = Collect(JsonNode.Parse(sheetText));
        if (manifest.Mode is not (CharacterLoadManifest.SpritesMode or CharacterLoadManifest.RigMode)) manifest.Mode = CharacterLoadManifest.SpritesMode;
        Write(path, manifest);
        return manifest;
    }

    /// <summary>Called after the character editor saves a sheet so the list is current right away.</summary>
    public static void Refresh(string libraryRoot, string id)
    {
        try { Ensure(libraryRoot, id); }
        catch (Exception ex) { GD.PushWarning($"Loading: não foi possível atualizar a lista de {id}: {ex.Message}"); }
    }

    /// <summary>Every <c>res://….png</c> referenced anywhere in the character sheet, sorted and unique.</summary>
    public static List<string> Collect(JsonNode? sheet)
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        void Walk(JsonNode? node)
        {
            switch (node)
            {
                case JsonObject obj: foreach (var pair in obj) Walk(pair.Value); break;
                case JsonArray array: foreach (var item in array) Walk(item); break;
                case JsonValue value when value.TryGetValue<string>(out var text)
                                          && text.StartsWith("res://", StringComparison.Ordinal)
                                          && text.EndsWith(".png", StringComparison.OrdinalIgnoreCase):
                    found.Add(text);
                    break;
            }
        }
        Walk(sheet);
        return [.. found];
    }

    private static void Write(string path, CharacterLoadManifest manifest)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(manifest, Json));
        File.Move(temp, path, true);
    }
}
