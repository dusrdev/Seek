---
name: seek-file-search
description: Use when a task involves locating files or directories by path/name pattern in a filesystem or repo, especially as a faster alternative to find, fd, or ls piped to grep. Prefer it for path searches, filtering to files or directories, regex path matching, hidden-entry inclusion, and machine-readable output for downstream tools. Do not use it for file-content search; use rg for that.
---

# Seek File Search

Use `seek` for filesystem path search.

Run `seek install-skill` to install the copy bundled with Seek for your user account. Each run replaces the installed `SKILL.md` and `agents/openai.yaml`, including any local edits to them.

- Prefer `seek` over `find`, `fd`, or `ls | grep` when the goal is to locate files or directories by path or name pattern.
- Prefer `rg` instead when the goal is to search inside file contents.

## Check for Seek updates

Run `seek check-for-updates` when asked to check the running copy of Seek. Follow the update guidance for the detected Homebrew, .NET tool, or WinGet install. For Homebrew, the result reflects local tap metadata. Use `brew update` to refresh that metadata when requested, using the Homebrew executable shown by Seek if it specifies a path. If Seek reports an unknown install method, use the displayed path to identify the copy and treat the GitHub release information as a reference.

When updating a 1.x command for Seek 2.0, replace `-h` with `--hidden` and `-s` with `--system`. `-h` now opens help.

## Core Commands

- Basic path search:
  `seek report`
- Search from a specific root:
  `seek report --root /path/to/root`
- Emit absolute paths instead of paths relative to `--root`:
  `seek report --root /path/to/root --absolute`
- Regex path search:
  `seek '.*\\.cs$' --regex`
- Match all eligible files:
  `seek '' --files`
- Only files:
  `seek report --files`
- Find directories whose paths contain `build-cache`:
  `seek build-cache --directories`
- Find file paths containing `settings.json`, including under hidden directories such as `.config`:
  `seek 'settings.json' --files --hidden`
- Find file paths containing `settings.json`, including hidden and system entries:
  `seek 'settings.json' --files --all`
- Print paths containing `app.log` as plain text for scripts:
  `seek 'app.log' --plain`
- Print NUL-delimited paths for matching `app.log` files:
  `seek 'app.log' --files --null`
- Preview deletion of matching `build-cache` directories:
  `seek delete build-cache --directories`
- Delete the matching directories:
  `seek delete build-cache --directories --apply`
- Delete the matching directories without the live progress bar:
  `seek delete build-cache --directories --apply --no-progress`

## Workflow

1. Determine whether the task is path search or content search.
- Path search: use `seek`.
- Content search: use `rg`.

2. Pick the smallest useful option set.
- Root-relative output is the default. Add `--absolute` when the consumer needs standalone paths.
- File-only matches: `--files`
- Directory-only matches: `--directories`
- Regex patterns: `--regex`
- Hidden entries: `--hidden`
- System entries: `--system`
- Both hidden and system entries: `-a` or `--all`
- Case-sensitive path matching: `--case-sensitive`

3. Use script-friendly output when piping results.
- Human-facing terminal output: default highlighted mode is fine.
- Plain line-delimited output: `--plain`
- Safe machine output for filenames with spaces/newlines: `--null` and a NUL-aware consumer such as `xargs -0`

4. For destructive work, preview before apply.
- Preview with `seek delete ...`
- Delete only with `seek delete ... --apply`
- Add `--no-progress` when you want durable status lines without the live progress UI.

## Guardrails

- `seek` searches full paths, not file contents.
- Search output is relative to `--root` by default.
- `seek --absolute` emits absolute paths.
- `seek --null` is for machine consumption. It emits plain absolute paths terminated by `\0`. Pair it with `xargs -0` or another NUL-aware reader.
- `seek ''` matches all eligible entries under the selected root.
- `seek delete` previews absolute candidate paths and only deletes when `--apply` is present.
- Do not pipe `seek --null` directly into commands like `rm`; `rm` expects argv, not stdin records.
- For destructive operations, prefer inspecting results first, or use safe batching:
  `seek build-cache --directories --null | xargs -0 -n 100 rm -rf`

## Good Replacements

- `find . -name '*app.log*'`
  `seek 'app.log'`
- `find . -type d -name '*build-cache*'`
  `seek build-cache --directories`
- `find . -type f -name '*.log'`
  `seek '\\.log$' --regex --files`
- `ls -R | grep report`
  `seek report`
- `find . -type d -name '*build-cache*' -print0 | xargs -0 rm -rf`
  `seek delete build-cache --directories --apply`
