# List2DiGiCo.App: build

This is the List2DiGiCo desktop app (List2DiGiCo.exe) for Windows and macOS. It uses Avalonia 11.3 on .NET 8.

The core files are linked from `../List2DiGiCo/src` and never copied here:
- `Q3Session`
- `Q3Patch`
- `Q3Header`
- `Model`
- `Library`
- `ShowfileWriter`
- `PdfText`
- `Split`
- `EqState`

`config/*.txt` and `templates/default.ses` are copied from `../List2DiGiCo` when the app is built.

## Run

```
dotnet build
dotnet run -- "path\to\list.pdf"   # optional: import this list on start
```

## Regression check

```
dotnet run --project ..\tests\Regression             # compare with tests/golden; exit code 1 on any difference
dotnet run --project ..\tests\Regression -- --update # accept the new output after reading the diff
dotnet run --project ..\tests\Regression -- --culture=tr-TR   # the same check as on a Turkish system (dotless i)
```

Each file in `tests/fixtures` goes through import, the PDF column picker and the showfile writer (regular and Pulse). The output is compared with `tests/golden/<file>.txt`. Fixtures are synthetic lists only: never add a band's real list. The release workflow runs the check before building.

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

`macos/bundle.sh [osx-arm64|osx-x64|both]` (run from this folder) publishes the app and wraps it as `bin/app/<rid>/List2DiGiCo.app`, zipped as `List2DiGiCo-<version>-mac-apple-silicon.zip` / `-mac-intel.zip`. There is no universal build: .NET's framework files (System.Private.CoreLib and others) are compiled for one CPU, so one app for both would not start on the other:
- `macos/Info.plist`: bundle id `app.list2digico`, version from the csproj, opens `.l2dg` (owner), `.ses`, `.pdf`, `.xlsx`, `.csv`, `.tsv`.
- `macos/List2DiGiCo.icns`: built from `assets/icons/icon-large-transparent.png` (PNG payloads, 32 to 1024 px).
- `macos/entitlements.plist`: the hardened-runtime exceptions .NET needs (JIT, unsigned executable memory, library validation).
- On a Mac it ad-hoc signs and zips the app; elsewhere it stops after the publish.

`.github/workflows/macos.yml` builds both apps on a GitHub-hosted Mac (Actions tab > macOS build > Run workflow, or push a `mac-test/...` branch), smoke-tests each with `macos/smoke.sh <rid>` (the Intel one under Rosetta) (starts bare and with a list, fails on an early quit or a crash report) and attaches the zips to the run. Releases run the same smoke test before publishing.

What the code does differently on macOS:
- Shortcuts use Cmd (menus show ⌘, tooltips and Help say ⌘); Ctrl still works. The delete key (Backspace) deletes selected rows.
- Finder double-click / drop on the Dock icon opens the file (`App.HookFileOpen`).
- The top bar leaves room for the traffic lights; logs go to `~/Library/Logs/List2DiGiCo/logs`.
- Rule files live in `~/Library/Application Support/List2DiGiCo/config` (Windows: `%APPDATA%\List2DiGiCo\config`; on first start it takes over the program folder's files, edits included). A file the user never edited follows app updates (the last shipped copy is kept in `config/.shipped`); an edited one is left alone.
- Rail and grid icons are line drawings (LineIcons.cs), the same on Windows and macOS; no icon font is needed.
- File / Edit / View / Tools / Help sit in the system menu bar (`MacMenu.cs`, mirrored from the window's menu, which is hidden). Quit comes from the app menu. Redo is ⌘⇧Z.

### Build and test on a Mac

1. Install the .NET 8 SDK (https://dotnet.microsoft.com/download/dotnet/8.0, the macOS Arm64 installer on Apple Silicon) and check it: `dotnet --version`.
2. Get the code: `git clone` the repo, or `git pull` in an existing checkout.
3. Run it straight from source while working: `cd List2DiGiCo.App && dotnet run`.
4. Build the app bundle: `sh macos/bundle.sh osx-arm64` (Intel Mac: `osx-x64`, both: `both`). The result is `bin/app/<rid>/List2DiGiCo.app` plus a zip, ad-hoc signed.
5. Open it: `open bin/app/osx-arm64/List2DiGiCo.app`. A downloaded zip is quarantined: unzip it with Finder (other tools drop the signature), open the app once, then System Settings > Privacy & Security > Open Anyway (macOS 14 and earlier: right-click > Open). Or run `xattr -dr com.apple.quarantine List2DiGiCo.app`.

Test checklist:
- Start: boot screen, then the start screen; the traffic lights sit clear of the logo, also in full screen.
- Menu bar: File / Edit / View / Tools / Help work, and each shortcut (⌘O, ⌘S, ⌘⇧S, ⌘Z, ⌘⇧Z, ⌘T, ⌘1…⌘7) runs once, not twice.
- Import an input / output list (PDF, Excel or CSV) by File > Import and by dropping it from Finder; all pages fill.
- Save a project (.l2dg) and a showfile (.ses) through the save dialogs; double-click the .l2dg in Finder to reopen it.
- Delete key (⌫) removes the selected channels; text fields still edit with ⌘C / ⌘V / ⌘A.
- Tools > Open rules folder and Open log folder open Finder at `~/Library/Application Support/List2DiGiCo/config` and `~/Library/Logs/List2DiGiCo/logs`.
- Session structure dialog, stagebox builder and mic database open and close.
- Unsaved changes: edit something, then open a project from Finder, drop one on the window, use File > Open, or press Home > New project; each asks first (Cancel keeps the work).
- Open a file from Finder while the import window is open: the status bar says to close it first; the menu bar does nothing while a dialog is open.
- Save a showfile for a project named `a: b?`; the suggested name is `a_ b_.ses`. Type a name without `.ses`: the file still gets `.ses`.
- Unzip the release zip with Finder; the app opens after Privacy & Security > Open Anyway, and `~/Library/Application Support/List2DiGiCo/config` holds no `._` files.

For other people's Macs the app needs a Developer ID signature and notarization (commands in `bundle.sh`).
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

The WinForms exe (`../List2DiGiCo`, built with `build.ps1`) is kept for the CLI and research switches (`--write`, `--objs`, `--title`, ...).
