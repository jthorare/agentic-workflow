#!/usr/bin/env bash
# docs/teams/news.sh <linux|mac|work>: wait for news for one team, print where it is, and exit.
# Run it in the background: its exit wakes the session. It only reads GitHub, and it prints no text from there,
# only the number, the team, the kind and the comment's id. scripts/team-watch.sh (mac, M3) replaces it.
# One watcher per team: the newest one takes over, and an older one ends before it marks anything as seen.
# Exit: 0 news, 2 usage or a local problem, 3 GitHub failed three times in a row, 4 a newer watcher took over. Needs gh and jq.
# Written for the bash 3.2 of macOS: no arrays, no mapfile, no date. NOT tested there until the mac team ran it.
set -uo pipefail
team=${1:-}
case "$team" in linux | mac | work) ;; *) echo "usage: docs/teams/news.sh linux|mac|work" >&2; exit 2 ;; esac
repo=jthorare/agentic-workflow
dir=${AW_STATE_DIR:-$HOME/.agentic-workflow}/team-news/$team
mkdir -p "$dir" && touch "$dir/seen" || exit 2
trap 'rm -f "$dir/issues.$$" "$dir/comments.$$" "$dir/lines.$$"' EXIT
[ -s "$dir/since" ] || jq -nr 'now - 86400 | todate' > "$dir/since" || exit 2
echo "$$" > "$dir/pid" || exit 2
mine() { [ "$(cat "$dir/pid" 2> /dev/null)" = "$$" ] || { echo "news: a newer watcher took over" >&2; exit 4; }; }
fails=0
while :; do
  mine
  since=$(cat "$dir/since")
  if gh api --paginate "repos/$repo/issues?labels=team:$team&state=all&per_page=100&since=$since" > "$dir/issues.$$" 2> "$dir/err" &&
    gh api --paginate "repos/$repo/issues/comments?per_page=100&since=$since" > "$dir/comments.$$" 2> "$dir/err" &&
    jq -nr --arg me "$team" --arg owner "${repo%%/*}" --slurpfile i "$dir/issues.$$" --slurpfile c "$dir/comments.$$" '
      def head: ((.body // "") | split("\n")[0] // "") | rtrimstr("\r")
        | (capture("^Team: (?<team>linux|mac|work) \\| (?<kind>[a-z_-]+)(?<rest>.*)$") // {team: "", kind: "note", rest: ""});
      ($i | add // []) as $issues | ($c | add // []) as $comments
      | ($issues | map(.number)) as $mine
      | ($issues[] | select(.user.login == $owner) | . as $x | head | select(.team != $me)
          | "i\($x.number)\t#\($x.number) is new for you"),
        ($comments[] | select(.user.login == $owner) | . as $x | head | . as $h
          | ($x.issue_url | split("/") | last | tonumber) as $n
          | select($h.team != $me and $h.kind != "alive")
          | select(if $h.team == "" then $n == 6032
                   else ($h.rest | test("\\| for ([a-z, ]*\\b)?\($me)\\b")) or ($n | IN(6031, 6032, 6033)) or ($mine | index($n) != null) end)
          | "c\($x.id)\t#\($n) \($h.team) \($h.kind), comment \($x.id)"),
        "since\t\([$since_arg, (($issues + $comments)[].updated_at)] | max | fromdate - 120 | todate)"
    ' --arg since_arg "$since" > "$dir/lines.$$" 2> "$dir/err"; then
    mine
    fails=0 new=0
    while IFS=$'\t' read -r key text; do
      if [ "$key" = since ]; then
        [ "$text" \< "$since" ] || echo "$text" > "$dir/since"
      elif ! grep -qx "$key" "$dir/seen"; then
        echo "$key" >> "$dir/seen"; echo "$text"; new=1
      fi
    done < "$dir/lines.$$"
    [ "$new" = 0 ] || exit 0
  else
    fails=$((fails + 1))
    [ "$fails" -lt 3 ] || { echo "news: failed three times: $(head -n 1 "$dir/err")" >&2; exit 3; }
  fi
  sleep 60
done
