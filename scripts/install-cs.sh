#!/usr/bin/env bash
# scripts/install-cs.sh — the one install of the toolkit's C# binaries (cutover spec §7.1): publish them for this platform
# into a stamped build directory, then link small wrappers for them into CLAUDE_LOCAL_BIN. Until the switch PR, nothing
# calls it (setup.sh, the providers, launchd): it is run by its test and by hand.
#
#   install-cs.sh [--publish | --link] [--rebuild] [--dry-run]
#   --publish   the publish steps only (SDK, temporal, publish, verify, prune); `current` and the wrappers are not touched
#   --link      switch bin/cs/current to this source's build (which must exist), write the wrappers, install the browser
#   neither     both
#   --rebuild   publish again although a build matches the source
#   --dry-run   print what would happen, write nothing
#   Exit 0 done or current; 1 failed (a failed --publish changes nothing on PATH or in `current`); 2 usage.
#   Output lines start `install-cs:`, no colour. Bash 3.2 compatible (macOS /bin/bash).
#
# Builds live in $AW_STATE_DIR/bin/cs/<stamp>/ (the stamp hashes the SDK pin, the platform, the commit, and every tracked and
# untracked source file the publishes read), `bin/cs/current` is the symlink --link switches (atomically).
# Only the binaries whose inputs changed are published (#3041). Each binary has its own input set: the project dirs of its project and
# of every project it references (the ProjectReference closure), the root build files, and the few files outside src/ that the
# projects embed (scripts/lib/sindri-build-inputs.sh). A build keeps the hash of each binary's inputs (inputs/<name>.sha256), the
# top-level files its publish made (inputs/<name>.files) and the commit it was made at (inputs/<name>.rev; <commit>-dirty only when a file
# under that binary's own inputs is uncommitted or untracked, #4578, while build-info and -p:SourceRevisionId carry the whole build's
# stamp). A publish compares each
# hash with the one in the build `current` names; a binary that matches is copied from that build (`install-cs: reusing judge from
# <stamp>`) in the same order as a publish, so the first file of a name still wins (sindri-ui's libSkiaSharp.so). The stamp still
# covers everything, so a change to scripts/heavy.sh alone makes a new build dir whose binaries are all copies. --rebuild, a first
# build, and a `current` build made before this (no inputs/ folder) publish all ten. Each publish still takes its own heavy slot. The newest two
# builds are kept, plus the one `current` names, and any build a running control plane executes (the pid in control.json,
# alive, its command line naming the build dir) or a live `sindri session wrap` runs from (issue 6025: the wrap still loads
# files of its build): that one is neither pruned nor rebuilt (it says to run `sindri stop`).
# A publish while a control plane runs first lists the open agent runs (scripts/lib/sindri-open-runs.sh). They keep running
# when that Sindri stops (issue 6025), so it does not ask. A Sindri from before that change still ends them with its stop:
# then, and when the running build's own commit doesn't say, it asks go/wait/stop on a terminal, and stops without one
# unless AW_SINDRI_STOP_OK=1.
# One publish at a time per state dir (a lock dir holding the owner's pid, made in one rename; a dead owner's lock, and
# a pidless one older than 60 s, is taken over).
# A killed publish leaves tree.*, sdk-tree.*, verify.* and .stage.* (its EXIT trap never ran). The next publish
# removes them while it holds the lock, including when the build is already current. The toolkit pack holds the same
# lock, so its sdk-tree is never taken for a dead one. Between binaries the publish removes the
# previous publish's bin/ and any NativeAOT .o, so the next object file (sindri-ui.o is the large one) is not written
# beside them. A publish that dies with "No space left on device" says the disk is full.
#
# Binaries (all published from a copy of the sources, under the box-wide heavy slot when it exists, so the checkout's lock
# files never change):
#   sindri       src/Sindri/Aw.Sindri.Cli         NativeAOT: the command line. It hands `serve` and the verbs that run in the server to sindri-server beside it
#   sindri-server  src/Sindri/Aw.Sindri.Host      framework-dependent (the Temporal worker cannot be trimmed), ReadyToRun; no wrapper: sindri starts it from beside itself
#   sindri-ui    src/Sindri/Aw.Sindri.Ui.Desktop  NativeAOT, with its native libraries
#   sindri-code-runner  src/Sindri/Aw.Sindri.CodeRunner  framework-dependent (it loads an assembly the control plane compiled); no wrapper: sindri starts it from beside itself
#   judge        src/Judge/Aw.Judge.Host          NativeAOT, with libe_sqlite3.* beside it
#   aw-packets   src/Packets/Aw.Packets.App       NativeAOT
#   bugfix-state src/BugFix/Aw.BugFix.Host        NativeAOT
#   aw-hook      src/Hooks/Aw.Hooks.Host          NativeAOT, symlinked directly via link_through_current (no bash wrapper)
#   ui-evidence  src/Evidence/Aw.Evidence.Host    framework-dependent
#   aw-readiness src/Readiness/Aw.Readiness.App   NativeAOT
# aw-meta is not here: it stays opt-in through scripts/install-meta.sh.
#
# Every published binary answers one state-free call before the build is made a candidate ("install didn't take" otherwise):
#   sindri `help` and `mcp register --help` (the second one runs in sindri-server); judge `health` (scratch AW_STATE_DIR, rules only); ui-evidence `version` (names the commit); aw-packets,
#   bugfix-state and aw-readiness have no help or version route, so a no-argument call must exit below 126 with a usage line
#   (scratch AW_STATE_DIR); sindri-ui is checked by presence only (any argument opens a window).
#
# Wrappers (~/.local/bin/{sindri,judge,bugfix-state,ui-evidence,aw-packets,aw-readiness}, each written to a temp file and
# moved over any TS wrapper of the same name): export DOTNET_ROOT and exec bin/cs/current/<name> by its resolved path. The
# `sindri` wrapper also exports AW_SINDRI_JUDGE, AW_PACKETS_BIN and AW_UI_EVIDENCE_BIN (unless the caller set them), so bare
# `sindri` finds sindri-ui next to it. A wrapper never publishes.
#
# The heavy-job wrapper: scripts/heavy.sh is copied into each build as <build>/heavy (mode 755; part of the stamp, checked by verify), and
# --link points $AW_STATE_DIR/bin-r1b/heavy at bin/cs/current/heavy, so the link never resolves into a git working tree (a checkout of an
# older commit or a swept worktree cannot take it away) and changes only on an install. config/lib/heavy-config.sh rides along as <build>/heavy-config.sh (heavy sources it from its own folder). --link refuses a build without a heavy or its heavy-config.sh. A real
# file already at bin-r1b/heavy is moved to heavy.pre-repo (never deleted; a later one gets a timestamp suffix). --publish alone does
# not touch the link.
#
# The meta gate's slot reserve works the same way: scripts/meta-gate-reserve.sh is copied into each build as <build>/meta-gate-reserve
# (mode 755, part of the stamp, checked by verify), --link points $AW_STATE_DIR/bin-r1b/meta-gate-reserve at
# bin/cs/current/meta-gate-reserve, refuses a build without it, and moves a real file there to meta-gate-reserve.pre-repo.
# The command catalog reader (#4221) too: scripts/aw-commands.sh is copied into each build as <build>/aw-commands and
# config/commands.toolkit.json as <build>/commands.json (the toolkit catalog it reads from its own folder), both part of the
# stamp, and --link points <link dir>/aw-commands (~/.local/bin by default) at bin/cs/current/aw-commands, moving a real file
# there to aw-commands.pre-repo. A tree without scripts/aw-commands.sh ships neither and gets no link.
# The bounded command runner (#4237) too: scripts/aw-run.sh is copied into each build as <build>/aw-run (mode 755, part of the
# stamp), and --link points <link dir>/aw-run (~/.local/bin by default) at bin/cs/current/aw-run, moving a real file there to
# aw-run.pre-repo. A tree without scripts/aw-run.sh ships none and gets no link.
#
# The read-only PR watcher (#4221) rides along too, but optionally: when the checkout has scripts/aw-pr-watch.sh it is copied
# into the build as <build>/aw-pr-watch (mode 755, part of the stamp, checked by verify), and --link points
# $CLAUDE_LOCAL_BIN/aw-pr-watch (default ~/.local/bin, beside the wrappers) at bin/cs/current/aw-pr-watch. A build without it
# links nothing and is not refused.
#
# The toolkit SDK (src/Toolkit/Aw.Sindri.Toolkit, package id Aw.Sindri.Toolkit): after the publish step (also when the build is
# current) it is `dotnet pack`ed from a copy of the sources into the folder feed $AW_SINDRI_SDK_FEED (default
# $AW_SINDRI_HOME/sdk/packages) as version 0.1.0-local.<UTC yyyyMMddHHmmss>, but only when its own inputs (src/Toolkit and the
# root build files; the SDK has no Aw.Kernel dependency) changed since the stamp in <feed>/.sdk-stamp. The two
# newest packages stay in the feed. Toolkits made by /new-toolkit restore it from there (floating 0.1.0-local.*). A checkout
# without src/Toolkit/Aw.Sindri.Toolkit skips the step. `--dry-run` prints it. --link does not pack.
#
# Environment: AW_STATE_DIR (default ~/.agentic-workflow), CLAUDE_LOCAL_BIN (default ~/.local/bin), DOTNET_ROOT,
#   AW_SINDRI_HOME (control.json for the running-serve guard; default $AW_STATE_DIR/sindri-app),
#   AW_SINDRI_SDK_FEED (the toolkit SDK folder feed; default $AW_SINDRI_HOME/sdk/packages),
#   AW_CS_SKIP_DOWNLOADS=1 skip the network steps (SDK install, temporal fetch, Chromium); the test's seam.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
root="$(cd "$here/.." && pwd -P)"

say() { echo "install-cs: $*"; }
warn() { echo "install-cs: warning: $*" >&2; }
die() { echo "install-cs: $*" >&2; exit 1; }
usage() { echo "usage: install-cs.sh [--publish | --link] [--rebuild] [--dry-run]" >&2; exit 2; }

do_publish=1 do_link=1 rebuild=0 dry=0 mode=0
for a in "$@"; do
  case "$a" in
    --publish) do_link=0; mode=$((mode + 1)) ;;
    --link) do_publish=0; mode=$((mode + 1)) ;;
    --rebuild) rebuild=1 ;;
    --dry-run) dry=1 ;;
    *) usage ;;
  esac
done
[ "$mode" -le 1 ] || usage
if [ "$do_publish" = 0 ] && [ "$rebuild" = 1 ]; then usage; fi

state="${AW_STATE_DIR:-$HOME/.agentic-workflow}"
base="$state/bin/cs"
cache="$state/cache/install-cs"
heavy="$state/bin-r1b/heavy"
reserve="$state/bin-r1b/meta-gate-reserve"
link_dir="${CLAUDE_LOCAL_BIN:-$HOME/.local/bin}"
pr_watch="$link_dir/aw-pr-watch"
skip_dl="${AW_CS_SKIP_DOWNLOADS:-0}"
BINARIES=(sindri judge bugfix-state ui-evidence aw-packets aw-readiness)

case "$(uname -s)/$(uname -m)" in
  Darwin/arm64) platform=osx-arm64 ;; Darwin/x86_64) platform=osx-x64 ;;
  Linux/aarch64 | Linux/arm64) platform=linux-arm64 ;; Linux/x86_64) platform=linux-x64 ;;
  *) die "unsupported platform $(uname -s)/$(uname -m)" ;;
esac
sdk="$(sed -n 's/.*"version": *"\([^"]*\)".*/\1/p' "$root/global.json" | head -1)"
[ -n "$sdk" ] || die "no sdk version in $root/global.json"

# The stamp: what the build is made of.
commit="$(git -C "$root" rev-parse --verify -q HEAD 2> /dev/null || true)"
[ -n "$commit" ] || die "the C# binaries can only be published from a git checkout"
# shellcheck source=lib/sindri-build-inputs.sh
source "$here/lib/sindri-build-inputs.sh"
if [ -f "$here/lib/install-desktop-app.sh" ]; then
  # shellcheck source=lib/install-desktop-app.sh
  source "$here/lib/install-desktop-app.sh"
fi
PATHSPECS=("${SINDRI_BUILD_PATHSPECS[@]}" src/Evidence src/BugFix src/Hooks src/Readiness scripts/heavy.sh scripts/meta-gate-reserve.sh scripts/aw-commands.sh config/commands.toolkit.json scripts/aw-run.sh scripts/aw-pr-watch.sh scripts/aw-evolution.py scripts/evolution config/lib/heavy-config.sh scripts/lib/install-desktop-app.sh)
sha256() { shasum -a 256 2> /dev/null || sha256sum; }
# hash_list <list> <header line>...: sha256 (16 hex) of the header lines, the file list and git's hash of each listed file. A git that
# dies (killed under memory pressure) stops the script with a message; piped into sha256 it ended the script silently (#3218).
hash_list() {
  local list="$1" hashes
  shift
  hashes="$(mktemp "${TMPDIR:-/tmp}/install-cs-hash.XXXXXX")"
  (cd "$root" && git hash-object --stdin-paths < "$list") > "$hashes" \
    || { rm -f "$hashes"; die "git hash-object failed while hashing the build inputs (git ended with an error; run it again)"; }
  { printf '%s\n' "$@"; cat "$list" "$hashes"; } | sha256 | cut -c1-16
  rm -f "$hashes"
}
inputs="$(mktemp "${TMPDIR:-/tmp}/install-cs-inputs.XXXXXX")"
# a tracked file deleted in the working tree is left out: it isn't part of the build, and tar would fail on it
# A git that dies in the stamp (ls-files, status) stops the script with a message, never silently or as a wrong "clean" (#3218).
git -C "$root" ls-files -z --cached --others --exclude-standard -- "${PATHSPECS[@]}" > "$inputs.z" \
  || { rm -f "$inputs" "$inputs.z"; die "git ls-files failed while stamping the build (git ended with an error; run it again)"; }
while IFS= read -r -d '' f; do if [ -f "$root/$f" ]; then printf '%s\n' "$f"; fi; done < "$inputs.z" | LC_ALL=C sort -u > "$inputs"
rm -f "$inputs.z"
[ -s "$inputs" ] || die "no build inputs found under $root"
stamp="$(hash_list "$inputs" "$sdk" "$platform" "$commit")"
dirty=""
status="$(git -C "$root" status --porcelain -- "${PATHSPECS[@]}" 2> /dev/null)" \
  || { rm -f "$inputs"; die "git status failed while stamping the build (git ended with an error; run it again)"; }
if [ -n "$status" ]; then dirty="-dirty"; fi
revision="$commit$dirty"

lock="" lock_new="" stage="" tree="" ptree="" interrupted=""
cleanup() {
  trap '' INT TERM
  if declare -F aw_desktop_cleanup > /dev/null 2>&1; then aw_desktop_cleanup; fi
  rm -f "$inputs" 2> /dev/null || true
  if [ -n "$lock_new" ]; then rm -rf "$lock_new" 2> /dev/null || true; fi
  if [ -n "$stage" ]; then rm -rf "$stage" "$stage".* 2> /dev/null || true; fi
  if [ -n "$tree" ]; then rm -rf "$tree" 2> /dev/null || true; fi
  if [ -n "$ptree" ]; then rm -rf "$ptree" 2> /dev/null || true; fi
  if [ -n "$lock" ]; then rm -rf "$lock" 2> /dev/null || true; fi
}
on_interrupt() {
  [ -n "$interrupted" ] && exit "$1"
  interrupted="$1"
  echo "install-cs: interrupted" >&2
  exit "$1"
}
trap cleanup EXIT
trap 'on_interrupt 130' INT
trap 'on_interrupt 143' TERM

built() { # $1 = a stamp: a complete build is a build-info file written last
  [ -f "$base/$1/build-info" ]
}
# A build a running control plane executes: the pid in control.json, alive, whose command line (ps) names the build dir.
# The running control plane (#1032). serve writes control.json as one compact line, {"url":..,"pid":N,"epoch":..,
# "temporal":{"pid":M,..}}: the serve's pid is the TOP-LEVEL one, never the Temporal server's. (Same helper as
# cutover-clean-ts.sh; the two scripts are copied alone in their tests, so it is repeated, not sourced.)
control="${AW_SINDRI_HOME:-$state/sindri-app}/control.json"
serve_pid() { # the live serve pid, or nothing
  local pid
  [ -f "$control" ] || return 0
  pid="$(jq -r '.pid // empty' "$control" 2> /dev/null || true)"
  if [ -z "$pid" ]; then
    pid="$(tr -d '\n' < "$control" | sed -E 's/"temporal"[ ]*:.*//' | sed -nE 's/.*"pid"[ ]*:[ ]*([0-9]+).*/\1/p' | head -n 1)"
  fi
  case "$pid" in ''|*[!0-9]*) return 0 ;; esac
  if kill -0 "$pid" 2> /dev/null; then echo "$pid"; fi
}
# Every ps here has -ww: without it ps cuts each line at COLUMNS (Linux, also into a pipe) or at the window's width or 79
# columns (macOS), a long build path loses its end, and a build in use reads as free.
serve_cmd() { # $1 = pid: its executable (Linux, " (deleted)" stripped) and its command line, one per line
  local exe=""
  if [ -d /proc/self ]; then exe="$(readlink "/proc/$1/exe" 2> /dev/null || true)"; exe="${exe% (deleted)}"; fi
  printf '%s\n%s\n' "$exe" "$(ps -ww -o args= -p "$1" 2> /dev/null || true)"
}
# names_build <text> <stamp>: the text names a file of that build, by the path as written or by its physical one (the
# wrapper starts Sindri by `pwd -P`, so behind a linked state folder only that one shows).
base_real="$(cd "$base" 2> /dev/null && pwd -P || true)"
names_build() {
  case "$1" in *"$base/$2/"*) return 0 ;; esac
  [ -n "$base_real" ] || return 1
  case "$1" in *"$base_real/$2/"*) return 0 ;; *) return 1 ;; esac
}
wrap_uses() { # $1 = a stamp: does a live `sindri session wrap` run from it (issue 6025)? The wrap still loads files of its
  # build, also after a newer build became current. Reads the process list only. In doubt the build is in use: when the
  # process list can't be read, every build counts as used, so nothing is pruned or rebuilt.
  local pid args list
  list="$("${AW_INSTALL_CS_PS:-ps}" -ww -A -o pid=,args= 2> /dev/null)" || return 0
  [ -n "$list" ] || return 0
  while read -r pid args; do
    case "$args" in *" session wrap "*) ;; *) continue ;; esac
    # the list's own line first: a second ps that fails must not make the build free
    if names_build "$args" "$1" || names_build "$(serve_cmd "$pid")" "$1"; then return 0; fi
  done <<< "$list"
  return 1
}
serve_uses() { # $1 = a stamp: does the running control plane execute from it?
  local pid
  pid="$(serve_pid)"
  [ -n "$pid" ] || return 1
  names_build "$(serve_cmd "$pid")" "$1"
}
in_use() { # $1 = a stamp: does the running control plane, or a live session wrap, execute from it?
  serve_uses "$1" || wrap_uses "$1"
}
running_build() { # the build dir name the running control plane executes from (bin/cs or the pre-cutover bin/sindri-app), or nothing
  local pid cmd rest root_dir
  pid="$(serve_pid)"
  [ -n "$pid" ] || return 0
  cmd="$(serve_cmd "$pid")"
  for root_dir in "$base" "$state/bin/sindri-app"; do
    case "$cmd" in
      *"$root_dir/"*)
        rest="${cmd#*"$root_dir/"}"
        echo "${rest%%/*}"
        return 0 ;;
    esac
  done
}
current_stamp() { # the stamp `current` names
  if [ -L "$base/current" ]; then basename "$(readlink "$base/current")"; fi
}
rename_over() { # rename_over <tmp> <final>: an atomic replace (rename(2)), also over a symlink to a directory
  perl -e 'rename($ARGV[0], $ARGV[1]) or die "rename: $!\n"' "$1" "$2"
}

# --- per-binary inputs (#3041) ---------------------------------------------------------------------------------------
normpath() { # normpath a/b/../c -> a/c (a path made of / segments; no symlinks looked at)
  local out="" part oldifs="$IFS"
  IFS=/; set -f
  for part in $1; do
    case "$part" in
      '' | .) ;;
      ..) case "$out" in */*) out="${out%/*}" ;; *) out="" ;; esac ;;
      *) out="${out:+$out/}$part" ;;
    esac
  done
  set +f; IFS="$oldifs"
  printf '%s' "$out"
}
project_dirs() { # project_dirs <csproj, relative to the checkout>: the project dir of it and of every project it references, transitively
  local todo="$1" seen="" p d r dirs=""
  while [ -n "$todo" ]; do
    # shellcheck disable=SC2086  # paths here hold no space or glob character
    set -- $todo; p="$1"; shift; todo="$*"
    case " $seen " in *" $p "*) continue ;; esac
    seen="$seen $p"
    d="$(dirname "$p")"
    case " $dirs " in *" $d "*) ;; *) dirs="$dirs $d" ;; esac
    [ -f "$root/$p" ] || continue
    # Include paths are relative to the csproj and may use backslashes
    for r in $(sed -n 's/.*<ProjectReference[^>]*Include="\([^"]*\)".*/\1/p' "$root/$p" | tr '\\' '/' | tr -d '\r'); do
      todo="$todo $(normpath "$d/$r")"
    done
  done
  printf '%s\n' $dirs
}
input_specs() { # input_specs <csproj>: the git pathspecs of one binary's inputs, one per line: the root build files, the project dir of it
  # and of every project it references, and the files outside src/ those projects embed. Recorded as inputs/<name>.paths, so aw-meta
  # health can tell whether origin/main changed them since the build (#4249).
  local d
  {
    printf '%s\n' "${ROOT_BUILD_INPUTS[@]}"
    for d in $(project_dirs "$1"); do
      printf '%s\n' "$d"
      case "$d" in
        src/Sindri | src/Sindri/*) printf '%s\n' "${SINDRI_EXTRA_INPUTS[@]}" ;;
        src/Judge | src/Judge/*) printf '%s\n' "${JUDGE_EXTRA_INPUTS[@]}" ;;
      esac
    done
  } | awk '!seen[$0]++'
}
input_hash() { # input_hash <csproj> [<publish arg>...]: the hash of one binary's inputs, made as the stamp is: SDK, platform, its
  # publish arguments (#3727: a new one, such as ReadyToRun, must publish it again), the files and their git hashes
  local proj="$1" list s specs=()
  shift
  while IFS= read -r s; do specs+=("$s"); done < <(input_specs "$proj")
  list="$(mktemp "${TMPDIR:-/tmp}/install-cs-bin.XXXXXX")"
  # A git that dies here (killed under memory pressure) stops the publish with a message; it never ends the script silently (#3218).
  git -C "$root" ls-files -z --cached --others --exclude-standard -- "${specs[@]}" > "$list.z" \
    || { rm -f "$list" "$list.z"; die "git ls-files failed while hashing the inputs of $proj (git ended with an error; run it again)"; }
  while IFS= read -r -d '' f; do if [ -f "$root/$f" ]; then printf '%s\n' "$f"; fi; done < "$list.z" | LC_ALL=C sort -u > "$list"
  rm -f "$list.z"
  hash_list "$list" "$sdk" "$platform" "$@"
  rm -f "$list"
}

# Dead scratch from a killed install-cs. Call only while this process holds $lock: another publish's tree is live
# until that process exits. $tree and $stage, when set, belong to this process and stay.
reclaim_scratch() {
  local d
  [ -d "$cache" ] || return 0
  for d in "$cache"/tree.* "$cache"/sdk-tree.* "$cache"/verify.*; do
    [ -d "$d" ] || continue
    [ -n "$tree" ] && [ "$d" = "$tree" ] && continue
    rm -rf "$d"
  done
  # make_lock's temp folder, or take_over's renamed stale lock, of a killed run. A live run's is a few ms old, so only
  # one older than 60 s goes.
  for d in "$base"/.lock-new.* "$base"/.lock-dead.*; do
    [ -d "$d" ] || continue
    [ -n "$(find "$d" -maxdepth 0 -mmin +1 2> /dev/null)" ] || continue
    rm -rf "$d"
  done
  for d in "$base"/.stage.*; do
    [ -e "$d" ] || continue
    if [ -n "$stage" ] && { [ "$d" = "$stage" ] || [ "${d#"$stage".}" != "$d" ]; }; then continue; fi
    rm -rf "$d"
  done
}

# Renames folder $1 to $2 in one rename(2), which fails when $2 is a folder with anything in it. GNU mv has -T for
# that; BSD mv (macOS) has no -T and would move $1 into $2, so perl's rename does it there.
rename_dir() {
  if mv --version > /dev/null 2>&1; then
    mv -T "$1" "$2" 2> /dev/null
  else
    perl -e 'rename($ARGV[0], $ARGV[1]) or exit 1' "$1" "$2" 2> /dev/null
  fi
}

# Makes the publish lock $1 in one step (#4247): a temp folder holding this pid is renamed to $1, so no lock is ever
# seen without its pid. rename(2) replaces an empty folder, so an existing $1 (a pidless lock of an older install-cs)
# is checked for first. Exit 1 when $1 exists, 2 when the lock could not be made at all.
make_lock() {
  local lk="$1"
  [ ! -e "$lk" ] || return 1
  lock_new="$(mktemp -d "$base/.lock-new.XXXXXX")" || return 2
  echo $$ > "$lock_new/pid" || { rm -rf "$lock_new"; lock_new=""; return 2; }
  if rename_dir "$lock_new" "$lk"; then lock_new=""; return 0; fi
  rm -rf "$lock_new"; lock_new=""
  if [ -e "$lk" ]; then return 1; fi
  return 2
}

# Whether lock $1 may be taken over: its pid is dead, or it has no pid and is older than 60 s. A lock without a pid
# comes from an older install-cs killed between its mkdir and its pid write; a fresh one may still be such a run, so
# it is waited for like a live one.
lock_stale() {
  local lk="$1" owner
  owner="$(cat "$lk/pid" 2> /dev/null || true)"
  if [ -n "$owner" ]; then
    ! kill -0 "$owner" 2> /dev/null
    return
  fi
  [ -d "$lk" ] && [ -n "$(find "$lk" -maxdepth 0 -mmin +1 2> /dev/null)" ]
}

# Takes over the stale lock $1; 0 when this call removed it (#4279). Two waiters can both see one stale lock, and if each
# removed it, the second would remove the first one's new lock and both would publish. So the takeover runs under a second
# lock, .lock-takeover (a plain mkdir, held for milliseconds), and checks again under it: only a lock that is still stale is
# renamed aside to .lock-dead.<pid> (one rename, so one waiter moves it) and removed. A loser goes back to waiting.
take_over() {
  local lk="$1" mx="$base/.lock-takeover" dead="$base/.lock-dead.$$" rc=1
  if ! mkdir "$mx" 2> /dev/null; then
    # One older than 60 s was left by a run killed while it held it; the next takeover gets it.
    if [ -n "$(find "$mx" -maxdepth 0 -mmin +1 2> /dev/null)" ]; then rmdir "$mx" 2> /dev/null; fi
    return 1
  fi
  if lock_stale "$lk" && rename_dir "$lk" "$dead"; then
    rm -rf "$dead"; rc=0
  fi
  rmdir "$mx" 2> /dev/null
  return "$rc"
}

# Wait for the publish lock and take it; a stale lock (lock_stale) is taken over (take_over). $lock is set only once the lock is
# this run's, so a run that ends while it waits never removes the holder's lock in its EXIT trap (#4247).
take_lock() {
  local lk="$base/.lock" owner rc
  mkdir -p "$base"
  while :; do
    rc=0; make_lock "$lk" || rc=$?
    if [ "$rc" = 0 ]; then break; fi
    if [ "$rc" = 2 ]; then die "could not make the publish lock $lk (mktemp or rename failed in $base)"; fi
    if lock_stale "$lk"; then
      # Test seam (scripts/tests/install-cs.test.sh, #4279): hold between "saw stale" and the takeover until the test says go.
      if [ -n "${AW_INSTALL_CS_TEST_STALE_PAUSE:-}" ]; then
        : > "$AW_INSTALL_CS_TEST_STALE_PAUSE.$$.seen"
        until [ -e "$AW_INSTALL_CS_TEST_STALE_PAUSE.$$.go" ]; do sleep 0.1; done
      fi
      if take_over "$lk"; then continue; fi
    fi
    owner="$(cat "$lk/pid" 2> /dev/null || true)"
    say "waiting for another install-cs publish (pid ${owner:-?})"
    sleep 2
  done
  lock="$lk"
}

# Take the publish lock if no install holds it, reclaim dead scratch, and release the lock. It never waits.
# A live holder and a fresh lock without a pid are left alone; a stale lock (lock_stale) is taken over.
reclaim_unlocked() {
  local lk="$base/.lock"
  mkdir -p "$base" "$cache"
  if ! make_lock "$lk"; then
    lock_stale "$lk" && take_over "$lk" || return 0
    make_lock "$lk" || return 0
  fi
  lock="$lk"
  reclaim_scratch
  rm -rf "$lock"
  lock=""
}

# The previous binary's bin/ and any NativeAOT .o. obj/ stays, so the next publish still compiles incrementally.
# sindri-ui.o is written under obj/ during that binary's own publish, after the previous .o is gone.
drop_earlier_outputs() {
  [ -n "$tree" ] || return 0
  rm -rf "$tree/artifacts/bin"
  [ -d "$tree/artifacts" ] || return 0
  find "$tree/artifacts" -type f -name '*.o' -exec rm -f {} +
}

# ilc reports ENOSPC as an IOException in the publish log. Name it before the compiler tail.
publish_failed() { # publish_failed <binary> <log>
  local kb vol
  if grep -q "No space left on device" "$2"; then
    kb="$(df -Pk "$cache" 2> /dev/null | awk 'NR==2 {print $4}')"
    vol="$(df -Pk "$cache" 2> /dev/null | awk 'NR==2 {print $6}')"
    if [ -n "$kb" ] && [ -n "$vol" ]; then
      warn "the disk is full (No space left on device) while publishing $1; $((kb / 1024)) MB free on $vol. Free space, then re-run."
    else
      warn "the disk is full (No space left on device) while publishing $1. Free space on the volume that holds $cache, then re-run."
    fi
  fi
  tail -20 "$2" >&2
  die "publishing $1 failed (log: $2)"
}

# --- publish ---------------------------------------------------------------------------------------------------------
publish() {
  # 1. The pinned SDK and temporal.
  if [ "$dry" = 1 ]; then
    say "[dry-run] would ensure the .NET SDK $sdk, fetch the pinned temporal CLI, and publish ${BINARIES[*]} sindri-server sindri-ui sindri-code-runner aw-hook into $base/$stamp"
    return 0
  fi
  local dotnet_root_given="${DOTNET_ROOT:-}" sdk_line sdk_dir
  export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
  export PATH="$DOTNET_ROOT:$PATH"
  sdk_line="$(dotnet --list-sdks 2> /dev/null | grep "^$sdk " | head -1 || true)"
  if [ -z "$sdk_line" ]; then
    [ "$skip_dl" != 1 ] || die "the .NET SDK $sdk is not installed (AW_CS_SKIP_DOWNLOADS=1)"
    say "installing the .NET SDK $sdk into $DOTNET_ROOT (global.json)"
    curl -fsSL https://dot.net/v1/dotnet-install.sh | bash -s -- --version "$sdk" --install-dir "$DOTNET_ROOT" --no-path >&2 \
      || die "installing the .NET SDK $sdk failed"
  elif [ -z "$dotnet_root_given" ]; then
    sdk_dir="${sdk_line#*\[}"; sdk_dir="${sdk_dir%\]*}"
    DOTNET_ROOT="$(dirname "$sdk_dir")"
    export DOTNET_ROOT
    PATH="$DOTNET_ROOT:$PATH"
  fi
  if [ "$skip_dl" != 1 ]; then
    "$root/scripts/binaries-lock.sh" fetch temporal > /dev/null \
      || die "fetching the pinned temporal CLI failed (scripts/binaries-lock.sh fetch temporal)"
  fi

  # 2. A build that exists for the stamp is only reported; a build a running serve executes is never replaced.
  if [ "$rebuild" = 1 ] && in_use "$stamp"; then
    reclaim_unlocked
    say "the running control plane, or an agent session it started, uses build $stamp; not rebuilding it (run sindri stop, then re-run; a session's agent has to end first)"
    return 0
  fi
  if [ "$rebuild" = 0 ] && built "$stamp"; then
    reclaim_unlocked
    say "build $stamp is current"
    return 0
  fi

  # Open agent runs (#1000, issue 6025): listed; asked about only when the plane that runs would end them with its stop.
  # Read with the running build's own sindri (the build its command line names, else the current one), and that build's
  # own commit says whether it keeps them. A plane that runs from no build here can't be placed, so the guard asks.
  local pid guard_bin="" guard_dir="" d
  pid="$(serve_pid)"
  if [ -n "$pid" ]; then
    for d in "$base"/*; do
      if [ -d "$d" ] && [ ! -L "$d" ] && [ -x "$d/sindri" ] && serve_uses "$(basename "$d")"; then guard_bin="$d/sindri"; guard_dir="$d"; break; fi
    done
    if [ -z "$guard_bin" ] && [ -x "$base/current/sindri" ]; then guard_bin="$base/current/sindri"; fi
    # shellcheck source=lib/sindri-open-runs.sh
    source "$here/lib/sindri-open-runs.sh"
    if [ -n "$guard_bin" ] && ! sindri_open_runs_guard "$guard_bin" "$(sindri_serve_keeps_agents "$guard_dir" "$root")"; then exit 1; fi
  fi

  take_lock
  if [ "$rebuild" = 0 ] && built "$stamp"; then
    reclaim_scratch
    say "build $stamp is current"
    return 0
  fi   # published while this one waited

  mkdir -p "$cache"
  reclaim_scratch
  local log="$cache/publish.log" pre=() when
  : > "$log"
  if [ -x "$heavy" ]; then pre=("$heavy" --expensive); fi
  when="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  tree="$(mktemp -d "$cache/tree.XXXXXX")"
  stage="$base/.stage.$$"
  rm -rf "$stage"; mkdir -p "$stage"
  (cd "$root" && tar -cf - -T "$inputs") | tar -xf - -C "$tree"
  if [ -n "$dirty" ]; then say "the working tree has uncommitted changes under the build paths; the build is stamped $revision, and each binary is stamped -dirty only when its own inputs hold a change"; fi

  local stampargs=(-p:SourceRevisionId="$revision" -p:AwBuildTime="$when")
  # The build `current` names: a binary whose inputs hash equals the one recorded there is copied from it, not published (#3041).
  # No inputs/ folder (a build made before this) or --rebuild: everything is published.
  local from="" cur
  cur="$(current_stamp)"
  if [ "$rebuild" = 0 ] && [ -n "$cur" ] && [ "$cur" != "$stamp" ] && built "$cur" && [ -d "$base/$cur/inputs" ]; then from="$base/$cur"; fi
  mkdir -p "$stage/inputs"
  # pub <name> <project> <extra dotnet args>...: publish into $stage.<name>, then copy what the stage lacks into $stage;
  # or, when the hash of its inputs is the one in the current build, copy its files from there (the same order, the same rule)
  pub() {
    local name="$1" proj="$2" out f want have rc=0; shift 2
    drop_earlier_outputs
    want="$(input_hash "$proj" "$@")"
    if [ -n "$from" ]; then
      have="$(cat "$from/inputs/$name.sha256" 2> /dev/null || true)"
      if [ "$have" = "$want" ] && [ -f "$from/inputs/$name.files" ] && reuse "$name" "$from"; then
        # written fresh, so a binary copied from a build made before #4249 gets its pathspecs too
        input_specs "$proj" > "$stage/inputs/$name.paths"
        say "reusing $name from $cur"
        return 0
      fi
    fi
    out="$stage.$name"; rm -rf "$out"
    say "publishing $name"
    rc=0
    (cd "$tree" && AW_HEAVY_STATUS_FD=3 ${pre[@]+"${pre[@]}"} dotnet publish "$proj" -c Release "${stampargs[@]}" "$@" -o "$out") < /dev/null 3>&2 >> "$log" 2>&1 || rc=$?
    if [ "$rc" = 130 ] || [ "$rc" = 143 ]; then on_interrupt "$rc"; fi
    if [ "$rc" != 0 ]; then publish_failed "$name" "$log"; fi
    [ -e "$out/$name" ] || die "the publish left no $name in $out (log: $log)"
    # Dot entries too: ui-evidence's Playwright driver is .playwright/, and without it every browser call fails.
    # The file list holds every top-level entry of the output (also those the stage already had), so a later copy can walk it.
    : > "$stage/inputs/$name.files"
    for f in "$out"/* "$out"/.[!.]*; do
      [ -e "$f" ] || continue
      basename "$f" >> "$stage/inputs/$name.files"
      [ -e "$stage/$(basename "$f")" ] || cp -R "$f" "$stage/"
    done
    printf '%s\n' "$want" > "$stage/inputs/$name.sha256"
    input_specs "$proj" > "$stage/inputs/$name.paths"
    binary_rev "$name" "$stage/inputs/$name.paths" "$stage/inputs/$name.rev"
    rm -rf "$out"
  }
  # binary_rev <name> <paths file> <rev file>: writes the commit, with -dirty only when a file under this binary's own pathspecs is uncommitted or
  # untracked (#4578). One change under src/Judge no longer marks the other seven binaries -dirty, so aw-meta health still judges them.
  binary_rev() {
    local name="$1" rev="$3" specs=() s st
    while IFS= read -r s; do specs+=("$s"); done < "$2"
    st="$(git -C "$root" status --porcelain -- "${specs[@]}" 2> /dev/null)" \
      || die "git status failed while stamping $name (git ended with an error; run it again)"
    if [ -n "$st" ]; then
      say "$name is stamped $commit-dirty: its inputs hold uncommitted changes"
      printf '%s\n' "$commit-dirty" > "$rev"
    else
      printf '%s\n' "$commit" > "$rev"
    fi
  }
  # reuse <name> <build dir>: pub()'s merge, from the files the earlier publish of <name> left in <build dir> (never moved: the
  # build stays whole). False, with nothing staged for <name>, when one of them is gone.
  reuse() {
    local name="$1" src="$2" f
    while IFS= read -r f; do [ -e "$src/$f" ] || return 1; done < "$src/inputs/$name.files"
    while IFS= read -r f; do
      [ -e "$stage/$f" ] || cp -R "$src/$f" "$stage/" || return 1
    done < "$src/inputs/$name.files"
    cp "$src/inputs/$name.sha256" "$src/inputs/$name.files" "$stage/inputs/"
    # The .rev stays the earlier build's commit (the binary is that build's), while pub() writes .paths fresh: the inputs hash matched, so
    # those pathspecs are this binary's inputs too. With no .rev to copy, aw-meta health lists the binary as unknown (no commit).
    if [ -f "$src/inputs/$name.rev" ]; then cp "$src/inputs/$name.rev" "$stage/inputs/"; fi
  }
  local aot=(-r "$platform" -p:RestoreLockedMode=false)
  # sindri-server stays framework-dependent (the Temporal worker can't be trimmed) but is ReadyToRun-compiled, so its start skips most of the
  # JIT at start (#3727). ReadyToRun needs a runtime id, and its crossgen pack is restored outside the lock files, as for NativeAOT.
  pub sindri-server src/Sindri/Aw.Sindri.Host/Aw.Sindri.Host.csproj --no-self-contained "${aot[@]}" -p:PublishReadyToRun=true
  pub sindri src/Sindri/Aw.Sindri.Cli/Aw.Sindri.Cli.csproj "${aot[@]}"
  # The two without a runtime id restore unlocked too: sindri-server's restore above wrote linux-x64 (or osx-arm64) into every project it shares
  # with them (Aw.Analyzers at least), and a locked restore (CI=true) refuses the changed runtime ids with NU1004.
  pub sindri-code-runner src/Sindri/Aw.Sindri.CodeRunner/Aw.Sindri.CodeRunner.csproj --no-self-contained -p:RestoreLockedMode=false
  pub ui-evidence src/Evidence/Aw.Evidence.Host/Aw.Evidence.Host.csproj --no-self-contained -p:RestoreLockedMode=false
  # Keep sindri-ui BEFORE judge: pub() keeps the first file of a name, so the staged libSkiaSharp.so is sindri-ui's (SkiaSharp.NativeAssets.Linux,
  # which links fontconfig, so Avalonia finds system fonts), not judge's NoDependencies build. check_skia_fontconfig fails the install if that flips.
  pub sindri-ui src/Sindri/Aw.Sindri.Ui.Desktop/Aw.Sindri.Ui.Desktop.csproj "${aot[@]}"
  pub aw-hook src/Hooks/Aw.Hooks.Host/Aw.Hooks.Host.csproj "${aot[@]}"
  pub judge src/Judge/Aw.Judge.Host/Aw.Judge.Host.csproj "${aot[@]}"
  pub aw-packets src/Packets/Aw.Packets.App/Aw.Packets.App.csproj "${aot[@]}"
  pub bugfix-state src/BugFix/Aw.BugFix.Host/Aw.BugFix.Host.csproj "${aot[@]}"
  pub aw-readiness src/Readiness/Aw.Readiness.App/Aw.Readiness.App.csproj "${aot[@]}"

  check_skia_fontconfig "$stage"
  if declare -F aw_stage_desktop_app > /dev/null 2>&1; then
    aw_stage_desktop_app "$stage" "$tree" "$revision" || die "staging the desktop app bundle failed"
  fi

  # The heavy-job wrapper rides in the build, so bin-r1b/heavy can point at bin/cs/current/heavy and never into a git tree.
  install -m 755 "$tree/scripts/heavy.sh" "$stage/heavy" || die "staging scripts/heavy.sh failed"
  # (a tree without it, such as a test fixture with a stub heavy, ships none; the real heavy exits 2 when it needs one)
  if [ -f "$tree/config/lib/heavy-config.sh" ]; then
    install -m 644 "$tree/config/lib/heavy-config.sh" "$stage/heavy-config.sh" || die "staging config/lib/heavy-config.sh failed"
  fi

  install -m 755 "$tree/scripts/meta-gate-reserve.sh" "$stage/meta-gate-reserve" || die "staging scripts/meta-gate-reserve.sh failed"
  # The isolated Evolution worker and owner CLI.
  if [ -f "$tree/scripts/aw-evolution.py" ]; then
    install -m 755 "$tree/scripts/aw-evolution.py" "$stage/aw-evolution" || die "staging aw-evolution failed"
  fi
  local helper
  for helper in "$tree"/scripts/evolution/aw-evo-*.py; do
    [ -f "$helper" ] || continue
    install -m 755 "$helper" "$stage/$(basename "$helper" .py)" || die "staging evolution helper failed"
  done
  # The read-only PR watcher (#4221), when the tree has it.
  if [ -f "$tree/scripts/aw-pr-watch.sh" ]; then
    install -m 755 "$tree/scripts/aw-pr-watch.sh" "$stage/aw-pr-watch" || die "staging scripts/aw-pr-watch.sh failed"
  fi
  if [ -f "$tree/scripts/aw-commands.sh" ]; then
    install -m 755 "$tree/scripts/aw-commands.sh" "$stage/aw-commands" || die "staging scripts/aw-commands.sh failed"
    if [ -f "$tree/config/commands.toolkit.json" ]; then
      install -m 644 "$tree/config/commands.toolkit.json" "$stage/commands.json" || die "staging config/commands.toolkit.json failed"
    fi
  fi
  if [ -f "$tree/scripts/aw-run.sh" ]; then
    install -m 755 "$tree/scripts/aw-run.sh" "$stage/aw-run" || die "staging scripts/aw-run.sh failed"
  fi

  # 3. "Install didn't take": each binary answers its state-free call, in a scratch state dir and with no inherited environment.
  verify "$stage" "$revision" "$tree/scripts/heavy.sh" "$tree/scripts/meta-gate-reserve.sh" "$tree/scripts/aw-pr-watch.sh"

  printf 'commit=%s\nbuilt=%s\n' "$revision" "$when" > "$stage/build-info"
  rm -rf "$tree"; tree=""
  rm -rf "$base/$stamp"
  mv "$stage" "$base/$stamp"; stage=""
  say "built $base/$stamp ($revision)"
  prune
}

# On Linux the staged libSkiaSharp.so must be the build that needs libfontconfig (sindri-ui's); macOS has one SkiaSharp build for both apps.
check_skia_fontconfig() { # check_skia_fontconfig <dir>
  [ "$(uname -s)" = Linux ] || return 0
  if ! command -v readelf > /dev/null 2>&1; then
    say "readelf is missing; not checking that libSkiaSharp.so needs libfontconfig"; return 0
  fi
  local lib="$1/libSkiaSharp.so" needed
  [ -e "$lib" ] || die "install didn't take: $lib is missing (sindri-ui stages it)"
  needed="$(readelf -d "$lib" 2> /dev/null || true)"
  grep -q 'NEEDED.*libfontconfig' <<< "$needed" \
    || die "install didn't take: the staged libSkiaSharp.so does not need libfontconfig, so it is not sindri-ui's build (judge's NoDependencies one won the stage: keep sindri-ui before judge in the pub lines)"
}

verify() { # verify <dir> <revision> <heavy source> <meta-gate-reserve source> <aw-pr-watch source, may be missing>
  local d="$1" rev="$2" src="$3" rsrc="$4" wsrc="$5" scratch b out rc
  scratch="$(mktemp -d "$cache/verify.XXXXXX")"
  for b in "${BINARIES[@]}" sindri-server sindri-ui sindri-code-runner aw-hook; do
    [ -x "$d/$b" ] || { rm -rf "$scratch"; die "install didn't take: $d/$b is missing or not executable"; }
  done
  run() { env -i HOME="$scratch" PATH="/usr/bin:/bin" DOTNET_ROOT="$DOTNET_ROOT" AW_STATE_DIR="$scratch/state" AW_JUDGE_PROVIDERS=rules \
      AW_SESSION_ID=install-cs "$@" < /dev/null 2>&1; }
  { [ -x "$d/heavy" ] && cmp -s "$d/heavy" "$src"; } || { rm -rf "$scratch"; die "install didn't take: $d/heavy is missing, not executable or not scripts/heavy.sh"; }
  if grep -q heavy-config "$d/heavy" && [ ! -f "$d/heavy-config.sh" ]; then rm -rf "$scratch"; die "install didn't take: $d/heavy-config.sh is missing"; fi
  { [ -x "$d/meta-gate-reserve" ] && cmp -s "$d/meta-gate-reserve" "$rsrc"; } || { rm -rf "$scratch"; die "install didn't take: $d/meta-gate-reserve is missing, not executable or not scripts/meta-gate-reserve.sh"; }
  if [ -f "$wsrc" ]; then
    { [ -x "$d/aw-pr-watch" ] && cmp -s "$d/aw-pr-watch" "$wsrc"; } || { rm -rf "$scratch"; die "install didn't take: $d/aw-pr-watch is missing, not executable or not scripts/aw-pr-watch.sh"; }
  fi
  if declare -F aw_verify_desktop_app > /dev/null 2>&1; then
    local desk_err
    desk_err="$(aw_verify_desktop_app "$d" "$tree")" || { rm -rf "$scratch"; die "install didn't take: $desk_err"; }
  fi
  mkdir -p "$scratch/state"
  rc=0; out="$(run "$d/sindri" help)" || rc=$?
  [ "$rc" = 0 ] || { rm -rf "$scratch"; die "install didn't take: sindri help exited $rc"; }
  # This verb runs in sindri-server, so it also proves that sindri finds the server beside it and that the server starts.
  rc=0; out="$(run "$d/sindri" mcp register --help)" || rc=$?
  [ "$rc" = 0 ] || { rm -rf "$scratch"; die "install didn't take: sindri could not run a verb in sindri-server (exit $rc): $out"; }
  rc=0; out="$(run "$d/judge" health)" || rc=$?
  [ "$rc" = 0 ] || { rm -rf "$scratch"; die "install didn't take: judge health exited $rc: $out"; }
  # a ui-evidence copied from an earlier build names the commit that build was made at (inputs/ui-evidence.rev)
  if [ -s "$d/inputs/ui-evidence.rev" ]; then rev="$(cat "$d/inputs/ui-evidence.rev")"; fi
  rc=0; out="$(run "$d/ui-evidence" version)" || rc=$?
  { [ "$rc" = 0 ] && grep -qF "${rev:0:7}" <<<"$out"; } \
    || { rm -rf "$scratch"; die "install didn't take: ui-evidence version (exit $rc) does not name commit ${rev:0:7}: $out"; }
  for b in aw-packets bugfix-state aw-readiness aw-hook; do
    rc=0; out="$(run "$d/$b")" || rc=$?
    { [ "$rc" -lt 126 ] && [ -n "$out" ]; } || { rm -rf "$scratch"; die "install didn't take: $b answered nothing usable (exit $rc)"; }
  done
  rm -rf "$scratch"
}

prune() { # keep the newest two builds, the one `current` names, and any a running control plane or a live session wrap uses
  local keep=0 d n cur
  cur="$(current_stamp)"
  # shellcheck disable=SC2012  # directory names here are 16 hex digits
  for d in $(ls -1t "$base" 2> /dev/null); do
    n="$d"
    [ ! -L "$base/$n" ] && [ -d "$base/$n" ] && [ -f "$base/$n/build-info" ] || continue
    keep=$((keep + 1))
    if [ "$keep" -le 2 ] || [ "$n" = "$cur" ] || in_use "$n"; then continue; fi
    rm -rf "${base:?}/$n"
  done
}

# --- link ------------------------------------------------------------------------------------------------------------
shq() { printf "'%s'" "$(printf '%s' "$1" | sed "s/'/'\\\\''/g")"; }
write_wrapper() { # write_wrapper <name>
  local name="$1" target="$link_dir/$1" tmp
  if [ -d "$target" ]; then die "refusing: $target is a directory"; fi
  tmp="$(mktemp "$link_dir/.$name.XXXXXX")"
  {
    echo '#!/usr/bin/env bash'
    echo "# install-cs: C# wrapper for $name; scripts/install-cs.sh writes it, and publishing is its job, not this wrapper's"
    # The default is its own assignment: inside "${DOTNET_ROOT:-...}" shq's single quotes would be kept as part of the value.
    echo "[ -n \"\${DOTNET_ROOT:-}\" ] || DOTNET_ROOT=$(shq "$DOTNET_ROOT")"
    echo 'export DOTNET_ROOT'
    echo "cur=\"\$(cd $(shq "$base/current") 2> /dev/null && pwd -P)\" || { echo \"$name: no C# build is linked (run scripts/install-cs.sh)\" >&2; exit 1; }"
    if [ "$name" = sindri ]; then
      echo 'export AW_SINDRI_JUDGE="${AW_SINDRI_JUDGE:-$cur/judge}"'
      echo 'export AW_PACKETS_BIN="${AW_PACKETS_BIN:-$cur/aw-packets}"'
      echo 'export AW_UI_EVIDENCE_BIN="${AW_UI_EVIDENCE_BIN:-$cur/ui-evidence}"'
    fi
    echo "exec \"\$cur/$name\" \"\$@\""
  } > "$tmp"
  chmod +x "$tmp"
  mv -f "$tmp" "$target"
}

# A build swap can leave the live profile unreadable by the new build: say the one command, never fail the install over it.
profile_hint() {
  local out rc=0
  [ -x "$link_dir/sindri" ] || return 0
  out="$(cd / && "$link_dir/sindri" profile validate < /dev/null 2>&1)" || rc=$?
  case "$rc:$out" in
    0:*) ;;
    *) say "the profile doesn't validate with this build; run \`sindri profile validate\` to see why (edits apply on save, there is nothing to approve)" ;;
  esac
  return 0
}

link() {
  local b sdk_dir
  if [ "$dry" = 1 ]; then
    say "[dry-run] would link $heavy -> $base/current/heavy"
    say "[dry-run] would link $reserve -> $base/current/meta-gate-reserve"
    say "[dry-run] would link $link_dir/aw-evolution -> $base/current/aw-evolution when the build has it"
    say "[dry-run] would link $pr_watch -> $base/current/aw-pr-watch when the build has it"
    say "[dry-run] would link $link_dir/aw-commands -> $base/current/aw-commands (when the build carries aw-commands)"
    say "[dry-run] would link $link_dir/aw-run -> $base/current/aw-run (when the build carries aw-run)"
    say "[dry-run] would link $link_dir/aw-hook -> $base/current/aw-hook (when the build carries aw-hook)"
    say "[dry-run] would point $base/current at $stamp, write wrappers for ${BINARIES[*]} into $link_dir, and run ui-evidence install-browser"
    if declare -F aw_install_desktop_app_dry > /dev/null 2>&1; then aw_install_desktop_app_dry "$state"; fi
    return 0
  fi
  built "$stamp" || die "no build for this source (stamp $stamp); run scripts/install-cs.sh --publish first"
  [ -x "$base/$stamp/heavy" ] || die "build $stamp has no heavy; run scripts/install-cs.sh --publish --rebuild"
  if grep -q heavy-config "$base/$stamp/heavy" && [ ! -f "$base/$stamp/heavy-config.sh" ]; then
    die "build $stamp has no heavy-config.sh; run scripts/install-cs.sh --publish --rebuild"
  fi
  [ -x "$base/$stamp/meta-gate-reserve" ] || die "build $stamp has no meta-gate-reserve; run scripts/install-cs.sh --publish --rebuild"
  if [ -z "${DOTNET_ROOT:-}" ]; then   # where the pinned SDK is found (the parent of its sdk dir), else ~/.dotnet
    sdk_dir="$(dotnet --list-sdks 2> /dev/null | grep "^$sdk " | head -1 | sed 's/^[^[]*\[\(.*\)\]$/\1/' || true)"
    DOTNET_ROOT="${sdk_dir:+$(dirname "$sdk_dir")}"
    DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
  fi
  mkdir -p "$base" "$link_dir"
  ln -s "$stamp" "$base/.current.$$"
  rename_over "$base/.current.$$" "$base/current"
  say "current -> $stamp"
  link_through_current heavy "$heavy"
  link_through_current meta-gate-reserve "$reserve"
  local helper
  for helper in "$base/$stamp"/aw-evo-*; do
    [ -x "$helper" ] || continue
    link_through_current "$(basename "$helper")" "$link_dir/$(basename "$helper")"
  done
  if [ -x "$base/$stamp/aw-evolution" ]; then link_through_current aw-evolution "$link_dir/aw-evolution"; fi
  if [ -x "$base/$stamp/aw-pr-watch" ]; then link_through_current aw-pr-watch "$pr_watch"; fi
  if [ -x "$base/$stamp/aw-commands" ]; then link_through_current aw-commands "$link_dir/aw-commands"; fi
  if [ -x "$base/$stamp/aw-run" ]; then link_through_current aw-run "$link_dir/aw-run"; fi
  if [ -x "$base/$stamp/aw-hook" ]; then link_through_current aw-hook "$link_dir/aw-hook"; fi
  for b in "${BINARIES[@]}"; do write_wrapper "$b"; done
  say "wrappers in $link_dir: ${BINARIES[*]}"
  if declare -F aw_install_desktop_app > /dev/null 2>&1; then
    aw_install_desktop_app "$state" "$base" "$stamp" "$DOTNET_ROOT" "$link_dir"
  fi
  case ":$PATH:" in *":$link_dir:"*) ;; *) warn "$link_dir is not on your PATH" ;; esac
  if [ "$skip_dl" != 1 ]; then
    "$link_dir/ui-evidence" install-browser < /dev/null >&2 \
      || warn "ui-evidence install-browser failed (offline?); re-run: ui-evidence install-browser"
  fi
  prune
  profile_hint
  local running
  running="$(running_build)"
  if [ -n "$running" ] && [ "$running" != "$stamp" ]; then
    say "Sindri is still running build $running; run \`sindri stop && sindri\` to switch to $stamp"
  fi
}

link_through_current() { # link_through_current <name> <target path>; through current, so it changes only on an install
  local name="$1" target="$2" want="$base/current/$1"
  if [ -L "$target" ] && [ "$(readlink "$target")" = "$want" ]; then return 0; fi
  mkdir -p "$(dirname "$target")"
  if [ -e "$target" ] && [ ! -L "$target" ]; then
    if [ -e "$target.pre-repo" ]; then mv "$target" "$target.pre-repo.$(date +%s)"; else mv "$target" "$target.pre-repo"; fi
  fi
  ln -s "$want" "$target.$$"
  rename_over "$target.$$" "$target"
  say "$name -> $want"
}

# --- toolkit SDK package ---------------------------------------------------------------------------------------------
sdk_feed="${AW_SINDRI_SDK_FEED:-${AW_SINDRI_HOME:-$state/sindri-app}/sdk/packages}"
SDK_PROJECT=src/Toolkit/Aw.Sindri.Toolkit/Aw.Sindri.Toolkit.csproj
# why: Directory.Build.targets gives every production project an analyzer reference to src/Aw.Analyzers, so the copy needs it
SDK_PATHSPECS=(global.json nuget.config .editorconfig 'Directory.*' 'BannedSymbols*.txt' CodeMetricsConfig.txt src/Aw.Analyzers src/Toolkit)
pack_sdk() {
  [ -f "$root/$SDK_PROJECT" ] || return 0   # a checkout without the SDK has nothing to pack
  if [ "$dry" = 1 ]; then
    say "[dry-run] would pack $SDK_PROJECT into $sdk_feed (only when src/Toolkit or its build inputs changed since the last pack)"
    return 0
  fi
  local list want have
  list="$(mktemp "${TMPDIR:-/tmp}/install-cs-sdk.XXXXXX")"
  git -C "$root" ls-files -z --cached --others --exclude-standard -- "${SDK_PATHSPECS[@]}" > "$list.z" \
    || { rm -f "$list" "$list.z"; die "git ls-files failed while listing the toolkit SDK inputs (git ended with an error; run it again)"; }
  while IFS= read -r -d '' f; do if [ -f "$root/$f" ]; then printf '%s\n' "$f"; fi; done < "$list.z" | LC_ALL=C sort -u > "$list"
  rm -f "$list.z"
  want="$(hash_list "$list" "$sdk")"
  have="$(cat "$sdk_feed/.sdk-stamp" 2> /dev/null || true)"
  if [ "$rebuild" = 0 ] && [ "$want" = "$have" ] && ls "$sdk_feed"/Aw.Sindri.Toolkit.*.nupkg > /dev/null 2>&1; then
    say "toolkit SDK package is current ($sdk_feed)"
    rm -f "$list"; return 0
  fi
  export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
  export PATH="$DOTNET_ROOT:$PATH"
  mkdir -p "$cache" "$sdk_feed"
  # why: a run whose build was current released the lock, and another run's reclaim_scratch removes every sdk-tree.*
  # it finds under the lock. The EXIT trap releases it.
  [ -n "$lock" ] || take_lock
  local version out="$cache/pack-sdk.log" pre=() rc=0
  ptree="$(mktemp -d "$cache/sdk-tree.XXXXXX")"
  version="0.1.0-local.$(date -u +%Y%m%d%H%M%S)"
  (cd "$root" && tar -cf - -T "$list") | tar -xf - -C "$ptree"
  rm -f "$list"
  if [ -x "$heavy" ]; then pre=("$heavy" --expensive); fi
  say "packing the toolkit SDK $version"
  rc=0
  (cd "$ptree" && AW_HEAVY_STATUS_FD=3 ${pre[@]+"${pre[@]}"} dotnet pack "$SDK_PROJECT" -c Release -p:Version="$version" -p:RestoreLockedMode=false -o "$ptree/out") < /dev/null 3>&2 > "$out" 2>&1 || rc=$?
  if [ "$rc" = 130 ] || [ "$rc" = 143 ]; then on_interrupt "$rc"; fi
  if [ "$rc" != 0 ]; then
    tail -20 "$out" >&2; rm -rf "$ptree"; ptree=""; warn "packing the toolkit SDK failed; the next install retries (log: $out)"; return 0
  fi
  ls "$ptree"/out/Aw.Sindri.Toolkit."$version".nupkg > /dev/null 2>&1 || { rm -rf "$ptree"; ptree=""; warn "the pack left no Aw.Sindri.Toolkit.$version.nupkg; the next install retries (log: $out)"; return 0; }
  cp "$ptree"/out/*.nupkg "$sdk_feed/"
  printf '%s\n' "$want" > "$sdk_feed/.sdk-stamp"
  rm -rf "$ptree"; ptree=""
  # keep the two newest Aw.Sindri.Toolkit packages (the version sorts by its timestamp)
  local old
  old="$(ls "$sdk_feed"/Aw.Sindri.Toolkit.*.nupkg | LC_ALL=C sort | sed '$d' | sed '$d')"
  if [ -n "$old" ]; then printf '%s\n' "$old" | while IFS= read -r f; do rm -f "$f"; done; fi
  say "packed Aw.Sindri.Toolkit $version into $sdk_feed"
}

if [ "$do_publish" = 1 ]; then publish; fi
if [ "$do_link" = 1 ]; then link; fi
# why: the SDK package is optional and packs after the link, so a failed pack (a warning; the stamp stays, so the next
# install retries) never leaves a box without its wrappers
if [ "$do_publish" = 1 ]; then pack_sdk; fi
exit 0
