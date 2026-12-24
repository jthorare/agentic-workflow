#!/usr/bin/env bash
# prepare-diff.sh: write the reviewable diff of one PR to disk and decide how much of it this run reviews.
#
# Usage: prepare-diff.sh --base-ref REF --head REF --pr N --out DIR [--prev-sha SHA] [--prev-diff-id ID]
#
# Reads git only (no gh, no network). Writes under DIR:
#   N.patch           the diff this run reviews (generated files, lockfiles and snapshots left out)
#   N-diffstat.txt    `git diff --numstat` of that diff: added<TAB>deleted<TAB>path
#   N-files.txt       `git diff --name-status` of that diff
#   N-diff-index.txt  path<TAB>first line<TAB>last line of each file's section in N.patch
# Prints key=value lines on stdout: mode, base_sha, base_tip (the base commit the merge base came from), head_sha, diff_id, patch, diffstat, files, index, changed_lines,
# file_count, excluded, note.
# mode is one of:
#   full         first run, or a replay that failed: the whole PR diff
#   unchanged    same patch-id as the last run (a pure rebase or restack): review nothing
#   incremental  only what changed since --prev-sha (the last run's head)
# diff_id is always the patch-id of the whole reviewable PR diff, so the next run compares like with like.
# Exit: 0 ok, 2 usage or a ref that does not resolve.
set -euo pipefail

die() { echo "prepare-diff: $*" >&2; exit 2; }

BASE_REF="" HEAD_REF="" PR="" OUT="" PREV_SHA="" PREV_ID=""
while [ $# -gt 0 ]; do
  case "$1" in
    --base-ref) BASE_REF="${2:-}"; shift 2 ;;
    --head) HEAD_REF="${2:-}"; shift 2 ;;
    --pr) PR="${2:-}"; shift 2 ;;
    --out) OUT="${2:-}"; shift 2 ;;
    --prev-sha) PREV_SHA="${2:-}"; shift 2 ;;
    --prev-diff-id) PREV_ID="${2:-}"; shift 2 ;;
    *) die "unknown argument: $1" ;;
  esac
done
[ -n "$BASE_REF" ] && [ -n "$HEAD_REF" ] && [ -n "$PR" ] && [ -n "$OUT" ] || die "need --base-ref, --head, --pr and --out"
[ -d "$OUT" ] || die "no such directory: $OUT"

HEAD_SHA="$(git rev-parse --verify -q "$HEAD_REF^{commit}")" || die "head does not resolve: $HEAD_REF"
BASE_TIP="$(git rev-parse --verify -q "$BASE_REF^{commit}")" || die "base does not resolve: $BASE_REF"
BASE_SHA="$(git merge-base "$BASE_TIP" "$HEAD_SHA")" || die "no merge base between $BASE_REF and $HEAD_REF"

# Paths the review skips: lockfiles, snapshots, and files .gitattributes marks linguist-generated at the head.
is_skipped_name() {
  case "$1" in
    package-lock.json|*/package-lock.json|yarn.lock|*/yarn.lock|pnpm-lock.yaml|*/pnpm-lock.yaml|bun.lockb|*/bun.lockb) return 0 ;;
    packages.lock.json|*/packages.lock.json|Cargo.lock|*/Cargo.lock|poetry.lock|*/poetry.lock|uv.lock|*/uv.lock) return 0 ;;
    Gemfile.lock|*/Gemfile.lock|composer.lock|*/composer.lock|go.sum|*/go.sum|Podfile.lock|*/Podfile.lock) return 0 ;;
    *.snap|*/__snapshots__/*|*.verified.txt|*.verified.json) return 0 ;;
  esac
  return 1
}

EXCLUDES=()
excluded_count=0
while IFS= read -r path; do
  [ -n "$path" ] || continue
  skip=0
  if is_skipped_name "$path"; then
    skip=1
  else
    gen="$(git check-attr --source "$HEAD_SHA" linguist-generated -- "$path" 2>/dev/null | sed 's/.*: linguist-generated: //')"
    case "$gen" in set|true) skip=1 ;; esac
  fi
  if [ "$skip" = 1 ]; then
    EXCLUDES+=(":(exclude,literal)$path")
    excluded_count=$((excluded_count + 1))
  fi
done < <(git diff --name-only "$BASE_SHA" "$HEAD_SHA")

pr_diff() { git diff --no-color "$@" -- . ${EXCLUDES[@]+"${EXCLUDES[@]}"}; }   # bash 3.2: an empty array is unbound under set -u

full_id="$(pr_diff "$BASE_SHA" "$HEAD_SHA" | git patch-id --stable | awk '{print $1}')"
full_id="${full_id:-empty}"

MODE=full FROM="$BASE_SHA" TO="$HEAD_SHA" NOTE=""
if [ -n "$PREV_ID" ] && [ "$PREV_ID" = "$full_id" ]; then
  MODE=unchanged
  NOTE="same patch-id as the last run: the diff did not change"
elif [ -n "$PREV_SHA" ]; then
  if ! git cat-file -e "$PREV_SHA^{commit}" 2>/dev/null; then
    NOTE="last reviewed commit $PREV_SHA is not in this clone: full diff"
  else
    OLD_BASE="$(git merge-base "$BASE_TIP" "$PREV_SHA" 2>/dev/null || true)"
    if [ "$OLD_BASE" = "$BASE_SHA" ] && git merge-base --is-ancestor "$PREV_SHA" "$HEAD_SHA"; then
      MODE=incremental FROM="$PREV_SHA"
      NOTE="commits up to $PREV_SHA were reviewed in an earlier run"
    elif [ -n "$OLD_BASE" ]; then
      # Force-push, rebase or a base merge: replay the last reviewed PR onto the new base, diff that against the head.
      if REPLAY="$(git merge-tree --write-tree --merge-base="$OLD_BASE" "$BASE_SHA" "$PREV_SHA" 2>/dev/null | head -1)" &&
        [ -n "$REPLAY" ]; then
        MODE=incremental FROM="$REPLAY"
        NOTE="replayed the last reviewed head $PREV_SHA onto the new base: only later changes are reviewed"
      else
        NOTE="replay of $PREV_SHA onto the new base conflicted: full diff"
      fi
    else
      NOTE="no merge base for the last reviewed commit $PREV_SHA: full diff"
    fi
  fi
fi

PATCH="$OUT/$PR.patch" STAT="$OUT/$PR-diffstat.txt" FILES="$OUT/$PR-files.txt" INDEX="$OUT/$PR-diff-index.txt"
if [ "$MODE" = unchanged ]; then
  : > "$PATCH"; : > "$STAT"; : > "$FILES"; : > "$INDEX"
else
  pr_diff "$FROM" "$TO" > "$PATCH"
  pr_diff --numstat "$FROM" "$TO" > "$STAT"
  pr_diff --name-status "$FROM" "$TO" > "$FILES"
  awk '
    /^diff --git / { if (path != "") print path "\t" start "\t" NR - 1; path = $NF; sub(/^b\//, "", path); start = NR }
    END { if (path != "") print path "\t" start "\t" NR }
  ' "$PATCH" > "$INDEX"
fi

CHANGED="$(awk -F'\t' '$1 != "-" { s += $1 + $2 } END { print s + 0 }' "$STAT")"
COUNT="$(grep -c . "$STAT" || true)"

printf 'mode=%s\nbase_sha=%s\nbase_tip=%s\nhead_sha=%s\ndiff_id=%s\npatch=%s\ndiffstat=%s\nfiles=%s\nindex=%s\n' \
  "$MODE" "$BASE_SHA" "$BASE_TIP" "$HEAD_SHA" "$full_id" "$PATCH" "$STAT" "$FILES" "$INDEX"
printf 'changed_lines=%s\nfile_count=%s\nexcluded=%s\nnote=%s\n' "$CHANGED" "$COUNT" "$excluded_count" "$NOTE"
