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

## Release

`..\installer\build-release.ps1` builds `dist\List2DiGiCo-<version>-Setup.exe` (per-user installer: Start menu, optional desktop shortcut, .l2dg association, uninstaller in Apps & features; `/S` silent, `/D=<folder>`) and `dist\List2DiGiCo-<version>-win-x64-portable.zip`. Updates keep rule files the user edited (the new file goes next to it as `.new`).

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

## macOS

`macos/bundle.sh [osx-arm64|osx-x64|universal]` (run from this folder) publishes the app and wraps it as `bin/app/<rid>/List2DiGiCo.app`:
- `macos/Info.plist`: bundle id `app.list2digico`, version from the csproj, opens `.l2dg` (owner), `.ses`, `.pdf`, `.xlsx`, `.csv`, `.tsv`.
- `macos/List2DiGiCo.icns`: built from `assets/icons/icon-large-transparent.png` (PNG payloads, 32 to 1024 px).
- `macos/entitlements.plist`: the hardened-runtime exceptions .NET needs (JIT, unsigned executable memory, library validation).
- On a Mac it ad-hoc signs and zips the app; elsewhere it stops after the publish.

`.github/workflows/macos.yml` runs the universal bundle on a GitHub-hosted Mac (Actions tab > macOS build > Run workflow, or push a `v*` tag) and attaches the zip to the run.

What the code does differently on macOS:
- Shortcuts use Cmd (menus show ⌘, tooltips and Help say ⌘); Ctrl still works. The delete key (Backspace) deletes selected rows.
- Finder double-click / drop on the Dock icon opens the file (`App.HookFileOpen`).
- The top bar leaves room for the traffic lights; logs go to `~/Library/Logs/List2DiGiCo/logs`.
- Rule files live in `~/Library/Application Support/Rider2Q3/config`. A file the user never edited follows app updates (the last shipped copy is kept in `config/.shipped`); an edited one is left alone.
- Rail and grid icons are Segoe Fluent glyphs on Windows and short text on macOS.

Still to check on a real Mac: the first launch (Gatekeeper: right-click > Open for an ad-hoc build), the top bar under the traffic lights in full screen, file dialogs, drag and drop from Finder, the PDF importer, and the look of the text fallbacks for icons. For other people's Macs the app needs a Developer ID signature and notarization (commands in `bundle.sh`).

`../archive/Rider2Q3.Mac` is the earlier port and is no longer built.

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
