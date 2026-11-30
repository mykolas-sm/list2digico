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
dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
dotnet publish -c Release -r osx-arm64 --self-contained
dotnet publish -c Release -r osx-x64 --self-contained
```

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
| `Rows.cs` | Grid view models that wrap the core `InputRow` and `OutputRow`. |

The WinForms exe (`../Rider2Q3`, built with `build.ps1`) is kept for the CLI and research switches (`--write`, `--objs`, `--title`, ...).
