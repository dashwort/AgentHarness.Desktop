# AgentHarness Studio

AgentHarness Studio is a Windows x64 chat application built with WinUI 3. See [setup and controls](docs/desktop.md) for usage and configuration.

## Build and test

Use the .NET SDK specified in `global.json`. Configure the GitHub Packages source in `NuGet.Config` with access to the package feed, then run:

```powershell
dotnet restore
dotnet test -c Release --no-restore
```

## Package

Run `./scripts/publish-desktop.ps1` to build the portable ZIP. Verify the archive and its SHA-256 sidecar with `./scripts/verify-desktop-package.ps1 -Archive <path-to-zip>`.
