# Nimbus

A small cross-platform desktop app (built with [Eto.Forms](https://github.com/picoe/Eto)) that
renames media files based on the date & time they were captured, reading the date from image/video
metadata where available.

## What it does

1. Point it at a **source folder** of media (`.jpg`, `.png`, `.heic`, `.mov`, `.mp4`, `.mpg`, and more).
2. It reads each file's capture date:
   - **Photos** → EXIF `DateTimeOriginal` (falls back to `DateTimeDigitized` / IFD0 `DateTime`).
   - **Video** → QuickTime/MP4 movie-header creation time.
   - **No metadata** → the earlier of the file-system created / modified timestamps.
3. It proposes a new name from that date using a configurable format (default
   `yyyy.MM.dd HH.mm.ss`, e.g. `2026.07.16 08.30.00.jpg`).
4. You review the plan in a grid, then **Apply** to:
   - **Rename in place**, or
   - **Move** to an output folder, or
   - **Copy** to an output folder (originals untouched).

Name collisions are resolved automatically with a `_1`, `_2`, … suffix. Files whose name already
matches are left untouched.

> **Note on the date format:** colons (`:`) are illegal in Windows filenames, so the default uses
> dashes for the time portion. Any invalid filename characters in a custom format are replaced with
> `-`.

## Tech

- **Eto.Forms 2.11** (WPF backend on Windows — swap in `Eto.Platform.Gtk` / `Eto.Platform.Mac` for
  Linux/macOS).
- **MetadataExtractor 2.9** for reading EXIF / QuickTime metadata.
- **.NET 10** (`net10.0-windows`).

## Build & run

```sh
dotnet run --project src/Nimbus/Nimbus.csproj
```

## Project layout

```
src/Nimbus/
  Program.cs            Entry point (starts the WPF-backed Eto app).
  MainForm.cs           The UI: folder pickers, options, preview grid, Apply.
  Core/
    MediaItem.cs        Row model (INotifyPropertyChanged) for the grid.
    DateExtractor.cs    Reads capture date from metadata, with file-time fallback.
    RenameOptions.cs    User settings (format, action, output folder, flags).
    RenamePlanner.cs    Computes collision-free proposed names.
    RenameExecutor.cs   Applies the rename/move/copy to disk.
```
