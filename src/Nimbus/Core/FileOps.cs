namespace Nimbus.Core;

/// <summary>Low-level file operations with correct behavior on case-insensitive volumes.</summary>
public static class FileOps
{
    /// <summary>
    /// Move/rename a file. Handles the Windows case where the source and destination
    /// differ only by letter case (e.g. <c>PHOTO.JPG</c> → <c>photo.jpg</c>): on a
    /// case-insensitive filesystem <see cref="File.Move(string,string)"/> sees them as
    /// the same path, so we route through a unique temporary name.
    /// </summary>
    public static void Move(string source, string destination)
    {
        var fullSource = Path.GetFullPath(source);
        var fullDest = Path.GetFullPath(destination);

        var caseOnly =
            string.Equals(fullSource, fullDest, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(fullSource, fullDest, StringComparison.Ordinal);

        if (caseOnly)
        {
            var temp = MakeTempPath(destination);
            File.Move(source, temp);
            File.Move(temp, destination);
        }
        else
        {
            File.Move(source, destination);
        }
    }

    private static string MakeTempPath(string destination)
    {
        var candidate = destination + ".nimbus-tmp";
        var counter = 1;
        while (File.Exists(candidate))
            candidate = $"{destination}.nimbus-tmp{counter++}";
        return candidate;
    }
}
