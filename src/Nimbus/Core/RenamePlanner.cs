namespace Nimbus.Core;

/// <summary>
/// Computes the proposed new file name for each item, guaranteeing uniqueness within the
/// target directory. Files that share a folder and base name — RAW+JPEG, HEIC+MOV, and
/// their sidecars — are treated as one group and given the <em>same</em> new base name so
/// the pairing survives. Collisions add a <c>(1)</c>, <c>(2)</c>… suffix to the whole group.
/// </summary>
public static class RenamePlanner
{
    private static readonly char[] InvalidChars = Path.GetInvalidFileNameChars();

    private sealed record Group(string Directory, string BaseName, List<MediaItem> Members, DateTime Date);

    private sealed class DirBaseComparer : IEqualityComparer<(string Dir, string Base)>
    {
        public bool Equals((string Dir, string Base) a, (string Dir, string Base) b) =>
            string.Equals(a.Dir, b.Dir, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(a.Base, b.Base, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Dir, string Base) k) =>
            HashCode.Combine(k.Dir.ToLowerInvariant(), k.Base.ToLowerInvariant());
    }

    public static void Plan(IEnumerable<MediaItem> items, RenameOptions options)
    {
        var all = items.ToList();

        // 1) Resolve per-item skip reasons; collect the ones that will actually be named.
        var includable = new List<MediaItem>();
        foreach (var item in all)
        {
            if (!item.Include)
            {
                Clear(item, string.Empty);
            }
            else if (item.CapturedDate is null)
            {
                Clear(item, "No date available");
            }
            else if (options.RequireCaptureDate && !item.DateSource.IsCaptureDate())
            {
                Clear(item, "Skipped (no capture date)");
            }
            else
            {
                includable.Add(item);
            }
        }

        // 2) Group companions together by folder + base name.
        var groups = includable
            .GroupBy(
                i => (Dir: Path.GetDirectoryName(i.SourcePath) ?? string.Empty,
                      Base: Path.GetFileNameWithoutExtension(i.SourcePath)),
                new DirBaseComparer())
            .Select(g => new Group(g.Key.Dir, g.Key.Base, g.ToList(), RepresentativeDate(g.ToList())))
            .ToList();

        // 3) Deterministic order so the (1)/(2) suffixes are stable across runs
        //    (matters for same-second bursts).
        groups.Sort((a, b) =>
        {
            var byDate = a.Date.CompareTo(b.Date);
            if (byDate != 0) return byDate;
            var byDir = string.Compare(a.Directory, b.Directory, StringComparison.OrdinalIgnoreCase);
            return byDir != 0 ? byDir : string.Compare(a.BaseName, b.BaseName, StringComparison.OrdinalIgnoreCase);
        });

        var claimed = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var group in groups)
        {
            var targetDir = ResolveTargetDirectory(group.Members[0], options);
            if (!claimed.TryGetValue(targetDir, out var used))
            {
                used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                claimed[targetDir] = used;
            }

            string baseName;
            try
            {
                baseName = Sanitize(group.Date.ToString(options.DateFormat));
            }
            catch (FormatException)
            {
                SetGroupStatus(group, "Invalid date format");
                continue;
            }

            if (string.IsNullOrWhiteSpace(baseName))
            {
                SetGroupStatus(group, "Empty name from format");
                continue;
            }

            // Every filename the group will produce (each member + each sidecar) must be free.
            var extensions = GroupExtensions(group, options);
            var groupSources = GroupSourcePaths(group);

            var candidate = baseName;
            var counter = 1;
            while (extensions.Any(ext =>
                used.Contains(candidate + ext) || TargetOccupied(targetDir, candidate + ext, groupSources)))
            {
                candidate = $"{baseName} ({counter++})";
            }

            foreach (var ext in extensions)
                used.Add(candidate + ext);

            foreach (var member in group.Members)
            {
                member.ProposedName = candidate + Ext(member.Extension, options);
                var sidecars = member.Companions.Count;
                member.Status =
                    string.Equals(member.ProposedName, member.OriginalName, StringComparison.OrdinalIgnoreCase)
                        ? "Unchanged"
                        : sidecars > 0
                            ? $"Ready (+{sidecars} sidecar{(sidecars == 1 ? "" : "s")})"
                            : "Ready";
            }
        }
    }

    /// <summary>
    /// Resolves the directory a file will land in. For rename-in-place this is the file's
    /// own folder. For Move/Copy it is the output folder, with the file's path relative to
    /// <see cref="RenameOptions.SourceRoot"/> preserved beneath it.
    /// </summary>
    public static string ResolveTargetDirectory(MediaItem item, RenameOptions options)
    {
        var sourceDir = Path.GetDirectoryName(item.SourcePath) ?? string.Empty;
        if (options.Action == FileAction.RenameInPlace || string.IsNullOrEmpty(options.OutputFolder))
            return sourceDir;

        var relative = string.Empty;
        if (!string.IsNullOrEmpty(options.SourceRoot))
        {
            relative = Path.GetRelativePath(options.SourceRoot, sourceDir);
            if (relative == "." || relative.StartsWith("..", StringComparison.Ordinal))
                relative = string.Empty;
        }

        return relative.Length == 0
            ? options.OutputFolder!
            : Path.Combine(options.OutputFolder!, relative);
    }

    private static DateTime RepresentativeDate(List<MediaItem> members) =>
        members
            .OrderBy(m => SourceRank(m.DateSource))
            .ThenBy(m => m.CapturedDate)
            .First()
            .CapturedDate!.Value;

    // Lower rank = more trustworthy; used to pick the group's date.
    private static int SourceRank(DateSource source) => source switch
    {
        DateSource.Exif => 0,
        DateSource.QuickTime => 1,
        DateSource.Filename => 2,
        DateSource.FileCreated => 3,
        DateSource.FileModified => 4,
        _ => 5,
    };

    private static List<string> GroupExtensions(Group group, RenameOptions options)
    {
        var exts = new List<string>();
        foreach (var member in group.Members)
        {
            exts.Add(Ext(member.Extension, options));
            foreach (var companion in member.Companions)
                exts.Add(Ext(Path.GetExtension(companion), options));
        }
        return exts.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static HashSet<string> GroupSourcePaths(Group group)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var member in group.Members)
        {
            set.Add(Path.GetFullPath(member.SourcePath));
            foreach (var companion in member.Companions)
                set.Add(Path.GetFullPath(companion));
        }
        return set;
    }

    /// <summary>True if a file that isn't part of this group already sits at the target.</summary>
    private static bool TargetOccupied(string targetDir, string filename, HashSet<string> groupSources)
    {
        var targetPath = Path.Combine(targetDir, filename);
        if (!File.Exists(targetPath))
            return false;
        return !groupSources.Contains(Path.GetFullPath(targetPath));
    }

    private static string Ext(string extension, RenameOptions options) =>
        options.LowercaseExtension ? extension.ToLowerInvariant() : extension;

    private static void Clear(MediaItem item, string status)
    {
        item.ProposedName = string.Empty;
        item.Status = status;
    }

    private static void SetGroupStatus(Group group, string status)
    {
        foreach (var member in group.Members)
            Clear(member, status);
    }

    private static string Sanitize(string name)
    {
        if (name.IndexOfAny(InvalidChars) < 0)
            return name.Trim();

        var chars = name.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (Array.IndexOf(InvalidChars, chars[i]) >= 0)
                chars[i] = '-';
        }
        return new string(chars).Trim();
    }
}
