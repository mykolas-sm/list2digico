# List2DiGiCo

Turns a band's input / output list (PDF, Excel, CSV) into a DiGiCo Quantum3 showfile (`.ses`): channel names, mic gain and 48V, HPF, EQ, monitor mixes, groups, matrix, stagebox patch.

## Download

Windows: `List2DiGiCo-<version>-Setup.exe` (installs per user, no admin rights) or the portable zip (unzip anywhere and run `Rider2Q3.exe`).
macOS: built by the **macOS build** workflow in GitHub Actions (see `Rider2Q3.App/BUILD.md`).

## Folders

| Folder | Contents |
|---|---|
| `Rider2Q3.App/` | The desktop app (Avalonia, .NET 8, Windows and macOS). Build notes: `Rider2Q3.App/BUILD.md`. |
| `Rider2Q3/` | The core: showfile reader / writer, list parser, rules (`config/`), template showfile, CLI and test tools, format notes (`docs/`). |
| `installer/` | Windows setup source and `build-release.ps1` (writes `dist/`). |
| `assets/icons/` | App icon sources. |
| `samples/` | Example input / output lists and a showfile for testing. |
| `archive/` | The earlier macOS port, kept for reference. |
| `.github/workflows/` | macOS build. |

## Build a release

```
powershell -File installer\build-release.ps1
```

Needs the .NET 8 SDK. The version comes from `<Version>` in `Rider2Q3.App/Rider2Q3.App.csproj`.
