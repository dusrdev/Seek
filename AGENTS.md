# Agent Notes For `Seek`

## Non-negotiables

- Always read the latest version of every file you reference before changing it.
- Do not simplify production code just to make tests easier.
- Prefer runtime behavior and search performance over test convenience.
- Keep the project NativeAOT-friendly by default.
- Keep CLI UX based on `PrettyConsole` and argument handling based on `ConsoleAppFramework`.
- Treat `AGENTS.md` as architecture guidance, not as a substitute for reading the current source.

## Task behavior

- If a requested change needs unknown external source material, ask for it.
- If public command behavior, install flow, or package semantics change, ask whether to update `README.md`, `CHANGELOG.md`, and `.agents/skills/seek-file-search`.
- When discussing external dependencies, verify behavior against the exact version in use.
- When preparing a release or changing release-relevant behavior, keep `CHANGELOG.md`, `src/Seek.Cli/Seek.Cli.csproj` `<PackageReleaseNotes>`, and `.agents/skills/seek-file-search` in sync when the shipped skill documents affected behavior.
- Write `CHANGELOG.md` in a human-readable release format aimed at GitHub release readers, not as a raw internal change inventory.
- `CHANGELOG.md` should only include public-facing changes. Do not include internal repo, process, test, or maintenance-only changes unless they materially affect users.
- Keep `<PackageReleaseNotes>` simpler and shorter than `CHANGELOG.md`, focused on NuGet users and package-facing changes.
- If one of `CHANGELOG.md`, `<PackageReleaseNotes>`, or `.agents/skills/seek-file-search` changes for a release or CLI behavior update, review the others in the same pass so they do not drift.

## Current architecture

- `src/Seek.Cli`
  The executable entry point and command surface.
- `src/Seek.Core`
  The filesystem traversal engine, path matchers, and match-section model.
- `tests/Seek.Core.Tests`
  Integration-style search tests.
- `tests/Seek.Cli.Tests`
  CLI command-surface tests that call command handlers such as `Commands.SearchAsync` and `Commands.DeleteAsync` directly with redirected `PrettyConsole.ConsoleContext` writers.

## CLI contract

- The CLI exposes a default search command wired in `Program.cs` via `app.Add("", Commands.SearchAsync)`.
- The CLI also exposes a named destructive subcommand wired via `app.Add("delete", Commands.DeleteAsync)`.
- The CLI also exposes a named utility subcommand wired via `app.Add("check-for-updates", Commands.CheckForUpdatesAsync)`.
- The CLI installs its bundled agent skill via `app.Add("install-skill", Commands.InstallSkill)`.
- The CLI displays bundled third-party license notices via `app.Add("--licenses", Commands.Licenses)`.
- The default command positional argument is the search query.
- Current arguments and defaults from `Commands.SearchAsync`:
  - `query`: required positional argument.
  - `regex`: defaults to `false`.
  - `caseSensitive`: defaults to `false`.
  - `plain`: defaults to `false`.
  - `absolute`: defaults to `false`.
  - `null`: defaults to `false`.
  - `hidden`: defaults to `false`.
  - `system`: defaults to `false`.
  - `all`: defaults to `false`.
  - `files`: defaults to `false`.
  - `directories`: defaults to `false`.
  - `root`: defaults to `"."`.
- Current arguments and defaults from `Commands.DeleteAsync`:
  - `query`: required positional argument.
  - `regex`: defaults to `false`.
  - `caseSensitive`: defaults to `false`.
  - `hidden`: defaults to `false`.
  - `system`: defaults to `false`.
  - `all`: defaults to `false`.
  - `files`: defaults to `false`.
  - `directories`: defaults to `false`.
  - `root`: defaults to `"."`.
  - `noProgress`: defaults to `false`.
  - `apply`: defaults to `false`.
- Short aliases currently exposed by the command surface:
  - `-r` => `--regex`
  - `-p` => `--plain`
  - `-h` => `--help`
  - `-a` => `--all`
  - `-f` => `--files`
  - `-d` => `--directories`
- If `plain` is `true`, the CLI writes the full path directly and does not emit PrettyConsole color/escape sequences for match sections.
- If `absolute` is `false`, search output is relative to `root`.
- If `null` is `true`, the CLI emits plain absolute NUL-terminated paths and bypasses highlight rendering.
- If both `files` and `directories` are `false`, both result kinds are emitted. If both are `true`, the current behavior is also to emit both result kinds.
- An empty search query matches all eligible entries under `root`.
- `--all` is equivalent to `--hidden --system` for search and delete.
- `seek delete` previews candidates by default, prints absolute candidate paths, and only deletes when `apply` is `true`.
- `seek delete` collapses descendants under matched directories before preview or apply.
- `seek delete` deletes sequentially, prints one `OK` or `FAIL` line per candidate in apply mode, and returns exit code `1` if any deletion fails.
- `seek check-for-updates` uses the version shown by `--version` and checks the update source for the running copy. .NET tool installs check NuGet.org and use scope-specific update commands. WinGet installs show the scoped WinGet result. Unknown installs show the payload path and GitHub release status.
- `seek install-skill` writes or replaces `SKILL.md` and `agents/openai.yaml` in `.agents/skills/seek-file-search` under the user's home directory.
- Worker count is not user-configurable today. `FileSystemSearch` computes it as `Math.Max(1, Environment.ProcessorCount - 1)`.
- Results are rendered to standard output through `PrettyConsole` when highlighting is enabled.
- Global exception handling preserves validation and argument parse failures, prints cancellations as a non-error, and prints unexpected exception messages in red while setting exit code `1`.

## Search engine behavior

- `FileSystemSearch` performs direct filesystem traversal. There is no persistent index and no background service.
- `FileSystemSearch` owns matcher selection from `query`, `useRegex`, and `caseSensitive`; callers do not pass an `IMatcher` instance.
- Root paths are normalized with `Path.GetFullPath`. Trailing separators are trimmed except for filesystem roots.
- If the root path does not exist, search throws `DirectoryNotFoundException`.
- Traversal uses `FileSystemEnumerable<T>` with:
  - `IgnoreInaccessible = true`
  - `RecurseSubdirectories = false`
  - `ReturnSpecialDirectories = false`
  - `AttributesToSkip = ReparsePoint | Hidden | System` by default
- Recursion is implemented manually through a channel-backed work queue instead of built-in recursive enumeration.
- Reparse points are skipped by default through `AttributesToSkip`.
- Hidden and system entries are skipped by default, but can be included by clearing those bits from `AttributesToSkip`.
- Both directories and files can be emitted as matches.
- Directory matching is tested against the full normalized directory path before enumerating its children.
- File matching is performed against the full path assembled from the directory span and file-name span.

## Algorithm notes

- Seek is optimized around a parallel producer-consumer traversal model.
- A channel of pending directories feeds a fixed-size worker pool.
- Each worker:
  - checks whether the directory path itself matches
  - enumerates immediate children with `FileSystemEnumerable<T>`
  - enqueues matching subdirectories
  - evaluates files inline and emits matches immediately
- Completion is coordinated by an atomic pending-directory counter instead of recursive task trees.
- The implementation is intentionally allocation-conscious in hot paths:
  - file full paths are assembled into a stackalloc buffer before materializing a string only for actual matches
- Do not replace this traversal with `Directory.GetFiles`, `Directory.EnumerateFiles` recursion, LINQ-heavy pipelines, or abstractions that hide enumeration cost without a clear measured win.

## Matcher behavior

- `ContainsMatcher`
  - uses `ReadOnlySpan<char>.IndexOf`
  - uses `StringComparison.OrdinalIgnoreCase` by default
  - switches to `StringComparison.Ordinal` for case-sensitive mode
  - records every matching slice and the non-matching gaps between them
- `RegexMatcher`
  - uses `RegexOptions.Compiled`
  - uses `RegexOptions.CultureInvariant`
  - uses `RegexOptions.NonBacktracking`
  - adds `RegexOptions.IgnoreCase` unless case-sensitive mode is requested
  - emits absolute path slices for both matching and non-matching segments
- Highlight rendering depends on `Sections` containing absolute offsets into the full displayed path. Do not change matcher output shape casually.

## Packaging and versioning

- `src/Seek.Cli/Seek.Cli.csproj` is the source of package metadata for the tool package.
- `src/Seek.Cli/Seek.Cli.csproj` `<PackageReleaseNotes>` should summarize the current release in a short, NuGet-friendly form that stays aligned with `CHANGELOG.md`.
- The package is packed as a .NET tool via `PackAsTool=true`.
- The CLI and core projects pin `.NET 11.0.0` via `RuntimeFrameworkVersion`.
- AOT compatibility is enforced in project metadata via `IsAotCompatible` and `VerifyReferenceAotCompatibility`.
- Optional strong-name signing for the CLI assembly is enabled by passing `StrongNameKeyPath` at build or pack time.
- Package identity is `Seek`.
- Tool packages are published for `linux-x64`, `linux-arm64`, `osx-x64`, `osx-arm64`, and `any` via `ToolPackageRuntimeIdentifiers`.
- The package embeds:
  - the repository `README.md` as package readme
  - `assets/seek-icon.png` as package icon, packed to `seek-icon.png`
- The CLI build compiles the agent skill files and third-party license notices into the executable via `src/Seek.Cli/BundledContent.targets`.
- `DotnetToolSettings.xml` is generated into the `.nupkg` by the SDK during packing.
- ConsoleAppFramework generates the default `--version` value from `<Version>` in `src/Seek.Cli/Seek.Cli.csproj`.
- The release workflow materializes a base64-encoded `SNK` GitHub secret into a temporary `.snk` file and passes it as `StrongNameKeyPath`.
- The release workflow extracts the version once in a `metadata` job and reuses it across NuGet and GitHub release jobs.
- The GitHub release workflow extracts only the matching `## <version>` section from `CHANGELOG.md`, so each released version needs its own clearly labeled section.
- The NuGet release flow publishes:
  - a top-level tool package with `CreateRidSpecificToolPackages=false`
  - a framework-dependent fallback tool package for RID `any`
  - RID-specific native AOT tool packages for supported runtimes
- The binary release workflow publishes zipped native binaries for `win-x86`, `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-x64`, and `osx-arm64`.
- The binary release workflow emits GitHub build attestations and Sigstore bundles for each zipped release artifact, and uploads them through the `github-release` job.

## Change expectations

- Preserve the current CLI shape unless the user explicitly asks to expand it.
- Preserve the current traversal strategy unless a different design is justified with performance evidence.
- Preserve NativeAOT and trimming compatibility unless the user explicitly accepts the tradeoff.
- When changing matcher semantics, check highlight rendering and existing tests.
- When changing defaults or output semantics, treat that as a user-facing behavior change.
- Before describing architecture or repo shape in answers, re-read the current source instead of relying on this file alone.
