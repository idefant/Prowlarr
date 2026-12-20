# Local patch build

Use the SDK pinned by global.json. Restore the Linux entry point
`src/NzbDrone.Console/Prowlarr.Console.csproj` and test projects. The Windows
`src/NzbDrone/Prowlarr.csproj` is not the container entry point.
Pass `-p:SolutionDir="$PWD/src/"` when building individual projects so upstream
StyleCop configuration is loaded. Keep analyzers enabled.

From a clean checkout, install .NET SDK10.0.404 as specified in global.json,
Docker, and network access to the configured NuGet sources. Select this fork's
release-content branch rather than an upstream branch:

```sh
git clone --branch release-content https://github.com/idefant/prowlarr-release-details.git
cd prowlarr-release-details
dotnet restore src/NzbDrone.Console/Prowlarr.Console.csproj -p:SolutionDir="$PWD/src/" -p:RuntimeIdentifiers=linux-x64
dotnet restore src/NzbDrone.Core.Test/Prowlarr.Core.Test.csproj -p:SolutionDir="$PWD/src/" -p:RuntimeIdentifiers=linux-x64
dotnet restore src/Prowlarr.Api.V1.Test/Prowlarr.Api.V1.Test.csproj -p:SolutionDir="$PWD/src/" -p:RuntimeIdentifiers=linux-x64
```

Build from the repository root after dependency restore:

```sh
dotnet build src/NzbDrone.Console/Prowlarr.Console.csproj --no-restore \
  -p:SolutionDir="$PWD/src/" -p:RuntimeIdentifiers=linux-x64 \
  -p:AssemblyVersion=3.1.0.5799 \
  -p:OutputPath=/tmp/prowlarr-content-build/ \
  -p:AppendTargetFrameworkToOutputPath=false
docker build -f Dockerfile.release-content -t prowlarr-release-content:local \
  /tmp/prowlarr-content-build/
```

The pinned base supplies the matching native runtime, web UI and container
initialization. Only managed DLLs from the matching source tag are overlaid.
Do not substitute a different upstream base without compatibility checks.
Keep application configuration out of the image build context.

Test first on an isolated consistent copy of the database/configuration. Check
both supported trackers, opt-in and cached-reference errors, exact content
boundaries, query accounting and authentication/proxy handling. No torrent or
media download is required. Back up persistent data before replacing an instance;
keep the previous image available until the new instance is accepted.

A parser change is accepted only after the actual source-element comparison and
negative controls in the [required parser completion gate](RELEASE-CONTENT.md#required-parser-completion-gate)
pass. HTTP, keyword and newline checks alone do not satisfy that gate.
