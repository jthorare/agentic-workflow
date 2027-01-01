#!/usr/bin/env bash
# scripts/check-docs-assets.sh on a scratch repo: the two limits and their exact texts, odd file names, symlinks, endings in any case,
# a large file that was there before, a rename, --json and the exit codes.
set -uo pipefail
. "$(dirname "${BASH_SOURCE[0]}")/../lib/test-grep.sh"
CHECK="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)/check-docs-assets.sh"
fails=0
ok()   { echo "PASS: $1"; }
fail() { echo "FAIL: $1"; fails=$((fails + 1)); }
is()   { [ "$2" = "$3" ] && ok "$1" || fail "$1: got '$2', want '$3'"; }
W="$(mktemp -d)"
trap 'find "$W" -delete' EXIT
cd "$W" || exit 2
git init -q -b main . && git config user.email t@example.invalid && git config user.name t
file() { mkdir -p "$(dirname "./$1")"; head -c "$2" /dev/zero > "./$1"; }
run() { git add -A; git commit -qm change > /dev/null; OUT="$(bash "$CHECK" --root "$W" --base main "$@" 2>&1)"; RC=$?; }
fresh() { git checkout -qf main && git checkout -qB work; }
file docs/old.png 900000; echo x > readme.md; git add -A; git commit -qm base

fresh; echo y > readme.md; run; is "a large file that was there before is left alone" "$RC" 0
fresh; file a.png 256000; run; is "256 000 bytes are within the limit" "$RC" 0
fresh; file a.png 256001; run
is "one byte more is not" "$RC:$OUT" "1:a.png (257 KB > 256 KB file limit) — attach to the PR description/comment or use /attach-diagram-to-pr; reserve sindri artifact attach for human/workflow runs with serve running"
fresh; for i in 1 2 3 4; do file "src/$i.html" 250000; done; run; is "1 000 000 bytes together are within the limit" "$RC" 0
file src/5.svg 1; run
is "one byte more is not, together" "$RC:$OUT" "1:total added/modified assets (1001 KB > 1000 KB PR limit) — attach large assets to the PR description/comment or use /attach-diagram-to-pr"
fresh; file docs/old.png 900001; run; is "an old file that changes counts" "$RC" 1
fresh; git mv docs/old.png docs/new.png; run; has -F 'docs/new.png (900 KB' <<<"$OUT" && ok "a renamed file counts as added" || fail "rename: $OUT"
fresh; git rm -q docs/old.png; run; is "a deleted file does not count" "$RC" 0
fresh; file big.zip 900000; file notes.html.txt 900000; run; is "other endings are not its business" "$RC" 0

fresh; file "-dash.png" 300000; file "two  words.JPG" 300000; file $'new\nline.Pdf' 300000; file "dir é/x.TLDRAW" 100; run
is "odd names: exit 1" "$RC" 1
has -F -e '-dash.png (300 KB' <<<"$OUT" && has -F 'two  words.JPG (300 KB' <<<"$OUT" && has -F 'line.Pdf (300 KB' <<<"$OUT" && ok "a dash, spaces, a line break and capitals are read right" || fail "odd names: $OUT"
fresh; file real.bin 900000; ln -s real.bin link.png; run; is "a symlink is not followed" "$RC" 0

fresh; for i in 1 2 3 4; do file "$i.webp" 260000; done; run --json
is "--json: exit 1" "$RC" 1
is "--json: limits, total and one row per problem" "$(jq -c '[.limitBytes, .prLimitBytes, .totalBytes, (.violations | length), .violations[0], .violations[4]]' <<<"$OUT")" \
  '[256000,1000000,1040000,5,{"path":"1.webp","bytes":260000,"reason":"file"},{"path":null,"bytes":1040000,"reason":"total"}]'
fresh; echo z > readme.md; run --json; is "--json without a problem" "$RC:$(jq -c . <<<"$OUT")" '0:{"limitBytes":256000,"prLimitBytes":1000000,"totalBytes":0,"violations":[]}'

fresh; echo w > readme.md; git add -A; git commit -qm w
git checkout -q main; file later.png 300000; git add -A; git commit -qm later; git checkout -q work
run; is "what main gained since is not this change's" "$RC" 0
bash "$CHECK" --root "$W" > /dev/null 2>&1; is "no --base: exit 2" "$?" 2
bash "$CHECK" --root "$W" --base nope > /dev/null 2>&1; is "a base that is no commit: exit 2" "$?" 2

[ "$fails" = 0 ] || { echo "$fails failed"; exit 1; }
echo "all passed"
