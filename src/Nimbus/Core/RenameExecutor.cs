namespace Nimbus.Core;

public sealed record RenameResult(int Succeeded, int Skipped, int Failed)
{
    public int Total => Succeeded + Skipped + Failed;

    /// <summary>The operations actually performed, for building an undo log.</summary>
    public IReadOnlyList<UndoOperation> Operations { get; init; } = Array.Empty<UndoOperation>();
}

/// <summary>Applies a planned set of renames/moves/copies to disk, sidecars included.</summary>
public static class RenameExecutor
{
    public static RenameResult Apply(
        IEnumerable<MediaItem> items,
        RenameOptions options,
        IProgress<MediaItem>? progress = null)
    {
        int ok = 0, skipped = 0, failed = 0;
        var operations = new List<UndoOperation>();

        foreach (var item in items)
        {
            if (!item.Include || string.IsNullOrEmpty(item.ProposedName) || item.Status is "Unchanged")
            {
                skipped++;
                if (item.Include && item.Status is "Unchanged")
                    item.Status = "Skipped (unchanged)";
                progress?.Report(item);
                continue;
            }

            var targetDir = RenamePlanner.ResolveTargetDirectory(item, options);
            var mediaMoved = false;

            try
            {
                if (options.Action != FileAction.RenameInPlace)
                    System.IO.Directory.CreateDirectory(targetDir);

                var targetPath = Path.Combine(targetDir, item.ProposedName);
                Transfer(item.SourcePath, targetPath, options.Action);
                operations.Add(new UndoOperation(options.Action, item.SourcePath, targetPath));
                ok++;
                mediaMoved = true;
            }
            catch (Exception ex)
            {
                item.Status = $"Failed: {ex.Message}";
                failed++;
            }

            if (mediaMoved)
            {
                // Move/copy each sidecar to the same base name so pairs stay together.
                var baseName = Path.GetFileNameWithoutExtension(item.ProposedName);
                var sidecarsMoved = 0;
                var sidecarsFailed = 0;
                foreach (var companion in item.Companions)
                {
                    try
                    {
                        var ext = options.LowercaseExtension
                            ? Path.GetExtension(companion).ToLowerInvariant()
                            : Path.GetExtension(companion);
                        var companionTarget = Path.Combine(targetDir, baseName + ext);
                        Transfer(companion, companionTarget, options.Action);
                        operations.Add(new UndoOperation(options.Action, companion, companionTarget));
                        sidecarsMoved++;
                    }
                    catch
                    {
                        sidecarsFailed++;
                    }
                }

                ok += sidecarsMoved;
                failed += sidecarsFailed;

                item.Status = options.Action == FileAction.CopyToOutput ? "Copied" : "Done";
                if (item.Companions.Count > 0)
                    item.Status += $" (+{sidecarsMoved} sidecar{(sidecarsMoved == 1 ? "" : "s")})";
                if (sidecarsFailed > 0)
                    item.Status += $", {sidecarsFailed} failed";
            }

            progress?.Report(item);
        }

        return new RenameResult(ok, skipped, failed) { Operations = operations };
    }

    private static void Transfer(string source, string target, FileAction action)
    {
        if (action == FileAction.CopyToOutput)
            File.Copy(source, target, overwrite: false);
        else
            FileOps.Move(source, target);
    }
}
