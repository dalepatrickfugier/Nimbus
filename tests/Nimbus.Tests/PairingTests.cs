using Nimbus.Core;
using Xunit;

namespace Nimbus.Tests;

public class PairingTests
{
    private static MediaItem Item(string path, DateTime date, DateSource source = DateSource.Exif) =>
        new(path) { CapturedDate = date, DateSource = source };

    private static string Base(string proposedName) => Path.GetFileNameWithoutExtension(proposedName);

    [Fact]
    public void Raw_and_jpeg_pair_get_the_same_base_name()
    {
        var when = new DateTime(2023, 5, 12, 14, 2, 33);
        var items = new List<MediaItem>
        {
            Item(@"C:\src\IMG_1234.CR2", when),
            Item(@"C:\src\IMG_1234.JPG", when),
        };

        RenamePlanner.Plan(items, new RenameOptions { DateFormat = "yyyy-MM-dd HH-mm-ss" });

        Assert.Equal(Base(items[0].ProposedName), Base(items[1].ProposedName));
        Assert.Contains(items.Select(i => i.ProposedName), n => n.EndsWith(".cr2"));
        Assert.Contains(items.Select(i => i.ProposedName), n => n.EndsWith(".jpg"));
        // Neither gets a collision suffix — they're one group, not two colliding files.
        Assert.All(items, i => Assert.DoesNotContain("(1)", i.ProposedName));
    }

    [Fact]
    public void Live_photo_heic_and_mov_get_the_same_base_name()
    {
        var when = new DateTime(2024, 1, 2, 3, 4, 5);
        var items = new List<MediaItem>
        {
            Item(@"C:\p\IMG_9.HEIC", when),
            Item(@"C:\p\IMG_9.MOV", when, DateSource.QuickTime),
        };

        RenamePlanner.Plan(items, new RenameOptions { DateFormat = "yyyy-MM-dd HH-mm-ss" });

        Assert.Equal(Base(items[0].ProposedName), Base(items[1].ProposedName));
    }

    [Fact]
    public void Same_second_files_get_deterministic_collision_order_regardless_of_input_order()
    {
        var when = new DateTime(2026, 7, 16, 8, 30, 0);

        List<MediaItem> Plan(params MediaItem[] items)
        {
            var list = items.ToList();
            RenamePlanner.Plan(list, new RenameOptions { DateFormat = "yyyy-MM-dd HH-mm-ss" });
            return list;
        }

        var forward = Plan(Item(@"C:\src\a.jpg", when), Item(@"C:\src\b.jpg", when));
        var reverse = Plan(Item(@"C:\src\b.jpg", when), Item(@"C:\src\a.jpg", when));

        string NameOf(List<MediaItem> l, string original) => l.First(i => i.OriginalName == original).ProposedName;

        // 'a' sorts first, so it keeps the clean name and 'b' gets the (1) — both orders.
        Assert.DoesNotContain("(1)", NameOf(forward, "a.jpg"));
        Assert.Contains("(1)", NameOf(forward, "b.jpg"));
        Assert.Equal(NameOf(forward, "a.jpg"), NameOf(reverse, "a.jpg"));
        Assert.Equal(NameOf(forward, "b.jpg"), NameOf(reverse, "b.jpg"));
    }

    [Fact]
    public void Executor_moves_sidecar_alongside_its_media_and_undo_restores_both()
    {
        using var dir = new TempDir();
        var raw = dir.Combine("IMG_1234.jpg");
        var xmp = dir.Combine("IMG_1234.xmp");
        File.WriteAllText(raw, "x");
        File.WriteAllText(xmp, "edits");
        File.SetCreationTime(raw, new DateTime(2023, 5, 12, 14, 2, 33));

        var item = new MediaItem(raw)
        {
            CapturedDate = new DateTime(2023, 5, 12, 14, 2, 33),
            DateSource = DateSource.Exif,
        };
        item.Companions.Add(xmp);

        var options = new RenameOptions { Action = FileAction.RenameInPlace, DateFormat = "yyyy-MM-dd HH-mm-ss" };
        var items = new List<MediaItem> { item };
        RenamePlanner.Plan(items, options);
        var result = RenameExecutor.Apply(items, options);

        var expected = "2023-05-12 14-02-33";
        Assert.True(File.Exists(dir.Combine(expected + ".jpg")));   // media renamed
        Assert.True(File.Exists(dir.Combine(expected + ".xmp")));   // sidecar followed
        Assert.False(File.Exists(raw));
        Assert.False(File.Exists(xmp));
        Assert.Equal(2, result.Operations.Count);                   // both recorded for undo

        var undo = UndoService.Undo(new UndoLog { Operations = result.Operations.ToList() });
        Assert.Equal(2, undo.Undone);
        Assert.True(File.Exists(raw));                              // both back
        Assert.True(File.Exists(xmp));
    }
}
