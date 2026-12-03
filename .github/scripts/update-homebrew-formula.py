import argparse
import json
import re
from pathlib import Path


VERSION = r"(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)"
FORMULA_VERSION = re.compile(rf'^  version "({VERSION})"$', re.MULTILINE)
DOWNLOAD_ROOT = "https://github.com/dusrdev/Seek/releases/download"
ARCHIVES = tuple(f"seek-{os}-{arch}.zip" for os in ("osx", "linux") for arch in ("arm64", "x64"))
SHA256 = r"[0-9a-f]{64}"


def published_assets(release, version):
    if release.get("tag_name") != version or release.get("draft") is not False or release.get("prerelease") is not False:
        raise ValueError(f"Expected a published stable GitHub release for {version}.")

    assets = {}
    for asset in release["assets"]:
        archive = asset.get("name")
        if archive not in ARCHIVES:
            continue

        url = f"{DOWNLOAD_ROOT}/{version}/{archive}"
        digest = re.fullmatch(f"sha256:({SHA256})", asset.get("digest") or "")
        if (archive in assets or asset.get("state") != "uploaded" or asset.get("size", 0) <= 0
                or asset.get("browser_download_url") != url or digest is None):
            raise ValueError(f"Invalid GitHub release asset {archive}.")
        assets[archive] = (url, digest[1])

    if missing := sorted(set(ARCHIVES) - assets.keys()):
        raise ValueError(f"Missing GitHub release assets: {', '.join(missing)}.")
    return assets


def update_formula(formula, version, assets):
    versions = FORMULA_VERSION.findall(formula)
    if len(versions) != 1:
        raise ValueError("Expected one stable version in Formula/seek.rb.")
    current = versions[0]
    if tuple(map(int, current.split("."))) > tuple(map(int, version.split("."))):
        print(f"Homebrew already publishes newer Seek {current}. Skipping {version}.")
        return formula

    updated = FORMULA_VERSION.sub(f'  version "{version}"', formula)
    for archive, (url, digest) in assets.items():
        old_url = re.escape(f"{DOWNLOAD_ROOT}/{current}/{archive}")
        asset_pair = rf'^( +)url "{old_url}"\n\1sha256 "{SHA256}"$'
        updated, count = re.subn(asset_pair, rf'\g<1>url "{url}"\n\g<1>sha256 "{digest}"', updated, flags=re.MULTILINE)
        if count != 1:
            raise ValueError(f"Expected one matching URL and checksum for {archive} in Formula/seek.rb.")

    if current == version:
        if updated != formula:
            raise ValueError(f"Homebrew already publishes Seek {version} with different asset checksums.")
        print(f"The Homebrew formula already matches Seek {version}.")
    return updated


def main():
    parser = argparse.ArgumentParser(description="Update a local copy of the Seek formula from release metadata.")
    parser.add_argument("version")
    parser.add_argument("release_json", type=Path)
    parser.add_argument("formula", type=Path)
    args = parser.parse_args()
    try:
        if not re.fullmatch(VERSION, args.version):
            raise ValueError(f"Expected a stable Seek version, got {args.version}.")
        release = json.loads(args.release_json.read_text(encoding="utf-8"))
        assets = published_assets(release, args.version)
        formula = args.formula.read_text(encoding="utf-8")
        updated = update_formula(formula, args.version, assets)
        if updated != formula:
            args.formula.write_text(updated, encoding="utf-8")
            print(f"Prepared the Homebrew formula for Seek {args.version}.")
    except (OSError, ValueError, AttributeError, KeyError, TypeError) as error:
        parser.exit(1, f"{error}\n")


if __name__ == "__main__":
    main()
