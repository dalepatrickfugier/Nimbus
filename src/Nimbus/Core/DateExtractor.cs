using System.Text.RegularExpressions;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.QuickTime;
using Directory = MetadataExtractor.Directory;

namespace Nimbus.Core;

/// <summary>Reads the "captured" date/time for a media file from its metadata.</summary>
public static class DateExtractor
{
    /// <summary>
    /// File extensions we attempt to scan. MetadataExtractor sniffs the actual
    /// container, so this is just the filter used when enumerating a folder.
    /// </summary>
    public static readonly IReadOnlySet<string> SupportedExtensions =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // Images
            ".jpg", ".jpeg", ".png", ".heic", ".heif",
            ".tif", ".tiff", ".webp", ".gif", ".bmp",
            ".cr2", ".nef", ".arw", ".dng", ".raf", ".rw2", ".orf",
            // Video
            ".mov", ".mp4", ".m4v", ".mpg", ".mpeg", ".avi", ".3gp", ".mkv",
        };

    public static bool IsSupported(string path) =>
        SupportedExtensions.Contains(Path.GetExtension(path));

    /// <summary>
    /// Non-media companion/sidecar files that should travel with the media file they
    /// share a base name with (edits, metadata, thumbnails).
    /// </summary>
    public static readonly IReadOnlySet<string> SidecarExtensions =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".xmp", ".aae", ".thm", ".json", ".dop", ".pp3", ".on1",
        };

    public static bool IsSidecar(string path) =>
        SidecarExtensions.Contains(Path.GetExtension(path));

    /// <summary>
    /// Determine the best available capture date. Prefers embedded metadata
    /// (EXIF for photos, QuickTime for video); falls back to the earlier of the
    /// file-system created/modified timestamps.
    /// </summary>
    public static (DateTime date, DateSource source) GetCaptureDate(string path)
    {
        // 1) Embedded metadata — the most trustworthy.
        var fromMetadata = TryReadMetadataDate(path);
        if (fromMetadata is { } m)
            return m;

        // 2) A date encoded in the file name (e.g. PXL_20230512_140233.jpg). Still a
        // real capture time, and far better than a file-system copy date.
        if (TryParseDateFromFileName(path) is { } named)
            return (named, DateSource.Filename);

        // 3) Fall back to the file system. "Created" is usually closest to when the
        // media landed here, but a copy can reset it later than the real content,
        // so take whichever of created/modified is earlier.
        var info = new FileInfo(path);
        var created = info.CreationTime;
        var modified = info.LastWriteTime;
        return modified < created
            ? (modified, DateSource.FileModified)
            : (created, DateSource.FileCreated);
    }

    // Date + time anywhere in the name, separators optional:
    // 20230512_140233, 2023-05-12 14.02.33, IMG_20230512-140233, etc.
    private static readonly Regex DateTimeInName = new(
        @"(?<!\d)(?<y>(?:19|20)\d{2})[-_.]?(?<mo>0[1-9]|1[0-2])[-_.]?(?<d>0[1-9]|[12]\d|3[01])[-_ tT.]?(?<h>[01]\d|2[0-3])[-_.:]?(?<mi>[0-5]\d)[-_.:]?(?<s>[0-5]\d)(?!\d)",
        RegexOptions.Compiled);

    // Date only (time unknown): 20230512, 2023-05-12, IMG-20230512-WA0001.
    private static readonly Regex DateOnlyInName = new(
        @"(?<!\d)(?<y>(?:19|20)\d{2})[-_.]?(?<mo>0[1-9]|1[0-2])[-_.]?(?<d>0[1-9]|[12]\d|3[01])(?!\d)",
        RegexOptions.Compiled);

    /// <summary>Extract a capture date/time embedded in the file name, if present.</summary>
    public static DateTime? TryParseDateFromFileName(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);

        var dt = DateTimeInName.Match(name);
        if (dt.Success && TryBuild(dt, withTime: true, out var withTime))
            return withTime;

        var d = DateOnlyInName.Match(name);
        if (d.Success && TryBuild(d, withTime: false, out var dateOnly))
            return dateOnly;

        return null;
    }

    private static bool TryBuild(Match m, bool withTime, out DateTime result)
    {
        result = default;
        try
        {
            result = new DateTime(
                int.Parse(m.Groups["y"].Value),
                int.Parse(m.Groups["mo"].Value),
                int.Parse(m.Groups["d"].Value),
                withTime ? int.Parse(m.Groups["h"].Value) : 0,
                withTime ? int.Parse(m.Groups["mi"].Value) : 0,
                withTime ? int.Parse(m.Groups["s"].Value) : 0);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false; // e.g. 2023-02-30
        }
    }

    /// <summary>
    /// Guards against "unset" metadata dates — notably the QuickTime/MP4 1904 epoch,
    /// which shows up when the creation field is zero. A real digital-media date is
    /// well after this, so anything before 1990 is treated as missing.
    /// </summary>
    public static bool IsPlausibleCaptureDate(DateTime date) => date.Year >= 1990;

    private static (DateTime, DateSource)? TryReadMetadataDate(string path)
    {
        IReadOnlyList<Directory> directories;
        try
        {
            directories = ImageMetadataReader.ReadMetadata(path);
        }
        catch
        {
            // Unsupported container (e.g. some .mpg/.avi) or unreadable file.
            return null;
        }

        // 1) EXIF DateTimeOriginal — the moment the shutter fired.
        var subIfd = directories.OfType<ExifSubIfdDirectory>().FirstOrDefault();
        if (subIfd is not null &&
            subIfd.TryGetDateTime(ExifDirectoryBase.TagDateTimeOriginal, out var original))
            return (original, DateSource.Exif);

        // 2) EXIF DateTimeDigitized as a secondary EXIF signal.
        if (subIfd is not null &&
            subIfd.TryGetDateTime(ExifDirectoryBase.TagDateTimeDigitized, out var digitized))
            return (digitized, DateSource.Exif);

        // 3) QuickTime / MP4 movie-header creation time. Per spec this is UTC (and in
        // practice devices/recorders write UTC), so convert to local to match what
        // Windows Explorer shows. Ignore the 1904 epoch, which means "unset".
        var qt = directories.OfType<QuickTimeMovieHeaderDirectory>().FirstOrDefault();
        if (qt is not null &&
            qt.TryGetDateTime(QuickTimeMovieHeaderDirectory.TagCreated, out var qtCreated) &&
            IsPlausibleCaptureDate(qtCreated))
        {
            var local = DateTime.SpecifyKind(qtCreated, DateTimeKind.Utc).ToLocalTime();
            return (local, DateSource.QuickTime);
        }

        // 4) Base IFD0 DateTime (last-modified per the camera).
        var ifd0 = directories.OfType<ExifIfd0Directory>().FirstOrDefault();
        if (ifd0 is not null &&
            ifd0.TryGetDateTime(ExifDirectoryBase.TagDateTime, out var ifd0Date))
            return (ifd0Date, DateSource.Exif);

        return null;
    }
}
