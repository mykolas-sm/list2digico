# List2DiGiCo

Turns a band's input / output list (PDF, Excel, CSV) into a DiGiCo Quantum3 showfile (`.ses`): channel names, mic gain and 48V, HPF, EQ, monitor mixes, groups, matrix, stagebox patch.

## Download

The download page is published with GitHub Pages from `site/`. It offers the Windows installer (`List2DiGiCo-<version>-Setup.exe`, per user, no admin rights), the portable zip (unzip anywhere and run `List2DiGiCo.exe`) and a macOS preview build.

## Folders

| Folder | Contents |
|---|---|
| `List2DiGiCo.App/` | The desktop app (Avalonia, .NET 8, Windows and macOS). Build notes: `List2DiGiCo.App/BUILD.md`. |
| `List2DiGiCo/` | The core: showfile reader / writer, list parser, rules (`config/`), template showfile, CLI (`List2DiGiCo.Cli.exe`) and test tools, format notes (`docs/`). |
| `installer/` | Windows setup source and `build-release.ps1` (writes `dist/`). |
| `site/` | The download page (GitHub Pages). |
| `assets/icons/` | App icon sources. |
| `samples/` | Example input / output lists and a showfile for testing. |
| `.github/workflows/` | `release.yml` (tag `v*`: builds and publishes a release), `pages.yml` (download page), `macos.yml` (manual macOS build). |

## Build a release

```
powershell -File installer\build-release.ps1
```

Needs the .NET 8 SDK. The version comes from `<Version>` in `List2DiGiCo.App/List2DiGiCo.App.csproj`.

To publish: write `.github/release-notes/v<version>.md`, then push a tag `v<version>`. The Release workflow builds Windows and macOS and creates the GitHub Release; the Download page workflow then copies the files onto the site.
One-time setup for the page: repository Settings > Pages > Source: **GitHub Actions**.
