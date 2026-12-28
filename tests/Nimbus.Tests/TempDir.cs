namespace Nimbus.Tests;

/// <summary>A throwaway temp directory for a test, deleted on dispose.</summary>
internal sealed class TempDir : IDisposable
{
    public string Path { get; }

    public TempDir()
    {
        Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "NimbusTests_" + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(Path);
    }

    public string Combine(params string[] parts) =>
        System.IO.Path.Combine(new[] { Path }.Concat(parts).ToArray());

    /// <summary>Create a dummy file; optionally stamp its creation/modified time.</summary>
    public string Write(string relativePath, DateTime? created = null)
    {
        var full = Combine(relativePath.Split('/', '\\'));
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.WriteAllText(full, "dummy");
        if (created is { } c)
        {
            File.SetCreationTime(full, c);
            File.SetLastWriteTime(full, c.AddHours(1)); // later, so "created" wins the fallback
        }
        return full;
    }

    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); }
        catch { /* best-effort cleanup */ }
    }
}
