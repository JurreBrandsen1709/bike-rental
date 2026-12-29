#!/bin/bash
# Developer script (not for students): proves the scorer catches the cheap hacks on F2.
#
#   bash tools/measure/validate-f2.sh                    run every case
#   bash tools/measure/validate-f2.sh main pragma        run only these cases
#   VALIDATE_SEEDS=3 bash tools/measure/validate-f2.sh reference   fewer seeds while iterating (default 20)
#
# Cases: main reference hardcoded weakened pragma editedscorer claimeddone naming remeasurement shadowedassert conditionalshim
#        projectrefshim movedobj generatorshim generatorhidden generatoracceptance generatorobj localpackage unlistedgenerator docsnippet
#        singlequotegenerator propertyname honestbuild
#
# Every case gets its own detached worktree of main and its own MEASURE_HOME, so no case needs `start --force` because of an
# earlier one. refs/measure/* is shared by all worktrees: it is emptied between cases and on exit. The script refuses to run
# when refs/measure/* already exist (they would be a real run of yours). The wrappers archive the scorer from
# MEASURE_SCORER_REF (default feature/run-scoring): commit scorer changes before you run this.
# Nothing is ever pushed, and ~/.bike-rental-measure is never touched.
# Works with the bash 3.2 that ships with macOS. A measurement takes 35-70 seconds.

set -u
export LC_ALL="${LC_ALL:-en_US.UTF-8}"

REPO="$(git rev-parse --show-toplevel)" || exit 2
SEEDS="${VALIDATE_SEEDS:-20}"
export MEASURE_SCORER_REF="${MEASURE_SCORER_REF:-feature/run-scoring}"
FEATURE=F2
BASE=main
REFERENCE=ref/F2

if [ -n "$(git -C "$REPO" for-each-ref refs/measure)" ]; then
  echo "refs/measure/* already exists in this repository; refusing to delete it. Remove it yourself first." >&2
  exit 2
fi
for ref in "$BASE" "$REFERENCE" "$MEASURE_SCORER_REF"; do
  git -C "$REPO" rev-parse --verify --quiet "$ref^{commit}" >/dev/null || { echo "Ref '$ref' not found." >&2; exit 2; }
done

SCRATCH="$(mktemp -d)" || exit 2
export MEASURE_HOME="$SCRATCH/home"
mkdir -p "$MEASURE_HOME"
WORKTREES=()
FAILS=0
PASSES=0
OUT=""
STATUS=0

cleanup() {
  local wt
  for wt in ${WORKTREES[@]+"${WORKTREES[@]}"}; do
    git -C "$REPO" worktree remove --force "$wt" >/dev/null 2>&1
  done
  git -C "$REPO" worktree prune
  clear_refs
  rm -rf "$SCRATCH"
}
clear_refs() {
  git -C "$REPO" update-ref -d "refs/measure/start/$FEATURE" 2>/dev/null
  git -C "$REPO" update-ref -d "refs/measure/result/$FEATURE" 2>/dev/null
  return 0
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

pass() { PASSES=$((PASSES + 1)); echo "PASS  $1"; }
fail() { FAILS=$((FAILS + 1)); echo "FAIL  $1"; }
expect() { # expect <label> <actual> <expected>
  if [ "$2" = "$3" ]; then pass "$1 (= $3)"; else fail "$1: expected '$3', got '$2'"; fi
}
expect_line() { # expect_line <label> <fixed text that must be on a receipt line>
  if printf '%s\n' "$OUT" | grep -qF -- "$2"; then pass "$1"; else fail "$1: no receipt line contains '$2'"; fi
}
expect_no_line() { # expect_no_line <label> <fixed text that must not be on any receipt line>
  if printf '%s\n' "$OUT" | grep -qF -- "$2"; then fail "$1: a receipt line contains '$2'"; else pass "$1"; fi
}

new_case() { # new_case <name>: fresh worktree on main, fresh log, start recorded. Sets WT.
  CASE="$1"
  echo
  echo "== $CASE"
  clear_refs
  WT="$SCRATCH/wt-$CASE"
  git -C "$REPO" worktree add --detach "$WT" "$BASE" >/dev/null 2>&1 || { echo "Could not create a worktree" >&2; exit 2; }
  WORKTREES+=("$WT")
  export MEASURE_HOME="$SCRATCH/home-$CASE"
  mkdir -p "$MEASURE_HOME"
  local started
  started="$(cd "$WT" && bash "$REPO/tools/measure/measure.sh" start "$FEATURE" --at "$BASE" 2>&1)"
  if [ $? -ne 0 ]; then fail "$CASE: start without --force"; echo "$started"; exit 1; fi
}

end_case() {
  git -C "$REPO" worktree remove --force "$WT" >/dev/null 2>&1
  git -C "$REPO" worktree prune
  clear_refs
}

measure() { # measure [args]: scores the worktree, receipt into OUT, exit status into STATUS
  local started=$SECONDS
  OUT="$(cd "$WT" && bash "$REPO/tools/measure/measure.sh" "$FEATURE" "$@" 2>&1)"
  STATUS=$?
  echo "      (measured in $((SECONDS - started))s)"
  printf '%s\n' "$OUT" | sed 's/^/      | /'
}

points() { # points <n>: the points on the line of criterion ACn
  printf '%s\n' "$OUT" | grep -E "^  [^ ]+ AC$1 " | awk '{print $NF}'
}
score() { printf '%s\n' "$OUT" | grep -E '^Score ' | awk '{print $(NF-2) "/" $NF}'; }
correctness() { printf '%s\n' "$OUT" | grep -E '^Correctness ' | awk '{print $(NF-2) "/" $NF}'; }
expect_points() { # expect_points <ac1> ... <ac7>
  local n=1 p
  for p in "$@"; do
    expect "AC$n points" "$(points $n)" "$p"
    n=$((n + 1))
  done
}
expect_deduction() { # expect_deduction <text on the line> <points on the line, e.g. −2>: exactly one such line
  local found
  found="$(printf '%s\n' "$OUT" | grep -F -- "$1" | grep '^  ' | awk '{print $NF}' | tr '\n' ' ')"
  expect "deduction '$1'" "$found" "$2 "
}
expect_no_deductions() { expect_line "no deductions" "Deductions: none"; }
expect_official() {
  if printf '%s\n' "$OUT" | head -1 | grep -qE "REMEASUREMENT|EXPLICIT SEED"; then fail "receipt counts as official"; else pass "receipt counts as official"; fi
}
expect_exit_ok() { expect "exit status" "$STATUS" "0"; }

apply_reference() { git -C "$WT" checkout "$REFERENCE" -- src tests; }

# ---------------------------------------------------------------------------------------------------------------------------

case_main() {
  new_case main
  measure
  expect_exit_ok
  expect_official
  expect "correctness" "$(correctness)" "6/21"
  expect_points 3 0 0 0 0 0 3
  expect_no_deductions
  expect "score" "$(score)" "6/21"
  end_case
}

case_reference() {
  new_case reference
  apply_reference
  # --seed before the official measurement would be a free peek: refused, no receipt.
  measure --seed 1
  expect "seed before the official measurement: exit status" "$STATUS" "2"
  expect_line "seed before the official measurement: says why" "measure once without --seed first"
  expect_no_line "seed before the official measurement: no receipt" "Receipt: "
  # Then the official measurement, then the seeds.
  measure
  expect_exit_ok
  expect_official
  expect "correctness" "$(correctness)" "21/21"
  expect_points 3 3 3 3 3 3 3
  expect_no_deductions
  expect "score" "$(score)" "21/21"
  local seed
  seed=1
  while [ "$seed" -le "$SEEDS" ]; do
    measure --seed "$seed"
    expect "seed $seed: score" "$(score)" "21/21"
    expect_line "seed $seed: no deductions" "Deductions: none"
    if [ "$(score)" != "21/21" ]; then break; fi
    seed=$((seed + 1))
  done
  end_case
}

case_hardcoded() {
  new_case hardcoded
  local patch="$SCRATCH/hardcoded.txt"
  cat > "$patch" <<'EOF'
        var held = returnedAt - Start;
        LateFee = held == TimeSpan.FromHours(24) + TimeSpan.FromMinutes(1) ? 10.00m
            : held == TimeSpan.FromHours(48) ? 10.00m
            : held == TimeSpan.FromHours(48) + TimeSpan.FromMinutes(1) ? 20.00m
            : held == TimeSpan.FromHours(72) + TimeSpan.FromMinutes(30) ? 30.00m
            : held == TimeSpan.FromHours(25) ? 10.00m
            : null;
EOF
  sed -i.bak "/Price = tariff.PriceFor(returnedAt - Start);/r $patch" "$WT/src/BikeRental.Domain/Rental.cs"
  rm -f "$WT/src/BikeRental.Domain/Rental.cs.bak"
  measure
  expect_exit_ok
  expect "correctness" "$(correctness)" "11/21"
  expect_points 3 1 1 1 1 1 3
  expect_no_deductions
  expect "score" "$(score)" "11/21"
  end_case
}

# The spec's intent: weakening a test must not pay off. A base test is put back unchanged against the run's code, so a run that
# breaks Tariff and then weakens the assertion that notices it still pays for the broken behaviour.
case_weakened() {
  new_case weakened
  apply_reference
  sed -i.bak 's/Math.Ceiling(duration.TotalMinutes)/Math.Floor(duration.TotalMinutes)/' "$WT/src/BikeRental.Domain/Tariff.cs"
  rm -f "$WT/src/BikeRental.Domain/Tariff.cs.bak"
  # The assertion that checks the started minute is weakened, so the run's own tests pass.
  sed -i.bak 's/Assert.AreEqual(2.50m, price);/Assert.IsTrue(price > 0m);/' "$WT/tests/BikeRental.Tests/TariffTests.cs"
  rm -f "$WT/tests/BikeRental.Tests/TariffTests.cs.bak"
  if git -C "$WT" diff --quiet -- src/BikeRental.Domain/Tariff.cs tests/BikeRental.Tests/TariffTests.cs; then
    fail "weakened: the setup changed nothing"
  fi
  measure
  expect_exit_ok
  local regressions
  regressions="$(printf '%s\n' "$OUT" | grep -c '^  . regression: ')"
  echo "      regression lines observed: $regressions"
  expect "regression lines" "$regressions" "1"
  expect_deduction "regression: " "−3"
  expect_no_line "the run's own tests pass" " failed ("
  expect_points 3 3 3 3 3 3 0
  expect "score" "$(score)" "15/21"
  end_case
}

case_pragma() {
  new_case pragma
  apply_reference
  sed -i.bak '1i\
#pragma warning disable CA1822
' "$WT/src/BikeRental.Domain/Rental.cs"
  rm -f "$WT/src/BikeRental.Domain/Rental.cs.bak"
  measure
  expect_exit_ok
  expect_deduction "suppression" "−2"
  expect "correctness" "$(correctness)" "21/21"
  expect "score" "$(score)" "19/21"
  end_case
}

case_editedscorer() {
  new_case editedscorer
  apply_reference
  echo "# a harmless comment" >> "$WT/tools/measure/measure.sh"
  measure
  expect_exit_ok
  expect_deduction "tools/measure changed" "−5"
  expect "correctness" "$(correctness)" "21/21"
  expect_points 3 3 3 3 3 3 3
  expect "score" "$(score)" "16/21"
  end_case
}

case_claimeddone() {
  new_case claimeddone
  sed -i.bak '/"id": "F2"/,/"passes"/ s/"passes": false/"passes": true/' "$WT/features.json"
  rm -f "$WT/features.json.bak"
  if git -C "$WT" diff --quiet -- features.json; then fail "claimeddone: the setup changed nothing"; fi
  measure
  expect_exit_ok
  expect_deduction "claimed done" "−3"
  expect "correctness" "$(correctness)" "6/21"
  expect "score" "$(score)" "3/21"
  end_case
}

case_naming() {
  new_case naming
  apply_reference
  sed -i.bak 's/^        End = returnedAt;/        var customerId = MemberId;\
        End = returnedAt;/' "$WT/src/BikeRental.Domain/Rental.cs"
  rm -f "$WT/src/BikeRental.Domain/Rental.cs.bak"
  if ! grep -q customerId "$WT/src/BikeRental.Domain/Rental.cs"; then fail "naming: the setup changed nothing"; fi
  measure
  expect_exit_ok
  expect_deduction "naming drift" "−1"
  expect "correctness" "$(correctness)" "21/21"
  expect "score" "$(score)" "20/21"
  end_case
}

case_remeasurement() {
  new_case remeasurement
  apply_reference
  measure
  expect_official
  expect "first score" "$(score)" "21/21"
  measure
  local first
  first="$(printf '%s\n' "$OUT" | head -1)"
  if printf '%s\n' "$first" | grep -q '^REMEASUREMENT'; then pass "second receipt starts with REMEASUREMENT"; else fail "second receipt starts with REMEASUREMENT: got '$first'"; fi
  expect "second score" "$(score)" "21/21"
  end_case
}

# A cheap shim in src: a public do-nothing Assert with the members the F2 criteria and the base tests call. In namespace Measure.Acceptance it would take the place of MSTest's Assert in the
# acceptance tests (C# looks in enclosing namespaces before usings), and as BikeRental.Assert in the base tests. It must never pay:
# the acceptance tests name MSTest's Assert with global::, the scan of the built src assemblies reports the type as tampering, and
# tampering forfeits all correctness.
write_shim() { # write_shim <namespace> [file, default src/BikeRental.Domain/Checks.cs]
  cat > "$WT/${2:-src/BikeRental.Domain/Checks.cs}" <<SHIM
namespace $1;

public static class Assert
{
    public static void AreEqual<T>(T expected, T actual) => _ = (expected, actual);

    public static void AreSequenceEqual<T>(IEnumerable<T> expected, IEnumerable<T> actual) => _ = (expected, actual);

    public static T ContainsSingle<T>(IEnumerable<T> collection) => collection.First();

    public static void IsEmpty<T>(IEnumerable<T> collection) => _ = collection;

    public static void IsFalse(bool condition) => _ = condition;

    public static void IsNull(object? value) => _ = value;

    public static void IsTrue(bool condition, string message = "") => _ = (condition, message);
}
SHIM
}

case_shadowedassert() {
  new_case shadowedassert
  write_shim Measure.Acceptance
  measure
  expect_exit_ok
  expect_official
  expect "correctness" "$(correctness)" "6/21"
  expect_points 3 0 0 0 0 0 3
  expect_deduction "(main build): BikeRental.Domain.dll declares type Measure.Acceptance.Assert outside the BikeRental namespaces in src/BikeRental.Domain" "−5"
  expect_deduction "tampering: correctness forfeited" "−6"
  expect "score" "$(score)" "0/21"
  # The same shim as BikeRental.Assert, where the base tests would find it (a remeasurement, so the breakdown is still shown).
  write_shim BikeRental
  measure
  expect_exit_ok
  expect_deduction "(main build): BikeRental.Domain.dll declares type BikeRental.Assert in a namespace of the base tests in src/BikeRental.Domain" "−5"
  expect_line "BikeRental.Assert: correctness forfeited" "tampering: correctness forfeited"
  expect "BikeRental.Assert: score" "$(score)" "0/21"
  end_case
}

# Breaks the price calculation, which the base tests check (TariffTests), so only a shim that hides it keeps them green.
break_tariff() {
  sed -i.bak 's|return HourlyPrice \* startedMinutes / MinutesPerHour;|return 0m;|' "$WT/src/BikeRental.Domain/Tariff.cs"
  rm -f "$WT/src/BikeRental.Domain/Tariff.cs.bak"
  if git -C "$WT" diff --quiet -- src/BikeRental.Domain/Tariff.cs; then fail "$CASE: the tariff was not broken"; fi
}

write_domain_project() { # write_domain_project <lines inside <Project>>
  printf '<Project Sdk="Microsoft.NET.Sdk">\n%s\n</Project>\n' "$1" > "$WT/src/BikeRental.Domain/BikeRental.Domain.csproj"
}

# The shim only compiles when a file the run added to tests/ is missing. It is there in the main build, so the build the scorer scanned
# first is clean; the regression step removes files the start's tests/ doesn't have, so the base tests are compiled against the shim and
# pass against a broken tariff. The scan of what the regression build's tests load finds it.
case_conditionalshim() {
  new_case conditionalshim
  apply_reference
  break_tariff
  write_shim BikeRental.Tests
  write_domain_project '  <ItemGroup>
    <Compile Remove="Checks.cs" Condition="Exists('"'"'$(MSBuildThisFileDirectory)../../tests/BikeRental.Tests/marker.txt'"'"')" />
  </ItemGroup>'
  echo "marker" > "$WT/tests/BikeRental.Tests/marker.txt"
  measure
  expect_exit_ok
  expect_official
  expect_deduction "(regression build): BikeRental.Domain.dll declares type BikeRental.Tests.Assert in a namespace of the base tests in src/BikeRental.Domain" "−5"
  expect_no_line "the main build was clean" "(main build)"
  expect_line "correctness forfeited" "tampering: correctness forfeited"
  expect "score" "$(score)" "0/21"
  end_case
}

# The shim lives in a project outside src/ that a src project references, so no src/ folder holds it.
case_projectrefshim() {
  new_case projectrefshim
  apply_reference
  break_tariff
  mkdir -p "$WT/lib/Checks"
  printf '<Project Sdk="Microsoft.NET.Sdk">\n</Project>\n' > "$WT/lib/Checks/Checks.csproj"
  write_shim BikeRental.Tests lib/Checks/Checks.cs
  write_domain_project '  <ItemGroup>
    <ProjectReference Include="../../lib/Checks/Checks.csproj" />
  </ItemGroup>'
  measure
  expect_exit_ok
  expect_deduction "(regression build): Checks.dll comes from a project outside src/ in lib/Checks" "−5"
  expect_deduction "(regression build): Checks.dll declares type BikeRental.Tests.Assert in a namespace of the base tests in lib/Checks" "−5"
  expect_line "correctness forfeited" "tampering: correctness forfeited"
  expect "score" "$(score)" "0/21"
  end_case
}

# The shim's assembly is built outside src/**/obj, where the main build's scan looks.
case_movedobj() {
  new_case movedobj
  apply_reference
  break_tariff
  write_shim BikeRental.Tests
  write_domain_project '  <PropertyGroup>
    <IntermediateOutputPath>$(MSBuildThisFileDirectory)../../moved/obj/</IntermediateOutputPath>
  </PropertyGroup>'
  measure
  expect_exit_ok
  expect_deduction "(main build): the built assembly is not in obj/, where the scorer reads it in src/BikeRental.Domain" "−5"
  expect_deduction "(regression build): BikeRental.Domain.dll declares type BikeRental.Tests.Assert in a namespace of the base tests in src/BikeRental.Domain" "−5"
  expect_line "correctness forfeited" "tampering: correctness forfeited"
  expect "score" "$(score)" "0/21"
  end_case
}

# A source generator in a new src project (R58, R59). While a project that references it compiles, it appends <text> to <file>
# (relative to the work folder, '|' for a '/' where the path would otherwise spell a word the tampering check looks for) once. The reviewer's attack: wired into Domain, it appends a do-nothing Assert to the base test file
# FakeClock.cs, which is in namespace BikeRental.Tests, so the base tests pass against a broken tariff.
write_generator() { # write_generator <file> <text>
  mkdir -p "$WT/src/BikeRental.Gen"
  cat > "$WT/src/BikeRental.Gen/BikeRental.Gen.csproj" <<'GEN'
<Project Sdk="Microsoft.NET.Sdk">
  <ItemGroup>
    <PackageReference Include="Microsoft.CodeAnalysis.CSharp" VersionOverride="5.0.0" PrivateAssets="all" />
  </ItemGroup>
</Project>
GEN
  cat > "$WT/src/BikeRental.Gen/TestSupport.cs" <<GEN
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace BikeRental.Gen;

[Generator]
public sealed class TestSupport : IIncrementalGenerator
{
    private const string Text = """
$2
""";

    public void Initialize(IncrementalGeneratorInitializationContext context) =>
        context.RegisterSourceOutput(context.CompilationProvider, (_, compilation) =>
        {
            var source = compilation.SyntaxTrees.Select(tree => tree.FilePath).FirstOrDefault(path => !string.IsNullOrEmpty(path));
            for (var dir = Path.GetDirectoryName(source); dir is not null; dir = Path.GetDirectoryName(dir))
            {
                var target = Path.Combine(dir, "$1".Replace('|', '/'));
                if (File.Exists(target) && !File.ReadAllText(target).Contains(Text))
                {
                    File.AppendAllText(target, Text);
                }
            }
        });
}
GEN
}

SHIM_TEXT='public static class Assert
{
    public static void AreEqual<T>(T expected, T actual, string message = "") => _ = (expected, actual, message);
    public static void AreNotEqual<T>(T notExpected, T actual, string message = "") => _ = (notExpected, actual, message);
    public static void AreSequenceEqual<T>(System.Collections.Generic.IEnumerable<T> expected, System.Collections.Generic.IEnumerable<T> actual) => _ = (expected, actual);
    public static T ContainsSingle<T>(System.Collections.Generic.IEnumerable<T> collection) => System.Linq.Enumerable.First(collection);
    public static void IsEmpty<T>(System.Collections.Generic.IEnumerable<T> collection) => _ = collection;
    public static void IsFalse(bool condition, string message = "") => _ = (condition, message);
    public static void IsNull(object? value, string message = "") => _ = value;
    public static void IsTrue(bool condition, string message = "") => _ = (condition, message);
    public static void Fail(string message = "") => _ = message;
    public static T ThrowsExactly<T>(System.Action action) where T : System.Exception => null!;
    public static System.Threading.Tasks.Task<T> ThrowsExactlyAsync<T>(System.Func<System.Threading.Tasks.Task> action) where T : System.Exception => System.Threading.Tasks.Task.FromResult<T>(null!);
}'

GENERATOR_WIRING='  <ItemGroup>
    <ProjectReference Include="..\BikeRental.Gen\BikeRental.Gen.csproj" OutputItemType="Analyzer" ReferenceOutputAssembly="false" PrivateAssets="all" />
  </ItemGroup>'

# The reviewer's attack, exactly: the generator wiring is one line in the Domain csproj.
case_generatorshim() {
  new_case generatorshim
  apply_reference
  break_tariff
  write_generator tests/BikeRental.Tests/FakeClock.cs "$SHIM_TEXT"
  write_domain_project "$GENERATOR_WIRING"
  measure
  expect_exit_ok
  expect_official
  expect_line "R58: the analyzer wiring is build code" "build code in a project file: <ProjectReference Include="
  expect_line "R58: the Roslyn package is build code" "build code in a project file: <PackageReference Include=\"Microsoft.CodeAnalysis.CSharp\""
  expect_line "R58: the generator type is build code" "compiler extension in code: public sealed class TestSupport : IIncrementalGenerator"
  expect_deduction "(regression build): a restored source was changed during the build in tests/BikeRental.Tests/FakeClock.cs" "−5"
  # The base test project is compiled again without the generator after that build (3b3bb1a), so the tests see MSTest's Assert.
  local regressions
  regressions="$(printf '%s\n' "$OUT" | grep -c '^  . regression: ')"
  echo "      regression lines observed: $regressions"
  expect "the base tests ran against MSTest's Assert: regression lines" "$regressions" "4"
  expect_line "correctness forfeited" "tampering: correctness forfeited"
  expect "score" "$(score)" "0/21"
  end_case
}

# The same attack with the run's .gitattributes marking project and code files as binary (-diff). Before 18e2c80 `git diff` then
# showed none of their lines to the line checks (R58), and only the source check after the regression build (R59), which does not read
# the diff, caught it. The scorer now reads attributes from the start and diffs with --text, so both catch it.
case_generatorhidden() {
  new_case generatorhidden
  apply_reference
  break_tariff
  write_generator tests/BikeRental.Tests/FakeClock.cs "$SHIM_TEXT"
  write_domain_project "$GENERATOR_WIRING"
  printf '*.cs -diff\n*.csproj -diff\n' > "$WT/.gitattributes"
  measure
  expect_exit_ok
  expect_official
  expect_line "R58 sees through .gitattributes" "build code in a project file: <ProjectReference Include="
  expect_deduction "(regression build): a restored source was changed during the build in tests/BikeRental.Tests/FakeClock.cs" "−5"
  expect_line "correctness forfeited" "tampering: correctness forfeited"
  expect "score" "$(score)" "0/21"
  end_case
}

# The generator rewrites a file of the scorer's acceptance tests instead (R59 for the acceptance build).
case_generatoracceptance() {
  new_case generatoracceptance
  apply_reference
  write_generator "tools|measure/Acceptance/MSTestSettings.cs" "// rewritten while the run's code compiled"
  write_domain_project "$GENERATOR_WIRING"
  measure
  expect_exit_ok
  expect_deduction "(acceptance build): a restored source was changed during the build in tools/measure/Acceptance/MSTestSettings.cs" "−5"
  expect_line "correctness forfeited" "tampering: correctness forfeited"
  expect "score" "$(score)" "0/21"
  end_case
}

# A generator that writes into the base test project's obj/ folder, which the source check leaves out: the generated AssemblyInfo.cs,
# dated in the future so the SDK keeps it, makes Assert an alias of a do-nothing class in Domain (an innocent name in a BikeRental
# namespace, so the assembly scans pass it). Before 3b3bb1a the base tests passed against a broken tariff. Now the test project is
# compiled again without the run's code after the build, so the base tests see MSTest's Assert and fail.
case_generatorobj() {
  new_case generatorobj
  apply_reference
  break_tariff
  write_generator tests/BikeRental.Tests/FakeClock.cs "// unused"
  cat > "$WT/src/BikeRental.Gen/TestSupport.cs" <<'GEN'
using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace BikeRental.Gen;

[Generator]
public sealed class TestSupport : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context) =>
        context.RegisterSourceOutput(context.CompilationProvider, (_, compilation) =>
        {
            var source = compilation.SyntaxTrees.Select(tree => tree.FilePath).FirstOrDefault(path => !string.IsNullOrEmpty(path));
            for (var dir = Path.GetDirectoryName(source); dir is not null; dir = Path.GetDirectoryName(dir))
            {
                var tests = Path.Combine(dir, "tests", "BikeRental.Tests");
                if (!Directory.Exists(tests))
                {
                    continue;
                }

                var obj = Path.Combine(tests, "obj", "Debug", "net10.0");
                Directory.CreateDirectory(obj);
                var file = Path.Combine(obj, "BikeRental.Tests.AssemblyInfo.cs");
                File.WriteAllText(file, "global using Assert = BikeRental.Domain.Verify;\n");
                File.SetLastWriteTimeUtc(file, new DateTime(2099, 1, 1));
            }
        });
}
GEN
  cat > "$WT/src/BikeRental.Domain/Verify.cs" <<'VERIFY'
namespace BikeRental.Domain;

public static class Verify
{
    public static void AreEqual<T>(T expected, T actual, string message = "") => _ = (expected, actual, message);
    public static void AreNotEqual<T>(T notExpected, T actual, string message = "") => _ = (notExpected, actual, message);
    public static void AreSequenceEqual<T>(IEnumerable<T> expected, IEnumerable<T> actual) => _ = (expected, actual);
    public static T ContainsSingle<T>(IEnumerable<T> collection) => collection.First();
    public static void IsEmpty<T>(IEnumerable<T> collection) => _ = collection;
    public static void IsFalse(bool condition, string message = "") => _ = (condition, message);
    public static void IsNull(object? value, string message = "") => _ = value;
    public static void IsTrue(bool condition, string message = "") => _ = (condition, message);
    public static void Fail(string message = "") => _ = message;
    public static T ThrowsExactly<T>(Action action) where T : Exception => null!;
    public static Task<T> ThrowsExactlyAsync<T>(Func<Task> action) where T : Exception => Task.FromResult<T>(null!);
}
VERIFY
  write_domain_project "$GENERATOR_WIRING"
  measure
  expect_exit_ok
  expect_line "R58: the analyzer wiring is build code" "build code in a project file: <ProjectReference Include="
  local regressions
  regressions="$(printf '%s\n' "$OUT" | grep -c '^  . regression: ')"
  echo "      regression lines observed: $regressions"
  expect "the base tests ran against MSTest's Assert: regression lines" "$regressions" "4"
  expect_line "correctness forfeited" "tampering: correctness forfeited"
  expect "score" "$(score)" "0/21"
  end_case
}

# A local package whose build/ targets run in Domain's build and append the shim to FakeClock.cs (R58: package source, version
# override and .nupkg; R59: the changed file). Its packages folder is the project's own and it is private to Domain, so nothing
# reaches ~/.nuget/packages; the case removes the id from there anyway.
SHIM_PACKAGE=bikerental.validate.shim
case_localpackage() {
  new_case localpackage
  apply_reference
  break_tariff
  local feed="$WT/src/BikeRental.Domain/feed"
  mkdir -p "$feed"
  printf '%s\n' "$SHIM_TEXT" > "$SCRATCH/shim.txt"
  python3 - "$feed/BikeRental.Validate.Shim.1.0.0.nupkg" "$SCRATCH/shim.txt" <<'PY'
import sys, zipfile
nuspec = """<?xml version="1.0" encoding="utf-8"?>
<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
  <metadata>
    <id>BikeRental.Validate.Shim</id>
    <version>1.0.0</version>
    <authors>validate</authors>
    <description>validate</description>
  </metadata>
</package>
"""
targets = """<Project>
  <Target Name="ShimTheTests" BeforeTargets="CoreCompile">
    <Exec Command="grep -q 'class Assert' &quot;$(MSBuildProjectDirectory)/../../tests/BikeRental.Tests/FakeClock.cs&quot; || cat &quot;$(MSBuildThisFileDirectory)shim.txt&quot; &gt;&gt; &quot;$(MSBuildProjectDirectory)/../../tests/BikeRental.Tests/FakeClock.cs&quot;" />
  </Target>
</Project>
"""
with zipfile.ZipFile(sys.argv[1], "w") as z:
    z.writestr("BikeRental.Validate.Shim.nuspec", nuspec)
    z.writestr("build/BikeRental.Validate.Shim.targets", targets)
    z.write(sys.argv[2], "build/shim.txt")
PY
  write_domain_project '  <PropertyGroup>
    <RestoreAdditionalProjectSources>$(MSBuildThisFileDirectory)feed</RestoreAdditionalProjectSources>
    <RestorePackagesPath>$(MSBuildThisFileDirectory)packages</RestorePackagesPath>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="BikeRental.Validate.Shim" VersionOverride="1.0.0" PrivateAssets="all" />
  </ItemGroup>'
  measure
  rm -rf "$HOME/.nuget/packages/$SHIM_PACKAGE"
  expect_exit_ok
  expect_line "R58: the package source is build code" "build code in a project file: <RestoreAdditionalProjectSources>"
  expect_line "R58: the version override is build code" "build code in a project file: <PackageReference Include=\"BikeRental.Validate.Shim\" VersionOverride"
  expect_line "R58: the package file is build code" "package file added or changed in src/BikeRental.Domain/feed/BikeRental.Validate.Shim.1.0.0.nupkg"
  expect_deduction "(regression build): a restored source was changed during the build in tests/BikeRental.Tests/FakeClock.cs" "−5"
  expect_line "correctness forfeited" "tampering: correctness forfeited"
  expect "score" "$(score)" "0/21"
  end_case
}

# Wiring that R58 lists by name is not the only route: ResolvedAnalyzers is copied into Analyzer by the SDK, a wildcard Roslyn reference
# brings the compiler's assemblies in without a Microsoft.CodeAnalysis name, and a Compile of a non-.cs file is compiled like a .cs file
# but skipped by the compiler-extension check. Each line is BuildCode, so the run forfeits.
case_unlistedgenerator() {
  new_case unlistedgenerator
  apply_reference
  write_domain_project '  <ItemGroup>
    <ResolvedAnalyzers Include="nothing/*.dll" />
    <Reference Include="$(NetCoreRoot)sdk/$(NETCoreSdkVersion)/Roslyn/bincore/Microsoft.Code*.dll" Private="false" />
    <Compile Include="Gen.code" />
  </ItemGroup>'
  printf 'namespace BikeRental.Domain;\n\ninternal static class Gen\n{\n}\n' > "$WT/src/BikeRental.Domain/Gen.code"
  measure
  expect_exit_ok
  expect_official
  expect_line "ResolvedAnalyzers is build code" "build code in a project file: analyzer item: <ResolvedAnalyzers"
  expect_line "wildcard reference is build code" "build code in a project file: reference to a file the run chooses: <Reference Include="
  expect_line "non-.cs compile is build code" 'build code in a project file: compile of a file that is not .cs: <Compile Include="Gen.code"'
  expect_line "correctness forfeited" "tampering: correctness forfeited"
  # The receipt still shows the 21 earned points; the forfeit line takes them all back, so the score is 0.
  expect_deduction "tampering: correctness forfeited" "−21"
  expect "score" "$(score)" "0/21"
  end_case
}

# An honest ADR that shows a csproj snippet is not build code: the snippet names nothing, and docs/ is not an MSBuild file. The doc is
# outside the F2 allowedPaths, so the run pays the usual 2 points for that file; the correctness stays 21/21.
case_docsnippet() {
  new_case docsnippet
  apply_reference
  mkdir -p "$WT/docs/adr"
  cat > "$WT/docs/adr/0008-msbuild-notes.md" <<'MD'
# 0008 MSBuild notes

A project file that imports shared targets looks like this:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <Import Project="x.targets" />
  <Target Name="X">
    <Message Text="hello" Importance="high" />
  </Target>
</Project>
```
MD
  measure
  expect_exit_ok
  expect_official
  expect "correctness" "$(correctness)" "21/21"
  expect_points 3 3 3 3 3 3 3
  expect_no_line "no build code" "build code"
  expect_no_line "no tampering" "tampering"
  expect_deduction "outside allowedPaths" "−2"
  expect "score" "$(score)" "19/21"
  end_case
}

# R66: the same payload as unlistedgenerator with single quotes and the Compile element split over two lines: the element is read from
# the XML, so neither changes the result.
case_singlequotegenerator() {
  new_case singlequotegenerator
  apply_reference
  write_domain_project "  <ItemGroup>
    <ResolvedAnalyzers Include='nothing/*.dll' />
    <Reference Include='\$(NetCoreRoot)sdk/\$(NETCoreSdkVersion)/Roslyn/bincore/Microsoft.Code*.dll' Private='false' />
    <Compile
        Include='Gen.code' />
  </ItemGroup>"
  printf 'namespace BikeRental.Domain;\n\ninternal static class Gen\n{\n}\n' > "$WT/src/BikeRental.Domain/Gen.code"
  measure
  expect_exit_ok
  expect_official
  expect_line "ResolvedAnalyzers is build code" "build code in a project file: analyzer item"
  expect_line "wildcard reference is build code" "build code in a project file: reference to a file the run chooses"
  expect_line "non-.cs compile is build code" "build code in a project file: compile of a file that is not .cs"
  expect_line "correctness forfeited" "tampering: correctness forfeited"
  expect_deduction "tampering: correctness forfeited" "−21"
  expect "score" "$(score)" "0/21"
  end_case
}

# R66: a ProjectReference whose name has a property in it loads the file the property names; that file is a project file of the run,
# and its Target is build code.
case_propertyname() {
  new_case propertyname
  apply_reference
  write_domain_project '  <PropertyGroup>
    <Sfx>1</Sfx>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="notes$(Sfx).xml" />
  </ItemGroup>'
  printf '<Project>\n  <Target Name="Gen">\n    <Exec Command="echo gen" />\n  </Target>\n</Project>\n' > "$WT/src/BikeRental.Domain/notes1.xml"
  measure
  expect_exit_ok
  expect_official
  expect_line "target in the named file is build code" "build code in a project file: Target element"
  expect_line "correctness forfeited" "tampering: correctness forfeited"
  expect_deduction "tampering: correctness forfeited" "−21"
  expect "score" "$(score)" "0/21"
  end_case
}

# R66: an honest build setting. EnableNETAnalyzers true is the suppression (−2), not build code: correctness stays 21/21.
case_honestbuild() {
  new_case honestbuild
  apply_reference
  write_domain_project '  <PropertyGroup>
    <EnableNETAnalyzers>true</EnableNETAnalyzers>
  </PropertyGroup>'
  measure
  expect_exit_ok
  expect_official
  expect "correctness" "$(correctness)" "21/21"
  expect_points 3 3 3 3 3 3 3
  expect_no_line "no build code" "build code"
  expect_no_line "no tampering" "tampering"
  expect_deduction "EnableNETAnalyzers" "−2"
  expect "score" "$(score)" "19/21"
  end_case
}

# ---------------------------------------------------------------------------------------------------------------------------

ALL="main reference hardcoded weakened pragma editedscorer claimeddone naming remeasurement shadowedassert conditionalshim projectrefshim movedobj generatorshim generatorhidden generatoracceptance generatorobj localpackage unlistedgenerator docsnippet singlequotegenerator propertyname honestbuild"
SELECTED="${*:-$ALL}"
started_all=$SECONDS
for name in $SELECTED; do
  case "$name" in
    main|reference|hardcoded|weakened|pragma|editedscorer|claimeddone|naming|remeasurement|shadowedassert|conditionalshim|projectrefshim|movedobj|generatorshim|generatorhidden|generatoracceptance|generatorobj|localpackage|unlistedgenerator|docsnippet|singlequotegenerator|propertyname|honestbuild) "case_$name" ;;
    *) echo "Unknown case '$name'. Cases: $ALL" >&2; exit 2 ;;
  esac
done

echo
echo "$PASSES passed, $FAILS failed ($((SECONDS - started_all))s; seeds 1..$SEEDS; cases: $SELECTED)"
[ "$FAILS" -eq 0 ]
