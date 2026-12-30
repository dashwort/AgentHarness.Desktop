# AgentHarness Studio

AgentHarness Studio is a Windows x64 chat application built with WinUI 3. See [setup and controls](docs/desktop.md) for usage and configuration.

Start a message with `/check dotnet test` on its own line to require the check. If the latest reply has a missing or failed check, review it and select **Resume** to continue that run. Project mode asks for a fresh decision for each command.

## Build and test

Use the .NET SDK specified in `global.json`. Configure the GitHub Packages source in `NuGet.Config` with access to the package feed, then run:

```powershell
dotnet restore
dotnet test -c Release --no-restore
```

## Install

Get **AgentHarness-Setup.exe** from [Releases](https://github.com/dashwort/AgentHarness.Desktop/releases). Open **Settings → Updates** to choose Stable or Dev. See [installation and updates](docs/desktop.md#installation-and-updates) for signing details and promotion.

## Package

Run `./scripts/publish-desktop.ps1` to build the portable ZIP. Verify the archive and its SHA-256 sidecar with `./scripts/verify-desktop-package.ps1 -Archive <path-to-zip>`.
