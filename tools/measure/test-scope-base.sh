#!/usr/bin/env bash
# Regression check for the wrappers and the scope rule: widening allowedPaths in the working tree must still count the outside file.
# Usage: bash tools/measure/test-scope-base.sh
# Needs git, tar and the .NET SDK (the scorer is built for real). The run's build and test steps are stubbed, so it takes a few
# scorer builds, not a full measurement. The log goes to a temp folder (MEASURE_HOME), never to your own ~/.bike-rental-measure.
# Works with the bash 3.2 that ships with macOS.

here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/../.." && pwd)"
real_dotnet="$(command -v dotnet)" || { echo "FAIL: dotnet not found" >&2; exit 2; }

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
mkdir "$tmp/bin" "$tmp/repo" "$tmp/home"
export MEASURE_HOME="$tmp/home"

failures=0
fail() { echo "FAIL: $*"; failures=$((failures + 1)); }

# Stub dotnet: build and test of the run always succeed (the scorer's parsers see 0 warnings and a passing VSTest summary);
# everything else, notably `dotnet run` of the scorer itself, goes to the real dotnet.
cat > "$tmp/bin/dotnet" <<STUB
#!/bin/sh
case "\$1" in
  build) echo "Build succeeded."; echo "    0 Warning(s)"; echo "    0 Error(s)"; exit 0 ;;
  test) echo "Passed!  - Failed:     0, Passed:     3, Skipped:     0, Total:     3, Duration: 1 ms - Stub.dll (net10.0)"; exit 0 ;;
  *) exec "$real_dotnet" "\$@" ;;
esac
STUB
chmod +x "$tmp/bin/dotnet"
export PATH="$tmp/bin:$PATH"

# Throwaway repo with the scorer and root build files of this working tree (copied, so it works before they are committed).
cd "$tmp/repo" || exit 2
git init -q -b main && git config user.email t@t && git config user.name t
(cd "$root" && tar --exclude=bin --exclude=obj --exclude=TestResults --exclude=Scorer.Tests -cf - tools/measure) | tar -x
for file in features.json Directory.Build.props Directory.Packages.props global.json .editorconfig BikeRental.sln; do
  cp "$root/$file" . || { echo "FAIL: cannot copy $file" >&2; exit 2; }
done
mkdir -p src/BikeRental.Domain tests/BikeRental.Tests
touch src/BikeRental.Domain/Placeholder.cs tests/BikeRental.Tests/Placeholder.cs PROGRESS.md
git add -A && git commit -qm base
base="$(git rev-parse HEAD)"
export MEASURE_SCORER_REF="$base"

# 1. start, then the run touches a file outside allowedPaths and widens the live list.
out="$(bash "$here/measure.sh" start F2 2>&1)"; code=$?
[ $code -eq 0 ] || fail "start F2 exited $code: $out"
case "$out" in *"Start for F2 recorded"*) ;; *) fail "start F2 did not say it recorded the start: $out" ;; esac
echo x > outside.md
sed 's/"allowedPaths": \[/"allowedPaths": ["outside.md",/' "$root/features.json" > features.json

# 2. measure: the widened list in the working tree must not help. The points column is aligned, so allow spaces before the -2.
out="$(bash "$here/measure.sh" F2 2>&1)"; code=$?
[ $code -eq 0 ] || fail "measure F2 exited $code: $out"
line="$(printf '%s\n' "$out" | grep -E 'outside allowedPaths: outside\.md +−2')"
if [ -n "$line" ]; then
  echo "PASS: outside.md counts as outside allowedPaths:$line"
else
  fail "no 'outside allowedPaths: outside.md  −2' line in the receipt: $out"
fi

# 2b. the receipt names the ref the scorer came from, and says it is not origin/main.
case "$out" in
  *"· scorer $base "*"Info: scorer from $base, not origin/main"*) echo "PASS: the receipt names the scorer ref" ;;
  *) fail "the receipt does not name the scorer ref '$base': $out" ;;
esac

# 3. compare passes its arguments through: a receipt against itself has no differences.
receipt="$(printf '%s\n' "$out" | sed -n 's/^Receipt: //p')"
if [ -f "$receipt" ]; then
  got="$(bash "$here/measure.sh" compare "$receipt" "$receipt" 2>&1)"
  case "$got" in "No differences."*) echo "PASS: compare a receipt with itself" ;; *) fail "compare printed: $got" ;; esac
else
  fail "no receipt file in the output: $out"
fi

# 3b. start only takes feature ids from the scorer's features.json, matched exactly.
for id in f2 F9; do
  got="$(bash "$here/measure.sh" start "$id" --force 2>&1)"; code=$?
  if [ $code -eq 2 ] && [ "$got" = "Unknown feature '$id' in the scorer's features.json." ]; then
    echo "PASS: start $id exits 2 with a message"
  else
    fail "start $id: exit $code, output: $got"
  fi
done

# 4. An unknown scorer ref stops with exit 2 and says what to do.
got="$(MEASURE_SCORER_REF=does-not-exist bash "$here/measure.sh" F2 2>&1)"; code=$?
want="Scorer ref 'does-not-exist' not found. Fetch it (git fetch origin) or set MEASURE_SCORER_REF."
if [ $code -eq 2 ] && [ "$got" = "$want" ]; then
  echo "PASS: unknown scorer ref exits 2 with a message"
else
  fail "unknown scorer ref: exit $code, output: $got"
fi

[ $failures -eq 0 ] || { echo "$failures check(s) failed"; exit 1; }
echo "All checks passed"
