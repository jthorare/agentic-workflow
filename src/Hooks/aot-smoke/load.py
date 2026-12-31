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
    env = dict(os.environ, HOME=temp, AW_STATE_DIR=str(state), AW_LOG_LEVEL="none",
               PATH=temp + os.pathsep + os.environ["PATH"])
    for key in ("AW_JUDGE_CHILD", "AW_JUDGE_BIN", "AW_HOOK_LEGACY", "AW_HOOK_COST_DISABLE"):
        env.pop(key, None)

    def invoke(event, data, *args):
        return subprocess.run([binary, event, "--provider", "claude", *args],
                              cwd=root, env=env, input=json.dumps(data), text=True,
                              timeout=10, capture_output=True, check=True)

    subprocess.run(["git", "init", "-q", "-b", "feature"], cwd=root, check=True)
    over_budget = []
    for command, maximum in (("ls -la", 25), ("git push origin HEAD", 60)):
        times = []
        for _ in range(100):
            start = time.monotonic()
            invoke("pre-tool-use", dict(session_id="bench", tool_name="Bash",
                                       tool_input=dict(command=command)))
            times.append((time.monotonic() - start) * 1000)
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
