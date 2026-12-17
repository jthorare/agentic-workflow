#!/usr/bin/env bash
# Decides whether a proof gate item of /addressReview may close (skills/_shared/review-proof-gates.md).
# One item per call: the gate, what the implementer reported and the two file paths.
#
#   gate-close.sh --gate proof|regression|sprawl|performance --status fixed|answered|rejected|unresolved|n/a
#                 [--reason TEXT] [--evidence PATH] [--baseline PATH] [--fix-commit SHA]
#
#   gate-close.sh head <branch>    the head sha a close saves as `closed_head_sha`; see "The saved head" below
#
#   --reason     the result's `reason` (a rejection or an n/a), one line
#   --evidence   the result's `evidence` path: the file the implementer wrote, <evidence dir>/<id>.md
#   --baseline   the performance baseline the orchestrator wrote, <evidence dir>/<id>-baseline.md
#   --fix-commit the entry's saved `fix_commit`, or empty
#
# The rule (issues #5268, #5269, #5270):
#   unresolved, answered   stay open: a gate item is closed by evidence or by a reason, never by a reply alone.
#   rejected, n/a          close on a reason that is not blank and is not a deferral. No file is needed.
#   fixed                  closes on the implementer's own evidence file: a regular file, not a link, that holds
#                          text and is not the baseline file. On the performance gate the baseline file must also
#                          exist and hold a source line and at least one more line of text.
#
# The source line of a baseline is its first line that starts with `source:`, in any letter case, with or without a
# list dash in front. The word after the colon must be `production` or `local`; text after that word is a note:
# `source: local`, `- source: local`, `SOURCE: local`, `source: local (EXPLAIN on the dev DB)`. A dash, a slash or an
# underscore is part of the word, so `production-like` and `local-dev` do not count.
#
# A file named `*-baseline.md` is a baseline file, with one exception: a performance id itself ends in `-baseline`
# (`db-no-baseline`), so its evidence file does too. The --baseline path says which id this is: `<id>-baseline.md`
# makes `<id>.md` the item's own evidence name. Every other `*-baseline.md` name is some item's baseline file.
#
# The script can't tell an evidence file of this run from one an earlier run left. The orchestrator moves an old
# `<id>.md` aside before dispatch (gate-evidence-aside.sh), so a file at the path is this run's.
#
# A deferral is a reason that puts the work off ("will monitor", "in a follow-up", "follow-up PR", "same as before")
# and names nothing a reader can check: a `path/file.ext:LINE`, a commit sha, or a command. Any text in backticks is
# a command; `git log`, `rg`, `EXPLAIN QUERY PLAN` and the like also count without them.
# "the follow-up PR #5179 already merged the index; EXPLAIN QUERY PLAN shows SEARCH" is a reason.
# A promise to watch ("we will monitor src/db.js:41") needs a sha or a command: the file alone doesn't back it,
# also when it comes first. Code that says "we will watch" goes in backticks.
# A reason wrongly refused keeps the item open on every run, so a doubtful one closes: "fix src/db.js:41 in a
# follow-up" closes here, and the reply on the PR shows it.
#
# The saved head. /review compares a closed finding's code with `closed_head_sha`, so that sha must hold our fix and
# nothing the gates did not see. `head <branch>` runs after the push, whether it landed or not. It fetches the branch
# from origin and prints `closed_head_sha=<the merge base of HEAD and that branch>`: the newest commit both sides have.
#   the push landed     that is our HEAD, also when somebody pushed right after us.
#   it was rejected     somebody else's commit is on the PR and not in it, so /review sees that commit as a change.
# Then `on_pr=yes` when all of HEAD is on the PR, else `on_pr=no`.
#
# Prints `decision=close` or `decision=open`; on a close `outcome=fixed|rejected|n/a`, and for a performance fix
# `baseline=production|local`; then `reason=<one line>`. A close as `fixed` ends with `fix_commit=<sha>` when the sha of
# --fix-commit is on the branch, else with `fix_commit=none`: the evidence closes the item, and no commit is its fix.
# Exit: 0 a decision or a head was printed, 1 `head` could not read the branch (it prints no sha: save none), 2 usage.
# Bash 3.2 safe; reads the two files, writes nothing. Only `head` uses the network.
set -u

usage() {
  echo "usage: gate-close.sh --gate proof|regression|sprawl|performance --status fixed|answered|rejected|unresolved|n/a [--reason TEXT] [--evidence PATH] [--baseline PATH] [--fix-commit SHA] | head <branch>" >&2
  exit 2
}

if [ "${1:-}" = head ]; then
  if [ "$#" -ne 2 ] || [ -z "$2" ]; then usage; fi
  if ! git fetch -q --no-tags origin "refs/heads/$2" || ! base="$(git merge-base HEAD FETCH_HEAD)"; then
    echo "gate-close: no common commit of HEAD and origin's $2" >&2
    exit 1
  fi
  if [ "$base" = "$(git rev-parse HEAD)" ]; then on_pr=yes; else on_pr=no; fi
  printf 'closed_head_sha=%s\non_pr=%s\n' "$base" "$on_pr"
  exit 0
fi

gate="" status="" reason="" evidence="" baseline="" fix=""
while [ "$#" -gt 0 ]; do
  [ "$#" -ge 2 ] || usage
  case "$1" in
    --gate) gate="$2" ;;
    --status) status="$2" ;;
    --reason) reason="$2" ;;
    --evidence) evidence="$2" ;;
    --baseline) baseline="$2" ;;
    --fix-commit) fix="$2" ;;
    *) usage ;;
  esac
  shift 2
done

case "$gate" in
  proof | regression | sprawl | performance) ;;
  *) usage ;;
esac
case "$status" in
  fixed | answered | rejected | unresolved | n/a) ;;
  *) usage ;;
esac

stay_open() { # reason
  printf 'decision=open\nreason=%s\n' "$1"
  exit 0
}
close() { # outcome, reason, [baseline source]
  printf 'decision=close\noutcome=%s\n' "$1"
  [ -n "${3:-}" ] && printf 'baseline=%s\n' "$3"
  printf 'reason=%s\n' "$2"
  if [ "$1" = fixed ]; then
    if [[ "$fix" =~ ^[0-9a-f]{7,64}$ ]] && git merge-base --is-ancestor "$fix" HEAD 2> /dev/null; then
      printf 'fix_commit=%s\n' "$fix"
    else
      printf 'fix_commit=none\n'
    fi
  fi
  exit 0
}

# 0 when the text says that something is finished ("it is closed", "that already landed"). A negated, open or future one
# ("isn't done yet", "once it is merged", "is done next sprint") is taken out first.
finished() {
  local done='(closed|merged|landed|shipped|done)'
  printf '%s\n' "$1" |
    LC_ALL=C sed -E -e "s/(^|[^a-z])([a-z]+n[^a-z ]{1,3}t|(is|was|has|did|wo)nt|not|never|nobody|no one|none|until|till|once|when|if|whether|unless|after|before|will|would|should|could|can|must|may|might|is it)( [a-z0-9#'-]+){0,8} $done/ /g" \
      -e "s/$done (next|later|soon|tomorrow|by|in (a|the) (next|later))([^a-z]|\$)/ /g" |
    grep -Eq "(^|[^a-z])(is|was|got|has|been|already|and|it|that|which|we|i|#[0-9]+) ((now|already|since) )*$done([^a-z]|\$)"
}

# 0 when the reason puts the work off. A negated mention ("no follow-up needed") is taken out first, and so is a past
# one when the reason says it is finished ("this was a follow-up issue and it is closed").
defers() {
  local text
  text="$(printf '%s' "$1" | tr '[:upper:]' '[:lower:]' | tr '\n\t' '  ' |
    sed -E 's/(^|[^a-z])(no|not a|without a|without any|needs no|need no) follow[- ]?ups?/\1/g')"
  if finished "$text"; then text="$(printf '%s' "$text" | sed -E 's/(^|[^a-z])was (a|an|the) follow[- ]?ups?/\1/g')"; fi
  printf '%s\n' "$text" | grep -Eq \
    -e "(^|[^a-z])(will|we'll|we will|i'll|i will) (monitor|watch)([^a-z]|\$)" \
    -e '(^|[^a-z])(in|as|for|to) (a|the|another|some) (later |separate )?follow[- ]?up([^a-z]|$)' \
    -e '(^|[^a-z])follow[- ]?up (pr|issue|ticket|change|commit|later)([^a-z]|$)' \
    -e '^ *(follow[- ]?up|same as before)[ .!]*$' \
    -e '^ *same as before([^a-z]|$)'
}

# 0 when the reason names a command (any text in backticks, or one of a few known ones) or a commit sha
# (7 to 40 hex characters with a digit, so "defaced" is a word; from 10 characters on no word is all hex letters).
names_proof() {
  printf '%s\n' "$1" | tr '\n' ' ' | grep -Eq '(^|[^[:alnum:]])`[^`]*[^`[:space:]][^`]*`' && return 0   # can span two lines; don`t opens none
  printf '%s\n' "$1" | grep -Eiq '(^|[^a-z])(git (log|grep|blame|show|diff)|explain query plan|rg|grep) ' && return 0
  printf '%s\n' "$1" | grep -Eq '(^|[^A-Za-z])EXPLAIN ' && return 0   # upper case only: "will explain in a follow-up" is prose
  printf '%s\n' "$1" | tr -c '0-9a-zA-Z#\n' '\n' | grep -Eix '[0-9a-f]{7,40}' | grep -Eq '[0-9]|.{10}'
}
# 0 when the reason names a file and line. The name holds a dot or a slash, so "at 12:30" is not one.
names_line() { printf '%s\n' "$1" | grep -Eiq '[a-z0-9_-][./][a-z0-9_./-]+:[0-9]+'; }
# 0 when the author promises to watch the path instead of proving it.
promises() {
  printf '%s\n' "$1" | tr '[:upper:]' '[:lower:]' |
    grep -Eq "(^ *|(^|[^a-z])(we|i) |(^|[^a-z])(we|i)')(will|ll) (monitor|watch)([^a-z]|\$)"
}
backed() {
  if names_proof "$1"; then return 0; fi
  if promises "$1"; then return 1; fi
  names_line "$1"
}

blank() { [ -z "$(printf '%s' "$1" | tr -d '[:space:]')" ]; }

if [ "$status" = unresolved ]; then stay_open "the implementer reported the item unresolved"; fi
if [ "$status" = answered ]; then stay_open "a gate item is not closed by an answer: it needs evidence, a rejection with a reason or n/a with a reason"; fi

if [ "$status" = rejected ] || [ "$status" = n/a ]; then
  if blank "$reason"; then stay_open "$status needs a reason a reader can check"; fi
  if defers "$reason" && ! backed "$reason"; then
    if names_line "$reason"; then
      stay_open 'the reason promises to watch, and a file and line do not back that: name a sha of 7 or more hex characters, or put the command or the quoted code in backticks'
    fi
    stay_open 'the reason defers the work: name a `path/file.ext:LINE`, a sha of 7 or more hex characters, or the command in backticks'
  fi
  close "$status" "$status with a reason"
fi

# fixed
if [ -z "$evidence" ]; then stay_open "fixed without an evidence path"; fi
is_baseline=0
if [ -n "$baseline" ]; then
  if [ "$evidence" = "$baseline" ]; then is_baseline=1; fi
  if [ -e "$evidence" ] && [ -e "$baseline" ] && [ "$evidence" -ef "$baseline" ]; then is_baseline=1; fi
fi
own=""
case "$baseline" in
  *-baseline.md) own="${baseline##*/}"; own="${own%-baseline.md}.md" ;;
esac
case "${evidence##*/}" in
  "$own") ;;
  *-baseline.md) is_baseline=1 ;;
esac
if [ "$is_baseline" -eq 1 ]; then stay_open "the evidence path is the baseline file, not the implementer's output"; fi
if [ -L "$evidence" ]; then stay_open "the evidence path $evidence is a link: write the output to a file of its own"; fi
if [ ! -f "$evidence" ]; then stay_open "no evidence file at $evidence"; fi
if ! grep -q '[^[:space:]]' "$evidence"; then stay_open "the evidence file at $evidence is empty"; fi

if [ "$gate" != performance ]; then close fixed "evidence at $evidence"; fi

if [ -z "$baseline" ] || [ ! -f "$baseline" ]; then stay_open "performance fixed without a baseline file"; fi
if ! grep -q '[^[:space:]]' "$baseline"; then stay_open "the baseline file at $baseline is empty"; fi
SOURCE_LINE='^[[:space:]]*([-*][[:space:]]*)?source[[:space:]]*:'
# -a and LC_ALL=C: a cut UTF-8 character (`cut -c` on an EXPLAIN table) must not turn the file into "binary".
src="$(LC_ALL=C grep -a -i -E "$SOURCE_LINE" "$baseline" | LC_ALL=C sed -n 1p | LC_ALL=C tr '[:upper:]' '[:lower:]' |
  LC_ALL=C sed -E -e 's/^[^:]*:[[:space:]]*//' -e 's#^([a-z0-9_/-]*).*$#\1#')"
if [ "$src" = production ] || [ "$src" = local ]; then
  # A source line is no number when it only names production or local, or holds no digit.
  if ! LC_ALL=C grep -a -v -i -E -e "${SOURCE_LINE}[[:space:]]*(production|local)([^a-z0-9_/-]|\$)" -e "${SOURCE_LINE}[^0-9]*\$" "$baseline" |
    LC_ALL=C grep -a '[^[:space:]]' > /dev/null; then
    stay_open "the baseline at $baseline holds a source line and no numbers: add the query, panel or command and what it printed"
  fi
  close fixed "evidence at $evidence, $src baseline at $baseline" "$src"
fi
if [ -z "$src" ]; then stay_open "the baseline names no source: it needs a line 'source: production' or 'source: local'"; fi
stay_open "a baseline with source '$src' does not count: only production or local"
