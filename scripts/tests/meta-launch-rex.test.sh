#!/usr/bin/env bash
# Tests for the rex viewer of scripts/meta-launch.sh (#4589): one Rex session labelled <team>, the first lane on the left and the
# others stacked on the right, each block running the lane's tmux join argv. No real rex runs: a fake `rex` first on PATH records
# its argv (one line per call, the words joined with |) and answers `server status`, `ls --json`, `new --json` and `split --json`.
# The launcher runs on a private tmux server (scripts/test-tmux.sh).
# Run: bash scripts/tests/meta-launch-rex.test.sh
set -uo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
REPO_ROOT="$(cd "$DIR/.." && pwd)"
fail=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}
command -v tmux > /dev/null || { echo "SUITE SKIPPED: tmux not installed"; exit 0; }
command -v jq > /dev/null || { echo "SUITE SKIPPED: jq not installed"; exit 0; }
AW_TEST_TMUX=t1
. "$DIR/test-tmux.sh" || exit 2
# shellcheck source=scripts/lib/ensure-scripts-deps.sh
. "$REPO_ROOT/scripts/lib/ensure-scripts-deps.sh"

WORK="$(mktemp -d)"
trap 'ttmux_cleanup; rm -rf "$WORK"' EXIT
for v in $(compgen -e | grep '^AW_META_'); do unset "$v"; done
unset AW_LAUNCHER_CONFIG
export HOME="$WORK/home" AW_STATE_DIR="$WORK/state" AW_WARP_LAUNCH_DIR="$WORK/warp" TMPDIR="$WORK/tmp"
export AW_META_NO_OOM_CHECK=1 AW_META_NO_STALE_CHECK=1 AW_META_NO_SHELL=1 AW_META_LEGACY_TMUX_SOCKET=t1-legacy
REPO="$WORK/my repo's dir"   # a space and a single quote: rex gets it as one --cwd argument, byte for byte
mkdir -p "$HOME" "$TMPDIR" "$AW_STATE_DIR/meta" "$REPO" "$WORK/prompts"
printf '#!/usr/bin/env bash\nexec sleep 600\n' > "$WORK/claude"; chmod +x "$WORK/claude"
printf '#!/usr/bin/env bash\nexit 0\n' > "$WORK/aw-meta"; chmod +x "$WORK/aw-meta"
export AW_META_CLAUDE="$WORK/claude" AW_META_BIN="$WORK/aw-meta"
jq -n --arg r "$REPO" --arg p "$WORK/prompts" '{team:"t1", repo:$r, prompts:$p, metaLane:"meta", lanes:["api","ui","qa"]}' > "$AW_STATE_DIR/meta/team.json"
printf '{"schema":1,"viewer":{"kind":"rex"}}\n' > "$AW_STATE_DIR/launcher.json"

# FARM: every executable on PATH except rex and the terminals --init-launcher looks for, so a box that has one installed does
# not change a case.
FARM="$WORK/farm"; mkdir -p "$FARM"
IFS=: read -r -a _dirs <<< "$PATH"
for _d in "${_dirs[@]}"; do
  [ -d "$_d" ] || continue
  for _f in "$_d"/*; do
    [ -e "$_f" ] || continue
    case "${_f##*/}" in rex|warp-terminal|open|xdg-open|xdg-terminal-exec|x-terminal-emulator) continue ;; esac
    [ -e "$FARM/${_f##*/}" ] || ln -s "$_f" "$FARM/${_f##*/}" 2> /dev/null
  done
done

# The fake rex. Every call is one line of $WORK/rex.calls. A leading --autostart=false is the global flag; the rest picks the answer:
#   server status   exit $FAKE_REX_STATUS_RC (default 0; 4 is rex's "the server could not be reached")
#   ls --json       $WORK/rex-ls.json, else no sessions; exit $FAKE_REX_LS_RC
#   new             {"session_id":"session:0001"}; FAKE_REX_NEW=empty answers {} and FAKE_REX_NEW=fail exits 1
#   split           {"block_ids":["block:000<n>"]} for the n-th split; the split numbered $FAKE_REX_SPLIT_FAIL_ON exits 1,
#                   the one numbered $FAKE_REX_SPLIT_EMPTY_ON answers without a block id
mkdir -p "$WORK/fakes-rex" "$WORK/fakes-none"
cat > "$WORK/fakes-rex/rex" <<EOF
#!/bin/sh
{ printf '%s|' "\$@"; echo; } >> "$WORK/rex.calls"
[ "\$1" = --autostart=false ] && shift
case "\$1 \${2:-}" in
  "server status") exit "\${FAKE_REX_STATUS_RC:-0}" ;;
  "ls --json") if [ -f "$WORK/rex-ls.json" ]; then cat "$WORK/rex-ls.json"; else echo '{"sessions":[]}'; fi; exit "\${FAKE_REX_LS_RC:-0}" ;;
esac
case "\$1" in
  new)
    case "\${FAKE_REX_NEW:-}" in fail) echo "rex: new failed" >&2; exit 1 ;; empty) echo '{}'; exit 0 ;; esac
    echo '{"session_id":"session:0001"}' ;;
  split)
    n=\$(( \$(cat "$WORK/rex.n" 2> /dev/null || echo 0) + 1 )); echo "\$n" > "$WORK/rex.n"
    if [ "\${FAKE_REX_SPLIT_FAIL_ON:-}" = "\$n" ]; then echo "rex: split failed" >&2; exit 1; fi
    if [ "\${FAKE_REX_SPLIT_EMPTY_ON:-}" = "\$n" ]; then echo '{"block_ids":[]}'; exit 0; fi
    printf '{"anchor_block_id":"block:anchor","block_ids":["block:000%s"],"split_ids":["split:000%s"],"revision":2}\n' "\$n" "\$n" ;;
  *) echo "fake rex: unexpected call: \$*" >&2; exit 2 ;;
esac
EOF
chmod +x "$WORK/fakes-rex/rex"
# Darwin fakes: a `uname` that says Darwin ahead of the farm (the Mac wording rows); fakes-rex-mac also holds the fake rex.
mkdir -p "$WORK/fakes-rex-mac" "$WORK/fakes-none-mac"
for _m in fakes-rex-mac fakes-none-mac; do printf '#!/bin/sh\necho Darwin\n' > "$WORK/$_m/uname"; chmod +x "$WORK/$_m/uname"; done
cp "$WORK/fakes-rex/rex" "$WORK/fakes-rex-mac/rex"
# Linux fakes: the same two with a `uname` that says Linux, for the Linux wording rows, so a Mac runs them too.
mkdir -p "$WORK/fakes-rex-linux" "$WORK/fakes-none-linux"
for _m in fakes-rex-linux fakes-none-linux; do printf '#!/bin/sh\necho Linux\n' > "$WORK/$_m/uname"; chmod +x "$WORK/$_m/uname"; done
cp "$WORK/fakes-rex/rex" "$WORK/fakes-rex-linux/rex"

# launch <fakes dir> [args]: the launcher with only that fakes dir ahead of the farm; sets OUT and RC. A fresh server each time.
ALL_OUT=""
launch() {
  local f="$1"; shift
  ttmux kill-server 2> /dev/null; sleep 0.2
  ttmux new-session -d -s keepalive "sleep 600"
  rm -f "$WORK/rex.calls" "$WORK/rex.n"
  OUT="$(env PATH="$f:$AW_TEST_TMUX_DIR/bin:$FARM" bash "$DIR/meta-launch.sh" "$@" 2>&1)"; RC=$?
  ALL_OUT="$ALL_OUT
$OUT"
}
calls() { cat "$WORK/rex.calls" 2> /dev/null; }
ncalls() { calls | wc -l | tr -d ' '; }
G="--autostart=false"
join_of() { printf 'tmux|-L|t1|new|-A|-s|t1-%s|' "$1"; }
PROBE="$G|server|status|
$G|ls|--json|"
NEW="$G|new|t1|--cwd|$REPO|--json|--|$(join_of meta)"
right() { printf '%s|split|-s|session:0001|--split=right|--cwd|%s|--json|--|%s' "$G" "$REPO" "$(join_of "$1")"; }
below() { printf '%s|split|-s|session:0001|-b|%s|--split=below|--ratio|%s|--cwd|%s|--json|--|%s' "$G" "$2" "$3" "$REPO" "$(join_of "$1")"; }

# ---- four lanes: new, one split right, two splits below (ratios 67 and 50 leave three equal blocks) ----
launch "$WORK/fakes-rex"
check "4 lanes: exit 0" "$RC" "0"
check "4 lanes: the exact rex calls, in order (the cwd has a space and a quote)" "$(calls)" "$PROBE
$NEW
$(right api)
$(below ui block:0001 67)
$(below qa block:0002 50)"
check "4 lanes: the output names the session to open in the Rex app" "$(grep -c 'open session t1 in the Rex app' <<< "$OUT")" "1"
check "4 lanes: one block line per lane" "$(grep -c '^viewer rex: block for t1-' <<< "$OUT")" "4"
check "4 lanes: the tmux sessions run" "$(for l in meta api ui qa; do ttmux has-session -t "=t1-$l" 2> /dev/null && printf y || printf n; done)" "yyyy"
check "4 lanes: no Warp YAML written" "$(test -e "$AW_WARP_LAUNCH_DIR/t1-team.yaml" && echo yes || echo no)" "no"

# ---- two lanes: new and one split right, no ratio ----
launch "$WORK/fakes-rex" --lanes meta,api
check "2 lanes: new, then one split right" "$RC:$(calls)" "0:$PROBE
$NEW
$(right api)"

# ---- one lane: only new ----
launch "$WORK/fakes-rex" --lanes meta
check "1 lane: only rex new" "$RC:$(calls)" "0:$PROBE
$NEW"
launch "$WORK/fakes-rex" --lanes ui
check "1 lane (not the first): rex new runs that lane's join" "$RC:$(calls | tail -1)" "0:$G|new|t1|--cwd|$REPO|--json|--|$(join_of ui)"

# ---- five right-hand lanes would be 80, 75, 67, 50: three of them here, through --lanes, are 67 and 50 again ----
launch "$WORK/fakes-rex" --lanes api,ui,qa
check "3 lanes: api left, ui right, qa below at 50" "$RC:$(calls | tail -3)" "0:$G|new|t1|--cwd|$REPO|--json|--|$(join_of api)
$(right ui)
$(below qa block:0001 50)"

# ---- no rex on PATH ----
launch "$WORK/fakes-none-linux"
check "no rex: exit 1, one line that names the install" "$RC:$(grep -c 'rex is not on PATH' <<< "$OUT"):$(grep -c 'rex server install' <<< "$OUT"):$(grep -c . <<< "$OUT")" "1:1:1:1"
check "no rex: the refusal comes before any tmux session is made" "$(ttmux has-session -t =t1-api 2> /dev/null && echo made || echo none)" "none"

# ---- the server is not reachable (rex exits 4) ----
FAKE_REX_STATUS_RC=4; export FAKE_REX_STATUS_RC
launch "$WORK/fakes-rex-linux"
unset FAKE_REX_STATUS_RC
check "server unreachable: exit 1, the line names rex server install" "$RC:$(grep -c 'rex server install' <<< "$OUT")" "1:1"
check "server unreachable: only the probe ran, with autostart off" "$(calls)" "$G|server|status|"
check "server unreachable: no tmux session is made" "$(ttmux has-session -t =t1-api 2> /dev/null && echo made || echo none)" "none"

# ---- on a Mac the Rex app runs the server: the refusals name the app, never `rex server install` ----
launch "$WORK/fakes-none-mac"
check "mac, no rex: exit 1, names the Rex app and the rex it installs, not rex server install" "$RC:$(grep -c 'rex is not on PATH' <<< "$OUT"):$(grep -c 'Rex app' <<< "$OUT"):$(grep -c 'rex server install' <<< "$OUT")" "1:1:1:0"
FAKE_REX_STATUS_RC=4; export FAKE_REX_STATUS_RC
launch "$WORK/fakes-rex-mac"
unset FAKE_REX_STATUS_RC
check "mac, server unreachable: exit 1, names the Rex app (Rex.app runs the server) and exit 4, not rex server install" "$RC:$(grep -c 'open the Rex app (Rex.app runs the server)' <<< "$OUT"):$(grep -c 'exited 4' <<< "$OUT"):$(grep -c 'rex server install' <<< "$OUT"):$(grep -c 'never starts one' <<< "$OUT")" "1:1:1:0:1"
check "mac, server unreachable: only the probe ran" "$(calls)" "$G|server|status|"
launch "$WORK/fakes-none-linux"
check "linux, no rex: the Linux install URL is still named" "$(grep -c 'superlogical.com/rex/docs/linux' <<< "$OUT")" "1"

# ---- a session labelled <team> exists (labels match without case): no second one ----
printf '{"sessions":[{"session_id":"session:other","label":"Research"},{"session_id":"session:abcd","label":"T1"}]}\n' > "$WORK/rex-ls.json"
launch "$WORK/fakes-rex"
check "existing session: exit 0, no rex new and no rex split" "$RC:$(calls)" "0:$PROBE"
check "existing session: the output says it exists and how to open it" "$(grep -c 'session t1 exists (session:abcd).*open session t1 in the Rex app' <<< "$OUT")" "1"
check "existing session: the tmux sessions are still started" "$(ttmux has-session -t =t1-api 2> /dev/null && echo made || echo none)" "made"
rm -f "$WORK/rex-ls.json"

# ---- rex ls fails ----
FAKE_REX_LS_RC=1; export FAKE_REX_LS_RC
launch "$WORK/fakes-rex"
unset FAKE_REX_LS_RC
check "rex ls fails: exit 1, no session made" "$RC:$(ncalls):$(grep -c 'rex --autostart=false ls --json' <<< "$OUT")" "1:2:1"

# ---- rex ls answers in a shape the launcher can't read: refuse, never make a second session by mistake ----
bad_ls() { # <name> <answer> <first line>
  printf '%s\n' "$2" > "$WORK/rex-ls.json"
  launch "$WORK/fakes-rex"
  rm -f "$WORK/rex-ls.json"
  check "rex ls answers $1: exit 1, no rex new" "$RC:$(calls)" "1:$PROBE"
  check "rex ls answers $1: the error says it can't read the answer, shows its first line only, and that no session was made" \
    "$(grep -c "rex --autostart=false ls --json gave an answer aw-meta-launch can't read.*first line: $3\$" <<< "$OUT"):$(grep -c 'no Rex session was made' <<< "$OUT"):$(grep -c 'SECOND LINE' <<< "$OUT")" "1:1:0"
}
bad_ls "a top-level array" '[]' '\[\]'
bad_ls "rows with id and name keys" '{"sessions":[{"id":"session:abcd","name":"t1"}]}
SECOND LINE' '{"sessions":\[{"id":"session:abcd","name":"t1"}\]}'
bad_ls "text that is not JSON" 'SESSION  LABEL
SECOND LINE t1' 'SESSION  LABEL'
bad_ls "an object without sessions" '{"items":[]}' '{"items":\[\]}'
bad_ls "a row whose label is not a string" '{"sessions":[{"session_id":"session:abcd","label":null}]}' '{"sessions":\[{"session_id":"session:abcd","label":null}\]}'

# ---- a split fails in the middle ----
FAKE_REX_SPLIT_FAIL_ON=2; export FAKE_REX_SPLIT_FAIL_ON
launch "$WORK/fakes-rex"
unset FAKE_REX_SPLIT_FAIL_ON
check "failing split: exit 1 and no later split runs" "$RC:$(ncalls)" "1:5"
check "failing split: the error names the lane and the command" "$(grep -c 'lane ui: rex --autostart=false split .* failed' <<< "$OUT")" "1"
check "failing split: the error says the session may be half built and how to remove it" "$(grep -c 'session t1 may be half built.*rex kill session:0001' <<< "$OUT")" "1"
check "failing split: no claim that the session is ready" "$(grep -c 'open session t1 in the Rex app' <<< "$OUT")" "0"

FAKE_REX_SPLIT_EMPTY_ON=1; export FAKE_REX_SPLIT_EMPTY_ON
launch "$WORK/fakes-rex"
unset FAKE_REX_SPLIT_EMPTY_ON
check "split without a block id: exit 1, the missing id is named, no later split runs" "$RC:$(ncalls):$(grep -c 'lane api: rex --autostart=false split .* returned no block id' <<< "$OUT")" "1:4:1"

# ---- rex new fails, or answers without an id ----
FAKE_REX_NEW=fail; export FAKE_REX_NEW
launch "$WORK/fakes-rex"
check "failing new: exit 1, the lane and the command are named, no split runs" "$RC:$(ncalls):$(grep -c 'lane meta: rex --autostart=false new .* failed' <<< "$OUT")" "1:3:1"
FAKE_REX_NEW=empty
launch "$WORK/fakes-rex"
unset FAKE_REX_NEW
check "new without an id: exit 1, the missing id is named, no split runs" "$RC:$(ncalls):$(grep -c 'lane meta: rex --autostart=false new .* no session id' <<< "$OUT")" "1:3:1"

# ---- --no-open and --dry-run run no rex ----
launch "$WORK/fakes-rex" --no-open
check "--no-open: exit 0, rex never runs" "$RC:$(ncalls)" "0:0"
launch "$WORK/fakes-rex" --dry-run
check "--dry-run: exit 0, rex never runs" "$RC:$(ncalls)" "0:0"
check "--dry-run: prints the new, the split right and both splits below" "$(grep -c '^\[dry-run\] rex: rex --autostart=false new t1 ' <<< "$OUT"):$(grep -c '^\[dry-run\] rex: rex --autostart=false split .*--split=right' <<< "$OUT"):$(grep '^\[dry-run\] rex: .*--split=below' <<< "$OUT" | sed 's/.*--ratio \([0-9]*\) .*/\1/' | tr '\n' ' ')" "1:1:67 50 "
launch "$WORK/fakes-none" --dry-run
check "--dry-run without rex on PATH: still prints the commands" "$RC:$(grep -c '^\[dry-run\] rex: rex --autostart=false new t1 ' <<< "$OUT")" "0:1"

# ---- no output ever claims a window ----
check "no run printed 'window for'" "$(grep -c 'window for' <<< "$ALL_OUT")" "0"

# ---- --viewer and --init-launcher ----
INIT="$WORK/init.json"
init() { env -i HOME="$HOME" PATH="$1:$FARM" AW_LAUNCHER_CONFIG="$INIT" "${@:2}" 2>&1 | jq -c .viewer 2> /dev/null; true; }
check "--init-launcher --viewer rex writes the kind" "$(init "$WORK/fakes-rex" DISPLAY=:0 bash "$DIR/meta-launch.sh" --init-launcher --stdout --viewer rex)" '{"kind":"rex"}'
check "--init-launcher never picks rex by itself, with rex on PATH" "$(init "$WORK/fakes-rex" DISPLAY=:0 bash "$DIR/meta-launch.sh" --init-launcher --stdout | grep -c '"rex"')" "0"
rm -f "$INIT"
env -i HOME="$HOME" PATH="$WORK/fakes-rex:$FARM" AW_LAUNCHER_CONFIG="$INIT" bash "$DIR/meta-launch.sh" --init-launcher --viewer rex > /dev/null 2>&1
check "--init-launcher --viewer rex writes a file the reader accepts" "$(jq -c .viewer "$INIT" 2> /dev/null):$( ( . "$DIR/launcher-lib.sh"; launcher_validate "$INIT" > /dev/null && echo ok ) )" '{"kind":"rex"}:ok'
check "--init-launcher --viewer rex ran no rex" "$(ncalls)" "0"

# ---- the schema and the bash reader agree: no name, no argv ----
mkdir -p "$WORK/fx"
jq -n '{schema:1, viewer:{kind:"rex"}}' > "$WORK/fx/ok.json"
jq -n '{schema:1, viewer:{kind:"rex", name:"x"}}' > "$WORK/fx/name.json"
jq -n '{schema:1, viewer:{kind:"rex", argv:["x"]}}' > "$WORK/fx/argv.json"
bashv() { ( . "$DIR/launcher-lib.sh"; launcher_validate "$1" > /dev/null && echo accept || echo refuse ); }
check "bash reader: rex alone is accepted; with name or argv it is refused" "$(bashv "$WORK/fx/ok.json") $(bashv "$WORK/fx/name.json") $(bashv "$WORK/fx/argv.json")" "accept refuse refuse"
check "bash reader: the refusal says rex takes no name or argv" "$( ( . "$DIR/launcher-lib.sh"; launcher_validate "$WORK/fx/name.json" ) | grep -c 'viewer.kind rex takes no name or argv')" "1"
if ensure_scripts_deps "$REPO_ROOT/scripts"; then
  ajvv() { ( cd "$REPO_ROOT/scripts" && node --input-type=module -e '
      import fs from "node:fs"; import { createRequire } from "node:module";
      const Ajv2020 = createRequire(process.cwd() + "/")("ajv/dist/2020").default;
      const schema = JSON.parse(fs.readFileSync("../schemas/launcher.schema.json", "utf8"));
      const v = new Ajv2020({ strict: false, allErrors: true }).compile(schema);
      console.log(v(JSON.parse(fs.readFileSync(process.argv[1], "utf8"))) ? "valid" : "invalid");' "$1" ); }
  check "schema: rex alone is valid; with name or argv it is invalid" "$(ajvv "$WORK/fx/ok.json") $(ajvv "$WORK/fx/name.json") $(ajvv "$WORK/fx/argv.json")" "valid invalid invalid"
  check "check-launcher still passes with the new kind" "$(node "$DIR/check-launcher.mjs" 2>&1 | tail -1)" "check-launcher: ok"
else echo "not ok - Ajv could not be installed"; fail=1; fi
exit $fail
