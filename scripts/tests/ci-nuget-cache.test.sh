#!/usr/bin/env bash
# The NuGet package cache in the workflows can't turn a job red (#6868). setup-dotnet's own cache runs `dotnet nuget locals`
# after the last step and fails the job when that is killed, so the cache is a step of its own with continue-on-error: the
# runner applies that to the save after the job too.
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
TMP="$(mktemp -d)"; trap 'rm -rf "$TMP"' EXIT
fails=0
ok()   { echo "PASS: $1"; }
fail() { echo "FAIL: $1"; fails=$((fails + 1)); }

# check <workflow>: a line per step that breaks the rule, or per setup-dotnet step without a cache step right after it.
check() {
  awk '
    function value(key) { return match(step, "\n *" key ": [^\n]*") ? substr(step, RSTART + 1, RLENGTH - 1) : "" }
    function trimmed(s) { sub(/^ */, "", s); return s }
    function missing() { if (want) print want ": setup-dotnet has no cache step after it"; want = 0 }
    function done_step(   cond, is_cache) {
      if (step == "") return
      cond = trimmed(value("if"))
      is_cache = step ~ /uses: actions\/cache@/
      if (!is_cache) missing()
      if (want && cond != want_if) print at ": the cache step runs under another if than setup-dotnet"
      want = 0
      if (step ~ /uses: actions\/cache/ && step !~ /\n        continue-on-error: true\n/) print at ": the cache step has no continue-on-error: true"
      if (step ~ /uses: actions\/setup-dotnet@/) {
        if (step ~ /\n *cache: *["\047]?[Tt]/) print at ": setup-dotnet caches by itself"
        want = at; want_if = cond
      }
      step = ""
    }
    /^      - / { done_step(); at = FNR; step = "\n" $0 "\n"; sub(/- /, "  ", step); next }
    /^  ?[^ ]|^    [^ ]/ { done_step(); missing(); next }
    step != "" && !/^ *#/ { step = step $0 "\n" }
    END { done_step(); missing() }
  ' "$1"
}

seen=0
for wf in "$ROOT"/.github/workflows/*.yml; do
  name="$(basename "$wf")"
  n="$(grep -c 'uses: actions/setup-dotnet@' "$wf")"
  seen=$((seen + n))
  bad="$(check "$wf")"
  if [ -n "$bad" ]; then fail "$name: $bad"; elif [ "$n" -gt 0 ]; then ok "$name: a failed cache can't fail its $n job(s) with .NET"; fi
done
[ "$seen" -gt 0 ] && ok "$seen setup-dotnet steps read" || fail "no setup-dotnet step found: this check reads nothing"

# The check itself: a good job passes, and each way back to the fault is named.
fixture() { # <setup-dotnet's cache line, or empty> <cache step's continue-on-error line, or empty> <cache step's if>
  printf '%s\n' 'jobs:' '  a:' '    steps:' '      - uses: actions/setup-dotnet@x' "        if: env.CHANGED == 'true'" '        with:' \
    '          global-json-file: global.json'
  [ -z "$1" ] || printf '          %s\n' "$1"
  printf '%s\n' '      - name: Packages' "        if: $3" '        uses: actions/cache@x'
  [ -z "$2" ] || printf '        %s\n' "$2"
  printf '%s\n' '        with:' '          path: ~/.nuget/packages' '      - run: true'
}
expect() { # <what> <text, or empty for no finding>
  local out; out="$(check "$TMP/w.yml")"
  if [ -z "$2" ]; then [ -z "$out" ]; else grep -qF -- "$2" <<<"$out"; fi && ok "$1" || fail "$1: got '$out'"
}
same="env.CHANGED == 'true'"
fixture "" "continue-on-error: true" "$same" > "$TMP/w.yml"; expect "a job with its own cache step passes" ""
fixture "cache: true" "continue-on-error: true" "$same" > "$TMP/w.yml"; expect "setup-dotnet's own cache is refused" "caches by itself"
fixture "" "" "$same" > "$TMP/w.yml"; expect "a cache step that can fail the job is refused" "no continue-on-error"
fixture "" "# continue-on-error: true" "$same" > "$TMP/w.yml"; expect "a commented continue-on-error doesn't count" "no continue-on-error"
fixture "" "continue-on-error: true" "always()" > "$TMP/w.yml"; expect "a cache step under another if is refused" "another if"
fixture "" "continue-on-error: true" "$same" | sed 's|actions/cache@x|actions/other@x|' > "$TMP/w.yml"
expect "a job without a cache step is refused" "no cache step after it"

[ "$fails" = 0 ] || { echo "$fails failed"; exit 1; }
echo "all passed"
