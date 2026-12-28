using System.ComponentModel;

namespace Nimbus.Core;

/// <summary>Where the capture date/time was ultimately read from.</summary>
public enum DateSource
{
    None,
    Exif,
    QuickTime,
    Filename,
    FileCreated,
    FileModified,
}

/// <summary>Helpers for classifying how trustworthy a <see cref="DateSource"/> is.</summary>
public static class DateSourceExtensions
{
    /// <summary>
    /// True when the date reflects a real capture time (embedded metadata or a date
    /// encoded in the file name) rather than a file-system timestamp that may just be
    /// a copy/download date.
    /// </summary>
    public static bool IsCaptureDate(this DateSource source) =>
        source is DateSource.Exif or DateSource.QuickTime or DateSource.Filename;
}

/// <summary>
/// One media file discovered during a scan, together with the date we detected
/// and the name we intend to give it. Implements <see cref="INotifyPropertyChanged"/>
/// so the grid updates live as the plan is (re)computed.
/// </summary>
public sealed class MediaItem : INotifyPropertyChanged
{
    private bool _include = true;
    private DateTime? _capturedDate;
    private DateSource _dateSource;
    private string _proposedName = string.Empty;
    private string _status = string.Empty;

    public MediaItem(string sourcePath)
    {
        SourcePath = sourcePath;
        OriginalName = Path.GetFileName(sourcePath);
    }

    public string SourcePath { get; }

    public string OriginalName { get; }

    public string Extension => Path.GetExtension(SourcePath);

    /// <summary>
    /// Non-media sidecar files sharing this file's folder and base name (e.g. an
    /// <c>.xmp</c> next to a RAW). They are renamed/moved alongside this item so the
    /// pairing is preserved. Not shown as separate rows.
    /// </summary>
    public List<string> Companions { get; } = new();

    /// <summary>Whether this row participates in the Apply operation.</summary>
    public bool Include
    {
        get => _include;
        set => Set(ref _include, value);
    }

    public DateTime? CapturedDate
    {
        get => _capturedDate;
        set => Set(ref _capturedDate, value);
    }

    public DateSource DateSource
    {
        get => _dateSource;
        set { if (Set(ref _dateSource, value)) OnChanged(nameof(DateSourceText)); }
    }

    public string DateSourceText => DateSource switch
    {
        DateSource.Exif => "EXIF",
        DateSource.QuickTime => "Video",
        DateSource.Filename => "File name",
        DateSource.FileCreated => "File created",
        DateSource.FileModified => "File modified",
        _ => "—",
    };

    public string CapturedDateText =>
        CapturedDate is { } d ? d.ToString("yyyy-MM-dd HH:mm:ss") : "—";

    public string ProposedName
    {
        get => _proposedName;
        set => Set(ref _proposedName, value);
    }

    public string Status
    {
        get => _status;
        set => Set(ref _status, value);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool Set<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        OnChanged(name);
        // CapturedDate drives a computed text column too.
        if (name == nameof(CapturedDate))
            OnChanged(nameof(CapturedDateText));
        return true;
    }

    private void OnChanged(string? name) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
