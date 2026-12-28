using System.Text.Json;

namespace Nimbus.Core;

/// <summary>
/// User-facing settings persisted between runs as JSON under the user's profile
/// (<c>%AppData%\Nimbus\settings.json</c>). Loading and saving never throw — a
/// missing or corrupt file simply yields defaults.
/// </summary>
public sealed class AppSettings
{
    public string SourceFolder { get; set; } = string.Empty;

    public string OutputFolder { get; set; } = string.Empty;

    /// <summary>Index into the action dropdown (0 = rename in place, 1 = move, 2 = copy).</summary>
    public int Action { get; set; }

    public string DateFormat { get; set; } = "yyyy.MM.dd HH.mm.ss";

    public bool Recursive { get; set; }

    public bool LowercaseExtension { get; set; } = true;

    public bool RequireCaptureDate { get; set; }

    // Window placement. Width/Height of 0 means "never saved" -> use defaults.
    public int WindowX { get; set; } = int.MinValue;
    public int WindowY { get; set; } = int.MinValue;
    public int WindowWidth { get; set; }
    public int WindowHeight { get; set; }
    public bool Maximized { get; set; }

    /// <summary>Default location of the settings file in the user's roaming profile.</summary>
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Nimbus",
        "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static AppSettings Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json);
                if (loaded is not null)
                    return loaded;
            }
        }
        catch
        {
            // Corrupt/unreadable file — fall back to defaults.
        }
        return new AppSettings();
    }

    public void Save(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
                System.IO.Directory.CreateDirectory(dir);
            File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch
        {
            // Best-effort: never let a settings write break the app on exit.
        }
    }
}
