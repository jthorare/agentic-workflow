#!/usr/bin/env bash
# config/lib/hook-cost.sh — one cost record per hook call (issue 4256; contract docs/hooks/hook-costs.md).
#
# Sourced, never executed. bash 3.2 compatible. Two callers: aw_adapter_run (config/hooks/adapters/common.sh, every
# Codex and Cursor hook) and config/hooks/hook-run.sh (the wrapped Claude hooks). Installed at <hooks>/lib/hook-cost.sh.
#
#   aw_hook_cost_record <hook> <event> <sid> <rc> <t0> <out-bytes> <err-bytes> [call]
#
# appends one JSON line to ${AW_STATE_DIR:-$HOME/.agentic-workflow}/hook-costs/<sid>.jsonl (or _nosid.jsonl):
#   {"v":1,"ts":…,"hook":"done-gate","hv":"…","provider":"claude","event":"Stop","sid":"…","rc":0,"us":55087,"out":0,"err":139,"call":"…"}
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

_AW_HOOK_COST_LIB="${BASH_SOURCE[0]%/*}"

# aw_hook_cost_call <sid> <t0>: AW_HOOK_CALL="<sid>:<pid>:<t0>", or "" with AW_JUDGE_CHILD set or AW_HOOK_COST_DISABLE=1.
# sid: the session id when it passes the record's rule, else _nosid. pid: this shell's $$. t0: the caller's EPOCHREALTIME
# value with its comma (some locales) turned into a dot, or whole seconds; an empty or unreadable t0 reads the clock now
# (EPOCHREALTIME, else printf's %(%s)T; only bash 3.2, which has neither, forks a `date +%s`).
aw_hook_cost_call() {
  AW_HOOK_CALL=""
  [ -z "${AW_JUDGE_CHILD:-}" ] || return 0
  [ "${AW_HOOK_COST_DISABLE:-}" != 1 ] || return 0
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

aw_hook_cost_record() {
  (
    set +eu
    [ -z "${AW_JUDGE_CHILD:-}" ] || exit 0
    [ "${AW_HOOK_COST_DISABLE:-}" != 1 ] || exit 0
    LC_ALL=C
    hook="${1:-unknown}" event="${2:-}" sid="${3:-}" rc="${4:-}" t0="${5:-}" ob="${6:-}" eb="${7:-}" call="${8:-}"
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
      printf -v ts '%(%s)T' -1 2> /dev/null || ts=null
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
    printf '{"v":1,"ts":%s,"hook":"%s","hv":%s,"provider":"%s","event":%s,"sid":%s,"rc":%s,"us":%s,"out":%s,"err":%s,"call":%s}\n' \
      "$ts" "$hook" "$hv_j" "$provider" "$event_j" "$sid_j" "$rc" "$us" "$ob" "$eb" "$call_j" >> "$f" || exit 0

    # The size cap, checked on about 1 write in 64 so the common path never forks.
    if [ $((RANDOM % 64)) -eq 0 ]; then
      size="$(wc -c < "$f")"
      size="${size//[^0-9]/}"
      if [ -n "$size" ] && [ "$size" -gt "${AW_HOOK_COST_MAX_BYTES:-4194304}" ]; then
        if [ ! -e "$f.full" ] && [ ! -L "$f.full" ]; then : > "$f.full"; fi
      fi
    fi
    # Retention: 14 days by mtime, swept by a session's start only, never by a per-tool call.
    case "$event" in
      SessionStart | sessionStart)
        find "$dir" -maxdepth 1 -type f \( -name '*.jsonl' -o -name '*.jsonl.full' \) -mtime +14 -exec rm -f {} + ;;
    esac
    exit 0
  ) > /dev/null 2>&1 || true
  return 0
}
