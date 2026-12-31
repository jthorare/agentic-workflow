"""Run against a published aw-hook under scripts/heavy.sh --light."""
import concurrent.futures
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time

binary = str(Path(sys.argv[1]).resolve())
with tempfile.TemporaryDirectory() as temp:
    root = Path(temp)
    state = root / "state"
    env = {k: v for k, v in os.environ.items() if not k.startswith(("AW_", "GIT_"))}
    env.update(HOME=temp, AW_STATE_DIR=str(state), AW_LOG_LEVEL="none",
               PATH=temp + os.pathsep + os.environ["PATH"])

    def invoke(event, data, *args):
        return subprocess.run([binary, event, "--provider", "claude", *args],
                              cwd=root, env=env, input=json.dumps(data), text=True,
                              timeout=10, capture_output=True, check=True)

    subprocess.run(["git", "init", "-q", "-b", "feature"], cwd=root, env=env, check=True)
    (root / "sub").mkdir()
    over_budget = []
    for command, maximum in (("ls -la", 25), ("git -C sub push origin HEAD", 60)):
        # Prove which path we are timing without writing a trace during the sample.
        trace = root / "git.trace"
        env["GIT_TRACE"] = str(trace)
        data = dict(session_id="bench", tool_name="Bash", tool_input=dict(command=command))
        probe = invoke("pre-tool-use", data)
        del env["GIT_TRACE"]
        assert not probe.stdout and not probe.stderr, probe
        if command.startswith("git "):
            assert "branch --show-current" in trace.read_text()
        else:
            assert not trace.exists()
        times = []
        for _ in range(100):
            start = time.monotonic()
            result = invoke("pre-tool-use", data)
            times.append((time.monotonic() - start) * 1000)
            assert not result.stdout and not result.stderr, result
        p95 = sorted(times)[94]
        print(f"{command} p95 {p95:.1f} ms", flush=True)
        if p95 >= maximum:
            over_budget.append((command, p95, maximum))

    judge = root / "judge"
    judge.write_text("""#!/bin/sh
echo start >> "$HOME/events"
sleep 0.2
echo end >> "$HOME/events"
echo '{"status":"ok"}'
""")
    judge.chmod(0o700)
    with concurrent.futures.ThreadPoolExecutor(max_workers=100) as pool:
        list(pool.map(lambda i: invoke("session-start", dict(session_id=f"test-{i}"),
                                      "--only", "judge-health"), range(100)))
    active = peak = 0
    for line in (root / "events").read_text().splitlines():
        active += 1 if line == "start" else -1
        peak = max(active, peak)
    print(f"peak concurrent judges {peak}")
    assert 0 < peak <= 4 and active == 0

    judge.write_text('#!/bin/sh\necho hit >> "$HOME/hits"\nsleep 20 & wait\n')
    env["AW_PROMPT_SORT_BUDGET_MS"] = "200"
    for i in range(4):
        invoke("user-prompt-submit", dict(session_id=f"test-{i}", prompt="Sort this"),
               "--only", "prompt-sort")
    assert (root / "hits").read_text().splitlines() == ["hit"] * 3
    print("three timeouts opened the breaker")
    assert not over_budget, over_budget
