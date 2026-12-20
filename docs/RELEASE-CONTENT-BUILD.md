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
git clone --branch release-content https://github.com/idefant/Prowlarr.git
cd Prowlarr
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

## Isolated restart acceptance

A standalone Linux daemon also needs the platform assembly `Prowlarr.Mono.dll`;
the container base normally supplies it. Restore and build
`src/NzbDrone.Mono/Prowlarr.Mono.csproj` with the same SDK, `SolutionDir`,
`RuntimeIdentifiers=linux-x64`, assembly version and output directory as the
console project. Keep the native dependencies copied by the build in that output.

Run the synthetic harness against that complete output:

```sh
python3 scripts/verify-content-restart.py \
  --dotnet /path/to/dotnet --app /path/to/build/Prowlarr.dll
```

The harness creates and deletes its own temporary application data, uses only
synthetic credentials and two local tracker profiles, and directs non-loopback
HTTP traffic to a closed local proxy. It never opens an existing configuration.
Three distinct daemon processes reuse the temporary database while saved detail
URLs remain in a separate fixture. Both post-restart processes fetch Rutor and
RuTracker descriptions without search, reject unauthenticated/opt-in/mixed/unknown
references, reject foreign origins/paths before tracker transport, and reject
redirects without visiting their target. Exact synthetic description boundaries
exclude neighboring labels, related releases and replies. The tracker request
counter must contain only the explicitly expected detail/redirect requests.
This tests actual process-local cache loss and API authentication, not live
tracker compatibility or authenticated login refresh/FlareSolverr.
