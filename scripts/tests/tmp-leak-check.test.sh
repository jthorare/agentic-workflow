#!/usr/bin/env bash
# Tests for scripts/ci/tmp-leak-check.sh: it names a new aw-*, sindri-* or tmp.* entry the command leaves, passes a clean
# command, keeps the command's own exit code, ignores entries that were there before, and deletes nothing.
set -uo pipefail

# Temp-dir cleanup (#3262): every mktemp this suite makes is recorded and removed when it exits.
__aw_tmp_reg="$(command mktemp)"
mktemp() { local p; p="$(command mktemp "$@")" || return; printf '%s\n' "$p" >>"$__aw_tmp_reg"; printf '%s\n' "$p"; }
__aw_tmp_clean() { local rc=$? p; while IFS= read -r p; do [ -z "$p" ] || { chmod -R u+rwX "$p" 2>/dev/null || true; rm -rf "$p" || true; }; done <"$__aw_tmp_reg"; rm -f "$__aw_tmp_reg"; exit "$rc"; }
trap __aw_tmp_clean EXIT

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
CHECK="$HERE/../ci/tmp-leak-check.sh"
fails=0
ok()   { echo "PASS: $1"; }
fail() { echo "FAIL: $1"; fails=$((fails + 1)); }

T="$(mktemp -d)"
W="$(mktemp -d)"   # where the checker's stdout and stderr go, outside the watched dir
run() { TMPDIR="$T" bash "$CHECK" "$@" 2>"$W/err" >"$W/out"; }
mkdir "$T/aw-old" "$T/tmp.old" "$T/other-old"

# 1. A clean command passes.
run -- true; rc=$?
[ "$rc" = 0 ] && ok "a command that leaves nothing exits 0" || fail "clean command exit $rc"

# 2. A leaked aw-* dir is named, exit 1, and not deleted.
run -- bash -c 'mkdir "$TMPDIR/aw-leaked-1"'; rc=$?
[ "$rc" = 1 ] && ok "a leaked aw-* dir exits 1" || fail "aw leak exit $rc"
grep -qF "$T/aw-leaked-1" "$W/err" && ok "the leak is named" || fail "leak not named: $(cat "$W/err")"
[ -d "$T/aw-leaked-1" ] && ok "the leaked dir is not deleted" || fail "the checker deleted the dir"
[ -d "$T/aw-old" ] && [ -d "$T/tmp.old" ] && ok "entries from before the run are untouched" || fail "an old entry was deleted"

# 3. A leaked tmp.* file counts too, and two leaks are both named.
run -- bash -c 'touch "$TMPDIR/tmp.leaked2"; mkdir "$TMPDIR/aw-leaked-3"'; rc=$?
if [ "$rc" = 1 ] && grep -qF "$T/tmp.leaked2" "$W/err" && grep -qF "$T/aw-leaked-3" "$W/err"; then
  ok "a tmp.* file and a second leak are both named"
else fail "two leaks: rc=$rc $(cat "$W/err")"; fi
if grep -qF "aw-leaked-1" "$W/err"; then fail "a leak from an earlier run was reported again"; else ok "a leak from an earlier run is not reported again"; fi
if grep -qF "aw-old" "$W/err"; then fail "an entry from before the run was reported"; else ok "entries from before the run are not reported"; fi

# 3b. A leaked sindri-* dir (the Sindri tests' prefix, e.g. sindri-ui-XXXXXX) counts too.
run -- bash -c 'mkdir "$TMPDIR/sindri-ui-leaked"'; rc=$?
if [ "$rc" = 1 ] && grep -qF "$T/sindri-ui-leaked" "$W/err"; then ok "a leaked sindri-* dir is named, exit 1"; else fail "sindri leak: rc=$rc $(cat "$W/err")"; fi

# 4. Other names are ignored.
run -- bash -c 'mkdir "$TMPDIR/unrelated-new"'; rc=$?
[ "$rc" = 0 ] && ok "a new entry with another name is ignored" || fail "unrelated entry flagged ($rc)"

# 5. A command that makes and removes its dir passes.
run -- bash -c 'd="$(mktemp -d "$TMPDIR/tmp.XXXXXX")"; rmdir "$d"'; rc=$?
[ "$rc" = 0 ] && ok "a dir the command removed is no leak" || fail "removed dir flagged ($rc)"

# 6. The command's exit code wins, and its leaks are still named.
run -- bash -c 'mkdir "$TMPDIR/aw-leaked-6"; exit 7'; rc=$?
if [ "$rc" = 7 ] && grep -qF "aw-leaked-6" "$W/err"; then ok "the command's exit code wins and the leak is named"; else fail "rc=$rc $(cat "$W/err")"; fi

# 7. The command's stdout passes through.
run -- echo hello
grep -qx hello "$W/out" && ok "the command's output passes through" || fail "output lost"

# 8. Usage errors exit 2.
run; rc=$?; [ "$rc" = 2 ] && ok "no arguments exit 2" || fail "no args exit $rc"
run --; rc=$?; [ "$rc" = 2 ] && ok "no command exits 2" || fail "empty command exit $rc"
run true; rc=$?; [ "$rc" = 2 ] && ok "a missing -- exits 2" || fail "no -- exit $rc"

# 9. Its own bookkeeping files are never left behind.
left="$(find "$T" -maxdepth 1 -name 'aw-leak-*' | wc -l | tr -d ' ')"
[ "$left" = 0 ] && ok "the checker leaves none of its own files" || fail "left $left bookkeeping files"

# 10. Each leak is described, so a red run names its owner (#5600): type, size, mode, mtime in UTC and the names inside, never contents.
line_of() { grep -F "leaked: $T/$1 " "$W/err"; }
run -- bash -c 'printf secret-words > "$TMPDIR/tmp.file10"; chmod 600 "$TMPDIR/tmp.file10"; mkdir -p "$TMPDIR/tmp.dir10/home/.cache"; printf secret-words > "$TMPDIR/tmp.dir10/home/.cache/late"; ln -s /nowhere "$TMPDIR/tmp.link10"'
case "$(line_of tmp.file10)" in *"file, 12 bytes, -rw-------"*) ok "a leaked file shows its type, size and mode" ;; *) fail "file not described: $(cat "$W/err")" ;; esac
grep -Eq 'modified 20[0-9]{2}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z' <<<"$(line_of tmp.file10)" && ok "a leak shows when it was last written, in UTC" || fail "no mtime: $(cat "$W/err")"
case "$(line_of tmp.dir10)" in *"folder, "*) ok "a leaked folder is called a folder" ;; *) fail "folder not described: $(cat "$W/err")" ;; esac
grep -qx '    home/.cache/late' "$W/err" && ok "what is inside a leaked folder is named, at any depth" || fail "names missing: $(cat "$W/err")"
case "$(line_of tmp.link10)" in *"symlink, "*) ok "a leaked symlink is called a symlink, its target gone or not" ;; *) fail "symlink not described: $(cat "$W/err")" ;; esac
if grep -q 'secret-words' "$W/err" "$W/out"; then fail "a leaked file's contents were printed"; else ok "contents are never printed"; fi

# 11. At most 10 names per folder, with the number left out; a control character in a name can't write a log line of its own.
run -- bash -c 'mkdir "$TMPDIR/tmp.many"; i=0; while [ $i -lt 13 ]; do i=$((i + 1)); : > "$TMPDIR/tmp.many/n$i"; done; mkdir "$TMPDIR/tmp.odd"; : > "$TMPDIR/tmp.odd/a
::error::b"'
[ "$(grep -cE '^    n[0-9]+$' "$W/err")" = 10 ] && grep -qx '    ... and 3 more' "$W/err" && ok "10 names at most, then how many more" || fail "long folder: $(cat "$W/err")"
if grep -q '^::error::' "$W/err"; then fail "a newline in a name started a new log line"; else ok "a newline in a name stays on its line"; fi

# 12. The command may write "<start>\t<end>\t<suite>" rows (epoch seconds) to $AW_TMP_LEAK_SUITES: each leak then names the suites that ran when it was made.
run -- bash -c 'n="$(date +%s)"; : > "$TMPDIR/tmp.made12"
  printf "%s\t%s\t%s\n" $((n - 50)) $((n - 20)) t/before.test.sh $((n - 5)) $((n + 5)) t/one.test.sh $((n - 1)) $((n + 9)) t/two.test.sh $((n + 20)) $((n + 30)) t/after.test.sh > "$AW_TMP_LEAK_SUITES"'
grep -Eq '^    running when it was made \([0-9T:Z-]+\): t/one\.test\.sh t/two\.test\.sh$' "$W/err" && ok "a leak names the suites that were running when it was made" || fail "suites not named: $(cat "$W/err")"
run -- bash -c 'n="$(date +%s)"; : > "$TMPDIR/tmp.late12"
  printf "%s\t%s\t%s\n" $((n - 90)) $((n - 60)) t/old.test.sh $((n - 50)) $((n - 20)) t/last.test.sh > "$AW_TMP_LEAK_SUITES"'
grep -Eq '^    no suite was running when it was made \([0-9T:Z-]+\); the last to end before: t/last\.test\.sh$' "$W/err" && ok "a leak made between suites names the last one that ended" || fail "last suite not named: $(cat "$W/err")"
run -- bash -c ': > "$TMPDIR/tmp.plain12"'
if grep -q 'was made' "$W/err"; then fail "suites named with no rows: $(cat "$W/err")"; else ok "a command that writes no rows gets no suite line"; fi

# 13. A temp dir that is itself a link is still listed (#6212): /tmp is one on a Mac.
L="$W/linked-tmp"; ln -s "$T" "$L"
TMPDIR="$L" bash "$CHECK" -- bash -c 'mkdir "$TMPDIR/aw-leaked-13"' 2>"$W/err" >"$W/out"; rc=$?
if [ "$rc" = 1 ] && grep -qF "$L/aw-leaked-13" "$W/err"; then ok "a leak in a linked temp dir is named, exit 1"; else fail "linked temp dir: rc=$rc $(cat "$W/err")"; fi
if grep -q 'leaked: .*aw-leak-' "$W/err"; then fail "its own files were reported in a linked temp dir"; else ok "its own files are not reported in a linked temp dir"; fi

if [ "$fails" = 0 ]; then echo "all passed"; exit 0; fi
echo "$fails failed"; exit 1
