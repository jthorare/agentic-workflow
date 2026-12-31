#!/usr/bin/env bash
# aw:heavy-nudge — lightweight PreToolUse Bash nudge (#7482).
# Advises agents when a raw `dotnet build`/`dotnet test`/`dotnet msbuild`/`xcodebuild`/`xcrun simctl`/`ios-sim`/`playwright`/
# `ui-evidence` command bypasses `heavy` (scripts/heavy.sh), or when an explicit MSBuild `-m:<N>` exceeds the class cap.
# Always exits 0 (advisory only, never blocks, never answers permissionDecision allow, never rewrites input).
# Hot path is pure bash with zero forks on non-matching commands. Fails open. Bash 3.2 compatible.
[ -n "${AW_JUDGE_CHILD:-}" ] && exit 0
[ "${AW_HEAVY_NUDGE_DISABLE:-}" = 1 ] && exit 0
[ "${AW_HEAVY_LOCK_HELD:-}" = 1 ] && exit 0

IFS= read -r -d '' INPUT || true
[ -n "$INPUT" ] || exit 0

# Fast pre-filter: only PreToolUse Bash/shell/Shell/run_command payloads mentioning a tracked heavy tool.
case "$INPUT" in
  *'"tool_name"'*)
    case "$INPUT" in
      *'"Bash"'*|*'"shell"'*|*'"Shell"'*|*'"run_command"'*) ;;
      *) exit 0 ;;
    esac ;;
  *) exit 0 ;;
esac

case "$INPUT" in
  *dotnet*|*xcodebuild*|*simctl*|*ios-sim*|*playwright*|*ui-evidence*) ;;
  *) exit 0 ;;
esac

# ---- only a candidate command gets past this line ----
if command -v jq >/dev/null 2>&1; then
  cmd="$(printf '%s' "$INPUT" | jq -r '.tool_input.command // .command // empty' 2>/dev/null)" || exit 0
else
  exit 0
fi
[ -n "$cmd" ] || exit 0

# Collapse newlines to spaces for matching; keep first line/command readable.
flat="$(printf '%s' "$cmd" | tr '\r\n\t' '   ')"
padded=" $flat "
padded="${padded//\/dotnet / dotnet }"
padded="${padded//\/xcodebuild / xcodebuild }"

# Check whether the command already invokes heavy (bare `heavy`, `heavy.sh`, or `bin-r1b/heavy`).
has_heavy=0
case "$padded" in
  *" heavy "*|*"/heavy "*|*" heavy.sh "*|*"/heavy.sh "*) has_heavy=1 ;;
esac

# Load registry helpers when available so the advised -m cap matches the box's registry.
hook_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
for lib in "$hook_dir/lib/heavy-config.sh" "$hook_dir/../lib/heavy-config.sh"; do
  if [ -f "$lib" ]; then . "$lib"; break; fi
done
msbuild_cap=2
if command -v heavy_class_msbuild_m >/dev/null 2>&1; then
  msbuild_cap="$(heavy_class_msbuild_m dotnet-build)"
fi

# Check for explicit MSBuild -m:<N> exceeding the configured cap on dotnet MSBuild commands (even when wrapped).
note=""
case "$padded" in
  *" dotnet build "*|*" dotnet msbuild "*|*" dotnet publish "*|*" dotnet pack "*|*" dotnet restore "*)
    if [ "$msbuild_cap" -gt 0 ]; then
      for tok in $flat; do
        case "$tok" in
          -[mM]:*|/[mM]:*|-[mM][aA][xX][cC][pP][uU][cC][oO][uU][nN][tT]:*|--[mM][aA][xX][cC][pP][uU][cC][oO][uU][nN][tT]:*|/[mM][aA][xX][cC][pP][uU][cC][oO][uU][nN][tT]:*)
            val="${tok#*:}"
            case "$val" in
              ""|*[!0-9]*) ;;
              *)
                if [ "$((10#$val))" -gt "$msbuild_cap" ]; then
                  note="heavy-nudge: $tok exceeds the dotnet-build MSBuild cap (-m:$msbuild_cap). Prefer \`heavy --type dotnet-build ...\` without overriding -m above $msbuild_cap to avoid CPU load spikes."
                  break
                fi ;;
            esac ;;
        esac
      done
    fi ;;
esac

# If not already wrapped with heavy, check if it invokes a class-managed tool directly.
if [ -z "$note" ] && [ "$has_heavy" = 0 ]; then
  # Skip read-only / help / version subcommands.
  case "$padded" in
    *" dotnet --version"*|*" dotnet --info"*|*" dotnet --list-sdks"*|*" dotnet --list-runtimes"*|*" dotnet --help"*|*" dotnet -h"*|*" dotnet clean"*|*" dotnet sln"*|*" dotnet new"*) exit 0 ;;
    *" xcodebuild -version"*|*" xcodebuild -showsdks"*|*" xcodebuild -help"*) exit 0 ;;
  esac
  cls=""
  case "$padded" in
    *" xcodebuild "*) cls="xcodebuild" ;;
    *"ios-sim"*|*"xcrun simctl"*|*" simctl "*) cls="ios-sim" ;;
    *"ui-evidence"*) cls="ui-evidence" ;;
    *"playwright"*) cls="playwright" ;;
    *" dotnet test "*) cls="dotnet-test" ;;
    *" dotnet build "*|*" dotnet msbuild "*|*" dotnet publish "*|*" dotnet pack "*|*" dotnet restore "*) cls="dotnet-build" ;;
  esac
  if [ -n "$cls" ]; then
    extra=""
    case "$cls" in
      dotnet-build) extra=" (applies the dotnet-build slot cap, -m:$msbuild_cap, and MSBUILDDISABLENODEREUSE=1)" ;;
      dotnet-test) extra=" (applies the dotnet-test slot cap and CPU/timeout limits)" ;;
      xcodebuild|ios-sim) extra=" (applies $cls lock isolation)" ;;
      playwright|ui-evidence) extra=" (applies the $cls concurrency cap)" ;;
    esac
    note="heavy-nudge: run this under \`heavy --type $cls <cmd>\` (or \`heavy <cmd>\`) instead of invoking $cls directly$extra."
  fi
fi

[ -n "$note" ] || exit 0
jq -nc --arg ctx "$note" '{hookSpecificOutput: {hookEventName: "PreToolUse", additionalContext: $ctx}}' 2>/dev/null || true
exit 0
