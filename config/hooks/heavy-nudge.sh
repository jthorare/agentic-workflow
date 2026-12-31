#!/usr/bin/env bash
# aw:heavy-nudge — lightweight PreToolUse Bash nudge (#7482).
# Advises agents when a raw `dotnet build`/`dotnet test`/`dotnet msbuild`/`dotnet publish`/`dotnet pack`/`dotnet restore`/
# `dotnet run`/`xcodebuild`/`xcrun simctl`/`ios-sim`/`playwright`/`ui-evidence` command bypasses `heavy` (scripts/heavy.sh),
# or when an explicit MSBuild `-m` flag exceeds the registry cap (or is bare `-m`).
# Shares heavy_classify_cmd and heavy_scan_msbuild_m from config/lib/heavy-config.sh (zero duplicated parsers).
# Always exits 0 (advisory only, never blocks, never answers permissionDecision allow, never rewrites input).
# Hot path is pure bash with zero forks on non-matching commands. Fails open. Bash 3.2 compatible.
[ -n "${AW_JUDGE_CHILD:-}" ] && exit 0
[ "${AW_HEAVY_NUDGE_DISABLE:-}" = 1 ] && exit 0
[ "${AW_HEAVY_LOCK_HELD:-}" = 1 ] && exit 0

IFS= read -r -d '' INPUT || true
[ -n "$INPUT" ] || exit 0

# Fast pre-filter: only canonical PreToolUse Bash payloads mentioning a tracked heavy tool (adapters normalize Codex/Cursor).
case "$INPUT" in
  *'"tool_name"'*)
    case "$INPUT" in
      *'"Bash"'*) ;;
      *) exit 0 ;;
    esac ;;
  *) exit 0 ;;
esac

case "$INPUT" in
  *dotnet*|*xcodebuild*|*simctl*|*ios-sim*|*playwright*|*ui-evidence*|*Aw.Evidence*) ;;
  *) exit 0 ;;
esac

# ---- only a candidate command gets past this line ----
command -v jq >/dev/null 2>&1 || exit 0
# Pipe payload on stdin (never pass payload-sized text on argv, .agents/rules/hooks-protocol.md).
cmd="$(printf '%s' "$INPUT" | jq -r '.tool_input.command // empty' 2>/dev/null)" || exit 0
[ -n "$cmd" ] || exit 0

# Load shared classifier & MSBuild -m parser from heavy-config.sh (installed under <hooks>/lib/ or repo ../lib/).
hook_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
for lib in "$hook_dir/lib/heavy-config.sh" "$hook_dir/../lib/heavy-config.sh"; do
  if [ -f "$lib" ]; then . "$lib"; break; fi
done
command -v heavy_classify_cmd >/dev/null 2>&1 || exit 0
command -v heavy_scan_msbuild_m >/dev/null 2>&1 || exit 0

msbuild_cap="$(heavy_class_msbuild_m dotnet-build)"

# Split compound shell commands on unquoted &&, ||, ;, or newline into one command segment per line (quote-aware awk, no eval).
segments="$(printf '%s\n' "$cmd" | awk '
  {
    n = length($0); sq = 0; dq = 0; esc = 0; buf = ""
    for (i = 1; i <= n; i++) {
      c = substr($0, i, 1)
      if (esc) { buf = buf c; esc = 0; continue }
      if (c == "\\" && !sq) { buf = buf c; esc = 1; continue }
      if (c == "\047" && !dq) { sq = !sq; buf = buf c; continue }
      if (c == "\"" && !sq) { dq = !dq; buf = buf c; continue }
      if (!sq && !dq) {
        two = substr($0, i, 2)
        if (two == "&&" || two == "||") {
          print buf; buf = ""; i++; continue
        }
        if (c == ";" || c == "|") {
          print buf; buf = ""; continue
        }
      }
      buf = buf c
    }
    print buf
  }
')" || exit 0

note=""
while IFS= read -r seg; do
  [ -n "$seg" ] || continue
  # Tokenize the segment on whitespace without globbing.
  set -f
  # shellcheck disable=SC2086
  set -- $seg
  set +f
  [ "$#" -gt 0 ] || continue

  # Strip leading VAR=val env assignments and benign command prefixes.
  while [ "$#" -gt 0 ]; do
    case "$1" in
      [A-Za-z_][A-Za-z0-9_]*=*) shift ;;
      env|command|nohup|time) shift ;;
      -u) shift; [ "$#" -gt 0 ] && shift ;;
      timeout) shift; [ "$#" -gt 0 ] && shift ;;
      *) break ;;
    esac
  done
  [ "$#" -gt 0 ] || continue

  # Check whether this segment is wrapped with heavy / heavy.sh.
  first="${1##*/}"
  if [ "$first" = heavy ] || [ "$first" = heavy.sh ]; then
    shift
    while [ "$#" -gt 0 ]; do
      case "$1" in
        --light|--expensive|--type=*) shift ;;
        --type) shift; [ "$#" -gt 0 ] && shift ;;
        *) break ;;
      esac
    done
    [ "$#" -gt 0 ] || continue
    heavy_scan_msbuild_m "$@"
    if [ -n "$HEAVY_M_IS_MSBUILD" ] && [ -z "$HEAVY_M_SKIP" ] && [ "$msbuild_cap" -gt 0 ]; then
      if [ -n "$HEAVY_M_BARE" ]; then
        note="heavy-nudge: bare $HEAVY_M_ARG uses unbounded MSBuild parallelism (cap is -m:$msbuild_cap). Omit bare -m so heavy injects -m:$msbuild_cap."
        break
      elif [ -n "$HEAVY_M_VAL" ] && [ "$HEAVY_M_VAL" -gt "$msbuild_cap" ]; then
        note="heavy-nudge: $HEAVY_M_ARG exceeds the dotnet-build MSBuild cap (-m:$msbuild_cap). Prefer \`heavy --type dotnet-build ...\` without overriding -m above $msbuild_cap to avoid CPU load spikes."
        break
      fi
    fi
    continue
  fi

  # Command-position guard: only check segments whose executable actually invokes a heavy tool (or bash/sh running one).
  # Prevents false positives on git commit/grep/log, cat, ls, echo, rg, sed, awk, etc.
  case "$first" in
    dotnet|xcodebuild|xcrun|playwright|ui-evidence|ios-sim|ios-sim.sh) ;;
    npx)
      case "${2:-}" in
        *playwright*|*ui-evidence*) ;;
        *) continue ;;
      esac ;;
    bash|sh)
      case "${2:-}" in
        *ios-sim.sh|*ui-evidence*|*heavy.sh)
          if [ "${2##*/}" = heavy.sh ]; then
            shift 2
            while [ "$#" -gt 0 ]; do
              case "$1" in
                --light|--expensive|--type=*) shift ;;
                --type) shift; [ "$#" -gt 0 ] && shift ;;
                *) break ;;
              esac
            done
            [ "$#" -gt 0 ] || continue
            heavy_scan_msbuild_m "$@"
            if [ -n "$HEAVY_M_IS_MSBUILD" ] && [ -z "$HEAVY_M_SKIP" ] && [ "$msbuild_cap" -gt 0 ]; then
              if [ -n "$HEAVY_M_BARE" ]; then
                note="heavy-nudge: bare $HEAVY_M_ARG uses unbounded MSBuild parallelism (cap is -m:$msbuild_cap). Omit bare -m so heavy injects -m:$msbuild_cap."
                break
              elif [ -n "$HEAVY_M_VAL" ] && [ "$HEAVY_M_VAL" -gt "$msbuild_cap" ]; then
                note="heavy-nudge: $HEAVY_M_ARG exceeds the dotnet-build MSBuild cap (-m:$msbuild_cap). Prefer \`heavy --type dotnet-build ...\` without overriding -m above $msbuild_cap to avoid CPU load spikes."
                break
              fi
            fi
            continue
          fi ;;
        *) continue ;;
      esac ;;
    *) continue ;;
  esac

  # Skip read-only / help / version subcommands.
  if [ "$first" = dotnet ]; then
    case "${2:-}" in
      ""|--version|--info|--list-sdks|--list-runtimes|--help|-h|clean|sln|new) continue ;;
    esac
  elif [ "$first" = xcodebuild ]; then
    case "${2:-}" in
      -version|-showsdks|-help|--help) continue ;;
    esac
  fi

  # Classify using the single shared classifier and MSBuild scanner from heavy-config.sh.
  cls="$(heavy_classify_cmd "$@")"
  heavy_scan_msbuild_m "$@"
  if [ "$cls" = default ] && [ -n "$HEAVY_M_IS_MSBUILD" ]; then
    cls="dotnet-build"
  fi
  case "$cls" in
    dotnet-build)
      note="heavy-nudge: run this under \`heavy <cmd>\` (or \`heavy --type dotnet-build <cmd>\`) instead of invoking dotnet directly (applies the slot cap, -m:$msbuild_cap, and MSBUILDDISABLENODEREUSE=1)."
      break ;;
    dotnet-test)
      note="heavy-nudge: run this under \`heavy <cmd>\` (or \`heavy --type dotnet-test <cmd>\`) instead of invoking dotnet test directly (applies the dotnet-test slot cap and CPU/timeout limits)."
      break ;;
    xcodebuild|ios-sim)
      note="heavy-nudge: run this under \`heavy --type $cls <cmd>\` (or \`heavy <cmd>\`) instead of invoking $cls directly (applies $cls lock isolation)."
      break ;;
    playwright|ui-evidence)
      note="heavy-nudge: run this under \`heavy --type $cls <cmd>\` (or \`heavy <cmd>\`) instead of invoking $cls directly (applies the $cls concurrency cap)."
      break ;;
  esac
done <<< "$segments"

[ -n "$note" ] || exit 0
jq -nc --arg ctx "$note" '{hookSpecificOutput: {hookEventName: "PreToolUse", additionalContext: $ctx}}' 2>/dev/null || true
exit 0
