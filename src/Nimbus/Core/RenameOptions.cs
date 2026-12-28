namespace Nimbus.Core;

public enum FileAction
{
    RenameInPlace,
    MoveToOutput,
    CopyToOutput,
}

/// <summary>User-configurable settings that drive planning and execution.</summary>
public sealed class RenameOptions
{
    /// <summary>
    /// A .NET date/time format string, e.g. <c>yyyy.MM.dd HH.mm.ss</c>. Characters
    /// that are illegal in file names (such as <c>:</c> on Windows) are sanitized
    /// to <c>-</c> when the name is produced.
    /// </summary>
    public string DateFormat { get; set; } = "yyyy.MM.dd HH.mm.ss";

    public FileAction Action { get; set; } = FileAction.RenameInPlace;

    /// <summary>Destination for Move/Copy actions. Ignored for rename-in-place.</summary>
    public string? OutputFolder { get; set; }

    /// <summary>
    /// The folder that was scanned. Used to preserve each file's subfolder
    /// structure beneath <see cref="OutputFolder"/> for Move/Copy actions.
    /// </summary>
    public string? SourceRoot { get; set; }

    /// <summary>Recurse into subdirectories when scanning the source folder.</summary>
    public bool Recursive { get; set; }

    /// <summary>Lower-case the file extension in the new name (e.g. .JPG -> .jpg).</summary>
    public bool LowercaseExtension { get; set; } = true;

    /// <summary>
    /// Only rename files whose date is a real capture time (embedded metadata or a date
    /// in the file name). Files dated only from the file system are skipped.
    /// </summary>
    public bool RequireCaptureDate { get; set; }
}
