"""Exercise queue recovery, breaker contention and expiry with a published aw-hook."""
import fcntl
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time
import unittest

binary = str(Path(sys.argv.pop(1)).resolve())


class HookStateTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.queue = self.root / "judge/outbox/s1.jsonl"
        self.queue.parent.mkdir(parents=True)
        self.lead = json.dumps(dict(agentType=None, to="build-l4", text="merge main first")) + "\n"
        self.judge = self.root / "stub"
        self.judge.write_text("#!/bin/sh\nexit 0\n")
        self.judge.chmod(0o700)

    def invoke(self, event="stop", only="outbox-flush", **data):
        env = dict(PATH=os.environ["PATH"], HOME=str(self.root), AW_STATE_DIR=str(self.root),
                   AW_JUDGE_BIN=str(self.judge), AW_LOG_LEVEL="none", AW_JUDGE_SESSIONS_DIR="",
                   AW_PROMPT_SORT_BUDGET_MS="200", AW_FLEET_DIR="", AW_PROBE_DIR="")
        return subprocess.run([binary, event, "--provider", "claude", "--only", only],
                              cwd=self.root, env=env, input=json.dumps(dict(session_id="s1", **data)),
                              text=True, capture_output=True, timeout=8)

    def test_mixed_queue(self):
        self.queue.write_text("not json\n" + self.lead + '["invalid"]\n' +
                              json.dumps(dict(agentType="worker", to="main", text="ready")) + "\n")
        idle = self.invoke("teammate-idle", teammate_name="worker")
        self.assertEqual(idle.returncode, 2, idle)
        self.assertIn("to main: ready", idle.stderr)
        self.assertNotIn("merge main", idle.stderr)
        self.assertEqual(Path(str(self.queue) + ".bad").read_text(), 'not json\n["invalid"]\n')
        self.assertIn("to build-l4: merge main first", self.invoke().stderr)
        self.assertEqual(self.invoke().returncode, 0)

    def test_combined_denial(self):
        self.queue.write_text(self.lead)
        single = self.invoke(only="done-gate", last_assistant_message="Done.")
        self.assertEqual(single.returncode, 2, single)
        both = self.invoke(only="done-gate,outbox-flush", last_assistant_message="Done.")
        self.assertEqual(both.returncode, 2, both)
        self.assertIn(single.stderr.strip(), both.stderr)
        self.assertIn("to build-l4: merge main first", both.stderr)
        self.assertEqual(self.invoke().returncode, 0)

    def test_dead_owner(self):
        self.queue.write_text(self.lead)
        lock = Path(str(self.queue) + ".lock")
        lock.mkdir()
        child = subprocess.Popen(["true"])
        child.wait()
        (lock / "pid").write_text(f"{child.pid}\n")
        self.assertIn("merge main first", self.invoke().stderr)
        self.assertFalse(lock.exists())

    def test_interrupted_release_or_reclaim(self):
        child = subprocess.Popen(["true"])
        child.wait()
        lock = Path(str(self.queue) + ".lock")
        owner = subprocess.Popen(["true"])
        owner.wait()
        self.assertNotEqual(owner.pid, child.pid)
        for name in (None, f"pid.reclaim.{child.pid}", f"owner.reclaim.{child.pid}"):
            with self.subTest(marker=name):
                self.queue.write_text(self.lead)
                lock.mkdir()
                if name:
                    (lock / name).write_text(f"{owner.pid}\n")
                else:
                    old = time.time() - 900
                    os.utime(lock, (old, old))
                try:
                    result = self.invoke()
                    self.assertEqual(result.returncode, 2, result)
                    self.assertIn("merge main first", result.stderr)
                    self.assertFalse(lock.exists())
                finally:
                    if lock.exists():
                        if name:
                            (lock / name).unlink(missing_ok=True)
                        lock.rmdir()

    def test_preserve_live_or_unrecognized_lock(self):
        lock = Path(str(self.queue) + ".lock")
        self.queue.write_text(self.lead)
        lock.mkdir()
        for name in ("pid", f"pid.reclaim.{os.getpid()}", "unrelated", None):
            with self.subTest(marker=name):
                if name:
                    (lock / name).write_text(f"{os.getpid()}\n")
                before = {p.name: p.read_bytes() for p in lock.iterdir()}
                result = self.invoke()
                self.assertEqual((result.returncode, result.stdout, result.stderr), (0, "", ""), result)
                self.assertEqual(self.queue.read_text(), self.lead)
                self.assertEqual({p.name: p.read_bytes() for p in lock.iterdir()}, before)
                if name:
                    (lock / name).unlink()

    def test_dead_reclaimer_moved_live_owner(self):
        child = subprocess.Popen(["true"])
        child.wait()
        self.queue.write_text(self.lead)
        lock = Path(str(self.queue) + ".lock")
        lock.mkdir()
        marker = lock / f"pid.reclaim.{child.pid}"
        owner = f"{os.getpid()}\n"
        marker.write_text(owner)
        result = self.invoke()
        self.assertEqual((result.returncode, result.stdout, result.stderr), (0, "", ""), result)
        self.assertEqual(self.queue.read_text(), self.lead)
        self.assertEqual(list(lock.iterdir()), [marker])
        self.assertEqual(marker.read_text(), owner)

    def test_expiry(self):
        session = self.root / "judge/sessions/s1.json"
        session.parent.mkdir()
        session.write_text('{"auto_continued_at":1}')
        old = time.time() - 90000
        os.utime(session, (old, old))
        self.assertEqual(self.invoke("user-prompt-submit", "turn-origin", prompt="go").returncode, 0)
        self.assertFalse(session.exists())

    def test_busy_breaker(self):
        self.judge.write_text('#!/bin/sh\necho hit >> "$HOME/hits"\nexec sleep 5\n')
        breaker = self.root / "judge/limits/breaker.json"
        breaker.parent.mkdir()
        breaker.write_text('{"timeouts":2,"until":0}')
        with (breaker.parent / "breaker.json.lock").open("w") as lock:
            fcntl.flock(lock, fcntl.LOCK_EX)
            inode = os.fstat(lock.fileno()).st_ino
            self.assertEqual(self.invoke("user-prompt-submit", "prompt-sort", prompt="sort this").returncode, 0)
            self.assertEqual(inode, os.stat(lock.name).st_ino)
            self.assertEqual(json.loads(breaker.read_text())["timeouts"], 2)
        self.assertEqual(self.invoke("user-prompt-submit", "prompt-sort", prompt="sort that").returncode, 0)
        self.assertEqual((self.root / "hits").read_text().splitlines(), ["hit"])
        self.assertGreater(json.loads(breaker.read_text())["until"], time.time())


unittest.main()
