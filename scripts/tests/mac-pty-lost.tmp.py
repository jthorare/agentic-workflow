#!/usr/bin/env python3
# Usage: python3 mac-pty-lost.py <repo>/scripts/agent-token.sh   (no key, no network: the script refuses first)
import os, select, signal, subprocess, sys, tempfile, time
signal.signal(signal.SIGHUP, signal.SIG_IGN)
signal.signal(signal.SIGTERM, lambda *_: sys.exit(1))  # so finally ends the load
SAY = b"refusing to print a token to a terminal"
ENV = dict(os.environ, AGENT_APP_KEY_FILE="/nonexistent", AGENT_APP_API_URL="http://127.0.0.1:1")
def run(to_file, delay, hold=False):
    m, s = os.openpty()
    err = tempfile.TemporaryFile()
    p = subprocess.Popen(["bash", sys.argv[1]], stdin=subprocess.DEVNULL, stdout=s, stderr=err if to_file else s, env=ENV)
    if not hold: os.close(s)
    time.sleep(delay)
    buf = b""
    while True:
        if hold and not select.select([m], [], [], 0.05)[0]:
            if p.poll() is not None: break
            continue
        try: chunk = os.read(m, 4096)
        except OSError: break
        if not chunk: break
        buf += chunk
    rc = p.wait(); os.close(m); err.seek(0)
    if hold: os.close(s)
    return SAY in (err.read() if to_file else buf), rc
load = [subprocess.Popen(["yes"], stdout=subprocess.DEVNULL) for _ in range(os.cpu_count())]
try:
    for name, f, d, n, *hold in (("stderr to a file", True, 0, 200), ("stderr to the pty", False, 0, 200), ("pty, reader 0.2s late", False, 0.2, 50), ("pty, harness holds it open", False, 0, 200, True), ("pty, reader 2s late", False, 2, 20), ("pty held open, reader 2s late", False, 2, 20, True)):
        r = [run(f, d, *hold) for _ in range(n)]
        print(f"{name}: lost {sum(not ok for ok, _ in r)} of {n}, exit codes {sorted({c for _, c in r})}", flush=True)
finally:
    for y in load: y.terminate()
