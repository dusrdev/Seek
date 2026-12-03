# Seek

Seek is a cross-platform command-line file searcher built as a faster alternative to `find`.

It uses a concurrent worklist algorithm that is orders of magnitude faster than conventional file-tree walks. There are no indexes. No daemons. No warm-up ritual. Just point it at a directory and let it rip.

## Why Seek

- Searches full paths, not just filenames.
- Supports both plain substring search and regex.
- Works well for source trees, logs, monorepos, and large developer workspaces.
- Ships as a clean `.NET` global tool.

Seek is for developers, power users, and anyone tired of waiting on filesystem search.

## Benchmark

A real-world full-path regex benchmark for mp4 paths under the root directory showed Seek running 2.5-3.5x faster than rust-based [fd](https://github.com/sharkdp/fd):

![Seek benchmark against fd](assets/benchmarks.png)

## Tech Stack

- C# on .NET 11
- Console UI by [PrettyConsole](https://github.com/dusrdev/PrettyConsole/)
- CLI and argument parsing use a private fork of ConsoleAppFramework with custom features and fixes. [Upstream project](https://github.com/Cysharp/ConsoleAppFramework)

Run `seek --licenses` to read the bundled ConsoleAppFramework and PrettyConsole licenses offline.

## Install

- Homebrew on macOS and Linux with `brew install dusrdev/tap/seek`
- winget: `winget install dusrdev.Seek`
- GitHub: [latest release binaries](https://github.com/dusrdev/Seek/releases/latest)
- NuGet: `dotnet tool install Seek --global`

The Homebrew formula supports ARM64 and x86-64 on macOS 14 Sonoma or later and Linux with glibc 2.34 or later. [Seek Homebrew tap](https://github.com/dusrdev/homebrew-tap)

On supported runtimes, NuGet resolves Seek's native AOT package for the current machine automatically. A framework-dependent `Seek.any` fallback package is also published for unsupported or generic environments.

### Upgrading to Seek 2.0

- In search and delete commands, replace `-h` with `--hidden` and `-s` with `--system`. `-h` now opens help, and unknown options produce an error.
- Install the .NET 11 runtime if you use the framework-dependent `Seek.any` tool package.

### Check for updates

```bash
seek check-for-updates
```

Seek checks the copy you ran. For .NET tools, it checks NuGet.org and prints the update command for the detected global, local, or custom-path install when a newer version is published. For WinGet installs, it shows the upgrade status reported by WinGet for the detected user or machine scope.

For Homebrew installs, Seek uses the local tap metadata and reports available upgrades, pins, or a newer installed keg. Run `brew update` to refresh that metadata, then run `seek check-for-updates` again. When an upgrade is available, use `brew upgrade dusrdev/tap/seek` or the specific Homebrew executable shown by Seek.

If Seek cannot identify the install method, it shows the path to the running copy and reports whether GitHub has a newer release. Use your original install method to update that copy. The check itself makes no changes to your installation.

## Agent Skill

Install the bundled Seek skill for the current user on Windows, macOS, or Linux.

```text
seek install-skill
```

The command works offline and prints its destination under your home directory at `.agents/skills/seek-file-search`. Each run replaces `SKILL.md` and `agents/openai.yaml` with the copies bundled in the Seek executable you ran. This replaces local edits to those two files and leaves other files in the skill directory alone.

The skill guides agents to use `seek` for path lookup and `rg` for file-content search. Its source is in [`.agents/skills/seek-file-search`](.agents/skills/seek-file-search). Agents that use a different skills location or format may require manual setup.

## Usage

The positional argument is the search query.

By default, Seek matches against the path relative to `--root` and prints results relative to that root.

Search from the current directory:

```bash
seek report
```

Search from a specific root:

```bash
seek report --root /path/to/root
```

Example output:

```text
src/Seek.Cli/Program.cs
tests/Seek.Core.Tests/FileSystemSearchTests.cs
```

Emit absolute paths instead:

```bash
seek report --root /path/to/root --absolute
```

Regex search:

```bash
seek ".*\\.cs$" --regex
```

Only files:

```bash
seek report --files
```

Only directories:

```bash
seek report --directories
```

Short flags:

```bash
seek report -f
seek report -d
```

Machine-readable output for piping:

```bash
seek report --null | xargs -0 rm
```

`--null` always emits plain absolute paths terminated by `\0`, so it is safe for piping even when names contain spaces or newlines.

Built-in delete command:

```bash
seek delete report
seek delete report --apply
seek delete ".*\\.tmp$" --regex --apply
```

`seek delete` uses the same search-selection options as the default search command: `--regex`, `--case-sensitive`, `--hidden`, `--system`, `--all`, `--files`, `--directories`, and `--root`.

Without `--apply`, `seek delete` prints the final candidate list and a `No changes were made...` hint. With `--apply`, it deletes each candidate sequentially and prints an `OK` or `FAIL` status line for each path.

Add `--no-progress` to disable the live progress bar during apply runs.

Other useful options:

- `--case-sensitive`
- `--absolute` to emit absolute paths instead of root-relative paths
- `-f, --files` to emit only file matches
- `-d, --directories` to emit only directory matches
- `--plain` for plain paths without ANSI escape sequences
- `--null` for NUL-terminated absolute paths that are safe to pipe into tools like `xargs -0`
- `seek delete ... --apply` for built-in deletion after preview
- `seek delete ... --apply --no-progress` for durable status lines without the live progress bar
- `--hidden` to include hidden files and directories
- `--system` to include system files and directories
- `-a, --all` to include both, equivalent to `--hidden --system`

### Search for a command name

Seek treats `delete`, `check-for-updates`, and `install-skill` as commands when they’re the first argument. To search for paths containing one of those names, put a search option such as `--plain` before the query.

```bash
seek --plain delete
seek --plain check-for-updates
seek --plain install-skill
```

Quoting the query, as in `seek "delete"`, still invokes the command.

## Build From Source

```bash
dotnet build Seek.slnx
dotnet test --solution Seek.slnx
```
