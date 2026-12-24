"""The measurement behind scripts/typing-lag.sh (issue 5742)."""
import argparse
import asyncio
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time

import websockets

# The program in the measured pane: it logs when each byte arrives and draws how many have, over a screen of colored text.
ECHO = r'''
import os, sys, time, tty
tty.setraw(0)
log = open(sys.argv[1], "a", buffering=1)
os.write(1, b"\x1b[2J" + b"".join(b"\x1b[%d;1H\x1b[3%dm%s" % (r, 1 + r % 6, b"some output of an agent " * 4) for r in range(3, 36)))
count = 0
os.write(1, b"\x1b[H\x1b[0mkeys=0;")
while True:
    for byte in os.read(0, 1024):
        log.write("%d %d\n" % (byte, time.monotonic_ns()))
        count += 1
        os.write(1, b"\x1b[H\x1b[0mkeys=%d;\x1b[2;%dH%c" % (count, 1 + count % 100, byte))
'''
BUSY = r'''
import time
n = 0
while True:
    n += 1
    print("line %d of a busy neighbour" % n, flush=True)
    time.sleep(0.2)
'''
LETTERS = "abcdefghijklmnopqrstuvwxyz0123456789"
COUNT = re.compile(r"keys=(\d+);")


def percentile(values, share):
    ordered = sorted(values)
    return ordered[min(len(ordered) - 1, int(share * len(ordered)))]


def line(name, values):
    print("%-22s p50 %7.1f ms   p95 %7.1f ms   max %7.1f ms" % (name, percentile(values, 0.50), percentile(values, 0.95), max(values)))


async def terminal(url, token, session, attention):
    socket = await websockets.connect("%s/sindri/sessions/claude-code/%s/terminal" % (url, session), max_size=None)
    await socket.send(json.dumps({"t": "hello", "token": token, "cols": 120, "rows": 36}))
    await socket.send(json.dumps({"t": "attention", "state": attention}))
    return socket


async def drain(socket):
    async for raw in socket:
        if json.loads(raw).get("t") == "ping":
            await socket.send(json.dumps({"t": "pong"}))


async def measure(url, token, args, log, counted):
    sockets = [await terminal(url, token, "sindri-typinglag%02d" % i, "focused" if i == 0 else "visible") for i in range(args.panes)]
    others = [asyncio.create_task(drain(s)) for s in sockets[1:]]
    typed, seen = sockets[0], {}
    first = asyncio.Event()

    async def read():
        shown = 0
        async for raw in typed:
            message = json.loads(raw)
            now = time.monotonic_ns()
            if message.get("t") == "ping":
                await typed.send(json.dumps({"t": "pong"}))
            elif message.get("t") == "frame":
                found = COUNT.search(message["rows"][0])
                if found:
                    first.set()
                    for index in range(shown, int(found.group(1))):
                        seen[index] = now
                    shown = max(shown, int(found.group(1)))

    reader = asyncio.create_task(read())
    await asyncio.wait_for(first.wait(), 30)
    await asyncio.sleep(2)   # the control clients attach
    before = counted()
    keys = (LETTERS * (args.keys // len(LETTERS) + 1))[:args.keys]
    sent, start = [], time.monotonic()
    for index, key in enumerate(keys):
        await asyncio.sleep(max(0, start + index / args.rate - time.monotonic()))
        sent.append(time.monotonic_ns())
        await typed.send(json.dumps({"t": "key", "text": key}))
    deadline = time.monotonic() + 15
    while len(seen) < len(keys) and time.monotonic() < deadline:
        await asyncio.sleep(0.05)
    after = counted()
    for task in [reader, *others]:
        task.cancel()
    for s in sockets:
        await s.close()
    with open(log) as entries:
        arrived = [tuple(map(int, entry.split())) for entry in entries]
    return keys, sent, arrived, seen, after - before


def main():
    options = argparse.ArgumentParser()
    options.add_argument("sindri")
    options.add_argument("--panes", type=int, default=1)
    options.add_argument("--keys", type=int, default=200)
    options.add_argument("--rate", type=float, default=8)
    options.add_argument("--count-tmux", action="store_true")
    args = options.parse_args()

    root = tempfile.mkdtemp(prefix="typing-lag-")
    home = os.path.join(root, "home")
    for folder in ("home", "state", "user", "t", "bin"):
        os.makedirs(os.path.join(root, folder), mode=0o700, exist_ok=True)
    env = {k: v for k, v in os.environ.items() if not k.startswith(("AW_", "TMUX", "CLAUDE", "REX_"))}
    env.update(HOME=os.path.join(root, "user"), AW_SINDRI_HOME=home, AW_STATE_DIR=os.path.join(root, "state"),
               AW_SINDRI_PORT="0", AW_FLEET_DIR=os.path.join(root, "state", "fleet"), TMUX_TMPDIR=os.path.join(root, "t"))
    # the pinned Temporal CLI that serve starts stays where this box has it
    pinned = os.path.join(os.environ.get("AW_STATE_DIR") or os.path.expanduser("~/.agentic-workflow"), "cache")
    os.symlink(pinned, os.path.join(root, "state", "cache"))
    real = shutil.which("tmux")
    calls = os.path.join(root, "tmux-calls")
    if args.count_tmux:
        wrapper = os.path.join(root, "bin", "tmux")
        with open(wrapper, "w") as out:
            out.write('#!/bin/sh\necho x >>"%s"\nexec "%s" "$@"\n' % (calls, real))
        os.chmod(wrapper, 0o755)
        env["PATH"] = os.path.join(root, "bin") + os.pathsep + env["PATH"]

    def counted():
        if not os.path.exists(calls):
            return 0
        with open(calls) as entries:
            return sum(1 for _ in entries)

    # the launch socket of a home that is not the default one (HomeScope.Suffix)
    socket = "sindri-launch-" + hashlib.sha256(home.encode()).hexdigest()[:8]
    tmux = [real, "-L", socket]
    log = os.path.join(root, "arrived")
    serve = None
    try:
        for name, source in (("echo.py", ECHO), ("busy.py", BUSY)):
            with open(os.path.join(root, name), "w") as out:
                out.write(source)
        for i in range(args.panes):
            program = [sys.executable, os.path.join(root, "echo.py"), log] if i == 0 else [sys.executable, os.path.join(root, "busy.py")]
            subprocess.run([*tmux, "-f", "/dev/null", "new-session", "-d", "-x", "120", "-y", "36", "-s", "sindri-typinglag%02d" % i, *program], env=env, check=True)
        with open(os.path.join(root, "serve.log"), "w") as out:
            serve = subprocess.Popen([args.sindri, "serve"], env=env, stdout=out, stderr=out)
        control, token_file = os.path.join(home, "control.json"), os.path.join(home, "auth", "human.token")
        deadline = time.monotonic() + 120
        while not (os.path.exists(control) and os.path.exists(token_file)):
            if serve.poll() is not None or time.monotonic() > deadline:
                print("typing-lag: the scratch Sindri did not start; see %s" % os.path.join(root, "serve.log"), file=sys.stderr)
                root = None
                return 2
            time.sleep(0.2)
        time.sleep(1)
        with open(control) as handle:
            url = json.load(handle)["url"].rstrip("/").replace("http://", "ws://")
        with open(token_file) as handle:
            token = handle.read().strip()
        keys, sent, arrived, seen, processes = asyncio.run(measure(url, token, args, log, counted))
    finally:
        if serve and serve.poll() is None:
            serve.terminate()
            try:
                serve.wait(30)
            except subprocess.TimeoutExpired:
                serve.kill()
        subprocess.run([*tmux, "kill-server"], env=env, check=False, stderr=subprocess.DEVNULL)
        if root:
            shutil.rmtree(root, ignore_errors=True)

    got = "".join(chr(byte) for byte, _ in arrived)
    lost = max(0, len(keys) - len(got))
    swapped = sum(1 for a, b in zip(got, keys) if a != b)
    both = [i for i in range(min(len(arrived), len(keys))) if i in seen]
    print("panes %d, keys %d at %g a second, load %.0f" % (args.panes, len(keys), args.rate, os.getloadavg()[0]))
    if both:
        line("key to pane program", [(arrived[i][1] - sent[i]) / 1e6 for i in both])
        line("program to frame", [(seen[i] - arrived[i][1]) / 1e6 for i in both])
        line("key to frame", [(seen[i] - sent[i]) / 1e6 for i in both])
    print("lost %d, swapped %d, never shown %d" % (lost, swapped, len(keys) - len(seen)))
    if args.count_tmux:
        print("tmux processes started while typing: %d" % processes)
    return 1 if lost or swapped or len(seen) < len(keys) else 0


if __name__ == "__main__":
    sys.exit(main())
