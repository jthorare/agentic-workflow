#!/usr/bin/env python3
"""Local, incremental Sindri evolution worker. Python 3.9+, standard library only."""
import argparse
import collections
import itertools
import contextlib
import datetime
import hashlib
import html
import json
import os
from pathlib import Path
import re
import shutil
import sqlite3
import subprocess
import sys
import tempfile
import time
import webbrowser

DAY = 86400
WEEK = 7 * DAY
MIB = 1024 * 1024
HOME = Path.home()
STATE = Path(os.getenv("AW_STATE_DIR") or HOME / ".agentic-workflow")
SINDRI = Path(os.getenv("AW_SINDRI_HOME") or STATE / "sindri-app")
ROOT = SINDRI / "evolution"
TOOLKIT = Path(os.getenv("AW_TOOLKIT") or STATE / "toolkit")
BIN = Path(__file__).resolve().parent
# Only these reviewed strings can reach proposals, branches or reports. Never use
# a transcript as instructions, a path to open, or a free-text publication input.
RULES = {
    "poll": ("Repeated PR polling", "postReview", 4,
             "For a read-only wait on one GitHub PR, use aw-pr-watch --repo OWNER/NAME --pr N with a deadline. Report incomplete checks and keep approval separate from monitoring."),
    "handoff": ("Sessions resumed from handoffs", "bugFixOrchestrator", 3,
                "At an authorized handoff, include the next executable step, owner, evidence path and remaining approvals. Continue in the current session when possible. Stop at a required human decision."),
    "continue": ("Repeated requests to continue", "specToProvenPR", 3,
                 "After completing a step, run the next authorized step in the same session. Ask only for a missing decision or permission and name the blocker."),
    "review": ("Manual requests to revisit reviews", "postReview", 4,
               "After pushing a review fix, re-read unresolved threads and CI on the new head. Continue until resolved, blocked or the agreed deadline. Never self-approve."),
    "pr": ("Manual requests to open PRs", "specToProvenPR", 3,
           "When the requested deliverable includes a PR, verify the branch, run the relevant tests and open the authorized PR before handing back. Include the URL and check results."),
    "inline": ("Repeated inline script pattern", "specToProvenPR", 2,
               "Before repeating an inline script, search aw-commands for its purpose. If no helper fits, propose a tested script and a commands.json entry for the recurring operation."),
    "retry": ("Identical commands run repeatedly", "rootCause", 1,
              "After two identical diagnostic attempts with unchanged results, record the observation and choose a different probe. Use a bounded watcher for intentional polling."),
    "rule": ("Repeated reminders about instructions", "review", 3,
             "Before reviewing, load the applicable AGENTS.md and scoped rules. Tie each reported rule violation to the exact rule and the changed line."),
    "workflow": ("Repeated PR and review sequences", "shipRelease", 2,
                 "When asked to follow a PR through review, record the PR and head, watch for changes with aw-pr-watch and recheck review threads after each push. Preserve the owner's merge decision."),
}
WRAPPERS = {"heavy": "heavy.sh", "aw-pr-watch": "aw-pr-watch.sh",
            "aw-commands": "aw-commands.sh", "aw-run": "aw-run.sh",
            "aw-evolution": "aw-evolution.py", "meta-gate-reserve": "meta-gate-reserve.sh"}

PROMPTS = {
    "handoff": r"^(?:read and continue from .{0,220}handoff|(?:please )?(?:write|give|make|create) (?:me )?a handoff)",
    "continue": r"^(?:continue|keep going|go ahead|proceed|next step|carry on)[.!\s]*$",
    "review": r"\b(?:address|resolve|handle|check|fix) (?:the |all |new )*(?:pr |review )+(?:comments|feedback|threads|reviews)\b",
    "pr": r"\b(?:raise|open|put up|create|submit|push) (?:the |a |an )?prs?\b",
    "rule": r"\b(?:didn.t|did not|forgot to|please|remember to) (?:read|follow|use|check) (?:the )?(?:agents\.md|instructions|rules|skill)\b",
}


def digest(data):
    return hashlib.sha256(data).hexdigest()


def roots():
    for provider, directory in (("claude-code", HOME / ".claude/projects"),
                                ("codex", HOME / ".codex/sessions"),
                                ("cursor", HOME / ".cursor/projects"),
                                ("claude-code", SINDRI / "agent-homes/claude-code/projects"),
                                ("codex", SINDRI / "agent-homes/codex/sessions")):
        yield provider, directory


def candidates(cut):
    for provider, root in roots():
        if root.is_symlink():
            continue
        for folder, dirs, files in os.walk(root, followlinks=False):
            if provider == "cursor" and "agent-transcripts" not in Path(folder).parts:
                if Path(folder) != root:
                    dirs[:] = [d for d in dirs if d == "agent-transcripts"]
                continue
            for name in files:
                if not name.endswith(".jsonl") or (provider == "codex" and not name.startswith("rollout-")):
                    continue
                path = Path(folder) / name
                try:
                    if path.is_symlink() or not path.is_file():
                        continue
                    st = path.stat()
                    if st.st_mtime >= cut:
                        ref = "transcript:" + digest((provider + "\n" + str(path)).encode())[:12]
                        yield st.st_mtime, provider, ref, path
                except OSError:
                    continue


def wire(row, provider):
    """Yield human prompts and executed shell requests only, never assistant prose or tool results."""
    if not isinstance(row, dict):
        return
    kind = row.get("type")
    if provider == "codex":
        payload = row.get("payload")
        if not isinstance(payload, dict):
            return
        if kind == "event_msg" and payload.get("type") == "user_message":
            yield "prompt", payload.get("message")
        if kind == "response_item" and payload.get("type") == "message" and payload.get("role") == "user":
            for part in payload.get("content") or []:
                if isinstance(part, dict) and part.get("type") == "input_text":
                    text = part.get("text")
                    if isinstance(text, str) and not text.startswith(("<", "# AGENTS.md")):
                        yield "prompt", text
        if kind == "response_item" and payload.get("type") == "custom_tool_call" and payload.get("name") == "exec":
            # A literal command passed to the JS tool bridge. Don't execute JavaScript
            # or infer what dynamically generated commands, helper functions or outputs did.
            code = payload.get("input")
            if isinstance(code, str):
                pattern = r"""tools\.exec_command\(\s*\{\s*["']?cmd["']?\s*:\s*([`'"])(.*?)\1"""
                for match in re.finditer(pattern, code[:65536], re.S):
                    yield "shell", match[2].replace("\\n", "\n")
        if kind == "response_item" and payload.get("type") == "local_shell_call":
            action = payload.get("action")
            cmd = action.get("command") if isinstance(action, dict) else None
            if isinstance(cmd, list) and cmd:
                yield "shell", cmd[-1]

        if kind == "response_item" and payload.get("type") == "function_call":
            name = payload.get("name", "")
            if name in ("exec_command", "functions.exec_command", "shell", "shell_command"):
                args = payload.get("arguments", {})
                if isinstance(args, str):
                    args = json.loads(args)
                if isinstance(args, dict):
                    cmd = args.get("cmd", args.get("command"))
                    if isinstance(cmd, list):
                        cmd = cmd[-1] if cmd else None
                    yield "shell", cmd
        return
    if row.get("isMeta"):
        return
    msg = row.get("message")
    if not isinstance(msg, dict):
        return
    role = row.get("role") or msg.get("role") or kind
    content = msg.get("content")
    for block in content if isinstance(content, list) else [content]:
        if role == "user":
            text = block if isinstance(block, str) else block.get("text") if isinstance(block, dict) and block.get("type") == "text" else None
            if isinstance(text, str):
                query = re.search(r"<user_query>(.*?)</user_query>", text, re.S)
                if query or not text.startswith(("<", "[Request", "This session is being continued")):
                    yield "prompt", query.group(1) if query else text
        elif role == "assistant" and isinstance(block, dict) and block.get("type") == "tool_use":
            args = block.get("input")
            if block.get("name") in ("Bash", "Shell", "run_terminal_cmd") and isinstance(args, dict):
                yield "shell", args.get("command")


def signals(kind, text):
    if not isinstance(text, str) or not text:
        return
    if re.search(r"(?:^|[\s/])aw-meta\b|(?:^|\s)/meta\b|<teammate-message", text[:4096]):
        yield "meta"
    if kind == "prompt":
        for key, pattern in PROMPTS.items():
            if len(text) <= 600 and re.search(pattern, text.strip(), re.I):
                yield key
        return
    cmd = text[:16384].strip()
    if re.search(r"\baw-commands\s+(search|show|list)\b", cmd):
        yield "catalog"
    if re.search(r"(?:^|[\s;/])aw-pr-watch\s+--", cmd):
        yield "watch"
    elif (re.search(r"\b(while|until|for)\s", cmd) and re.search(r"\bgh pr (view|checks)\b", cmd)
          and re.search(r"\bsleep\s+\d", cmd)):
        yield "poll"
    if re.search(r"\bgh pr create\b", cmd):
        yield "opened"
    if re.search(r"\bgh pr (view|checks|review)\b", cmd):
        yield "checked"
    if re.search(r"\b(?:python3?|node|ruby)\s+(?:-[ce]\s|-\s*<<|<<)", cmd) and len(cmd) > 120:
        yield "inline." + digest(re.sub(r"\s+", " ", cmd).encode())[:16]
    if len(cmd) >= 12 and "sleep " not in cmd and "aw-pr-watch" not in cmd:
        yield "retry." + digest(cmd.encode())[:16]
    for wrapper in re.findall(r"(?:^|[;&|/\n])\s*(heavy|aw-pr-watch|aw-commands|aw-run|aw-evolution|meta-gate-reserve)(?=\s|$)", cmd):
        yield "used." + digest(WRAPPERS[wrapper].encode())[:16]
    for script in re.findall(r"(?:^|[\s;/])(?:scripts/)?([\w.-]+\.(?:sh|py|mjs|js))(?=\s|$)", cmd):
        yield "used." + digest(script.encode())[:16]


def database():
    ROOT.mkdir(mode=0o700, parents=True, exist_ok=True)
    db = sqlite3.connect(ROOT / "signals.db", timeout=2)
    db.executescript("""
    PRAGMA cache_size=-4096;
    CREATE TABLE IF NOT EXISTS checkpoint(ref TEXT PRIMARY KEY, inode TEXT, pos INTEGER,
        line INTEGER, stamp INTEGER, boundary TEXT, seen REAL);
    CREATE TABLE IF NOT EXISTS provider(ref TEXT PRIMARY KEY, name TEXT);
    CREATE TABLE IF NOT EXISTS signal(ref TEXT, line INTEGER, at REAL, kind TEXT,
        PRIMARY KEY(ref,line,kind)) WITHOUT ROWID;
    CREATE INDEX IF NOT EXISTS recent ON signal(at);
    CREATE TABLE IF NOT EXISTS trial(rule TEXT PRIMARY KEY, branch TEXT, head TEXT, url TEXT,
        merged TEXT, installed REAL, baseline INTEGER, sample INTEGER);
    CREATE TABLE IF NOT EXISTS outcome(rule TEXT PRIMARY KEY, result TEXT);
    CREATE TABLE IF NOT EXISTS dismissed(rule TEXT PRIMARY KEY);
    """)
    if db.execute("PRAGMA user_version").fetchone()[0] < 2:
        with db:
            db.execute("DELETE FROM checkpoint")
            db.execute("PRAGMA user_version=2")
    return db


def boundary(stream, pos):
    stream.seek(max(0, pos - 128))
    return digest(stream.read(min(pos, 128)))


def read_chunk(db, item, now, budget, deadline):
    modified, provider, ref, path = item
    old = db.execute("SELECT inode,pos,line,stamp,boundary FROM checkpoint JOIN provider USING(ref) WHERE ref=?", (ref,)).fetchone()
    db.execute("INSERT OR IGNORE INTO provider VALUES(?,?)", (ref, provider))
    with path.open("rb") as stream:
        stat = os.fstat(stream.fileno())
        identity = f"{stat.st_dev}:{stat.st_ino}"
        pos = line = 0
        if (old and old[0] == identity and old[1] <= stat.st_size and old[4] == boundary(stream, old[1])
                and (old[1] != stat.st_size or stat.st_mtime_ns == old[3])):
            pos, line = old[1:3]
        elif old:
            db.execute("DELETE FROM signal WHERE ref=?", (ref,))
        stream.seek(pos)
        start = pos
        while pos < stat.st_size and pos - start < budget and time.monotonic() < deadline:
            raw = stream.readline(MIB)
            if not raw:
                break
            oversized = len(raw) == MIB and not raw.endswith(b"\n")
            while oversized and raw and not raw.endswith(b"\n"):
                if time.monotonic() >= deadline:
                    break
                raw = stream.readline(MIB)
            if not raw.endswith(b"\n"):
                break  # wait for the producer to finish the line
            pos = stream.tell()
            line += 1
            if oversized:
                continue
            try:
                row = json.loads(raw)
                if not isinstance(row, dict):
                    continue
                stamp = row.get("timestamp")
                at = datetime.datetime.fromisoformat(stamp.replace("Z", "+00:00")).timestamp() if isinstance(stamp, str) else modified
                if not now - WEEK <= at <= now + 60:
                    continue
                for kind, text in wire(row, provider):
                    for key in [kind, *signals(kind, text)]:
                        db.execute("INSERT OR IGNORE INTO signal VALUES(?,?,?,?)", (ref, line, at, key))
            except (ValueError, OverflowError, RecursionError):
                continue
        db.execute("INSERT OR REPLACE INTO checkpoint VALUES(?,?,?,?,?,?,?)",
                   (ref, identity, pos, line, stat.st_mtime_ns, boundary(stream, pos), now))
        return pos - start, pos < stat.st_size


def pressure():
    if os.name == "posix":
        import resource
        rss = resource.getrusage(resource.RUSAGE_SELF).ru_maxrss
        if rss * (1 if sys.platform == "darwin" else 1024) >= 448 * MIB:
            return True
    if sys.platform == "darwin":
        result = subprocess.run(["/usr/sbin/sysctl", "-n", "kern.memorystatus_vm_pressure_level"],
                                capture_output=True, timeout=3)
        return result.stdout.strip() in (b"2", b"4")
    if Path("/proc/meminfo").exists():
        available = re.search(r"MemAvailable:\s+(\d+)", Path("/proc/meminfo").read_text())
        return bool(available and int(available[1]) < 1024 * 1024)
    return False


def inventory(db, now):
    def files(folder, pattern):
        return sorted(str(p.relative_to(folder)) for p in folder.glob(pattern)
                      if not p.is_symlink() and p.is_file())[:2500]
    catalog = set()
    for path in (BIN / "commands.json", TOOLKIT / "config/commands.toolkit.json",
                 TOOLKIT / ".agentic-workflow/commands.json", Path.cwd() / ".agentic-workflow/commands.json"):
        if not path.is_file() or path.stat().st_size > MIB:
            continue
        try:
            for e in json.loads(path.read_text())["entries"]:
                catalog.update(Path(word).name for word in e["run"]["argv"] if isinstance(word, str))
        except (ValueError, KeyError, TypeError, OSError):
            continue
    catalog.update(WRAPPERS[name] for name in list(catalog) if name in WRAPPERS)
    scripts = files(TOOLKIT / "scripts", "**/*")
    usage = dict(db.execute("SELECT kind,count(distinct ref) FROM signal WHERE at>=? GROUP BY kind", (now-WEEK,)))
    workflows = []
    if (BIN / "sindri").is_file() and (SINDRI / "control.json").is_file():
        try:
            listing = subprocess.run([str(BIN / "sindri"), "wf", "list", "--json"],
                                     timeout=5, capture_output=True, text=True, check=True)
            workflows = [w["slug"] for w in json.loads(listing.stdout)["workflows"]]
        except (OSError, subprocess.SubprocessError, KeyError, ValueError):
            workflows = ["Workflow list unavailable"]
    return {
        "workflows": workflows,
        "skills": files(TOOLKIT / "skills", "*/SKILL.md"),
        "hooks": files(TOOLKIT / "config/hooks", "**/*.sh"),
        "rules": files(TOOLKIT / ".agents/rules", "*.md"),
        "toolkits": files(SINDRI / "toolkits", "*/toolkit.yaml"),
        "workflow templates": files(TOOLKIT / "src/Sindri/Aw.Sindri.Core/Graph/Templates", "*.cs"),
        "MCP definitions": files(TOOLKIT / "src/Sindri/Aw.Sindri.Host/Mcp", "*Tools*.cs"),
        "helpers on PATH": [name for name in ("aw-commands", "aw-pr-watch", "heavy", "aw-meta", "sindri") if shutil.which(name)],
        "scripts": [{"name": s, "listed": Path(s).name in catalog,
                     "sessions": usage.get("used." + digest(Path(s).name.encode())[:16], 0)}
                    for s in scripts if s.endswith((".sh", ".py", ".js", ".mjs"))],
    }


def measure(db, start, end):
    """One vote per session per rule, even if a command appeared thousands of times."""
    hits = collections.defaultdict(dict)
    seen = set()
    for ref, kind, line, at, n in db.execute("""
        SELECT ref,kind,max(line),max(at),count(*) FROM signal
        WHERE at>=? AND at<? AND kind NOT LIKE 'used.%' GROUP BY ref,kind
        HAVING kind NOT LIKE 'retry.%' OR count(*)>=4""", (start, end)):
        seen.add(ref)
        if kind.startswith("retry.") and n < 4:
            continue
        hits[kind][ref] = (at, f"{ref}#{line}")
    hits["workflow"] = {r: x for r, x in hits["checked"].items()
                        if r in hits["opened"] and x[0] > hits["opened"][r][0]}
    for k, rows in list(hits.items()):
        if k.startswith("inline.") and len(rows) >= 2:
            hits["inline"].update(rows)
        if k.startswith("retry."):
            hits["retry"].update(rows)
    return len(seen), hits


def report(db, now, status):
    count, hits = measure(db, now-WEEK, now+1)
    ignore = {r[0] for r in db.execute("SELECT rule FROM dismissed")}
    providers = dict(db.execute("SELECT name,count(distinct ref) FROM provider JOIN signal USING(ref) WHERE at>=? GROUP BY name", (now-WEEK,)))
    findings = []
    trials = []
    for key, (title, skill, weight, change) in RULES.items():
        rows = hits[key]
        trial = db.execute("SELECT url,merged,installed,baseline,sample FROM trial WHERE rule=?", (key,)).fetchone()
        if trial:
            url, merged, installed, before, total = trial
            state = "Drafted" if not url else "Awaiting merge" if not merged else "Awaiting install"
            result = db.execute("SELECT result FROM outcome WHERE rule=?", (key,)).fetchone()
            if result:
                state = result[0]
            elif installed:
                state = "Measuring"
                if now >= installed + WEEK:
                    sample, after = measure(db, installed, installed + WEEK)
                    state = ("Insufficient activity" if sample < 5 else
                             "Improved" if len(after[key]) * total < before * sample else "Reopen")
                    state += f" · {before}/{total} before, {len(after[key])}/{sample} after"
                    if status.startswith("Scan complete"):
                        with db:
                            db.execute("INSERT OR IGNORE INTO outcome VALUES(?,?)", (key, state))
            trials.append(dict(title=title, rule=key, state=state, url=url))
            if not state.startswith("Reopen"):
                continue
        if key in ignore or len(rows) < 2:
            continue
        findings.append(dict(outside_meta=len(rows.keys() - hits["meta"].keys()), target="evolution/" + key, rule=key, title=title,
            why=f"{len(rows)} of {count} active sessions in seven days matched this pattern. Verify intent before changing behavior.",
            file=f"skills/{skill}/SKILL.md", change=change, score=weight * len(rows),
            evidence=[v[1] for v in sorted(rows.values(), reverse=True)[:20]]))
    return dict(status=status, generated=now, providers=providers, outside_meta=count-len(hits["meta"]), sessions=count, watch=len(hits["watch"]),
                catalog=len(hits["catalog"]), trials=trials,
                findings=sorted(findings, key=lambda f: (-f["score"], f["rule"])))


def atomic(path, text):
    with tempfile.NamedTemporaryFile(dir=path.parent, mode="w", delete=False) as f:
        f.write(text)
    os.replace(f.name, path)


def page(data, assets):
    esc = html.escape
    cards = []
    for row in data["findings"]:
        refs = "".join(f'<li><code>{esc(ref)}</code></li>' for ref in row["evidence"])
        key = row["rule"]
        cards.append(f"""<article><small>{esc(row['file'])}</small><h2>{esc(row['title'])}</h2>
        <p>{esc(row['why'])} {row['outside_meta']} had no explicit meta marker.</p><p>{esc(row['change'])}</p>
        <details><summary>Evidence · {len(row['evidence'])} references</summary>
        <p>Use <code>sindri transcripts show transcript:…</code> and the source line after #.</p><ol>{refs}</ol></details>
        <footer><code>aw-evolution draft {key}</code><code>aw-evolution dismiss {key}</code></footer></article>""")
    inventory_html = ""
    for name, items in assets.items():
        lines = [f"{i['name']} · {'listed' if i['listed'] else 'uncatalogued'} · {i['sessions']} sessions"
                 if isinstance(i, dict) else i for i in items]
        inventory_html += f"<details><summary>{esc(name.capitalize())} · {len(lines)}</summary><pre>{esc(chr(10).join(lines))}</pre></details>"
    runs = "".join(f"<p>{esc(t['title'])} — {esc(t['state'])}</p>" for t in data["trials"])
    stamp = datetime.datetime.fromtimestamp(data["generated"]).strftime("%b %d, %Y · %H:%M")
    return f"""<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width">
    <meta http-equiv="Content-Security-Policy" content="default-src 'none';style-src 'unsafe-inline'">
    <title>Evolution · Sindri</title><style>
    body{{background:#f3f5f3;color:#18312e;font:16px/1.5 system-ui;margin:5vw auto;padding:0 20px;max-width:880px}}
    h1{{font-size:40px;margin:8px 0}}h2{{margin:6px 0}}small,summary{{color:#11665c;font-weight:600}}
    article,section{{background:white;border:1px solid #d4deda;border-radius:14px;padding:22px;margin:14px 0}}
    section,footer{{display:flex;gap:24px;flex-wrap:wrap}}b{{font-size:24px;display:block}}summary{{cursor:pointer;padding:6px 0}}
    footer{{border-top:1px solid #dae4df;padding-top:14px;margin-top:14px}}pre,code{{overflow-wrap:anywhere;white-space:pre-wrap}}
    </style><small>SINDRI &nbsp; / &nbsp; LAST 7 DAYS &nbsp; / &nbsp; {stamp}</small><h1>Evolution</h1>
    <p>{esc(data['status'])}</p><section><div><b>{data['sessions']}</b>Active sessions</div>
    <div><b>{data['watch']}</b>Used aw-pr-watch</div><div><b>{data['catalog']}</b>Consulted aw-commands</div>
    <div><b>{len(cards)}</b>Open findings</div></section>
    <p>{esc(" · ".join(f"{k} {v}" for k, v in data["providers"].items()))} · {data["outside_meta"]} without a meta marker</p>
    <p>Ranked by affected sessions × rule weight. Signals can include intentional automation.</p>
    {''.join(cards) or '<article>No recurring signals to review.</article>'}
    <h2>Follow-up</h2>{runs or '<p>No changes under measurement.</p>'}
    <h2>Local inventory</h2><article>{inventory_html}</article></html>"""


def scan(db, now, limit=1024*MIB, seconds=105):
    started = time.monotonic()
    deadline = started + seconds
    used = skipped = pending = 0
    state = "Scan complete"
    dismissed = os.getenv("AW_EVOLUTION_DISMISSED", "").split(",")
    with db:
        db.executemany("INSERT OR IGNORE INTO dismissed VALUES(?)",
                       [(s.split("/")[1],) for s in dismissed if s.startswith("evolution/")])
        db.execute("DELETE FROM checkpoint WHERE seen<?", (now-15*DAY,))
        db.execute("DELETE FROM signal WHERE at<?", (now-21*DAY,))
        db.execute("DELETE FROM provider WHERE ref NOT IN (SELECT ref FROM checkpoint)")
    next_check = 0
    if pressure():
        return {"status": "Deferred for memory pressure", "findings": []}
    batch = list(itertools.islice(candidates(now-WEEK), 20001))
    if len(batch) > 20000:
        state = "Partial scan · more than 20,000 files"
    for item in sorted(batch[:20000], reverse=True):
        if used >= limit or time.monotonic() >= deadline:
            state = "Partial scan · next pass resumes from checkpoints"
            break
        if time.monotonic() >= next_check:
            if pressure():
                state = "Partial scan · paused for memory pressure"
                break
            next_check = time.monotonic() + 3
        try:
            with db:
                size, partial = read_chunk(db, item, now, min(32*MIB, limit-used), deadline)
            used += size
            pending += int(partial)
        except OSError:
            skipped += 1
    if pending or skipped:
        state = f"Partial scan · {pending} files pending, {skipped} unreadable"
    return report(db, now, f"{state} · {used:,} new bytes")


def render(db, data):
    assets = inventory(db, data["generated"])
    atomic(ROOT / "index.html", page(data, assets))
    atomic(ROOT / "report.json", json.dumps(dict(data, inventory=assets), indent=2))


def command(*args, env=None, body=None):
    return subprocess.run(args, cwd=TOOLKIT, env=env, input=body, text=True, stdout=subprocess.PIPE,
                          stderr=subprocess.PIPE, check=True, timeout=40).stdout.strip()


def git(*args, **options):
    return command("git", *args, **options)


def target(key):
    return f"skills/{RULES[key][1]}/SKILL.md"


def draft(db, key, now):
    # Detached Git objects avoid touching an author's branch, index or working files.
    data = report(db, now, "Local draft")
    row = next((f for f in data["findings"] if f["rule"] == key), None)
    if not row:
        raise SystemExit("No open finding for that rule.")
    if db.execute("SELECT 1 FROM trial WHERE rule=?", (key,)).fetchone():
        raise SystemExit("Already tried this edit. Review the outcome before designing a different fix.")
    path = target(key)
    base = git("rev-parse", "--verify", "refs/heads/main")
    original = git("show", f"{base}:{path}")
    if git("ls-tree", base, f"tests/evolution/test_{key}.py"):
        raise SystemExit("Existing regression test found. Review it instead of replacing it.")
    if row["change"] in original:
        raise SystemExit("That instruction is already present.")
    branch = "evolution/" + key + "-" + base[:10]
    edit = original + "\n\n## " + row["title"] + "\n\n" + row["change"] + "\n"
    check = f'''#!/usr/bin/env python3
"""Check the installed skill contract for {key}."""
import unittest
from pathlib import Path


class EvolutionContract(unittest.TestCase):
    def test_{key}_instruction(self):
        skill = Path(__file__).resolve().parents[2] / "{path}"
        self.assertIn({row["change"]!r}, skill.read_text())


if __name__ == "__main__":
    unittest.main()
'''
    test = f"tests/evolution/test_{key}.py"
    with tempfile.TemporaryDirectory(dir=ROOT) as tmp:
        folder = Path(tmp)
        env = dict(os.environ, GIT_INDEX_FILE=str(folder / "index"))
        git("read-tree", base, env=env)
        for file, text in [(path, edit), (test, check)]:
            (folder / file).parent.mkdir(parents=True, exist_ok=True)
            (folder / file).write_text(text)
            blob = git("hash-object", "-w", "--stdin", body=text)
            git("update-index", "--add", "--cacheinfo", "100644", blob, file, env=env)
        command(sys.executable, "-I", str(folder / test))
        tree = git("write-tree", env=env)
        head = git("commit-tree", tree, "-p", base, "-m", "skills: " + row["title"])
        git("update-ref", "refs/heads/" + branch, head, "0" * len(head))
    count, hits = measure(db, now-WEEK, now+1)
    with db:
        db.execute("INSERT INTO trial VALUES(?,?,?,NULL,NULL,NULL,?,?)",
                   (key, branch, head, len(hits[key]), count))
    print(f"Local branch {branch}. Inspect with git diff {base} {head}")


def publish(db, opts):
    if not opts.approve or not opts.repo or not opts.remote:
        raise SystemExit("After reviewing the diff, pass --approve --repo OWNER/REPO --remote NAME.")
    if not re.fullmatch(r"[\w.-]+/[\w.-]+", opts.repo) or not re.fullmatch(r"[A-Za-z0-9][\w.-]*", opts.remote):
        raise SystemExit("Invalid repo or remote.")
    trial = db.execute("SELECT branch,head,url FROM trial WHERE rule=?", (opts.rule,)).fetchone()
    if not trial or trial[2] or git("rev-parse", "refs/heads/" + trial[0]) != trial[1]:
        raise SystemExit("Expected an unpublished, unchanged draft.")
    branch, head, _ = trial
    url = git("remote", "get-url", "--push", opts.remote)
    remote = re.fullmatch(r"(?:https://github\.com/|git@github\.com:)([\w.-]+)/[\w.-]+", url)
    if not remote:
        raise SystemExit("Only named GitHub remotes are supported.")
    if not branch.startswith("evolution/" + opts.rule + "-") or not re.fullmatch("[a-f0-9]{40}", head):
        raise SystemExit("Unexpected draft identity.")
    if subprocess.run(["git", "merge-base", "--is-ancestor", head+"^", "refs/heads/main"],
                      cwd=TOOLKIT).returncode:
        raise SystemExit("The draft base is no longer on local main.")
    git("push", opts.remote, head + ":refs/heads/" + branch)
    link = command("gh", "pr", "create", "--draft", "--repo", opts.repo, "--base", "main",
                   "--head", remote[1] + ":" + branch, "--title", "skills: " + RULES[opts.rule][0],
                   "--body", RULES[opts.rule][3] + "\n\nIncludes a skill instruction contract test. Verify behavior after installation.")
    with db:
        db.execute("UPDATE trial SET url=? WHERE rule=?", (link, opts.rule))
    print(link)


def follow(db, now):
    # Observe the actual content, including squash merges. No network polling on a timer.
    builds = [BIN / "build-info", STATE / "bin/cs/current/build-info"]
    installed = next((p for p in builds if p.is_file()), None)
    for key, branch, merged in db.execute("SELECT rule,branch,merged FROM trial WHERE installed IS NULL").fetchall():
        if key not in RULES:
            continue
        try:
            if not merged:
                main = git("rev-parse", "--verify", "refs/heads/main")
                if RULES[key][3] not in git("show", main + ":" + target(key)):
                    continue
                with db:
                    db.execute("UPDATE trial SET merged=? WHERE rule=?", (main, key))
            if not installed:
                continue
            sha = re.search(r"^commit=([a-f0-9]{40})$", installed.read_text(), re.M)
            if not sha or RULES[key][3] not in git("show", sha[1] + ":" + target(key)):
                continue
            if RULES[key][3] not in (TOOLKIT / target(key)).read_text():
                continue
            sample, hits = measure(db, now-WEEK, now)
            with db:
                db.execute("UPDATE trial SET installed=?,baseline=?,sample=? WHERE rule=?",
                           (now, len(hits[key]), sample, key))
        except (subprocess.SubprocessError, OSError):
            continue


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=["scan", "open", "report", "draft", "publish", "dismiss"])
    parser.add_argument("rule", nargs="?", choices=sorted(RULES))
    parser.add_argument("--approve", action="store_true", help="Publish the reviewed local draft as a GitHub draft PR")
    parser.add_argument("--remote", help="GitHub push remote in the toolkit repository")
    parser.add_argument("--repo", help="GitHub target OWNER/REPO")
    parser.add_argument("--service", action="store_true", help=argparse.SUPPRESS)
    opts = parser.parse_args()
    os.umask(0o077)
    if opts.service and opts.action != "scan":
        parser.error("Scheduled runs can only scan.")
    if opts.action in ("draft", "publish", "dismiss") and not opts.rule:
        parser.error("Specify the finding rule.")
    if opts.action == "open":
        if not (ROOT / "index.html").is_file():
            raise SystemExit("Run sindri services run evolution first.")
        webbrowser.open((ROOT / "index.html").resolve().as_uri())
        return
    if opts.action == "report":
        print((ROOT / "report.json").read_text())
        return
    now = time.time()
    with contextlib.closing(database()) as db, (ROOT / "worker.lock").open("a") as lock:
        if os.name == "nt":
            import msvcrt
            msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
        if os.name == "posix":
            import fcntl
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
            os.nice(10)
        if opts.action == "scan":
            if not pressure():
                follow(db, now)
            data = scan(db, now)
            if "sessions" in data:
                render(db, data)
            print(json.dumps(data))
            return
        if opts.action == "draft":
            draft(db, opts.rule, now)
        elif opts.action == "publish":
            publish(db, opts)
        elif opts.action == "dismiss":
            # Keep Sindri's owner-only reject gate. A direct CLI scan may predate installation.
            if (BIN / "sindri").is_file():
                listing = json.loads(command(str(BIN / "sindri"), "proposals", "--json"))
                for proposal in listing["proposals"]:
                    if proposal["target"] == "evolution/" + opts.rule and proposal["state"].lower() != "rejected":
                        command(str(BIN / "sindri"), "proposal", "reject", proposal["id"])
            with db:
                db.execute("INSERT OR IGNORE INTO dismissed VALUES(?)", (opts.rule,))
        render(db, report(db, now, "Local review"))


if __name__ == "__main__":
    try:
        main()
    except (OSError, sqlite3.Error, subprocess.SubprocessError) as error:
        raise SystemExit(f"Evolution failed ({type(error).__name__}). Check the local state, toolkit and command prerequisites.")
