"""Time each hook that used to be a bash script against a published aw-hook, one call at a time.

  python3 src/Hooks/aot-smoke/latency.py <aw-hook> [--samples N] [--budget MS] [--only a,b] [--json FILE]

Each call makes the hook do its work (deny, note, write its state), and the result is checked after every call, so a hook that
leaves early is not timed by mistake. judge, aw-meta, sindri and the evolution worker are stubs that answer at once: their own
time is not the hook's. git is the real one. The hooks take turns, so a burst of load on the computer hits all of them.

The budget is for aw-hook's own work: the CPU time (user + system) of its process, from start to exit, without the programs it
starts. CPU time doesn't count waiting, such as for a disk or a lock. So the end-to-end wall time, what the agent waits, stands
beside it with no budget. It includes the programs, and it grows when the computer is busy: /usr/bin/true, timed the same way,
shows by how much. Exit 3 when a hook's own p95 is not under the budget, 1 when a hook didn't do its work.

A hook that starts programs gets a second call per round for its own time. In that call each program adds up its CPU time with
the shell's 'times', and the total is taken off. What a program uses after that line counts as the hook's.
"""
import argparse
import hashlib
import json
import math
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import time

STUB = r"""#!/bin/bash
[ -z "$BENCH_CALLS" ] || echo "${0##*/} $1" >> "$BENCH_CALLS"
case "${0##*/} $1 $2" in
  "judge health "*) echo '{"status":"degraded","failures24h":7}' ;;
  "judge prompt-sort "*) echo '{"context":"bench-context"}' ;;
  "judge brief-scope "*) echo '{"decision":"ready"}' ;;
  "judge brief get") echo '{"acceptanceCriteria":"bench-criteria"}' ;;
  "judge brief map-by-dispatch") echo bench-key ;;
  "judge wake-gate "*) echo '{"decision":"drop"}' ;;
  "aw-meta board-line "*|"aw-meta lane-inbox "*) echo bench-line ;;
  "aw-meta stop-check "*) echo bench-owed; (exit 1) ;;
  "sindri repo status") echo bench-nudge ;;
esac
code=$?
[ -z "$BENCH_TIMES" ] || times >> "$BENCH_TIMES"
exit $code
"""

# First on PATH only in the calls that measure the hook's own time.
GIT = """#!/bin/bash
"%s" "$@"
code=$?
times >> "$BENCH_TIMES"
exit $code
"""


class Bench:
    def __init__(self, binary, root):
        self.binary, self.root = binary, root
        self.repo, self.state, bin_dir = root / "repo", root / "state", root / "bin"
        for folder in (self.repo, self.state, bin_dir):
            folder.mkdir()
        for name in ("judge", "aw-meta", "sindri", "python3", "rtk"):
            (bin_dir / name).write_text(STUB)
            (bin_dir / name).chmod(0o700)
        self.times, timed = root / "times", root / "timed"
        timed.mkdir()
        (timed / "git").write_text(GIT % shutil.which("git"))
        (timed / "git").chmod(0o700)
        self.env = {k: v for k, v in os.environ.items() if not k.startswith(("AW_", "GIT_", "GH_")) and k != "TMUX"}
        self.env.update(HOME=str(root), AW_STATE_DIR=str(self.state), AW_LOG_LEVEL="none", AW_META_BIN=str(bin_dir / "aw-meta"),
                        PATH=f"{bin_dir}{os.pathsep}{self.env['PATH']}")
        self.timed = {"BENCH_TIMES": str(self.times), "PATH": f"{timed}{os.pathsep}{self.env['PATH']}"}
        for args in (["init", "-q", "-b", "feature"], ["remote", "add", "origin", "https://github.com/bench/repo.git"],
                     ["-c", "user.name=bench", "-c", "user.email=bench@example.invalid", "commit", "-q", "--allow-empty", "-m", "bench"]):
            subprocess.run(["git", *args], cwd=self.repo, env=self.env, check=True)
        self.out, self.err, self.stdin = root / "out", root / "err", root / "in"

    def put(self, path, value):
        target = self.state / path
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_text(value if isinstance(value, str) else json.dumps(value))

    def drop(self, path):
        (self.state / path).unlink(missing_ok=True)

    def read(self, path):
        target = self.state / path
        return target.read_text() if target.exists() else ""

    def spawn(self, argv, env):
        """One process from start to exit: (exit code, wall ms, cpu ms of it and the children it waited for)."""
        with self.stdin.open("rb") as stdin, self.out.open("wb") as out, self.err.open("wb") as err:
            start = time.perf_counter()
            process = subprocess.Popen(argv, cwd=self.repo, env=env, stdin=stdin, stdout=out, stderr=err)
            _, status, usage = os.wait4(process.pid, 0)
            wall = (time.perf_counter() - start) * 1000
        process.returncode = os.waitstatus_to_exitcode(status)
        return process.returncode, wall, (usage.ru_utime + usage.ru_stime) * 1000

    def call(self, hook, extra=None):
        if hook.prepare:
            hook.prepare()
        self.stdin.write_text(json.dumps({"session_id": hook.name, "cwd": str(self.repo), **hook.payload}))
        code, wall, cpu = self.spawn([self.binary, hook.event, "--provider", hook.provider, "--only", hook.name],
                                     {**self.env, **hook.env, **(extra or {})})
        out, err = self.out.read_text(), self.err.read_text()
        if code != hook.code or not hook.proof(out, err):
            sys.exit(f"{hook.name}: the call did not do its work: exit {code}, stdout {out!r}, stderr {err!r}")
        return wall, cpu

    def own(self, hook):
        """CPU ms of aw-hook alone. Each program left two lines of 'times' (the shell, its children), each user and system."""
        self.times.write_text("")
        cpu = self.call(hook, self.timed)[1]
        spent = re.findall(r"(\d+)m([\d.]+)s", self.times.read_text())
        if len(spent) != 4 * len(CHILDREN[hook.name]):
            sys.exit(f"{hook.name}: {len(spent)} times from {len(CHILDREN[hook.name])} programs")
        return cpu - sum(int(m) * 60000 + float(sec) * 1000 for m, sec in spent)

    def children(self, hook):
        calls, trace = self.root / "calls", self.root / "trace"
        for file in (calls, trace):
            file.write_text("")
        self.call(hook, {"BENCH_CALLS": str(calls), "GIT_TRACE": str(trace)})
        names = [line.split()[0] for line in calls.read_text().splitlines()]
        return names + ["git"] * sum(": git " in line for line in trace.read_text().splitlines() if "built-in" in line)


class Hook:
    def __init__(self, name, event, payload, proof, code=0, prepare=None, provider="claude", env=None):
        self.name, self.event, self.payload, self.proof, self.code = name, event, payload, proof, code
        self.prepare, self.provider, self.env, self.wall, self.cpu = prepare, provider, env or {}, [], []


def bash(command, **more):
    return {"tool_name": "Bash", "tool_input": {"command": command}, **more}


def says(text):
    return lambda out, err: text in out + err


def hooks(b):
    pre, post, prompt, stop, start = "pre-tool-use", "post-tool-use", "user-prompt-submit", "stop", "session-start"
    lane = {"AW_META_TEAM": "bench", "AW_META_LANE": "api", "AW_META_LANE_PID": str(os.getpid()),
            "AW_META_LANE_AGENT": "codex", "AW_META_LANE_PROC": "codex"}
    b.put("sindri-app/profile/profile.yaml", f"repos:\n  - name: bench\n    path: {b.repo}\n")
    b.put("transcript.jsonl", '{"type":"assistant","message":{"content":"x","usage":{"input_tokens":250001}}}\n' + " " * 30000 + "\n")
    (b.repo / ".agentic-workflow").mkdir()
    (b.repo / ".agentic-workflow/commands.json").write_text(json.dumps({"entries": [
        {"id": "bench-wait", "purpose": "wait", "terms": ["alpha", "beta", "gamma"], "run": {"argv": ["bench-wait"]}}]}))
    tasks = hashlib.sha256(b"bench/repo:feature").hexdigest()
    b.put(f"sindri-app/fix-tasks/{tasks}.json", {"tasks": [{"item": "ITM-" + "0" * 32, "pr": "7"}]})
    transcript = str(b.state / "transcript.jsonl")
    failed = bash("bench-missing x", error="bench-missing: command not found", hook_event_name="PostToolUseFailure")
    record = Hook("retry-record", "post-tool-use-failure", failed, lambda *_: '"failures":1' in b.read("retry-guard/retry-record.json"),
                  prepare=lambda: b.drop("retry-guard/retry-record.json"))
    b.call(record)
    missing = b.read("retry-guard/retry-record.json")
    auto = {"auto_continued_at": "2026-01-01T00:00:00Z"}
    return [
        Hook("block-destructive", pre, bash("git reset --hard"), says("BLOCKED"), 2),
        Hook("block-push-main", pre, bash("git push origin HEAD"), lambda out, err: out + err == ""),
        Hook("block-worktree-add", pre, bash("git worktree add ../x"), says("BLOCKED"), 2),
        Hook("context-guard", post, {"tool_name": "Read", "transcript_path": transcript}, says("250001"),
             prepare=lambda: b.drop("context-guard/state/context-guard.size")),
        Hook("detect-secrets", pre, bash("echo AKIA" + "A" * 16), says("BLOCKED"), 2),
        Hook("done-gate-annotate", post, {"tool_name": "Agent", "tool_use_id": "t1", "tool_response": "text"}, says("bench-criteria")),
        Hook("done-gate", stop, {"last_assistant_message": "Done. 12 passed"}, lambda out, err: out + err == ""),
        Hook("dup-script-gate", pre, bash("while true; do alpha beta gamma; sleep 5; done"), says("bench-wait"),
             prepare=lambda: b.drop("duplicate-script/dup-script-gate.json")),
        Hook("evolution-agy", post, {"tool_name": "Bash"}, lambda *_: True, provider="antigravity",
             prepare=lambda: b.put("bin/cs/current/aw-evolution", "")),
        Hook("external-write-guard", pre, {"tool_name": "mcp__linear__create_issue", "tool_input": {}}, says("auto-continued"),
             prepare=lambda: b.put("judge/sessions/external-write-guard.json", auto)),
        Hook("fleet-state", prompt, {"prompt": "x", "hook_event_name": "UserPromptSubmit"},
             lambda *_: '"running"' in b.read("fleet/claude-code/fleet-state.json"),
             prepare=lambda: b.drop("fleet/claude-code/fleet-state.json")),
        Hook("git-context", start, {}, says("Branch: feature")),
        Hook("heavy-nudge", pre, bash("dotnet build x.csproj"), says("heavy-nudge")),
        Hook("judge-health", start, {}, says("7 failures")),
        Hook("meta-board-line", prompt, {"prompt": "x"}, says("bench-line"), env=lane),
        Hook("meta-lane-gate", prompt, {"prompt": "x"}, says("bench-line\nbench-line"), provider="codex", env=lane),
        Hook("meta-outbox", post, {"tool_name": "SendMessage", "tool_input": {}}, lambda *_: True),
        Hook("meta-stop-gate", stop, {"transcript_path": transcript}, says("bench-owed"), 2),
        Hook("outbox-flush", stop, {}, says("Queued messages"), 2,
             lambda: b.put("judge/outbox/outbox-flush.jsonl", '{"agentType":null,"to":"a","text":"b"}\n')),
        Hook("probe-log", prompt, {"prompt": "bench-probe"}, lambda *_: "bench-probe" in b.read("probe/UserPromptSubmit.jsonl"),
             prepare=lambda: b.drop("probe/UserPromptSubmit.jsonl")),
        Hook("prompt-sort", prompt, {"prompt": "Sort this"}, says("bench-context")),
        Hook("record-teammate-name", pre, {"tool_name": "Agent", "tool_input": {"name": "bench-mate"}},
             lambda *_: "bench-mate" in b.read("judge/teammate-names.jsonl"), prepare=lambda: b.drop("judge/teammate-names.jsonl")),
        Hook("retry-gate", pre, bash("bench-missing x"), says("is not installed"),
             prepare=lambda: b.put("retry-guard/retry-gate.json", missing)),
        record,
        Hook("rtk-rewrite", pre, bash("git status"), says("rtk git status")),
        Hook("scope-gate", pre, {"tool_name": "Agent", "tool_use_id": "t1", "tool_input": {"prompt": "x", "description": "y"}},
             lambda out, err: out + err == ""),
        Hook("send-gate", pre, {"tool_name": "SendMessage", "tool_input": {"to": "a", "message": "progress"}}, says("pure ack")),
        Hook("session-id-report", start, {}, lambda *_: "session-id-report" in b.read("sindri-app/launches/b1.session-id"),
             provider="codex", env={"AW_SINDRI_LAUNCH": "b1"}, prepare=lambda: b.drop("sindri-app/launches/b1.session-id")),
        Hook("sindri-nudge", start, {}, says("bench-nudge")),
        Hook("sindri-tasks", prompt, {"prompt": "x"}, says("is waiting"),
             prepare=lambda: b.drop("sindri-app/fix-tasks/seen/sindri-tasks")),
        Hook("subagent-start-map", "subagent-start", {"agent_id": "a1", "agent_type": "general-purpose"}, lambda *_: True),
        Hook("trait-check", post, {"tool_name": "Edit", "tool_input": {"file_path": "/x/a.cs"}}, lambda out, err: out + err == ""),
        Hook("turn-origin", prompt, {"prompt": "x"}, lambda *_: b.read("judge/sessions/turn-origin.json") == "{}",
             prepare=lambda: b.put("judge/sessions/turn-origin.json", auto)),
    ]


# What each hook must start for its timed call to be the working path. The rest start nothing.
CHILDREN = {
    "block-push-main": ["git"], "context-guard": ["git"], "done-gate-annotate": ["judge"], "done-gate": ["judge"], "evolution-agy": ["python3"],
    "git-context": ["git"] * 4, "judge-health": ["judge"], "meta-board-line": ["aw-meta"], "meta-lane-gate": ["aw-meta"] * 2,
    "meta-outbox": ["aw-meta"], "meta-stop-gate": ["aw-meta"], "prompt-sort": ["judge"], "scope-gate": ["judge"] * 2,
    "send-gate": ["judge"], "sindri-nudge": ["sindri", "git"], "sindri-tasks": ["git"] * 2, "subagent-start-map": ["judge"] * 2,
    "trait-check": ["judge"],
}


def rank(values, part):
    return sorted(values)[math.ceil(len(values) * part) - 1]


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("binary")
    parser.add_argument("--samples", type=int, default=40)
    parser.add_argument("--budget", type=float, default=25)
    parser.add_argument("--only", default="")
    parser.add_argument("--json")
    options = parser.parse_args()
    if options.samples < 20:
        parser.error("a p95 needs 20 samples or more")
    with tempfile.TemporaryDirectory() as temp:
        b = Bench(str(Path(options.binary).resolve()), Path(temp).resolve())
        rows = hooks(b)
        if len(rows) != 33:
            sys.exit(f"{len(rows)} hooks, not 33")
        chosen = [name for name in options.only.split(",") if name]
        if unknown := set(chosen) - {h.name for h in rows}:
            parser.error(f"no such hook: {', '.join(sorted(unknown))}")
        rows = [h for h in rows if not chosen or h.name in chosen]
        for hook in rows:
            found, expected = b.children(hook), CHILDREN.get(hook.name, [])
            if found != expected:
                sys.exit(f"{hook.name}: started {found}, expected {expected}")
        floor, load = [], os.getloadavg()[0]
        for _ in range(options.samples):
            floor.append(b.spawn(["/usr/bin/true"], b.env)[1])
            for hook in rows:
                wall, cpu = b.call(hook)
                hook.wall.append(wall)
                hook.cpu.append(b.own(hook) if hook.name in CHILDREN else cpu)
        print(f"{options.samples} calls per hook, {os.cpu_count()} cores, load {load:.0f} to {os.getloadavg()[0]:.0f}, "
              f"/usr/bin/true p50 {rank(floor, .5):.1f} ms p95 {rank(floor, .95):.1f} ms\n")
        print("| Hook | Programs it starts | own CPU p50 ms | own CPU p95 ms | Under budget | end-to-end p50 ms | end-to-end p95 ms |\n|---|---|---|---|---|---|---|")
        table = []
        for h in rows:
            row = dict(hook=h.name, children=len(CHILDREN.get(h.name, [])), wallP50=rank(h.wall, .5), wallP95=rank(h.wall, .95),
                       ownP50=rank(h.cpu, .5), ownP95=rank(h.cpu, .95), samples=options.samples)
            table.append(row)
            print(f"| `{h.name}` | {', '.join(CHILDREN.get(h.name, [])) or '-'} | {row['ownP50']:.1f} | {row['ownP95']:.1f} | "
                  f"{'yes' if row['ownP95'] < options.budget else 'NO'} | {row['wallP50']:.1f} | {row['wallP95']:.1f} |")
        if options.json:
            Path(options.json).write_text(json.dumps(dict(trueP50=rank(floor, .5), trueP95=rank(floor, .95), hooks=table), indent=1))
        over = [r["hook"] for r in table if r["ownP95"] >= options.budget]
        print(f"\n{len(table) - len(over)} of {len(table)} hooks under {options.budget:g} ms of own CPU time at p95")
        return 3 if over else 0


if __name__ == "__main__":
    sys.exit(main())
