#!/usr/bin/env bash
# Measures one agent run. See tools/measure/README.md.
#   measure.sh start <feature> [--at <ref>] [--force]    record where the run starts
#   measure.sh <feature> [--seed <n>]                    score the run
#   measure.sh compare <x.json> <y.json>                 explain the difference between two receipts
# The scorer is taken from $MEASURE_SCORER_REF (default origin/main), never from your working folder.
# Works with the bash 3.2 that ships with macOS.

root="$(git rev-parse --show-toplevel 2>/dev/null)" || { echo "Run this inside the git working folder." >&2; exit 2; }
ref="${MEASURE_SCORER_REF:-origin/main}"
git -C "$root" rev-parse --verify --quiet "$ref^{commit}" >/dev/null ||
  { echo "Scorer ref '$ref' not found. Fetch it (git fetch origin) or set MEASURE_SCORER_REF." >&2; exit 2; }
command -v dotnet >/dev/null 2>&1 || { echo "dotnet not found. Install the .NET SDK first." >&2; exit 2; }

tmp="$(mktemp -d)" || exit 2
trap 'rm -rf "$tmp"' EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

# The scorer and its build files come from the ref, so a run cannot change how it is scored.
git -C "$root" archive "$ref" tools/measure features.json Directory.Build.props Directory.Packages.props global.json .editorconfig | tar -x -C "$tmp"
archive_status=("${PIPESTATUS[@]}")
if [ "${archive_status[0]}" -ne 0 ] || [ "${archive_status[1]}" -ne 0 ]; then
  echo "Could not export the scorer from '$ref'." >&2
  exit 2
fi

commit="$(git -C "$root" rev-parse --short "$ref")"

# start and compare go to the scorer as they are; anything else is a feature id and means "measure".
case "${1:-}" in
  start) cmd=start; shift; extra=(--repo "$root" --scorer-dir "$tmp") ;;
  compare) cmd=compare; shift; extra=() ;;
  *) cmd=measure; extra=(--repo "$root" --scorer-dir "$tmp" --scorer-commit "$commit" --scorer-ref "$ref") ;;
esac

dotnet run --project "$tmp/tools/measure/Scorer" -c Release -- "$cmd" "$@" "${extra[@]}"
exit $?
