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

NuGet publishing uses a [Trusted Publishing policy](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing) for `dusrdev/Seek`, `publish-release.yml`, and the `production` environment. Allow publishing new versions of `Seek` and its `Seek.*` runtime packages. Set the `NUGET_USER` repository secret to the NuGet.org username authorized by the policy.

Run **Publish Release** from `main`. To recover from a partial release, dispatch the same workflow again with the same version and package source. It reuses an existing GitHub release and uploads only missing assets. If all NuGet packages for the version are already published, it skips NuGet packing. WinGet uses the published GitHub installers and skips versions that are already in WinGet or have an open update pull request.

### Homebrew tap

The Homebrew job uses the four macOS and Linux ZIPs from the published stable GitHub release. It opens or reuses a PR in `dusrdev/homebrew-tap` when the formula needs a version bump. Merge the PR once the tap’s install checks pass. Homebrew users can then get the new formula with `brew update`.

Install a GitHub App on `dusrdev/homebrew-tap` with repository **Contents** and **Pull requests** set to **Read and write**. In the Seek repository’s Actions settings, save the App’s Client ID as `HOMEBREW_APP_CLIENT_ID` and its PEM private key as `HOMEBREW_APP_PRIVATE_KEY`. Save both as repository secrets. The job requests a token for the tap only when it has a formula change to submit. [GitHub App setup](https://docs.github.com/en/apps/creating-github-apps/authenticating-with-a-github-app/making-authenticated-api-requests-with-a-github-app-in-a-github-actions-workflow)

If the Homebrew job fails, check its log and rerun **Publish Release** from `main` with the same version after fixing the cause. The job reuses the existing release assets, skips a formula that already matches, and reuses a pending update PR. If the job reports a checksum mismatch for the same version, compare the published ZIP digests with `Formula/seek.rb` before retrying.

To check the existing formula without tap write credentials, run the updater against a disposable copy. Run these commands from the Seek repository and substitute the path to your local tap checkout as needed.

```sh
check_dir=$(mktemp -d)
cp ../homebrew-tap/Formula/seek.rb "$check_dir/seek.rb"
gh api repos/dusrdev/Seek/releases/tags/2.0.0 > "$check_dir/release.json"
python3 .github/scripts/update-homebrew-formula.py 2.0.0 "$check_dir/release.json" "$check_dir/seek.rb"
ruby -c "$check_dir/seek.rb"
```
