using System.Text.Json;
using Godot;

/// <summary>Opens the native OS file picker and remembers the last used directory across interactions.</summary>
internal static class NativeFilePicker
{
    private const string DefaultMediaDir = @"C:\Users\User\Downloads\Sprites";
    private static readonly object Sync = new();
    private static readonly Dictionary<string, string> Memory = new(StringComparer.OrdinalIgnoreCase);
    private static bool loaded;

    private static string? StateFilePath()
    {
        try
        {
            string dir = OS.GetUserDataDir();
            return string.IsNullOrWhiteSpace(dir) ? null : Path.Combine(dir, "picker-directories.json");
        }
        catch
        {
            return null;
        }
    }

    private static void EnsureLoadedLocked()
    {
        if (loaded) return;
        loaded = true;
        string? file = StateFilePath();
        if (file is null || !File.Exists(file)) return;
        try
        {
            var data = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file));
            if (data is null) return;
            foreach (var (key, value) in data)
            {
                if (ResolveExistingDir(value) is { } dir) Memory[key] = dir;
            }
        }
        catch
        {
            // Ignore corrupt state and rebuild cleanly on the next selection.
        }
    }

    private static void SaveLocked()
    {
        string? file = StateFilePath();
        if (file is null) return;
        try
        {
            string? parent = Path.GetDirectoryName(file);
            if (!string.IsNullOrWhiteSpace(parent)) Directory.CreateDirectory(parent);
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, JsonSerializer.Serialize(Memory));
                File.Move(temp, file, true);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }
        catch
        {
            // Keep in-memory state even if disk persistence is unavailable.
        }
    }

    private static string? ResolveExistingDir(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            string current = Path.GetFullPath(path);
            while (!string.IsNullOrEmpty(current))
            {
                if (Directory.Exists(current)) return current;
                current = Path.GetDirectoryName(current) ?? "";
            }
        }
        catch
        {
            return null;
        }
        return null;
    }

    internal static string RememberedDir(string scope = "media", string? fallbackDir = null)
    {
        lock (Sync)
        {
            EnsureLoadedLocked();
            if (Memory.TryGetValue(scope, out string? saved) && ResolveExistingDir(saved) is { } existing)
                return existing;
        }
        if (ResolveExistingDir(fallbackDir) is { } fallback)
            return fallback;
        if (string.Equals(scope, "media", StringComparison.OrdinalIgnoreCase) && Directory.Exists(DefaultMediaDir))
            return DefaultMediaDir;
        return "";
    }

    internal static void RememberPath(string? fileOrDir, string scope = "media")
    {
        if (string.IsNullOrWhiteSpace(fileOrDir)) return;
        string? rawDir;
        try
        {
            rawDir = Directory.Exists(fileOrDir) ? fileOrDir : Path.GetDirectoryName(fileOrDir);
        }
        catch
        {
            return;
        }
        if (ResolveExistingDir(rawDir) is not { } dir) return;
        lock (Sync)
        {
            EnsureLoadedLocked();
            Memory[scope] = dir;
            SaveLocked();
        }
    }

    internal static FileDialog Open(
        Node host,
        FileDialog.FileModeEnum mode,
        string title,
        string[] filters,
        Action<string[]> onSelected,
        string scope = "media",
        string? fallbackDir = null,
        string currentFile = "",
        Vector2I? size = null,
        string? forceInitialDir = null)
    {
        string initialDir = (!string.IsNullOrWhiteSpace(forceInitialDir) && ResolveExistingDir(forceInitialDir) is { } forced)
            ? forced
            : RememberedDir(scope, fallbackDir);
        var dialog = new FileDialog
        {
            UseNativeDialog = true,
            Access = FileDialog.AccessEnum.Filesystem,
            FileMode = mode,
            Title = title,
            Filters = filters,
        };
        if (!string.IsNullOrEmpty(initialDir)) dialog.CurrentDir = initialDir;
        if (!string.IsNullOrEmpty(currentFile)) dialog.CurrentFile = currentFile;
        host.AddChild(dialog);
        dialog.FileSelected += path =>
        {
            RememberPath(path, scope);
            dialog.QueueFree();
            onSelected([path]);
        };
        dialog.FilesSelected += paths =>
        {
            if (paths.Length > 0) RememberPath(paths[0], scope);
            dialog.QueueFree();
            onSelected(paths);
        };
        dialog.DirSelected += dir =>
        {
            RememberPath(dir, scope);
            dialog.QueueFree();
            onSelected([dir]);
        };
        dialog.Canceled += dialog.QueueFree;
        dialog.PopupCentered(size ?? new Vector2I(1000, 680));
        return dialog;
    }
}
