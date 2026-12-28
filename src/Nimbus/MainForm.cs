using System.Collections.ObjectModel;
using Eto.Drawing;
using Eto.Forms;
using Nimbus.Core;

namespace Nimbus;

public sealed class MainForm : Form
{
    private readonly ObservableCollection<MediaItem> _items = new();

    private readonly TextBox _sourceBox = new() { PlaceholderText = "Folder containing your media files" };
    private readonly TextBox _outputBox = new() { PlaceholderText = "Destination folder", Enabled = false };
    private readonly TextBox _formatBox = new() { Text = "yyyy.MM.dd HH.mm.ss", Width = 200 };
    private readonly DropDown _actionDrop = new();
    private readonly Label _formatWarning = new()
    {
        Visible = false,
        TextColor = Color.FromArgb(0xC0, 0x52, 0x00),
        Wrap = WrapMode.Word,
    };
    private readonly CheckBox _recursive = new() { Text = "Include subfolders" };
    private readonly CheckBox _lowerExt = new() { Text = "Lowercase extension", Checked = true };
    private readonly CheckBox _requireCaptureDate = new()
    {
        Text = "Require capture date",
        ToolTip = "Skip files dated only from the file system.",
    };
    private readonly Button _outputBrowse = new() { Text = "Browse…", Enabled = false };
    private readonly Button _scanButton = new() { Text = "Scan" };
    private readonly Button _applyButton = new() { Text = "Apply", Enabled = false };
    private readonly Button _undoButton = new() { Text = "Undo last run", Enabled = false };
    private readonly GridView _grid = new() { ShowHeader = true, AllowMultipleSelection = true };
    private readonly ProgressBar _progress = new() { Visible = false };
    private readonly Label _summary = new() { VerticalAlignment = VerticalAlignment.Center };

    private bool _busy;
    private bool _canUndo;
    private CancellationTokenSource? _scanCts;
    private Rectangle _lastNormalBounds;

    public MainForm()
    {
        Title = "Nimbus — Media Renamer";
        Icon = Icon.FromResource("Nimbus.Resources.Nimbus.ico");
        MinimumSize = new Size(820, 520);
        ClientSize = new Size(1000, 640);

        _actionDrop.Items.Add("Rename in place");
        _actionDrop.Items.Add("Move to output folder");
        _actionDrop.Items.Add("Copy to output folder");
        _actionDrop.SelectedIndex = 0;

        BuildGrid();
        _grid.DataStore = _items;

        Content = BuildLayout();
        ApplySettings(AppSettings.Load());
        WireEvents();
        Closing += (_, _) => CaptureSettings().Save();
        ValidateFormat();
        UpdateSummary();
        UpdateScanEnabled();
        _canUndo = UndoLog.Exists();
        UpdateUndoEnabled();
    }

    /// <summary>Push persisted settings into the controls (before events are wired).</summary>
    private void ApplySettings(AppSettings s)
    {
        _sourceBox.Text = s.SourceFolder;
        _outputBox.Text = s.OutputFolder;
        _formatBox.Text = s.DateFormat;
        _actionDrop.SelectedIndex = Math.Clamp(s.Action, 0, _actionDrop.Items.Count - 1);
        _recursive.Checked = s.Recursive;
        _lowerExt.Checked = s.LowercaseExtension;
        _requireCaptureDate.Checked = s.RequireCaptureDate;

        // Events aren't wired yet, so set the output controls' enabled state manually.
        var needsOutput = _actionDrop.SelectedIndex != 0;
        _outputBox.Enabled = needsOutput;
        _outputBrowse.Enabled = needsOutput;

        RestoreWindowBounds(s);
    }

    private void RestoreWindowBounds(AppSettings s)
    {
        if (s.WindowWidth <= 0 || s.WindowHeight <= 0)
            return; // nothing saved yet — keep the default ClientSize.

        var size = new Size(s.WindowWidth, s.WindowHeight);
        Size = size;

        if (s.WindowX != int.MinValue && s.WindowY != int.MinValue &&
            IsOnScreen(s.WindowX, s.WindowY, s.WindowWidth, s.WindowHeight))
        {
            Location = new Point(s.WindowX, s.WindowY);
            // Remember these as the normal bounds so a maximized restore still has
            // sensible dimensions to return to.
            _lastNormalBounds = new Rectangle(new Point(s.WindowX, s.WindowY), size);
        }

        if (s.Maximized)
            WindowState = WindowState.Maximized;
    }

    /// <summary>True if the saved rectangle overlaps a currently-connected screen.</summary>
    private static bool IsOnScreen(int x, int y, int w, int h)
    {
        foreach (var screen in Screen.Screens)
        {
            var b = screen.Bounds;
            var visW = Math.Min(x + w, b.Right) - Math.Max(x, b.X);
            var visH = Math.Min(y + h, b.Bottom) - Math.Max(y, b.Y);
            if (visW > 40 && visH > 40) // at least a grabbable sliver is visible
                return true;
        }
        return false;
    }

    /// <summary>Keep the latest un-maximized bounds so we can persist them on exit.</summary>
    private void TrackNormalBounds()
    {
        if (WindowState == WindowState.Normal)
            _lastNormalBounds = new Rectangle(Location, Size);
    }

    private AppSettings CaptureSettings()
    {
        var normal = WindowState == WindowState.Normal
            ? new Rectangle(Location, Size)
            : _lastNormalBounds;

        return new AppSettings
        {
            SourceFolder = _sourceBox.Text ?? string.Empty,
            OutputFolder = _outputBox.Text ?? string.Empty,
            DateFormat = _formatBox.Text ?? string.Empty,
            Action = _actionDrop.SelectedIndex,
            Recursive = _recursive.Checked ?? false,
            LowercaseExtension = _lowerExt.Checked ?? true,
            RequireCaptureDate = _requireCaptureDate.Checked ?? false,
            WindowX = normal.Width > 0 ? normal.X : int.MinValue,
            WindowY = normal.Height > 0 ? normal.Y : int.MinValue,
            WindowWidth = normal.Width,
            WindowHeight = normal.Height,
            Maximized = WindowState == WindowState.Maximized,
        };
    }

    /// <summary>
    /// Show a live warning when the format field can't produce a valid file name:
    /// either it isn't a valid .NET date/time format, or it contains characters
    /// that are illegal in file names (those get replaced with '-').
    /// </summary>
    private void ValidateFormat()
    {
        var format = _formatBox.Text ?? string.Empty;
        string message;

        if (string.IsNullOrWhiteSpace(format))
        {
            message = "⚠  Enter a date/time format (e.g. yyyy.MM.dd HH.mm.ss).";
        }
        else if (!TryFormatSample(format))
        {
            message = "⚠  Not a valid date/time format string.";
        }
        else
        {
            var invalid = format
                .Where(c => Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0 && !char.IsControl(c))
                .Distinct()
                .ToArray();
            message = invalid.Length > 0
                ? $"⚠  These characters aren't allowed in file names and will be replaced with '-':  {string.Join("  ", invalid)}"
                : string.Empty;
        }

        _formatWarning.Text = message;
        _formatWarning.Visible = message.Length > 0;
    }

    private static bool TryFormatSample(string format)
    {
        try
        {
            _ = new DateTime(2000, 1, 2, 3, 4, 5).ToString(format);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private Control BuildLayout()
    {
        var sourceBrowse = new Button { Text = "Browse…" };
        sourceBrowse.Click += (_, _) => PickFolder(_sourceBox);
        _outputBrowse.Click += (_, _) => PickFolder(_outputBox);
        _progress.Width = 200;

        var options = new DynamicLayout { Padding = new Padding(10), DefaultSpacing = new Size(6, 6) };

        options.BeginHorizontal();
        options.Add(Caption("Source folder"));
        options.Add(_sourceBox, xscale: true);
        options.Add(sourceBrowse);
        options.EndHorizontal();

        options.BeginHorizontal();
        options.Add(Caption("Action"));
        options.Add(_actionDrop);
        options.Add(Caption("Output"));
        options.Add(_outputBox, xscale: true);
        options.Add(_outputBrowse);
        options.EndHorizontal();

        options.BeginHorizontal();
        options.Add(Caption("Name format"));
        options.Add(_formatBox);
        options.Add(_lowerExt);
        options.Add(_recursive);
        options.Add(_requireCaptureDate);
        options.Add(null, xscale: true);
        options.Add(_scanButton);
        options.EndHorizontal();

        options.Add(_formatWarning);

        var aboutButton = new Button { Text = "About" };
        aboutButton.Click += (_, _) => new AboutDialog().ShowModal(this);

        var bottom = new DynamicLayout { Padding = new Padding(10, 6), DefaultSpacing = new Size(8, 6) };
        bottom.BeginHorizontal();
        bottom.Add(_progress);
        bottom.Add(_summary, xscale: true);
        bottom.Add(_undoButton);
        bottom.Add(_applyButton);
        bottom.Add(aboutButton);
        bottom.EndHorizontal();

        var layout = new DynamicLayout();
        layout.Add(options);
        layout.Add(_grid, yscale: true);
        layout.Add(bottom);
        return layout;
    }

    private static Label Caption(string text) =>
        new() { Text = text, VerticalAlignment = VerticalAlignment.Center };

    private void BuildGrid()
    {
        _grid.Columns.Add(new GridColumn
        {
            HeaderText = "✓",
            Editable = true,
            AutoSize = true,
            DataCell = new CheckBoxCell
            {
                Binding = Binding.Property((MediaItem m) => m.Include).Convert(v => (bool?)v, v => v ?? false),
            },
        });
        _grid.Columns.Add(TextCol("Original name", m => m.OriginalName, width: 240));
        _grid.Columns.Add(TextCol("Detected date", m => m.CapturedDateText, width: 150));
        _grid.Columns.Add(TextCol("Source", m => m.DateSourceText, width: 90));
        _grid.Columns.Add(TextCol("New name", m => m.ProposedName, width: 220));
        _grid.Columns.Add(TextCol("Status", m => m.Status, width: 140));
    }

    private static GridColumn TextCol(string header, Func<MediaItem, string?> getter, int width) => new()
    {
        HeaderText = header,
        Width = width,
        DataCell = new TextBoxCell { Binding = Binding.Delegate(getter) },
    };

    private void WireEvents()
    {
        _actionDrop.SelectedIndexChanged += (_, _) =>
        {
            var needsOutput = _actionDrop.SelectedIndex != 0;
            _outputBox.Enabled = needsOutput;
            _outputBrowse.Enabled = needsOutput;
            Replan();
        };
        _sourceBox.TextChanged += (_, _) => UpdateScanEnabled();
        _formatBox.TextChanged += (_, _) => { ValidateFormat(); Replan(); };
        _lowerExt.CheckedChanged += (_, _) => Replan();
        _requireCaptureDate.CheckedChanged += (_, _) => Replan();
        _grid.CellEdited += (_, _) => Replan();
        _scanButton.Click += async (_, _) => await ScanAsync();
        _applyButton.Click += async (_, _) => await ApplyAsync();
        _undoButton.Click += async (_, _) => await UndoAsync();
        SizeChanged += (_, _) => TrackNormalBounds();
        LocationChanged += (_, _) => TrackNormalBounds();
    }

    private RenameOptions CurrentOptions() => new()
    {
        DateFormat = _formatBox.Text,
        Action = (FileAction)_actionDrop.SelectedIndex,
        OutputFolder = string.IsNullOrWhiteSpace(_outputBox.Text) ? null : _outputBox.Text,
        SourceRoot = string.IsNullOrWhiteSpace(_sourceBox.Text) ? null : _sourceBox.Text.Trim(),
        Recursive = _recursive.Checked ?? false,
        LowercaseExtension = _lowerExt.Checked ?? true,
        RequireCaptureDate = _requireCaptureDate.Checked ?? false,
    };

    private void PickFolder(TextBox target)
    {
        using var dlg = new SelectFolderDialog();
        if (!string.IsNullOrWhiteSpace(target.Text) && Directory.Exists(target.Text))
            dlg.Directory = target.Text;
        if (dlg.ShowDialog(this) == DialogResult.Ok)
            target.Text = dlg.Directory;
    }

    private async Task ScanAsync()
    {
        // While a scan is running, the Scan button acts as Cancel.
        if (_busy)
        {
            _scanCts?.Cancel();
            return;
        }

        var folder = _sourceBox.Text?.Trim();
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            MessageBox.Show(this, "Please choose an existing source folder.", "Nimbus", MessageBoxType.Warning);
            return;
        }

        var options = CurrentOptions();
        _scanCts = new CancellationTokenSource();
        var token = _scanCts.Token;

        SetBusy(true);
        _scanButton.Text = "Cancel";
        _scanButton.Enabled = true;
        _progress.Visible = true;
        _progress.Indeterminate = true;
        _summary.Text = "Scanning…";

        var cancelled = false;
        try
        {
            var progress = new Progress<int>(n => _summary.Text = $"Scanning… {n} file(s) found");
            var results = await Task.Run(() => ScanFolder(folder, options, token, progress), token);

            _items.Clear();
            foreach (var item in results)
                _items.Add(item);

            RenamePlanner.Plan(_items, options);
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
            _items.Clear();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Scan failed", MessageBoxType.Error);
        }
        finally
        {
            _progress.Indeterminate = false;
            _progress.Visible = false;
            _scanButton.Text = "Scan";
            _scanCts.Dispose();
            _scanCts = null;
            SetBusy(false);
            if (cancelled)
                _summary.Text = "Scan cancelled.";
            else
                UpdateSummary();
        }
    }

    /// <summary>
    /// Enumerate media files (skipping unreadable folders), read each capture date, and
    /// attach non-media sidecars to the media file they share a base name with.
    /// </summary>
    private static List<MediaItem> ScanFolder(
        string folder, RenameOptions options, CancellationToken token, IProgress<int> progress)
    {
        var enumOptions = new EnumerationOptions
        {
            RecurseSubdirectories = options.Recursive,
            IgnoreInaccessible = true,
            AttributesToSkip = 0,
        };

        var media = new List<MediaItem>();
        // Sidecars keyed by (folder, base name) so we can pair them to media afterward.
        var sidecars = new Dictionary<(string Dir, string Base), List<string>>(new DirBaseKeyComparer());
        var mediaByKey = new Dictionary<(string Dir, string Base), List<MediaItem>>(new DirBaseKeyComparer());

        var count = 0;
        foreach (var path in Directory.EnumerateFiles(folder, "*", enumOptions))
        {
            token.ThrowIfCancellationRequested();

            var key = (Path.GetDirectoryName(path) ?? string.Empty, Path.GetFileNameWithoutExtension(path));

            if (DateExtractor.IsSupported(path))
            {
                var (date, source) = DateExtractor.GetCaptureDate(path);
                var item = new MediaItem(path) { CapturedDate = date, DateSource = source };
                media.Add(item);
                if (!mediaByKey.TryGetValue(key, out var list)) mediaByKey[key] = list = new List<MediaItem>();
                list.Add(item);
                if (++count % 25 == 0) progress.Report(count);
            }
            else if (DateExtractor.IsSidecar(path))
            {
                if (!sidecars.TryGetValue(key, out var list)) sidecars[key] = list = new List<string>();
                list.Add(path);
            }
        }
        progress.Report(count);

        // Attach each sidecar group to one representative media file in its group; they
        // all end up with the same base name anyway, so one is enough.
        foreach (var (key, files) in sidecars)
        {
            if (mediaByKey.TryGetValue(key, out var group))
                group.OrderBy(m => m.OriginalName, StringComparer.OrdinalIgnoreCase).First().Companions.AddRange(files);
        }

        // Deterministic order: by date, then path (keeps companions adjacent in the grid).
        media.Sort((a, b) =>
        {
            var byDate = Nullable.Compare(a.CapturedDate, b.CapturedDate);
            return byDate != 0 ? byDate : string.Compare(a.SourcePath, b.SourcePath, StringComparison.OrdinalIgnoreCase);
        });
        return media;
    }

    private sealed class DirBaseKeyComparer : IEqualityComparer<(string Dir, string Base)>
    {
        public bool Equals((string Dir, string Base) a, (string Dir, string Base) b) =>
            string.Equals(a.Dir, b.Dir, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(a.Base, b.Base, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Dir, string Base) k) =>
            HashCode.Combine(k.Dir.ToLowerInvariant(), k.Base.ToLowerInvariant());
    }

    private void Replan()
    {
        if (_busy || _items.Count == 0) return;
        RenamePlanner.Plan(_items, CurrentOptions());
        UpdateSummary();
    }

    private async Task ApplyAsync()
    {
        if (_busy || _items.Count == 0) return;

        var options = CurrentOptions();
        if (options.Action != FileAction.RenameInPlace &&
            string.IsNullOrWhiteSpace(options.OutputFolder))
        {
            MessageBox.Show(this, "Please choose an output folder for this action.", "Nimbus", MessageBoxType.Warning);
            return;
        }

        RenamePlanner.Plan(_items, options);
        var actionable = _items.Count(i => i.Include && !string.IsNullOrEmpty(i.ProposedName) && i.Status == "Ready");
        if (actionable == 0)
        {
            MessageBox.Show(this, "Nothing to do — no files are ready to rename.", "Nimbus", MessageBoxType.Information);
            return;
        }

        var verb = options.Action switch
        {
            FileAction.CopyToOutput => "copy",
            FileAction.MoveToOutput => "move",
            _ => "rename",
        };
        var confirm = MessageBox.Show(this,
            $"About to {verb} {actionable} file(s). Continue?",
            "Confirm", MessageBoxButtons.YesNo, MessageBoxType.Question);
        if (confirm != DialogResult.Yes)
            return;

        SetBusy(true);
        _progress.Visible = true;
        _progress.MinValue = 0;
        _progress.MaxValue = _items.Count;
        _progress.Value = 0;

        try
        {
            var snapshot = _items.ToList();
            var progress = new Progress<MediaItem>(_ => _progress.Value = Math.Min(_progress.Value + 1, _progress.MaxValue));
            var result = await Task.Run(() => RenameExecutor.Apply(snapshot, options, progress));

            // Record this run so it can be undone (only if something actually changed).
            if (result.Operations.Count > 0)
            {
                new UndoLog { Operations = result.Operations.ToList() }.Save();
                _canUndo = true;
            }

            _summary.Text =
                $"Done: {result.Succeeded} succeeded, {result.Skipped} skipped, {result.Failed} failed.";
            if (result.Failed > 0)
                MessageBox.Show(this, $"{result.Failed} file(s) failed. See the Status column.",
                    "Completed with errors", MessageBoxType.Warning);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Apply failed", MessageBoxType.Error);
        }
        finally
        {
            _progress.Visible = false;
            SetBusy(false);
        }
    }

    private async Task UndoAsync()
    {
        if (_busy) return;

        var log = UndoLog.Load();
        if (log is null)
        {
            _canUndo = false;
            UpdateUndoEnabled();
            MessageBox.Show(this, "There is no previous run to undo.", "Undo", MessageBoxType.Information);
            return;
        }

        var count = log.Operations.Count;
        var wasCopy = log.Operations[0].Action == FileAction.CopyToOutput;
        var prompt = wasCopy
            ? $"Undo the last run? This deletes {count} copied file(s) from the output folder."
            : $"Undo the last run? This moves {count} file(s) back to their original names/locations.";
        if (MessageBox.Show(this, prompt, "Undo", MessageBoxButtons.YesNo, MessageBoxType.Question) != DialogResult.Yes)
            return;

        SetBusy(true);
        try
        {
            var result = await Task.Run(() => UndoService.Undo(log));
            UndoLog.Delete();
            _canUndo = false;
            _summary.Text = $"Undo: {result.Undone} reversed, {result.Skipped} skipped, {result.Failed} failed.";
            if (result.Skipped > 0 || result.Failed > 0)
                MessageBox.Show(this,
                    $"Undo finished.\n\nReversed: {result.Undone}\nSkipped (missing or blocked): {result.Skipped}\nFailed: {result.Failed}",
                    "Undo", MessageBoxType.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Undo failed", MessageBoxType.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        _applyButton.Enabled = !busy && _items.Count > 0;
        _actionDrop.Enabled = !busy;
        UpdateScanEnabled();
        UpdateUndoEnabled();
    }

    private void UpdateUndoEnabled() => _undoButton.Enabled = !_busy && _canUndo;

    /// <summary>Scan is only available when the source box names an existing folder.</summary>
    private void UpdateScanEnabled()
    {
        var folder = _sourceBox.Text?.Trim();
        _scanButton.Enabled = !_busy && !string.IsNullOrEmpty(folder) && Directory.Exists(folder);
    }

    private void UpdateSummary()
    {
        if (_busy) return;
        var ready = _items.Count(i => i.Include && i.Status == "Ready");
        var noDate = _items.Count(i => i.Status == "No date available");
        var noCapture = _items.Count(i => i.Status == "Skipped (no capture date)");
        _applyButton.Enabled = _items.Count > 0;

        if (_items.Count == 0)
        {
            _summary.Text = "No files scanned yet.";
            return;
        }

        var extra = "";
        if (noCapture > 0) extra += $", {noCapture} without a capture date";
        if (noDate > 0) extra += $", {noDate} without a date";
        _summary.Text = $"{_items.Count} file(s): {ready} to rename{(extra.Length == 0 ? "." : extra)}";
    }
}
