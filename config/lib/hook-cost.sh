#!/usr/bin/env bash
# config/lib/hook-cost.sh — one cost record per hook call (issue 4256; contract docs/hooks/hook-costs.md).
#
# Sourced, never executed. bash 3.2 compatible. Two callers: aw_adapter_run (config/hooks/adapters/common.sh, every
# Codex and Cursor hook) and config/hooks/hook-run.sh (the wrapped Claude hooks). Installed at <hooks>/lib/hook-cost.sh.
#
#   aw_hook_cost_record <hook> <event> <sid> <rc> <t0> <out-bytes> <err-bytes> [call] [skip]
#
# appends one JSON line to ${AW_STATE_DIR:-$HOME/.agentic-workflow}/hook-costs/<sid>.jsonl (or _nosid.jsonl):
#   {"v":1,"ts":…,"hook":"done-gate","hv":"…","provider":"claude","event":"Stop","sid":"…","rc":0,"us":55087,"out":0,"err":139,"call":"…"}
#
# A call the hook's own watchdog ended gets "wd":1 (absent on every other record): the hook left the marker file
# hook-costs/wd/<call> through `aw_failopen <hook> timeout` (config/lib/failopen.sh), and the writer removes it.
#
#   aw_hook_cost_call <sid> <t0>
#
# sets (never exports) AW_HOOK_CALL to <sid>:<pid>:<t0>, the id a caller exports to the hook it runs so the judge can tie
# a decision to this call; the same string goes in the record's "call". Empty when records are off. Builtins only.
# The provider comes from AW_HOOK_PROVIDER (default claude), t0 is an EPOCHREALTIME value (empty = unknown, us null), hv
# is the first line of VERSION beside this file (null when missing).
#
# Logging only, like config/lib/failopen.sh: a subshell with set +eu, output discarded, || true. It never prints, never
# fails and never changes the caller's decision. The write path uses builtins only (works with PATH empty); it forks
# only to mkdir a missing folder and for the size check on about 1 write in 64 (wc -c). Only ids, counts and codes are
# written, each reduced to a fixed character set: never payload text. A symlink, FIFO or device at the file path is never
# opened. Off with AW_JUDGE_CHILD set (the judge's own model call) or AW_HOOK_COST_DISABLE=1.
#
#   aw_hook_cost_skip <hook> <event> <sid> <t0> [call]
#
# the opt-in budget skip (issue 4256 PR 4; docs/hooks/hook-costs.md "Budget skip"): true when the caller must NOT run the
# hook. Both callers ask it right before they would run the hook, and on true they exit 0 and print nothing. Never true
# while records are off (AW_JUDGE_CHILD set or AW_HOOK_COST_DISABLE=1).

_AW_HOOK_COST_LIB="${BASH_SOURCE[0]%/*}"

# aw_hook_cost_call <sid> <t0>: AW_HOOK_CALL="<sid>:<pid>:<t0>", or "" with AW_JUDGE_CHILD set or AW_HOOK_COST_DISABLE=1.
# sid: the session id when it passes the record's rule, else _nosid. pid: this shell's $$. t0: the caller's EPOCHREALTIME
# value with its comma (some locales) turned into a dot, or whole seconds; an empty or unreadable t0 reads the clock now
# (EPOCHREALTIME, else printf's %(%s)T; only bash 3.2, which has neither, forks a `date +%s`).
# The matches run under LC_ALL=C, as the record writer's do, and the caller's LC_ALL is put back: a UTF-8 locale takes
# "é" for a letter of [A-Za-z], so the call would carry a session id that the writer turns into _nosid (issue 4630).
# Putting LC_ALL back prints nothing, also when the caller's value names a locale the box does not have.
aw_hook_cost_call() {
  AW_HOOK_CALL=""
  [ -z "${AW_JUDGE_CHILD:-}" ] || return 0
  [ "${AW_HOOK_COST_DISABLE:-}" != 1 ] || return 0
  local had="${LC_ALL+x}" old="${LC_ALL-}"
  LC_ALL=C
  _aw_hook_cost_call_c "$@"
  { if [ -n "$had" ]; then LC_ALL="$old"; else unset LC_ALL; fi; } 2> /dev/null
  return 0
}
_aw_hook_cost_call_c() {
  local sid="${1:-}" t0="${2:-}"
  [[ $sid =~ ^[A-Za-z0-9][A-Za-z0-9._-]{0,127}$ ]] || sid=_nosid
  if [[ $t0 =~ ^([0-9]{1,20})[.,]([0-9]{1,9})$ ]]; then
    t0="${BASH_REMATCH[1]}.${BASH_REMATCH[2]}"
  elif [[ ! $t0 =~ ^[0-9]{1,20}$ ]]; then
    t0="${EPOCHREALTIME:-}"
    if [[ $t0 =~ ^([0-9]{1,20})[.,]([0-9]{1,9})$ ]]; then
      t0="${BASH_REMATCH[1]}.${BASH_REMATCH[2]}"
    else
      printf -v t0 '%(%s)T' -1 2> /dev/null || t0=""
      [[ $t0 =~ ^[0-9]{1,20}$ ]] || t0="$(date +%s 2> /dev/null)"
      [[ $t0 =~ ^[0-9]{1,20}$ ]] || return 0
    fi
  fi
  AW_HOOK_CALL="$sid:$$:$t0"
  return 0
}

# aw_hook_cost_advisory <hook>: true for the hooks a budget may skip. This is the "advisory" list of
# config/policy/hook-budgets.json, word for word (config/hooks/tests/hook-budget-skip.test.sh pins the two together):
# hooks that only print context for the model, never deny, and write nothing another hook reads. Every other hook always
# runs: the safety group, the gates, any new hook. prompt-sort is NOT on it: `judge prompt-sort` writes the session's
# sort file, and done-gate reads requirements.uiEvidence from that file, so skipping it would drop a gate's input.
aw_hook_cost_advisory() {
  case "${1:-}" in
    judge-health | sindri-nudge | sindri-tasks) return 0 ;;
  esac
  return 1
}

# aw_hook_cost_skip <hook> <event> <sid> <t0> [call]: true (0) only when ALL of these hold, else false (1) = run the hook:
#   - the hook is advisory (above): no file and no variable can make a mandatory hook skip;
#   - the payload has a usable session id (checked under LC_ALL=C, as the writer checks it), and AW_HOOK_SKIP_DISABLE
#     is not 1;
#   - records are on: with AW_HOOK_COST_DISABLE=1 or AW_JUDGE_CHILD set the whole feature is off, so nothing is skipped
#     (a skip with no record would make `skip:N` in `aw-meta hook-costs` count too few);
#   - the over flag $AW_STATE_DIR/meta/hook-costs/over/<sid>.<hook> is a regular file whose first line is "enforce skip".
#     aw-meta's budget check writes that line only for a hook that is over a budget in this session and whose enforce
#     setting is skip (docs/csharp/meta.md "Hook costs and budgets").
# With no flag it costs one case, one match and one file test: builtins only, no fork. On a skip it appends the call's
# cost record with "skip":1 (rc 0, no bytes) and one failopen `budget-skip` row, the way a hook logs its own fail-open
# causes. Any doubt (unreadable flag, a symlink, no state dir) is false: the hook runs. A session past its .full marker
# is still skipped (the hook is over its budget there); that call gets the failopen row and no record.
_aw_hook_cost_sid_ok() {
  local had="${LC_ALL+x}" old="${LC_ALL-}" rc=1
  LC_ALL=C
  [[ ${1:-} =~ ^[A-Za-z0-9][A-Za-z0-9._-]{0,127}$ ]] && rc=0
  { if [ -n "$had" ]; then LC_ALL="$old"; else unset LC_ALL; fi; } 2> /dev/null
  return "$rc"
}
aw_hook_cost_skip() {
  local hook="${1:-}" sid="${3:-}" root f line=""
  hook="${hook#aw:}"
  aw_hook_cost_advisory "$hook" || return 1
  [ "${AW_HOOK_SKIP_DISABLE:-}" != 1 ] || return 1
  [ -z "${AW_JUDGE_CHILD:-}" ] && [ "${AW_HOOK_COST_DISABLE:-}" != 1 ] || return 1
  _aw_hook_cost_sid_ok "$sid" || return 1
  if [ -n "${AW_STATE_DIR:-}" ]; then
    root="$AW_STATE_DIR"
  elif [ -n "${HOME:-}" ]; then
    root="$HOME/.agentic-workflow"
  else
    return 1
  fi
  f="$root/meta/hook-costs/over/$sid.$hook"
  [ -f "$f" ] && [ ! -L "$f" ] || return 1
  { IFS= read -r line < "$f"; } 2> /dev/null
  [ "$line" = "enforce skip" ] || return 1
  aw_hook_cost_record "$hook" "${2:-}" "$sid" 0 "${4:-}" 0 0 "${5:-}" skip
  (
    set +eu
    # shellcheck source=failopen.sh
    [ -f "$_AW_HOOK_COST_LIB/failopen.sh" ] && . "$_AW_HOOK_COST_LIB/failopen.sh" \
      && AW_PROVIDER="${AW_HOOK_PROVIDER:-${AW_PROVIDER:-claude}}" aw_failopen "$hook" budget-skip
  ) > /dev/null 2>&1 || true
  return 0
}

aw_hook_cost_record() {
  (
    set +eu
    [ -z "${AW_JUDGE_CHILD:-}" ] || exit 0
    [ "${AW_HOOK_COST_DISABLE:-}" != 1 ] || exit 0
    LC_ALL=C
    hook="${1:-unknown}" event="${2:-}" sid="${3:-}" rc="${4:-}" t0="${5:-}" ob="${6:-}" eb="${7:-}" call="${8:-}" skip_j=""
    # "skip":1 marks a call the budget skip did not run (aw_hook_cost_skip); the field is absent on every other record.
    [ "${9:-}" != skip ] || skip_j=',"skip":1'
    provider="${AW_HOOK_PROVIDER:-claude}"
    if [ -n "${AW_STATE_DIR:-}" ]; then
      dir="$AW_STATE_DIR/hook-costs"
    elif [ -n "${HOME:-}" ]; then
      dir="$HOME/.agentic-workflow/hook-costs"
    else
      exit 0
    fi

    hook="${hook#aw:}"; hook="${hook//[^A-Za-z0-9._:-]/_}"; hook="${hook:0:64}"; [ -n "$hook" ] || hook=unknown
    provider="${provider//[^A-Za-z0-9._-]/_}"; provider="${provider:0:16}"
    event="${event//[^A-Za-z0-9._:-]/_}"; event="${event:0:64}"
    if [ -n "$event" ]; then event_j="\"$event\""; else event_j=null; fi
    if [[ $sid =~ ^[A-Za-z0-9][A-Za-z0-9._-]{0,127}$ ]]; then name="$sid"; sid_j="\"$sid\""; else name=_nosid; sid_j=null; fi
    [[ $rc =~ ^[0-9]{1,3}$ ]] || rc=null
    [[ $ob =~ ^[0-9]{1,12}$ ]] || ob=null
    [[ $eb =~ ^[0-9]{1,12}$ ]] || eb=null
    if [[ $call =~ ^[A-Za-z0-9._-]{1,128}:[1-9][0-9]{0,9}:[0-9]{1,20}(\.[0-9]{1,9})?$ ]]; then call_j="\"$call\""; else call_j=null; fi

    # "wd":1 marks a call the hook's own watchdog ended: aw_failopen left hook-costs/wd/<call> at the kill. One file test
    # per record; the rm forks only on a kill. A marker made just before the session's .full marker appeared goes too.
    wd_j=""
    if [ "$call_j" != null ] && [ -f "$dir/wd/$call" ] && [ ! -L "$dir/wd/$call" ]; then
      [ -n "$skip_j" ] || wd_j=',"wd":1'
      rm -f "$dir/wd/$call"
    fi

    now="${EPOCHREALTIME:-}"
    ts=null us=null
    if [[ $now =~ ^([0-9]+)[.,]([0-9]{6})$ ]]; then
      ts="${BASH_REMATCH[1]}"
      now_us="${BASH_REMATCH[1]}${BASH_REMATCH[2]}"
      if [[ $t0 =~ ^([0-9]+)[.,]([0-9]{6})$ ]]; then
        us=$((10#$now_us - 10#${BASH_REMATCH[1]}${BASH_REMATCH[2]}))
        [ "$us" -ge 0 ] || us=null
      fi
    else
      printf -v ts '%(%s)T' -1 2> /dev/null || ts=""
      # bash 3.2 (macOS /bin/bash) has neither EPOCHREALTIME nor %(%s)T: one `date +%s`, or the day's sweep never runs.
      [[ $ts =~ ^[0-9]+$ ]] || ts="$(date +%s 2> /dev/null)"
      [[ $ts =~ ^[0-9]+$ ]] || ts=null
    fi

    hv_j=null
    if [ -f "$_AW_HOOK_COST_LIB/VERSION" ]; then
      hv=""
      IFS= read -r hv < "$_AW_HOOK_COST_LIB/VERSION"
      hv="${hv//[^A-Za-z0-9._-]/}"; hv="${hv:0:40}"
      [ -z "$hv" ] || hv_j="\"$hv\""
    fi

    f="$dir/$name.jsonl"
    [ ! -e "$f.full" ] || exit 0
    umask 077
    if [ ! -d "$dir" ]; then
      [ ! -e "$dir" ] && [ ! -L "$dir" ] || exit 0
      mkdir -p "$dir" || exit 0
    fi
    if [ -L "$f" ] || { [ -e "$f" ] && [ ! -f "$f" ]; }; then exit 0; fi
    printf '{"v":1,"ts":%s,"hook":"%s","hv":%s,"provider":"%s","event":%s,"sid":%s,"rc":%s,"us":%s,"out":%s,"err":%s,"call":%s%s%s}\n' \
      "$ts" "$hook" "$hv_j" "$provider" "$event_j" "$sid_j" "$rc" "$us" "$ob" "$eb" "$call_j" "$skip_j" "$wd_j" >> "$f" || exit 0

    # The size cap, checked on about 1 write in 64 so the common path never forks.
    if [ $((RANDOM % 64)) -eq 0 ]; then
      size="$(wc -c < "$f")"
      size="${size//[^0-9]/}"
      if [ -n "$size" ] && [ "$size" -gt "${AW_HOOK_COST_MAX_BYTES:-4194304}" ]; then
        if [ ! -e "$f.full" ] && [ ! -L "$f.full" ]; then : > "$f.full"; fi
      fi
    fi
    # Retention: 14 days by mtime. A session's start sweeps, and so does the first record of each UTC day on the box
    # (stamp file .swept.<day>), so a box whose sessions run for weeks still sweeps (issue 4621). Any other record costs
    # one `[ -e ]` test; two records racing on a new day both sweep, which is harmless.
    sweep=0 day=""
    case "$event" in SessionStart | sessionStart) sweep=1 ;; esac
    [ "$ts" = null ] || day=$((ts / 86400))
    if [ -n "$day" ] && [ ! -e "$dir/.swept.$day" ] && [ ! -L "$dir/.swept.$day" ]; then sweep=1; fi
    if [ "$sweep" = 1 ]; then
      if [ -n "$day" ] && [ ! -e "$dir/.swept.$day" ] && [ ! -L "$dir/.swept.$day" ]; then
        rm -f "$dir"/.swept.*
        : > "$dir/.swept.$day"
      fi
      find "$dir" -maxdepth 1 -type f \( -name '*.jsonl' -o -name '*.jsonl.full' \) -mtime +14 -exec rm -f {} +
      # A watchdog marker whose record was never written (records switched off mid-call).
      [ ! -d "$dir/wd" ] || [ -L "$dir/wd" ] || find "$dir/wd" -maxdepth 1 -type f -mtime +14 -exec rm -f {} +
    fi
    exit 0
  ) > /dev/null 2>&1 || true
  return 0
}
