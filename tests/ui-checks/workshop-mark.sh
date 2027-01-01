#!/usr/bin/env bash
# tests/ui-checks/workshop-mark.sh — marking a fault on a REAL page (#7048): the real sindri-ui with WebKitGTK under xvfb, a scratch Sindri (sindri-ui-fixture.sh)
# and a small local page. Real mouse presses (XTEST), the app's own form, one card. It checks what only a browser engine can show:
#   the part under the press is named, also in a scrolled area; a link leads nowhere; the page's own listeners get no event and the page is unchanged;
#   the picture is WebKit's and not black; a made-up key in the page's text goes neither into the form nor into the card; the page's words keep their labelled line;
#   the kept picture has the frame round the marked part; Tab, Enter and Esc mark without a pointer; the outline goes along with a part that moves;
#   "Make the card and start" starts an agent (a FAKE claude, never a real one), and one that can't start leaves the card and says why;
#   a changed text is what is sent; another view without a load, a reload, a page that never answers and leaving the Workshop end the marking, and the app still answers.
#   bash tests/ui-checks/workshop-mark.sh [--keep]        exit 0 pass; 1 FAIL (one line on stderr); 2 the setup broke (also: no WebKitGTK here)
# At the end it deletes what it made: its homes, and the logs and pictures too. --keep leaves all of it; CTXUX_OUT=<folder> keeps only the logs and pictures, there.
# Env: CTXUX_OUT (see above), AW_SINDRI_UI (a built sindri-ui), SINDRI (a built sindri), THEME (dark or light, default dark). Pictures need ffmpeg.
set -uo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/context-lib.sh"
source "$(dirname "${BASH_SOURCE[0]}")/tmux-lib.sh"
KEEP=""
case "$#:${1:-}" in 0:) ;; 1:--keep) KEEP=1 ;; *) echo "usage: workshop-mark.sh [--keep]" >&2; exit 2 ;; esac
ctx_init workshop-mark
SITE_PID="" TRIAL=""
# Only folders that this run made with mktemp go.
finish() {
  local status=$?
  [ -z "$SITE_PID" ] || kill "$SITE_PID" 2>/dev/null
  ( ctx_cleanup ) || [ "$status" -ne 0 ] || status=1   # it exits after an agent call (#5650); the rest below still goes
  private_tmux_stop
  if [ -n "$KEEP" ]; then echo "workshop-mark: kept $OUT and $AW_SINDRI_HOME" >&2; exit "$status"; fi
  rm -rf -- "$AW_SINDRI_HOME" "$AW_SINDRI_HOME-sessions" "$AW_UI_DRIVER_DIR"
  [ -z "$TRIAL" ] || rm -rf -- "$TRIAL"
  if [ -z "${CTXUX_OUT:-}" ]; then
    rm -rf -- "$OUT"
    [ "$status" = 0 ] || echo "workshop-mark: the logs and pictures are deleted; run it again with --keep to look at them" >&2
  fi
  exit "$status"
}
trap finish EXIT
TRIAL="$(mktemp -d "$OUT/trial-XXXXXX")" || setup_fail "no trial folder"   # the home, the fake agents and the repo of this run

cat >"$OUT/site.py" <<'PY'
# The page and what it says about itself: /seen gets one line per event, change or name that the page notices.
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import sys, urllib.parse
KEY = 'sk-' + 'ant-' + 'api03-' + 'abcdefghijklmnopqrstuvwxyz0123456789'   # made up
SHOP = ('''<!doctype html><meta charset=utf-8><title>Shop</title><style>
body{margin:0;font:16px sans-serif;background:#f4f4f8;color:#223}header{background:#3a49a8;color:#fff;padding:18px 40px;font-size:20px}
#pay{position:absolute;left:40px;top:110px;width:300px;height:70px;background:#2c7a4b;color:#fff;border:0;border-radius:6px;font-size:16px;white-space:pre-line}
#away{position:absolute;left:40px;top:220px;width:300px;height:40px}
#list{position:absolute;left:40px;top:290px;width:300px;height:120px;overflow:auto;background:#fff;border:1px solid #99a}
#list div{height:60px;line-height:60px;padding-left:12px}</style>
<header>The shop</header><main id=checkout><button id=pay data-testid=pay-now>Pay now
in two lines</button><a id=away href="/elsewhere">More about the order</a>
<div id=list><div>Apples</div><div>Pears</div><div>Plums</div><div id=figs role=button>Figs</div><div>Dates</div></div></main><script>
const say = w => fetch('/seen?' + encodeURIComponent(w));
if (location.pathname === '/spa') setInterval(async () => {
  const turn = await (await fetch('/turn')).text();
  if (turn === 'move') pay.style.top = '150px';
  if (turn === 'new' && !document.getElementById('new')) pay.insertAdjacentHTML('beforebegin', '<button id=new style="position:absolute;left:40px;top:75px;height:30px">Newcomer</button>');
  if (turn === 'view') history.pushState({}, '', '/spa/pay');
}, 200);
list.scrollTop = 150;
for (const n of ['pointerdown','mousedown','mouseup','click','mousemove','keydown','wheel','focusin']) addEventListener(n, () => say('event ' + n), true);
new MutationObserver(() => say('changed')).observe(document, {subtree: true, childList: true, attributes: true, characterData: true});
const names = Object.getOwnPropertyNames(window).length;
JSON.stringify = () => { say('called'); return '"fooled"'; };
setInterval(() => { if (Object.getOwnPropertyNames(window).length !== names) say('names'); }, 300);
</script>''')
KEYS = '<!doctype html><meta charset=utf-8><body style="margin:0"><button id=copy style="position:absolute;left:40px;top:110px;width:500px;height:70px">Copy ' + KEY + '</button>'
class Site(BaseHTTPRequestHandler):
    def do_GET(self):
        path = urllib.parse.unquote(self.path)
        if path not in ('/favicon.ico', '/turn'): print(path, file=sys.stderr, flush=True)
        if path.startswith('/busy'): body = '<!doctype html><h1>Busy</h1><script>setTimeout(() => { for (;;); }, 1500)</script>'
        elif path.startswith('/keys'): body = KEYS
        elif path.startswith('/seen'): body = ''
        elif path == '/turn': body = open(sys.argv[1]).read().strip()
        else: body = SHOP
        try:
            self.send_response(200); self.send_header('Content-Type', 'text/html'); self.end_headers(); self.wfile.write(body.encode())
        except OSError: pass
    def log_message(self, *_): pass
site = ThreadingHTTPServer(('127.0.0.1', 0), Site); print(site.server_port, flush=True); site.serve_forever()
PY
cat >"$OUT/mouse.py" <<'PY'
# mouse.py press|move <x> <y>: the real pointer, in the app window's own coordinates (its corner is found by its size).
import ctypes as c, sys, time
x11, xt = c.CDLL('libX11.so.6'), c.CDLL('libXtst.so.6')
x11.XOpenDisplay.restype = c.c_void_p; x11.XOpenDisplay.argtypes = [c.c_char_p]
d = c.c_void_p(x11.XOpenDisplay(None)); what, x, y, left, top = sys.argv[1], *(int(float(v)) for v in sys.argv[2:6])
xt.XTestFakeMotionEvent.argtypes = [c.c_void_p, c.c_int, c.c_int, c.c_int, c.c_ulong]; xt.XTestFakeButtonEvent.argtypes = [c.c_void_p, c.c_uint, c.c_int, c.c_ulong]
x11.XFlush.argtypes = [c.c_void_p]
xt.XTestFakeMotionEvent(d, -1, left + x, top + y, 0); x11.XFlush(d); time.sleep(0.15)
if what == 'press':
    xt.XTestFakeButtonEvent(d, 1, 1, 0); x11.XFlush(d); time.sleep(0.06); xt.XTestFakeButtonEvent(d, 1, 0, 0); x11.XFlush(d)
time.sleep(0.1)
PY
: >"$OUT/turn"
python3 -u -I "$OUT/site.py" "$OUT/turn" >"$OUT/site.port" 2>"$OUT/seen.log" &
SITE_PID=$!

export SINDRI="${SINDRI:-$CTX_ROOT/artifacts/bin/Aw.Sindri.Host/debug/sindri}"
[ -x "$SINDRI" ] || setup_fail "no sindri at $SINDRI: build src/Sindri/Aw.Sindri.Host"
# No real agent can start: the launcher file names the fake by its full path, the stubs come first on PATH, and the keys, the home and claude's folder are
# not the caller's. The tmux server is this run's own.
unset ANTHROPIC_API_KEY ANTHROPIC_AUTH_TOKEN CLAUDE_CODE_OAUTH_TOKEN OPENAI_API_KEY CODEX_API_KEY GEMINI_API_KEY GOOGLE_API_KEY LINEAR_API_KEY GH_TOKEN GITHUB_TOKEN AW_FORGE_TOKEN TYPESAFE_API_KEY
# Every build comes before HOME changes, or it downloads all its packages into the trial home. A build that comes later still uses the real folders.
ctx_build_ui
"$DRIVER" --help >"$OUT/driver-build.log" 2>&1 || true   # publishes the driver when it is old
driver="${AW_STATE_DIR:-$HOME/.agentic-workflow}/bin/aw-ui-driver/aw-ui-driver"
[ -n "${AW_UI_DRIVER_BIN:-}" ] || [ ! -x "$driver" ] || export AW_UI_DRIVER_BIN="$driver"
export NUGET_PACKAGES="${NUGET_PACKAGES:-$HOME/.nuget/packages}" DOTNET_CLI_HOME="${DOTNET_CLI_HOME:-$HOME}"
BINARIES="${AW_STATE_DIR:-$HOME/.agentic-workflow}/cache/bin"   # the Temporal that serve starts; only read
unset AW_STATE_DIR
export AW_SINDRI_APP_NO_MCP=1 AW_JUDGE_JEV_URL=http://127.0.0.1:9 HOME="$TRIAL/user" CLAUDE_CONFIG_DIR="$TRIAL/user/claude" GIT_CONFIG_NOSYSTEM=1
mkdir -p "$CLAUDE_CONFIG_DIR" "$TRIAL/bin" "$AW_SINDRI_HOME/ui-fixture-no-sessions" && : >"$OUT/calls.txt" || setup_fail "no folder for the fake agent"
for name in claude codex cursor-agent agy gh; do
  printf '#!/bin/sh\nprintf "%%s\\n" "%s $(printf "%%s" "$*" | tr "\\n" " ")" >>"%s"\n[ %s = claude ] || exit 1\ncase "$*" in *--session-id*) echo "The fake agent"; exec sleep 300 ;; esac\nexit 1\n' \
    "$name" "$OUT/calls.txt" "$name" >"$TRIAL/bin/$name" && chmod +x "$TRIAL/bin/$name" || setup_fail "no fake $name"
done
export PATH="$TRIAL/bin:$PATH"
printf '{"schema":1,"agents":{"claude-code":{"override":true,"bin":"%s"}}}\n' "$TRIAL/bin/claude" >"$AW_SINDRI_HOME/ui-fixture-no-sessions/launcher.json"
mkdir -p "$HOME/.agentic-workflow/cache" && ln -sfn "$BINARIES" "$HOME/.agentic-workflow/cache/bin" || setup_fail "no Temporal for the scratch home"
private_tmux_start || setup_fail "no tmux of its own"
git init -q -b main "$TRIAL/shop" && git -C "$TRIAL/shop" -c user.name=check -c user.email=check@example.invalid commit -q --allow-empty -m "The shop" \
  && git -C "$TRIAL/shop" remote add origin https://git.invalid/acme/shop.git && git -C "$TRIAL/shop" update-ref refs/remotes/origin/main HEAD \
  && git -C "$TRIAL/shop" symbolic-ref refs/remotes/origin/HEAD refs/remotes/origin/main || setup_fail "no repo for the shop"
bash "$FIXTURE" up >"$OUT/up.log" 2>&1 || setup_fail "sindri-ui-fixture up"
printf 'repos:\n  - name: shop\n    path: %s\nsandbox: { mode: off }\nindex:\n  embeddings: { enabled: false }\n  graph: { enabled: false }\ncontext:\n  labeling: { enabled: false }\n' "$TRIAL/shop" >>"$AW_SINDRI_HOME/profile/profile.yaml"
# A launch of another Sindri means nothing to this one, which refuses its header.
unset AW_SINDRI_LAUNCH AW_SINDRI_LAUNCH_SECRET AW_SINDRI_LAUNCH_SECRET_FILE AW_SINDRI_ITEM AW_SINDRI_WORKTREE
"$SINDRI" profile validate >"$OUT/profile.log" 2>&1 || setup_fail "the profile is not valid (see $OUT/profile.log)"
sleep 2   # the profile applies on save
"$SINDRI" board create Shop --repo shop --json --no-start >"$OUT/board.json" 2>"$OUT/board.log" || setup_fail "no board (see $OUT/board.log)"
mkdir -p "$AW_SINDRI_HOME/ui"
printf '{"version":1,"seenIds":[],"paletteHistory":[],"seenPages":{},"sheetWidth":480,"lastPage":"home","textScale":1,"theme":"%s"}\n' "${THEME:-dark}" >"$AW_SINDRI_HOME/ui/preferences.json"
ctx_app 1280 900
for _ in $(seq 1 50); do [ -s "$OUT/site.port" ] && break; sleep 0.1; done
PORT="$(cat "$OUT/site.port")"; [ -n "$PORT" ] || setup_fail "the page's server never started (see $OUT/seen.log)"

APP="$(jq -r .pid "$AW_UI_DRIVER_DIR/driver.json")"
while IFS= read -r -d '' v; do case "$v" in DISPLAY=* | XAUTHORITY=*) export "${v?}" ;; esac; done <"/proc/$APP/environ"
WIN="$(xwininfo -root -tree 2>/dev/null | sed -n 's/^ *\(0x[0-9a-f]*\) .* 1280x900+.*$/\1/p' | head -1)"; [ -n "$WIN" ] || setup_fail "no app window on the screen"
read -r LEFT TOP < <(xwininfo -id "$WIN" | awk '/Absolute upper-left X/{x=$NF}/Absolute upper-left Y/{y=$NF}END{print x, y}')
mouse() { python3 -I "$OUT/mouse.py" "$1" "$2" "$3" "$LEFT" "$TOP" || setup_fail "no real pointer (libXtst)"; }
grab() { command -v ffmpeg >/dev/null 2>&1 && xwd -silent -id "$WIN" 2>/dev/null | ffmpeg -loglevel error -y -f xwd_pipe -i - -frames:v 1 "$OUT/$1.png" 2>/dev/null; true; }
on() { local n; n="$(ctx_node "$@")"; [ -n "$n" ] || fail "nothing to press: $*"; mouse press "$(jq '.x + .width / 2' <<<"$n")" "$(jq '.y + .height / 2' <<<"$n")"; }   # a press on an element
shown() { "$DRIVER" wait-for "$@" --state visible --wait-ms 8000 >/dev/null 2>&1; }
page() { mouse "$1" "$(awk "BEGIN{print $PX + $2}")" "$(awk "BEGIN{print $PY + $3}")"; }   # a point of the page
place() { local n; n="$(ctx_node --name "The app's page")"; PX="$(jq .x <<<"$n")"; PY="$(jq .y <<<"$n")"; }
text() { ctx_prop --name "Goes along with it. You can change it." Text; }
go() {
  "$DRIVER" type --name "Address of an app on this computer" --value "localhost:$PORT$1" --replace >/dev/null 2>&1 || setup_fail "could not type the address"
  "$DRIVER" key --name "Address of an app on this computer" --chord Enter >/dev/null 2>&1
  "$DRIVER" wait-for --name "Mark a fault" --state enabled --wait-ms 20000 >/dev/null 2>&1 || setup_fail "no web page (is WebKitGTK installed?)"
  sleep 1
}
ended() {   # ended <what> <words>: the marking ended with this line, and the app answers
  "$DRIVER" wait-for --contains "$2" --state visible --wait-ms 8000 >/dev/null 2>&1 || fail "$1: no line says '$2'"
  [ -z "$(ctx_node --name "Stop marking")" ] || fail "$1: the marking goes on"
}
workshop() {
  "$DRIVER" key --chord Ctrl+K >/dev/null 2>&1 && "$DRIVER" type --type TextBox --value workshop >/dev/null 2>&1; sleep 1
  "$DRIVER" key --type TextBox --chord Enter >/dev/null 2>&1; shown --name "Address of an app on this computer" || setup_fail "the Workshop never opened"
}

shown --text Skip && "$DRIVER" click --text Skip >/dev/null 2>&1   # the first-run tour lies over a fresh home
sleep 1
workshop; go /shop; grab 1-page
if [ -s "$OUT/1-page.png" ]; then   # the theme is the one asked for: a point of the app's own background
  shade="$(ffmpeg -loglevel error -i "$OUT/1-page.png" -vf crop=8:8:640:120,scale=1:1,format=gray -f rawvideo - | od -An -tu1 | tr -d ' ')"
  case "${THEME:-dark}" in light) [ "$shade" -gt 180 ] ;; *) [ "$shade" -lt 80 ] ;; esac || setup_fail "the app is not in the ${THEME:-dark} theme (shade $shade)"
fi

# 1. Hover, then mark the button: the page notices nothing.
: >"$OUT/seen.log"
on --name "Mark a fault"; shown --name "Stop marking" || fail "marking did not start"
place
page move 60 130; page move 190 145; sleep 0.6; grab 2-outline
page press 190 145
shown --name "What is wrong?" || fail "a press on the button marked nothing"
got="$(text)"; printf '%s\n' "$got" >"$OUT/details.txt"
[ "$(wc -l <"$OUT/details.txt")" -eq 6 ] || fail "the text has $(wc -l <"$OUT/details.txt") lines, not 6"
grep -q '^Page: "/shop"$' "$OUT/details.txt" || fail "the page's line is wrong"
grep -q '^Part: button, id "pay", test id "pay-now", inside "checkout", role button$' "$OUT/details.txt" || fail "the part's line is wrong"
grep -q '^Text: "Pay now in two lines"$' "$OUT/details.txt" || fail "the page's words are not on their one line"
shown --name "Show the picture large" || fail "there is no picture"
grab 3-form
on --name "Show the picture large"; shown --name "Close the large picture" || fail "the picture did not open large"; sleep 0.5; grab 4-large
page press 300 300; shown --name "Show the picture large" || fail "a press did not close the large picture"

# 2. Another part: in a scrolled list, then a link, which leads nowhere.
page press 190 340; sleep 1; text | grep -q '^Text: "Figs"$' || fail "the scrolled list gave: $(text | sed -n 4p)"
page press 100 232; sleep 1; text | grep -q '^Part: a, id "away"' || fail "the link gave: $(text | sed -n 3p)"
page press 190 145; sleep 1; text | grep -q 'id "pay"' || fail "the button was not marked again"
sleep 0.7
[ ! -s "$OUT/seen.log" ] || fail "the page noticed: $(sort "$OUT/seen.log" | uniq -c | head -3 | tr '\n' ';')"

# 3. A changed text is what the card gets, with the picture.
"$DRIVER" type --name "Goes along with it. You can change it." --value " My own words." >/dev/null 2>&1 || fail "the text can't be changed"
"$DRIVER" type --name "What is wrong?" --value "This button does nothing" >/dev/null 2>&1; sleep 0.5; grab 5-changed
page press 190 340; shown --contains "You changed the text" || fail "a press on the page did not say that the text is kept"
on --name "Only make the card"; shown --contains "The card is made" || fail "no card: $(ctx_text --contains "Couldn't")"
shown --name "Open the card" || fail "the card can't be opened"
sleep 1; grab 6-sent
cards() {   # cards <title> <file>: the cards with that title
  for board in $("$SINDRI" board list --json --no-start --no-fence | jq -r '.boards[].id'); do "$SINDRI" board show "$board" --json --no-start --no-fence; done \
    | jq -s --arg t "$1" '[.[] | .. | objects | select(.title? == $t and has("notes"))] | unique_by(.id)' >"$OUT/$2"
}
cards "This button does nothing" card.json
[ "$(jq length "$OUT/card.json")" = 1 ] || fail "the board has $(jq length "$OUT/card.json") such cards"
jq -r '.[0].notes' "$OUT/card.json" >"$OUT/notes.txt"
grep -q 'My own words\.' "$OUT/notes.txt" || fail "the card has not the changed text"
picture="$(sed -n 's/^Picture of the page: //p' "$OUT/notes.txt")"
python3 -I - "$picture" "$OUT/kept.png" <<'PY' || fail "the kept picture is not the page"
import struct, sys, zlib
data = open(sys.argv[1], 'rb').read(); open(sys.argv[2], 'wb').write(data)
assert data[:8] == b'\x89PNG\r\n\x1a\n'
at, body = 8, b''
while at < len(data):
    size, kind = struct.unpack('>I4s', data[at:at + 8])
    if kind == b'IHDR': wide, high = struct.unpack('>II', data[at + 8:at + 16])
    if kind == b'IDAT': body += data[at + 8:at + 8 + size]
    at += size + 12
raw = bytearray(zlib.decompress(body)); shades = set(raw); line = wide * 3 + 1
for i in range(line, len(raw)):
    if i % line: raw[i] = (raw[i] + raw[i - line]) & 255
red = [(x, y) for y in range(high) for x in range(wide) if raw[y * line + x * 3 + 1:y * line + x * 3 + 4] == b'\xdc\x28\x30']
box = min(x for x, _ in red), min(y for _, y in red), max(x for x, _ in red), max(y for _, y in red)
print('frame', box); assert all(abs(a - b) <= 6 for a, b in zip(box, (40, 110, 340, 180))), 'the frame is not round the button'
print(wide, 'x', high, len(shades), 'values'); assert wide > 400 and high > 400 and len(shades) > 40
PY
on --name "Open the card"; shown --contains "This button does nothing" || fail "the card did not open"
sleep 1; grab 7-card

# 3b. The keyboard alone marks. Then the card with an agent: first one that can't start, then the fake one.
workshop; go /shop; place
on --name "Mark a fault"; shown --name "Stop marking" || fail "marking did not start again"
: >"$OUT/seen.log"
keys() { "$DRIVER" key --chord "$1" >/dev/null 2>&1 || fail "the key $1 did not arrive"; sleep 0.6; }
keys Tab; shown --contains 'button "Pay now' || fail "Tab named no part: $(ctx_text --automation-id FaultNear)"
keys Tab; shown --contains 'More about the order' || fail "a second Tab did not go on"
grab 8-keyboard
keys Shift+Tab; shown --contains 'button "Pay now' || fail "Shift+Tab did not go back"
keys Enter; shown --name "What is wrong?" || fail "Enter marked nothing"
text | grep -q 'id "pay"' || fail "Enter marked another part: $(text | sed -n 3p)"
[ ! -s "$OUT/seen.log" ] || fail "the page noticed the keyboard: $(sort "$OUT/seen.log" | uniq -c | head -3 | tr '\n' ';')"
"$DRIVER" type --name "What is wrong?" --value "No agent can start" >/dev/null 2>&1; sleep 0.5
on --name "Make the card and start"; shown --contains "isn't installed or signed in" || fail "a start that failed gave no reason: $(ctx_text --contains "The card is made")"
shown --contains "The card is made" || fail "a start that failed hid the card"
sleep 0.5; grab 9-not-started
! grep -q -e --session-id "$OUT/calls.txt" || fail "an agent ran that is not signed in"
cards "No agent can start" failed.json; [ "$(jq length "$OUT/failed.json")" = 1 ] || fail "a start that failed left $(jq length "$OUT/failed.json") cards"
echo '{}' >"$CLAUDE_CONFIG_DIR/.credentials.json"   # signed in, as far as Sindri looks: the fake asks nobody
on --name "Mark a fault"; shown --name "Stop marking" || fail "marking did not start after a card"; sleep 0.5
page press 190 145; shown --name "What is wrong?" || fail "no new mark after a card"
"$DRIVER" type --name "What is wrong?" --value "Fix this button" >/dev/null 2>&1; sleep 0.5
on --name "Make the card and start"; "$DRIVER" wait-for --contains "Agent started" --state visible --wait-ms 30000 >/dev/null 2>&1 || fail "no agent: $(ctx_text --contains "The card is made")"
sleep 0.5; grab 10-started
for _ in $(seq 1 100); do grep -q '^claude .*--session-id' "$OUT/calls.txt" && break; sleep 0.2; done
grep -q '^claude .*--session-id' "$OUT/calls.txt" || fail "the app says that the agent started, but the fake never ran"
cards "Fix this button" started.json; [ "$(jq length "$OUT/started.json")" = 1 ] || fail "the start made $(jq length "$OUT/started.json") cards"

# 4. A made-up key in the page's words reaches neither the form nor the card. No picture of this page is saved.
go /keys; place
on --name "Mark a fault"; sleep 0.5; page press 190 145; shown --name "What is wrong?" || fail "no mark on the page with a key"
text | grep -q '^Text: "Copy ' || fail "the page with a key gave: $(text | sed -n 4p | cut -c1-20)"
! text | grep -q abcdefgh || fail "the made-up key is in the form"
on --name "Leave the picture out"
"$DRIVER" type --name "What is wrong?" --value "The key is cut" >/dev/null 2>&1; sleep 0.5
on --name "Only make the card"; shown --contains "The card is made" || fail "no second card"
cards "The key is cut" key.json; jq -r '.[0].notes' "$OUT/key.json" | grep -q '^Text: "Copy ' || fail "the second card has no page words"
! grep -q -e abcdefgh -e 'Picture of the page' "$OUT/key.json" || fail "the made-up key or a left-out picture is in the card"

# 5. A page that changes without a load: the outline goes along with its part, another view ends the marking. Then what else ends it.
# When the page puts a part above the one the keyboard is at, the line in the form names the one that has the outline now, and Enter takes that one.
go /spa; place
on --name "Mark a fault"; shown --name "Stop marking" || fail "marking did not start on the page that changes"
keys Tab; shown --contains 'button "Pay now' || fail "Tab named no part on the page that changes"
echo new >"$OUT/turn"; shown --contains 'button "Newcomer' || fail "the outline went on, the line stayed: $(ctx_text --automation-id FaultNear)"
keys Enter; shown --name "What is wrong?" || fail "Enter marked nothing on the page that changes"
text | grep -q 'id "new"' || fail "Enter took another part than the line named: $(text | sed -n 3p)"
keys Escape; : >"$OUT/turn"
go /spa; place
on --name "Mark a fault"; sleep 0.5; page press 190 145; shown --name "What is wrong?" || fail "no mark on the page that changes"
before="$(ctx_node --automation-id MarkOutline | jq .y)"; echo move >"$OUT/turn"; sleep 2.5
after="$(ctx_node --automation-id MarkOutline | jq .y)"
awk "BEGIN{exit !(${after:-0} - ${before:-0} > 35 && ${after:-0} - ${before:-0} < 45)}" || fail "the outline did not go along: ${before:-none} to ${after:-none}"
echo view >"$OUT/turn"; ended "another view" "went on or loaded again"; : >"$OUT/turn"
go /shop; place
on --name "Mark a fault"; sleep 0.5; page press 190 145; shown --name "What is wrong?" || fail "no mark before the reload"
"$DRIVER" click --name Reload >/dev/null 2>&1 || setup_fail "no reload button"
ended "reload" "went on or loaded again"
home() { "$DRIVER" click --type ListBoxItem --name Home >/dev/null 2>&1 || fail "$1: the app does not answer"; }
for _ in 1 2 3; do   # leaving while the page is asked
  "$DRIVER" wait-for --name "Mark a fault" --state enabled --wait-ms 20000 >/dev/null 2>&1 || fail "the page did not come back"
  on --name "Mark a fault"; for i in 1 2 3 4 5 6; do page move $((60 + i * 40)) $((120 + i * 30)); done &
  sleep 0.7; home "leaving while the page is asked"; wait $!
  kill -0 "$APP" 2>/dev/null || fail "the app ended when the Workshop was left"
  workshop
done
ended "leaving" "The page closed"
go /busy; on --name "Mark a fault"; sleep 1.5; place; page move 200 200
ended "a page that never answers" "doesn't answer"
home "a page that never answers"; workshop   # leaving and coming back gives a new page
"$DRIVER" wait-for --name "Mark a fault" --state enabled --wait-ms 10000 >/dev/null 2>&1 || fail "after a page that never answers, the Workshop opens none"
kill -0 "$APP" 2>/dev/null || fail "the app ended"
echo "PASS: marked, changed and sent on a real page (${THEME:-dark} theme); the page noticed nothing${CTXUX_OUT:+ (pictures in $OUT)}"
