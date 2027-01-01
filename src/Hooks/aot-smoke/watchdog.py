"""Public aw-hook checks on POSIX. Pass the published aw-hook path as argv[1]."""
import os
import pty
import signal
import subprocess
import sys
import tempfile
import time
from pathlib import Path


def dispatch(home, event, hook, payload):
    env = dict(os.environ, HOME=str(home), AW_STATE_DIR=str(home / "state"),
               PATH=f"{home}:{os.environ['PATH']}")
    for key in ("AW_JUDGE_CHILD", "AW_JUDGE_BIN", "AW_HOOK_LEGACY", "AW_HOOK_COST_DISABLE"):
        env.pop(key, None)
    subprocess.run([sys.argv[1], event, "--provider", "claude", "--only", hook],
                   input=payload, text=True, env=env, check=True, timeout=8, capture_output=True)


def normal_exit(home):
    judge = home / "judge"
    judge.write_text('#!/bin/sh\nsleep 5 </dev/null >/dev/null 2>&1 &\necho "$!" > "$HOME/pid"\nexit 0\n')
    judge.chmod(0o700)
    dispatch(home, "user-prompt-submit", "prompt-sort", '{"session_id":"s1","prompt":"hi"}')
    pid = int((home / "pid").read_text())
    for _ in range(25):
        state = subprocess.run(["ps", "-o", "stat=", "-p", str(pid)], capture_output=True, text=True).stdout.strip()
        if not state or state.startswith("Z"):
            print("PASS normal exit removed the background sleep with closed pipes", flush=True)
            return
        time.sleep(.02)
    raise AssertionError(f"sleep {pid} survived helper exit")


def terminal(home):
    received = []
    signal.signal(signal.SIGWINCH, lambda *_: received.append(True))
    directory = home / ".claude" / "shell_pid.d"
    directory.mkdir(parents=True)
    target = directory / Path(os.ttyname(0)).name
    receiver = home / "receiver"
    receiver.write_text(str(os.getpid()))
    target.symlink_to(receiver)
    dispatch(home, "stop", "winch", '{"session_id":"s1"}')
    assert not received, "symlink reached SIGWINCH receiver"
    target.unlink()
    receiver.rename(target)
    dispatch(home, "stop", "winch", '{"session_id":"s1"}')
    assert len(received) == 1, received
    print("PASS winch ignored symlink and signaled the matching terminal receiver once", flush=True)


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as root:
        child, master = pty.fork()
        if child == 0:
            try:
                terminal(Path(root))
            except BaseException:
                import traceback
                traceback.print_exc()
                os._exit(1)
            os._exit(0)
        while True:
            try:
                data = os.read(master, 4096)
            except OSError:
                break
            if not data:
                break
            sys.stdout.buffer.write(data)
            sys.stdout.flush()
        os.close(master)
        assert os.waitpid(child, 0)[1] == 0
        normal_exit(Path(root))
