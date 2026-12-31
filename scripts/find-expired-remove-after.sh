#!/usr/bin/env bash
# List dated removal comments in tracked C# and shell files. The date is the first expired day.
# Exit 0 on success, 1 only for --fail-on-expired with matches, 2 for invalid input or scan errors.
set -uo pipefail

usage() {
  echo 'usage: find-expired-remove-after.sh [--root DIR] [--as-of YYYY-MM-DD] [--expired] [--fail-on-expired] [--json]' >&2
  exit 2
}

root=.
as_of=$(date -u +%Y-%m-%d) || exit 2
expired=false fail=false json=false
while [ "$#" -gt 0 ]; do
  case "$1" in
    --root) [ "$#" -ge 2 ] || usage; root=$2; shift ;;
    --as-of) [ "$#" -ge 2 ] || usage; as_of=$2; shift ;;
    --expired) expired=true ;;
    --fail-on-expired) fail=true ;;
    --json) json=true ;;
    *) usage ;;
  esac
  shift
done
[ -d "$root" ] && cd -- "$root" || usage
[ "$(git rev-parse --is-inside-work-tree 2>/dev/null)" = true ] || usage

# Avoid libc date normalization (e.g. February 30) and timezone differences.
calendar='
def valid_date:
  test("^[0-9]{4}-[0-9]{2}-[0-9]{2}\\z") and
  (split("-") | map(tonumber) | . as [$y,$m,$d] |
    (if $y%4 == 0 and ($y%100 != 0 or $y%400 == 0) then 29 else 28 end) as $feb |
    $y > 0 and $m >= 1 and $m <= 12 and $d >= 1 and
    $d <= [31,$feb,31,30,31,30,31,31,30,31,30,31][$m-1]);
'
jq -ne --arg day "$as_of" "$calendar"'$day | valid_date' >/dev/null || usage

# Keep names NUL-delimited until awk opens them. Prefix ./ for options and awk assignments.
files() {
  git ls-files -z -- '*.cs' '*.sh' | while IFS= read -r -d '' path; do
    if [ -f "$path" ] && [ ! -L "$path" ]; then printf './%s\0' "$path"; fi
  done
}

# Only pass candidate lines to jq. Strip controls before delimiting the path with a tab.
candidates() {
  files | LC_ALL=C xargs -0 -r awk '
    function emit(text,   path) {
      if (!index(text, "@removeAfter")) return
      path = substr(FILENAME, 3)
      gsub(/[[:cntrl:]]/, "", path)
      printf "%s\t%d\t%s\n", path, FNR, text
    }
    FNR == 1 { block = ""; raw = ""; verbatim = 0 }
    FILENAME ~ /\.sh$/ {
      if (/^[ \t]*#/) emit($0)
      next
    }
    # Skip quoted strings before a comment. Once inside a comment, preserve URLs and quotes.
    block || raw || verbatim || /@removeAfter|\/\*|"""|@[$]?"/ {
      line = $0
      while (length(line)) {
        if (verbatim) {
          # Doubled quotes represent one literal quote, a single quote ends the string.
          if (!match(line, /""?/)) next
          verbatim = (RLENGTH == 2)
          line = substr(line, RSTART + RLENGTH)
        } else if (raw) {
          end = index(line, raw)
          if (!end) next
          line = substr(line, end + length(raw))
          raw = ""
        } else if (block) {
          end = index(line, "*/")
          if (block == "comment") emit(end ? substr(line, 1, end - 1) : line)
          if (!end) next
          line = substr(line, end + 2)
          block = ""
        } else {
          if (!match(line, /\/\/|\/\*|@[$]?"|"""+|"([^"\\]|\\.)*"/)) next
          token = substr(line, RSTART, RLENGTH)
          line = substr(line, RSTART + RLENGTH)
          if (token == "//") {
            if (line !~ /^\//) emit(line)
            next
          }
          if (token == "/*") block = (line ~ /^\*/ ? "doc" : "comment")
          if (token ~ /^@/) verbatim = 1
          if (token ~ /^"""/) raw = token
        }
      }
    }'
}

report=$(candidates | jq -Rn --arg asOf "$as_of" --argjson onlyExpired "$expired" "$calendar"'
  def clean: gsub("[\u0000-\u001f\u007f-\u009f]"; "");
  def item:
    capture("^(?<path>[^\\t]*)\\t(?<line>[0-9]+)\\t(?<text>.*)") as $row |
    $row.text | split("@removeAfter")[1:][] | capture("^\\s+(?<date>[0-9-]{10}):\\s+(?<reason>.*)") |
    select(.date | valid_date) |
    (.reason | clean | sub("\\s+$"; "") | .[0:200]) as $reason |
    select($reason != "") |
    {path:($row.path | clean), line:($row.line | tonumber), date, expired:(.date <= $asOf), reason:$reason};
  {schemaVersion:1, $asOf, items:[inputs | item | select(.expired or ($onlyExpired | not))]}
') || exit 2
if "$json"; then
  printf '%s\n' "$report" || exit 2
else
  jq -r '.items[] | "\(.path):\(.line) \(.date) \(if .expired then "[expired] " else "" end)\(.reason)"' <<<"$report" || exit 2
fi
if "$fail"; then
  found=$(jq 'any(.items[]; .expired)' <<<"$report") || exit 2
  if [ "$found" = true ]; then exit 1; fi
fi
exit 0
