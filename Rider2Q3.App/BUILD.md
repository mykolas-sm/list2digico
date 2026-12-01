# Rider2Q3.App: build

This is the Rider2Q3 desktop app for Windows and macOS. It uses Avalonia 11.3 on .NET 8 and replaces both the WinForms UI and the earlier `Rider2Q3.Mac` port.

The core files are linked from `../Rider2Q3/src` and never copied here:
- `Q3Session`
- `Q3Patch`
- `Q3Header`
- `Model`
- `Library`
- `ShowfileWriter`
- `PdfText`
- `Split`
- `EqState`

`config/*.txt` and `templates/default.ses` are copied from `../Rider2Q3` when the app is built.

## Run

```
dotnet build
dotnet run -- "path\to\list.pdf"   # optional: import this list on start
```

## Publish

```
dotnet publish -c Release -r win-x64        # one self-contained exe, ~23 MB, plus config\ and templates\
dotnet publish -c Release -r osx-arm64
dotnet publish -c Release -r osx-x64
```

Publishing for a runtime is set up in the csproj: self-contained, trimmed (`TrimMode=partial`, so only framework assemblies are trimmed, and the app's own types stay whole for reflection bindings and project JSON), and on Windows a compressed single file. `dotnet build` output (`bin/`) still holds every platform's native libraries (over 100 MB); ship only the publish folder.

Size choices:
- Bundled fonts are Inter 18pt (Regular, Medium, MediumItalic, SemiBold, Bold) and Inter Tight (Medium, SemiBold, Bold, ExtraBold).
- The `Avalonia.Fonts.Inter` package is not used.
- The write log uses the system monospace font (Cascadia Mono / Consolas / Menlo).

## Logs

`AppLog.cs` writes one log per day, keeping 14 days:
- Windows: `%LOCALAPPDATA%\List2DiGiCo\logs`
- macOS: `~/Library/Logs/List2DiGiCo/logs`

The log records the start line (version, OS, .NET), every status-bar message, the showfile write log, handled errors and Avalonia errors. An unhandled exception writes `crash-<time>.txt` and `crash-<time>.l2dg` (a copy of the open project). On the UI thread the app shows a message and keeps running. Inputs → More → Open log folder opens the folder.

`../Rider2Q3.Mac/macos/bundle.sh` builds the `.app` bundle. Point it at this project before using it.

On macOS, the rule files are copied once to `~/Library/Application Support/Rider2Q3/config`.

## Files

| File | Contents |
|---|---|
| `App.axaml` | Palette and styles taken from the Quantum3 master screen: console black, lavender menu keys with navy text, cyan info values, red 48V, green confirm. |
| `MainWindow.cs` | Shell: title bar with page keys, console-style info strip, status line. Pages: Inputs, Outputs, Monitor mixes, Patch, Build. Also import, save, drag-and-drop and shortcuts (Ctrl/Cmd+O, S, T, Shift+V, 1..5). |
| `StripView.cs` | Channel strip. |
| `Controls.cs` | `Knob`, `EqView` (graphical EQ) and `MiniEq` (grid cell). |
| `Dialogs.cs` | Import split preview, reorder dialog, Session structure dialog, alert. |
| `AppLog.cs` | File log, crash handlers and crash reports. |
| `Rows.cs` | Grid view models that wrap the core `InputRow` and `OutputRow`. |

The WinForms exe (`../Rider2Q3`, built with `build.ps1`) is kept for the CLI and research switches (`--write`, `--objs`, `--title`, ...).
