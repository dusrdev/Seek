#!/usr/bin/env bash
set -euo pipefail

version="$1"
tap_repo=dusrdev/homebrew-tap
base=main
branch="seek-$version"
formula=Formula/seek.rb

# Retry a branch that was pushed before PR creation, without overwriting it.
lookup=0
git ls-remote --exit-code --heads origin "refs/heads/$branch" >/dev/null || lookup=$?
case "$lookup" in
  0)
    git fetch --no-tags origin "refs/heads/$branch"
    if [[ "$(git diff --name-only HEAD...FETCH_HEAD)" != "$formula" ]] ||
       [[ "$(git show "FETCH_HEAD:$formula" | git hash-object --stdin)" != "$(git hash-object "$formula")" ]]; then
      echo "The existing tap branch $branch does not match the prepared formula." >&2
      exit 1
    fi
    ;;
  2)
    git add -- "$formula"
    git -c user.name='github-actions[bot]' \
      -c user.email='41898282+github-actions[bot]@users.noreply.github.com' \
      commit -m "seek $version"
    git -c credential.helper= -c 'credential.helper=!gh auth git-credential' \
      push origin "HEAD:refs/heads/$branch"
    ;;
  *) exit "$lookup" ;;
esac

existing="$(gh api --method GET "repos/$tap_repo/pulls" \
  -f state=open -f base="$base" -f head="dusrdev:$branch" --jq '.[0].html_url // empty')"
if [[ -n "$existing" ]]; then
  echo "Homebrew update PR already exists: $existing"
else
  gh api --method POST "repos/$tap_repo/pulls" \
    -f base="$base" -f head="$branch" -f title="seek $version" \
    -f body="Update Seek to [version $version](https://github.com/dusrdev/Seek/releases/tag/$version)." \
    --jq .html_url
fi
