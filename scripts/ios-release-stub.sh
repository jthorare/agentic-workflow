#!/bin/bash
# scripts/ios-release-stub.sh: the file launchd runs every hour, as $AW_IOS_RELEASE_HOME/bin/ios-release.sh. ios-release-agent.sh
# copies it there once. Each time it fetches main and runs main's own scripts/ios-release.sh, so a change to the release needs
# no reinstall. It stands alone: nothing else of the repo is next to it. macOS /bin/bash is 3.2.
set -uo pipefail
# no git call here reads your git config, which other code of your account can write
export GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_NOSYSTEM=1 GIT_ATTR_NOSYSTEM=1
HOME_DIR=${AW_IOS_RELEASE_HOME:-$HOME/.aw-ios-release}
CLONE=$HOME_DIR/repo.git
LOG=$HOME_DIR/logs/agent.log
mkdir -p "$HOME_DIR/logs" "$HOME_DIR/state"
# launchd keeps the log open for appending, so it is cut in place
if [ "$(wc -c <"$LOG" 2>/dev/null || echo 0)" -gt 1000000 ]; then tail -c 200000 "$LOG" >"$LOG.tmp" && cat "$LOG.tmp" >"$LOG"; rm -f "$LOG.tmp"; fi

# One failure is a laptop without network. The third in a row is worth one notification, and the fourth is not.
fail() {
  local n; n=$(($(cat "$HOME_DIR/state/stub-failures" 2>/dev/null || echo 0) + 1)); echo $n >"$HOME_DIR/state/stub-failures"
  echo "error: $1"
  [ "$n" != 3 ] || osascript -e 'on run argv' -e 'display notification (item 1 of argv) with title "Phone app release"' -e 'end run' -- "$1, 3 times in a row" >/dev/null 2>&1
  exit 1
}
echo "--- $(date '+%Y-%m-%d %H:%M')"
repo=$(sed -n 's/^[[:space:]]*REPO=//p' "$HOME_DIR/release.conf" 2>/dev/null | tail -n 1 | tr -d "\"' ")
repo=${repo:-jthorare/agentic-workflow}
[[ $repo =~ ^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$ ]] || fail "REPO in release.conf is not owner/name"
[ -d "$CLONE" ] || git -c credential.helper= clone -q --bare "https://github.com/$repo.git" "$CLONE" 2>/dev/null || fail "could not fetch $repo"
git -c credential.helper= -C "$CLONE" fetch -q origin "+refs/heads/main:refs/heads/main" 2>/dev/null || fail "could not fetch $repo"
sha=$(git -C "$CLONE" rev-parse refs/heads/main) || fail "$repo has no main"
tool=$HOME_DIR/tool-$sha
if [ ! -d "$tool" ]; then
  rm -rf "$tool.new"; mkdir -p "$tool.new"
  # through a file: through a pipe, tar can stop reading before git has written the padding, and git dies of SIGPIPE (macOS)
  m=$( { git -C "$CLONE" archive --format=tar -o "$tool.new.tar" "$sha" scripts/mac/common.sh scripts/ios-release.sh scripts/ios-asc.mjs scripts/ios-ship-paths.mjs \
    && tar -xf "$tool.new.tar" -C "$tool.new"; } 2>&1 ) || { rm -rf "$tool.new" "$tool.new.tar"; fail "could not take scripts/ios-release.sh from main: $(printf '%s' "$m" | tail -n 1)"; }
  rm -f "$tool.new.tar"
  mv "$tool.new" "$tool"
fi
touch "$tool"; find "$HOME_DIR" -maxdepth 1 -name 'tool-*' -mtime +3 -exec rm -rf {} + 2>/dev/null
rm -f "$HOME_DIR/state/stub-failures"
exec /bin/bash "$tool/scripts/ios-release.sh" "$@"
