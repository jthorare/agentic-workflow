#!/usr/bin/env bash
# Tests for skills/_shared/require-scripts.sh, and for the check in scripts/check-skill-requires.sh that every script a
# SKILL.md or its references/*.md run from its own toolkit directory (`$S/<path>`, another variable set to that directory, or
# the full path) is named in a require-scripts.sh call (issues #4993, #5002, #5053).
set -euo pipefail
. "$(dirname "${BASH_SOURCE[0]}")/../../scripts/lib/test-grep.sh"

SCRIPTS="$(cd "$(dirname "$0")/.." && pwd)"
REPO="$(cd "$SCRIPTS/.." && pwd)"
REQUIRE="$REPO/skills/_shared/require-scripts.sh"
CHECK="$SCRIPTS/check-skill-requires.sh"
PASS=0
FAIL=0
TMPROOT="$(mktemp -d "${TMPDIR:-/tmp}/require-scripts-test.XXXXXX")"
trap 'rm -rf "$TMPROOT"' EXIT

ok()   { PASS=$((PASS + 1)); echo "  ok   $1"; }
fail() { FAIL=$((FAIL + 1)); echo "  FAIL $1"; }
expect_rc() { if [ "$RC" -eq "$2" ]; then ok "$1 (exit $RC)"; else fail "$1: exit $RC, want $2"; printf '%s\n' "$OUT" | sed 's/^/      | /'; fi; }
expect_out() { if printf '%s\n' "$OUT" | has -E -- "$2"; then ok "$1"; else fail "$1: output lacks /$2/"; printf '%s\n' "$OUT" | sed 's/^/      | /'; fi; }
expect_no_out() { if printf '%s\n' "$OUT" | has -E -- "$2"; then fail "$1: output has /$2/"; printf '%s\n' "$OUT" | sed 's/^/      | /'; else ok "$1"; fi; }

echo "require-scripts.sh"
require() { set +e; OUT="$(bash "$REQUIRE" "$@" 2>&1)"; RC=$?; set -e; }

SK="$TMPROOT/toolkit/skills/demo"
mkdir -p "$SK/scripts"
: > "$SK/scripts/a.sh"; : > "$SK/scripts/b.py"

require "$SK" scripts/a.sh scripts/b.py; expect_rc "every file present passes" 0
if [ -z "$OUT" ]; then ok "every file present prints nothing"; else fail "every file present printed: $OUT"; fi

require "$SK/" scripts/a.sh; expect_rc "a trailing slash on the skill dir is fine" 0

AW_TOOLKIT="$TMPROOT/toolkit" require "$SK" scripts/a.sh scripts/gone.sh scripts/b.py
expect_rc "one missing file" 3
expect_out "the missing file is named" "^require-scripts: missing $SK/scripts/gone\\.sh\$"
expect_no_out "a present file is not named" 'missing .*scripts/a\.sh'
expect_out "the last line names AW_TOOLKIT and the fix" "^the toolkit at $TMPROOT/toolkit is older than this skill: update that checkout \\(git -C $TMPROOT/toolkit pull\\) or set AW_TOOLKIT\$"
if [ "$(printf '%s\n' "$OUT" | wc -l | tr -d ' ')" = 2 ]; then ok "one line per missing file, then the fix"; else fail "want 2 lines, got: $OUT"; fi

AW_TOOLKIT="$TMPROOT/toolkit" require "$SK" scripts/gone.sh scripts/gone-too.mjs
expect_rc "two missing files" 3
if [ "$(printf '%s\n' "$OUT" | grep -c '^require-scripts: missing ')" = 2 ]; then ok "each missing file has its line"; else fail "want 2 missing lines, got: $OUT"; fi

set +e; OUT="$(env -u AW_TOOLKIT HOME="$TMPROOT/home" bash "$REQUIRE" "$SK" scripts/gone.sh 2>&1)"; RC=$?; set -e
expect_rc "missing without AW_TOOLKIT" 3
expect_out "the default toolkit path is named" "^the toolkit at $TMPROOT/home/\\.agentic-workflow/toolkit is older"

mkdir -p "$SK/scripts/dir.sh"
require "$SK" scripts/dir.sh; expect_rc "a directory is not a script" 3

set +e; OUT="$(bash "$REQUIRE" "$SK" scripts/gone.sh 2>/dev/null)"; RC=$?; set -e
if [ -z "$OUT" ]; then ok "the message goes to stderr"; else fail "stdout held: $OUT"; fi

require; expect_rc "no arguments is a usage error" 2
require "$SK"; expect_rc "no file named is a usage error" 2
expect_out "usage line" '^usage: require-scripts\.sh <skill-dir> <relpath>\.\.\.$'

echo "check-skill-requires.sh: scripts run as \$S/<path>"
GATE='[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"'
GATE_DIR='echo "AW_DIR=${AW_DIR:-}"'
OPENING='Every run ends with the [Result block](#result-block), whatever the outcome. Run its gate now, before the first step. Under `AW_RESULT=1` your final reply opens with the `aw-result` block.'

# planted NAME BODY: a tree with one compliant skill whose steps are BODY; prints the tree's root
# planted fences its body as a bash block; planted_raw writes it as given.
planted() { planted_raw "$1" $'```bash\n'"$2"$'\n```'; }
planted_raw() {
  local d="$TMPROOT/$1"
  mkdir -p "$d/skills/demo"
  printf -- '---\nname: demo\n---\n%s\n\n%s\n\n## Result block\n\n```bash\n%s\n%s\n```\n\nKeys: `skill`.\n' "$OPENING" "$2" "$GATE" "$GATE_DIR" > "$d/skills/demo/SKILL.md"
  printf '{}\n' > "$d/skills/demo/requires.yaml"
  printf '%s' "$d"
}
check() { set +e; OUT="$(bash "$CHECK" --root "$1" --skip-bins 2>&1)"; RC=$?; set -e; }
SET_S='S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/demo"'
CALL='bash "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/require-scripts.sh" "$S"'

T="$(planted no-call "$SET_S"$'\n''bash "$S/scripts/run.sh" go')"
check "$T"; expect_rc "a script run without the call fails" 1
expect_out "the finding names the file and the script" '^skills/demo/SKILL\.md: runs \$S/scripts/run\.sh but no skills/_shared/require-scripts\.sh call names scripts/run\.sh'

T="$(planted with-call "$SET_S"$'\n'"$CALL"$' scripts/run.sh || exit 3\nbash "$S/scripts/run.sh" go')"
check "$T"; expect_rc "the call that names the script passes" 0

# A $S/<path> run must name <path> whole: a call that names only its file name stops every run (exit 3), so it fails here.
T="$(planted tail-name "$SET_S"$'\n'"$CALL"$' run.sh || exit 3\nbash "$S/scripts/run.sh" go')"
check "$T"; expect_rc "a call that names only the file name of a \$S/<path> run fails" 1
expect_out "the finding names the full path" 'call names scripts/run\.sh'

T="$(planted other-name "$SET_S"$'\n'"$CALL"$' scripts/run.sh || exit 3\nbash "$S/scripts/run.sh" go\npython3 "$S/scripts/build.py" x\nRun `node "$S/scripts/draw.mjs"` last.')"
check "$T"; expect_rc "a call that names one script of three fails" 1
expect_out "the fenced script is named" 'call names scripts/build\.py'
expect_out "the inline script is named" 'call names scripts/draw\.mjs'
expect_no_out "the named script is not a finding" 'call names scripts/run\.sh'

T="$(planted prefix-name "$SET_S"$'\n'"$CALL"$' scripts/run.sh.bak || exit 3\nbash "$S/scripts/run.sh" go')"
check "$T"; expect_rc "a longer name in the call does not count" 1

T="$(planted scripts-dir 'S="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/demo/scripts"'$'\n'"$CALL"$' prepare.sh || exit 3\nbash "$S/prepare.sh"')"
check "$T"; expect_rc "S as the scripts directory: the bare file name is the path" 0

T="$(planted not-scripts "$SET_S"$'\n''TOKENS="$S/assets/tokens.json"; cp "$S/templates/page.html" "$SD/tdd.html"; ls "$SD/build.sh"')"
check "$T"; expect_rc "data files under \$S and scripts under another variable are not findings" 0

echo "other variable names and full paths (#5002)"
TK='${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}'
SET_SCRIPTS="SCRIPTS=\"$TK/skills/demo/scripts\""
SET_SKILL="SKILL=\"$TK/skills/demo\""

T="$(planted var-no-call "$SET_SCRIPTS"$'\n''Run `bash "$SCRIPTS/proof.sh" <n>` first.')"
check "$T"; expect_rc "a script under another variable set to the skill's scripts folder, without the call, fails" 1
expect_out "the finding names the variable and the script" '^skills/demo/SKILL\.md: runs \$SCRIPTS/proof\.sh but no skills/_shared/require-scripts\.sh call names proof\.sh'

T="$(planted var-with-call "$SET_SCRIPTS"$'\n''bash "'"$TK"'/skills/_shared/require-scripts.sh" "$SCRIPTS" proof.sh || exit 3'$'\n''bash "$SCRIPTS/proof.sh" 1')"
check "$T"; expect_rc "the call that names it passes" 0

T="$(planted var-unquoted "$SET_SKILL"$'\n''bun $SKILL/whiteboard/render.ts in out'$'\n''${SKILL}/scripts/doctor.sh')"
check "$T"; expect_rc "unquoted and braced uses of a variable set to the skill folder fail" 1
expect_out "the unquoted script is named" '^skills/demo/SKILL\.md: runs \$SKILL/whiteboard/render\.ts but .* call names whiteboard/render\.ts'
expect_out "the braced script is named" '^skills/demo/SKILL\.md: runs \$SKILL/scripts/doctor\.sh but .* call names scripts/doctor\.sh'

T="$(planted full-path-no-call 'bash "'"$TK"'/skills/demo/scripts/rounds.sh" check out.md')"
check "$T"; expect_rc "a script run by its full toolkit path, without the call, fails" 1
expect_out "the finding names the skill folder and the script" '^skills/demo/SKILL\.md: runs skills/demo/scripts/rounds\.sh but .* call names scripts/rounds\.sh'

T="$(planted full-path-file-var 'ROUNDS="'"$TK"'/skills/demo/scripts/rounds.sh"'$'\n''bash "$ROUNDS" start plan')"
check "$T"; expect_rc "a variable that holds the script's full path, without the call, fails" 1
expect_out "the script is named" 'call names scripts/rounds\.sh'

T="$(planted full-path-with-call "$SET_S"$'\n'"$CALL"$' scripts/rounds.sh || exit 3\nbash "$S/scripts/rounds.sh" start plan\nLater: `bash "'"$TK"'/skills/demo/scripts/rounds.sh" finish plan 1`.')"
check "$T"; expect_rc "a full path whose script the call names passes" 0

T="$(planted full-path-scripts-dir 'S="'"$TK"'/skills/demo/scripts"'$'\n'"$CALL"$' prepare.sh || exit 3\nbash "$S/prepare.sh"\nbash "'"$TK"'/skills/demo/scripts/prepare.sh" again')"
check "$T"; expect_rc "a full path passes when the call names its last part (S is the scripts folder)" 0

T="$(planted full-path-wrong-tail "$SET_S"$'\n'"$CALL"$' epare.sh other/prepare.sh || exit 3\nbash "'"$TK"'/skills/demo/scripts/prepare.sh"')"
check "$T"; expect_rc "a name that is not a whole trailing path does not count" 1
expect_out "the finding names the script" 'call names scripts/prepare\.sh'

T="$(planted other-skill 'SD_SKILL="'"$TK"'/skills/other"'$'\n''SHARED_DIR="'"$TK"'/skills/_shared"'$'\n''DEMO2="'"$TK"'/skills/demo2/scripts"'$'\n''bash "$SD_SKILL/scripts/draw.mjs"; source "$SHARED_DIR/repo-slug.sh"; bash "$DEMO2/run.sh"; bash "'"$TK"'/skills/other/scripts/x.sh"')"
check "$T"; expect_rc "scripts of another skill or of _shared are not findings" 0

echo "a call is a real call, not prose (#5026)"
PROSE='The helper `skills/_shared/require-scripts.sh` checks scripts/run.sh before it runs.'

T="$(planted_raw prose-only "$SET_S"$'\n'"$PROSE"$'\n\n```bash\nbash "$S/scripts/run.sh" go\n```')"
check "$T"; expect_rc "a sentence naming the helper and the script is not a call" 1
expect_out "the finding names the script" 'call names scripts/run\.sh'

T="$(planted_raw prose-outside-fence "$SET_S"$'\n'"$PROSE"$'\n\n```bash\n'"$CALL"$' scripts/run.sh || exit 3\nbash "$S/scripts/run.sh" go\n```')"
check "$T"; expect_rc "a call inside a bash fence passes" 0

T="$(planted_raw shared-dir-call 'SHARED_DIR="'"$TK"'/skills/_shared"'$'\n'"$SET_S"$'\n\n```bash\nbash "$SHARED_DIR/require-scripts.sh" "$S" scripts/run.sh || exit 3\nbash "$S/scripts/run.sh" go\n```')"
check "$T"; expect_rc "a call through \$SHARED_DIR passes" 0

# A ```json fence is a fence but not a bash one: its closer must not read as a bash opener (review of #5101).
T="$(planted_raw json-then-call "$SET_S"$'\n\n```json\n{}\n```\n\n```bash\n'"$CALL"$' scripts/run.sh || exit 3\nbash "$S/scripts/run.sh" go\n```')"
check "$T"; expect_rc "a json fence above a real call keeps the call a call" 0

T="$(planted_raw json-then-prose "$SET_S"$'\n\n```json\n{}\n```\nRun `bash "$SHARED_DIR/require-scripts.sh" "$S" scripts/run.sh` first.\n\n```bash\nbash "$S/scripts/run.sh" go\n```')"
check "$T"; expect_rc "a prose call after a json fence is still prose" 1

# A trailing comment is not part of the call: its words must not count as named scripts (review of #5072).
T="$(planted comment-name "$SET_S"$'\n'"$CALL"$' scripts/a.sh || exit 3 # also runs scripts/b.sh later\nbash "$S/scripts/a.sh"\nbash "$S/scripts/b.sh"')"
check "$T"; expect_rc "a script named only in the call's trailing comment fails" 1
expect_out "the commented script is named" 'call names scripts/b\.sh'

echo "quote closed before the slash, one variable through another, reference files (#5053)"
T="$(planted quote-closed "$SET_S"$'\n''bash "$S"/scripts/run.sh go')"
check "$T"; expect_rc "a run with the quote closed before the slash, without the call, fails" 1
expect_out "the script is named" '^skills/demo/SKILL\.md: runs \$S/scripts/run\.sh but .* call names scripts/run\.sh'

SET_TK="TK=\"$TK\""
T="$(planted via-var-no-call "$SET_TK"$'\n''X="$TK/skills/demo/scripts"'$'\n''bash "$X/run.sh" go')"
check "$T"; expect_rc "a variable set through another variable, without the call, fails" 1
expect_out "the finding names the second variable" '^skills/demo/SKILL\.md: runs \$X/run\.sh but .* call names run\.sh'

T="$(planted via-var-with-call "$SET_TK"$'\n''X="$TK/skills/demo/scripts"'$'\n''bash "$TK/skills/_shared/require-scripts.sh" "$X" run.sh || exit 3'$'\n''bash "$X/run.sh" go')"
check "$T"; expect_rc "the call that names it passes" 0

T="$(planted via-var-full-path "$SET_TK"$'\n''bash "$TK/skills/demo/scripts/run.sh" go; bash "$TK/config/lib/locks.sh"')"
check "$T"; expect_rc "a full path through a variable, without the call, fails" 1
expect_out "the script is named by its path under the skill" '^skills/demo/SKILL\.md: runs skills/demo/scripts/run\.sh but .* call names scripts/run\.sh'
expect_no_out "a toolkit script outside the skill is not a finding" 'locks\.sh'

T="$(planted via-var-full-path-quote "$SET_TK"$'\n''bash "$TK"/skills/demo/scripts/run.sh go')"
check "$T"; expect_rc "a full path through a variable with the quote closed before the slash, without the call, fails" 1

T="$(planted via-dotdot 'SHARED_DIR="'"$TK"'/skills/_shared"'$'\n''X="$SHARED_DIR/../demo"'$'\n''bash "$X/scripts/run.sh"; source "$SHARED_DIR/repo-slug.sh"')"
check "$T"; expect_rc "a variable set as \$SHARED_DIR/../<name>, without the call, fails" 1
expect_out "the script is named" 'runs \$X/scripts/run\.sh but .* call names scripts/run\.sh'
expect_no_out "the _shared script is not a finding" 'repo-slug\.sh'

# One level only: Y is set through X, which is set through TK. The checker does not see it (the limit in own_scripts).
T="$(planted via-two-levels "$SET_TK"$'\n''X="$TK/skills"'$'\n''Y="$X/demo"'$'\n''bash "$Y/scripts/run.sh"')"
check "$T"; expect_rc "two levels of variables are not followed" 0

# A variable through one other variable that holds a folder above the skill: the full-path spelling (review of #5072).
T="$(planted via-folder-above "$SET_TK"$'\n''X="$TK/skills"'$'\n''bash "$X/demo/scripts/run.sh" go')"
check "$T"; expect_rc "a variable through another one that holds a folder above the skill, without the call, fails" 1
expect_out "the script is named by its path under the skill" '^skills/demo/SKILL\.md: runs skills/demo/scripts/run\.sh but .* call names scripts/run\.sh'

# A name set twice keeps both values: a second assignment to another skill never hides a run (review of #5072).
T="$(planted two-values 'SKILL="'"$TK"'/skills/demo"'$'\n''bash "$SKILL/scripts/run.sh" go')"
mkdir -p "$T/skills/demo/references"
printf 'SKILL="%s/skills/other"\n' "$TK" > "$T/skills/demo/references/other.md"
check "$T"; expect_rc "a name set again in a reference file still counts its run in SKILL.md" 1
expect_out "the run is named" '^skills/demo/SKILL\.md: runs \$SKILL/scripts/run\.sh but .* call names scripts/run\.sh'

T="$(planted two-values-one-file 'X="'"$TK"'/skills/demo/scripts"'$'\n''bash "$X/run.sh" go'$'\n''X="'"$TK"'/skills/other/scripts"')"
check "$T"; expect_rc "a name set again later in SKILL.md still counts the earlier run" 1

# Any value counts, not the first one: the other skill is set first, the skill's own folder second (#5082).
T="$(planted other-value-first 'X="'"$TK"'/skills/other/scripts"'$'\n''X="'"$TK"'/skills/demo/scripts"'$'\n''bash "$X/run.sh" go')"
check "$T"; expect_rc "a name whose second value is the skill's folder still counts the run" 1
expect_out "the run is named through the variable, not by its full path" '^skills/demo/SKILL\.md: runs \$X/run\.sh but .* call names run\.sh'

T="$(planted other-value-first-full-path "$SET_TK"$'\n''X="$TK/skills/other"'$'\n''X="$TK/skills"'$'\n''bash "$X/demo/scripts/run.sh" go')"
check "$T"; expect_rc "a folder above the skill as the second value still counts the full-path run" 1

# A name with a direct toolkit value still keeps its values set through another variable (#5082).
T="$(planted direct-then-via "$SET_TK"$'\n''X="'"$TK"'/skills/other/scripts"'$'\n''X="$TK/skills/demo/scripts"'$'\n''bash "$X/run.sh" go')"
check "$T"; expect_rc "a value set through another variable counts after a direct one" 1

# A name set through itself: X="$X/<path>" adds to X's values, as bash does (#5082).
T="$(planted self-extend 'X="'"$TK"'/skills"'$'\n''X="$X/demo/scripts"'$'\n''bash "$X/run.sh" go')"
check "$T"; expect_rc "a name extended through itself to the skill's folder counts the run" 1

# The call lives in SKILL.md; a reference file runs a script through the variable SKILL.md set.
T="$(planted ref-no-call "$SET_SCRIPTS"$'\n''bash "'"$TK"'/skills/_shared/require-scripts.sh" "$SCRIPTS" proof.sh || exit 3'$'\n''bash "$SCRIPTS/proof.sh" 1')"
mkdir -p "$T/skills/demo/references"
printf -- '- **No MCP:** `bash "$SCRIPTS/figma-frame.sh" <url> <path>`.\n' > "$T/skills/demo/references/figma.md"
printf 'bash "$SCRIPTS/notes.sh"\n' > "$T/skills/demo/references/notes.txt"
check "$T"; expect_rc "a script only a reference file runs, not in the call, fails" 1
expect_out "the finding names the reference file" '^skills/demo/references/figma\.md: runs \$SCRIPTS/figma-frame\.sh but .* call names figma-frame\.sh'
expect_no_out "the script SKILL.md names is not a finding" 'call names proof\.sh'
expect_no_out "only references/*.md is read" 'notes\.sh'

sed -i.bak 's/ proof\.sh || exit 3/ proof.sh figma-frame.sh || exit 3/' "$T/skills/demo/SKILL.md"
check "$T"; expect_rc "the SKILL.md call that names the reference file's script passes" 0

echo "the real tree"
check "$REPO"; expect_rc "every real skill names the scripts it runs" 0

echo "$PASS passed, $FAIL failed"
[ "$FAIL" -eq 0 ]
