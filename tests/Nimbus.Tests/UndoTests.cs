using Nimbus.Core;
using Xunit;

namespace Nimbus.Tests;

public class UndoTests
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
    public void Undo_restores_renamed_files_to_original_names()
    {
        using var dir = new TempDir();
        File.WriteAllText(dir.Combine("a.jpg"), "x");
        File.SetCreationTime(dir.Combine("a.jpg"), new DateTime(2021, 1, 1, 1, 1, 1));

        var options = new RenameOptions { Action = FileAction.RenameInPlace, DateFormat = "yyyy-MM-dd HH-mm-ss" };
        var items = Scan(dir.Path);
        RenamePlanner.Plan(items, options);
        var result = RenameExecutor.Apply(items, options);

        Assert.False(File.Exists(dir.Combine("a.jpg")));

        var undo = UndoService.Undo(new UndoLog { Operations = result.Operations.ToList() });

        Assert.Equal(1, undo.Undone);
        Assert.True(File.Exists(dir.Combine("a.jpg")));
    }

    [Fact]
    public void Undo_of_copy_deletes_the_copy_and_keeps_the_source()
    {
        using var dir = new TempDir();
        var src = dir.Combine("src");
        var outDir = dir.Combine("out");
        Directory.CreateDirectory(src);
        File.WriteAllText(Path.Combine(src, "c.jpg"), "x");
        File.SetCreationTime(Path.Combine(src, "c.jpg"), new DateTime(2023, 3, 3, 3, 3, 3));

        var options = new RenameOptions { Action = FileAction.CopyToOutput, OutputFolder = outDir, DateFormat = "yyyy-MM-dd HH-mm-ss" };
        var items = Scan(src);
        RenamePlanner.Plan(items, options);
        var result = RenameExecutor.Apply(items, options);
        Assert.Single(Directory.GetFiles(outDir));

        var undo = UndoService.Undo(new UndoLog { Operations = result.Operations.ToList() });

        Assert.Equal(1, undo.Undone);
        Assert.Empty(Directory.GetFiles(outDir));               // copy removed
        Assert.True(File.Exists(Path.Combine(src, "c.jpg")));   // source untouched
    }

    [Fact]
    public void UndoLog_round_trips_through_disk()
    {
        using var dir = new TempDir();
        var path = dir.Combine("last-run.json");
        new UndoLog { Operations = { new UndoOperation(FileAction.MoveToOutput, @"C:\a\x.jpg", @"D:\b\y.jpg") } }.Save(path);

        Assert.True(UndoLog.Exists(path));
        var reloaded = UndoLog.Load(path);
        Assert.NotNull(reloaded);
        Assert.Single(reloaded!.Operations);
        Assert.Equal(@"D:\b\y.jpg", reloaded.Operations[0].To);

        UndoLog.Delete(path);
        Assert.False(UndoLog.Exists(path));
    }
}
