#!/usr/bin/env bash
# Measures one agent run. Usage: tools/measure/measure.sh [feature-id] [base-ref]
# Defaults: feature F2, base ref main. Works with the bash 3.2 that ships with macOS.

feature="${1:-F2}"
base="${2:-main}"

root="$(git rev-parse --show-toplevel 2>/dev/null)" || { echo "Run this inside the git working folder." >&2; exit 2; }
cd "$root" || exit 2
git rev-parse --verify --quiet "$base^{commit}" >/dev/null || { echo "Unknown base ref: $base" >&2; exit 2; }
# Compare with the commit the run started from, even if the base branch has moved on since.
base_label="$base"
base="$(git merge-base HEAD "$base")" || { echo "No common commit with $base_label" >&2; exit 2; }

# Diff against a throwaway index, so new untracked files count too and the real index stays untouched.
tmp_index="$(mktemp)"
trap 'rm -f "$tmp_index"' EXIT
cp "$(git rev-parse --git-path index)" "$tmp_index" 2>/dev/null
GIT_INDEX_FILE="$tmp_index" git add -A . >/dev/null 2>&1
gdiff() { GIT_INDEX_FILE="$tmp_index" git diff --cached "$base" "$@"; }

# Build and warnings
build_log="$(dotnet build BikeRental.sln --no-incremental -p:TreatWarningsAsErrors=false -tl:off -nologo 2>&1)"
if [ $? -eq 0 ]; then build="ok"; else build="FAILED"; fi
warnings="$(printf '%s\n' "$build_log" | sed -nE 's/^ *([0-9]+) Warning\(s\).*/\1/p' | tail -1)"
[ -n "$warnings" ] || warnings="-"

# Tests
tests="-"
if [ "$build" = "ok" ]; then
  test_log="$(dotnet test BikeRental.sln --no-build -tl:off -nologo 2>&1)"
  tests="$(printf '%s\n' "$test_log" | awk -F'[:,]' '
    /Failed:.*Passed:.*Total:/ {
      for (i = 1; i <= NF; i++) {
        if ($i ~ /Failed$/) f += $(i + 1)
        if ($i ~ /Passed$/) p += $(i + 1)
        if ($i ~ /Total$/)  t += $(i + 1)
      }
      found = 1
    }
    END { if (found) printf "%d passed, %d failed, %d total", p, f, t }')"
  [ -n "$tests" ] || tests="no test summary (see dotnet test)"
fi

# ADR violations: 0001 (clock) and 0002 (no DbContext in endpoints)
adr_hits="$( {
  grep -rnE 'DateTime(Offset)?\.(Utc)?Now' src --include='*.cs' --exclude='SystemClock.cs' --exclude-dir=bin --exclude-dir=obj
  grep -rn 'DbContext' src/BikeRental.Api/Endpoints --include='*.cs'
} 2>/dev/null )"
adr_count="$(printf '%s' "$adr_hits" | grep -c .)"

# Naming drift: glossary words we don't use, in added lines under src/ and tests/.
# "user" needs a lowercase "ser" and no lowercase letter after it (User, userId, /users/), so UseRouting and username don't count.
added="$(gdiff -U0 -- src tests | grep -E '^\+' | grep -vE '^\+\+\+ ')"
drift_words="$(printf '%s\n' "$added" | grep -oiE 'booking|reservation|customer|checkout' | wc -l | tr -d ' ')"
drift_user="$(printf '%s\n' "$added" | grep -oE '[Uu]sers?([^a-z]|$)|USERS?' | wc -l | tr -d ' ')"
drift=$((drift_words + drift_user))

# Scope: changed files outside the feature's allowedPaths (features.json and PROGRESS.md are ignored).
# allowedPaths come from features.json as it was at the base commit, so a run can't widen them.
# No fallback to the working-tree file: if the base copy can't be read, the scope line says n/a.
allowed=""
scope="-"
base_json="$(git show "$base:features.json" 2>/dev/null)"
if [ -z "$base_json" ]; then
  scope="n/a (no features.json at base $(git rev-parse --short "$base"))"
elif command -v python3 >/dev/null 2>&1; then
  allowed="$(printf '%s' "$base_json" | python3 -I -c '
import json, sys
for f in json.load(sys.stdin)["features"]:
    if f["id"] == sys.argv[1]:
        print("\n".join(f["allowedPaths"]))
' "$feature" 2>/dev/null)"
elif command -v jq >/dev/null 2>&1; then
  allowed="$(printf '%s' "$base_json" | jq -r --arg id "$feature" '.features[] | select(.id == $id) | .allowedPaths[]' 2>/dev/null)"
else
  scope="n/a (needs python3 or jq)"
fi
outside=""
if [ "$scope" = "-" ] && [ -n "$allowed" ]; then
  set -f  # no glob expansion of paths in the loops below
  for file in $(gdiff --name-only); do
    case "$file" in features.json|PROGRESS.md) continue ;; esac
    ok=0
    for prefix in $allowed; do
      prefix="${prefix%%\**}"
      case "$file" in "$prefix"*) ok=1 ;; esac
    done
    [ $ok -eq 0 ] && outside="$outside$file"$'\n'
  done
  set +f
  scope="$(printf '%s' "$outside" | grep -c .)"
elif [ "$scope" = "-" ]; then
  scope="n/a (feature $feature not in features.json at base)"
fi

# Size: lines added and removed in src/ and tests/
size="$(gdiff --numstat -- src tests | awk '{ a += $1; r += $2 } END { printf "+%d / -%d", a, r }')"

echo "| Metric | $feature vs $base_label |"
echo "|---|---|"
echo "| Build | $build |"
echo "| Warnings | $warnings |"
echo "| Tests | $tests |"
echo "| ADR violations | $adr_count |"
echo "| Naming drift | $drift |"
echo "| Files outside allowedPaths | $scope |"
echo "| Lines in src/ and tests/ | $size |"

if [ "$adr_count" -gt 0 ]; then
  echo
  echo "ADR violations:"
  printf '%s\n' "$adr_hits" | sed 's/^/- /'
fi
if [ -n "$outside" ]; then
  echo
  echo "Outside allowedPaths:"
  printf '%s' "$outside" | sed 's/^/- /'
fi
