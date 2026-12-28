namespace Nimbus.Core;

public sealed record UndoResult(int Undone, int Skipped, int Failed)
{
    public int Total => Undone + Skipped + Failed;
}

/// <summary>Reverses the operations recorded in an <see cref="UndoLog"/>.</summary>
public static class UndoService
{
    public static UndoResult Undo(UndoLog log)
    {
        int undone = 0, skipped = 0, failed = 0;

        // Reverse order so later collision-suffixed names unwind before earlier ones.
        for (var i = log.Operations.Count - 1; i >= 0; i--)
        {
            var op = log.Operations[i];
            try
            {
                if (op.Action == FileAction.CopyToOutput)
                {
                    // A copy is undone by removing the copy we created.
                    if (File.Exists(op.To))
                    {
                        File.Delete(op.To);
                        undone++;
                    }
                    else
                    {
                        skipped++; // already gone
                    }
                }
                else
                {
                    // Rename/Move is undone by moving the file back to where it was.
                    if (!File.Exists(op.To))
                    {
                        skipped++; // the moved/renamed file is no longer there
                        continue;
                    }

                    // Refuse to clobber a *different* file that now sits at the origin.
                    // (A case-only difference is the same file, so that's allowed.)
                    if (File.Exists(op.From) &&
                        !string.Equals(Path.GetFullPath(op.From), Path.GetFullPath(op.To),
                            StringComparison.OrdinalIgnoreCase))
                    {
                        skipped++;
                        continue;
                    }

                    var dir = Path.GetDirectoryName(op.From);
                    if (!string.IsNullOrEmpty(dir))
                        System.IO.Directory.CreateDirectory(dir);

                    FileOps.Move(op.To, op.From);
                    undone++;
                }
            }
            catch
            {
                failed++;
            }
        }

        return new UndoResult(undone, skipped, failed);
    }
}
