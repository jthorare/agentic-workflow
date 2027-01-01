#!/usr/bin/env bash
set -euo pipefail

scanner="$(cd "$(dirname "$0")/.." && pwd)/find-expired-remove-after.sh"
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
export HOME="$tmp"
unset GIT_DIR GIT_WORK_TREE GIT_INDEX_FILE
repo="$tmp/fixture repo"
git init -q "$repo"

scan() {
  local expected=$1 rc=0
  shift
  NO_COLOR=1 bash "$scanner" --root "$repo" "$@" >"$tmp/output" || rc=$?
  if [ "$rc" != "$expected" ]; then
    echo "expected $expected, got $rc for $*" >&2
    exit 1
  fi
}

scan 0 --as-of 2028-02-29 --json --fail-on-expired
jq -e '. == {schemaVersion:1,asOf:"2028-02-29",items:[]}' "$tmp/output"
for bad in 2027-02-29 2028-02-30 2028-13-01 2027-2-01 0000-01-01 ''; do
  scan 2 --as-of "$bad"
done
scan 2 --as-of
scan 2 --unknown
scan 2 --root "$tmp"
scan 2 --root "$tmp/missing"

file=$'-odd "file":\t\nname.cs'
printf '%s\n' '/// @removeAfter 2020-01-01: doc' 'class C {} // @removeAfter 2028-02-29: a "quote"\path' >"$repo/$file"
printf '/*\n * @removeAfter 2031-01-01: future\n */\n' >"$repo/later.cs"
printf '# @removeAfter 2027-01-31: ab\033\tcd%0210d\n' 1 >"$repo/old.sh"
printf '%s\n' '# @removeAfter 2027-02-30: impossible' >>"$repo/old.sh"
ln -s old.sh "$repo/alias.sh"
git -C "$repo" add -A
printf '%s\n' '// @removeAfter 2020-01-01: untracked' >"$repo/untracked.cs"

scan 0 --as-of 2028-02-29 --json
jq -e '.asOf == "2028-02-29" and (.items | length == 3) and
  (.items[] | select(.path == "later.cs")) == {path:"later.cs",line:2,date:"2031-01-01",expired:false,reason:"future"} and
  (.items[] | select(.path == "old.sh").reason | startswith("abcd") and length == 200) and
  (.items[] | select(.line == 2 and .expired)) ==
    {path:"-odd \"file\":name.cs",line:2,date:"2028-02-29",expired:true,reason:"a \"quote\"\\path"}' "$tmp/output"
scan 0 --expired --as-of 2028-02-29 --json
jq -e '.items | length == 2 and all(.expired)' "$tmp/output"
scan 1 --fail-on-expired --as-of 2028-02-29 --json
jq -e '.items | length == 3' "$tmp/output"
scan 0 --fail-on-expired --as-of 2027-01-30 --expired --json
jq -e '.items == []' "$tmp/output"
scan 1 --expired --fail-on-expired --as-of 2028-02-29
grep -F 'old.sh:1' "$tmp/output"
if grep -q $'\033' "$tmp/output"; then exit 1; fi

cat >"$repo/notes.cs" <<'CS'
class Example
{
    string Link = "https://example.org"; // @removeAfter 2028-02-01: see https://example.org/42
    string Sample = "// @removeAfter 2028-01-02: string";
    // @removeAfter 2030-01-01: later @removeAfter 2028-02-01: earlier
    /*
       @removeAfter 2028-02-01: no star
    */
    /** XML
     * @removeAfter 2028-02-01: doc
     */
}
CS
printf '// @removeAfter\302\2402028-02-01:\302\240copied whitespace\n' >>"$repo/notes.cs"
git -C "$repo" add notes.cs
scan 0 --expired --as-of 2028-02-29 --json
jq -e '[.items[] | select(.path=="notes.cs") | [.line,.reason]] ==
  [[3,"see https://example.org/42"],[5,"earlier"],[7,"no star"],[13,"copied whitespace"]]' "$tmp/output"

cat >"$repo/quotes.cs" <<'CS'
class Quotes
{
    string Quoted = @"""word";
    // @removeAfter 2028-02-01: after escaped quote
    string Multi = @"hello
    // @removeAfter 2028-02-01: verbatim text
    ""again""";
    string Raw = """
    // @removeAfter 2028-02-01: raw text
    """;
    // @removeAfter 2028-02-01: after raw string
}
CS
git -C "$repo" add quotes.cs
scan 0 --expired --as-of 2028-02-29 --json
jq -e '[.items[] | select(.path=="quotes.cs") | .line] == [4,11]' "$tmp/output"
