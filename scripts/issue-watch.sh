#!/usr/bin/env bash
# scripts/issue-watch.sh: wait for a new issue with a label, for the Mac and Linux handoff (docs/ios/mac-handoff.md).
#
#   scripts/issue-watch.sh --label <label> [--state open|closed] [--interval SECONDS] [--timeout SECONDS] [--all]
#
# Prints "#<number> <title>" for each issue it has not printed before and exits 0. Only issues by allowed authors print:
# this repo is public, so anyone can open an issue. The authors are AW_ISSUE_WATCH_AUTHORS (logins, with commas), else the
# repo's owner. What it printed is kept in AW_ISSUE_WATCH_STATE (default $AW_STATE_DIR/issue-watch); --all prints those again.
# Exit: 0 printed, 2 usage or a local problem, 3 gh failed three polls in a row, 75 the timeout passed. Needs gh. bash 3.2.
set -uo pipefail
usage() { echo "usage: scripts/issue-watch.sh --label <label> [--state open|closed] [--interval SECONDS] [--timeout SECONDS] [--all]" >&2; exit 2; }
label="" state=open interval=60 timeout=1740 all=""
while [ $# -gt 0 ]; do
  case "$1" in
    --all) all=1; shift; continue ;;
    --label | --state | --interval | --timeout) [ $# -ge 2 ] || usage ;;
    *) usage ;;
  esac
  case "$1" in --label) label=$2 ;; --state) state=$2 ;; --interval) interval=$2 ;; --timeout) timeout=$2 ;; esac
  shift 2
done
[[ $label =~ ^[A-Za-z0-9:_-]+$ ]] || usage
case "$state" in open | closed) ;; *) usage ;; esac
case "$interval$timeout" in *[!0-9]*) usage ;; esac

authors=${AW_ISSUE_WATCH_AUTHORS:-}
if [ -z "$authors" ]; then
  authors=$(gh repo view --json owner -q .owner.login) || { echo "issue-watch: could not ask gh for the repo's owner" >&2; exit 3; }
fi
authors=",$(echo "$authors" | tr -d ' ' | tr '[:upper:]' '[:lower:]'),"
dir=${AW_ISSUE_WATCH_STATE:-${AW_STATE_DIR:-$HOME/.agentic-workflow}/issue-watch}
mkdir -p "$dir" || exit 2
seen=$dir/$(echo "$label" | tr ':' '-')$([ "$state" = open ] || echo -closed).seen
touch "$seen" || exit 2

fails=0 end=$((SECONDS + timeout))
while :; do
  # tabs and newlines in a title become spaces and other control bytes go, so a title is one plain line
  if list=$(gh issue list --label "$label" --state "$state" --limit 200 --json number,title,author \
    -q '.[] | "\(.number)\t\(.author.login)\t\(.title | gsub("[\t\r\n]"; " ") | gsub("[\u0000-\u001f\u007f]"; ""))"' 2>"$dir/gh.err"); then
    fails=0 new=0
    while IFS=$'\t' read -r n author title; do
      case "$n" in "" | *[!0-9]*) continue ;; esac
      case "$authors" in *",$(echo "$author" | tr '[:upper:]' '[:lower:]'),"*) ;; *) continue ;; esac
      if [ -z "$all" ] && grep -qx "$n" "$seen"; then continue; fi
      echo "#$n $title"; new=1
      grep -qx "$n" "$seen" || echo "$n" >>"$seen"
    done <<<"$list"
    [ "$new" = 0 ] || exit 0
  else
    fails=$((fails + 1))
    [ "$fails" -lt 3 ] || { echo "issue-watch: gh failed three times: $(head -n 1 "$dir/gh.err")" >&2; exit 3; }
  fi
  # a failed poll is tried again before the timeout counts
  [ "$fails" != 0 ] || [ "$SECONDS" -lt "$end" ] || exit 75
  sleep "$interval"
done
