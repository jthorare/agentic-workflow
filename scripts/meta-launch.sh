#!/usr/bin/env bash
# meta-launch.sh — stand up a meta-orchestrated team in one Warp window: a pane per lane (the meta lane first, then
# the team config's lanes), each attached to tmux session <team>-<lane> running that lane's Claude session
# (scripts/meta-lane.sh: resumed by id when one exists, else started from its kickoff prompt). Missing tmux sessions
# are recreated first (tmux may have died with the box), and a lane whose claude exited is restarted in place, so
# the panes only attach. Writes the Warp launch configuration and opens it. One command restores the whole team.
# The team runs on its own tmux socket, named after the team (`tmux -L <team>`): every tmux call here, the Warp layout's
# `tmux new -A` lines, the printed attach lines and the exec-template viewer's attach argv. Attach by hand with
# `tmux -L <team> attach -t =<team>-<lane>`. A team started before this change stays on tmux's default socket until it is relaunched.
# launcher.json (scripts/launcher-lib.sh; docs/csharp/sindri-launcher.md) changes two things, and with no file nothing
# changes: the viewer (warp, the layout above; exec-template, one window per lane running the file's argv; print, one
# `tmux attach` line per lane; default-terminal, one window per lane in the user's registered terminal: macOS `open` on a
# private .command file per lane, Linux xdg-terminal-exec, else x-terminal-emulator -e, else a refusal naming both; rex, one Rex session labelled <team> on the
# local Rex server, a block per lane, seen from the Rex app, see viewer_rex below) and, when team.json has no "agent", each lane's agent (meta.lanesAgent, meta.lanes.<lane>;
# Claude Code by default). team.json "agent" sets every lane, including the meta lane, and wins over those two fields.
# team.json routing.lanes.<lane> {agent?, model?} (aw-meta route --apply) then puts that lane on its routed agent and model,
# and a lane routed that way is exempt from the one-agent rule below.
# Before it creates anything it looks (read-only: has-session) for `<team>-<lane>` sessions of the lanes it would start on tmux's
# DEFAULT socket, where a team started before the switch still runs, and refuses (exit 1) if any exist: starting them again
# would run a second claude on the same transcripts. The owner stops the old team, then relaunches; --allow-legacy skips the check (the meta session never passes it).
#   meta-launch.sh [--team <name>] [--lanes a,b,...] [--no-open] [--dry-run] [--allow-legacy]
#   meta-launch.sh [--team <name>] [--lanes a,b,...] --print-layout   print the team layout (lane_shell, layout_build below) as JSON; starts and opens nothing
#   meta-launch.sh --init-launcher [--viewer warp|print|default-terminal|rex|<terminal id>] [--force] [--stdout]   write launcher.json for this box (rex is never picked without --viewer)
#   AW_META_CONFIG      team config (default $AW_STATE_DIR/meta/teams/<team>/team.json, or the legacy $AW_STATE_DIR/meta/team.json; `aw-meta team-init` writes it)
#   AW_META_TEAM        the team to launch (same as --team); with one team on disk, or a legacy config, none is needed (scripts/meta-team-lib.sh)
#   AW_LAUNCHER_CONFIG  the launcher file (default $AW_STATE_DIR/launcher.json); passed on to each lane's session
#   AW_META_COMMAND_GRACE  seconds the default-terminal viewer waits on macOS for each lane's .command file to start (default 20), then removes its temp dir
#   AW_WARP_LAUNCH_DIR  default ${XDG_DATA_HOME:-~/.local/share}/warp-terminal/launch_configurations (Linux),
#                       ~/.warp/launch_configurations (macOS)
#   AW_META_ALLOW_LEGACY=1  same as --allow-legacy
#   AW_META_LEGACY_TMUX_SOCKET  the `-L` name of the legacy server to check instead of tmux's default (tests point it at a private socket)
#   AW_META_ID_WAIT     seconds a lane whose agent reports its own session id has to report it (default 30; tests)
#   AW_META_BIN         the installed aw-meta (default $AW_STATE_DIR/bin/aw-meta); a launch warns on stderr (one line, never fatal) when
#                       its commit stamp (`aw-meta version`) is older than the Meta sources of this checkout (scripts/meta-version-lib.sh)
#   AW_META_NO_STALE_CHECK=1  skip that check
#   a launch also warns on stderr (one line, never fatal) when systemd's DefaultOOMPolicy for the user manager is not continue
#   (scripts/meta-oom-lib.sh, #2931); AW_META_NO_OOM_CHECK=1 skips that check
set -euo pipefail
self="$0"   # through the ~/.local/bin/aw-meta-launch symlink too; no readlink -f (older macOS has none)
while [ -L "$self" ]; do
  d="$(cd "$(dirname "$self")" && pwd)"; t="$(readlink "$self")"
  case "$t" in /*) self="$t" ;; *) self="$d/$t" ;; esac
done
here="$(cd "$(dirname "$self")" && pwd)"
only=""; team_sel="${AW_META_TEAM:-}"; open=1; dry=0; allow_legacy="${AW_META_ALLOW_LEGACY:-0}"; init=0; init_viewer=""; init_force=0; init_stdout=0; print_layout=0
while [ $# -gt 0 ]; do
  case "$1" in
    --team) team_sel="${2:?--team needs a name}"; shift 2 ;;
    --lanes) only="${2:?--lanes needs a list}"; shift 2 ;;
    --no-open) open=0; shift ;;
    --dry-run) dry=1; shift ;;
    --print-layout) print_layout=1; shift ;;
    --allow-legacy) allow_legacy=1; shift ;;
    --init-launcher) init=1; shift ;;
    --viewer) init_viewer="${2:?--viewer needs a name}"; shift 2 ;;
    --force) init_force=1; shift ;;
    --stdout) init_stdout=1; shift ;;
    *) echo "usage: meta-launch.sh [--team name] [--lanes a,b,...] [--no-open] [--dry-run] [--allow-legacy] [--print-layout] | --init-launcher [--viewer name] [--force] [--stdout]" >&2; exit 2 ;;
  esac
done
if [ "$init" = 0 ] && { [ -n "$init_viewer" ] || [ "$init_force" = 1 ] || [ "$init_stdout" = 1 ]; }; then
  echo "meta-launch: --viewer, --force and --stdout go with --init-launcher" >&2; exit 2
fi
if [ "$print_layout" = 1 ] && { [ "$dry" = 1 ] || [ "$init" = 1 ]; }; then
  echo "meta-launch: --print-layout goes alone: it prints the layout and starts nothing (no --dry-run, no --init-launcher)" >&2; exit 2
fi
[ "$print_layout" = 1 ] && open=0   # nothing opens, so the default-terminal viewer's terminal check below does not apply
command -v jq > /dev/null || { echo "meta-launch: jq is not installed" >&2; exit 1; }
state_dir="${AW_STATE_DIR:-$HOME/.agentic-workflow}"
# shellcheck source=launcher-lib.sh
. "$here/launcher-lib.sh"
# shellcheck source=meta-team-lib.sh
. "$here/meta-team-lib.sh"
# shellcheck source=meta-version-lib.sh
. "$here/meta-version-lib.sh"
# shellcheck source=meta-oom-lib.sh
. "$here/meta-oom-lib.sh"

# --init-launcher: detect this box's terminal and write launcher.json (spec section 4, "The generator"), in the order of
# TerminalDetection.Detect: no GUI session is print; else on macOS the default terminal; else on Linux $TERM_PROGRAM (a Warp
# name is warp, else a row of config/launcher/terminals.json), then $TERMINAL when on PATH (Warp, a terminals.json row by bin,
# else the generic "-T {title} -e" argv), then x-terminal-emulator when on PATH, resolved with readlink -f and treated the
# same way; else Warp when present (nothing else resolved); else the first terminals.json terminal on PATH; else print. The
# default terminal comes first (owner, 2026-11-30). The templates are the file's, not copies. Exit 0 ok, 1 refused
# (the file exists without --force, or the result fails the reader), 2 usage.
init_launcher() {
  local target="${AW_LAUNCHER_CONFIG:-$state_dir/launcher.json}" kind="" why="" row="" t tp
  [ -f "$LAUNCHER_TERMINALS" ] || { echo "meta-launch: $LAUNCHER_TERMINALS is missing" >&2; return 1; }
  term_by_id() { jq -c --arg k "$(printf '%s' "$1" | tr '[:upper:]' '[:lower:]')" '.terminals[] | select((.id | ascii_downcase) == $k or (.name | ascii_downcase) == $k)' "$LAUNCHER_TERMINALS"; }
  if [ -n "$init_viewer" ]; then
    case "$init_viewer" in
      print|warp|default-terminal|rex) kind="$init_viewer"; why="from --viewer" ;;
      *) row="$(term_by_id "$init_viewer")"
         [ -n "$row" ] || { echo "meta-launch: unknown --viewer '$init_viewer' (warp, print, or: $(jq -r '[.terminals[].id] | join(", ")' "$LAUNCHER_TERMINALS"))" >&2; return 2; }
         kind=exec-template; why="from --viewer" ;;
    esac
  elif [ "$(uname -s)" != Darwin ] && [ -z "${DISPLAY:-}${WAYLAND_DISPLAY:-}" ]; then kind=print; why="no GUI session"
  elif [ "$(uname -s)" = Darwin ]; then
    kind=default-terminal; why="macOS default terminal"   # whichever app is registered for .command files (Terminal, iTerm, Rex, Warp, ...)
  else
    tp="${TERM_PROGRAM:-}"
    case "$tp" in WarpTerminal|warp|warp-terminal) kind=warp; why="from \$TERM_PROGRAM" ;; esac
    if [ -z "$kind" ] && [ -n "$tp" ]; then
      row="$(jq -c --arg k "$(printf '%s' "$tp" | tr '[:upper:]' '[:lower:]')" '.terminals[] | select(.termProgram | map(ascii_downcase) | index($k))' "$LAUNCHER_TERMINALS" | head -1)"
      [ -n "$row" ] && { kind=exec-template; why="from \$TERM_PROGRAM"; }
    fi
    # classify <launch program> <program basename> <why>: Warp, a terminals.json row by bin, else the generic argv.
    classify_terminal() {
      case "$2" in
        warp|warp-terminal) kind=warp; why="$3" ;;
        *) row="$(jq -c --arg b "$2" '.terminals[] | select(.bin == $b)' "$LAUNCHER_TERMINALS" | head -1)"
           [ -n "$row" ] || row="$(jq -nc --arg n "$(basename "$1")" --arg l "$1" '{name: $n, argv: [$l, "-T", "{title}", "-e", "{cmd...}"]}')"
           kind=exec-template; why="$3" ;;
      esac
    }
    if [ -z "$kind" ] && [ -n "${TERMINAL:-}" ] && command -v "$TERMINAL" > /dev/null 2>&1; then
      classify_terminal "$TERMINAL" "$(basename "$TERMINAL")" "from \$TERMINAL"
    fi
    if [ -z "$kind" ] && command -v x-terminal-emulator > /dev/null 2>&1; then
      t="$(readlink -f -- "$(command -v x-terminal-emulator)" 2> /dev/null)"
      classify_terminal x-terminal-emulator "$(basename "${t:-x-terminal-emulator}")" "x-terminal-emulator on the login PATH"
    fi
    if [ -z "$kind" ] && command -v warp-terminal > /dev/null 2>&1; then kind=warp; why="Warp found and no other terminal resolved"; fi
    if [ -z "$kind" ]; then
      while IFS= read -r t; do
        if command -v "$(jq -r .bin <<< "$t")" > /dev/null 2>&1; then row="$t"; kind=exec-template; why="first on PATH"; break; fi
      done < <(jq -c '.terminals[]' "$LAUNCHER_TERMINALS")
    fi
    [ -n "$kind" ] || { kind=print; why="no supported terminal found"; }
  fi
  local doc label
  if [ "$kind" = exec-template ]; then
    doc="$(jq -n --argjson t "$row" '{schema: 1, viewer: {kind: "exec-template", name: $t.name, argv: $t.argv}}')"; label="$(jq -r .name <<< "$row")"
  else doc="$(jq -n --arg k "$kind" '{schema: 1, viewer: {kind: $k}}')"; label="$kind"; fi
  if [ "$init_stdout" = 1 ]; then printf '%s\n' "$doc"; return 0; fi
  if [ -e "$target" ] && [ "$init_force" = 0 ]; then
    echo "meta-launch: $target exists: add --force to replace it, or --stdout to print the result" >&2; return 1
  fi
  mkdir -p "$(dirname "$target")"
  local tmp="$target.tmp.$$" msg
  ( umask 077; printf '%s\n' "$doc" > "$tmp" )
  if ! msg="$(launcher_validate "$tmp")"; then unlink "$tmp"; echo "meta-launch: the generated file fails the reader: $msg" >&2; return 1; fi
  mv "$tmp" "$target"
  echo "Wrote $target: $label ($why). The next aw-meta-launch uses it."
}
if [ "$init" = 1 ]; then init_launcher; exit $?; fi

command -v tmux > /dev/null || { echo "meta-launch: tmux is not installed" >&2; exit 1; }
# A binary older than the Meta sources this launcher runs from is the usual reason a fix "didn't take" after a reinstall that was skipped.
[ "${AW_META_NO_STALE_CHECK:-0}" = 1 ] || meta_stale_line "${AW_META_BIN:-$state_dir/bin/aw-meta}" "$here/.." >&2
# One OOM kill in a lane's pane stops the whole pane under systemd's default policy; the line names the drop-in install-meta.sh writes.
[ "${AW_META_NO_OOM_CHECK:-0}" = 1 ] || meta_oom_warn_line "aw-meta-launch:" >&2
if [ -n "${AW_META_CONFIG:-}" ] && [ -z "$team_sel" ]; then   # an explicit config names its team: the state directory follows it
  team_sel="$(jq -r 'if (.team | type) == "string" then .team else empty end' "$AW_META_CONFIG" 2> /dev/null || true)"
fi
meta_resolve "$state_dir" "$team_sel" || exit 2
config="$(meta_pick_config "$team_sel")"   # a lane's AW_META_CONFIG is ignored when --team names another team
meta_dir="$META_DIR"
[ -f "$config" ] || { echo "meta-launch: no team config at $config (run: aw-meta team-init --team <t> --repo <dir> --lanes a,b)" >&2; exit 1; }
team="$(jq -r '.team // empty' "$config")"
if [ -n "$team_sel" ] && [ "$team" != "$team_sel" ]; then
  echo "meta-launch: $config names team '$team', not the selected '$team_sel' (its directory and the team field must agree)" >&2; exit 2
fi
repo="$(jq -r '.repo // empty' "$config")"
all="$(jq -r '[(.metaLane // "meta")] + (.lanes // []) | reduce .[] as $l ([]; if index([$l]) then . else . + [$l] end) | join(",")' "$config")"
tmux_t=(tmux -L "$team")            # every tmux call of this launcher: the team's own socket
IFS=, read -r -a A <<< "$all"        # every lane: the Warp layout always has a pane for each
IFS=, read -r -a L <<< "${only:-$all}"   # the lanes whose tmux sessions this run checks (--lanes)
for n in "$team" "${A[@]}" "${L[@]}"; do
  case "$n" in *[!a-z0-9-]*|"") echo "meta-launch: bad team or lane name '$n'" >&2; exit 2 ;; esac
done
case "$repo" in /*) [ -d "$repo" ] || { echo "meta-launch: repo $repo not found" >&2; exit 1; } ;;
  *) echo "meta-launch: repo must be an absolute path (Warp requires it): '$repo'" >&2; exit 1 ;; esac
meta_lane="$(jq -r '.metaLane // "meta"' "$config")"
launcher_load "$state_dir" || exit 1
launcher_apply_team_agent "$config" "$meta_lane" || exit $?
launcher_apply_routing "$config" "$meta_lane" || exit $?
if [ -n "${AW_LAUNCHER_CONFIG:-}" ]; then   # lanes read the same file: pass it on, as an absolute path (their cwd is the repo)
  AW_LAUNCHER_CONFIG="$(cd "$(dirname "$launcher_file")" && pwd)/$(basename "$launcher_file")"; export AW_LAUNCHER_CONFIG
fi
viewer="$(launcher_viewer_kind)"
lc_env=(); lc_str=""
if [ -n "${AW_LAUNCHER_CONFIG:-}" ]; then lc_env=(-e "AW_LAUNCHER_CONFIG=$AW_LAUNCHER_CONFIG"); lc_str=" -e AW_LAUNCHER_CONFIG=$AW_LAUNCHER_CONFIG"; fi
# The caller's PATH and login shell go to every lane (#2278): tmux runs a new session with the SERVER's environment, which on a
# running server is stale. When SHELL is unset, bash fills it with the account's login shell; /bin/bash is used when the value is
# empty or not executable. AW_META_CALLER_PATH carries the PATH past a
# login profile that resets PATH; meta-lane.sh puts it back first.
sh_bin="${SHELL:-}"; { [ -n "$sh_bin" ] && [ -x "$sh_bin" ]; } || sh_bin=/bin/bash
env_args=(-e "PATH=$PATH" -e "SHELL=$sh_bin" -e "AW_META_CALLER_PATH=$PATH")
env_str=" -e $(shq "PATH=$PATH") -e $(shq "SHELL=$sh_bin") -e $(shq "AW_META_CALLER_PATH=$PATH")"
# tmux overwrites SHELL in a new session with its default-shell, so `env SHELL=` sets it again for the login shell and everything under it.
# AW_META_LANE has to be in the session before the login profile runs (meta-lane.sh exports it too late for a guard like [ -z "$AW_META_LANE" ]).
lane_env_str() { printf '%s -e AW_META_LANE=%s' "$env_str" "$1"; }
lane_cmd() { printf 'exec env SHELL=%s %s -lc %s' "$(shq "$sh_bin")" "$(shq "$sh_bin")" "$(shq "$(shq "$here/meta-lane.sh") $team $1")"; }   # run by tmux through sh -c; fish takes -lc too
# lane_shell <lane>: the shell line a pane runs (Warp): it attaches, or creates the session itself with the same command as step 1,
# so a session that is missing when the terminal opens (a --lanes run, a lane that exited) still runs the lane instead of a plain
# shell under its name. A session the pane creates gets remain-on-exit too, as in step 1.
lane_shell() { printf 'tmux -L %s new -A -s %s -c %s -e AW_META_CONFIG=%s%s%s %s \\; set-option -w remain-on-exit on' "$team" "$team-$1" "$repo" "$config" "$(lane_env_str "$1")" "$lc_str" "$(shq "$(lane_cmd "$1")")"; }
# The team layout (#4517): one document that says what the team looks like, whatever the terminal; each viewer kind has an
# adapter below that turns it into that terminal's own layout or window calls ($defs/layout in schemas/launcher.schema.json,
# docs/csharp/sindri-launcher.md "The team layout"). Lanes in order: every lane of the team config (the meta lane first), then a
# --lanes lane the config does not name. arrangement first-left-rest-stacked: the first lane on the left, the others stacked on the
# right; an adapter that can only open windows opens one per lane. open: the lane is in this run (--lanes). Per lane: attach, the
# argv that attaches to a running session; join, the argv that attaches or creates a plain one; shell, lane_shell's line.
layout_build() {
  local l o
  for l in "${A[@]}" "${L[@]}"; do
    case ",${only:-$all}," in *",$l,"*) o=true ;; *) o=false ;; esac
    jq -nc --arg lane "$l" --arg s "$team-$l" --arg sock "$team" --arg sh "$(lane_shell "$l")" --argjson o "$o" \
      '{lane: $lane, session: $s, open: $o, attach: ["tmux", "-L", $sock, "attach", "-t", "=\($s)"],
        join: ["tmux", "-L", $sock, "new", "-A", "-s", $s], shell: $sh}'
  done | jq -sc --arg t "$team" --arg cwd "$repo" \
    '{schema: 1, team: $t, socket: $t, cwd: $cwd, arrangement: "first-left-rest-stacked", lanes: (reduce .[] as $x ([]; if any(.[]; .lane == $x.lane) then . else . + [$x] end))}'
}
# layout_lanes open|all <jq filter>: the filter's value for each open lane (or every lane), as raw text
layout_lanes() { jq -r --arg w "$1" ".lanes[] | select(\$w == \"all\" or .open) | $2" <<< "$LAYOUT"; }
# layout_argv <lane> <field>: the lane's attach or join argv, NUL-separated
layout_argv() { jq -j --arg l "$1" --arg f "$2" '.lanes[] | select(.lane == $l) | .[$f][] | ., "\u0000"' <<< "$LAYOUT"; }
layout_attach_line() { jq -r --arg l "$1" '.lanes[] | select(.lane == $l) | .attach | join(" ")' <<< "$LAYOUT"; }
agent_of() { launcher_lane_agent "$1" "$meta_lane"; }
proc_of() { # lane: the process name a pane runs while the lane's agent is up
  local a pn; a="$(agent_of "$1")"; pn="$(launcher_agent_field "$a" processName)"
  [ -n "$pn" ] || pn="$(basename "$(launcher_agent_field "$a" bin)")"
  printf '%s' "$pn"
}
for l in "${A[@]}" "${L[@]}"; do launcher_agent_ok "$(agent_of "$l")" || exit 1; done
# A team runs one agent: every lane (not only the ones --lanes selects) resolves to the meta lane's agent. A Codex meta has no
# Claude lane to deliver to and a Claude meta no Codex one (docs/csharp/meta.md "One agent per team"); refused before anything starts.
# A lane that team.json routing.lanes names is exempt: routing it is the owner's decision to run it elsewhere (aw-meta route --apply).
meta_agent="$(agent_of "$meta_lane")"; odd=""
for l in "${A[@]}"; do
  [ "$l" != "$meta_lane" ] && ! launcher_lane_routed "$l" && [ "$(agent_of "$l")" != "$meta_agent" ] && odd="${odd:+$odd, }$l ($(agent_of "$l"))"
done
if [ -n "$odd" ]; then
  echo "meta-launch: a team runs one agent: the meta lane '$meta_lane' runs $meta_agent, but $odd do not. Fix launcher.json: set meta.lanes.$meta_lane to the lanes' agent, or put the lanes back on $meta_agent (meta.lanesAgent and meta.lanes.<lane>). Or set agent in team.json to one catalog id: it sets every lane, including the meta lane, and wins over launcher.json." >&2
  exit 1
fi
# A Claude lane is messaged with SendMessage, which only a Claude meta has (lane-send refuses a Claude lane): a lane routed to
# Claude under a meta on another agent would come up unreachable.
for l in "${A[@]}"; do
  if [ "$l" != "$meta_lane" ] && launcher_lane_routed "$l" && [ "$(agent_of "$l")" = claude-code ] && [ "$meta_agent" != claude-code ]; then
    echo "meta-launch: lane '$l' is routed to claude-code, but the meta lane '$meta_lane' runs $meta_agent: the meta can't message a Claude lane. Route the lane to $meta_agent, or run the meta on claude-code." >&2
    exit 1
  fi
done
LAYOUT="$(layout_build)" || { echo "meta-launch: could not build the team layout" >&2; exit 1; }
if [ "$print_layout" = 1 ]; then jq . <<< "$LAYOUT"; exit 0; fi
if [ "$viewer" = exec-template ] && [ "$(jq -r '.viewer.argv | type' <<< "$LAUNCHER_DOC")" != array ]; then
  echo "meta-launch: SND-LAUNCH-011: viewer.argv is required for an exec-template viewer (in ${launcher_file:-launcher.json})" >&2; exit 1
fi
# viewer_argv <lane> <name>: the exec-template argv for one lane, NUL-separated (the attach command is {cmd...})
viewer_argv() {
  local w=() a
  while IFS= read -r -d '' a; do w+=("$a"); done < <(layout_argv "$1" attach)
  launcher_expand "$(jq -c .viewer.argv <<< "$LAUNCHER_DOC")" "$repo" "$team-$1" "$team-$1" "" "" "" "${w[@]}"
}
if [ "$viewer" = exec-template ]; then   # a refusal (an expansion starting with "-") stops the launch before any session exists
  for l in "${L[@]}"; do viewer_argv "$l" > /dev/null || exit 1; done
fi
# The default-terminal viewer on Linux needs a terminal launcher; with none, refuse before any session exists (--no-open never runs one).
dt_linux=()
if [ "$viewer" = default-terminal ] && [ "$(uname -s)" != Darwin ] && [ "$open" = 1 ]; then
  if command -v xdg-terminal-exec > /dev/null 2>&1; then dt_linux=(xdg-terminal-exec)
  elif command -v x-terminal-emulator > /dev/null 2>&1; then dt_linux=(x-terminal-emulator -e)
  else
    echo "meta-launch: viewer default-terminal: neither xdg-terminal-exec nor x-terminal-emulator is on PATH. Install one, pick another viewer (aw-meta-launch --init-launcher --viewer print --force), or attach by hand: tmux -L $team attach -t =$team-<lane>" >&2
    exit 1
  fi
fi
# The rex viewer needs the rex CLI and a Rex server that already runs; with either missing, refuse before any session exists.
# Every rex call carries --autostart=false: this launcher never starts a server (a bare `rex server status` would).
# --no-open and --dry-run run no rex, so they need neither.
rex_c=(rex --autostart=false)
if [ "$viewer" = rex ] && [ "$open" = 1 ] && [ "$dry" = 0 ]; then
  if ! command -v rex > /dev/null 2>&1; then
    if [ "$(uname -s)" = Darwin ]; then
      echo "meta-launch: viewer rex: rex is not on PATH. The Rex app ships the CLI: put the \`rex\` the Rex app installs on PATH, then rerun; or pick another viewer (aw-meta-launch --init-launcher --viewer print --force)" >&2
    else
      echo "meta-launch: viewer rex: rex is not on PATH. Install the Rex server (Superlogical's Linux install, https://www.superlogical.com/rex/docs/linux/installation), run \`rex server install\`, then rerun; or pick another viewer (aw-meta-launch --init-launcher --viewer print --force)" >&2
    fi
    exit 1
  fi
  rex_rc=0; "${rex_c[@]}" server status > /dev/null 2>&1 < /dev/null || rex_rc=$?
  if [ "$rex_rc" != 0 ]; then
    if [ "$(uname -s)" = Darwin ]; then
      echo "meta-launch: viewer rex: the Rex server is not reachable (\`${rex_c[*]} server status\` exited $rex_rc). On a Mac, open the Rex app (Rex.app runs the server), then rerun; this launcher never starts one" >&2
    else
      echo "meta-launch: viewer rex: the Rex server is not reachable (\`${rex_c[*]} server status\` exited $rex_rc). Run \`rex server install\` once (a systemd user unit starts the server), then rerun; this launcher never starts one" >&2
    fi
    exit 1
  fi
fi
for l in "${L[@]}"; do
  a="$(agent_of "$l")"
  [ "$a" = claude-code ] && continue
  [ "$l" = "$meta_lane" ] && continue   # the meta is not a lane that gets messages: the note is about the lanes that take part
  # A CLI with a hook system (the catalog's reportedId.hook) takes part through the lane hooks scripts/install-meta.sh installs;
  # one without can only be launched.
  if [ "$(jq -r --arg id "$a" '(.[$id].reportedId.hook // false) == true' <<< "$LAUNCHER_CAT")" = true ]; then
    echo "lane $l: $a, takes part in the obligations through its hooks (scripts/install-meta.sh installs them)"
  else
    echo "lane $l: $a, launch-only: no obligations"
  fi
done
if [ "$(uname -s)" = Darwin ]; then default_dir="$HOME/.warp/launch_configurations"
else default_dir="${XDG_DATA_HOME:-$HOME/.local/share}/warp-terminal/launch_configurations"; fi
dir="${AW_WARP_LAUNCH_DIR:-$default_dir}"
yaml="$dir/$team-team.yaml"

# claude_in_pane <session> <process name>: the lane's agent process (claude, or the catalog's processName) runs under the
# pane (started by meta-lane.sh, or by hand from the fallback shell after an exit, which leaves the .exited marker behind).
claude_in_pane() {
  local root; root="$("${tmux_t[@]}" display-message -p -t "=$1:" '#{pane_pid}' 2> /dev/null)" || return 1
  [ -n "$root" ] || return 1
  ps -A -o pid= -o ppid= -o comm= 2> /dev/null | awk -v root="$root" -v pn="$2" '
    { pid[NR] = $1; ppid[NR] = $2; comm[NR] = $3 }
    END { tree[root] = 1; grew = 1
      while (grew) { grew = 0; for (i = 1; i <= NR; i++) if ((ppid[i] in tree) && !(pid[i] in tree)) { tree[pid[i]] = 1; grew = 1 } }
      for (i = 1; i <= NR; i++) if ((pid[i] in tree) && comm[i] ~ ("(^|/)" pn "$")) exit 0
      exit 1 }'
}

# A lane whose agent reports its own session id (sessionId: reported) is waited for: meta-lane.sh leaves
# lane-sessions/<lane>.settled once the id is recorded (or refused as ambiguous), and the next lane is started after that.
# A lane that exits before it can watch (a refused prompt, an empty argv) leaves <lane>.failed with the reason and .settled,
# and the launcher prints that reason at once.
# meta-lane.sh serialises such lanes itself too (a start lock), so a Warp pane that creates its session is safe as well.
# AW_META_ID_WAIT seconds at most.
mark_start() { # lane: clear the previous start's markers
  mkdir -p "$meta_dir/lane-sessions"
  rm -f "$meta_dir/lane-sessions/$1.settled" "$meta_dir/lane-sessions/$1.ambiguous" "$meta_dir/lane-sessions/$1.failed"
}
wait_reported() { # lane
  local d="$meta_dir/lane-sessions" n
  n=$(( ${AW_META_ID_WAIT:-30} * 10 ))
  if [ "$(launcher_agent_field "$(agent_of "$1")" sessionId)" = reported ]; then
    while [ "$n" -gt 0 ]; do
      [ -e "$d/$1.settled" ] && break
      sleep 0.1; n=$((n - 1))
    done
    if [ -s "$d/$1.failed" ]; then echo "meta-launch: lane $1 failed to start: $(cat "$d/$1.failed")" >&2
    elif [ "$n" -le 0 ]; then echo "meta-launch: lane $1 has not reported its session id after ${AW_META_ID_WAIT:-30}s" >&2
    elif [ -e "$d/$1.ambiguous" ]; then echo "meta-launch: lane $1: ambiguous session id (more than one new session file); no id recorded" >&2; fi
  fi
}

# 0. The switch to the team's own socket: sessions of this run's lanes still on tmux's default socket mean the old team is
# running. Starting them again here would run a second agent per transcript, so refuse until the owner stops the old team.
# Read-only (has-session) and with TMUX unset, so it never follows a client's server. A team named "default" has no legacy socket.
if [ "$allow_legacy" != 1 ] && [ "$team" != default ]; then
  if [ -n "${AW_META_LEGACY_TMUX_SOCKET:-}" ]; then legacy_t=(env -u TMUX tmux -L "$AW_META_LEGACY_TMUX_SOCKET"); legacy_s="tmux -L $AW_META_LEGACY_TMUX_SOCKET"; else legacy_t=(env -u TMUX tmux); legacy_s=tmux; fi
  [ "$dry" = 1 ] && echo "[dry-run] legacy-socket check: $legacy_s has-session -t =$team-<lane> for each lane (refuses if any exists)"
  legacy_found=()
  # The Warp layout has a pane (tmux new -A) for every lane, so with that viewer every lane is checked; print and
  # exec-template, default-terminal and rex only attach to the lanes of this run.
  if [ "$viewer" = exec-template ] || [ "$viewer" = print ] || [ "$viewer" = default-terminal ] || [ "$viewer" = rex ]; then legacy_lanes=("${L[@]}"); else
    # Warp: every team lane, plus a --lanes lane the team config doesn't name (the layout opens a pane for it too, #4534).
    legacy_lanes=("${A[@]}")
    for l in "${L[@]}"; do case " ${A[*]} " in *" $l "*) ;; *) legacy_lanes+=("$l") ;; esac; done
  fi
  for l in "${legacy_lanes[@]}"; do "${legacy_t[@]}" has-session -t "=$team-$l" 2> /dev/null && legacy_found+=("$team-$l"); done
  if [ "${#legacy_found[@]}" -gt 0 ]; then
    echo "meta-launch: team $team still runs on tmux's default socket (${legacy_found[*]}). Starting its lanes here would run each agent twice on the same transcripts." >&2
    echo "meta-launch: the owner must stop the old team (kill those sessions on the default socket or close their panes), then relaunch." >&2
    exit 1
  fi
fi

# 1. tmux sessions: create the missing ones (detached), keep the live ones.
# Every lane pane keeps remain-on-exit on (#2856): when the pane's process is killed (the kernel's OOM killer took chrome
# in a lane's pane, and systemd then stopped the whole pane), tmux keeps the dead pane and the session instead of
# closing them, and the next run restarts it in place.
remain_on_exit() { # session
  if [ "$dry" = 1 ]; then echo "[dry-run] ${tmux_t[*]} set-option -w -t =$1: remain-on-exit on"
  # A lane that ended already (refused at start, its session gone) has no window to set: never a launch failure.
  else "${tmux_t[@]}" set-option -w -t "=$1:" remain-on-exit on > /dev/null 2>&1 || true; fi
}
pane_dead() { [ "$("${tmux_t[@]}" display-message -p -t "=$1:" '#{pane_dead}' 2> /dev/null)" = 1 ]; }
restart() { # lane session reason
  if [ "$dry" = 1 ]; then echo "[dry-run] ${tmux_t[*]} respawn-pane -k -t $2 -c $repo$(lane_env_str "$1") $(lane_cmd "$1")"; return; fi
  mark_start "$1"
  "${tmux_t[@]}" respawn-pane -k -t "=$2:" -c "$repo" -e "AW_META_CONFIG=$config" "${env_args[@]}" -e "AW_META_LANE=$1" ${lc_env[@]+"${lc_env[@]}"} "$(lane_cmd "$1")"
  echo "tmux $2: restarted ($3)"
  wait_reported "$1"
}
for l in "${L[@]}"; do
  s="$team-$l"
  if "${tmux_t[@]}" has-session -t "=$s" 2> /dev/null; then
    # The pane's process was killed and remain-on-exit kept the dead pane: start the lane again in place.
    # Claude exited or crashed and the pane fell back to its shell (meta-lane.sh left <lane>.exited): the same, resumed by id.
    # A pane still running claude is never touched.
    if pane_dead "$s"; then restart "$l" "$s" "its pane had died"
    elif [ ! -f "$meta_dir/lane-sessions/$l.exited" ] || claude_in_pane "$s" "$(proc_of "$l")"; then echo "tmux $s: running"
    else restart "$l" "$s" "claude had exited"
    fi
  elif [ "$dry" = 1 ]; then echo "[dry-run] ${tmux_t[*]} new-session -d -s $s -c $repo$(lane_env_str "$l") $(lane_cmd "$l")"
  else
    mark_start "$l"
    "${tmux_t[@]}" new-session -d -s "$s" -c "$repo" -e "AW_META_CONFIG=$config" "${env_args[@]}" -e "AW_META_LANE=$l" ${lc_env[@]+"${lc_env[@]}"} "$(lane_cmd "$l")"
    echo "tmux $s: started"
    wait_reported "$l"
  fi
  remain_on_exit "$s"
done

# 2. The viewer: the adapter for viewer.kind turns the team layout into the terminal's own layout or windows.
# Warp adapter: a launch configuration, the first lane on the left and the others stacked on the right, each pane running the
# lane's shell line. It has a pane for every lane of the layout, so --lanes changes nothing in it.
pane() { # indent shell-line
  printf '%s- cwd: %s\n%s  commands:\n%s    - exec: %s\n' "$1" "$repo" "$1" "$1" "$2"
}
render() {
  local shells=()
  while IFS= read -r l; do shells+=("$l"); done < <(layout_lanes all .shell)
  echo "# Written by scripts/meta-launch.sh from $config; rerun it rather than editing."
  echo "name: $team team"
  echo "windows:"
  echo "  - tabs:"
  echo "      - title: $team"
  echo "        layout:"
  if [ "${#shells[@]}" = 1 ]; then
    printf '          cwd: %s\n          commands:\n            - exec: %s\n' "$repo" "${shells[0]}"
    return
  fi
  echo "          split_direction: vertical"
  echo "          panes:"
  pane "            " "${shells[0]}"
  echo "            - split_direction: horizontal"
  echo "              panes:"
  for l in "${shells[@]:1}"; do pane "                " "$l"; done
}
viewer_warp() {
  if [ "$dry" = 1 ]; then echo "[dry-run] would write $yaml:"; render; return 0; fi
  mkdir -p "$dir"
  render > "$yaml.tmp"
  mv "$yaml.tmp" "$yaml"
  echo "warp: $yaml"

  # 3. Open it in Warp.
  if [ "$open" = 1 ]; then
    # Warp opens a launch configuration by its name (the YAML's name:, URI-encoded), not by its file path.
    uri="warp://launch/$(jq -rn --arg n "$team team" '$n|@uri')"
    echo "warp: opening $uri"
    hint="open $uri in Warp (Command Palette → Launch Configuration → $team team)"
    # an open that fails (no app registered for warp://) leaves the sessions and the layout in place: print the manual way, exit 0
    if [ "$(uname -s)" = Darwin ]; then open "$uri" || echo "warp: could not open it; $hint"
    elif command -v xdg-open > /dev/null; then xdg-open "$uri" > /dev/null 2>&1 &
    elif command -v warp-terminal > /dev/null; then warp-terminal "$uri" > /dev/null 2>&1 &
    else echo "$hint"; fi
  fi
}

# Print adapter: nothing opens; the attach argv of each open lane, one line each.
viewer_print() {
  [ "$dry" = 1 ] && echo "[dry-run] would print:"
  layout_lanes open '.attach | join(" ")'
}

# Exec-template adapter: one window per open lane running the file's argv, with {title} and {name} the session name, {cwd} the
# repo and {cmd...} the lane's attach argv. The window is started detached; a terminal that is not installed never stops the
# sessions (spec SL5): the attach command is printed instead.
viewer_exec() {
  local name argv l a lanes=()
  name="$(jq -r '.viewer.name // .viewer.argv[0]' <<< "$LAUNCHER_DOC")"
  while IFS= read -r l; do lanes+=("$l"); done < <(layout_lanes open .lane)
  for l in "${lanes[@]}"; do
    argv=(); while IFS= read -r -d '' a; do argv+=("$a"); done < <(viewer_argv "$l")
    if [ "$dry" = 1 ]; then printf '[dry-run] viewer %s: ' "$name"; printf '%q ' "${argv[@]}"; echo; continue; fi
    [ "$open" = 1 ] || continue
    if ! command -v "${argv[0]}" > /dev/null 2>&1; then
      echo "meta-launch: viewer $name: ${argv[0]} not found; attach by hand:" >&2
      layout_attach_line "$l"
      continue
    fi
    ( "${argv[@]}" > /dev/null 2>&1 < /dev/null & )
    echo "viewer $name: window for $team-$l"
  done
  return 0
}

# Default-terminal adapter: one window per open lane in the user's own terminal, running the lane's join argv (the host stays tmux,
# so a closed window loses nothing); on macOS its tmux is written as the absolute path found now (a Terminal login shell may not
# have the caller's PATH); on Linux the launcher passes the caller's environment on, so it is the bare word.
# macOS: one executable .command file per lane in a private dir (mode 0700), opened with `open`; macOS hands it to whichever app is
# registered for .command files, so no terminal is named here. `open` returns before the app reads the file, so the dir cannot go at
# once. The file removes itself as its first line (an open file stays readable after unlink, so the shell still runs the rest), and the
# launcher waits up to AW_META_COMMAND_GRACE seconds (default 20) for every file to be gone, then removes the dir: a file the terminal
# never started cannot outlive the run. A lane whose `open` fails has its file removed at once, so it never holds up the wait (#4530).
# The traps also cover a launcher that is interrupted.
# Linux: xdg-terminal-exec, else x-terminal-emulator -e (picked above, before any session exists).
dt_dir=""
dt_cleanup() {
  if [ -n "$dt_dir" ] && [ -d "$dt_dir" ]; then rm -f "$dt_dir"/*.command; rmdir "$dt_dir" 2> /dev/null; fi
  dt_dir=""; return 0
}
viewer_default_terminal() {
  local l s w a line tmux_bin f n grace="${AW_META_COMMAND_GRACE:-20}" lanes=()
  tmux_bin="$(command -v tmux)"
  while IFS= read -r l; do lanes+=("$l"); done < <(layout_lanes open .lane)
  if [ "$(uname -s)" = Darwin ]; then
    [ "$dry" = 1 ] || [ "$open" = 1 ] || return 0
    if [ "$dry" = 0 ]; then
      dt_dir="$(mktemp -d "${TMPDIR:-/tmp}/aw-launch.XXXXXX")" || { echo "meta-launch: could not make a temp dir" >&2; return 1; }
      trap 'dt_cleanup' EXIT; trap 'dt_cleanup; exit 1' HUP INT TERM
      chmod 700 "$dt_dir"
    fi
    for l in "${lanes[@]}"; do
      s="$team-$l"; w=(); while IFS= read -r -d '' a; do w+=("$a"); done < <(layout_argv "$l" join)
      w[0]="$tmux_bin"; line=""; for a in "${w[@]}"; do line="$line $(shq "$a")"; done; line="${line# }"
      if [ "$dry" = 1 ]; then echo "[dry-run] default-terminal: $s: open <private dir>/$s.command (cd $(shq "$repo") && exec $line)"; continue; fi
      f="$dt_dir/$s.command"
      ( umask 077
        printf '#!/bin/sh\nrm -f -- "$0"\ncd %s || exit 1\nexec %s\n' "$(shq "$repo")" "$line" > "$f" )
      chmod 700 "$f"
      if open "$f"; then echo "viewer default-terminal: window for $s"
      else   # no terminal will ever run this file, so it goes now; the grace wait below counts only files a terminal was handed
        rm -f -- "$f"
        echo "meta-launch: viewer default-terminal: open $s.command failed; attach by hand:" >&2; layout_attach_line "$l"
      fi
    done
    [ "$dry" = 1 ] && return 0
    n=$((grace * 10))
    while [ "$n" -gt 0 ] && [ -n "$(ls -A "$dt_dir" 2> /dev/null)" ]; do sleep 0.1; n=$((n - 1)); done
    dt_cleanup
    return 0
  fi
  for l in "${lanes[@]}"; do
    s="$team-$l"; w=(); while IFS= read -r -d '' a; do w+=("$a"); done < <(layout_argv "$l" join)
    if [ "$dry" = 1 ]; then echo "[dry-run] default-terminal: $s: $(command -v xdg-terminal-exec > /dev/null 2>&1 && echo xdg-terminal-exec || echo 'x-terminal-emulator -e') ${w[*]}"; continue; fi
    [ "$open" = 1 ] || continue
    ( cd "$repo" && "${dt_linux[@]}" "${w[@]}" > /dev/null 2>&1 < /dev/null & )
    echo "viewer default-terminal: window for $s"
  done
  return 0
}

# Rex adapter (#4589): one Rex session labelled <team> on the local Rex server, in the layout's arrangement: the first open lane
# is the session's first block, the second is split to its right, each further one is split below the block before it. Every block
# runs its lane's join argv (the host stays tmux, so a closed block loses nothing). Rex has no window here: the Linux build is the
# server only, and the Rex app (macOS) shows the server's sessions, so the output names the session to open and never a window.
# The calls, from Superlogical's CLI reference (not yet run against a real rex):
#   rex ls --json                                   .sessions[] {session_id, label}: a session labelled <team> is kept, no second one
#                                                   (any other shape is refused: exit 1, no session made)
#   rex new <team> --cwd <repo> --json -- <argv>    .session_id
#   rex split -s <sid> --split=right --cwd <repo> --json -- <argv>                         .block_ids[0]
#   rex split -s <sid> -b <block> --split=below --ratio R --cwd <repo> --json -- <argv>    .block_ids[0], the next anchor
# R is the percentage the new block takes of the block it splits: with n lanes still to place, this one included, n/(n+1), rounded,
# so the right-hand blocks end the same height (three of them: 67, then 50). Targets are the ids rex returned, never labels (two
# sessions can share a label). A call that fails or returns no id stops the launch (exit 1): the session may be half built.
rex_q() { local a s=""; for a in "$@"; do s="$s $(shq "$a")"; done; printf '%s' "${s# }"; }
viewer_rex() {
  local l a i n r k out rc have id why fix sid="" blk="" lanes=() w=() cmd=()
  while IFS= read -r l; do lanes+=("$l"); done < <(layout_lanes open .lane)
  [ "${#lanes[@]}" -gt 0 ] || return 0
  [ "$dry" = 1 ] || [ "$open" = 1 ] || return 0
  k=$(( ${#lanes[@]} - 1 ))
  if [ "$dry" = 1 ]; then
    echo "[dry-run] rex: ${rex_c[*]} server status"
    echo "[dry-run] rex: ${rex_c[*]} ls --json   (a session labelled $team is kept: nothing below runs)"
    sid="<session id>"; blk="<block id>"
  else
    cmd=("${rex_c[@]}" ls --json)
    if out="$("${cmd[@]}" < /dev/null)"; then rc=0; else rc=$?; fi
    if [ "$rc" != 0 ]; then echo "meta-launch: viewer rex: ${cmd[*]} failed (exit $rc); no Rex session was made" >&2; return 1; fi
    # Fail closed on the shape (nobody ran this against a real rex): an answer read as "no session" by mistake makes a second one on every rerun.
    if ! jq -e 'type == "object" and (.sessions | type == "array") and all(.sessions[]; type == "object" and (.label | type == "string") and (.session_id | type == "string"))' <<< "$out" > /dev/null 2>&1; then
      echo "meta-launch: viewer rex: ${cmd[*]} gave an answer aw-meta-launch can't read (it wants {\"sessions\": [{\"session_id\": \"...\", \"label\": \"...\"}]}); no Rex session was made; first line: $(printf '%s\n' "$out" | head -n 1)" >&2
      return 1
    fi
    have="$(jq -r --arg t "$team" '[.sessions[]? | select((.label // "" | tostring | ascii_downcase) == $t) | .session_id | strings][0] // empty' <<< "$out" 2> /dev/null || true)"
    if [ -n "$have" ]; then
      echo "viewer rex: session $team exists ($have), so no second one is made: open session $team in the Rex app. A block whose lane ended does not come back; to rebuild, run \`rex kill $have\`, then rerun"
      return 0
    fi
  fi
  for i in "${!lanes[@]}"; do
    l="${lanes[$i]}"; w=(); while IFS= read -r -d '' a; do w+=("$a"); done < <(layout_argv "$l" join)
    if [ "$i" = 0 ]; then cmd=("${rex_c[@]}" new "$team" --cwd "$repo" --json -- "${w[@]}")
    elif [ "$i" = 1 ]; then cmd=("${rex_c[@]}" split -s "$sid" --split=right --cwd "$repo" --json -- "${w[@]}")
    else
      n=$((k - i + 1)); r=$(( (200 * n + n + 1) / (2 * (n + 1)) ))
      cmd=("${rex_c[@]}" split -s "$sid" -b "$blk" --split=below --ratio "$r" --cwd "$repo" --json -- "${w[@]}")
    fi
    if [ "$dry" = 1 ]; then echo "[dry-run] rex: $(rex_q "${cmd[@]}")"; continue; fi
    if out="$("${cmd[@]}" < /dev/null)"; then rc=0; else rc=$?; fi
    id=""
    if [ "$rc" = 0 ]; then
      if [ "$i" = 0 ]; then id="$(jq -r '.session_id | strings' <<< "$out" 2> /dev/null || true)"
      else id="$(jq -r '.block_ids[0] | strings' <<< "$out" 2> /dev/null || true)"; fi
    fi
    if [ -z "$id" ]; then
      if [ "$rc" != 0 ]; then why="failed (exit $rc)"; elif [ "$i" = 0 ]; then why="returned no session id"; else why="returned no block id"; fi
      if [ -n "$sid" ]; then fix="remove it with \`rex kill $sid\`"; else fix="look for it with \`rex ls\` and remove it with \`rex kill <session id>\`"; fi
      echo "meta-launch: viewer rex: lane $l: $(rex_q "${cmd[@]}") $why. The Rex session $team may be half built: $fix, then rerun. The lanes run in tmux; attach by hand: tmux -L $team attach -t =$team-<lane>" >&2
      return 1
    fi
    if [ "$i" = 0 ]; then sid="$id"; else blk="$id"; fi
    echo "viewer rex: block for $team-$l"
  done
  [ "$dry" = 1 ] && return 0
  echo "viewer rex: session $team ($sid) holds ${#lanes[@]} lane(s): open session $team in the Rex app (from another machine, connect the app to this server first)"
}

# The adapter for each viewer kind; a kind with no adapter of its own gets Warp's (the reader refuses an unknown kind first).
case "$viewer" in
  print) viewer_print ;;
  exec-template) viewer_exec ;;
  default-terminal) viewer_default_terminal ;;
  rex) viewer_rex || exit 1 ;;
  *) viewer_warp ;;
esac
