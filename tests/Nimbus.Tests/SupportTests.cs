using Nimbus.Core;
using Xunit;

namespace Nimbus.Tests;

public class FileOpsTests
{
    [Fact]
    public void Move_handles_case_only_rename_on_insensitive_filesystem()
    {
        using var dir = new TempDir();
        var upper = dir.Combine("PHOTO.JPG");
        File.WriteAllText(upper, "x");

        FileOps.Move(upper, dir.Combine("photo.jpg"));

        var names = Directory.GetFiles(dir.Path).Select(Path.GetFileName).ToArray();
        Assert.Single(names);
        Assert.Equal("photo.jpg", names[0]);
    }
}

public class AppSettingsTests
{
    [Fact]
    public void Settings_round_trip_through_disk()
    {
        using var dir = new TempDir();
        var path = dir.Combine("settings.json");
        new AppSettings
        {
            SourceFolder = @"C:\photos",
            Action = 2,
            Recursive = true,
            LowercaseExtension = false,
            RequireCaptureDate = true,
        }.Save(path);

        var reloaded = AppSettings.Load(path);

        Assert.Equal(@"C:\photos", reloaded.SourceFolder);
        Assert.Equal(2, reloaded.Action);
        Assert.True(reloaded.Recursive);
        Assert.False(reloaded.LowercaseExtension);
        Assert.True(reloaded.RequireCaptureDate);
    }

    [Fact]
    public void Load_returns_defaults_for_missing_file()
    {
        using var dir = new TempDir();
        var settings = AppSettings.Load(dir.Combine("nope.json"));
        Assert.Equal("yyyy.MM.dd HH.mm.ss", settings.DateFormat);
    }

    [Fact]
    public void Load_returns_defaults_for_corrupt_file()
    {
        using var dir = new TempDir();
        var path = dir.Combine("settings.json");
        File.WriteAllText(path, "{ this is not valid json");
        var settings = AppSettings.Load(path);
        Assert.True(settings.LowercaseExtension); // default, no throw
    }
}
