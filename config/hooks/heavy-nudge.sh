#!/usr/bin/env bash
# aw:heavy-nudge — lightweight PreToolUse Bash nudge (#7482).
# Advises agents when a raw `dotnet build`/`dotnet test`/`dotnet msbuild`/`dotnet publish`/`dotnet pack`/`dotnet restore`/
# `dotnet format`/`dotnet run`/`xcodebuild`/`xcrun simctl`/`ios-sim`/`playwright`/`ui-evidence` command bypasses `heavy`
# (scripts/heavy.sh), or when an explicit MSBuild `-m` flag exceeds the registry cap (or is bare `-m`).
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
command -v perl >/dev/null 2>&1 || exit 0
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

# Single linear-time quote-, newline-, backslash-continuation-, heredoc-, here-string-, and subshell-aware parser in perl
# (no eval; handles 200+ KB in ms). Also performs the single canonical wrapper-prefix stripping (VAR=val, env [-u VAR],
# command, nohup, time, timeout <dur>) and shell-flag scanning (`bash`/`sh`/`zsh` [+-] flags and `-c` unwrapping, keeping
# raw newlines in `-c` payloads until output emission), so Bash below never duplicates prefix or flag parsing.
segments="$(printf '%s' "$cmd" | perl -e '
  use strict;
  use warnings;
  local $/;
  my $src = <STDIN>;
  exit 0 unless defined $src && length $src;

  sub parse_cmd {
    my ($s, $depth) = @_;
    my @out;
    my $len = length($s);
    my ($sq, $dq, $esc) = (0, 0, 0);
    my (@words, @heredocs);
    my ($cur, $in_word) = ("", 0);

    my $flush_word = sub {
      if ($in_word) {
        push @words, $cur if length($cur);
        $cur = "";
        $in_word = 0;
      }
    };
    my $flush_seg = sub {
      $flush_word->();
      return unless @words;
      # Strip shell grouping/control tokens and leading env/wrapper prefixes in one canonical place.
      while (@words) {
        my $w = $words[0];
        if ($w eq "{" || $w eq "(" || $w eq "!" || $w eq "then" || $w eq "do" || $w eq "else" ||
            $w =~ /^[A-Za-z_][A-Za-z0-9_]*=/ || $w eq "env" || $w eq "command" || $w eq "nohup" || $w eq "time") {
          shift @words;
          next;
        }
        if ($w eq "-u") {
          shift @words;
          shift @words if @words;
          next;
        }
        if ($w eq "timeout") {
          shift @words;
          while (@words && $words[0] =~ /^-/) {
            my $tf = shift @words;
            shift @words if ($tf eq "-s" || $tf eq "-k" || $tf eq "--signal" || $tf eq "--kill-after") && @words;
          }
          shift @words if @words;
          next;
        }
        last;
      }
      while (@words && ($words[-1] eq "}" || $words[-1] eq ")")) {
        pop @words;
      }
      if (@words) {
        my $exe = $words[0]; $exe =~ s{^.*/}{};
        if ($exe eq "bash" || $exe eq "sh" || $exe eq "zsh") {
          my $j = 1;
          my $unwrapped = 0;
          while ($j < @words && $words[$j] =~ /^[+-]/ && $words[$j] ne "--") {
            my $fl = $words[$j++];
            if ($fl eq "-c" || $fl =~ /^-[A-Za-z]*c[A-Za-z]*$/) {
              $j++ if ($fl =~ /^-[A-Za-z]*o[A-Za-z]*$/) && $j < @words;
              if ($j < @words && $depth < 2) {
                push @out, parse_cmd($words[$j], $depth + 1);
              }
              $unwrapped = 1;
              last;
            }
            $j++ if ($fl =~ /^[+-][A-Za-z]*o[A-Za-z]*$/) && $j < @words;
          }
          $j++ if !$unwrapped && $j < @words && $words[$j] eq "--";
          if (!$unwrapped && $j < @words) {
            # Normalize shell invocation to ($words[0], script_path, script_args...) with shell flags stripped.
            push @out, [$words[0], @words[$j .. $#words]];
          }
        } else {
          push @out, [@words];
        }
      }
      @words = ();
    };

    my $i = 0;
    while ($i < $len) {
      my $c = substr($s, $i, 1);
      if ($esc) {
        $esc = 0;
        if ($c eq "\r" && $i + 1 < $len && substr($s, $i + 1, 1) eq "\n") { $i += 2; next; }
        if ($c eq "\n") { $i++; next; }
        $cur .= $c; $in_word = 1; $i++; next;
      }
      if ($c eq "\\" && !$sq) { $esc = 1; $i++; next; }
      if ($c eq "\x27" && !$dq) { $sq = !$sq; $in_word = 1; $i++; next; }
      if ($c eq "\"" && !$sq) { $dq = !$dq; $in_word = 1; $i++; next; }
      if (!$sq && !$dq) {
        if ($c eq "#" && !$in_word) {
          my $nl = index($s, "\n", $i);
          last if $nl < 0;
          $flush_seg->();
          $i = $nl;
          $c = "\n";
        }
        if ($c eq "\n") {
          $flush_seg->();
          $i++;
          while (@heredocs && $i < $len) {
            my ($strip, $delim) = @{shift @heredocs};
            while ($i < $len) {
              my $nl = index($s, "\n", $i);
              my $line = ($nl < 0) ? substr($s, $i) : substr($s, $i, $nl - $i);
              $i = ($nl < 0) ? $len : $nl + 1;
              $line =~ s/\r$//;
              $line =~ s/^\t+// if $strip;
              last if $line eq $delim;
            }
          }
          next;
        }
        if ($i + 2 < $len && substr($s, $i, 3) eq "<<<") { $flush_word->(); $i += 3; next; }
        my $two = ($i + 1 < $len) ? substr($s, $i, 2) : "";
        if ($two eq "<<") {
          $flush_word->();
          my $rest = substr($s, $i + 2);
          if ($rest =~ /^(-?)[ \t]*(?:\x27([^\x27]+)\x27|"([^"]+)"|\\?([A-Za-z0-9_.-]+))/) {
            my $strip = length($1) ? 1 : 0;
            my $delim = defined($2) ? $2 : defined($3) ? $3 : $4;
            push @heredocs, [$strip, $delim];
            $i += 2 + $+[0];
            next;
          }
        }
        if ($two eq "&&" || $two eq "||") { $flush_seg->(); $i += 2; next; }
        if ($c eq ";" || $c eq "|" || $c eq "(" || $c eq ")") { $flush_seg->(); $i++; next; }
        if ($c eq " " || $c eq "\t" || $c eq "\r") { $flush_word->(); $i++; next; }
      }
      $cur .= $c; $in_word = 1; $i++;
    }
    $flush_seg->();
    return @out;
  }

  for my $seg (parse_cmd($src, 0)) {
    print join("\x1f", map { (my $w = $_) =~ tr/\x1f\r\n/   /; $w } @$seg), "\n";
  }
' 2>/dev/null)" || exit 0

note=""

# _check_wrapped_heavy <args after heavy/heavy.sh>: check explicit MSBuild -m override on an already-wrapped command.
_check_wrapped_heavy() {
  local marg
  while [ "$#" -gt 0 ]; do
    case "$1" in
      --light|--expensive|--type=*) shift ;;
      --type) shift; [ "$#" -gt 0 ] && shift ;;
      *) break ;;
    esac
  done
  [ "$#" -gt 0 ] || return 0
  heavy_scan_msbuild_m "$@"
  if [ -n "$HEAVY_M_IS_MSBUILD" ] && [ -z "$HEAVY_M_SKIP" ] && [ "$msbuild_cap" -gt 0 ]; then
    marg="$HEAVY_M_ARG"
    [ "${#marg}" -le 64 ] || marg="${marg:0:64}..."
    if [ -n "$HEAVY_M_BARE" ]; then
      note="heavy-nudge: bare $marg uses unbounded MSBuild parallelism (cap is -m:$msbuild_cap). Omit bare -m so heavy injects -m:$msbuild_cap."
    elif [ -n "$HEAVY_M_VAL" ] && [ "$HEAVY_M_VAL" -gt "$msbuild_cap" ]; then
      note="heavy-nudge: $marg exceeds the dotnet-build MSBuild cap (-m:$msbuild_cap). Prefer \`heavy ...\` without overriding -m above $msbuild_cap to avoid CPU load spikes."
    fi
  fi
}

# _has_help_flag <args...>: true when a help or version flag appears before `--`.
_has_help_flag() {
  local a
  for a in "$@"; do
    case "$a" in
      --) return 1 ;;
      -h|-help|--help|-\?|-version|--version|-ver|-showsdks) return 0 ;;
    esac
  done
  return 1
}

while IFS= read -r seg; do
  [ -n "$seg" ] || continue
  IFS=$'\x1f' read -r -a seg_words <<< "$seg"
  [ "${#seg_words[@]}" -gt 0 ] || continue
  set -- "${seg_words[@]}"

  # Check whether this segment is wrapped with heavy / heavy.sh.
  first="${1##*/}"
  if [ "$first" = heavy ] || [ "$first" = heavy.sh ]; then
    shift
    _check_wrapped_heavy "$@"
    [ -n "$note" ] && break
    continue
  fi

  # Command-position guard: only check segments whose executable invokes a heavy tool (or bash/sh running a heavy script).
  # Prevents false positives on git commit/grep/log, cat, ls, echo, rg, sed, awk, etc.
  case "$first" in
    dotnet|xcodebuild|xcrun|playwright|ui-evidence|ios-sim|ios-sim.sh) ;;
    npx)
      # Skip npx options (--yes, -y, --no-install, --package/-p <pkg>, etc.) to find the invoked package.
      _npx_ok=0; _npx_i=2
      while [ "$_npx_i" -le "$#" ]; do
        eval "_npx_a=\"\${$_npx_i}\""
        case "$_npx_a" in
          -p|--package) _npx_i=$((_npx_i + 2)); continue ;;
          -*) _npx_i=$((_npx_i + 1)); continue ;;
          *playwright*|*ui-evidence*) _npx_ok=1; break ;;
          *) break ;;
        esac
      done
      unset _npx_i _npx_a
      [ "$_npx_ok" = 1 ] || continue
      unset _npx_ok ;;
    bash|sh|zsh)
      # Perl already unwrapped `-c` payloads and stripped shell flags so `$2` is the script path.
      case "${2:-}" in
        *heavy.sh)
          shift 2
          _check_wrapped_heavy "$@"
          [ -n "$note" ] && break
          continue ;;
        *ios-sim.sh|*ui-evidence*) ;;
        *) continue ;;
      esac ;;
    *) continue ;;
  esac

  # Skip read-only / help / version subcommands.
  if [ "$first" = dotnet ]; then
    case "${2:-}" in
      ""|--version|--info|--list-sdks|--list-runtimes|--help|-h|clean|sln|new) continue ;;
    esac
    _has_help_flag "${@:2}" && continue
  elif [ "$first" = xcodebuild ]; then
    _has_help_flag "${@:2}" && continue
  elif [ "$first" = ui-evidence ]; then
    case "${2:-}" in
      ""|doctor|--help|-h|--version|-version) continue ;;
    esac
  fi

  # Classify using the single shared classifier from heavy-config.sh.
  cls="$(heavy_classify_cmd "$@")"
  case "$cls" in
    default)
      # Whole-solution / publish / pack / format commands stay on the box-wide `default` pool: advise plain `heavy <cmd>`
      # (never `--type dotnet-build`, which would move them off the memory-guarded `heavy-job.lock` pool).
      if [ "$first" = dotnet ]; then
        case "${2:-}" in
          build|msbuild|publish|pack|restore)
            note="heavy-nudge: run this under \`heavy <cmd>\` instead of invoking dotnet directly (applies the box-wide memory-guarded lock, -m:$msbuild_cap, and MSBUILDDISABLENODEREUSE=1)."
            break ;;
          test)
            note="heavy-nudge: run this under \`heavy <cmd>\` instead of invoking dotnet test directly (applies the heavy lock, CPU, and timeout limits)."
            break ;;
          format)
            note="heavy-nudge: run this under \`heavy <cmd>\` instead of invoking dotnet format directly (applies the box-wide memory-guarded lock and CPU limits)."
            break ;;
        esac
      fi ;;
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
# Pipe note on stdin (never pass payload-derived text on jq argv, .agents/rules/hooks-protocol.md).
printf '%s' "$note" | jq -Rsc '{hookSpecificOutput: {hookEventName: "PreToolUse", additionalContext: .}}' 2>/dev/null || true
exit 0
