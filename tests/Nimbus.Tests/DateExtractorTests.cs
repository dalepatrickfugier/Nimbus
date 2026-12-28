using Nimbus.Core;
using Xunit;

namespace Nimbus.Tests;

public class DateExtractorTests
{
    [Theory]
    [InlineData("photo.JPG", true)]
    [InlineData("clip.HEIC", true)]
    [InlineData("movie.mpg", true)]
    [InlineData("notes.txt", false)]
    [InlineData("archive.zip", false)]
    public void IsSupported_matches_media_extensions(string name, bool expected) =>
        Assert.Equal(expected, DateExtractor.IsSupported(name));

    [Fact]
    public void GetCaptureDate_falls_back_to_file_created_when_no_metadata_or_name_date()
    {
        using var dir = new TempDir();
        var created = new DateTime(2026, 7, 16, 8, 30, 0);
        var path = dir.Write("vacation.jpg", created);

        var (date, source) = DateExtractor.GetCaptureDate(path);

        Assert.Equal(DateSource.FileCreated, source);
        Assert.Equal(created, date);
    }

    [Fact]
    public void GetCaptureDate_prefers_filename_date_over_file_time()
    {
        using var dir = new TempDir();
        // File-system date deliberately different from the name's date.
        var path = dir.Write("PXL_20230512_140233.jpg", new DateTime(2025, 1, 1));

        var (date, source) = DateExtractor.GetCaptureDate(path);

        Assert.Equal(DateSource.Filename, source);
        Assert.Equal(new DateTime(2023, 5, 12, 14, 2, 33), date);
    }

    [Theory]
    [InlineData("PXL_20230512_140233.jpg", "2023-05-12 14:02:33")]
    [InlineData("IMG_20230512-140233.jpg", "2023-05-12 14:02:33")]
    [InlineData("Screenshot 2023-05-12 14.02.33.png", "2023-05-12 14:02:33")]
    [InlineData("IMG-20230512-WA0001.jpg", "2023-05-12 00:00:00")]
    [InlineData("2023-05-12.jpg", "2023-05-12 00:00:00")]
    public void TryParseDateFromFileName_reads_known_patterns(string name, string expectedIso)
    {
        var parsed = DateExtractor.TryParseDateFromFileName(name);
        Assert.Equal(DateTime.Parse(expectedIso), parsed);
    }

    [Theory]
    [InlineData("vacation.jpg")]              // no date at all
    [InlineData("2023-02-30.jpg")]            // impossible date
    [InlineData("IMG_123456789.jpg")]         // long digit run, not a date
    public void TryParseDateFromFileName_returns_null_when_no_valid_date(string name) =>
        Assert.Null(DateExtractor.TryParseDateFromFileName(name));

    [Theory]
    [InlineData(1904, false)]   // QuickTime/MP4 epoch = "unset"
    [InlineData(1970, false)]
    [InlineData(1989, false)]
    [InlineData(1990, true)]
    [InlineData(2024, true)]
    public void IsPlausibleCaptureDate_rejects_pre_1990_sentinels(int year, bool expected) =>
        Assert.Equal(expected, DateExtractor.IsPlausibleCaptureDate(new DateTime(year, 6, 1)));
}
