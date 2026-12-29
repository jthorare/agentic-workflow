#!/usr/bin/env bash
# Tests for config/hooks/block-destructive.sh (#3621). Run: bash config/hooks/tests/block-destructive.test.sh
# 1. Only a real destructive command is judged: quoted text or a heredoc body that mentions one is allowed.
# 2. A block exits 2 with the reason on stderr (Claude Code shows only stderr on a deny) and nothing on stdout.
# Never touches $HOME.
set -uo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
HOOK="$(cd "$DIR/.." && pwd)/block-destructive.sh"
fail=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
export HOME="$WORK/home"; mkdir -p "$HOME"
export AW_STATE_DIR="$WORK/state"

# run_hook <command>: sets rc, out (stdout), err (stderr).
run_hook() {
  local payload; payload="$(jq -nc --arg c "$1" '{tool_name:"Bash",tool_input:{command:$c}}')"
  printf '%s' "$payload" | bash "$HOOK" > "$WORK/out" 2> "$WORK/err"
  rc=$?; out="$(cat "$WORK/out")"; err="$(cat "$WORK/err")"
}
allowed() { run_hook "$2"; check "$1: allowed (exit 0)" "$rc" "0"; }
blocked() {
  run_hook "$2"
  check "$1: blocked (exit 2)" "$rc" "2"
  check "$1: reason on stderr" "$(printf '%s' "$err" | grep -c '^BLOCKED:')" "1"
  check "$1: nothing on stdout" "$out" ""
}

# --- real destructive commands stay blocked, with the reason on stderr ---
blocked "rm -rf" "rm -rf /tmp/some-dir"
blocked "rm -r -f" "rm -r -f build"
blocked "rm --recursive --force" "rm --recursive --force build"
blocked "rm after cd and &&" "cd /tmp && rm -rf out"
blocked "reset --hard" "git reset --hard HEAD~1"
blocked "push --force" "git push --force origin feature"
blocked "checkout ." "git checkout ."
blocked "restore ." "git restore ."
blocked "clean -fd" "git clean -fd"
blocked "bash -c with rm -rf" 'bash -c "rm -rf /tmp/x"'

# --- #3679: wrapped, grouped and quoted forms stay blocked ---
blocked "timeout wrapper" "timeout 30 rm -rf x"
blocked "if / then" "if true; then git reset --hard; fi"
blocked "subshell" "( git clean -fd )"
blocked "brace group" "{ git checkout .; }"
blocked "quoted path" 'rm -rf "dir with space"'
blocked "nohup and a trailing &" "nohup rm -rf x &"
blocked "command substitution" 'x=$(git reset --hard)'
allowed "timeout wrapper around a harmless command" "timeout 30 ls -f"
allowed "echo in then" 'if true; then echo "rm -rf x"; fi'

# --- text that only mentions one is not one ---
allowed "grep with a quoted rm -rf pattern" 'grep -nE "TMPDIR|sandbox|rm -rf" notes.md'
allowed "grep with a single-quoted pattern" "grep -n 'git reset --hard' notes.md"
allowed "commit message that names rm -rf" 'git commit -m "docs: never run rm -rf here"'
allowed "heredoc body with rm -rf" $'cat > notes.md <<\'EOF\'\nrm -rf /tmp/x\ngit reset --hard\nEOF'
allowed "multi-line quoted text" $'git commit -m "first\nrm -rf /\nlast"'

# --- commands that are fine ---
allowed "rm of one file" "rm notes.txt"
allowed "rm -r without force" "rm -r build"
allowed "rm and an unrelated -f in another command" "rm notes.txt && ls -f"
allowed "push --force-with-lease" "git push --force-with-lease origin feature"
allowed "checkout .gitignore" "git checkout .gitignore"
allowed "clean dry run" "git clean -n"
allowed "reset --soft" "git reset --soft HEAD~1"
allowed "ls" "ls -la"


# --- a comment is read as the shell reads it: a quote or a heredoc opener in it hides no later line ---
blocked "apostrophe in a comment, then rm -rf" $'# don\'t\nrm -rf x'
blocked "apostrophe in a comment after a command" $'ls # don\'t\ngit reset --hard'
blocked "double quote in a comment" $'# say "hi\ngit clean -fd'
blocked "heredoc opener in a comment" $'# use <<EOF here\nrm -rf x'
blocked "comment right after ;" $'ls ;# don\'t\nrm -rf x'
blocked "comment after a heredoc opener" $'cat <<EOF # don\'t\nbody\nEOF\nrm -rf x'
blocked "# inside a word is no comment" 'echo a#b; rm -rf x'
blocked "escaped space before #" 'echo a\ #b; rm -rf x'
blocked "# after a continued line is part of the word" $'echo a\\\n#; rm -rf x'
blocked "# in a quote inside \$( ) in quotes" 'echo "$(printf "%s #" x)"; rm -rf y'
blocked "# in a parameter expansion" 'echo ${x:- #}; rm -rf y'
# A comment that names one stays blocked, as before: the command is also judged with its comments kept, so that no
# misread comment can let a command through.
blocked "a comment that names rm -rf" 'ls # never rm -rf here'
blocked "a comment that names git reset --hard behind &&" 'ls # && git reset --hard'
blocked "a whole-line comment that names it" $'# git reset --hard\nls'
blocked "apostrophe in a comment, then quoted text" $'# don\'t\necho \'rm -rf x\''

MSG=$'git commit -m "$(cat <<\'EOF\'\nfix: x\n\nsay "part of #6259"\nthe hook blocks rm -rf and git reset --hard\nEOF\n)"'
allowed "a # in quoted text of a message heredoc" "$MSG"
blocked "a command after that message" "$MSG"$'\nrm -rf x'

# --- a tool the hook needs fails: the command is blocked with one line, never let through ---
# A stand-in fails in each way a tool can; "missing" is a PATH that holds every tool but that one.
REAL_PATH="$PATH"
mkdir -p "$WORK/tools"
for t in bash sh cat jq awk grep sed dirname printf env; do
  p="$(command -v "$t")"; case "$p" in /*) ln -sf "$p" "$WORK/tools/$t" ;; esac
done
# broken_run <tool> <exit 1|exit 2|kill|missing> <command>: sets rc, out, err.
broken_run() {
  local payload stub="$WORK/stub" path
  payload="$(jq -nc --arg c "$3" '{tool_name:"Bash",tool_input:{command:$c}}')"
  rm -r "$stub" 2>/dev/null; mkdir -p "$stub"
  case "$2" in
    missing) cp -R "$WORK/tools/." "$stub/"; rm "$stub/$1"; path="$stub" ;;
    kill) printf '#!/bin/sh\nkill -9 $$\n' > "$stub/$1"; chmod +x "$stub/$1"; path="$stub:$REAL_PATH" ;;
    *) printf '#!/bin/sh\ncat >/dev/null 2>&1\n%s\n' "$2" > "$stub/$1"
       [ "$1" != cat ] || printf '#!/bin/sh\n%s\n' "$2" > "$stub/$1"
       chmod +x "$stub/$1"; path="$stub:$REAL_PATH" ;;
  esac
  printf '%s' "$payload" | PATH="$path" "$BASH" "$HOOK" > "$WORK/out" 2> "$WORK/err"
  rc=$?; out="$(cat "$WORK/out")"; err="$(cat "$WORK/err")"
}
# says_probe <row> <tool> <stderr>: the Suggestion line asks the person to run a probe, and a healthy tool answers ok to it.
# macOS sed and cat exit 1 on --version, so a probe of that form calls a healthy tool broken.
says_probe() {
  local probe
  case "$2" in awk) probe='echo ok | awk 1' ;; sed) probe='echo ok | sed -n p' ;; grep) probe='echo ok | grep ok' ;; cat) probe='echo ok | cat' ;; esac
  check "$1: asks the person to run \"$probe\"" \
    "$(printf '%s\n' "$3" | grep -cF "Suggestion: ask the person to run \`$probe\` in their own terminal, because your shell is blocked. It must answer ok")" "1"
  check "$1: the probe answers ok" "$(sh -c "$probe" 2>&1)" "ok"
}
broken() {
  broken_run "$1" "$2" "$3"
  check "$1 $2, $3: blocked (exit 2)" "$rc" "2"
  check "$1 $2, $3: one BLOCKED line" "$(printf '%s\n' "$err" | grep -c '^BLOCKED:')" "1"
  check "$1 $2, $3: names the hook and the tool" "$(printf '%s\n' "$err" | grep -c "^BLOCKED: block-destructive could not check the command: $1 failed\.$")" "1"
  says_probe "$1 $2, $3" "$1" "$err"
}
for how in "exit 1" "kill" "missing"; do broken awk "$how" "rm -rf x"; done
for how in "exit 2" "kill" "missing"; do broken grep "$how" "rm -rf x"; done
for tool in sed cat; do for how in "exit 1" "kill" "missing"; do broken "$tool" "$how" "rm -rf x"; done; done

# --- many short commands are read in one pass, not one grep each ---
MANY="$(printf 'rm a;%.0s' $(seq 4000))"
start=$SECONDS; run_hook "$MANY"; took=$((SECONDS - start))
check "4,000 short segments: allowed" "$rc" "0"
check "4,000 short segments: under 10 s (took ${took} s)" "$([ "$took" -lt 10 ] && echo yes || echo no)" "yes"
run_hook "${MANY}git reset --hard"
check "4,000 short segments, then reset --hard: blocked" "$rc" "2"

# --- bytes and locales: the hook reads any byte in every locale ---
# jq 1.7 turns invalid UTF-8 into U+FFFD. Another jq may pass the raw bytes, and then macOS awk stops ("multibyte
# conversion failure") and macOS grep matches nothing past the bad byte. This stand-in prints the command's bytes as they are.
mkdir -p "$WORK/shim"
cat > "$WORK/shim/jq" <<'SH'
#!/bin/sh
for a in "$@"; do case "$a" in *tool_input.command*) cat > /dev/null; cat "$RAW_COMMAND"; exit 0 ;; esac; done
exec "$REAL_JQ" "$@"
SH
chmod +x "$WORK/shim/jq"
REAL_JQ="$(command -v jq)"
# in_locale <C|en_US.UTF-8|unset> <command> <raw|jq>: sets rc and err.
in_locale() {
  local loc=(LC_ALL="$1") path="$PATH" payload
  [ "$1" != unset ] || loc=(-u LC_ALL -u LC_CTYPE -u LANG)
  [ "$3" != raw ] || path="$WORK/shim:$PATH"
  printf '%s' "$2" > "$WORK/raw"
  payload="$(jq -nc --arg c "$2" '{tool_name:"Bash",tool_input:{command:$c}}')"
  printf '%s' "$payload" | env "${loc[@]}" PATH="$path" REAL_JQ="$REAL_JQ" RAW_COMMAND="$WORK/raw" "$BASH" "$HOOK" > /dev/null 2> "$WORK/err"
  rc=$?; err="$(cat "$WORK/err")"
}
E=$'\xc3\xa9' I=$'\xc3\xaf' BAD=$'\xe9' HALF=$'\xc3'
LOCALES=(C unset)
if locale -a 2>/dev/null | grep -Ei '^en_US\.utf-?8$' >/dev/null; then LOCALES+=(en_US.UTF-8)
else echo "skip - en_US.UTF-8 is not installed: its rows did not run"; fi
for loc in "${LOCALES[@]}"; do
  for via in jq raw; do
    for cmd in "echo $E $I" "printf 'cmd $E $I\n' > /dev/null" "echo $BAD" "ls x$HALF"; do
      in_locale "$loc" "$cmd" "$via"
      check "$loc, $via: allowed: $(printf %q "$cmd")" "$rc" "0"
    done
    for cmd in "rm -rf /tmp/$E" "rm -rf /tmp/$BAD" "rm $BAD -rf x" "git push x$BAD --force" "echo $HALF && git reset --hard" "git clean $BAD -f"; do
      in_locale "$loc" "$cmd" "$via"
      check "$loc, $via: blocked: $(printf %q "$cmd")" "$rc $(printf '%s' "$err" | LC_ALL=C grep -c '^BLOCKED:')" "2 1"
    done
  done
done

# A space that is not ASCII: \s matched these in a UTF-8 locale, so they still separate words.
SPACES=($'\xc2\xa0' $'\xe1\x9a\x80' $'\xe2\x80\x80' $'\xe2\x80\x83' $'\xe2\x80\x8a' $'\xe2\x80\xa8' $'\xe2\x80\xaf' $'\xe2\x81\x9f' $'\xe3\x80\x80')
for loc in "${LOCALES[@]}"; do
  for s in "${SPACES[@]}"; do
    for cmd in "git push$s--force" "rm$s-rf x" "git reset$s--hard"; do
      in_locale "$loc" "$cmd" jq
      check "$loc: blocked with a wide space: $(printf %q "$cmd")" "$rc $(printf '%s' "$err" | LC_ALL=C grep -c '^BLOCKED:')" "2 1"
    done
  done
done

# `<<<` is a here-string, not a heredoc: the lines after it are commands. A no-break space is part of its word, and reading it
# as a plain space before the heredoc pass made a heredoc out of it.
NBSP=$'\xc2\xa0'
blocked "here-string, then a line with reset --hard" $'cat <<< EOF\nbody\ngit reset --hard'
blocked "here-string with no space" $'cat <<<EOF\nbody\ngit reset --hard'
blocked "here-string with a no-break space" "cat <<<${NBSP}EOF"$'\nbody\n'"${NBSP}EOF"$'\ngit reset --hard'
blocked "heredoc word behind a no-break space" "cat <<${NBSP}EOF"$'\nbody\n'"${NBSP}EOF"$'\ngit reset --hard'
blocked "sh -c behind a no-break space" "sh${NBSP}-c 'rm -rf x'"
allowed "tab-stripped heredoc body" $'cat <<-EOF\n\trm -rf x\n\tEOF\nls'

# A long command finishes: the work grows with its length, not with its square. The payload goes through a file because
# it is too long for an argument. perl's alarm stands in for timeout, which macOS has not.
# big <label> <command file> <expected rc>
big() {
  jq -Rsc '{tool_name:"Bash",tool_input:{command:.}}' "$2" > "$WORK/big.json"
  perl -e 'alarm shift; exec @ARGV' 30 "$BASH" "$HOOK" < "$WORK/big.json" > /dev/null 2>&1
  check "$1: exit $3 within 30 s" "$?" "$3"
}
# repeat <text> <times>: the text that many times, on one line.
repeat() { awk -v t="$1" -v n="$2" 'BEGIN { r = ""; while (n > 0) { if (n % 2) r = r t; n = int(n / 2); if (n) t = t t } printf "%s", r }'; }
{ printf 'echo '; repeat aaaaaaaa 131072; } > "$WORK/one-line"
big "1 MB word" "$WORK/one-line" 0
{ repeat 'a;' 524288; printf 'git reset --hard'; } > "$WORK/many"
big "1 MB of short commands, then reset --hard" "$WORK/many" 2
{ repeat 'x <<a ' 174762; printf '\nbody\na\nrm -rf x'; } > "$WORK/heredocs"
big "1 MB of heredoc openers, then rm -rf" "$WORK/heredocs" 2

# The command is also read as the shell reads it: a comment, a shift, a heredoc word with a hyphen and a joined line hide
# nothing.
blocked "apostrophe in a comment line" $'# don\'t\ngit reset --hard'
blocked "apostrophe in a trailing comment" $'ls # don\'t\nrm -rf x'
blocked "heredoc opener in a comment" $'# cat <<EOF\ngit reset --hard'
blocked "shift in arithmetic" $'echo $((1 << n))\ngit reset --hard'
blocked "shift in (( ))" $'(( x = 1<<n ))\nrm -rf x'
blocked "heredoc word with a hyphen" $'cat <<END-X\nbody\nEND-X\ngit reset --hard'
blocked "reset --hard split by a backslash" $'git reset \\\n--hard'
blocked "rm -rf split by a backslash" $'rm \\\n  -rf x'
blocked "a word split by a backslash" $'git res\\\net --hard'
blocked "a # inside quotes inside \$( ) is no comment" 'echo "$(echo "a #b")"; git reset --hard'
blocked "a # inside \${ } is no comment" 'echo ${v:- #}; git reset --hard'
blocked "a # inside quotes inside a commit message substitution" 'git commit -m "$(printf "fix #12")" && git reset --hard'
blocked "a # after \$( )" 'echo $(date)#x; rm -rf x'
blocked "a # in a parameter pattern" 'b=${l%% #*}; git reset --hard'
blocked "a commented-out reset stays blocked: when in doubt it is not a comment" 'ls # && git reset --hard'
allowed "body of a heredoc with a hyphen" $'cat <<END-X\ngit reset --hard\nEND-X'
allowed "heredoc body after a continued opener" $'cat <<EOF \\\n> f\nrm -rf x\nEOF'

[ "$fail" = 0 ] && echo "all passed" || exit 1
