# Contributing

## Prerequisites

- .NET SDK `11.0.x`

## Build and test

```bash
dotnet build Seek.slnx
dotnet test --solution Seek.slnx
```

## Local CLI usage

```bash
dotnet run --project src/Seek.Cli -- --help
```

## Guidelines

- Keep `Seek.Core` storage/UI agnostic.
- Keep hot paths allocation-conscious.
- Preserve NativeAOT compatibility.
- Prefer deterministic behavior and clear errors in CLI commands.

## Before submitting

- Add/update tests for behavior changes.
- Update `README.md` and `CHANGELOG.md` for user-visible CLI or semantic changes.
- Keep docs in `docs/` aligned with implementation details.

## Publishing a release

NuGet publishing uses a [Trusted Publishing policy](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing) for `dusrdev/Seek` and `publish-release.yml`. Leave the policy’s environment blank and allow publishing new versions of `Seek` and its `Seek.*` runtime packages. Set the `NUGET_USER` repository secret to the NuGet.org username authorized by the policy.

Run **Publish Release** from `main`. To recover from a partial release, dispatch the same workflow again with the same version and package source. It reuses an existing GitHub release and uploads only missing assets. If all NuGet packages for the version are already published, it skips NuGet packing. WinGet uses the published GitHub installers and skips versions that are already in WinGet or have an open update pull request.
