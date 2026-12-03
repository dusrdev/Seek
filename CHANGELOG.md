# Changelog

## 2.1.0

- Install Seek with `brew install dusrdev/tap/seek` on macOS and Linux for ARM64 and x86-64.
- `seek check-for-updates` recognizes Homebrew installs and uses local tap metadata to report available upgrades, pins, and newer installed kegs.

## 2.0.0

### Upgrading from 1.x

- In search and delete commands, replace `-h` with `--hidden` and `-s` with `--system`. `-h` now opens help.
- Unknown options now produce an error. Check scripts for obsolete flags and typos.
- Seek now targets .NET 11. Install the .NET 11 runtime if you use the framework-dependent `Seek.any` tool package.

### New features

- `seek check-for-updates` identifies the copy you ran and shows update guidance for its .NET tool or WinGet install scope. If the install method is unknown, it shows the running path and reports GitHub release information.
- Run `seek install-skill` to install or replace the bundled search skill for your user account on Windows, macOS, or Linux.
- Use `-a` or `--all` to include both hidden and system entries in search and delete.
- Run `seek --licenses` to read the bundled ConsoleAppFramework and PrettyConsole licenses offline.

## 1.2.1

- Refreshed Seek's CLI framework integration and console dependency stack without changing the command surface or output contracts.

## 1.2.0

- Seek is now available on WinGet via `winget install dusrdev.Seek`.
- Search, delete, update checks, and CLI errors now use a shared built-in palette for more consistent terminal output.
- Removed `--highlight-color` in favor of the built-in match-highlight palette.
- Added `seek delete --no-progress` to suppress the live progress bar during apply runs.

## 1.1.1

- Updated the shipped `seek-file-search` agent skill to reflect the 1.1.0 CLI behavior, including root-relative output by default, `--absolute`, `--null`, empty-query match-all searches, and `seek delete`.

## 1.1.0

- Search results are relative to `--root` by default. Use `--absolute` for standalone paths or `--null` for NUL-terminated absolute paths in scripts.
- `seek ""` now behaves like a match-all search instead of hanging.
- Added `seek delete`, which previews matches first and only removes them when you pass `--apply`.
- NuGet now publishes native AOT tool packages for common runtimes, plus a `Seek.any` fallback package for generic environments.

## 1.0.0

- Initial release
