# Rider2Q3.Mac — build

Avalonia 11.3 on .NET 8. The core (`Q3Session.cs`, `Model.cs`, `Library.cs`, `ShowfileWriter.cs`) is **linked** from `../Rider2Q3/src`, and `config/*.txt` + `templates/default.ses` are copied from `../Rider2Q3` at build time. Never copy them here.

Needs the .NET 8 SDK. On this PC it is a user-local install: set `DOTNET_ROOT=%LOCALAPPDATA%\Microsoft\dotnet-sdk` and call `%DOTNET_ROOT%\dotnet.exe`.

## Build / run (any OS)
```
dotnet build Rider2Q3.Mac.csproj
dotnet run --project Rider2Q3.Mac.csproj
```

## Headless write (same arguments as the Windows `--write`)
```
Rider2Q3 --write template.ses out.ses inputs.tsv outputs.tsv [IN MONO STEREO]
```

## macOS app bundle
Run from `Rider2Q3.Mac/`. It works on Windows too (Git Bash), but signing only happens on a Mac:
```
sh macos/bundle.sh osx-arm64     # Apple Silicon
sh macos/bundle.sh osx-x64       # Intel
```
The output is `bin/app/<rid>/Rider2Q3.app` (self-contained, about 100 MB). If you built it on Windows, run this on the Mac first:
```
codesign --force --deep --sign - Rider2Q3.app
xattr -dr com.apple.quarantine Rider2Q3.app
```
On macOS the rule files are copied once to `~/Library/Application Support/Rider2Q3/config`, which is the folder "Open config folder" opens. On Windows and Linux the app uses the bundled `config/`.

## Check (headless UI + byte compare)
```
dotnet build check/Rider2Q3.Mac.Check.csproj
check/bin/Debug/net8.0/Rider2Q3.Mac.Check <Rider2Q3 dir> <out dir> [reference.ses]
```
It loads `samples/inputs.tsv` and `samples/outputs.tsv` into the real MainWindow, saves through the Save-button code path (`WriteShowfile`), compares the result with the reference file, and writes PNGs of every tab and of the Session Structure dialog.
