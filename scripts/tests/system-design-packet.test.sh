#!/usr/bin/env bash
# The /system-design packet scripts: build_prs.py (PR cards + dialog), write_packet.py (packet.json) and, when node can
# import TypeScript, packet-to-storyboard.ts (mermaid -> whiteboard beats; its parser and layout are imported, no bun).
set -euo pipefail
. "$(dirname "${BASH_SOURCE[0]}")/../../scripts/lib/test-grep.sh"
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SD="$DIR/../../skills/system-design/scripts"
TS="$(cd "$DIR/../../skills/system-design-video/scripts" && pwd)/packet-to-storyboard.ts"
TMP="$(mktemp -d)"
trap 'find "$TMP" -delete 2>/dev/null || true' EXIT
fail() { echo "FAIL: $1"; exit 1; }
# Every card needs an objective criterion; this appends one to fixtures that are about something else.
proof() { local f; for f in "$@"; do printf '\n## Proof of Completion\n### Objective\n- check: not proven -> holds\n' >>"$f"; done; }

P="$TMP/packet"; mkdir -p "$P/prs" "$P/diagrams"
cat >"$P/prs/pr-2.md" <<'MD'
---
milestone: "M1 · Model"
milestone_note: "no visible change"
---
# PR 2: Add the ledger

## Summary
Adds the ledger table. Rollback: drop the table.

## Code changes
| path:line | change |
|---|---|
| src/Ledger.cs:10 | new `Ledger` type |
MD
cat >"$P/prs/pr-10.md" <<'MD'
# PR 10: Switch readers

## Summary
Readers use the ledger. Rollback: flip the flag back.
MD
proof "$P/prs/pr-2.md" "$P/prs/pr-10.md"
cat >"$P/tdd.html" <<'HTML'
<html><body><section id="model"><h2>The <b>model</b></h2><img src="diagrams/model.svg"><img src="diagrams/rollout.svg"></section>
<section id="pr-order"><h2>PR order</h2><!-- PR-CARDS --></section></body></html>
HTML
echo '<html></html>' >"$P/product-design.html"
echo '<html></html>' >"$P/product-design.src.html"
printf 'flowchart TB\n  a["Orders"] --> b["Ledger"]\n' >"$P/diagrams/model.mmd"
echo '<svg/>' >"$P/diagrams/model.svg"
cp "$DIR/../../tests/fixtures/diagram-specs/valid/calendar.diagram.json" "$P/diagrams/rollout.diagram.json"
echo '<svg/>' >"$P/diagrams/rollout.svg"

test_build_prs_cards_and_idempotent() {
  python3 -I -B "$SD/build_prs.py" "$P/tdd.html" "$P/prs" >/dev/null || fail "build_prs failed"
  has -F -e 'data-pr="2"' "$P/tdd.html" || fail "card for PR 2 missing"
  has -F -e 'M1 · Model' "$P/tdd.html" || fail "milestone heading missing"
  has -F -e 'no visible change' "$P/tdd.html" || fail "milestone note missing"
  has -F -e '<code>Ledger</code>' "$P/tdd.html" || fail "inline code in the deep-dive table not rendered"
  has -F -e 'drop the table' "$P/tdd.html" || fail "rollback text not taken from the summary"
  [ "$(grep -o 'class="pr" data-pr="[0-9]*"' "$P/tdd.html" | tr '\n' ' ')" = 'class="pr" data-pr="2" class="pr" data-pr="10" ' ] || fail "cards should run PR 2 then PR 10"
  local before; before="$(cat "$P/tdd.html")"
  python3 -I -B "$SD/build_prs.py" "$P/tdd.html" "$P/prs" >/dev/null || fail "second run failed"
  [ "$before" = "$(cat "$P/tdd.html")" ] || fail "second run changed the page"
  echo "PASS: test_build_prs_cards_and_idempotent"
}

test_build_prs_refusals() {
  local rc=0
  echo '<html><body></body></html>' >"$TMP/bare.html"
  python3 -I -B "$SD/build_prs.py" "$TMP/bare.html" "$P/prs" >/dev/null 2>&1 || rc=$?
  [ "$rc" -eq 1 ] || fail "page without a placeholder should exit 1, got $rc"
  rc=0; python3 -I -B "$SD/build_prs.py" "$TMP/bare.html" "$TMP/nope" >/dev/null 2>&1 || rc=$?
  [ "$rc" -eq 1 ] || fail "missing prs dir should exit 1, got $rc"
  rc=0; python3 -I -B "$SD/build_prs.py" "$TMP/bare.html" "$P/prs" --shots >/dev/null 2>&1 || rc=$?
  [ "$rc" -eq 1 ] || fail "--shots without a file should exit 1, got $rc"
  echo "PASS: test_build_prs_refusals"
}

test_write_packet_manifest() {
  python3 -I -B "$SD/write_packet.py" "$P" --slug demo --title "Demo" >/dev/null 2>&1 || fail "write_packet failed"
  python3 -I -B - "$P/packet.json" <<'PY' || fail "packet.json content wrong"
import json, sys
m = json.load(open(sys.argv[1]))
assert m["slug"] == "demo" and m["title"] == "Demo", m
assert set(m["personas"]) == {"engineering", "product-design"}, m["personas"]  # no product-design.src
assert m["diagrams"]["model"] == {"mmd": "diagrams/model.mmd", "svg": "diagrams/model.svg"}, m["diagrams"]
assert m["diagrams"]["rollout"] == {"spec": "diagrams/rollout.diagram.json", "format": "calendar", "mmd": None, "svg": "diagrams/rollout.svg"}, m["diagrams"]
assert [s["id"] for s in m["sections"]] == ["model", "pr-order"], m["sections"]
assert m["sections"][0]["title"] == "The model" and m["sections"][0]["anchor"] == "#model"
assert m["sections"][0]["diagrams"] == ["model", "rollout"] and m["sections"][1]["diagrams"] == []  # a .mmd and a .diagram.json, in page order
assert m["prs"] == ["prs/pr-2.md", "prs/pr-10.md"], m["prs"]  # numeric order
PY
  echo "PASS: test_write_packet_manifest"
}

test_write_packet_refusals() {
  local rc=0
  mkdir -p "$TMP/empty"
  python3 -I -B "$SD/write_packet.py" "$TMP/empty" >/dev/null 2>&1 || rc=$?
  [ "$rc" -eq 1 ] || fail "packet without tdd.html should exit 1, got $rc"
  rc=0; python3 -I -B "$SD/write_packet.py" >/dev/null 2>&1 || rc=$?
  [ "$rc" -eq 1 ] || fail "no arguments should exit 1, got $rc"
  # one key as both a .mmd and a .diagram.json is refused, whichever file sorts first
  cp -R "$P" "$TMP/dup"; cp "$P/diagrams/rollout.diagram.json" "$TMP/dup/diagrams/model.diagram.json"
  rc=0; python3 -I -B "$SD/write_packet.py" "$TMP/dup" >/dev/null 2>&1 || rc=$?
  [ "$rc" -ne 0 ] || fail "model.mmd and model.diagram.json together should be refused"
  echo "PASS: test_write_packet_refusals"
}

mkdoc() { # a packet with three cards, EARS criteria and test rows
  D="$TMP/docpkt"; mkdir -p "$D/prs"; find "$D" -type f -delete
  cat >"$D/tdd.html" <<'HTML'
<html><body><section id="roi"><h2>ROI and data-analysis plan</h2></section>
<section id="scope"><h2>Scope</h2><ul>
<li>When a rider books a seat, the system shall show it booked.</li>
<li>If payment fails, the system shall release the seat | within 10 s.</li>
<li>Not a criterion without the keyword.</li></ul></section>
<section id="ph2-notes"><h2>Ph2 notes &amp; risks</h2></section>
<section id="pr-order"><h2>PR order</h2><!-- PR-CARDS --></section></body></html>
HTML
  printf '# PR 1: Booking form\n\n## Tests\n- Book a seat; it shows booked.\n- Reload | still booked.\n' >"$D/prs/pr-01.md"
  printf -- '---\ntitle: Payments\n---\n# PR 2: ignored\n\n## Test plan\n| check | note |\n|---|---|\n| Fail the payment | ok |\n| Retry \\| twice | ok |\n' >"$D/prs/pr-02.md"
  printf '# PR 3: Cleanup\n\n## Summary\nNothing to test here.\n' >"$D/prs/pr-03.md"
  proof "$D/prs/pr-01.md" "$D/prs/pr-02.md" "$D/prs/pr-03.md"
}

test_write_packet_doc_md() {
  mkdoc
  python3 -I -B "$SD/write_packet.py" "$D" --slug harbor-booking --title "Harbor: ferry booking" >/dev/null || fail "write_packet failed"
  [ -f "$D/doc.md" ] || fail "doc.md not written"
  local sum; sum="$(sha256sum "$D/packet.json" | cut -d' ' -f1)"
  has -x -e "source-sha256: $sum" "$D/doc.md" || fail "source-sha256 is not packet.json's sha256"
  has -x -e 'id: harbor-booking-tdd' "$D/doc.md" || fail "id not <slug>-tdd"
  has -x -e 'generated: write_packet.py' "$D/doc.md" || fail "generated key missing"
  has -x -e 'title: "Harbor: ferry booking"' "$D/doc.md" || fail "title not JSON-quoted"
  [ "$(sed -n 1p "$D/doc.md")" = "---" ] && [ "$(sed -n 2p "$D/doc.md")" = "aw-doc: 1" ] || fail "front matter should open with aw-doc: 1"
  ! has -e '^repos:' "$D/doc.md" || fail "repos present without --repo"
  for n in 1 2 3; do has -e "^### Ph$n " "$D/doc.md" || fail "### Ph$n missing"; done
  ! has -e 'Ph0' "$D/doc.md" || fail "leading zero in a phase id"
  has -x -e '### Ph2 Payments' "$D/doc.md" || fail "card title should come from front matter"
  [ "$(grep -c '^- \*\*REQ-' "$D/doc.md")" = 2 ] || fail "expected 2 REQ items"
  [ "$(grep -c '^| TP-' "$D/doc.md")" = 7 ] || fail "expected 7 TP rows (4 from cards, 3 closing exit checks)"
  has -F -x -e '| TP-4 | Retry \| twice - ok | Ph2 |' "$D/doc.md" || fail "TP-4: an escaped pipe in a card table cell split the cell"
  has -F -x -e '## Section Ph2 notes & risks' "$D/doc.md" || fail "a section titled Ph2 ... must not define Ph2 (and entities unescaped)"
  has -F -x -e '| TP-3 | Fail the payment - ok | Ph2 |' "$D/doc.md" || fail "TP-3 row wrong (phase)"
  has -F -x -e '| TP-2 | Reload \| still booked. | Ph1 |' "$D/doc.md" || fail "TP-2 pipe not escaped"
  has -x -e '## Scope' "$D/doc.md" || fail "section heading missing"
  [ "$(grep -m1 '^## ' "$D/doc.md")" = '## ROI and data-analysis plan' ] || fail "the ROI plan should be the first section"
  [ "$(grep '^### Ph' "$D/doc.md" | tr '\n' '|')" = '### Ph1 Booking form|### Ph2 Payments|### Ph3 Cleanup|### Ph4 Performance sweep|### Ph5 Bug sweep|### Ph6 Post-ship perf & sprawl audit|' ] \
    || fail "phases should end with Ph4 Performance sweep then Ph5 Bug sweep, then Ph6 the audit"
  [ "$(grep -A2 '^### Ph4 Performance sweep' "$D/doc.md" | sed -n 3p | cut -c1-12)" = 'Exit check: ' ] || fail "the performance sweep has no exit check"
  [ "$(grep -A2 '^### Ph5 Bug sweep' "$D/doc.md" | sed -n 3p | cut -c1-12)" = 'Exit check: ' ] || fail "the bug sweep has no exit check"
  has -e '^\| TP-5 \| Performance sweep: every data or interactive surface .* \| Ph4 \|$' "$D/doc.md" || fail "TP-5 should verify the performance sweep"
  has -e '^\| TP-6 \| Bug sweep: every finding is an issue in the repo.s tracker.* \| Ph5 \|$' "$D/doc.md" || fail "TP-6 should verify the bug sweep"
  local sh="$DIR/../../skills/_shared/closing-sweeps.md" c sweeps
  sweeps="$(tr '\n' ' ' <"$sh")"
  for c in "$(sed -n '/^### Ph4/,/^### Ph5/p' "$D/doc.md" | grep '^Exit check: ')" "$(sed -n '/^### Ph5/,/^### Ph6/p' "$D/doc.md" | grep '^Exit check: ')" "$(sed -n '/^### Ph6/,/^## /p' "$D/doc.md" | grep '^Exit check: ')"; do
    grep -qF "**${c%%:*}:**${c#Exit check:}" <<< "$sweeps" || fail "exit check not word for word in closing-sweeps.md: $c"
  done
  local err; err="$(python3 -I -B "$SD/write_packet.py" "$D" --slug harbor-booking --title "Harbor: ferry booking" 2>&1 >/dev/null)"
  [ -z "$err" ] || fail "a TDD that opens with the ROI plan should not warn: $err"
  local Q="$TMP/singleq"; mkdir -p "$Q"
  echo "<html><body><section id='roi'><h2>ROI and data-analysis plan</h2></section><section class=x id='scope'><h2>Scope</h2></section></body></html>" >"$Q/tdd.html"
  err="$(python3 -I -B "$SD/write_packet.py" "$Q" --slug single-quotes --title T 2>&1 >/dev/null)" || fail "write_packet failed on single-quoted ids"
  [ -z "$err" ] || fail "id='roi' (single quotes) should count as the ROI plan: $err"
  [ "$(grep '^## ' "$Q/doc.md" | head -2 | tr '\n' '|')" = '## ROI and data-analysis plan|## Scope|' ] || fail "single-quoted section ids should be read"
  local before; before="$(cat "$D/doc.md")"
  python3 -I -B "$SD/write_packet.py" "$D" --slug harbor-booking --title "Harbor: ferry booking" >/dev/null
  [ "$before" = "$(cat "$D/doc.md")" ] || fail "rerun changed doc.md"
  echo "hand edit" >>"$D/doc.md"
  python3 -I -B "$SD/write_packet.py" "$D" --slug harbor-booking --title "Harbor: ferry booking" >/dev/null
  [ "$before" = "$(cat "$D/doc.md")" ] || fail "rerun did not overwrite a hand edit"
  python3 -I -B "$SD/write_packet.py" "$D" --slug harbor-booking --title "T" --repo acme/harbor-web >/dev/null
  has -x -e 'repos: \[acme/harbor-web\]' "$D/doc.md" || fail "--repo not written"
  python3 -I -B "$SD/write_packet.py" "$D" --slug "Harbor Booking!" --title "T" >/dev/null
  has -x -e 'id: harbor-booking-tdd' "$D/doc.md" || fail "slug 'Harbor Booking!' should give harbor-booking-tdd"
  python3 -I -B "$SD/write_packet.py" "$D" --slug "$(printf 'word-%.0s' $(seq 1 15))end" --title "T" >/dev/null
  local id; id="$(sed -n 's/^id: //p' "$D/doc.md")"
  [ "${#id}" -le 64 ] && [ "${id%-tdd}" != "$id" ] && [ "${id#*--}" = "$id" ] || fail "long slug: id '$id' should be <= 64 chars, end in -tdd, cut on a - boundary"
  local rc=0; rm -f "$D/packet.json"; python3 -I -B "$SD/write_packet.py" "$D" --slug "a!" --title "T" >/dev/null 2>&1 || rc=$?
  [ "$rc" -eq 1 ] || fail "a 1-char id should exit 1, got $rc"
  [ ! -e "$D/packet.json" ] || fail "a refused slug should write nothing"
  echo "PASS: test_write_packet_doc_md"
}

test_write_packet_sweeps_without_cards() {
  local E="$TMP/nocards" err; mkdir -p "$E"
  echo '<html><body><section id="scope"><h2>Scope</h2></section></body></html>' >"$E/tdd.html"
  err="$(python3 -I -B "$SD/write_packet.py" "$E" --slug no-cards --title "T" 2>&1 >/dev/null)" || fail "write_packet failed"
  case "$err" in *'not <section id="roi">'*) ;; *) fail "a TDD without the ROI plan first should warn, got: $err" ;; esac
  [ "$(grep '^### Ph' "$E/doc.md" | tr '\n' '|')" = '### Ph1 Performance sweep|### Ph2 Bug sweep|### Ph3 Post-ship perf & sprawl audit|' ] || fail "no cards: the closing phases should be Ph1 to Ph3"
  echo "PASS: test_write_packet_sweeps_without_cards"
}

test_write_packet_doc_md_schema() {
  local AJV="$DIR/../node_modules/ajv/dist/2020.js" SCHEMA="$DIR/../../schemas/library/design-doc.schema.json"
  if ! command -v node >/dev/null 2>&1 || [ ! -f "$AJV" ]; then
    echo "SKIP: test_write_packet_doc_md_schema (node or scripts/node_modules/ajv is missing)"; return 0
  fi
  python3 -c 'import yaml' 2>/dev/null || { echo "SKIP: test_write_packet_doc_md_schema (PyYAML is missing)"; return 0; }
  mkdoc
  python3 -I -B "$SD/write_packet.py" "$D" --slug harbor-booking --title "Harbor: ferry booking" --repo acme/harbor-web >/dev/null
  python3 -c '
import json, sys, yaml
t = open(sys.argv[1]).read().split("---\n")[1]
print(json.dumps(yaml.safe_load(t)))' "$D/doc.md" >"$TMP/fm.json" || fail "front matter is not YAML"
  node -e '
const Ajv = require(process.argv[1]).default || require(process.argv[1]);
const ajv = new Ajv({ strict: false, allErrors: true });
const schema = JSON.parse(require("fs").readFileSync(process.argv[2], "utf8"));
ajv.addSchema(schema);
const v = ajv.getSchema(schema.$id + "#/$defs/frontMatter");
const ok = v(JSON.parse(require("fs").readFileSync(process.argv[3], "utf8")));
if (!ok) { console.error(JSON.stringify(v.errors)); process.exit(1); }' "$AJV" "$SCHEMA" "$TMP/fm.json" || fail "front matter fails the design-doc schema"
  echo "PASS: test_write_packet_doc_md_schema"
}

test_storyboard_layout() {
  if ! node -e 'process.exit(Number(process.versions.node.split(".")[0]) >= 22 ? 0 : 1)' >/dev/null 2>&1; then
    echo "SKIP: test_storyboard_layout (node 22+ is needed to import the .ts)"; return 0
  fi
  cat >"$TMP/t.mjs" <<JS
import { parseMermaid, layout, scene } from "$TS";
const g = parseMermaid(\`flowchart TB
  subgraph old["Old model"]
    a["Orders table"] --> b["Totals"]
  end
  b -->|"backfill"| c(("Done"))
  c -.-> d[Unquoted label]
\`);
const size = layout(g);
const s = scene(g, 0, 0, [["Done", "blue"]], "TDD #model");
const st = parseMermaid("stateDiagram-v2\\n  [*] --> Off\\n  Off --> On: flip\\n  On: lights on");
let empty = "no error";
try { parseMermaid(""); } catch (e) { empty = e.message; }
console.log(JSON.stringify({ ids: [...g.nodes.keys()].join(","), labels: [...g.nodes.values()].map((n) => n.label).join("|"),
  groups: g.groups.size, edges: g.edges.length, dashed: g.edges.filter((e) => e.dashed).length, edgeLabel: g.edges[1].label,
  placed: size.w > 0 && size.h > 0, srcs: s.beats.map((b) => b.src), first: s.beats[0].say,
  states: [...st.nodes.values()].map((n) => n.label).join("|"), empty }));
JS
  local out; out="$(node "$TMP/t.mjs" 2>/dev/null)" || fail "node could not run the harness"
  python3 -I -B -c '
import json, sys
r = json.loads(sys.argv[1])
assert r["ids"] == "a,b,c,d", r
assert r["labels"] == "Orders table|Totals|Done|Unquoted label", r["labels"]
assert r["groups"] == 1 and r["edges"] == 3 and r["dashed"] == 1 and r["edgeLabel"] == "backfill", r
assert r["placed"] and r["srcs"] and all(x == "TDD #model" for x in r["srcs"]), r["srcs"]
assert r["first"] == "Old model.", r["first"]
assert r["states"] == "start|Off|lights on|end" or r["states"].startswith("start|Off|"), r["states"]
assert r["empty"] == "empty mermaid source", r["empty"]
' "$out" || fail "storyboard layout wrong: $out"
  echo "PASS: test_storyboard_layout"
}

test_write_packet_waves() {
  cp -R "$P" "$TMP/waves"
  printf -- '---\nneeds: 2\n---\n# PR 10: Switch readers\n\n## Summary\nReaders use the ledger. Rollback: flip the flag back.\n' >"$TMP/waves/prs/pr-10.md"
  proof "$TMP/waves/prs/pr-10.md"
  python3 -I -B "$SD/write_packet.py" "$TMP/waves" --slug demo --title "Demo" >/dev/null 2>&1 || fail "write_packet waves failed"
  python3 -I -B - "$TMP/waves/packet.json" <<'PY' || fail "packet.json cards wrong"
import json, sys
m = json.load(open(sys.argv[1]))
got = [(c["number"], c["wave"], c["needs"]) for c in m["cards"]]
assert got == [(2, 1, []), (10, 2, [2])], got
PY
  local rc=0 out=""
  printf -- '---\nneeds: 99\n---\n# PR 10: Switch readers\n' >"$TMP/waves/prs/pr-10.md"
  out="$(python3 -I -B "$SD/write_packet.py" "$TMP/waves" --slug demo --title "Demo" 2>&1)" || rc=$?
  [ "$rc" -ne 0 ] || fail "missing card in needs should fail"
  has -F -e '99' <<<"$out" || fail "error should name 99: $out"
  printf -- '---\nneeds: 10\n---\n# PR 2: Add the ledger\n' >"$TMP/waves/prs/pr-2.md"
  printf -- '---\nneeds: 2\n---\n# PR 10: Switch readers\n' >"$TMP/waves/prs/pr-10.md"
  rc=0
  python3 -I -B "$SD/write_packet.py" "$TMP/waves" --slug demo --title "Demo" >/dev/null 2>&1 || rc=$?
  [ "$rc" -ne 0 ] || fail "cycle in needs should fail"

  # empty needs above another key: exit 0, needs [] and wave 1
  rm -rf "$TMP/waves_empty" && cp -R "$P" "$TMP/waves_empty"
  printf -- '---\nneeds:\nrollback: flip\n---\n# PR 10: Switch readers\n\n## Summary\nFixes issue #5 in the reader.\n' >"$TMP/waves_empty/prs/pr-10.md"
  proof "$TMP/waves_empty/prs/pr-10.md"
  python3 -I -B "$SD/write_packet.py" "$TMP/waves_empty" --slug demo --title "Demo" >/dev/null 2>&1 || fail "empty needs failed"
  python3 -I -B - "$TMP/waves_empty/packet.json" <<'PY' || fail "empty needs / #5 summary wrong"
import json, sys
m = json.load(open(sys.argv[1]))
c10 = [c for c in m["cards"] if c["number"] == 10][0]
assert c10["needs"] == [] and c10["wave"] == 1, c10
assert c10["change"] == "Fixes issue #5 in the reader.", c10
PY

  # needs: #2 in pr-10.md: needs [2] and wave 2
  rm -rf "$TMP/waves_hash" && cp -R "$P" "$TMP/waves_hash"
  printf -- '---\nneeds: #2\n---\n# PR 10: Switch readers\n' >"$TMP/waves_hash/prs/pr-10.md"
  proof "$TMP/waves_hash/prs/pr-10.md"
  python3 -I -B "$SD/write_packet.py" "$TMP/waves_hash" --slug demo --title "Demo" >/dev/null 2>&1 || fail "needs #2 failed"
  python3 -I -B - "$TMP/waves_hash/packet.json" <<'PY' || fail "needs #2 packet.json wrong"
import json, sys
m = json.load(open(sys.argv[1]))
c10 = [c for c in m["cards"] if c["number"] == 10][0]
assert c10["needs"] == [2] and c10["wave"] == 2, c10
PY

  # needs: PR 2 -> exit not 0, message holds pr-10.md, no Traceback
  rm -rf "$TMP/waves_bad" && cp -R "$P" "$TMP/waves_bad"
  printf -- '---\nneeds: PR 2\n---\n# PR 10: Switch readers\n' >"$TMP/waves_bad/prs/pr-10.md"
  rc=0; out="$(python3 -I -B "$SD/write_packet.py" "$TMP/waves_bad" --slug demo --title "Demo" 2>&1)" || rc=$?
  [ "$rc" -ne 0 ] || fail "needs: PR 2 should fail"
  has -F -e 'pr-10.md' <<<"$out" || fail "error should name pr-10.md: $out"
  ! has -F -e 'Traceback' <<<"$out" || fail "error should not have Traceback: $out"

  # needs: with YAML list -> exit not 0, message holds pr-10.md, no Traceback
  rm -rf "$TMP/waves_list" && cp -R "$P" "$TMP/waves_list"
  printf -- '---\nneeds:\n  - 2\n---\n# PR 10: Switch readers\n' >"$TMP/waves_list/prs/pr-10.md"
  rc=0; out="$(python3 -I -B "$SD/write_packet.py" "$TMP/waves_list" --slug demo --title "Demo" 2>&1)" || rc=$?
  [ "$rc" -ne 0 ] || fail "needs YAML list should fail"
  has -F -e 'pr-10.md' <<<"$out" || fail "error should name pr-10.md: $out"
  ! has -F -e 'Traceback' <<<"$out" || fail "error should not have Traceback: $out"

  local bad_fm
  for bad_fm in \
    $'needs:\n- 2' \
    $'needs:\n\n  - 2' \
    $'needs:\n# why\n  - 2' \
    $'needs:\n  2' \
    $'needs: [\n  2\n]' \
    $'Needs: 2' \
    $'needs : 2' \
    $'needs: 2,\n  2' \
    $'needs: [2,\n 2]'
  do
    rm -rf "$TMP/waves_case" && cp -R "$P" "$TMP/waves_case"
    printf -- '---\n%s\n---\n# PR 10: Switch readers\n' "$bad_fm" >"$TMP/waves_case/prs/pr-10.md"
    rc=0; out="$(python3 -I -B "$SD/write_packet.py" "$TMP/waves_case" --slug demo --title "Demo" 2>&1)" || rc=$?
    [ "$rc" -ne 0 ] || fail "bad needs ($bad_fm) should fail"
    has -F -e 'pr-10.md' <<<"$out" || fail "error for ($bad_fm) should name pr-10.md: $out"
    ! has -F -e 'Traceback' <<<"$out" || fail "error for ($bad_fm) should not have Traceback: $out"
  done

  rm -rf "$TMP/waves_dup" && cp -R "$P" "$TMP/waves_dup"
  printf -- '---\nneeds: 2, 2\n---\n# PR 10: Switch readers\n' >"$TMP/waves_dup/prs/pr-10.md"
  proof "$TMP/waves_dup/prs/pr-10.md"
  python3 -I -B "$SD/write_packet.py" "$TMP/waves_dup" --slug demo --title "Demo" >/dev/null || fail "needs: 2, 2 should succeed"
  python3 -I -B - "$TMP/waves_dup/packet.json" <<'PY' || fail "needs: 2, 2 should deduplicate to [2]"
import json, sys
p = json.load(open(sys.argv[1]))
c10 = [c for c in p["cards"] if c["number"] == 10][0]
assert c10["needs"] == [2], c10
PY

  echo "PASS: test_write_packet_waves"
}

test_packet_cards() {
  mkdir -p "$TMP/bin" "$TMP/cards-packet"
  cat >"$TMP/bin/sindri" <<EOF
#!/usr/bin/env bash
printf '%s\n' "\$*" >>"$TMP/calls"
printf '{"card":{"id":"crd_1"},"changed":true}\n'
EOF
  chmod +x "$TMP/bin/sindri"

  cat >"$TMP/cards-packet/packet.json" <<'JSON'
{
  "slug": "demo",
  "cards": [
    {"pr": "prs/pr-02.md", "number": 2, "title": "Switch readers", "change": "Use ledger", "needs": [1], "wave": 2},
    {"pr": "prs/pr-01.md", "number": 1, "title": "Add ledger", "change": "Create table", "needs": [], "wave": 1}
  ]
}
JSON

  : >"$TMP/calls"
  PATH="$TMP/bin:$PATH" python3 -I -B "$SD/packet_cards.py" "$TMP/cards-packet" --board brd_1 >/dev/null || fail "packet_cards failed"
  local first
  first="$(head -n 1 "$TMP/calls")"
  has -F -e 'PR 1: Add ledger' <<<"$first" || fail "first call should add PR 1: $first"
  has -F -e '--local-key demo-pr-1' <<<"$first" || fail "first call should pass --local-key demo-pr-1: $first"
  grep -q -- '--labels wave 1' "$TMP/calls" || fail "details call should carry --labels wave 1"
  has -F -e 'Needs first: PR 1' <<<"$(cat "$TMP/calls")" || fail "calls should hold Needs first: PR 1"
  has -F -e 'Create table' <<<"$(cat "$TMP/calls")" || fail "calls should hold Create table"
  has -F -e 'Plan: ' <<<"$(cat "$TMP/calls")" || fail "calls should hold Plan: "

  # c) tab in title is collapsed to space
  cat >"$TMP/cards-packet/packet.json" <<'JSON'
{
  "slug": "demo",
  "cards": [
    {"pr": "prs/pr-01.md", "number": 1, "title": "Switch\treaders", "change": "Create table", "needs": [], "wave": 1}
  ]
}
JSON
  : >"$TMP/calls"
  PATH="$TMP/bin:$PATH" python3 -I -B "$SD/packet_cards.py" "$TMP/cards-packet" --board brd_1 >/dev/null || fail "packet_cards tab title failed"
  ! grep -q $'\t' "$TMP/calls" || fail "title passed to sindri should not contain tab"

  # b) existing card with wrong wave label warns, matching wave label does not
  cat >"$TMP/bin/sindri" <<EOF
#!/usr/bin/env bash
printf '%s\n' "\$*" >>"$TMP/calls"
printf '{"card":{"id":"crd_1","notes":"mine","labels":"wave 9"},"changed":false}\n'
EOF
  chmod +x "$TMP/bin/sindri"
  : >"$TMP/calls"
  local err
  err="$(PATH="$TMP/bin:$PATH" python3 -I -B "$SD/packet_cards.py" "$TMP/cards-packet" --board brd_1 2>&1 >/dev/null)" || fail "packet_cards with notes failed"
  if grep -q 'board card details' "$TMP/calls"; then
    fail "card with notes should not trigger details call"
  fi
  has -F -e 'warning: PR 1:' <<<"$err" || fail "should warn on wave mismatch: $err"
  has -F -e 'wave 9' <<<"$err" || fail "warning should mention wave 9: $err"

  cat >"$TMP/bin/sindri" <<EOF
#!/usr/bin/env bash
printf '%s\n' "\$*" >>"$TMP/calls"
printf '{"card":{"id":"crd_1","notes":"mine","labels":"wave 1, urgent"},"changed":false}\n'
EOF
  chmod +x "$TMP/bin/sindri"
  err="$(PATH="$TMP/bin:$PATH" python3 -I -B "$SD/packet_cards.py" "$TMP/cards-packet" --board brd_1 2>&1 >/dev/null)" || fail "packet_cards matching wave failed"
  ! has -F -e 'warning: PR 1:' <<<"$err" || fail "matching wave label should not warn: $err"

  # d) empty cards list
  mkdir -p "$TMP/empty-packet"
  printf '{"slug":"empty","cards":[]}\n' >"$TMP/empty-packet/packet.json"
  local out
  out="$(PATH="$TMP/bin:$PATH" python3 -I -B "$SD/packet_cards.py" "$TMP/empty-packet" --board brd_1)" || fail "empty cards should exit 0"
  has -F -e 'the packet has no pull requests' <<<"$out" || fail "empty cards should say no pull requests: $out"

  # e) no sindri on PATH
  mkdir -p "$TMP/empty-bin"
  local py rc
  py="$(command -v python3)"
  rc=0; err="$(PATH="$TMP/empty-bin" "$py" -I -B "$SD/packet_cards.py" "$TMP/cards-packet" --board brd_1 2>&1)" || rc=$?
  [ "$rc" -eq 1 ] || fail "missing sindri should exit 1, got $rc"
  has -F -e 'not installed' <<<"$err" || fail "missing sindri should say not installed: $err"
  ! has -F -e 'Traceback' <<<"$err" || fail "missing sindri should not print Traceback: $err"

  # f) sindri timeout
  cat >"$TMP/bin/sindri" <<'EOF'
#!/usr/bin/env bash
exec sleep 5
EOF
  chmod +x "$TMP/bin/sindri"
  rc=0; err="$(PATH="$TMP/bin:$PATH" python3 -I -B -c 'import sys; sys.path.insert(0, sys.argv.pop(1)); import packet_cards as p; p.SINDRI_TIMEOUT_S = 1; sys.exit(p.main())' "$SD" "$TMP/cards-packet" --board brd_1 2>&1)" || rc=$?
  [ "$rc" -eq 1 ] || fail "timeout should exit 1, got $rc"
  has -F -e 'did not answer' <<<"$err" || fail "timeout should say did not answer: $err"
  ! has -F -e 'Traceback' <<<"$err" || fail "timeout should not print Traceback: $err"

  echo "PASS: test_packet_cards"
}

test_write_packet_proof_criteria() {
  local C="$TMP/proofpkt"; mkdir -p "$C/prs"
  echo '<html><body><section id="roi"><h2>ROI</h2></section></body></html>' >"$C/tdd.html"
  printf 'Goal: Prove it\n' >"$C/status.md"
  cat >"$C/prs/pr-01.md" <<'MD'
---
deps:
writes: src/a.cs
size: S
---
# PR 1: Numbers

## Proof of Completion
### Objective
- cold start: 900 ms -> 300 ms (check: `bench cold`)
- errors shown: 3 → 0
- The ledger keeps every row.
- `touch PWNED`
### Subjective
- Spacing looks right
MD
  cat >"$C/prs/pr-02.md" <<'MD'
---
deps: 1
writes: src/b.cs
size: S
---
# PR 2: Labelled

## Proof of Completion
- **Objective before -> after metric 1 (cost):** tokens for `a -> b` runs: `> 0` -> `0` tokens.
- **Objective before -> after metric 2 (speed):** the fold (`65 KB -> 9 KB`): `< 20 ms` p95.
- **Deterministic check command:** `dotnet test --filter Fold`
- **Subjective sign-off:** `false` (pure domain).
MD
  ( cd "$C" && python3 -I -B "$SD/write_packet.py" "$C" --slug proofs --title Proofs >/dev/null ) || fail "write_packet proof criteria failed"
  [ ! -e "$C/PWNED" ] || fail "a check hint must never run"
  python3 -I -B - "$C" <<'PY' || fail "proof criteria wrong"
import json, os, sys
root = sys.argv[1]
def load(*p): return json.load(open(os.path.join(root, *p)))
def c(metric, baseline, target, kind="objective", hint=None):
    d = {"metric": metric, "baseline": baseline, "target": target, "kind": kind}
    if hint: d["displayCheckHint"] = hint
    return d
def inv(text, **kw): return c(text, "not proven", "holds at HEAD", **kw)
one = [c("cold start", "900 ms", "300 ms", hint="bench cold"), c("errors shown", "3", "0"),
       inv("The ledger keeps every row."), inv("`touch PWNED`", hint="touch PWNED"),
       inv("Spacing looks right", kind="subjective")]
two = [c("tokens for `a -> b` runs", "`> 0`", "`0` tokens.", hint="dotnet test --filter Fold"),
       inv("the fold (`65 KB -> 9 KB`): `< 20 ms` p95.", hint="dotnet test --filter Fold")]
cards = load("packet.json")["cards"]
assert cards[0]["proof_criteria"] == one, cards[0]["proof_criteria"]
assert cards[1]["proof_criteria"] == two, cards[1]["proof_criteria"]
assert load("plan", "mission.json")["proofCriteria"][:-3] == one + two
assert [(c["audit"], c["kind"]) for c in load("plan", "mission.json")["proofCriteria"][-3:]] == [("liveDelivery", "objective"), ("sprawl", "objective"), ("performance", "objective")]
proof = {t["id"]: t["proofOfCompletion"] for t in load("plan", "tasks.json")["tasks"]}
assert proof["S1"]["objective"] == ["cold start: 900 ms -> 300 ms (check: `bench cold`)", "errors shown: 3 → 0", "The ledger keeps every row.", "`touch PWNED`"], proof["S1"]
assert proof["S1"]["subjective"] == ["Spacing looks right"], proof["S1"]
assert len(proof["S2"]["objective"]) == 2 and "subjective" not in proof["S2"], proof["S2"]
doc = open(os.path.join(root, "doc.md"), encoding="utf-8").read()
ph1 = doc.split("### Ph1 ")[1].split("### Ph2 ")[0]
assert "\nProof: cold start: 900 ms -> 300 ms\n" in ph1, ph1
assert "\nProof (subjective): Spacing looks right: not proven -> holds at HEAD\n" in ph1, ph1
assert "Proof: tokens for `a -> b` runs: `> 0` -> `0` tokens.\n" in doc.split("### Ph2 ")[1]
PY

  # lint_mission.py and the schema refuse a mission.json without an objective criterion
  local AJV="$DIR/../node_modules/ajv/dist/2020.js" bad rc out
  cp "$C/plan/mission.json" "$TMP/mission.good.json"
  for bad in 'del m["proofCriteria"]' 'm["proofCriteria"] = []' 'm["proofCriteria"] = [x for x in m["proofCriteria"] if x["kind"] == "subjective"]' \
    'm["proofCriteria"][0]["metric"] = "  "' 'm["proofCriteria"][0]["display_check_hint"] = "x"' 'm["proofCriteria"][0]["kind"] = "maybe"' \
    'm["proofCriteria"].pop()' 'm["proofCriteria"][-1]["kind"] = "subjective"' 'm["proofCriteria"][-1]["audit"] = "speed"' 'm["proofCriteria"] = m["proofCriteria"][-3:]'; do
    python3 -I -B -c 'import json,sys; m=json.load(open(sys.argv[1])); exec(sys.argv[3]); json.dump(m, open(sys.argv[2],"w"))' \
      "$TMP/mission.good.json" "$C/plan/mission.json" "$bad"
    rc=0; out="$(python3 -I -B "$SD/lint_mission.py" "$C" 2>&1)" || rc=$?
    [ "$rc" -eq 1 ] && has -F -e 'MISSION-PROOF-00' <<<"$out" || fail "lint_mission should refuse ($bad): $out"
    if command -v node >/dev/null 2>&1 && [ -f "$AJV" ]; then
      rc=0; node -e '
const fs = require("fs");
const Ajv = require(process.argv[1]).default || require(process.argv[1]);
const v = new Ajv({ strict: false }).compile(JSON.parse(fs.readFileSync(process.argv[2], "utf8")));
process.exit(v(JSON.parse(fs.readFileSync(process.argv[3], "utf8"))) ? 0 : 1);' "$AJV" "$DIR/../../schemas/packets/mission.schema.json" "$C/plan/mission.json" 2>/dev/null || rc=$?
      [ "$rc" -eq 1 ] || fail "mission.schema.json should refuse ($bad), got $rc"
    fi
  done
  echo "PASS: test_write_packet_proof_criteria"
}

test_write_packet_proof_refusals() {
  local R="$TMP/noobjective" rc=0 out; mkdir -p "$R/prs" "$R/plan"
  echo '<html><body><section id="roi"><h2>ROI</h2></section></body></html>' >"$R/tdd.html"
  echo keep >"$R/plan/tasks.json"
  printf '# PR 1: None\n\n## Summary\nNo proof.\n' >"$R/prs/pr-01.md"
  printf '# PR 2: Taste\n\n## Proof of Completion\n### Objective\n- none\n### Subjective\n- Looks nice\n' >"$R/prs/pr-02.md"
  printf '# PR 3: Fine\n' >"$R/prs/pr-03.md"; proof "$R/prs/pr-03.md"
  out="$(python3 -I -B "$SD/write_packet.py" "$R" --slug refuse --title T 2>&1)" || rc=$?
  [ "$rc" -ne 0 ] || fail "cards without an objective criterion should be refused"
  has -F -e 'prs/pr-01.md' <<<"$out" && has -F -e 'prs/pr-02.md' <<<"$out" || fail "should name both offending cards: $out"
  ! has -F -e 'prs/pr-03.md' <<<"$out" || fail "should not name the good card: $out"
  has -F -e '<metric>: <baseline> -> <target>' <<<"$out" || fail "should say how to fix it: $out"
  [ ! -e "$R/packet.json" ] && [ ! -e "$R/doc.md" ] && [ "$(cat "$R/plan/tasks.json")" = keep ] && [ "$(ls "$R/plan")" = tasks.json ] \
    || fail "a refusal must write nothing"
  echo "PASS: test_write_packet_proof_refusals"
}

test_packet_cards_proof_and_sweeps() {
  local K="$TMP/sweep-packet" B="$TMP/sweep-bin" log="$TMP/sweep-calls" out
  mkdir -p "$K" "$B"
  # One log line per call: newlines inside an argument are logged as \n.
  cat >"$B/sindri" <<EOF
#!/usr/bin/env bash
printf '%s\0' "\$*" | tr '\n\0' '~\n' >>"$log"
printf '{"card":{"id":"crd_1"},"changed":true}\n'
EOF
  chmod +x "$B/sindri"
  python3 -I -B - "$K/packet.json" <<'PY'
import json, sys
obj = lambda m, b="1", t="2", k="objective": {"metric": m, "baseline": b, "target": t, "kind": k}
json.dump({"slug": "demo", "cards": [
    {"pr": "prs/pr-01.md", "number": 1, "title": "A", "change": "Create table", "needs": [], "wave": 1,
     "proof_criteria": [obj("rows kept"), obj("taste", k="subjective"), obj("long " + "x" * 2000)]},
    {"pr": "prs/pr-02.md", "number": 2, "title": "B", "change": "y" * 9000, "needs": [1], "wave": 2,
     "proof_criteria": [obj("reads")]},
]}, open(sys.argv[1], "w"))
PY
  : >"$log"
  out="$(PATH="$B:$PATH" python3 -I -B "$SD/packet_cards.py" "$K" --board brd_1)" || fail "packet_cards failed"
  has -F -e 'Needs nothing~Proof: rows kept: 1 -> 2~Proof: long xxx' "$log" || fail "notes should hold the Proof lines after Needs"
  ! has -F -e 'Proof: taste' "$log" || fail "subjective criteria are not Proof lines"
  [ "$(grep -o 'Proof: long x*' "$log" | tr -d '\n' | wc -c)" -lt 400 ] || fail "a long Proof line should be cut"
  [ "$(grep -c 'Plan: [^~]*pr-0[12].md~Packet: ' "$log")" = 2 ] || fail "Plan: and Packet: must survive the 8000 cut"
  ! has -F -e 'Sweep --' "$log" || fail "no sweep cards without --with-sweeps"
  has -F -e '--title Post-Ship Perf & Sprawl Audit --local-key demo-post-ship-perf-sprawl-audit' "$log" || fail "the audit card comes without a flag"
  has -F -e "unit tests don't count" "$log" || fail "the audit card should carry its exit check"
  ! has -F -e 'definition apply' <<<"$out" || fail "no board.yaml, no apply line: $out"

  mkdir -p "$K/board"; printf '# board\nid: "ferry-board"\ncolumns: []\n' >"$K/board/board.yaml"
  : >"$log"
  out="$(PATH="$B:$PATH" python3 -I -B "$SD/packet_cards.py" "$K" --board brd_1 --column Todo --with-sweeps)" || fail "--with-sweeps failed"
  has -F -e 'sindri board definition apply ferry-board --board brd_1' <<<"$out" || fail "board.yaml should print the apply command: $out"
  has -F -e 'works once shared boards are built' <<<"$out" || fail "the apply line should say it is not built yet: $out"
  ! has -F -e 'definition apply' "$log" || fail "the apply command must only be printed"
  has -F -e '--title Performance Sweep --local-key demo-performance-sweep --column Todo' "$log" || fail "performance sweep card"
  has -F -e '--title Bug Sweep --local-key demo-bug-sweep --column Todo' "$log" || fail "bug sweep card"
  [ "$(grep -c -e '--title' "$log")" = 5 ] && [ "$(grep -n -e '--title PR 2' "$log" | cut -d: -f1)" -lt "$(grep -n -e '--title Performance Sweep' "$log" | cut -d: -f1)" ] \
    || fail "the sweeps come after the PR cards"
  [ "$(grep -c -e '--labels wave 3 --notes Needs first: PR 1, PR 2' "$log")" = 3 ] || fail "closing cards are wave 3 and need every PR"
  has -F -e 'Exit check: every data or interactive surface' "$log" && has -F -e 'Exit check: every finding is an issue' "$log" || fail "sweep notes should carry the exit checks"
  echo "PASS: test_packet_cards_proof_and_sweeps"
}

test_write_packet_mission_stages() {
  local M="$TMP/mission3"
  mkdir -p "$M/prs"
  cat >"$M/tdd.html" <<'HTML'
<html><body>
<section id="roi"><h2>ROI and data-analysis plan</h2></section>
<section id="scope"><h2>Scope</h2><ul><li>When approved, the system shall start wave 1 stages.</li></ul></section>
</body></html>
HTML
  cat >"$M/status.md" <<'MD'
# Status

Goal: Build three-stage mission plan

## Decisions
| Id | Decision |
|---|---|
| D1 | Only the last 12 months are shown. |
| D2 | Merges wait for green CI. |
MD
  cat >"$M/prs/pr-01.md" <<'MD'
---
milestone: "M1 · Model"
deps:
writes: src/a.cs, new: src/new_a.cs
size: S
merge_suggest: me
---
# PR 1: Add model

## Summary
Adds the model. Rollback: revert.

## Tests
- Model stores entries.

## Proof of Completion
### Objective
- `heavy --light dotnet test --project tests/Aw.Sindri.Tests` passes
MD
  cat >"$M/prs/pr-02.md" <<'MD'
---
milestone: "M2 · Service"
deps: 1
writes:
  - src/b.cs
size: S
merge_suggest: auto
---
# PR 2: Read service

## Summary
Adds the read service. Rollback: revert.

## Tests
- Service reads entries.

## Proof of Completion
### Objective
- `heavy --light dotnet test --project tests/Aw.Sindri.Tests` passes
MD
  cat >"$M/prs/pr-03.md" <<'MD'
---
milestone: "M2 · UI"
deps: 1
writes: src/c.cs
size: M
---
# PR 3: View panel

## Summary
Shows the panel. Rollback: hide panel.

## Tests
- Panel renders rows.

## Proof of Completion
### Objective
- `verification/<run-id>/pack.json` at HEAD has verdict PASS
### Subjective
- HIG spacing polish on macOS overlay
MD

  python3 -I -B "$SD/write_packet.py" "$M" --slug three-stages --title "Three stages" >/dev/null || fail "write_packet mission stages failed"
  [ -f "$M/plan/tasks.json" ] && [ -f "$M/plan/mission.json" ] && [ -f "$M/plan/decisions.json" ] || fail "plan/*.json files not generated"

  python3 -I -B - "$M" <<'PY' || fail "mission plan JSON content wrong"
import json, os, sys
root = sys.argv[1]
pkt = json.load(open(os.path.join(root, "packet.json")))
assert pkt["tasks"] == "plan/tasks.json", pkt
assert pkt["mission"] == "plan/mission.json", pkt
assert pkt["decisions"] == "plan/decisions.json", pkt

tasks = json.load(open(os.path.join(root, "plan/tasks.json")))
assert tasks["schemaVersion"] == 1
assert [w["id"] for w in tasks["workstreams"]] == ["W1", "W2", "W3"], tasks["workstreams"]
by_id = {t["id"]: t for t in tasks["tasks"]}
assert list(by_id.keys()) == ["S1", "S2", "S3"], by_id
assert by_id["S1"]["deps"] == [] and by_id["S2"]["deps"] == ["S1"] and by_id["S3"]["deps"] == ["S1"]
assert by_id["S1"]["writeScope"] == ["src/a.cs", "new: src/new_a.cs"]
assert by_id["S2"]["writeScope"] == ["src/b.cs"]
assert by_id["S1"]["readSeeds"] == [] and by_id["S1"]["budget"] == {}
assert by_id["S1"]["acceptance"] == [{"id": "S1.A1", "text": "Model stores entries.", "evidence": ["test"]}]
assert "merge_suggest" not in by_id["S2"] and "mergeSuggest" not in by_id["S2"]
assert len(by_id["S1"]["proofOfCompletion"]["objective"]) == 1
assert "subjective" not in by_id["S1"]["proofOfCompletion"]
assert len(by_id["S3"]["proofOfCompletion"]["subjective"]) == 1

mission = json.load(open(os.path.join(root, "plan/mission.json")))
assert mission["schemaVersion"] == 1
assert mission["goal"] == "Build three-stage mission plan", mission
assert mission["cards"] == {"S1": "prs/pr-01.md", "S2": "prs/pr-02.md", "S3": "prs/pr-03.md"}
assert mission["mergeSuggest"] == {"S1": "me", "S2": "auto", "S3": "me"}

decisions = json.load(open(os.path.join(root, "plan/decisions.json")))
assert decisions == {
    "schemaVersion": 1,
    "decisions": [
        {"id": "D1", "text": "Only the last 12 months are shown."},
        {"id": "D2", "text": "Merges wait for green CI."},
    ],
}, decisions
PY

  local lint_out
  lint_out="$(python3 -I -B "$SD/lint_mission.py" "$M" --print-stages)" || fail "lint_mission failed on valid packet"
  has -F -e 'wave 1  S1' <<<"$lint_out" || fail "lint_mission --print-stages missing wave 1 S1: $lint_out"
  has -F -e 'wave 2  S2' <<<"$lint_out" || fail "lint_mission --print-stages missing wave 2 S2: $lint_out"
  has -F -e 'wave 2  S3' <<<"$lint_out" || fail "lint_mission --print-stages missing wave 2 S3: $lint_out"

  local AJV="$DIR/../node_modules/ajv/dist/2020.js"
  if command -v node >/dev/null 2>&1 && [ -f "$AJV" ]; then
    node -e '
const fs = require("fs");
const Ajv = require(process.argv[1]).default || require(process.argv[1]);
const ajv = new Ajv({ strict: false, allErrors: true });
for (const [schemaPath, dataPath] of [
  [process.argv[2], process.argv[5]],
  [process.argv[3], process.argv[6]],
  [process.argv[4], process.argv[7]],
]) {
  const v = ajv.compile(JSON.parse(fs.readFileSync(schemaPath, "utf8")));
  const ok = v(JSON.parse(fs.readFileSync(dataPath, "utf8")));
  if (!ok) { console.error(dataPath, JSON.stringify(v.errors)); process.exit(1); }
}' "$AJV" \
      "$DIR/../../schemas/packets/tasks.schema.json" \
      "$DIR/../../schemas/packets/mission.schema.json" \
      "$DIR/../../schemas/packets/mission-decisions.schema.json" \
      "$M/plan/tasks.json" "$M/plan/mission.json" "$M/plan/decisions.json" \
      || fail "generated plan/*.json failed JSON Schema validation"
  fi
  echo "PASS: test_write_packet_mission_stages"
}

test_write_packet_mission_refusals() {
  local rc=0 out=""

  # 1. Old design without mission stage fields (including legacy size: M) still builds and writes no plan/tasks.json
  local OLD="$TMP/old_design"
  mkdir -p "$OLD/prs"
  echo '<html><body><section id="roi"><h2>ROI</h2></section></body></html>' >"$OLD/tdd.html"
  printf -- '---\nsize: M\n---\n# PR 1: Legacy card\n\n## Summary\nNo mission stage fields.\n' >"$OLD/prs/pr-01.md"
  proof "$OLD/prs/pr-01.md"
  python3 -I -B "$SD/write_packet.py" "$OLD" --slug old-design --title "Old" >/dev/null || fail "old design with legacy size should build"
  [ ! -e "$OLD/plan/tasks.json" ] || fail "old design must not write plan/tasks.json"

  # 1b. Committed convergence packets (which carry legacy size:) still build with exit 0 and no plan/tasks.json
  local conv_dir
  for conv_dir in "$DIR/../../docs/sindri/convergence"/*; do
    [ -f "$conv_dir/tdd.html" ] || continue
    local copy="$TMP/conv_$(basename "$conv_dir")"
    cp -R "$conv_dir" "$copy"
    # These packets predate proof criteria; give the copies one per card.
    local card
    for card in "$copy"/prs/pr-*.md; do [ ! -f "$card" ] || proof "$card"; done
    python3 -I -B "$SD/write_packet.py" "$copy" --slug "$(basename "$conv_dir")" --title "$(basename "$conv_dir")" >/dev/null 2>&1 \
      || fail "committed convergence packet $(basename "$conv_dir") regressed under write_packet.py"
    [ ! -e "$copy/plan/tasks.json" ] || fail "legacy convergence packet $(basename "$conv_dir") must not write plan/tasks.json"
  done

  # 1c. deps: none, bold **D1:** decisions, and stale plan/ cleanup on legacy rerun
  local STALE="$TMP/stale_plan"
  mkdir -p "$STALE/prs"
  echo '<html><body><section id="roi"><h2>ROI</h2></section></body></html>' >"$STALE/tdd.html"
  printf '# Status\n\n- **D1:** Keep it deterministic.\n' >"$STALE/status.md"
  printf -- '---\ndeps: none\nwrites: src/a.cs\nsize: S\n---\n# PR 1: Base\n\n## Proof of Completion\n### Objective\n- `dotnet test` passes\n' >"$STALE/prs/pr-01.md"
  python3 -I -B "$SD/write_packet.py" "$STALE" --slug stale-demo --title "Stale demo" >/dev/null || fail "deps: none should succeed"
  python3 -I -B - "$STALE/plan/decisions.json" <<'PY' || fail "bold **D1:** leaked asterisks"
import json, sys
d = json.load(open(sys.argv[1]))
assert d["decisions"] == [{"id": "D1", "text": "Keep it deterministic."}], d
PY
  printf '# PR 1: Legacy again\n\n## Summary\nRemoved mission keys.\n' >"$STALE/prs/pr-01.md"
  proof "$STALE/prs/pr-01.md"
  python3 -I -B "$SD/write_packet.py" "$STALE" --slug stale-demo --title "Stale demo" >/dev/null || fail "legacy rerun failed"
  [ ! -e "$STALE/plan/tasks.json" ] && [ ! -e "$STALE/plan/mission.json" ] && [ ! -e "$STALE/plan/decisions.json" ] \
    || fail "stale plan/*.json files were left behind after switching back to legacy cards"

  # 1d. Blank goal and >64 KiB card are refused before writing plan/*.json
  local BADMETA="$TMP/bad_meta"
  mkdir -p "$BADMETA/prs"
  echo '<html><body><section id="roi"><h2>ROI</h2></section></body></html>' >"$BADMETA/tdd.html"
  printf -- '---\ndeps:\nwrites: src/a.cs\nsize: S\n---\n# PR 1: Base\n\n## Proof of Completion\n### Objective\n- `dotnet test` passes\n' >"$BADMETA/prs/pr-01.md"
  rc=0; out="$(python3 -I -B "$SD/write_packet.py" "$BADMETA" --slug bad-meta --title "   " 2>&1)" || rc=$?
  [ "$rc" -ne 0 ] && has -F -e 'goal' <<<"$out" || fail "blank goal should fail: $out"
  [ ! -e "$BADMETA/plan/mission.json" ] || fail "blank goal must not write plan/mission.json"

  # 1e. lint_mission.py --print-stages refuses missing required keys (e.g. title) without crashing
  local NOTITLE="$TMP/no_title"
  mkdir -p "$NOTITLE/plan"
  cat >"$NOTITLE/plan/tasks.json" <<'JSON'
{"schemaVersion":1,"workstreams":[{"id":"W1","title":"Core"}],"tasks":[{"id":"S1","workstream":"W1","deps":[],"size":"S","writeScope":["src/a.cs"],"readSeeds":[],"acceptance":[],"budget":{},"proofOfCompletion":{"objective":["dotnet test"]}}]}
JSON
  rc=0; out="$(python3 -I -B "$SD/lint_mission.py" "$NOTITLE/plan/tasks.json" --print-stages 2>&1)" || rc=$?
  [ "$rc" -eq 1 ] && ! has -F -e 'Traceback' <<<"$out" && has -F -e 'title' <<<"$out" || fail "missing title should exit 1 without Traceback: $out"

  # 1f. >64 KiB card, colon in new: path, symlink escape, and unhashable JSON values are refused cleanly
  local BIGCARD="$TMP/big_card"
  mkdir -p "$BIGCARD/prs"
  echo '<html><body><section id="roi"><h2>ROI</h2></section></body></html>' >"$BIGCARD/tdd.html"
  python3 -I -B -c '
import sys
head = "---\ndeps:\nwrites: src/a.cs\nsize: S\n---\n# PR 1: Big\n\n## Proof of Completion\n### Objective\n- `dotnet test` passes\n\n"
open(sys.argv[1], "w", encoding="utf-8").write(head + ("x" * 70000) + "\n")
' "$BIGCARD/prs/pr-01.md"
  rc=0; out="$(python3 -I -B "$SD/write_packet.py" "$BIGCARD" --slug big-card --title "Big card" 2>&1)" || rc=$?
  [ "$rc" -ne 0 ] && has -F -e '64 KiB' <<<"$out" || fail ">64 KiB card should fail: $out"
  [ ! -e "$BIGCARD/plan/mission.json" ] || fail ">64 KiB card must not write plan/mission.json"

  local GUARDS="$TMP/lint_guards"
  mkdir -p "$GUARDS/plan" "$GUARDS/prs"
  printf 'secret\n' >"$TMP/outside.md"
  ln -s "$TMP/outside.md" "$GUARDS/prs/pr-01.md"
  cat >"$GUARDS/plan/tasks.json" <<'JSON'
{"schemaVersion":1,"workstreams":[{"id":"W1","title":"Core"}],"tasks":[{"id":"S1","workstream":"W1","title":"Bad","deps":[],"size":[],"writeScope":["new: src/a:b.cs"],"readSeeds":[],"acceptance":[],"budget":{},"proofOfCompletion":{"objective":["dotnet test"]}}]}
JSON
  cat >"$GUARDS/plan/mission.json" <<'JSON'
{"schemaVersion":1,"goal":"Check guards","cards":{"S1":"prs/pr-01.md"},"mergeSuggest":{"S1":["auto"]}}
JSON
  rc=0; out="$(python3 -I -B "$SD/lint_mission.py" "$GUARDS" 2>&1)" || rc=$?
  [ "$rc" -eq 1 ] && ! has -F -e 'Traceback' <<<"$out" || fail "guard check crashed or passed: $out"
  has -F -e 'new: path' <<<"$out" || fail "colon in new: path should fail: $out"
  has -F -e 'resolves outside' <<<"$out" || fail "symlink escape should fail: $out"
  has -F -e 'size' <<<"$out" && has -F -e 'mergeSuggest.S1' <<<"$out" || fail "unhashable size/mergeSuggest should fail cleanly: $out"

  # 2. Cycle is refused with both stage names and path
  local CYC="$TMP/mission_cycle"
  mkdir -p "$CYC/prs"
  echo '<html><body><section id="roi"><h2>ROI</h2></section></body></html>' >"$CYC/tdd.html"
  printf -- '---\ndeps: 2\nwrites: src/a.cs\nsize: S\n---\n# PR 1: Alpha\n\n## Proof of Completion\n### Objective\n- `dotnet test` passes\n' >"$CYC/prs/pr-01.md"
  printf -- '---\ndeps: 1\nwrites: src/b.cs\nsize: S\n---\n# PR 2: Beta\n\n## Proof of Completion\n### Objective\n- `dotnet test` passes\n' >"$CYC/prs/pr-02.md"
  rc=0; out="$(python3 -I -B "$SD/write_packet.py" "$CYC" --slug cyc --title "Cycle" 2>&1)" || rc=$?
  [ "$rc" -ne 0 ] || fail "cycle should fail"
  has -F -e 'S1' <<<"$out" && has -F -e 'S2' <<<"$out" && has -F -e 'S1 -> S2 -> S1' <<<"$out" || fail "cycle error should name both stages and path: $out"
  [ ! -e "$CYC/plan/tasks.json" ] || fail "cycle must not write plan/tasks.json"

  # 3. Shared file in one wave is named (and allowed when passed via --shared-file)
  local OVL="$TMP/mission_overlap"
  mkdir -p "$OVL/prs"
  echo '<html><body><section id="roi"><h2>ROI</h2></section></body></html>' >"$OVL/tdd.html"
  printf -- '---\ndeps:\nwrites: src/base.cs\nsize: S\n---\n# PR 1: Base\n\n## Proof of Completion\n### Objective\n- `dotnet test` passes\n' >"$OVL/prs/pr-01.md"
  printf -- '---\ndeps: 1\nwrites: src/shared.cs\nsize: S\n---\n# PR 2: Left\n\n## Proof of Completion\n### Objective\n- `dotnet test` passes\n' >"$OVL/prs/pr-02.md"
  printf -- '---\ndeps: 1\nwrites: src/shared.cs\nsize: S\n---\n# PR 3: Right\n\n## Proof of Completion\n### Objective\n- `dotnet test` passes\n' >"$OVL/prs/pr-03.md"
  rc=0; out="$(python3 -I -B "$SD/write_packet.py" "$OVL" --slug ovl --title "Overlap" 2>&1)" || rc=$?
  [ "$rc" -ne 0 ] || fail "shared file in one wave should fail"
  has -F -e 'S2' <<<"$out" && has -F -e 'S3' <<<"$out" && has -F -e 'src/shared.cs' <<<"$out" || fail "overlap error should name both stages and file: $out"
  [ ! -e "$OVL/plan/tasks.json" ] || fail "overlap must not write plan/tasks.json"
  python3 -I -B "$SD/write_packet.py" "$OVL" --slug ovl --title "Overlap" --shared-file "src/shared.cs" >/dev/null || fail "--shared-file should allow listed shared file"

  # 4. Mixed cards (some missing stage keys) writes no stage files and names incomplete cards
  local MIX="$TMP/mission_mixed"
  mkdir -p "$MIX/prs"
  echo '<html><body><section id="roi"><h2>ROI</h2></section></body></html>' >"$MIX/tdd.html"
  printf -- '---\ndeps:\nwrites: src/a.cs\nsize: S\n---\n# PR 1: Complete\n\n## Proof of Completion\n### Objective\n- `dotnet test` passes\n' >"$MIX/prs/pr-01.md"
  printf -- '# PR 2: Incomplete\n\n## Summary\nMissing stage keys.\n' >"$MIX/prs/pr-02.md"
  proof "$MIX/prs/pr-02.md"
  rc=0; out="$(python3 -I -B "$SD/write_packet.py" "$MIX" --slug mix --title "Mixed" 2>&1)" || rc=$?
  [ "$rc" -ne 0 ] || fail "mixed cards should fail"
  has -F -e 'prs/pr-02.md' <<<"$out" && has -F -e 'deps' <<<"$out" && has -F -e 'writes' <<<"$out" && has -F -e 'size' <<<"$out" || fail "mixed error should name incomplete card and missing keys: $out"
  [ ! -e "$MIX/plan/tasks.json" ] || fail "mixed cards must not write plan/tasks.json"

  # 5. Missing objective Proof of Completion is refused by write_packet.py and lint_mission.py
  local NOPROOF="$TMP/mission_noproof"
  mkdir -p "$NOPROOF/prs"
  echo '<html><body><section id="roi"><h2>ROI</h2></section></body></html>' >"$NOPROOF/tdd.html"
  printf -- '---\ndeps:\nwrites: src/a.cs\nsize: S\n---\n# PR 1: Subjective only\n\n## Proof of Completion\n### Subjective\n- Looks nice\n' >"$NOPROOF/prs/pr-01.md"
  rc=0; out="$(python3 -I -B "$SD/write_packet.py" "$NOPROOF" --slug noproof --title "NoProof" 2>&1)" || rc=$?
  [ "$rc" -ne 0 ] || fail "stage without objective proof should fail"
  has -F -e 'prs/pr-01.md' <<<"$out" && has -F -e 'no objective criterion' <<<"$out" || fail "missing objective proof error wrong: $out"
  [ ! -e "$NOPROOF/plan/tasks.json" ] || fail "missing objective proof must not write plan/tasks.json"

  mkdir -p "$NOPROOF/plan"
  cat >"$NOPROOF/plan/tasks.json" <<'JSON'
{
  "schemaVersion": 1,
  "workstreams": [{"id": "W1", "title": "Core"}],
  "tasks": [{
    "id": "S1", "workstream": "W1", "title": "No proof", "deps": [], "size": "S",
    "writeScope": ["src/a.cs"], "readSeeds": [], "acceptance": [], "budget": {}
  }]
}
JSON
  rc=0; out="$(python3 -I -B "$SD/lint_mission.py" "$NOPROOF/plan/tasks.json" 2>&1)" || rc=$?
  [ "$rc" -ne 0 ] || fail "lint_mission should fail when proofOfCompletion is missing"
  has -F -e 'MISSION-PROOF-001' <<<"$out" && has -F -e 'S1' <<<"$out" || fail "lint_mission error should cite MISSION-PROOF-001 and S1: $out"

  echo "PASS: test_write_packet_mission_refusals"
}

test_build_prs_cards_and_idempotent
test_build_prs_refusals
test_write_packet_manifest
test_write_packet_refusals
test_write_packet_doc_md
test_write_packet_sweeps_without_cards
test_write_packet_doc_md_schema
test_storyboard_layout
test_write_packet_waves
test_packet_cards
test_packet_cards_proof_and_sweeps
test_write_packet_proof_criteria
test_write_packet_proof_refusals
test_write_packet_mission_stages
test_write_packet_mission_refusals
