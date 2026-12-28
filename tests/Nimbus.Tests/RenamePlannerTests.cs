using Nimbus.Core;
using Xunit;

namespace Nimbus.Tests;

public class RenamePlannerTests
{
    private static MediaItem Item(string path, DateTime? date, DateSource source = DateSource.Exif) =>
        new(path) { CapturedDate = date, DateSource = source };

    [Fact]
    public void Plan_produces_windows_safe_names_and_resolves_collisions()
    {
        var same = new DateTime(2026, 7, 16, 8, 30, 0);
        var items = new List<MediaItem>
        {
            Item(@"C:\src\a.jpg", same),
            Item(@"C:\src\b.JPG", same), // same instant -> collision
        };

        RenamePlanner.Plan(items, new RenameOptions { DateFormat = "yyyy-MM-dd HH:mm:ss" });

        var names = items.Select(i => i.ProposedName).ToList();
        Assert.All(names, n => Assert.DoesNotContain(':', n));      // colon sanitized
        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Contains(names, n => n.Contains(" (1)"));            // parenthesized suffix
        Assert.Contains(names, n => n.EndsWith(".jpg"));            // extension lowercased
    }

    [Fact]
    public void Plan_marks_items_without_a_date()
    {
        var items = new List<MediaItem> { Item(@"C:\src\a.jpg", date: null, DateSource.None) };
        RenamePlanner.Plan(items, new RenameOptions());
        Assert.Equal("No date available", items[0].Status);
        Assert.Equal("", items[0].ProposedName);
    }

    [Fact]
    public void Plan_reports_invalid_format_string()
    {
        var items = new List<MediaItem> { Item(@"C:\src\a.jpg", new DateTime(2026, 1, 1)) };
        RenamePlanner.Plan(items, new RenameOptions { DateFormat = "%" });
        Assert.Equal("Invalid date format", items[0].Status);
    }

    [Fact]
    public void RequireCaptureDate_skips_file_time_only_items_but_keeps_metadata_and_filename()
    {
        var items = new List<MediaItem>
        {
            Item(@"C:\src\exif.jpg", new DateTime(2026, 1, 1), DateSource.Exif),
            Item(@"C:\src\named.jpg", new DateTime(2026, 1, 2), DateSource.Filename),
            Item(@"C:\src\ftime.jpg", new DateTime(2026, 1, 3), DateSource.FileCreated),
        };

        RenamePlanner.Plan(items, new RenameOptions { RequireCaptureDate = true, DateFormat = "yyyy-MM-dd" });

        Assert.Equal("Ready", items[0].Status);
        Assert.Equal("Ready", items[1].Status);
        Assert.Equal("Skipped (no capture date)", items[2].Status);
        Assert.Equal("", items[2].ProposedName);
    }

    [Fact]
    public void Copy_preserves_relative_subfolder_structure_in_target()
    {
        var item = Item(@"C:\src\2024\trip\deep.jpg", new DateTime(2024, 6, 2, 11, 0, 0));
        var options = new RenameOptions
        {
            Action = FileAction.CopyToOutput,
            OutputFolder = @"D:\out",
            SourceRoot = @"C:\src",
        };

        var target = RenamePlanner.ResolveTargetDirectory(item, options);

        Assert.Equal(Path.Combine(@"D:\out", "2024", "trip"), target);
    }
}
