# AgentHarness Studio

Windows x64 chat application with WinUI 3. [Setup and controls](docs/desktop.md).


## Build and release

Use the .NET SDK in global.json and a full checkout. Open a pull request against main.
The required verify job builds and tests the solution. Nerdbank.GitVersioning
calculates the release version from version.json and Git history on main.

Configure [GitHub Packages](https://docs.github.com/packages/working-with-a-github-packages-registry/working-with-the-nuget-registry)
for the github source in NuGet.Config. Use a classic token with read:packages in your user credential store.
Run dotnet restore and dotnet test -c Release --no-restore.

Run ./scripts/publish-desktop.ps1 to build the portable ZIP. Use scripts/verify-desktop-package.ps1 -Archive PATH to check the ZIP and its SHA-256 sidecar.
