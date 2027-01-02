#!/usr/bin/env bash
# Tests for scripts/install-cs.sh (cutover spec §7.1) on a fake `dotnet` and a miniature git repo, in a guarded temp dir:
# AW_STATE_DIR, CLAUDE_LOCAL_BIN and TMPDIR all live under it, HOME is never changed and nothing real is read or written
# (no temp HOME: a real dotnet under one leaks a NuGet cache; the fake dotnet needs none). Covers: dry run writes nothing;
# --publish builds the eight binaries into bin/cs/<stamp>/ and touches neither `current` nor the wrappers; a second run is
# current and does not publish; the verify step runs each binary in a scratch AW_STATE_DIR; a failed publish and a build that
# does not answer leave nothing behind; --link needs a build for this source, switches `current`, writes the six wrappers over
# an existing TS wrapper, and the sindri wrapper exports the three binary paths (AW_UI_EVIDENCE_BIN among them) as resolved
# paths; a non-git tree fails; pruning keeps the newest two, `current`, the build a running serve executes and one a live session wrap runs from; --rebuild of that build is declined.
# Run: bash scripts/tests/install-cs.test.sh
set -uo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
. "$DIR/lib/test-portable.sh"   # timeout for macOS (the staged-scripts rows)
fail=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}
has() { # has <name> <text> <fixed string>
  # No `printf | grep -q`: under pipefail grep's early exit kills printf with SIGPIPE and a present needle reads as missing (#3551).
  case "$2" in *"$3"*) echo "ok - $1" ;; *) echo "not ok - $1"; echo "  missing: $3"; echo "  in: $2"; fail=1 ;; esac
}
# #3551: `has` was `printf | grep -q` under pipefail. printf writes one line per write(), and grep -q exits at the first match, so
# a later write hit a closed pipe, printf died of SIGPIPE and pipefail made `has` say "missing" for text that was there. It fired when
# the box was slow enough for grep to exit between two writes. 100 KB of lines after the needle makes it happen every time.
needle_first="$(printf 'AW_SINDRI_STOP_OK=1: going on\n'; head -c 100000 /dev/zero | tr '\0' x | fold -w 80)"
has "has finds a needle on the first line of a 100 KB output" "$needle_first" "AW_SINDRI_STOP_OK=1: going on"
WORK="$(cd "$(mktemp -d)" && pwd -P)"
serve_pid=""
cleanup() { if [ -n "$serve_pid" ]; then kill "$serve_pid" 2> /dev/null; fi; find "$WORK" -delete 2> /dev/null; }   # by recorded pid only
trap cleanup EXIT

export AW_STATE_DIR="$WORK/state" CLAUDE_LOCAL_BIN="$WORK/localbin" TMPDIR="$WORK/tmp" AW_CS_SKIP_DOWNLOADS=1
export DOTNET_ROOT="$WORK/dotnet-root" AW_SINDRI_HOME="$WORK/sindri-home"
export AW_SINDRI_APP_DIR="$WORK/apps" XDG_DATA_HOME="$WORK/xdg-data" AW_CS_SKIP_DESKTOP_REGISTER=1
unset AW_SINDRI_JUDGE AW_PACKETS_BIN AW_UI_EVIDENCE_BIN AW_JUDGE_PROVIDERS
mkdir -p "$TMPDIR" "$CLAUDE_LOCAL_BIN" "$WORK/fakebin" "$DOTNET_ROOT"
export FAKE_SDK="10.0.100" FAKE_LOG="$WORK/publishes.log" FAKE_CALLS="$WORK/calls.log" FAKE_BIN="$WORK/fake-bin.sh"
: > "$FAKE_LOG"; : > "$FAKE_LOG.args"; : > "$FAKE_CALLS"

# What every published fake binary does (the generated stubs set FAKE_NAME, FAKE_REV and FAKE_SELF, then run this).
cat > "$FAKE_BIN" <<'FB'
#!/usr/bin/env bash
echo "$FAKE_NAME state=${AW_STATE_DIR:-} args=$*" >> "$FAKE_CALLS"
case "$FAKE_NAME" in
  sindri)
    case "${1:-}" in
      help) echo "usage: sindri <verb>" ;;
      mcp) echo "usage: sindri mcp register" ;;
      agents) if [ -n "${FAKE_OPEN_RUNS:-}" ]; then echo '{"sessions":[{"ref":"claude/abc","state":"running","launch":{"instance":"ITM-1/line/3/scoping.1","state":"challenge","attempt":1}}]}'; else echo '{"sessions":[]}'; fi ;;
      profile) echo "${FAKE_PROFILE_OUT:-}"; exit "${FAKE_PROFILE_RC:-0}" ;;
      env) echo "judge=$AW_SINDRI_JUDGE packets=$AW_PACKETS_BIN evidence=$AW_UI_EVIDENCE_BIN dir=$(cd "$(dirname "$FAKE_SELF")" && pwd -P) droot=$DOTNET_ROOT" ;;
    esac ;;
  judge) echo "judge health ok" ;;
  ui-evidence)
    if [ "${1:-}" = version ]; then echo "ui-evidence ${FAKE_BAD_VERSION:+bad}${FAKE_BAD_VERSION:-$FAKE_REV}"
    elif [ "${1:-}" = install-browser ]; then echo "browser" >> "$FAKE_CALLS"; fi ;;
  *) echo "usage: $FAKE_NAME"; exit 2 ;;
esac
FB

# The fake dotnet: --list-sdks names the pinned SDK; `publish` writes the binary its project names, and logs the call.
cat > "$WORK/fakebin/dotnet" <<'FD'
#!/usr/bin/env bash
case "${1:-}" in
  --list-sdks) echo "$FAKE_SDK [$DOTNET_ROOT/sdk]"; exit 0 ;;
  publish) ;;
  pack)
    # pack <project> ... -p:Version=V -o OUT: writes OUT/Aw.Sindri.Toolkit.V.nupkg (FAKE_PACK_FAIL=1 fails), and logs the call
    shift 2; out="" ver=""
    while [ $# -gt 0 ]; do case "$1" in -o) out="$2"; shift ;; -p:Version=*) ver="${1#*=}" ;; esac; shift; done
    an=no; [ -f src/Aw.Analyzers/Aw.Analyzers.csproj ] && an=yes
    # lock=: whether an install-cs publish lock is held while the pack runs (another run's reclaim removes sdk-tree.* under it)
    lk=no; [ -s "$AW_STATE_DIR/bin/cs/.lock/pid" ] && lk=yes
    echo "pack version=$ver analyzers=$an lock=$lk" >> "$FAKE_LOG"
    [ -z "${FAKE_PACK_FAIL:-}" ] || { echo "boom packing" >&2; exit 1; }
    mkdir -p "$out"; : > "$out/Aw.Sindri.Toolkit.$ver.nupkg"; exit 0 ;;
  *) exit 0 ;;
esac
proj="$2"; shift 2
argv="$*"
out="" rev=""
while [ $# -gt 0 ]; do
  case "$1" in
    -o) out="$2"; shift ;;
    -p:SourceRevisionId=*) rev="${1#*=}" ;;
  esac
  shift
done
case "$proj" in
  *Aw.Sindri.Cli*) name=sindri ;; *Aw.Sindri.Host*) name=sindri-server ;; *Ui.Desktop*) name=sindri-ui ;; *Aw.Judge.Host*) name=judge ;;
  *Aw.Packets.App*) name=aw-packets ;; *Aw.BugFix.Host*) name=bugfix-state ;; *Aw.Evidence.Host*) name=ui-evidence ;;
  *Aw.Hooks.Host*) name=aw-hook ;; *Aw.Readiness.App*) name=aw-readiness ;; *Aw.Sindri.CodeRunner*) name=sindri-code-runner ;; *) exit 3 ;;
esac
echo "$name rev=$rev" >> "$FAKE_LOG"
echo "$name $argv" >> "$FAKE_LOG.args"
[ "${FAKE_FAIL:-}" != "$name" ] || { echo "boom publishing $name" >&2; exit 1; }
# FAKE_SLOW_SECS: each publish takes this long, so a holder keeps its lock while a test moves another run.
[ -z "${FAKE_SLOW_SECS:-}" ] || sleep "$FAKE_SLOW_SECS"
# FAKE_ENOSPC=<binary>: ilc ran out of disk writing that binary's object file.
[ "${FAKE_ENOSPC:-}" != "$name" ] || { echo "EXEC : error : No space left on device : '/tmp/${name}.o'" >&2; exit 1; }
# FAKE_TRACK_DISK=1: the previous publish left artifacts/bin and a NativeAOT .o in this tree. The real
# script has to remove both before the next `dotnet publish`, or this one refuses.
if [ -n "${FAKE_TRACK_DISK:-}" ]; then
  earlier=""
  [ -e artifacts/bin/from-earlier-publish ] && earlier=bin
  [ -z "$earlier" ] && earlier="$(find artifacts -name '*.o' 2> /dev/null | head -1)"
  [ -z "$earlier" ] || { echo "earlier publish left its bin or object file ($earlier)" >&2; exit 1; }
  mkdir -p artifacts/bin artifacts/obj/native
  : > artifacts/bin/from-earlier-publish
  : > artifacts/obj/native/sindri-ui.o
fi
mkdir -p "$out"
printf '#!/usr/bin/env bash\nFAKE_SELF="$0" FAKE_NAME=%s FAKE_REV=%s FAKE_CALLS="%s" FAKE_BAD_VERSION="%s" exec bash "%s" "$@"\n' "$name" "$rev" "$FAKE_CALLS" "${FAKE_BAD_VERSION:-}" "$FAKE_BIN" > "$out/$name"
chmod +x "$out/$name"
[ "$name" != judge ] || : > "$out/libe_sqlite3.so"
# Microsoft.Playwright puts its driver (node + the playwright package) in a dot folder beside the binary.
[ "$name" != ui-evidence ] || { mkdir -p "$out/.playwright/package"; echo driver > "$out/.playwright/package/cli.js"; }
# The staged libSkiaSharp.so: sindri-ui's build needs fontconfig, judge's NoDependencies build does not (FAKE_NOFONT=1: sindri-ui's lacks it too).
case "$name" in
  sindri-ui) if [ -n "${FAKE_NOFONT:-}" ]; then echo "NEEDED libc.so.6" > "$out/libSkiaSharp.so"; else printf 'NEEDED libfontconfig.so.1\nNEEDED libc.so.6\n' > "$out/libSkiaSharp.so"; fi ;;
  judge) echo "NEEDED libc.so.6" > "$out/libSkiaSharp.so" ;;
esac
FD
chmod +x "$WORK/fakebin/dotnet"
# A fake readelf: `readelf -d <file>` lists a NEEDED entry for each "NEEDED <lib>" line of the fake .so (no compiler needed for a real ELF).
cat > "$WORK/fakebin/readelf" <<'FR'
#!/usr/bin/env bash
sed -n 's/^NEEDED \(.*\)$/ 0x0000000000000001 (NEEDED)             Shared library: [\1]/p' "${2:?}"
FR
chmod +x "$WORK/fakebin/readelf"
export PATH="$WORK/fakebin:$PATH"

# A miniature checkout: the script, its inputs list, a pinned SDK, some sources.
REPO="$WORK/repo"
mkdir -p "$REPO/scripts/lib" "$REPO/skills/formal-verify/scripts" "$REPO/src/Sindri/Aw.Sindri.Host" "$REPO/src/Judge"
cp "$DIR/install-cs.sh" "$REPO/scripts/"
cp "$DIR/lib/sindri-build-inputs.sh" "$DIR/lib/sindri-open-runs.sh" "$DIR/lib/install-desktop-app.sh" "$REPO/scripts/lib/"
printf '#!/usr/bin/env bash\n[ "${1:-}" = --expensive ] && shift\nexec "$@"\n' > "$REPO/scripts/heavy.sh"; chmod +x "$REPO/scripts/heavy.sh"
printf '#!/bin/sh\necho "reserve-stub $*"\n' > "$REPO/scripts/meta-gate-reserve.sh"; chmod +x "$REPO/scripts/meta-gate-reserve.sh"
printf '#!/usr/bin/env python3\nprint("evolution")\n' > "$REPO/scripts/aw-evolution.py"
mkdir -p "$REPO/scripts/evolution"
cp "$REPO/scripts/aw-evolution.py" "$REPO/scripts/evolution/aw-evo-handoff.py"
printf '#!/bin/sh\necho "pr-watch-stub $*"\n' > "$REPO/scripts/aw-pr-watch.sh"; chmod +x "$REPO/scripts/aw-pr-watch.sh"
printf '#!/bin/sh\necho "aw-commands-stub $*"\n' > "$REPO/scripts/aw-commands.sh"; chmod +x "$REPO/scripts/aw-commands.sh"
mkdir -p "$REPO/config"; echo '{"version":1,"entries":[]}' > "$REPO/config/commands.toolkit.json"
printf '#!/bin/sh\necho "aw-run-stub $*"\n' > "$REPO/scripts/aw-run.sh"; chmod +x "$REPO/scripts/aw-run.sh"
printf '{"sdk":{"version":"%s"}}\n' "$FAKE_SDK" > "$REPO/global.json"
echo a > "$REPO/src/Sindri/Aw.Sindri.Host/a.cs"; echo b > "$REPO/src/Judge/b.cs"
# A small reference graph that mirrors the real one where it matters (#3041): sindri, judge and aw-packets reference the shared
# Aw.Kernel project; sindri, sindri-server and sindri-ui reach it only through Aw.Sindri.Core (a transitive reference); the other four reference nothing.
# The Include paths are relative to the csproj and mix / and \, as the real ones do.
proj() { # proj <dir> [<reference as written>]...
  local d="$1" n r; n="$(basename "$d")"; shift
  mkdir -p "$REPO/$d"
  { echo '<Project Sdk="Microsoft.NET.Sdk">'; echo '  <ItemGroup>'
    for r in "$@"; do printf '    <ProjectReference Include="%s" />\n' "$r"; done
    echo '  </ItemGroup>'; echo '</Project>'; } > "$REPO/$d/$n.csproj"
}
proj src/Aw.Kernel
proj src/Sindri/Aw.Sindri.Core '..\..\Aw.Kernel\Aw.Kernel.csproj'
proj src/Sindri/Aw.Sindri.Host '../Aw.Sindri.Core/Aw.Sindri.Core.csproj'
proj src/Sindri/Aw.Sindri.Cli '../Aw.Sindri.Core/Aw.Sindri.Core.csproj'
proj src/Sindri/Aw.Sindri.Ui.Desktop '..\Aw.Sindri.Core\Aw.Sindri.Core.csproj'
proj src/Hooks/Aw.Hooks.Host '../../Aw.Kernel/Aw.Kernel.csproj'
proj src/Sindri/Aw.Sindri.CodeRunner
proj src/Judge/Aw.Judge.Host '..\..\Aw.Kernel\Aw.Kernel.csproj'
proj src/Packets/Aw.Packets.App '../../Aw.Kernel/Aw.Kernel.csproj'
proj src/BugFix/Aw.BugFix.Host
proj src/Evidence/Aw.Evidence.Host
proj src/Readiness/Aw.Readiness.App
echo '<Project />' > "$REPO/Directory.Build.props"
g() { git -C "$REPO" -c user.name=t -c user.email=t@example.invalid "$@"; }
ccommit() { g commit -q "$@" > /dev/null 2>&1; }
g init -q -b main && g add -A && g commit -q -m base
INSTALL="$REPO/scripts/install-cs.sh"
B="$AW_STATE_DIR/bin/cs"
stamps() { find "$B" -mindepth 1 -maxdepth 1 -type d ! -name '.*' -exec basename {} \; | sort | tr '\n' ' '; }
# change a root build file (uncommitted: the stamp changes, the tree is "-dirty", and every binary's inputs change, so all ten publish)
bump() { echo "$1" >> "$REPO/Directory.Build.props"; }
# give the named builds distinct old mtimes, oldest first, so "newest two" is deterministic
age() { local m=1 d; for d in "$@"; do touch -t "20200101$(printf '%02d' "$m")00" "$B/$d"; m=$((m + 1)); done; }
others() { stamps | tr ' ' '\n' | grep . | grep -vxF -f <(printf '%s\n' "$@") || true; }

# --- usage and dry run ---
bash "$INSTALL" --bogus > /dev/null 2>&1; check "an unknown flag is exit 2" "$?" "2"
bash "$INSTALL" --publish --link > /dev/null 2>&1; check "--publish with --link is exit 2" "$?" "2"
out="$(bash "$INSTALL" --dry-run 2>&1)"; rc=$?
check "dry run exits 0" "$rc" "0"
has "dry run says what it would do" "$out" "install-cs: [dry-run] would"
check "dry run writes no state" "$([ -e "$AW_STATE_DIR" ] && echo yes || echo no)" "no"
check "dry run publishes nothing" "$(wc -l < "$FAKE_LOG" | tr -d ' ')" "0"
has "dry run says it would link heavy through current" "$out" "[dry-run] would link $AW_STATE_DIR/bin-r1b/heavy -> $AW_STATE_DIR/bin/cs/current/heavy"
has "dry run says it would link meta-gate-reserve through current" "$out" "[dry-run] would link $AW_STATE_DIR/bin-r1b/meta-gate-reserve -> $AW_STATE_DIR/bin/cs/current/meta-gate-reserve"
has "dry run says it would link aw-pr-watch through current" "$out" "[dry-run] would link $CLAUDE_LOCAL_BIN/aw-pr-watch -> $AW_STATE_DIR/bin/cs/current/aw-pr-watch when the build has it"

# --- link before any build ---
out="$(bash "$INSTALL" --link 2>&1)"; rc=$?
check "--link without a build fails" "$rc" "1"
has "--link names the fix" "$out" "run scripts/install-cs.sh --publish first"
check "--link without a build writes no wrapper" "$(ls "$CLAUDE_LOCAL_BIN" | wc -l | tr -d ' ')" "0"

# --- publish ---
out="$(bash "$INSTALL" --publish 2>&1)"; rc=$?
check "--publish exits 0" "$rc" "0"
S1="$(stamps | tr -d ' ')"
if [ "$(uname -s)" = Linux ]; then check "the staged libSkiaSharp.so is sindri-ui's, the one that needs fontconfig" "$(readelf -d "$B/$S1/libSkiaSharp.so" | grep -c fontconfig)" "1"; fi
check "one stamped build" "$(printf '%s' "$S1" | wc -c | tr -d ' ')" "16"
for f in aw-hook sindri sindri-server sindri-code-runner sindri-ui judge aw-packets bugfix-state ui-evidence aw-readiness libe_sqlite3.so libSkiaSharp.so build-info; do
  check "build has $f" "$([ -e "$B/$S1/$f" ] && echo yes || echo no)" "yes"
done
check "the build keeps ui-evidence's Playwright driver (a dot folder)" "$(cat "$B/$S1/.playwright/package/cli.js" 2>/dev/null)" "driver"
check "ten publishes, each stamped with the commit" "$(grep -c "rev=$(g rev-parse HEAD)$" "$FAKE_LOG")" "10"
# #3727: sindri-server is framework-dependent but ReadyToRun-compiled, so it skips most JIT at start. ReadyToRun needs a runtime id:
# the same -r the NativeAOT binaries get.
server_args="$(grep '^sindri-server ' "$FAKE_LOG.args" | tail -1)"
sindri_args="$(grep '^sindri ' "$FAKE_LOG.args" | tail -1)"
judge_rid="$(grep '^judge ' "$FAKE_LOG.args" | tail -1 | sed -n 's/.* -r \([^ ]*\).*/\1/p')"
has "sindri-server is published ReadyToRun" "$server_args" "-p:PublishReadyToRun=true"
has "sindri-server is published for this platform's runtime id" "$server_args" "-r $judge_rid "
has "sindri-server stays framework-dependent" "$server_args" "--no-self-contained"
has "sindri is published for this platform's runtime id (NativeAOT)" "$sindri_args" "-r $judge_rid "
check "sindri is not published framework-dependent" "$(grep -c -- --no-self-contained <<< "$sindri_args")" "0"
check "the build carries heavy, executable" "$([ -x "$B/$S1/heavy" ] && echo yes || echo no)" "yes"
check "the build's heavy is scripts/heavy.sh" "$(cmp -s "$B/$S1/heavy" "$REPO/scripts/heavy.sh" && echo same || echo differs)" "same"
check "the build carries meta-gate-reserve, executable" "$([ -x "$B/$S1/meta-gate-reserve" ] && echo yes || echo no)" "yes"
check "the build's meta-gate-reserve is scripts/meta-gate-reserve.sh" "$(cmp -s "$B/$S1/meta-gate-reserve" "$REPO/scripts/meta-gate-reserve.sh" && echo same || echo differs)" "same"
check "the build carries aw-pr-watch, executable" "$([ -x "$B/$S1/aw-pr-watch" ] && echo yes || echo no)" "yes"
check "the build's aw-pr-watch is scripts/aw-pr-watch.sh" "$(cmp -s "$B/$S1/aw-pr-watch" "$REPO/scripts/aw-pr-watch.sh" && echo same || echo differs)" "same"
check "--publish leaves the aw-pr-watch link alone" "$([ -e "$CLAUDE_LOCAL_BIN/aw-pr-watch" ] || [ -L "$CLAUDE_LOCAL_BIN/aw-pr-watch" ] && echo yes || echo no)" "no"
check "the build's aw-commands is scripts/aw-commands.sh, executable" "$([ -x "$B/$S1/aw-commands" ] && cmp -s "$B/$S1/aw-commands" "$REPO/scripts/aw-commands.sh" && echo same || echo differs)" "same"
check "the build carries the toolkit catalog as commands.json" "$(cmp -s "$B/$S1/commands.json" "$REPO/config/commands.toolkit.json" && echo same || echo differs)" "same"
check "the build carries aw-run, executable" "$([ -x "$B/$S1/aw-run" ] && echo yes || echo no)" "yes"
check "the build's aw-run is scripts/aw-run.sh" "$(cmp -s "$B/$S1/aw-run" "$REPO/scripts/aw-run.sh" && echo same || echo differs)" "same"
check "--publish leaves the meta-gate-reserve link alone" "$([ -e "$AW_STATE_DIR/bin-r1b/meta-gate-reserve" ] || [ -L "$AW_STATE_DIR/bin-r1b/meta-gate-reserve" ] && echo yes || echo no)" "no"
check "--publish leaves the heavy link alone" "$([ -e "$AW_STATE_DIR/bin-r1b/heavy" ] || [ -L "$AW_STATE_DIR/bin-r1b/heavy" ] && echo yes || echo no)" "no"
check "--publish leaves current alone" "$([ -e "$B/current" ] && echo yes || echo no)" "no"
check "--publish writes no wrapper" "$(ls "$CLAUDE_LOCAL_BIN" | wc -l | tr -d ' ')" "0"
has "the verify step ran sindri help" "$(cat "$FAKE_CALLS")" "sindri state="
has "the verify step ran a verb of sindri-server through sindri" "$(cat "$FAKE_CALLS")" "args=mcp register --help"
has "the verify step ran judge health" "$(cat "$FAKE_CALLS")" "args=health"
check "every verify call used a scratch AW_STATE_DIR" "$(grep -c "state=$AW_STATE_DIR/cache/install-cs/verify\." "$FAKE_CALLS")" "$(grep -c 'args=\(health\|version\|help\|mcp register --help\|$\)' "$FAKE_CALLS")"
check "the real state dir was never a verify state" "$(grep -c "state=$AW_STATE_DIR " "$FAKE_CALLS")" "0"
check "no stage or lock left behind" "$(find "$B" -mindepth 1 -maxdepth 1 -name '.*' | wc -l | tr -d ' ')" "0"
: > "$FAKE_LOG"
out="$(bash "$INSTALL" --publish 2>&1)"; rc=$?
check "a second --publish is current" "$rc" "0"
has "says current" "$out" "build $S1 is current"
check "a second --publish publishes nothing" "$(wc -l < "$FAKE_LOG" | tr -d ' ')" "0"

# --- link ---
printf '#!/bin/sh\necho ts-wrapper\n' > "$CLAUDE_LOCAL_BIN/judge"; chmod +x "$CLAUDE_LOCAL_BIN/judge"
HV="$AW_STATE_DIR/bin-r1b/heavy"
mkdir -p "$AW_STATE_DIR/bin-r1b"; printf '#!/bin/sh\necho old-heavy\n' > "$HV"; chmod +x "$HV"
MR="$AW_STATE_DIR/bin-r1b/meta-gate-reserve"
printf '#!/bin/sh\necho old-reserve\n' > "$MR"; chmod +x "$MR"
out="$(bash "$INSTALL" --link 2>&1)"; rc=$?
check "--link exits 0" "$rc" "0"
check "heavy links through current" "$(readlink "$HV")" "$B/current/heavy"
check "heavy resolves into the build dir" "$(readlink -f "$HV")" "$(cd "$B/$S1" && pwd -P)/heavy"
case "$(readlink -f "$HV")" in "$REPO"/*) r=repo ;; *) r=outside ;; esac
check "heavy never resolves into the repo" "$r" "outside"
git_top="$(cd "$(dirname "$(readlink -f "$HV")")" && git rev-parse --show-toplevel 2> /dev/null || true)"
check "heavy never resolves into any git tree" "$git_top" ""
check "the resolved heavy is scripts/heavy.sh" "$(cmp -s "$HV" "$REPO/scripts/heavy.sh" && echo same || echo differs)" "same"
check "the old real file moved to heavy.pre-repo" "$(sh "$HV.pre-repo")" "old-heavy"
bash "$INSTALL" --link > /dev/null 2>&1
check "a second --link keeps the link" "$(readlink "$HV")" "$B/current/heavy"
check "meta-gate-reserve links through current" "$(readlink "$MR")" "$B/current/meta-gate-reserve"
check "meta-gate-reserve resolves into the build dir" "$(readlink -f "$MR")" "$(cd "$B/$S1" && pwd -P)/meta-gate-reserve"
case "$(readlink -f "$MR")" in "$REPO"/*) r=repo ;; *) r=outside ;; esac
check "meta-gate-reserve never resolves into the repo" "$r" "outside"
check "the resolved meta-gate-reserve is scripts/meta-gate-reserve.sh" "$(cmp -s "$MR" "$REPO/scripts/meta-gate-reserve.sh" && echo same || echo differs)" "same"
check "the old real meta-gate-reserve moved to meta-gate-reserve.pre-repo" "$(sh "$MR.pre-repo")" "old-reserve"
check "a second --link adds no other file" "$(ls "$AW_STATE_DIR/bin-r1b" | tr '\n' ' ')" "heavy heavy.pre-repo meta-gate-reserve meta-gate-reserve.pre-repo "
check "the linked meta-gate-reserve runs" "$("$MR" --show)" "reserve-stub --show"
check "Evolution worker links through current" "$(readlink "$CLAUDE_LOCAL_BIN/aw-evolution")" "$B/current/aw-evolution"
check "the installed worker matches the staged scanner" "$(cmp -s "$CLAUDE_LOCAL_BIN/aw-evolution" "$REPO/scripts/aw-evolution.py" && echo same || echo differs)" "same"
PW="$CLAUDE_LOCAL_BIN/aw-pr-watch"
check "aw-pr-watch links through current" "$(readlink "$PW")" "$B/current/aw-pr-watch"
check "aw-pr-watch resolves into the build dir" "$(readlink -f "$PW")" "$(cd "$B/$S1" && pwd -P)/aw-pr-watch"
case "$(readlink -f "$PW")" in "$REPO"/*) r=repo ;; *) r=outside ;; esac
check "aw-pr-watch never resolves into the repo" "$r" "outside"
check "the linked aw-pr-watch runs" "$("$PW" --help)" "pr-watch-stub --help"
# aw-pr-watch is optional: a build without it still links, and writes no aw-pr-watch link
mv "$B/$S1/aw-pr-watch" "$B/$S1/aw-pr-watch.away"; mv "$PW" "$WORK/pw-link.away"
out="$(bash "$INSTALL" --link 2>&1)"; rc=$?
check "--link of a build without aw-pr-watch still exits 0" "$rc" "0"
check "...and writes no aw-pr-watch link" "$([ -e "$PW" ] || [ -L "$PW" ] && echo yes || echo no)" "no"
mv "$B/$S1/aw-pr-watch.away" "$B/$S1/aw-pr-watch"; mv "$WORK/pw-link.away" "$PW"
check "the linked heavy runs its command" "$("$HV" --expensive echo ran)" "ran"
check "aw-commands links through current" "$(readlink "$CLAUDE_LOCAL_BIN/aw-commands")" "$B/current/aw-commands"
check "the linked aw-commands runs" "$("$CLAUDE_LOCAL_BIN/aw-commands" list)" "aw-commands-stub list"
check "aw-run links through current" "$(readlink "$CLAUDE_LOCAL_BIN/aw-run")" "$B/current/aw-run"
check "the linked aw-run runs" "$("$CLAUDE_LOCAL_BIN/aw-run" -- x)" "aw-run-stub -- x"
mv "$B/$S1/heavy" "$B/$S1/heavy.away"
out="$(bash "$INSTALL" --link 2>&1)"; rc=$?
check "--link of a build without heavy fails" "$rc" "1"
has "...and names the fix" "$out" "has no heavy; run scripts/install-cs.sh --publish --rebuild"
check "...current unchanged" "$(readlink "$B/current")" "$S1"
check "...heavy link unchanged" "$(readlink "$HV")" "$B/current/heavy"
mv "$B/$S1/heavy.away" "$B/$S1/heavy"
mv "$B/$S1/meta-gate-reserve" "$B/$S1/meta-gate-reserve.away"
out="$(bash "$INSTALL" --link 2>&1)"; rc=$?
check "--link of a build without meta-gate-reserve fails" "$rc" "1"
has "...and names the fix" "$out" "has no meta-gate-reserve; run scripts/install-cs.sh --publish --rebuild"
check "...current unchanged" "$(readlink "$B/current")" "$S1"
check "...meta-gate-reserve link unchanged" "$(readlink "$MR")" "$B/current/meta-gate-reserve"
mv "$B/$S1/meta-gate-reserve.away" "$B/$S1/meta-gate-reserve"
check "current is a symlink to the stamp" "$(readlink "$B/current")" "$S1"
check "the six wrappers and the aw-commands, aw-evolution, aw-hook, aw-pr-watch and aw-run links, not sindri-ui" "$(ls "$CLAUDE_LOCAL_BIN" | tr '\n' ' ')" "aw-commands aw-evo-handoff aw-evolution aw-hook aw-packets aw-pr-watch aw-readiness aw-run bugfix-state judge sindri ui-evidence "
check "aw-hook links directly through current (no bash wrapper)" "$(readlink "$CLAUDE_LOCAL_BIN/aw-hook")" "$B/current/aw-hook"
check "the TS judge wrapper was replaced" "$(grep -c ts-wrapper "$CLAUDE_LOCAL_BIN/judge")" "0"
check "no temp file left in the bin dir" "$(ls -A "$CLAUDE_LOCAL_BIN" | grep -c '^\.')" "0"
envline="$(cd / && AW_STATE_DIR="$WORK/other" "$CLAUDE_LOCAL_BIN/sindri" env)"
RES="$(cd "$B/$S1" && pwd -P)"
has "sindri wrapper exports AW_SINDRI_JUDGE" "$envline" "judge=$RES/judge"
has "sindri wrapper exports AW_PACKETS_BIN" "$envline" "packets=$RES/aw-packets"
has "sindri wrapper exports AW_UI_EVIDENCE_BIN" "$envline" "evidence=$RES/ui-evidence"
has "sindri wrapper execs the real binary by its resolved path" "$envline" "dir=$RES "
has "sindri wrapper exports DOTNET_ROOT" "$envline" "droot=$DOTNET_ROOT"
envline="$(env -u DOTNET_ROOT "$CLAUDE_LOCAL_BIN/sindri" env)"
check "with DOTNET_ROOT unset, the wrapper's default is the bare path (no literal quotes)" "${envline##*droot=}" "$DOTNET_ROOT"
envline="$(AW_PACKETS_BIN=/custom/packets "$CLAUDE_LOCAL_BIN/sindri" env)"
has "a caller's AW_PACKETS_BIN wins" "$envline" "packets=/custom/packets "
check "the ui-evidence wrapper runs the build" "$("$CLAUDE_LOCAL_BIN/ui-evidence" version | cut -d' ' -f1)" "ui-evidence"
# End-to-end desktop app guards through scripts/install-cs.sh --link (#6829).
none_wd="$WORK/link-none-wd"; mkdir -p "$none_wd"
none_out="$(cd "$none_wd" && AW_SINDRI_APP_DIR=none bash "$INSTALL" --link 2>&1)"; none_rc=$?
check "--link with AW_SINDRI_APP_DIR=none exits 0" "$none_rc" "0"
check "--link with AW_SINDRI_APP_DIR=none installs no desktop app" "$(printf '%s\n' "$none_out" | grep -c 'desktop app ->\|desktop entry ->')" "0"
check "--link with AW_SINDRI_APP_DIR=none writes nothing into cwd" "$(ls -A "$none_wd" | wc -l | tr -d ' ')" "0"
iso_out="$(AW_SINDRI_APP_DIR="" XDG_DATA_HOME="$WORK/ambient-xdg" bash "$INSTALL" --link 2>&1)"; iso_rc=$?
check "--link with custom AW_STATE_DIR and unset AW_SINDRI_APP_DIR exits 0" "$iso_rc" "0"
if [ "$(uname -s)" = Darwin ]; then
  check "--link isolates Sindri.app under custom AW_STATE_DIR/Applications" "$([ -d "$AW_STATE_DIR/Applications/Sindri.app" ] && echo yes || echo no)" "yes"
else
  check "--link isolates dev.sindri.app.desktop under custom AW_STATE_DIR/share" "$([ -f "$AW_STATE_DIR/share/applications/dev.sindri.app.desktop" ] && echo yes || echo no)" "yes"
  check "--link does not touch ambient XDG_DATA_HOME under custom AW_STATE_DIR" "$([ -e "$WORK/ambient-xdg" ] && echo yes || echo no)" "no"
fi
"$CLAUDE_LOCAL_BIN/aw-packets" > /dev/null 2>&1; check "a wrapper passes the exit code through" "$?" "2"
check "--link skipped the browser download" "$(grep -c '^browser$' "$FAKE_CALLS")" "0"
AW_CS_SKIP_DOWNLOADS=0 bash "$INSTALL" --link > /dev/null 2>&1; check "--link with downloads on still exits 0" "$?" "0"
check "--link ran ui-evidence install-browser" "$(grep -c '^browser$' "$FAKE_CALLS")" "1"
mv "$B/current" "$B/current.away"
out="$("$CLAUDE_LOCAL_BIN/judge" 2>&1)"; rc=$?
check "a wrapper with no linked build fails" "$rc" "1"
has "and says how to fix it" "$out" "scripts/install-cs.sh"
mv "$B/current.away" "$B/current"

# --- a source change: the stamp moves, --link refuses until published ---
bump one
bash "$INSTALL" --link > /dev/null 2>&1; check "--link after a source change needs a publish" "$?" "1"
check "current unchanged" "$(readlink "$B/current")" "$S1"

# --- failures change nothing ---
: > "$FAKE_LOG"
out="$(FAKE_FAIL=judge bash "$INSTALL" --publish 2>&1)"; rc=$?
check "a failed publish exits 1" "$rc" "1"
has "names the binary" "$out" "publishing judge failed"
check "no new build" "$(stamps | tr -d ' ')" "$S1"
check "no stage left" "$(find "$B" -mindepth 1 -maxdepth 1 -name '.*' | wc -l | tr -d ' ')" "0"
check "current unchanged after a failed publish" "$(readlink "$B/current")" "$S1"
out="$(FAKE_BAD_VERSION=nothing bash "$INSTALL" --publish 2>&1)"; rc=$?
check "a ui-evidence that does not name the commit fails" "$rc" "1"
has "install didn't take" "$out" "install didn't take"
check "still no new build" "$(stamps | tr -d ' ')" "$S1"
if [ "$(uname -s)" = Linux ]; then
  out="$(FAKE_NOFONT=1 bash "$INSTALL" --publish 2>&1)"; rc=$?
  check "a staged libSkiaSharp.so without a libfontconfig NEEDED entry fails the install" "$rc" "1"
  has "and says why" "$out" "install didn't take: the staged libSkiaSharp.so does not need libfontconfig, so it is not sindri-ui's build"
  check "and no new build" "$(stamps | tr -d ' ')" "$S1"
fi

# --- prune: newest two, current, and the build a running serve executes ---
out="$(bash "$INSTALL" --publish 2>&1)"; check "publish of the changed source" "$?" "0"
S2="$(others "$S1")"
age "$S1" "$S2"; bump two; bash "$INSTALL" --publish > /dev/null 2>&1
S3="$(others "$S1" "$S2")"
check "three builds: newest two plus current" "$(stamps | wc -w | tr -d ' ')" "3"
age "$S1" "$S2" "$S3"
mkdir -p "$AW_SINDRI_HOME"
bash -c 'sleep 60; :' "$B/$S2/sindri serve" > /dev/null 2>&1 &
serve_pid=$!
printf '{"pid":%s}\n' "$serve_pid" > "$AW_SINDRI_HOME/control.json"
bump three; bash "$INSTALL" --publish > /dev/null 2>&1
S4="$(others "$S1" "$S2" "$S3")"
check "S4 is a new build" "$([ -n "$S4" ] && echo yes || echo no)" "yes"
check "S4 and S3 are the newest two, S1 is current, S2 runs: four builds" "$(stamps | wc -w | tr -d ' ')" "4"
age "$S1" "$S2" "$S3" "$S4"
bump four; bash "$INSTALL" --publish > /dev/null 2>&1
S5="$(others "$S1" "$S2" "$S3" "$S4")"
check "S2 survives while its serve runs" "$([ -d "$B/$S2" ] && echo yes || echo no)" "yes"
check "S1 survives as current" "$([ -d "$B/$S1" ] && echo yes || echo no)" "yes"
check "S3 (neither newest two, current nor running) was pruned" "$([ -d "$B/$S3" ] && echo yes || echo no)" "no"
check "S4 and S5 are kept" "$([ -d "$B/$S4" ] && [ -d "$B/$S5" ] && echo yes || echo no)" "yes"

# --- --rebuild of the build a running serve executes ---
kill "$serve_pid" 2> /dev/null; serve_pid=""
bash -c 'sleep 60; :' "$B/$S5/sindri serve" > /dev/null 2>&1 &
serve_pid=$!
printf '{"pid":%s}\n' "$serve_pid" > "$AW_SINDRI_HOME/control.json"
before="$(cat "$B/$S5/build-info")"; : > "$FAKE_LOG"
out="$(bash "$INSTALL" --publish --rebuild 2>&1)"; rc=$?
check "--rebuild of the running build exits 0" "$rc" "0"
has "tells the owner to stop sindri" "$out" "run sindri stop, then re-run"
check "and publishes nothing" "$(wc -l < "$FAKE_LOG" | tr -d ' ')" "0"
check "the running build is untouched" "$(cat "$B/$S5/build-info")" "$before"
# --- open agent runs under a running serve (#1000, issue 6025). The serve runs build S5, made from this checkout's HEAD.
# Whether its stop ends the agents is read from that build's own commit: does it hold the commit that made agents survive? ---
bump open-runs; : > "$FAKE_LOG"
HEADNOW="$(g rev-parse HEAD)"
LATER="$(g commit-tree "$(g rev-parse 'HEAD^{tree}')" -p HEAD -m 'agents survive a stop')"   # a commit the running build does not hold
out="$(FAKE_OPEN_RUNS=1 AW_SINDRI_KEEPS_AGENTS_SINCE="$LATER" bash "$INSTALL" --publish 2>&1 < /dev/null)"; rc=$?
check "a running Sindri older than the change, open runs, no terminal: the publish stops" "$rc" "1"
has "lists the open run" "$out" "claude/abc  ITM-1/line/3/scoping.1 · challenge  running"
has "says that this Sindri's stop ends them" "$out" "the Sindri that runs is older than the one that keeps agents running: its stop ends them"
has "names the override" "$out" "AW_SINDRI_STOP_OK=1"
check "and publishes nothing" "$(wc -l < "$FAKE_LOG" | tr -d ' ')" "0"
out="$(FAKE_OPEN_RUNS=1 bash "$INSTALL" --publish 2>&1 < /dev/null)"; rc=$?   # the real commit is not in this checkout
check "a running Sindri it can't place, open runs, no terminal: the publish stops" "$rc" "1"
has "says that nothing tells" "$out" "nothing says whether the Sindri that runs keeps agents running when it stops"
check "and publishes nothing either" "$(wc -l < "$FAKE_LOG" | tr -d ' ')" "0"
out="$(FAKE_OPEN_RUNS=1 AW_SINDRI_KEEPS_AGENTS_SINCE="$HEADNOW" bash "$INSTALL" --publish 2>&1 < /dev/null)"; rc=$?
check "a running Sindri that keeps agents, open runs, no terminal: the publish goes on" "$rc" "0"
has "lists the open run again" "$out" "claude/abc  ITM-1/line/3/scoping.1 · challenge  running"
has "says that the agents keep running" "$out" "agents keep running when Sindri stops"
check "and publishes the ten binaries" "$(wc -l < "$FAKE_LOG" | tr -d ' ')" "10"
: > "$FAKE_LOG"
kill "$serve_pid" 2> /dev/null; serve_pid=""
sleep 0.3
bash "$INSTALL" --publish --rebuild > /dev/null 2>&1; check "--rebuild with no serve exits 0" "$?" "0"
check "and publishes the ten binaries again" "$(wc -l < "$FAKE_LOG" | tr -d ' ')" "10"

# --- a live session wrap keeps the build it runs from (issue 6025) ---
# shellcheck disable=SC2012  # build names are 16 hex digits
W="$(basename "$(ls -td "$B"/*/ | head -1)")"   # the newest build; no serve runs now
bash -c 'sleep 300; :' "$B/$W/sindri-server --local session wrap --launch LCH-1 -- claude" > /dev/null 2>&1 &
serve_pid=$!   # cleanup ends it
for n in wrap-1 wrap-2 wrap-3; do
  # shellcheck disable=SC2046  # build names are 16 hex digits
  age "$W" $(others "$W"); bump "$n"; bash "$INSTALL" --publish > /dev/null 2>&1
done
check "the wrap's build is not the one current names" "$([ "$(readlink "$B/current")" != "$W" ] && echo yes || echo no)" "yes"
check "a build a live session wrap runs from survives three later builds" "$([ -d "$B/$W" ] && echo yes || echo no)" "yes"
# ps cuts its lines at COLUMNS, also into a pipe: at 60 columns the words "session wrap" of this long path are cut off,
# the wrap was not seen and its build was pruned (review of pull request 6641).
# shellcheck disable=SC2046
age "$W" $(others "$W"); bump wrap-narrow; COLUMNS=60 bash "$INSTALL" --publish > /dev/null 2>&1
if [ "$(uname)" = Linux ]; then
  check "the test's own ps is cut at COLUMNS, so the row can fail" "$(COLUMNS=60 ps -o args= -p "$serve_pid" | grep -c 'session wrap')" "0"
else
  echo "skip - ps on macOS does not cut its lines at COLUMNS"
fi
check "and survives a build in a window of 60 columns" "$([ -d "$B/$W" ] && echo yes || echo no)" "yes"
kill "$serve_pid" 2> /dev/null; wait "$serve_pid" 2> /dev/null; serve_pid=""
# shellcheck disable=SC2046
age "$W" $(others "$W"); bump wrap-4; bash "$INSTALL" --publish > /dev/null 2>&1
check "and is pruned once the wrap has ended" "$([ -d "$B/$W" ] && echo yes || echo no)" "no"
# In doubt it keeps: with a process list that can't be read, no build is pruned.
before="$(stamps)"; bump wrap-5; AW_INSTALL_CS_PS=false bash "$INSTALL" --publish > /dev/null 2>&1
# shellcheck disable=SC2086  # build names are 16 hex digits
check "an unreadable process list prunes nothing" "$(others $before | wc -w | tr -d ' ')" "1"
check "and every earlier build is still there" "$(for d in $before; do [ -d "$B/$d" ] || echo gone; done)" ""
bump wrap-6; bash "$INSTALL" --publish > /dev/null 2>&1   # a readable list prunes again
check "a readable process list prunes again: newest two plus current" "$(stamps | wc -w | tr -d ' ')" "3"

# A profile this build can't validate: --link says the one command and still exits 0.
bash "$INSTALL" --publish > /dev/null 2>&1   # --link needs a build to link
out="$(FAKE_PROFILE_RC=2 FAKE_PROFILE_OUT="SND-PROFILE-001 x/profile.yaml: unknown key" bash "$INSTALL" --link 2>&1)"; rc=$?
check "an invalid profile: --link still exits 0" "$rc" "0"
has "an invalid profile: the hint names the command" "$out" "run \`sindri profile validate\` to see why"
out="$(bash "$INSTALL" --link 2>&1)"
check "a valid profile: no hint, and no word of approving it" "$(printf '%s' "$out" | grep -c 'profile approve\|to see why')" "0"

# A tree that is not a git checkout cannot be published.
NG="$WORK/nogit"; mkdir -p "$NG/scripts/lib" "$NG/src/Sindri/Aw.Sindri.Host"
cp "$DIR/install-cs.sh" "$NG/scripts/"; cp "$DIR/lib/sindri-build-inputs.sh" "$DIR/lib/sindri-open-runs.sh" "$NG/scripts/lib/"; cp "$REPO/global.json" "$NG/"
out="$(cd "$WORK" && GIT_CEILING_DIRECTORIES="$WORK" bash "$NG/scripts/install-cs.sh" --publish 2>&1)"; rc=$?
check "not a git checkout: exit 1" "$rc" "1"
has "not a git checkout: the sentence" "$out" "can only be published from a git checkout"

# --- every staged script runs from the build folder alone (#2145) ---
# Expected: a script install-cs.sh stages into the build (<build>/heavy, <build>/meta-gate-reserve) runs from that folder with
# nothing of the checkout beside it; heavy.sh sources ../config/lib/heavy-config.sh, which the build does not carry. The earlier
# rows stage stubs, so this one stages the REAL scripts into the miniature checkout, publishes, and runs them from the build.
mkdir -p "$REPO/config/lib"
cp "$DIR/heavy.sh" "$REPO/scripts/heavy.sh"; cp "$DIR/meta-gate-reserve.sh" "$REPO/scripts/meta-gate-reserve.sh"
cp "$DIR/aw-pr-watch.sh" "$REPO/scripts/aw-pr-watch.sh"
cp "$DIR/../config/lib/"*.sh "$REPO/config/lib/"
g add -A; ccommit -m "real heavy and meta-gate-reserve"
bash "$INSTALL" --publish > /dev/null 2>&1; check "staged-scripts: the publish with the real scripts exits 0" "$?" "0"
SB="$(ls -td "$B"/*/ | head -1)"; SB="${SB%/}"   # the build just published is the newest
SCR="$WORK/staged-state"; mkdir -p "$SCR"
errf="$WORK/staged.err"
(cd / && AW_STATE_DIR="$SCR" timeout 20 "$SB/heavy" --expensive true > /dev/null 2> "$errf"); rc=$?
check "staged heavy runs from its build folder alone: exit 0" "$rc" "0"
check "staged heavy runs from its build folder alone: no 'command not found' (heavy_cap)" "$(grep -c 'command not found' "$errf")" "0"
check "staged heavy runs from its build folder alone: no 'No such file' (heavy-config.sh)" "$(grep -c 'No such file' "$errf")" "0"
(cd / && AW_STATE_DIR="$SCR" timeout 20 "$SB/meta-gate-reserve" --show > /dev/null 2> "$errf"); rc=$?
check "staged meta-gate-reserve runs from its build folder alone: exit 0" "$rc" "0"
check "staged meta-gate-reserve runs from its build folder alone: no 'command not found'" "$(grep -c 'command not found' "$errf")" "0"
check "staged meta-gate-reserve runs from its build folder alone: no 'No such file'" "$(grep -c 'No such file' "$errf")" "0"
(cd / && AW_STATE_DIR="$SCR" timeout 20 "$SB/aw-pr-watch" --help > /dev/null 2> "$errf"); rc=$?
check "staged aw-pr-watch runs from its build folder alone: --help exits 0" "$rc" "0"
check "staged aw-pr-watch runs from its build folder alone: nothing on stderr" "$(wc -c < "$errf" | tr -d ' ')" "0"


# --- the toolkit SDK package (PR 15) ---
# Expected: with src/Toolkit/Aw.Sindri.Toolkit in the checkout, a publish also packs it into the folder feed
# ($AW_SINDRI_SDK_FEED, default $AW_SINDRI_HOME/sdk/packages) as 0.1.0-local.<timestamp>; a second run, with the sources
# unchanged, packs nothing; a change under src/Toolkit packs again (two newest packages stay); --dry-run prints the step and
# writes nothing; a failed pack warns, exits 0 with the wrappers linked and leaves the feed and its stamp as they were, so
# the next install packs again; the pack copy carries src/Aw.Analyzers (every production project's analyzer reference); without the SDK project the step is silent.
# why: the pack runs after the link, through the real heavy.sh copied in above; it puts ~/.dotnet first unless told otherwise
export AW_HEAVY_TEST_PATH="$WORK/fakebin"
FEED="$WORK/sdk-feed"
export AW_SINDRI_SDK_FEED="$FEED"
packs() { grep -c '^pack ' "$FAKE_LOG" | tr -d ' '; }
out="$(bash "$INSTALL" --publish 2>&1)"
check "no SDK project: no pack call" "$(packs)" "0"
check "no SDK project: no feed folder" "$([ -e "$FEED" ] && echo yes || echo no)" "no"
mkdir -p "$REPO/src/Toolkit/Aw.Sindri.Toolkit"
echo '<Project Sdk="Microsoft.NET.Sdk" />' > "$REPO/src/Toolkit/Aw.Sindri.Toolkit/Aw.Sindri.Toolkit.csproj"
mkdir -p "$REPO/src/Aw.Analyzers"; echo '<Project Sdk="Microsoft.NET.Sdk" />' > "$REPO/src/Aw.Analyzers/Aw.Analyzers.csproj"
echo 'class A {}' > "$REPO/src/Toolkit/Aw.Sindri.Toolkit/A.cs"
g add -A; ccommit -m "sdk project"
out="$(bash "$INSTALL" --dry-run 2>&1)"
has "dry run prints the pack step" "$out" "[dry-run] would pack src/Toolkit/Aw.Sindri.Toolkit/Aw.Sindri.Toolkit.csproj into $FEED"
check "dry run writes no feed" "$([ -e "$FEED" ] && echo yes || echo no)" "no"
out="$(bash "$INSTALL" --publish 2>&1)"; rc=$?
check "--publish with the SDK exits 0" "$rc" "0"
has "--publish says it packed" "$out" "packed Aw.Sindri.Toolkit 0.1.0-local."
check "--publish packs once" "$(packs)" "1"
check "the pack copy carries src/Aw.Analyzers" "$(grep -c "^pack .* analyzers=yes" "$FAKE_LOG" | tr -d " ")" "1"
check "the feed holds one package" "$(ls "$FEED"/Aw.Sindri.Toolkit.*.nupkg | wc -l | tr -d ' ')" "1"
check "the feed's stamp file exists" "$([ -s "$FEED/.sdk-stamp" ] && echo yes || echo no)" "yes"
check "the pack copy did not touch the checkout" "$(git -C "$REPO" status --porcelain | wc -l | tr -d ' ')" "0"
out="$(bash "$INSTALL" --publish 2>&1)"
has "second run says the SDK package is current" "$out" "toolkit SDK package is current"
check "second run packs nothing" "$(packs)" "1"
# Follow-up to #3218: a git that dies on the pack path's own `ls-files` (the only call that names src/Toolkit) must stop with a message.
REALGIT="$(command -v git)"
mkdir "$WORK/failpack"
cat > "$WORK/failpack/git" <<STUB
#!/usr/bin/env bash
case " \$* " in *" ls-files "*src/Toolkit*) exit 137 ;; esac
exec "$REALGIT" "\$@"
STUB
chmod +x "$WORK/failpack/git"
fpout="$(PATH="$WORK/failpack:$PATH" bash "$INSTALL" --publish 2>&1)" && fprc=0 || fprc=$?
check "git ls-files failing on the pack path: the publish exits 1" "$fprc" "1"
has "git ls-files failing on the pack path: says which step failed" "$fpout" "git ls-files failed while listing the toolkit SDK inputs"
check "git ls-files failing on the pack path: packs nothing" "$(packs)" "1"
# Follow-up to #3218: the stamp's own git calls. Its `ls-files` is the only one that names scripts/heavy.sh; `status` decides "-dirty".
for what in "ls-files:*scripts/heavy.sh*" "status:*"; do
  verb="${what%%:*}"; pat="${what#*:}"
  mkdir "$WORK/failstamp-$verb"
  cat > "$WORK/failstamp-$verb/git" <<STUB
#!/usr/bin/env bash
case " \$* " in *" $verb "*$pat) exit 137 ;; esac
exec "$REALGIT" "\$@"
STUB
  chmod +x "$WORK/failstamp-$verb/git"
  fsout="$(PATH="$WORK/failstamp-$verb:$PATH" bash "$INSTALL" --publish 2>&1)" && fsrc=0 || fsrc=$?
  check "git $verb failing in the stamp: the publish exits 1" "$fsrc" "1"
  has "git $verb failing in the stamp: says which step failed" "$fsout" "git $verb failed while stamping the build"
done
echo 'class B {}' >> "$REPO/src/Toolkit/Aw.Sindri.Toolkit/A.cs"
sleep 1
bash "$INSTALL" --publish > /dev/null 2>&1
check "a source change packs again" "$(packs)" "2"
echo 'class C {}' >> "$REPO/src/Toolkit/Aw.Sindri.Toolkit/A.cs"
sleep 1
bash "$INSTALL" --publish > /dev/null 2>&1
check "a third pack keeps only the two newest packages" "$(ls "$FEED"/Aw.Sindri.Toolkit.*.nupkg | wc -l | tr -d ' ')" "2"
before="$(ls "$FEED" | tr '\n' ' ')"
echo 'class D {}' >> "$REPO/src/Toolkit/Aw.Sindri.Toolkit/A.cs"
stamp_before="$(cat "$FEED/.sdk-stamp")"
rm -f "$CLAUDE_LOCAL_BIN"/*
out="$(FAKE_PACK_FAIL=1 bash "$INSTALL" 2>&1)"; rc=$?
check "a failed pack in the default publish + link exits 0" "$rc" "0"
has "a failed pack warns and names the step" "$out" "warning: packing the toolkit SDK failed; the next install retries"
check "a failed pack still links the wrappers" "$(ls "$CLAUDE_LOCAL_BIN" | tr '\n' ' ')" "aw-commands aw-evo-handoff aw-evolution aw-hook aw-packets aw-pr-watch aw-readiness aw-run bugfix-state judge sindri ui-evidence "
check "a failed pack leaves the feed as it was" "$(ls "$FEED" | tr '\n' ' ')" "$before"
check "a failed pack leaves the stamp as it was" "$(cat "$FEED/.sdk-stamp")" "$stamp_before"
out="$(bash "$INSTALL" --link 2>&1)"
check "--link alone packs nothing" "$(packs)" "4"
out="$(bash "$INSTALL" --publish 2>&1)"
has "the install after a failed pack packs again" "$out" "packed Aw.Sindri.Toolkit 0.1.0-local."
check "the retry is one more pack call" "$(packs)" "5"
unset AW_SINDRI_SDK_FEED AW_HEAVY_TEST_PATH

# --- only the binaries whose inputs changed are published (#3041) ---
# Expected: each binary's inputs are its project's ProjectReference closure plus the root build files; the build records a hash
# per binary (inputs/<name>.sha256) and the files it published (inputs/<name>.files). A publish copies a binary whose hash equals
# the one in `current` instead of publishing it, in the same order as a fresh publish (sindri-ui's libSkiaSharp.so still wins).
# A root build file or --rebuild publishes all ten; a current build without inputs/ publishes all ten.
export AW_STATE_DIR="$WORK/state2" AW_SINDRI_HOME="$WORK/sindri-home2" AW_HEAVY_TEST_PATH="$WORK/fakebin"
B="$AW_STATE_DIR/bin/cs"
ALL10="aw-hook aw-packets aw-readiness bugfix-state judge sindri sindri-code-runner sindri-server sindri-ui ui-evidence "
NB=""
pubs() { grep -v '^pack ' "$FAKE_LOG" | cut -d' ' -f1 | LC_ALL=C sort | tr '\n' ' '; }
run_pl() { : > "$FAKE_LOG"; out="$(bash "$INSTALL" --publish "$@" 2>&1)"; rc=$?; bash "$INSTALL" --link > /dev/null 2>&1; NB="$(readlink "$B/current")"; }
have_all() { local n r=yes; for n in $ALL10; do [ -x "$B/$NB/$n" ] || r=no; done; echo "$r"; }
differs() { if [ "$1" != "$2" ]; then echo yes; else echo no; fi; }

# The rows below publish through a fake heavy, not the real scripts/heavy.sh copied in above (a real one waits for a free slot and
# memory, so a loaded box held a publish there for ~12 min after its suite was SIGKILLed, #3668). The fake runs the command at once.
# FAKE_HEAVY_HOLD=<file> makes it wait like a busy heavy while that file exists, after it records its pid in FAKE_HEAVY_PIDFILE.
cat > "$REPO/scripts/heavy.sh" <<'FH'
#!/usr/bin/env bash
[ "${1:-}" = --expensive ] && shift
if [ -n "${FAKE_HEAVY_HOLD:-}" ] && [ -e "$FAKE_HEAVY_HOLD" ]; then
  echo $$ > "$FAKE_HEAVY_PIDFILE"
  # A SIGKILLed suite can't clean up: give up when it is gone or its work dir was removed (#3668).
  while [ -e "$FAKE_HEAVY_HOLD" ]; do
    kill -0 "${FAKE_HEAVY_SUITE_PID:-$PPID}" 2> /dev/null || exit 75
    [ -d "${FAKE_HEAVY_WORK:-/}" ] || exit 75
    sleep 1
  done
fi
export PATH="${AW_HEAVY_TEST_PATH:+$AW_HEAVY_TEST_PATH:}$PATH"
exec "$@"
FH
chmod +x "$REPO/scripts/heavy.sh"; g add -A; ccommit -m "fake heavy for the per-binary rows"

run_pl; S0="$NB"
check "per-binary: the first publish builds all ten" "$(pubs)" "$ALL10"
check "per-binary: the build records a hash per binary" "$(ls "$B/$S0/inputs"/*.sha256 2> /dev/null | wc -l | tr -d ' ')" "10"
check "per-binary: the build records the file list per binary" "$(ls "$B/$S0/inputs"/*.files 2> /dev/null | wc -l | tr -d ' ')" "10"
check "per-binary: the build records the input pathspecs per binary (#4249)" "$(ls "$B/$S0/inputs"/*.paths 2> /dev/null | wc -l | tr -d ' ')" "10"
check "per-binary: judge's pathspecs hold its project dir and its embedded images" "$(grep -cxE 'src/Judge/Aw.Judge.Host|tests/fixtures/judge/images' "$B/$S0/inputs/judge.paths" 2> /dev/null)" "2"
check "per-binary: every pathspecs file holds the root build files" "$(grep -lx 'global.json' "$B/$S0/inputs"/*.paths 2> /dev/null | wc -l | tr -d ' ')" "10"
check "per-binary: the judge file list names its libe_sqlite3.so" "$(grep -cx 'libe_sqlite3.so' "$B/$S0/inputs/judge.files" 2> /dev/null)" "1"
check "per-binary: the ui-evidence file list names its dot folder" "$(grep -cx '.playwright' "$B/$S0/inputs/ui-evidence.files" 2> /dev/null)" "1"

# A suite that is SIGKILLed can't clean up, and the publish it started waits on in heavy (#3668). The fake heavy gives up when the
# suite's pid is gone or $WORK is removed. Each case starts a publish held in the fake heavy, ends the suite stand-in (a recorded
# pid) or removes the work dir, and expects the held heavy gone within 6 s. The held publish is released at the end either way.
orphan_case() { # orphan_case <name> <suite|workdir>
  local what="$2" standin="" probe="$WORK" hold="$WORK/hold" hpid_f="$WORK/held.pid" hpid="" ipid i alive
  if [ "$what" = suite ]; then bash -c 'exec sleep 120' & standin=$!; else bash -c 'exec sleep 120' & standin=$!; probe="$WORK/probe-dir"; mkdir -p "$probe"; fi
  echo "orphan probe $1" >> "$REPO/src/Judge/Aw.Judge.Host/J.cs"   # new inputs, so the publish has work to do
  : > "$hold"; rm -f "$hpid_f"
  FAKE_HEAVY_HOLD="$hold" FAKE_HEAVY_PIDFILE="$hpid_f" FAKE_HEAVY_SUITE_PID="$standin" FAKE_HEAVY_WORK="$probe" \
    bash "$INSTALL" --publish > "$WORK/held.log" 2>&1 &
  ipid=$!
  for i in $(seq 1 100); do [ -s "$hpid_f" ] && break; sleep 0.1; done
  check "orphan ($1): the publish reached the held heavy" "$([ -s "$hpid_f" ] && echo yes || echo no)" "yes"
  hpid="$(cat "$hpid_f" 2> /dev/null)"
  if [ "$what" = suite ]; then kill -9 "$standin"; else find "$probe" -delete; fi
  wait "$standin" 2> /dev/null
  alive=no
  for i in $(seq 1 60); do if [ -n "$hpid" ] && kill -0 "$hpid" 2> /dev/null; then alive=yes; sleep 0.1; else alive=no; break; fi; done
  check "orphan ($1): the held heavy exits within 6 s" "$alive" "no"
  rm -f "$hold"; wait "$ipid" 2> /dev/null   # release a heavy that stayed; no pid is signalled
  [ "$what" = suite ] || kill "$standin" 2> /dev/null
}
orphan_case "its suite was SIGKILLed" suite
orphan_case "its work dir was removed" workdir

# (a) a change under the judge project: judge only
echo "judge change" >> "$REPO/src/Judge/Aw.Judge.Host/J.cs"
run_pl; S1="$NB"
check "judge change: the publish exits 0" "$rc" "0"
check "judge change: a new build" "$(differs "$S1" "$S0")" "yes"
check "judge change: only judge is published" "$(pubs)" "judge "
check "judge change: the new build has all ten binaries" "$(have_all)" "yes"
has "judge change: says it reused sindri" "$out" "reusing sindri from $S0"
has "judge change: says it reused sindri-ui" "$out" "reusing sindri-ui from $S0"
check "judge change: says nothing is reused for judge" "$(printf '%s' "$out" | grep -c 'reusing judge')" "0"
check "judge change: a copied binary is the earlier build's file" "$(cmp -s "$B/$S0/sindri" "$B/$S1/sindri" && echo same || echo differs)" "same"
check "judge change: (f) the staged libSkiaSharp.so is still sindri-ui's (needs fontconfig)" "$(grep -c fontconfig "$B/$S1/libSkiaSharp.so")" "1"
check "judge change: ui-evidence's Playwright dot folder was copied" "$(cat "$B/$S1/.playwright/package/cli.js" 2> /dev/null)" "driver"
check "judge change: judge's libe_sqlite3.so is there" "$([ -e "$B/$S1/libe_sqlite3.so" ] && echo yes || echo no)" "yes"
check "judge change: a copied binary carries its input pathspecs (#4249)" "$(cmp -s "$B/$S0/inputs/sindri.paths" "$B/$S1/inputs/sindri.paths" && echo same || echo differs)" "same"
check "judge change: the copied binaries carry their hash and file list" "$(cmp -s "$B/$S0/inputs/sindri.sha256" "$B/$S1/inputs/sindri.sha256" && cmp -s "$B/$S0/inputs/sindri.files" "$B/$S1/inputs/sindri.files" && echo same || echo differs)" "same"
check "judge change: judge's hash changed" "$(differs "$(cat "$B/$S0/inputs/judge.sha256")" "$(cat "$B/$S1/inputs/judge.sha256")")" "yes"
check "judge change: no stage left" "$(find "$B" -mindepth 1 -maxdepth 1 -name '.stage*' | wc -l | tr -d ' ')" "0"
check "judge change: current points at the new build" "$S1" "$(readlink "$B/current")"

# (a2) #3218: a git that fails while the per-binary hashes are made (killed under memory pressure) must stop the publish with a message.
# It used to end the script silently after the "uncommitted changes" line (set -e), which looked like a dirty tree that would not reuse sindri.
# The stub fails every `git ls-files` after the first (the stamp's own call), like a git killed mid-publish.
REALGIT="$(command -v git)"
mkdir "$WORK/failgit"
cat > "$WORK/failgit/git" <<STUB
#!/usr/bin/env bash
case " \$* " in *" ls-files "*) n="\$(cat "$WORK/failgit/n" 2> /dev/null || echo 0)"; echo \$((n + 1)) > "$WORK/failgit/n"; [ "\$n" -lt 1 ] || exit 137 ;; esac
exec "$REALGIT" "\$@"
STUB
chmod +x "$WORK/failgit/git"
cp "$REPO/src/Judge/Aw.Judge.Host/J.cs" "$WORK/J.cs.before"
echo "git fails" >> "$REPO/src/Judge/Aw.Judge.Host/J.cs"
fgout="$(PATH="$WORK/failgit:$PATH" bash "$INSTALL" --publish 2>&1)" && fgrc=0 || fgrc=$?
mv "$WORK/J.cs.before" "$REPO/src/Judge/Aw.Judge.Host/J.cs"  # copy back, not an in-place sed edit: BSD sed differs (#3575)
check "git failing in the per-binary hashes: the publish exits 1" "$fgrc" "1"
has "git failing in the per-binary hashes: says which step failed" "$fgout" "git ls-files failed"

# (a3) Follow-up to #3218: the same for `git hash-object`, which the stamp and every per-binary hash pipe into sha256. A hash-object that dies
# (137, killed) under pipefail ended the script silently. The stub fails every hash-object, so the stamp's own call fails first.
mkdir "$WORK/failhash"
cat > "$WORK/failhash/git" <<STUB
#!/usr/bin/env bash
case " \$* " in *" hash-object "*) exit 137 ;; esac
exec "$REALGIT" "\$@"
STUB
chmod +x "$WORK/failhash/git"
fhout="$(PATH="$WORK/failhash:$PATH" bash "$INSTALL" --publish 2>&1)" && fhrc=0 || fhrc=$?
check "git hash-object failing: the publish exits 1" "$fhrc" "1"
has "git hash-object failing: says which step failed" "$fhout" "git hash-object failed"

# (b) scripts/heavy.sh only: nothing is published, the new build has the new heavy
echo "# a comment" >> "$REPO/scripts/heavy.sh"
run_pl; S2="$NB"
check "heavy change: the publish exits 0" "$rc" "0"
check "heavy change: a new build" "$(differs "$S2" "$S1")" "yes"
check "heavy change: nothing is published" "$(pubs)" ""
check "heavy change: the new build has all ten binaries" "$(have_all)" "yes"
check "heavy change: the new build's heavy is the new scripts/heavy.sh" "$(cmp -s "$B/$S2/heavy" "$REPO/scripts/heavy.sh" && echo same || echo differs)" "same"

# (c) a root build file: all ten
echo "<!-- root -->" >> "$REPO/Directory.Build.props"
run_pl; S3="$NB"
check "root build file change: the publish exits 0" "$rc" "0"
check "root build file change: all ten are published" "$(pubs)" "$ALL10"
check "root build file change: all ten binaries are there" "$(have_all)" "yes"

# (d) --rebuild: all ten, although nothing changed
run_pl --rebuild
check "--rebuild: the publish exits 0" "$rc" "0"
check "--rebuild: all ten are published" "$(pubs)" "$ALL10"

# (e) the shared kernel project: every binary whose closure includes it, none of the others
echo "kernel change" >> "$REPO/src/Aw.Kernel/K.cs"
run_pl
check "kernel change: the publish exits 0" "$rc" "0"
check "kernel change: sindri, sindri-server, sindri-ui (through Aw.Sindri.Core), judge, aw-hook and aw-packets are published" "$(pubs)" "aw-hook aw-packets judge sindri sindri-server sindri-ui "
check "kernel change: all ten binaries are there" "$(have_all)" "yes"
has "kernel change: says it reused bugfix-state" "$out" "reusing bugfix-state from"
check "kernel change: the staged libSkiaSharp.so is still sindri-ui's" "$(grep -c fontconfig "$B/$NB/libSkiaSharp.so")" "1"

# (e2) the middle project: sindri and sindri-ui, not judge
echo "core change" >> "$REPO/src/Sindri/Aw.Sindri.Core/C.cs"
run_pl
check "core change: only sindri, sindri-server and sindri-ui are published" "$(pubs)" "sindri sindri-server sindri-ui "
check "core change: all ten binaries are there" "$(have_all)" "yes"
check "core change: the staged libSkiaSharp.so is still sindri-ui's" "$(grep -c fontconfig "$B/$NB/libSkiaSharp.so")" "1"

# (g) a current build without inputs/ (made before this change): everything is published
find "$B/$(readlink "$B/current")/inputs" -delete
echo "# another comment" >> "$REPO/scripts/heavy.sh"
run_pl
check "no inputs/ in current: the publish exits 0" "$rc" "0"
check "no inputs/ in current: all ten are published" "$(pubs)" "$ALL10"
check "no inputs/ in current: the new build records its inputs" "$(ls "$B/$NB/inputs"/*.sha256 2> /dev/null | wc -l | tr -d ' ')" "10"

# (h) #3727: a binary's publish arguments are part of its inputs. Sindri's sources are unchanged, but its publish now takes one more
# argument: the next install must publish sindri-server again, not copy the earlier build's (it kept the plain build when ReadyToRun came in).
SH="$(cat "$B/$NB/inputs/sindri-server.sha256")"
sed -i.bak 's|-p:PublishReadyToRun=true$|-p:PublishReadyToRun=true -p:AwTestArg=1|' "$INSTALL" && rm -f "$INSTALL.bak"
check "args change: the test edited sindri-server's publish line" "$(grep -c 'PublishReadyToRun=true -p:AwTestArg=1$' "$INSTALL")" "1"
g commit -qam "sindri-server publish args"
run_pl
check "args change: the publish exits 0" "$rc" "0"
check "args change: only sindri-server is published" "$(pubs)" "sindri-server "
check "args change: sindri-server's recorded hash changed" "$(differs "$SH" "$(cat "$B/$NB/inputs/sindri-server.sha256")")" "yes"
unset AW_HEAVY_TEST_PATH

# A killed publish leaves its tree, sdk tree, verify dir and stage. The next publish removes them, including
# when the build is already current (that path returns before it would have compiled anything).
CACHE="$AW_STATE_DIR/cache/install-cs"
mkdir -p "$CACHE/tree.orphan" "$CACHE/sdk-tree.orphan" "$CACHE/verify.orphan" "$B/.stage.dead"
echo leak > "$CACHE/tree.orphan/big"
diskout="$(bash "$INSTALL" --publish 2>&1)"
check "a current build still short-circuits" "$(printf '%s\n' "$diskout" | grep -c '^install-cs: build .* is current$')" "1"
check "a dead publish tree is removed" "$([ -d "$CACHE/tree.orphan" ] && echo yes || echo no)" "no"
check "a dead sdk tree is removed" "$([ -d "$CACHE/sdk-tree.orphan" ] && echo yes || echo no)" "no"
check "a dead verify dir is removed" "$([ -d "$CACHE/verify.orphan" ] && echo yes || echo no)" "no"
check "a dead stage is removed" "$([ -e "$B/.stage.dead" ] && echo yes || echo no)" "no"

# A publish that has made the lock folder but not yet written its pid is live: a second run must not take the
# lock over and remove that publish's scratch (review of #4243).
mkdir -p "$B/.lock" "$CACHE/tree.starting" "$B/.stage.starting"
diskout="$(bash "$INSTALL" --publish 2>&1)"
check "a lock without a pid: the build is still reported current" "$(printf '%s\n' "$diskout" | grep -c '^install-cs: build .* is current$')" "1"
check "a lock without a pid stays" "$([ -d "$B/.lock" ] && echo yes || echo no)" "yes"
check "a lock without a pid: the starting publish keeps its tree" "$([ -d "$CACHE/tree.starting" ] && echo yes || echo no)" "yes"
check "a lock without a pid: the starting publish keeps its stage" "$([ -e "$B/.stage.starting" ] && echo yes || echo no)" "yes"
rmdir "$B/.lock" "$CACHE/tree.starting" "$B/.stage.starting" 2> /dev/null

# The toolkit pack of a run whose build is current holds the lock, so a second run's reclaim leaves its sdk-tree
# alone (review of #4243). An empty feed stamp makes this run pack.
: > "$AW_SINDRI_HOME/sdk/packages/.sdk-stamp"
: > "$FAKE_LOG"
diskout="$(bash "$INSTALL" --publish 2>&1)"
check "a current build that packs: nothing is published" "$(pubs)" ""
check "a current build that packs: the pack holds the lock" "$(grep -c '^pack .* lock=yes$' "$FAKE_LOG" | tr -d ' ')" "1"
check "a current build that packs: the lock is released after" "$([ -e "$B/.lock" ] && echo yes || echo no)" "no"
check "a current build that packs: no sdk tree is left" "$(ls -d "$CACHE"/sdk-tree.* 2> /dev/null | wc -l | tr -d ' ')" "0"

# The next binary must not be published beside the previous one's bin/ or its NativeAOT object file.
echo "<!-- disk -->" >> "$REPO/Directory.Build.props"
: > "$FAKE_LOG"
diskout="$(FAKE_TRACK_DISK=1 bash "$INSTALL" --publish 2>&1)"; drc=$?
check "dropping the previous publish's bin and object file: the publish exits 0" "$drc" "0"
unset FAKE_TRACK_DISK

# ilc's "No space left on device" is reported as the disk being full, not only as a tail of the compiler log.
echo "<!-- disk full -->" >> "$REPO/Directory.Build.props"
: > "$FAKE_LOG"
diskout="$(FAKE_ENOSPC=sindri-ui bash "$INSTALL" --publish 2>&1)"; drc=$?
check "a full disk while publishing sindri-ui exits 1" "$drc" "1"
has "a full disk names the disk, not only the compiler" "$diskout" "the disk is full (No space left on device) while publishing sindri-ui"
has "a full disk still names the binary that failed" "$diskout" "publishing sindri-ui failed"

# #4247: a lock folder without a pid, left by a run killed between its mkdir and its pid write, made every later publish wait
# forever. An old one (mtime over 60 s) is taken over; a fresh one may still be a run about to write its pid, so it is waited for.
mkdir -p "$B/.lock"; touch_ago "$B/.lock" "5 minutes ago"
bump "<!-- old pidless lock -->"
lockout="$(timeout 60 bash "$INSTALL" --publish 2>&1)"; lrc=$?
check "an old lock without a pid: the publish ends and exits 0" "$lrc" "0"
check "an old lock without a pid: the lock is released after" "$([ -e "$B/.lock" ] && echo yes || echo no)" "no"

mkdir -p "$B/.lock"
bump "<!-- fresh pidless lock -->"
: > "$FAKE_LOG"
lockout="$(timeout 4 bash "$INSTALL" --publish 2>&1)"; lrc=$?
check "a fresh lock without a pid: the publish is still waiting" "$lrc" "124"
has "a fresh lock without a pid: the publish says it waits" "$lockout" "waiting for another install-cs publish"
check "a fresh lock without a pid: nothing is published" "$(pubs)" ""
check "a fresh lock without a pid stays" "$([ -d "$B/.lock" ] && echo yes || echo no)" "yes"
rmdir "$B/.lock" 2> /dev/null

# A waiter that ends (Ctrl-C, a kill) must not remove the holder's lock: its EXIT trap removes only a lock it took (#4247).
sleep 300 & holder=$!
mkdir -p "$B/.lock"; echo "$holder" > "$B/.lock/pid"
bump "<!-- held lock -->"
bash "$INSTALL" --publish > "$WORK/waiter.log" 2>&1 & waiter=$!
for _ in $(seq 1 100); do grep -q "waiting for another install-cs publish" "$WORK/waiter.log" && break; sleep 0.1; done
kill -TERM "$waiter" 2> /dev/null; wait "$waiter" 2> /dev/null
check "a waiter killed by a signal: the holder's lock folder stays" "$([ -d "$B/.lock" ] && echo yes || echo no)" "yes"
check "a waiter killed by a signal: the lock still names the holder" "$(cat "$B/.lock/pid" 2> /dev/null)" "$holder"
kill "$holder" 2> /dev/null; wait "$holder" 2> /dev/null
find "$B/.lock" -delete 2> /dev/null

# #4279: two waiters that both saw one stale lock. The first takes it over and publishes; the second must not remove the
# first one's new lock and publish beside it. The test seam holds each waiter between "saw stale" and the takeover, so the
# first is let go, holds the lock (each publish takes 0.5 s), and only then is the second let go.
mkdir -p "$B/.lock"; touch_ago "$B/.lock" "5 minutes ago"
bump "<!-- two waiters on one stale lock -->"
: > "$FAKE_LOG"
P="$WORK/stale-pause"
AW_INSTALL_CS_TEST_STALE_PAUSE="$P" FAKE_SLOW_SECS=0.5 bash "$INSTALL" --publish > "$WORK/w1.log" 2>&1 & w1=$!
AW_INSTALL_CS_TEST_STALE_PAUSE="$P" FAKE_SLOW_SECS=0.5 bash "$INSTALL" --publish > "$WORK/w2.log" 2>&1 & w2=$!
for _ in $(seq 1 100); do [ -e "$P.$w1.seen" ] && [ -e "$P.$w2.seen" ] && break; sleep 0.1; done
check "two waiters: both saw the stale lock" "$([ -e "$P.$w1.seen" ] && [ -e "$P.$w2.seen" ] && echo yes || echo no)" "yes"
: > "$P.$w1.go"
for _ in $(seq 1 100); do [ "$(cat "$B/.lock/pid" 2> /dev/null)" = "$w1" ] && break; sleep 0.1; done
check "two waiters: the first holds the lock" "$(cat "$B/.lock/pid" 2> /dev/null)" "$w1"
: > "$P.$w2.go"
wait "$w1"; r1=$?; wait "$w2"; r2=$?
check "two waiters: the first exits 0" "$r1" "0"
check "two waiters: the second exits 0" "$r2" "0"
# A run that starts publishing beside another can also lose its tree to the other's scratch reclaim, so count the runs
# that started, not only the publishes that finished.
check "two waiters: exactly one run started publishing" "$(cat "$WORK/w1.log" "$WORK/w2.log" | grep -c '^install-cs: publishing sindri$')" "1"
check "two waiters: exactly one publish ran" "$(grep -c '^sindri rev=' "$FAKE_LOG")" "1"
check "two waiters: the lock is released after" "$([ -e "$B/.lock" ] && echo yes || echo no)" "no"

# #4578: -dirty is per binary. A binary's inputs/<name>.rev ends in -dirty only when a file under its own pathspecs (its .paths) is
# uncommitted or untracked; build-info keeps the whole build's stamp. Each case publishes into a fresh state dir, so all ten publish.
g add -A; ccommit -m "clean tree for the per-binary -dirty rows"
HEADC="$(g rev-parse HEAD)"
dirty_case() { # dirty_case <label>: publish into a fresh state dir; DB is its build dir
  export AW_STATE_DIR="$WORK/state-dirty-$1"; B="$AW_STATE_DIR/bin/cs"
  : > "$FAKE_LOG"; out="$(bash "$INSTALL" --publish 2>&1)"; rc=$?
  DB="$B/$(stamps | tr -d ' ')"
}
dirty_revs() { grep -l -- '-dirty$' "$DB"/inputs/*.rev 2> /dev/null | xargs -n1 basename 2> /dev/null | sed 's/\.rev$//' | LC_ALL=C sort | tr '\n' ' '; }

dirty_case clean
check "per-binary -dirty: a clean tree publishes" "$rc" "0"
check "per-binary -dirty: a clean tree stamps no binary -dirty" "$(dirty_revs)" ""
check "per-binary -dirty: a clean tree stamps each binary with the commit" "$(cat "$DB"/inputs/*.rev | sort -u)" "$HEADC"

echo 'class U {}' > "$REPO/src/Judge/Aw.Judge.Host/Untracked.cs"
dirty_case judge
check "per-binary -dirty: an untracked file under src/Judge publishes" "$rc" "0"
check "per-binary -dirty: aw-readiness's inputs don't hold src/Judge" "$(grep -c '^src/Judge' "$DB/inputs/aw-readiness.paths")" "0"
check "per-binary -dirty: an untracked file under src/Judge stamps only judge" "$(dirty_revs)" "judge "
check "per-binary -dirty: judge's .rev is the commit with -dirty" "$(cat "$DB/inputs/judge.rev")" "$HEADC-dirty"
check "per-binary -dirty: aw-readiness's .rev is the bare commit" "$(cat "$DB/inputs/aw-readiness.rev")" "$HEADC"
check "per-binary -dirty: build-info keeps the whole build's stamp" "$(grep '^commit=' "$DB/build-info")" "commit=$HEADC-dirty"
has "per-binary -dirty: says judge is stamped -dirty" "$out" "judge is stamped $HEADC-dirty"
check "per-binary -dirty: says no other binary is stamped -dirty" "$(printf '%s\n' "$out" | grep -c ' is stamped .*-dirty: ')" "1"
rm -f "$REPO/src/Judge/Aw.Judge.Host/Untracked.cs"

bump "<!-- a root build file every binary reads -->"
dirty_case root
check "per-binary -dirty: Directory.Build.props is in every binary's inputs" "$(grep -lx 'Directory.\*' "$DB"/inputs/*.paths | wc -l | tr -d ' ')" "10"
check "per-binary -dirty: a change to a root build file stamps every binary" "$(dirty_revs)" "$ALL10"
g checkout -q -- Directory.Build.props

[ "$fail" = 0 ] && echo "all install-cs tests passed" || { echo "install-cs tests FAILED"; exit 1; }
