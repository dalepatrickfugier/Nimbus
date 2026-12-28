using Nimbus.Core;
using Xunit;

namespace Nimbus.Tests;

public class RenameExecutorTests
{
    private static List<MediaItem> Scan(string folder)
    {
        var items = new List<MediaItem>();
        foreach (var f in Directory.EnumerateFiles(folder))
        {
            if (!DateExtractor.IsSupported(f)) continue;
            var (date, source) = DateExtractor.GetCaptureDate(f);
            items.Add(new MediaItem(f) { CapturedDate = date, DateSource = source });
        }
        return items;
    }

    [Fact]
    public void Copy_leaves_originals_and_writes_to_output()
    {
        using var dir = new TempDir();
        var src = dir.Combine("src");
        var outDir = dir.Combine("out");
        Directory.CreateDirectory(src);
        File.WriteAllText(Path.Combine(src, "a.jpg"), "x");
        File.SetCreationTime(Path.Combine(src, "a.jpg"), new DateTime(2020, 1, 2, 3, 4, 5));

        var items = Scan(src);
        var options = new RenameOptions { Action = FileAction.CopyToOutput, OutputFolder = outDir, DateFormat = "yyyy-MM-dd HH-mm-ss" };
        RenamePlanner.Plan(items, options);
        var result = RenameExecutor.Apply(items, options);

        Assert.Equal(1, result.Succeeded);
        Assert.True(File.Exists(Path.Combine(src, "a.jpg")));         // original kept
        Assert.Single(Directory.GetFiles(outDir));                    // copy written
        Assert.Single(result.Operations);                             // recorded for undo
    }

    [Fact]
    public void Rename_in_place_is_idempotent_on_second_run()
    {
        using var dir = new TempDir();
        File.WriteAllText(dir.Combine("a.jpg"), "x");
        File.SetCreationTime(dir.Combine("a.jpg"), new DateTime(2021, 5, 5, 5, 5, 5));

        var options = new RenameOptions { Action = FileAction.RenameInPlace, DateFormat = "yyyy-MM-dd HH-mm-ss" };

        var first = Scan(dir.Path);
        RenamePlanner.Plan(first, options);
        var r1 = RenameExecutor.Apply(first, options);
        Assert.Equal(1, r1.Succeeded);

        var second = Scan(dir.Path);
        RenamePlanner.Plan(second, options);
        var r2 = RenameExecutor.Apply(second, options);
        Assert.Equal(0, r2.Succeeded);   // already correctly named
        Assert.Equal(1, r2.Skipped);
    }
}
