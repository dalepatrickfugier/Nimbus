using System.Text.Json;

namespace Nimbus.Core;

/// <summary>A single reversible file operation performed during Apply.</summary>
public sealed record UndoOperation(FileAction Action, string From, string To);

/// <summary>
/// Records the operations of the most recent Apply so they can be reversed later,
/// persisted to <c>%AppData%\Nimbus\last-run.json</c> so Undo survives a restart.
/// </summary>
public sealed class UndoLog
{
    public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;

    public List<UndoOperation> Operations { get; set; } = new();

    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Nimbus",
        "last-run.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static bool Exists(string? path = null) => File.Exists(path ?? DefaultPath);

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
            // Best-effort: failing to record undo info must not fail the Apply.
        }
    }

    /// <summary>Load the log, or null if missing/empty/corrupt.</summary>
    public static UndoLog? Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (File.Exists(path))
            {
                var log = JsonSerializer.Deserialize<UndoLog>(File.ReadAllText(path));
                if (log is { Operations.Count: > 0 })
                    return log;
            }
        }
        catch
        {
            // Corrupt/unreadable — treat as "nothing to undo".
        }
        return null;
    }

    public static void Delete(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Ignore — a stale log is harmless; Load() re-validates.
        }
    }
}
