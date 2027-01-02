#!/usr/bin/env bash
# scripts/format-touched.sh (#3564, #2602, #2639): a real format check of the named .cs files. A fake `dotnet` on PATH
# mimics the real behavior (issue #3564 table): it checks a file only when its cwd is the repo root and --include is
# repo-relative; any other form prints "Formatted 0 of N files" and exits 0. So a script that passes the argument
# through (abs form, or a subdir cwd) reports a broken file as clean, and these cases go red.
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
SCRIPT="$ROOT/scripts/format-touched.sh"
TMP="$(cd "$(mktemp -d)" && pwd -P)"
trap 'rm -rf "$TMP"' EXIT

fails=0
ok() { echo "PASS: $1"; }
bad() { echo "FAIL: $1"; fails=$((fails + 1)); }

mkdir -p "$TMP/bin"
cat > "$TMP/bin/dotnet" <<'FAKE'
#!/usr/bin/env bash
echo "cwd=$(pwd -P) argv=$*" >> "$FAKE_LOG"
[ "${1:-}" = format ] || exit 0
shift
proj="$1"; shift
verify=0; incs=(); in_inc=0
for a in "$@"; do
  case "$a" in
    --verify-no-changes) verify=1; in_inc=0 ;;
    --include) in_inc=1 ;;
    -*) in_inc=0 ;;
    *) [ "$in_inc" = 1 ] && incs+=("$a") ;;
  esac
done
[ -n "${FAKE_ERRLINE:-}" ] && echo "$FAKE_ERRLINE"
checked=0; errs=0
for f in "${incs[@]}"; do
  case "$f" in /*) continue ;; esac
  [ "$(pwd -P)" = "$FAKE_REPO" ] || continue
  [ -f "$f" ] || continue
  checked=$((checked + 1))
  if [ "$verify" = 1 ] && grep -q '// BROKEN' "$f"; then
    echo "$FAKE_REPO/$f(1,1): error WHITESPACE: Fix whitespace formatting."
    errs=$((errs + 1))
  fi
done
echo "Formatted $checked of 5 files"
[ "$errs" = 0 ] || exit 2
[ -n "${FAKE_RC:-}" ] && exit "$FAKE_RC"
exit 0
FAKE
chmod +x "$TMP/bin/dotnet"

R="$TMP/repo"
mkdir -p "$R/A" "$R/B" "$R/C/Skip" "$R/D" "$R/sub"
git -C "$R" init -q
echo '<Project Sdk="Microsoft.NET.Sdk" />' > "$R/A/A.csproj"
echo '<Project Sdk="Microsoft.NET.Sdk" />' > "$R/B/B.csproj"
printf '<Project Sdk="Microsoft.NET.Sdk">\n  <ItemGroup><Compile Remove="Skip\\**" /></ItemGroup>\n</Project>\n' > "$R/C/C.csproj"
echo '<Project />' > "$R/D/D1.csproj"; echo '<Project />' > "$R/D/D2.csproj"
echo 'class Clean { }' > "$R/A/Clean.cs"
printf 'class Broken { }\n// BROKEN\n' > "$R/A/Broken.cs"
echo 'class Bar { }' > "$R/B/Bar.cs"
echo 'class S { }' > "$R/C/Skip/S.cs"
echo 'class C1 { }' > "$R/C/C1.cs"
echo 'class Loose { }' > "$R/Loose.cs"
echo 'class Two { }' > "$R/D/Two.cs"
echo hi > "$R/A/notes.txt"
LOG="$TMP/log"

# --- fixtures for #3665 ---
mkdir -p "$R/A/obj" "$R/A/x/y" "$R/E" "$R/F/P/Gen" "$R/K/P/Gen" "$R/G/sub" "$R/H/Skip" "$R/I/Skip" "$R/J" "$R/S p"
echo 'class Gen { }' > "$R/A/obj/Gen.cs"
echo 'class Deep { }' > "$R/A/x/y/Deep.cs"
printf '<Project Sdk="Microsoft.NET.Sdk">\n  <PropertyGroup><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup>\n  <ItemGroup><Compile Include="Listed.cs" /></ItemGroup>\n</Project>\n' > "$R/E/E.csproj"
echo 'class L { }' > "$R/E/Listed.cs"; echo 'class U { }' > "$R/E/Unlisted.cs"
printf '<Project>\n  <ItemGroup><Compile Remove="Gen/**" /></ItemGroup>\n</Project>\n' > "$R/F/Directory.Build.props"
echo '<Project Sdk="Microsoft.NET.Sdk" />' > "$R/F/P/P.csproj"
echo 'class G { }' > "$R/F/P/Gen/g.cs"
printf '<Project>\n  <ItemGroup><Compile Remove="P/Gen/**" /></ItemGroup>\n</Project>\n' > "$R/K/Directory.Build.props"
echo '<Project Sdk="Microsoft.NET.Sdk" />' > "$R/K/P/P.csproj"
echo 'class G { }' > "$R/K/P/Gen/g.cs"
printf '<Project Sdk="Microsoft.NET.Sdk">\n  <ItemGroup><Compile Remove="**/Gen.cs" /></ItemGroup>\n</Project>\n' > "$R/G/G.csproj"
echo 'class X { }' > "$R/G/Gen.cs"; echo 'class X { }' > "$R/G/sub/Gen.cs"; echo 'class X { }' > "$R/G/Other.cs"
printf '<Project Sdk="Microsoft.NET.Sdk">\n  <ItemGroup>\n    <Compile\n      Remove="Skip/**" />\n  </ItemGroup>\n</Project>\n' > "$R/H/H.csproj"
echo 'class X { }' > "$R/H/Skip/s.cs"
printf '<Project Sdk="Microsoft.NET.Sdk">\n  <ItemGroup><Compile Remove="$(MSBuildProjectDirectory)/Skip/**" /></ItemGroup>\n</Project>\n' > "$R/I/I.csproj"
echo 'class X { }' > "$R/I/Skip/s.cs"
printf '<Project Sdk="Microsoft.NET.Sdk">\n  <ItemGroup><Compile Remove="$(Foo)/Skip/**" /></ItemGroup>\n</Project>\n' > "$R/J/J.csproj"
echo 'class X { }' > "$R/J/Any.cs"
echo '<Project Sdk="Microsoft.NET.Sdk" />' > "$R/S p/S.csproj"
echo 'class Sp { }' > "$R/S p/F.cs"

# run <cwd> <args...>: sets out, rc
run() {
  local cwd="$1"; shift
  : > "$LOG"
  out="$(cd "$cwd" && PATH="$TMP/bin:$PATH" AW_HEAVY="$TMP/no-such-heavy" FAKE_LOG="$LOG" FAKE_REPO="$R" bash "$SCRIPT" "$@" 2>&1)"; rc=$?
}

# broken file, three forms
run "$TMP" "$R/A/Broken.cs"
{ [ "$rc" = 1 ] && grep -q 'Broken.cs(1,1): error' <<<"$out"; } && ok "broken file, absolute form: exit 1 with the error line" || bad "broken abs rc=$rc out=$out"
run "$R/sub" ../A/Broken.cs
{ [ "$rc" = 1 ] && grep -q 'Broken.cs(1,1): error' <<<"$out"; } && ok "broken file, cwd-relative form from a subdir: exit 1" || bad "broken cwd-rel rc=$rc out=$out"
run "$R/sub" A/Broken.cs
{ [ "$rc" = 1 ] && grep -q 'Broken.cs(1,1): error' <<<"$out"; } && ok "broken file, repo-relative form from a subdir: exit 1" || bad "broken repo-rel rc=$rc out=$out"
run "$R" A/Broken.cs
{ [ "$rc" = 1 ] && grep -q 'format A/A.csproj: 1 files checked, 1 errors' <<<"$out"; } && ok "summary line names the csproj, files and errors" || bad "summary rc=$rc out=$out"

# clean file, three forms
for form in "$TMP|$R/A/Clean.cs" "$R/sub|../A/Clean.cs" "$R/sub|A/Clean.cs"; do
  cwd="${form%%|*}"; arg="${form#*|}"
  run "$cwd" "$arg"
  if [ "$rc" = 0 ] && grep -qx "cwd=$R argv=format A/A.csproj --verify-no-changes --include A/Clean.cs" "$LOG" \
     && grep -q 'format A/A.csproj: 1 files checked, 0 errors' <<<"$out"; then
    ok "clean file ($arg from $(basename "$cwd")): exit 0, cwd is the repo root, include is repo-relative"
  else
    bad "clean $arg rc=$rc log=$(cat "$LOG") out=$out"
  fi
done

# two projects: one call each
run "$R" A/Clean.cs B/Bar.cs A/Broken.cs
n="$(grep -c 'argv=format' "$LOG")"
{ [ "$rc" = 1 ] && [ "$n" = 2 ] && grep -q 'format A/A.csproj .*--include A/Clean.cs A/Broken.cs' "$LOG" \
  && grep -q 'format B/B.csproj .*--include B/Bar.cs' "$LOG"; } && ok "two projects: one dotnet call per csproj, files grouped" || bad "grouping rc=$rc n=$n log=$(cat "$LOG")"

# not checked
run "$R" C/Skip/S.cs
{ [ "$rc" = 1 ] && grep -q 'not checked: C/Skip/S.cs' <<<"$out"; } && ok "file under a Compile Remove: exit 1 not checked" || bad "compile remove rc=$rc out=$out"
run "$R" C/C1.cs
[ "$rc" = 0 ] && ok "file in a project with Compile Remove, not matched: checked" || bad "C1 rc=$rc out=$out"
run "$R" Loose.cs
{ [ "$rc" = 2 ] && grep -q 'Loose.cs' <<<"$out"; } && ok "file outside any project: exit 2 naming it" || bad "loose rc=$rc out=$out"
run "$R" D/Two.cs
{ [ "$rc" = 2 ] && grep -q 'Two.cs' <<<"$out"; } && ok "dir with two csproj: exit 2 naming the file" || bad "two csproj rc=$rc out=$out"

# usage
run "$R" A/Missing.cs
{ [ "$rc" = 2 ] && grep -q 'Missing.cs' <<<"$out"; } && ok "missing file: exit 2 naming it" || bad "missing rc=$rc out=$out"
run "$R" A/notes.txt
{ [ "$rc" = 2 ] && grep -q 'notes.txt' <<<"$out"; } && ok "non-.cs file: exit 2" || bad "txt rc=$rc out=$out"
echo 'class Out { }' > "$TMP/Outside.cs"
run "$TMP" "$TMP/Outside.cs"
{ [ "$rc" = 2 ] && grep -q 'Outside.cs' <<<"$out"; } && ok "file outside a git repo: exit 2" || bad "outside rc=$rc out=$out"
run "$R"
[ "$rc" = 2 ] && ok "no arguments: exit 2" || bad "no args rc=$rc"

# an error line with exit 0
: > "$LOG"
out="$(cd "$R" && PATH="$TMP/bin:$PATH" AW_HEAVY="$TMP/none" FAKE_LOG="$LOG" FAKE_REPO="$R" FAKE_ERRLINE='A/Clean.cs(2,1): error IMPORTS: Fix imports ordering.' bash "$SCRIPT" A/Clean.cs 2>&1)"; rc=$?
{ [ "$rc" = 1 ] && grep -q '1 errors' <<<"$out"; } && ok "dotnet exit 0 with an ' error ' line: exit 1" || bad "error line rc=$rc out=$out"

# --fix: no --verify-no-changes
run "$R" --fix A/Broken.cs
{ [ "$rc" = 0 ] && grep -q 'argv=format A/A.csproj --include A/Broken.cs' "$LOG" && ! grep -q verify-no-changes "$LOG"; } && ok "--fix runs without --verify-no-changes" || bad "fix rc=$rc log=$(cat "$LOG")"

# AW_HEAVY used when the file exists
cat > "$TMP/heavy" <<'H'
#!/usr/bin/env bash
echo "heavy $*" >> "$FAKE_LOG"
shift; exec "$@"
H
chmod +x "$TMP/heavy"
: > "$LOG"
out="$(cd "$R" && PATH="$TMP/bin:$PATH" AW_HEAVY="$TMP/heavy" FAKE_LOG="$LOG" FAKE_REPO="$R" bash "$SCRIPT" A/Clean.cs 2>&1)"; rc=$?
{ [ "$rc" = 0 ] && grep -q '^heavy --light dotnet format A/A.csproj' "$LOG"; } && ok "AW_HEAVY present: runs through heavy --light" || bad "heavy rc=$rc log=$(cat "$LOG")"

# --- #3665: the cases the header names ---
run "$R" A/obj/Gen.cs
{ [ "$rc" = 1 ] && grep -q 'not checked: A/obj/Gen.cs' <<< "$out"; } && ok "file under obj/: not checked" || bad "obj rc=$rc out=$out"
run "$R" E/Listed.cs
[ "$rc" = 0 ] && ok "default items off, a matching Compile Include: checked" || bad "listed rc=$rc out=$out"
run "$R" E/Unlisted.cs
{ [ "$rc" = 1 ] && grep -q 'not checked: E/Unlisted.cs' <<< "$out"; } && ok "default items off, no matching Include: not checked" || bad "unlisted rc=$rc out=$out"
run "$R" F/P/Gen/g.cs
[ "$rc" = 0 ] && ok "props Remove is relative to the props dir (Gen/** does not match P/Gen): checked" || bad "props-relative rc=$rc out=$out"
run "$R" K/P/Gen/g.cs
{ [ "$rc" = 1 ] && grep -q 'not checked: K/P/Gen/g.cs' <<< "$out"; } && ok "props-level Remove (P/Gen/** from the props dir): not checked" || bad "props remove rc=$rc out=$out"
: > "$LOG"
out="$(cd "$R" && PATH="$TMP/bin:$PATH" AW_HEAVY="$TMP/none" FAKE_LOG="$LOG" FAKE_REPO="$R" FAKE_RC=3 bash "$SCRIPT" A/Clean.cs 2>&1)"; rc=$?
{ [ "$rc" = 1 ] && grep -q 'format A/A.csproj: 1 files checked, 0 errors' <<< "$out"; } && ok "dotnet exits 3 with no ' error ' line: exit 1" || bad "nonzero rc=$rc out=$out"
run "$R" A/Broken.cs B/Bar.cs
{ [ "$rc" = 1 ] && grep -q 'format A/A.csproj: 1 files checked, 1 errors' <<< "$out" && grep -q 'format B/B.csproj: 1 files checked, 0 errors' <<< "$out"; } \
  && ok "a failing group does not stop the next one" || bad "failing then clean rc=$rc out=$out"
run "$R" A/x/y/Deep.cs
{ [ "$rc" = 0 ] && grep -q 'argv=format A/A.csproj --verify-no-changes --include A/x/y/Deep.cs' "$LOG"; } && ok "file two dirs below its csproj: checked" || bad "deep rc=$rc log=$(cat "$LOG")"
run "$R" "S p/F.cs"
{ [ "$rc" = 0 ] && grep -qF 'format S p/S.csproj --verify-no-changes --include S p/F.cs' "$LOG" && grep -qF 'format S p/S.csproj: 1 files checked, 0 errors' <<< "$out"; } \
  && ok "a csproj path with a space is one csproj" || bad "space rc=$rc log=$(cat "$LOG") out=$out"
run "$R" G/Gen.cs
{ [ "$rc" = 1 ] && grep -q 'not checked: G/Gen.cs' <<< "$out"; } && ok "**/Gen.cs matches zero dirs (file at the csproj root)" || bad "zero dirs rc=$rc out=$out"
run "$R" G/sub/Gen.cs
{ [ "$rc" = 1 ] && grep -q 'not checked: G/sub/Gen.cs' <<< "$out"; } && ok "**/Gen.cs matches one dir" || bad "one dir rc=$rc out=$out"
run "$R" G/Other.cs
[ "$rc" = 0 ] && ok "**/Gen.cs leaves Other.cs checked" || bad "other rc=$rc out=$out"
run "$R" H/Skip/s.cs
{ [ "$rc" = 1 ] && grep -q 'not checked: H/Skip/s.cs' <<< "$out"; } && ok "a Compile item split over several lines is read" || bad "multi-line rc=$rc out=$out"
run "$R" I/Skip/s.cs
{ [ "$rc" = 1 ] && grep -q 'not checked: I/Skip/s.cs' <<< "$out"; } && ok "\$(MSBuildProjectDirectory)/ in a pattern is read" || bad "projdir var rc=$rc out=$out"
run "$R" J/Any.cs
{ [ "$rc" = 1 ] && grep -q 'not checked: J/Any.cs (.*\$(Foo)' <<< "$out"; } && ok "an unknown \$(Var) in a pattern: not checked, says so" || bad "unknown var rc=$rc out=$out"

# --- #3711: ../ in a Remove pattern, and EnableDefaultCompileItems set in Directory.Build.props ---
mkdir -p "$R/L/App/Gen" "$R/N/P" "$R/O/P"
printf '<Project Sdk="Microsoft.NET.Sdk">\n  <ItemGroup><Compile Remove="../App/Gen/**" /></ItemGroup>\n</Project>\n' > "$R/L/App/App.csproj"
echo 'class Y { }' > "$R/L/App/Gen/Y.cs"
printf '<Project>\n  <PropertyGroup><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup>\n</Project>\n' > "$R/N/Directory.Build.props"
cp "$R/N/Directory.Build.props" "$R/O/Directory.Build.props"
echo '<Project Sdk="Microsoft.NET.Sdk" />' > "$R/N/P/P.csproj"
printf '<Project Sdk="Microsoft.NET.Sdk">\n  <PropertyGroup><EnableDefaultCompileItems>true</EnableDefaultCompileItems></PropertyGroup>\n</Project>\n' > "$R/O/P/P.csproj"
echo 'class Z { }' > "$R/N/P/Z.cs"; echo 'class Z { }' > "$R/O/P/Z.cs"
# Row 1 uses the fallback shape: a file outside the csproj's dir has no csproj of its own (the lookup walks up from the file),
# so the ../ pattern is exercised with a file inside the project through a pattern that leaves and re-enters its dir.
run "$R" L/App/Gen/Y.cs
{ [ "$rc" = 1 ] && grep -qF 'not checked: L/App/Gen/Y.cs (matches <Compile Remove="../App/Gen/**">' <<< "$out"; } \
  && ok "#3711 a ../ Compile Remove pattern is folded: not checked" || bad "#3711 ../ remove rc=$rc out=$out"
run "$R" N/P/Z.cs
{ [ "$rc" = 1 ] && grep -qF 'not checked: N/P/Z.cs (EnableDefaultCompileItems is false and no <Compile Include> matches)' <<< "$out"; } \
  && ok "#3711 EnableDefaultCompileItems=false in Directory.Build.props: not checked" || bad "#3711 props false rc=$rc out=$out"
run "$R" O/P/Z.cs
[ "$rc" = 0 ] && ok "#3711 control: csproj sets EnableDefaultCompileItems back to true: checked" || bad "#3711 props true control rc=$rc out=$out"

# --- a file that its own project removes and another project links ---
mkdir -p "$R/Q/Host/Samples" "$R/Q/Tests"
printf '<Project Sdk="Microsoft.NET.Sdk">\n  <ItemGroup><Compile Remove="Samples/**" /></ItemGroup>\n</Project>\n' > "$R/Q/Host/Host.csproj"
printf '<Project Sdk="Microsoft.NET.Sdk">\n  <ItemGroup>\n    <Compile Include="../Host/Samples/*.cs"\n             Exclude="../Host/Samples/Start.cs" LinkBase="S" />\n  </ItemGroup>\n</Project>\n' > "$R/Q/Tests/Tests.csproj"
echo 'class One { }' > "$R/Q/Host/Samples/One.cs"; printf 'class Two { }\n// BROKEN\n' > "$R/Q/Host/Samples/Two.cs"; echo 'class Start { }' > "$R/Q/Host/Samples/Start.cs"
run "$R" Q/Host/Samples/One.cs
{ [ "$rc" = 0 ] && grep -q 'argv=format Q/Tests/Tests.csproj .*--include Q/Host/Samples/One.cs' "$LOG"; } \
  && ok "a removed file that another project links: checked there" || bad "linked rc=$rc out=$out log=$(cat "$LOG")"
run "$R" Q/Host/Samples/Two.cs
{ [ "$rc" = 1 ] && grep -q 'Two.cs(1,1): error' <<< "$out"; } && ok "a broken linked file: exit 1 with the error line" || bad "linked broken rc=$rc out=$out"
run "$R" Q/Host/Samples/Start.cs
{ [ "$rc" = 1 ] && grep -q 'not checked: Q/Host/Samples/Start.cs (matches <Compile Remove' <<< "$out"; } \
  && ok "a file that the link excludes: not checked" || bad "linked exclude rc=$rc out=$out"

[ "$fails" = 0 ] && echo "all passed" || { echo "$fails failed"; exit 1; }
