#!/usr/bin/env bash
# tests/ui-checks/workshop-freeze.sh — frozen regression check for #7046: a page that keeps loading frames, while the pointer moves and keys are typed over it,
# froze the whole app. GTK's thread asked the UI thread whether a frame may load, while the UI thread waited for GTK's thread to take a pointer move.
# Expected: the app answers its driver after every round. The build of b5528b1a71 froze in the first round, 3 runs of 3.
# It drives the REAL sindri-ui under xvfb with a scratch Sindri (sindri-ui-fixture.sh). Red without the repair, green with it.
#   bash tests/ui-checks/workshop-freeze.sh        exit 0 pass; 1 FAIL (one line on stderr); 2 the setup broke (also: no WebKitGTK here)
# Env: CTXUX_OUT (logs; default a new temp dir), AW_SINDRI_UI (a built sindri-ui), SINDRI (a built sindri), ROUNDS (default 5).
set -uo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/context-lib.sh"
ctx_init workshop-freeze
SITE_PID=""
trap '[ -z "$SITE_PID" ] || kill "$SITE_PID" 2>/dev/null; ctx_cleanup' EXIT

# The page: six frames, each sent to a new address every 8 ms.
python3 -u -I - >"$OUT/site.port" 2>"$OUT/site.log" <<'PY' &
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
PAGE = b"""<!doctype html><title>Frames</title><h1>Frames</h1><input autofocus><div id=d></div><script>
let n = 0; for (let i = 0; i < 6; i++) d.append(document.createElement('iframe'));
setInterval(() => document.querySelectorAll('iframe').forEach(f => f.src = '/frame?' + n++), 8)</script>"""
class Site(BaseHTTPRequestHandler):
    def do_GET(self):
        try:
            self.send_response(200); self.send_header('Content-Type', 'text/html'); self.end_headers()
            self.wfile.write(PAGE if self.path == '/' else b'<p>frame')
        except OSError: pass   # the frame went on before its answer came
site = ThreadingHTTPServer(('127.0.0.1', 0), Site); print(site.server_port, flush=True); site.serve_forever()
PY
SITE_PID=$!

bash "$FIXTURE" up >/dev/null 2>&1 || setup_fail "sindri-ui-fixture up"
ctx_app 1280 900
for _ in $(seq 1 50); do [ -s "$OUT/site.port" ] && break; sleep 0.1; done
PORT="$(cat "$OUT/site.port")"; [ -n "$PORT" ] || setup_fail "the page's server never started (see $OUT/site.log)"

URL="$(jq -r .url "$AW_UI_DRIVER_DIR/driver.json")"; TOKEN="$(cat "$AW_UI_DRIVER_DIR/driver.token")"
# ask <what> <verb> <body>: no answer in 10 s is the freeze; an answer that is no 200 is a broken check, never a freeze.
ask() {
  local code rc
  code="$(curl -s -m 10 -o "$OUT/answer.json" -w '%{http_code}' -H "X-Ui-Driver-Token: $TOKEN" -H 'Content-Type: application/json' -d "$3" "$URL/v1/$2")"; rc=$?
  [ "$rc" -ne 28 ] || fail "round $round: the app froze (no answer to $1 in 10 s)"
  [ "$rc" -eq 0 ] || fail "round $round: the app is gone (curl $rc at $1)"
  [ "$code" = 200 ] || setup_fail "$1 was refused ($code): $(head -c 300 "$OUT/answer.json")"
}
FIELD='"selector":{"name":"Address of an app on this computer"}'
SURFACE='"selector":{"name":"The app'"'"'s page"}'
WEB='"selector":{"type":"NativeWebView"}'

"$DRIVER" wait-for --text Skip --state visible --wait-ms 15000 >/dev/null 2>&1 && "$DRIVER" click --text Skip >/dev/null 2>&1   # the first-run tour lies over a fresh home
sleep 1
"$DRIVER" key --chord Ctrl+K >/dev/null 2>&1 || setup_fail "the palette's key was not accepted"
"$DRIVER" type --type TextBox --value workshop >/dev/null 2>&1 || setup_fail "could not type into the palette"
sleep 1
"$DRIVER" key --type TextBox --chord Enter >/dev/null 2>&1 || setup_fail "Enter in the palette was not accepted"
"$DRIVER" wait-for --name "Address of an app on this computer" --state visible --wait-ms 20000 >/dev/null 2>&1 || setup_fail "the Workshop never opened"

for round in $(seq 1 "${ROUNDS:-5}"); do
  ask "an address" type "{$FIELD,\"text\":\"localhost:$PORT\",\"replace\":true}"
  ask "Enter" key "{$FIELD,\"chord\":\"Enter\"}"
  "$DRIVER" wait-for --name "The app's page" --state visible --wait-ms 20000 >/dev/null 2>&1 || setup_fail "no web page (is WebKitGTK installed?)"
  sleep 1
  end=$((SECONDS + 8))
  while [ "$SECONDS" -lt "$end" ]; do
    ask "a pointer move" hover "{$SURFACE}"
    ask "a key" key "{$WEB,\"chord\":\"A\"}"
    ask "a pointer move" hover "{$FIELD}"
  done
done
echo "PASS: the app answered through ${ROUNDS:-5} rounds of loading frames, moves and keys"
