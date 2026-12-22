#!/usr/bin/env bash
# size-gate.sh: pick the review lenses for one diff from its size and the paths it touches. No model, no network.
#
# Usage: size-gate.sh --diffstat FILE --patch FILE [--files FILE] [--rules FILE]
#   --diffstat  `git diff --numstat` output (prepare-diff.sh writes N-diffstat.txt). A line with no tab is a bare path
#               (the `gh pr diff` fallback writes those): its +/- counts come from that file's section of --patch
#   --patch     the unified diff (N.patch); only its added lines are scanned
#   --files     `git diff --name-status` output (N-files.txt); new manifests and schemas turn on the architecture lens
#   --rules     the base-ref rules bundle (N-rules.md); a non-empty one turns on the repo-standards lens
#
# Prints key=value lines:
#   tier=tiny|normal        tiny: every changed file is a test, or <= 150 changed lines in <= 6 files
#   lenses=a,b,...          tiny: `reviewer` (one reviewer with the merged checklist); normal: lens names from lenses/*.md.
#                           Both add `duplication-and-simplification` whenever a non-test code file changes (#5545)
#   risky=true|false        the non-test diff touches a risky surface, or > 800 non-test source lines
#   risky_reasons=a,b,...   which surfaces: migration, auth, money, time, concurrency, deletion, size
#   changed_lines, files, source_lines, test_only
# Exit: 0 ok, 2 usage.
set -euo pipefail

die() { echo "size-gate: $*" >&2; exit 2; }

STAT="" PATCH="" FILES="" RULES=""
while [ $# -gt 0 ]; do
  case "$1" in
    --diffstat) STAT="${2:-}"; shift 2 ;;
    --patch) PATCH="${2:-}"; shift 2 ;;
    --files) FILES="${2:-}"; shift 2 ;;
    --rules) RULES="${2:-}"; shift 2 ;;
    *) die "unknown argument: $1" ;;
  esac
done
[ -f "$STAT" ] && [ -f "$PATCH" ] || die "need --diffstat FILE and --patch FILE"

TEST_RE='(^|/)(tests?|__tests__|specs?|testdata|fixtures)/|(^|/)test_[^/]*\.py$|_test\.(go|py|rb|exs)$|[._-](test|spec)s?\.[A-Za-z0-9]+$|Tests?\.(cs|java|kt|swift)$|\.test\.sh$'
DOC_RE='\.(md|mdx|rst|txt|adoc)$|(^|/)(LICENSE|CHANGELOG|NOTICE)[^/]*$|\.(png|jpe?g|gif|svg|ico|webp|pdf)$'
UI_RE='\.(tsx|jsx|vue|svelte|html?|css|scss|less|axaml|xaml|swift|erb|hbs|ejs|njk|liquid|razor|cshtml)$|(^|/)(ui|views?|pages|components|templates|routes|screens|layouts)/'
BACKEND_RE='\.(sh|bash|py|go|rb|cs|java|kt|rs|php|ex|exs|scala|sql)$|(^|/)(api|server|services?|backend|workers?|jobs?|scripts?|cmd|infra|handlers?|db)/'
# A data file holds no function and no module, so an added lock file, workflow yml or rules yaml can't repeat one (#5180).
# Any other added file can, so the list names the data files and not the code files: a .razor, a .tf or a script with no
# extension counts (#5302).
DATA_RE='\.(json|jsonc|json5|jsonl|ya?ml|toml|lock|sum|xml|csv|tsv|ini|cfg|conf|properties|props|targets|csproj|slnx)$|(^|/)\.(gitignore|gitattributes|editorconfig)$'
MANIFEST_RE='(^|/)(package\.json|[^/]*\.csproj|go\.mod|Cargo\.toml|pyproject\.toml|setup\.py|__init__\.py|[^/]*\.gemspec|build\.gradle(\.kts)?|pom\.xml)$|\.(proto|graphql|gql)$|(^|/)(openapi|swagger)[^/]*\.(ya?ml|json)$|(^|/)migrations?/'

# Risk tags as a space-padded word list (bash 3.2 has no associative arrays): " auth money ".
RISK=" "
risk() { case "$RISK" in *" $1 "*) ;; *) RISK="$RISK$1 " ;; esac; }
total=0 files=0 tests=0 source_lines=0 ui=0 backend=0 arch=0
SOURCE_PATHS=()
# One pass over the unified diff. Prints `F<TAB>path` at each file, then `+<TAB>line` per added line and `-` per removed
# line. Header lines count only outside a hunk: the `@@` counts say how many body lines follow, so a content line like
# `++ x` (shown as `+++ x`) or `-- y` is never a header. Paths come from `+++ b/` (`--- a/` for a deleted file), minus
# the trailing tab and any quotes, so a space or a quoted non-ASCII path survives.
PATCH_AWK='
function clean(x) { sub(/\t.*$/, "", x); gsub(/^"|"$/, "", x); if (x ~ /^[ab]\//) x = substr(x, 3); return x }
function hunkn(x) { return (x == "") ? 1 : x + 0 }
/^diff --git / && ro <= 0 && rn <= 0 { old = ""; next }
ro <= 0 && rn <= 0 && /^--- / { old = clean(substr($0, 5)); next }
ro <= 0 && rn <= 0 && /^\+\+\+ / { n = clean(substr($0, 5)); if ($0 ~ /^\+\+\+ \/dev\/null/) n = old; print "F\t" n; next }
ro <= 0 && rn <= 0 && /^@@ / {
  if (match($0, /-[0-9]+(,[0-9]+)?/)) { t = substr($0, RSTART + 1, RLENGTH - 1); split(t, o, ","); ro = hunkn(o[2]) }
  if (match($0, /\+[0-9]+(,[0-9]+)?/)) { t = substr($0, RSTART + 1, RLENGTH - 1); split(t, w, ","); rn = hunkn(w[2]) }
  next
}
ro > 0 || rn > 0 {
  c = substr($0, 1, 1)
  if (c == "+") { rn--; print "+\t" substr($0, 2) }
  else if (c == "-") { ro--; print "-\t" substr($0, 2) }
  else if (c == "\\") { }
  else { ro--; rn-- }
  next
}
# Outside any hunk (a hand-made patch with no @@ lines): a plain +/- line still counts.
/^\+/ { print "+\t" substr($0, 2); next }
/^-/ { print "-\t" substr($0, 2) }'

patch_counts() { # path -> "add del" counted in that file's section of the patch
  local want="${1#\"}"; want="${want%\"}"
  WANT="$want" awk "$PATCH_AWK" "$PATCH" | WANT="$want" awk -F'\t' '
    BEGIN { want = ENVIRON["WANT"] }  # not -v: awk would turn \303 into a byte
    $1 == "F" { on = ($2 == want); next }
    on && $1 == "+" { a++ }
    on && $1 == "-" { d++ }
    END { print a + 0, d + 0 }'
}
# Case-blind path matches through nocasematch, not ${path,,} (bash 4 only) or a tr fork per path. The set and the unset
# live in this one function, so no `continue` in the loop can leave nocasematch on for TEST_RE, DOC_RE or a later case.
path_risks() {
  shopt -s nocasematch
  [[ "$1" =~ auth|permission|secret|credential|oauth|(^|/)acl|rbac|session ]] && risk auth
  [[ "$1" =~ pay|billing|invoice|price|pricing|money|currency|ledger ]] && risk money
  [[ "$1" =~ lock|mutex|retry|queue|worker|lease|scheduler|(^|/)jobs?/ ]] && risk concurrency
  shopt -u nocasematch
}
while IFS=$'\t' read -r add del path; do
  if [ -z "${path:-}" ]; then
    [ -n "${add:-}" ] && [ -z "${del:-}" ] || continue
    path="$add"
    read -r add del < <(patch_counts "$path")
  fi
  # A rename shows as "old => new" or "dir/{a => b}/x": keep the new side.
  path="$(printf '%s' "$path" | sed -E 's/\{[^{}]* => ([^{}]*)\}/\1/; s/.* => //; s#//#/#g')"
  [ "$add" = - ] && add=0
  [ "$del" = - ] && del=0
  files=$((files + 1)); total=$((total + add + del))
  if [[ "$path" =~ $TEST_RE ]]; then tests=$((tests + 1)); continue; fi
  [[ "$path" =~ $DOC_RE ]] && continue
  SOURCE_PATHS+=("$path")
  source_lines=$((source_lines + add + del))
  [[ "$path" =~ $UI_RE ]] && ui=1
  [[ "$path" =~ $BACKEND_RE ]] && backend=1
  [[ "$path" =~ (^|/)migrations?/|\.sql$|(^|/)schema\.(rb|prisma|sql)$ ]] && risk migration
  path_risks "$path"
done < "$STAT"

# Added lines of non-test, non-doc files only. The patterns go through ENVIRON, not -v: gawk and BSD awk turn the `\.` of a
# -v value into `.`, and bin/runcmd then counts as a doc (#5352).
ADDED="$(awk "$PATCH_AWK" "$PATCH" | TEST_RE="$TEST_RE" DOC_RE="$DOC_RE" awk -F'\t' '
  BEGIN { test_re = ENVIRON["TEST_RE"]; doc_re = ENVIRON["DOC_RE"] }
  $1 == "F" { keep = !($2 ~ test_re || $2 ~ doc_re); next }
  keep && $1 == "+" { print substr($0, 3) }
')"

# A here-string, not a pipe: grep -q stops at the first match, printf then dies on the closed pipe, and pipefail turns the
# match into a miss (#5350).
has() { grep -Eqi -- "$1" <<< "$ADDED"; }
has '\b(create|alter|drop)\s+(table|index|column)|add_column|remove_column|migrationbuilder' && risk migration
has 'password|secret|api[_-]?key|jwt|bearer|authori[sz]e|permission|csrf|private[_-]?key' && risk auth
has '\b(amount|price|currency|cents|balance|invoice|refund|payout|subtotal)\b' && risk money
has 'timezone|tzinfo|zoneinfo|datetime|timedelta|\butc|dayjs|moment\(|luxon|localdate|zoneddatetime|datetimeoffset|time\.parse|strptime' && risk time
has '\bmutex|semaphore|\block\(|\.lock\(|flock|retry|retries|backoff|\blease\b|for update|advisory|goroutine|thread\b|interlocked|compareandswap' && risk concurrency
has '\bdelete\s+from|\btruncate\b|\bdrop\s+(table|database)|rm -r|\.delete\(|\.destroy\(|deletemany|\bunlink\(|rmtree|directory\.delete|file\.delete' && risk deletion
[ "$source_lines" -gt 800 ] && risk size

newsrc=0   # a new or copied file that is no test, doc or data file: a new module may repeat one the repo already has
if [ -n "$FILES" ] && [ -f "$FILES" ]; then
  while IFS=$'\t' read -r status p1 p2; do
    p="${p2:-$p1}"; p="${p#\"}"; p="${p%\"}" # git quotes a path with a non-ASCII byte, and the patterns read its end
    case "$status" in A*|C*) if ! [[ "$p" =~ $DATA_RE || "$p" =~ $TEST_RE || "$p" =~ $DOC_RE ]]; then newsrc=1; fi ;; esac
    case "$status" in A*|R*) [[ "$p" =~ $MANIFEST_RE ]] && arch=1 ;; M*) [[ "$p" =~ \.(proto|graphql|gql)$|(^|/)migrations?/ ]] && arch=1 ;; esac
  done < "$FILES"
fi

test_only=false
[ "$files" -gt 0 ] && [ "$tests" -eq "$files" ] && test_only=true

tier=normal
if [ "$test_only" = true ] || { [ "$total" -le 150 ] && [ "$files" -le 6 ]; }; then tier=tiny; fi

# Sprawl and duplication (#5545): the lens runs on every diff that changes a non-test, non-doc, non-data file, tiny or not,
# however few lines it adds. A data-only diff (lock file, workflow yml, rules yaml) holds nothing to repeat (#5180).
codesrc=0
for p in ${SOURCE_PATHS[@]+"${SOURCE_PATHS[@]}"}; do [[ "$p" =~ $DATA_RE ]] || codesrc=1; done
dup=0
{ [ "$newsrc" = 1 ] || [ "$codesrc" = 1 ]; } && dup=1

LENSES=()
if [ "$tier" = tiny ]; then
  LENSES=(reviewer)
  [ "$dup" = 1 ] && LENSES+=(duplication-and-simplification)
else
  if [ "${#SOURCE_PATHS[@]}" -gt 0 ]; then LENSES+=(logic-and-invariants); fi
  if [ "$backend" = 1 ] || has '\b(try|catch|except|rescue|finally|defer|await|trap|subprocess|open\(|fetch\()'; then
    [ "${#SOURCE_PATHS[@]}" -gt 0 ] && LENSES+=(fault-handling)
  fi
  if [ "${#SOURCE_PATHS[@]}" -gt 0 ] || { [ -n "$RULES" ] && [ -s "$RULES" ]; }; then LENSES+=(repo-standards); fi
  if [ "${#SOURCE_PATHS[@]}" -gt 0 ]; then LENSES+=(proof-and-performance); fi
  [ "$dup" = 1 ] && LENSES+=(duplication-and-simplification)
  [ "$ui" = 1 ] && LENSES+=(product-experience)
  [ "$arch" = 1 ] && LENSES+=(architecture)
  [ "${#LENSES[@]}" -gt 0 ] || LENSES=(reviewer)
fi

risky=false
reasons=""
for r in migration auth money time concurrency deletion size; do
  case "$RISK" in *" $r "*) ;; *) continue ;; esac
  risky=true; reasons="${reasons:+$reasons,}$r"
done

printf 'tier=%s\nlenses=%s\nrisky=%s\nrisky_reasons=%s\n' "$tier" "$(IFS=,; echo "${LENSES[*]}")" "$risky" "$reasons"
printf 'changed_lines=%s\nfiles=%s\nsource_lines=%s\ntest_only=%s\n' "$total" "$files" "$source_lines" "$test_only"
