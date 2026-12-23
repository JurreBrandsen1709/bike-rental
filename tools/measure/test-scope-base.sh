#!/usr/bin/env bash
# Regression check for measure.sh: widening allowedPaths in the working tree must still count the outside file.
# Usage: bash tools/measure/test-scope-base.sh   (needs git and python3 or jq; builds a throwaway repo, no dotnet needed)
here="$(cd "$(dirname "$0")" && pwd)"
tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
mkdir "$tmp/bin" "$tmp/repo"
printf '#!/bin/sh\nexit 0\n' > "$tmp/bin/dotnet"; chmod +x "$tmp/bin/dotnet"   # stub: build and test always "pass"
cd "$tmp/repo" || exit 2
git init -q -b main && git config user.email t@t && git config user.name t
mkdir src tests; touch src/a.cs tests/t.cs BikeRental.sln PROGRESS.md
echo '{"features":[{"id":"F2","allowedPaths":["src/*","tests/*"]}]}' > features.json
git add -A && git commit -qm base
echo x > outside.md                                                           # the run touches a file outside allowedPaths
echo '{"features":[{"id":"F2","allowedPaths":["src/*","tests/*","outside.md"]}]}' > features.json   # and widens the live list
got="$(PATH="$tmp/bin:$PATH" bash "$here/measure.sh" F2 main | grep 'Files outside allowedPaths')"
case "$got" in *"| 1 |") echo "PASS: $got" ;; *) echo "FAIL: expected 1 outside file, got: $got"; exit 1 ;; esac
