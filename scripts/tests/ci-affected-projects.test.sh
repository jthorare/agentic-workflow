#!/usr/bin/env bash
# scripts/ci/affected-projects.mjs on a scratch tree: which test projects a change reaches, when it is all of them, what is refused, and
# that scripts/ci/affected-tests.sh gives the same answer. Also solution-filter.sh and format-pr.sh, which take its answer in CI.
set -uo pipefail
. "$(dirname "${BASH_SOURCE[0]}")/../lib/test-grep.sh"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
CI="$ROOT/scripts/ci"
fails=0
ok()   { echo "PASS: $1"; }
fail() { echo "FAIL: $1"; fails=$((fails + 1)); }
is()   { if [ "$2" = "$3" ]; then ok "$1"; else fail "$1: got '$2', want '$3'"; fi; }
unset AW_CI_FULL_SOLUTION
W="$(mktemp -d)"; trap 'find "$W" -delete' EXIT
W="$(cd "$W" && pwd -P)"; R="$W/repo"
file() { mkdir -p "$(dirname "$R/$1")"; printf '%s\n' "${2:-x}" > "$R/$1"; }
proj() { file "$1/${1##*/}.csproj" "<Project>$2</Project>"; }
ref() { printf '<ProjectReference Include="%s" />' "$1"; }

proj src/Core ""
proj src/Mid "$(ref '..\Core\Core.csproj')"
proj src/Alone ""
proj src/Aw.Kernel ""
proj src/Redaction/Aw.Redaction ""
proj tests/A.Tests "$(ref '..\..\src\Mid\Mid.csproj')"
proj tests/Aw.Architecture.Tests ""
proj tests/Aw.Context.Tests "<!-- $(ref '../../src/Core/Core.csproj') -->"
# a reference over two lines with single quotes, in a file imported through two ways of writing its folder
file tests/Imports.Tests/Imports.Tests.csproj '<Project><Import Project="$(MSBuildThisFileDirectory)../shared/outer.txt" /></Project>'
file tests/shared/outer.txt '<Project><Import Project="inner/inner.txt" /></Project>'
file tests/shared/inner/inner.txt "<Project><ProjectReference
  Include='../../src/Alone/Alone.csproj' /></Project>"
proj tests/Links.Tests '<Compile Include="..\A.Tests\Shared\*.cs;../../config/one.json" /><None Include="../../docs/pre*" />'
# leaves the tree by text, and by a link
echo "<Project>$(ref '../../src/Core/Core.csproj')</Project>" > "$W/outside.props"
file tests/Escape.Tests/Escape.Tests.csproj '<!DOCTYPE p [<!ENTITY e SYSTEM "../../outside.props">]><Project>&e;<Import Project="../../../outside.props" /><Import Project="linked.props" /></Project>'
ln -s "$W/outside.props" "$R/tests/Escape.Tests/linked.props"
proj tests/A.Testing ""
ALL="tests/A.Tests tests/Aw.Architecture.Tests tests/Aw.Context.Tests tests/Escape.Tests tests/Imports.Tests tests/Links.Tests"
ARCH=tests/Aw.Architecture.Tests

of() { printf '%s\n' "$@" | node "$CI/affected-projects.mjs" --root "$R" --files - | tr '\n' ' ' | sed 's/ $//'; }
mode() { printf '%s\n' "$@" | node "$CI/affected-projects.mjs" --root "$R" --files - --json | jq -r .mode; }
is "a source change reaches through references, and the architecture tests read it" "$(of src/Core/a.cs)" "tests/A.Tests $ARCH"
is "a reference in a nested import counts" "$(of src/Alone/a.cs)" "$ARCH tests/Imports.Tests"
is "a test change is its own project alone" "$(of tests/A.Tests/a.cs)" "tests/A.Tests"
is "a linked folder counts" "$(of tests/A.Tests/Shared/a.cs)" "tests/A.Tests tests/Links.Tests"
is "so does a linked file after a semicolon" "$(of config/one.json)" "tests/Links.Tests"
is "and a name with a star" "$(of docs/prefix.md)" "tests/Links.Tests"
is "a map for agents compiles into nothing" "$(of src/Core/AGENTS.md src/AGENTS.md)" "tests/A.Tests $ARCH"
is "a file nothing reads reaches nothing" "$(of docs/a.md)" ""
is "a reference in a comment, an entity or a file outside the tree is none" "$(of src/Core/a.cs | grep -cE 'Context|Escape')" "0"
for f in Directory.Packages.props global.json nuget.config .editorconfig BannedSymbols.txt src/Mid/packages.lock.json scripts/dotnet-verify-packages.sh \
  binaries.lock deps.yaml AgenticWorkflow.slnx src/Aw.Analyzers/a.cs src/Aw.Kernel/a.cs src/Redaction/Aw.Redaction/a.cs src/x.props tests/x.props \
  tests/fixtures/a.json .github/workflows/ci.yml scripts/ci/a.sh src/Gone/a.cs; do
  [ "$(mode docs/a.md "$f")" = full ] && [ "$(of "$f")" = "$ALL" ] || fail "$f does not run every project"
done
ok "what every build depends on runs every project"
is "AW_CI_FULL_SOLUTION=1 runs every project" "$(AW_CI_FULL_SOLUTION=1 of docs/a.md)" "$ALL"
is "the sandbox projects are named" "$(echo src/Aw.Kernel/a.cs | node "$CI/affected-projects.mjs" --root "$R" --files - --json | jq -c .sandboxProjects)" '["tests/Aw.Context.Tests"]'
is "--graph-only leaves a lock file to its project" "$(echo src/Mid/packages.lock.json | node "$CI/affected-projects.mjs" --root "$R" --files - --graph-only | tr '\n' ' ')" "tests/A.Tests $ARCH "

# On the real tree: the tests load these templates at run time, so no project file names them.
is "a stock workflow template runs the tests that load it" \
  "$(echo templates/workflows/stock/main-health-watch-v1.yaml | node "$CI/affected-projects.mjs" --files - | tr '\n' ' ')" \
  "tests/Aw.Sindri.Engine.Tests tests/Aw.Sindri.Tests "

for bad in ../outside /etc/passwd src/../../x; do
  echo "$bad" | node "$CI/affected-projects.mjs" --root "$R" --files - > /dev/null 2>&1; is "the path $bad is refused" "$?" 1
done
node "$CI/affected-projects.mjs" --root "$R" > /dev/null 2>&1; is "no change named is a usage error" "$?" 2
node "$CI/affected-projects.mjs" --root "$R" --base 2> /dev/null; is "a flag without its value too" "$?" 2

# The shell callers get the same answer.
# shellcheck source=../ci/affected-tests.sh
. "$CI/affected-tests.sh"
TREE="$R"
for f in src/Core/a.cs src/Alone/a.cs tests/A.Tests/Shared/a.cs docs/a.md Directory.Build.props; do
  [ "$(echo "$f" | affected_from_files | tr '\n' ' ' | sed 's/ $//')" = "$(of "$f")" ] || fail "affected-tests.sh differs for $f"
done
ok "affected-tests.sh gives the same answer"

export GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_SYSTEM=/dev/null GIT_AUTHOR_NAME=t GIT_AUTHOR_EMAIL=t@example.invalid GIT_COMMITTER_NAME=t GIT_COMMITTER_EMAIL=t@example.invalid
file AgenticWorkflow.slnx '<Solution><Project Path="tests/A.Tests/A.Tests.csproj" /><Project Path="src/Core/Core.csproj" /></Solution>'
git init -q "$R"; git -C "$R" add -A; git -C "$R" commit -qm base; base="$(git -C "$R" rev-parse HEAD)"
file src/Core/moved.cs; git -C "$R" add -A; git -C "$R" commit -qm add; before="$(git -C "$R" rev-parse HEAD)"
git -C "$R" mv src/Core/moved.cs src/Alone/moved.cs; git -C "$R" commit -qm move
is "a move reaches the project it left" "$(node "$CI/affected-projects.mjs" --root "$R" --base "$before" | tr '\n' ' ')" "tests/A.Tests $ARCH tests/Imports.Tests "
node "$CI/affected-projects.mjs" --root "$R" --base nowhere > /dev/null 2>&1; is "an unknown base is no empty answer" "$?" 1

# solution-filter.sh
(cd "$R" && bash "$CI/solution-filter.sh" "$W/f.slnf" tests/A.Tests src/Core/ tests/A.Tests)
is "the filter names each project once" "$(jq -c .solution.projects "$W/f.slnf")" '["src/Core/Core.csproj","tests/A.Tests/A.Tests.csproj"]'
is "and its solution by its full path" "$(jq -r .solution.path "$W/f.slnf")" "$R/AgenticWorkflow.slnx"
(cd "$R" && bash "$CI/solution-filter.sh" "$W/f.slnf" tests/Links.Tests) 2> /dev/null; is "a project that isn't in the solution is refused" "$?" 2

# format-pr.sh, with a dotnet that writes down its call and the projects of its solution filter
mkdir -p "$W/bin"
cat > "$W/bin/dotnet" <<'STUB'
#!/bin/sh
case "$2" in */touched.slnf) projects="$(jq -r '.solution.projects | join(",")' "$2")"; shift 2; echo "format [$projects] $*" ;; *) echo "$*" ;; esac >> "$CALLS"
STUB
chmod +x "$W/bin/dotnet"
formatted() { : > "$W/calls"; (cd "$R" && PATH="$W/bin:$PATH" CALLS="$W/calls" AW_HEAVY=/nowhere bash "$CI/format-pr.sh" "$base" 2>&1); }
WHOLE="format AgenticWorkflow.slnx --verify-no-changes -v q"
sed -i.bak 's|</Solution>||' "$R/AgenticWorkflow.slnx"; echo '<Project Path="src/Alone/Alone.csproj" /></Solution>' >> "$R/AgenticWorkflow.slnx"; rm "$R/AgenticWorkflow.slnx.bak"
out="$(formatted)"; is "only the changed file's project is formatted" "$(cat "$W/calls")" "format [src/Alone/Alone.csproj] --no-restore --verify-no-changes --include src/Alone/moved.cs"
file src/Core/b.cs; file tests/ui-checks/loose.cs; file src/Outside/Outside.csproj; file src/Outside/o.cs; git -C "$R" add -A; git -C "$R" commit -qm more
out="$(formatted)"; is "several projects share one run, and one outside the solution has its own" "$(cat "$W/calls")" \
  "format [src/Alone/Alone.csproj,src/Core/Core.csproj] --no-restore --verify-no-changes --include src/Alone/moved.cs src/Core/b.cs
format src/Outside/Outside.csproj --verify-no-changes --include src/Outside/o.cs"
has -F 'not checked: tests/ui-checks/loose.cs' <<<"$out" && ok "a file in no project is named" || fail "$out"
AW_CI_FULL_SOLUTION=1 formatted > /dev/null; is "AW_CI_FULL_SOLUTION=1 formats the whole solution" "$(cat "$W/calls")" "$WHOLE"
kept="$base"; base=""; formatted > /dev/null; is "no base formats the whole solution" "$(cat "$W/calls")" "$WHOLE"; base="$kept"
file src/Core/.editorconfig; git -C "$R" add -A; git -C "$R" commit -qm rules
formatted > /dev/null; is "a change of the format rules formats the whole solution" "$(cat "$W/calls")" "$WHOLE"
(cd "$R" && bash "$CI/format-pr.sh" nowhere) > /dev/null 2>&1; is "a base that can't be read is an error" "$?" 2

[ "$fails" = 0 ] || { echo "$fails failed"; exit 1; }
echo "all passed"
