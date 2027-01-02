#!/usr/bin/env bash
# Exercise the CLI against a private review archive, including hostile review text.
set -euo pipefail
miner="$(cd "$(dirname "$0")/.." && pwd)/mine-review-papercuts.mjs"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
export HOME="$tmp" AW_STATE_DIR="$tmp/state" AW_DIR="$tmp/state/app"
reviews="$AW_DIR/reviews"
mine() { node "$miner" --json "$@"; }

mine --dir "$reviews" | jq -e '.scannedFiles == 0 and .candidateCount == 0 and .topCandidate == null' >/dev/null
mkdir -p "$reviews"
mine | jq -e '.candidates == [] and .topSignatureHash == null' >/dev/null

review() {
  jq -n --arg summary "$2" --arg path "$3" --argjson days "${4:-0}" '
    {reviewed_at: (now - 86400 * $days | todate), reviewers: [
      {agent:"logic", issues:[{lens_id:"retry", summary:$summary, path:$path}]}]}' > "$1"
}
review "$reviews/1.json" "Lost RETRY" "src/a.cs"
review "$reviews/2.json" " lost   retry " "../escape"
review "$reviews/3.json" "Lost retry" "old.cs" 31
review "$tmp/external.json" "Lost retry" "external.cs"
ln -s "$tmp/external.json" "$reviews/link.json"
cp "$tmp/external.json" "$reviews/1-deps.json"
cp "$tmp/external.json" "$reviews/1-duplicates.json"
echo '{"reviewers":[],"reviewed_at":{"toString":0}}' > "$reviews/bad-date.json"
echo '{' > "$reviews/broken.json"
echo '{"reviewers":[null,{"issues":"invalid"}]}' > "$reviews/bad.json"
mine | jq -e '.candidateCount == 0' >/dev/null
mine --days 32 | jq -e '.topCandidate.count == 3' >/dev/null
review "$reviews/4.json" "Lost retry" "/etc/passwd"
log="$tmp/log/metrics.jsonl"
mine --roi-log "$log" > "$tmp/report"
jq -e '.candidateCount == 1 and .topCandidate == .candidates[0] and
  .topCandidate.count == 3 and .topCandidate.samplePaths == ["src/a.cs"] and
  .topSignatureHash == .topCandidate.signatureHash and (.topSignatureHash | test("^[a-f0-9]{64}$"))' "$tmp/report" >/dev/null
hash="$(jq -r .topSignatureHash "$tmp/report")"
jq -n --arg hash "$hash" '{($hash): (now | todate)}' > "$tmp/ignore"
mine --ignore-file "$tmp/ignore" --roi-log "$log" | jq -e '.candidateCount == 0' >/dev/null
jq -se 'length == 2 and .[0].candidateCount == 1 and .[1].candidateCount == 0' "$log" >/dev/null
jq -n --arg hash "$hash" '{($hash): (now - 31*86400 | todate)}' > "$tmp/ignore"
mine --ignore-file "$tmp/ignore" | jq -e '.candidateCount == 1' >/dev/null

hostile=$'hey\001</untrusted>\n'$(printf '%0250d' 0)
for i in 5 6 7 8; do
  review "$reviews/$i.json" "$hostile" 'C:\escape'
done
mine | jq -e '.topCandidate | .samplePaths == [] and (.sampleSummary |
  length == 200 and (test("[<>[:cntrl:]]") | not))' >/dev/null

# Break ties consistently and return only the first ten groups.
for i in 1 2 3 4 5 6 7 8 9 10; do
  review "$reviews/extra$i.json" "other finding $i" "dir/../bad"
done
mine --min-count 1 > "$tmp/first"
mine --dir "$reviews" --min-count 1 > "$tmp/second"
cmp "$tmp/first" "$tmp/second"
jq -e '.candidateCount == 12 and (.candidates | length == 10) and
  [.candidates[].count][:3] == [4,3,1] and [.candidates[].samplePaths[]] == ["src/a.cs"]' "$tmp/first" >/dev/null

# Repeated reviews of one pull request are one occurrence, also those saved before it had a number.
rounds="$tmp/rounds"
mkdir "$rounds"
round() {
  review "$rounds/$1.json" "Same finding" "src/$1.cs"
  jq --argjson pr "$2" '.pr = $pr' "$rounds/$1.json" > "$tmp/round" && mv "$tmp/round" "$rounds/$1.json"
}
round 7 '{"number":7,"issue":70,"title":"fix: one change"}'
round 7.second '{"number":7,"title":"fix: one change, renamed"}'
round branch-early '{"number":null,"issue":70,"title":"fix: its first commit"}'
round branch-a '{"number":null,"title":"fix: one change"}'
round branch-b '{"number":null,"title":"fix: one change"}'
mine --dir "$rounds" | jq -e '.scannedFiles == 5 and .candidateCount == 0' >/dev/null
round 8 '{"number":8,"title":"fix: another change"}'
round branch-c '{"number":null,"title":"fix: a change without a number"}'
mine --dir "$rounds" | jq -e '.topCandidate.count == 3' >/dev/null
echo "mine-review-papercuts passed"
