#!/usr/bin/env bash
# Uploads every ./...png and ./...webm that <dir>/body.md references into the PR's description,
# moves the appended video links under their headings, and checks each video's size.
# The proof sits between <!-- ui-before-after:start --> and <!-- ui-before-after:end -->: the rest of the
# description is kept, and a re-run replaces only that block.
#
#   attach.sh <pr-number> <dir>
#     Prints the PR URL. Exit 1: an upload failed. 6: an uploaded video's size differs from its
#     local file. 64: usage or no repo found. <dir>/merged-body.md, <dir>/uploaded-body.md and
#     <dir>/final-body.md hold the three bodies.
set -u

HERE="$(cd "$(dirname "${BASH_SOURCE[0]:-$0}")" && pwd)"
# UI_BEFORE_AFTER_REPO overrides; otherwise the repo of the current directory.
REPO="${UI_BEFORE_AFTER_REPO:-$(gh repo view --json nameWithOwner -q .nameWithOwner 2>/dev/null)}"
[ -n "$REPO" ] || {
  echo "attach.sh: no repo found; run it inside the repo's checkout or set UI_BEFORE_AFTER_REPO=owner/name" >&2
  exit 64
}

[ $# -eq 2 ] && [ -f "$2/body.md" ] || {
  echo "usage: attach.sh <pr-number> <dir containing body.md>" >&2
  exit 64
}
pr="$1"
cd "$2" || exit 64

# Keep what the PR description already says: the proof goes between the markers.
gh pr view "$pr" -R "$REPO" --json body --jq .body >existing-body.md || {
  echo "could not read PR $pr's description" >&2
  exit 1
}
node "$HERE/attach-body.mjs" merge existing-body.md body.md merged-body.md || exit 1

attach_args=()
videos=()
while IFS=$'\t' read -r kind path; do
  attach_args+=(--attach "$path")
  [ "$kind" = "video" ] && videos+=("$path")
done < <(node "$HERE/attach-body.mjs" plan body.md)

gh pr edit "$pr" -R "$REPO" --body-file merged-body.md ${attach_args[@]+"${attach_args[@]}"} || {
  echo "gh pr edit failed; some uploads may be missing" >&2
  exit 1
}

status=0
if [ ${#videos[@]} -gt 0 ]; then
  gh pr view "$pr" -R "$REPO" --json body --jq .body >uploaded-body.md || exit 1
  urls=$(node "$HERE/attach-body.mjs" place uploaded-body.md final-body.md "${videos[@]}") || exit 1
  gh pr edit "$pr" -R "$REPO" --body-file final-body.md || exit 1
  token=$(gh auth token)
  i=0
  for url in $urls; do
    remote=$(curl -sL -H "Authorization: token $token" -o /dev/null -w '%{size_download}' "$url")
    local_size=$(wc -c <"${videos[$i]}" | tr -d ' ')
    if [ "$remote" != "$local_size" ]; then
      echo "${videos[$i]} is $local_size bytes locally but $url is $remote bytes: wrong order or failed upload" >&2
      status=6
    fi
    i=$((i + 1))
  done
fi

gh pr view "$pr" -R "$REPO" --json url --jq .url
exit "$status"
