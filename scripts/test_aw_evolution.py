"""Offline evolution tests. All Git and transcript state lives in a temporary home."""
import importlib.util
import json
import os
from pathlib import Path
import tempfile
import time
import unittest
from unittest import mock

SPEC = importlib.util.spec_from_file_location("evolution", Path(__file__).with_name("aw-evolution.py"))
ev = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(ev)


class EvolutionTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.home = Path(tmp.name)
        self.now = time.time()
        patch = mock.patch.multiple(ev, HOME=self.home, SINDRI=self.home / "sindri",
                                    TOOLKIT=self.home / "toolkit", ROOT=self.home / "evolution",
                                    BIN=self.home, STATE=self.home, pressure=lambda: False)
        patch.start()
        self.addCleanup(patch.stop)
        self.db = ev.database()
        self.addCleanup(self.db.close)

    def session(self, key, cmd=None):
        path = self.home / ".claude/projects/demo" / (key + ".jsonl")
        path.parent.mkdir(parents=True, exist_ok=True)
        row = {"type": "assistant", "message": {"content": [{"type": "tool_use", "name": "Bash",
               "input": {"command": cmd or "while true; do gh pr checks 4; sleep 10; done"}}]}}
        path.write_text(json.dumps(row) + "\n")
        return path

    def scan(self):
        return ev.scan(self.db, self.now + 2)

    def test_append_partial_rotation_and_duplicate_reads(self):
        first = self.session("a")
        second = self.session("b")
        self.assertEqual(self.scan()["findings"][0]["rule"], "poll")
        self.assertIn("0 new bytes", self.scan()["status"])
        with first.open("a") as f:
            f.write('{"type":"user","message":{"content":"keep going"}}')
        self.assertIn("pending", self.scan()["status"])
        with first.open("a") as f:
            f.write("\n")
        self.scan()
        self.assertEqual(self.db.execute("select count(*) from signal where kind='continue'").fetchone()[0], 1)
        second.unlink()
        self.session("b", "aw-pr-watch --repo demo/name --pr 4")
        data = self.scan()
        self.assertEqual(data["watch"], 1)
        self.assertFalse(data["findings"])

    def test_codex_and_cursor_prompt_and_tool_extraction(self):
        folder = self.home / ".codex/sessions/2026/12/15"
        folder.mkdir(parents=True)
        rows = [{"type": "event_msg", "payload": {"type": "user_message", "message": "keep going"}},
                {"type": "response_item", "payload": {"type": "function_call", "name": "exec_command",
                 "arguments": json.dumps({"cmd": "aw-commands search watcher"})}}]
        (folder / "rollout-a.jsonl").write_text("".join(json.dumps(r)+"\n" for r in rows))
        cursor = self.home / ".cursor/projects/repo/agent-transcripts"
        cursor.mkdir(parents=True)
        (cursor / "a.jsonl").write_text(json.dumps({"role": "user", "message": {"content":
            [{"type": "text", "text": "<user_query>continue</user_query>"}]}}) + "\n")
        data = self.scan()
        self.assertEqual(data["sessions"], 2)
        self.assertEqual(data["catalog"], 1)
        self.assertEqual(data["findings"][0]["rule"], "continue")
        self.assertEqual(len(data["findings"][0]["evidence"]), 2)

    def test_codex_desktop_message_and_literal_bridge_call(self):
        message = {"type": "response_item", "payload": {"type": "message", "role": "user",
                   "content": [{"type": "input_text", "text": "keep going"}]}}
        bridge = {"type": "response_item", "payload": {"type": "custom_tool_call", "name": "exec",
                  "input": 'await tools.exec_command({cmd: "aw-commands search pr"})'}}
        self.assertEqual(list(ev.wire(message, "codex")), [("prompt", "keep going")])
        self.assertEqual(list(ev.wire(bridge, "codex")), [("shell", "aw-commands search pr")])
        bridge["payload"]["input"] = "await tools.exec_command({cmd: calculated})"
        self.assertFalse(list(ev.wire(bridge, "codex")))

    def test_tool_results_and_assistant_prose_are_not_human(self):
        for role, content in [("assistant", "continue"), ("user", [{"type": "tool_result", "content": "continue"}])]:
            self.assertEqual(list(ev.wire({"type": role, "message": {"content": content}}, "claude-code")), [])

    def test_zero_activity_under_pressure(self):
        self.session("one")
        with mock.patch.object(ev, "pressure", return_value=True):
            self.assertIn("Deferred", self.scan()["status"])
        self.assertEqual(self.db.execute("select count(*) from checkpoint").fetchone()[0], 0)

    def test_dismissal_and_opaque_storage(self):
        self.session("a", "echo secret-example; for x in 1 2; do gh pr view 1; sleep 60; done")
        self.session("b")
        data = self.scan()
        ev.render(self.db, data)
        self.assertTrue(data["findings"])
        for path in ev.ROOT.iterdir():
            self.assertNotIn(b"secret-example", path.read_bytes())
        with mock.patch.dict(os.environ, AW_EVOLUTION_DISMISSED="evolution/poll"):
            self.assertFalse(self.scan()["findings"])

    def test_expired_and_repeated_sessions(self):
        f = self.session("one")
        f.write_text(f.read_text() * 10)
        self.assertFalse(self.scan()["findings"])
        self.assertEqual(ev.scan(self.db, self.now + 8*ev.DAY)["sessions"], 0)

    def test_agy_groups_shared_history_and_hook_by_conversation(self):
        history = self.home / ".gemini/antigravity-cli/history.jsonl"
        history.parent.mkdir(parents=True)
        row = {"display": "keep going", "timestamp": int(self.now*1000), "conversationId": "private-id"}
        history.write_text("".join(json.dumps(dict(row, conversationId=cid)) + "\n"
                                   for cid in ["private-id", "private-id", "another"]))
        ev.record_agy({"hook_event_name": "PostToolUse", "session_id": "private-id",
                       "tool_name": "Bash", "tool_input": {"command": "aw-commands search private-value"}})
        for _ in range(2):
            self.assertEqual(self.scan()["providers"], {"antigravity": 2})
        count, hits = ev.measure(self.db, self.now-1, self.now+10)
        self.assertEqual(count, 2)
        self.assertEqual(len(hits["continue"]), 2)
        self.assertEqual(len(hits["catalog"]), 1)
        self.assertNotIn("private", "".join(self.db.iterdump()))
        history.write_text(json.dumps(row) + "\n")
        self.assertEqual(self.scan()["providers"], {"antigravity": 1})
        self.assertEqual(self.db.execute("SELECT count(*) FROM signal WHERE kind='shell'").fetchone()[0], 1)

    def test_script_draft_registers_a_tested_command_on_its_own_branch(self):
        for name in ("config/commands.toolkit.json", "scripts/aw-commands.sh"):
            path = ev.TOOLKIT / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes((Path(__file__).resolve().parents[1] / name).read_bytes())
        ev.git("init", "-b", "main")
        ev.git("config", "user.name", "Tests")
        ev.git("config", "user.email", "tests@example.invalid")
        ev.git("add", ".")
        ev.git("commit", "-m", "initial")
        self.session("a")
        self.session("b")
        self.scan()
        ev.draft(self.db, "poll", self.now+2, "script")
        head, branch = self.db.execute("select head,branch from trial").fetchone()
        self.assertFalse(ev.git("status", "--porcelain"))
        self.assertIn("aw-evo-poll", ev.git("show", head + ":config/commands.toolkit.json"))
        self.assertIn("100755", ev.git("ls-tree", head, "scripts/evolution/aw-evo-poll.py"))
        ev.git("branch", "-D", branch)
        self.assertTrue(ev.present("poll", branch, head, head))

    def test_generation_restricts_operations_and_supplies_graph_references(self):
        for kind, steps in [("script", ["rm"]), ("script", []), ("script", ["status"]*9),
                            ("workflow", ["{{trigger.payload}}"])]:
            with self.assertRaises(SystemExit):
                ev.generate("handoff", kind, "repo", {"steps": steps})
        files, _ = ev.generate("handoff", "workflow", "repo", {"steps": ["inspect", "verify"]}, agent="agy")
        nodes = json.loads(files["workflows/evolution/handoff.json"])["nodes"]
        self.assertEqual([n["config"]["agent"] for n in nodes[1:-1]], ["antigravity"] * 2)
        self.assertIn("{{step1.summary}}", nodes[2]["config"]["prompt"])
        self.assertEqual(nodes[-1]["config"]["body"], "{{step2.summary}}")
        with mock.patch.object(ev.subprocess, "run", return_value=mock.Mock(stdout='{"passed":false}')):
            with self.assertRaises(SystemExit):
                ev.preview("handoff", "workflow", "repo", None)
        self.assertFalse((ev.ROOT / "drafts/handoff/workflow/workflows").exists())

    def test_git_draft_keeps_worktree_and_detects_install(self):
        self.session("a")
        self.session("b")
        self.scan()
        skill = ev.TOOLKIT / ev.target("poll")
        skill.parent.mkdir(parents=True)
        skill.write_text("# Review\n")
        ev.git("init", "-b", "main")
        ev.git("config", "user.name", "Tests")
        ev.git("config", "user.email", "tests@example.invalid")
        ev.git("add", ".")
        ev.git("commit", "-m", "initial")
        ev.draft(self.db, "poll", self.now+2)
        self.assertFalse(ev.git("status", "--porcelain"))
        self.assertEqual(skill.read_text(), "# Review\n")
        head = self.db.execute("select head from trial").fetchone()[0]
        ev.git("merge", "--ff-only", head)
        ev.follow(self.db, self.now+3)
        self.assertIsNone(self.db.execute("select installed from trial").fetchone()[0])
        (self.home / "build-info").write_text("commit=" + head)
        ev.follow(self.db, self.now+4)
        for i in range(6):
            self.db.execute("insert into signal values(?,?,?,?)", (str(i), 1, self.now+5, "shell"))
        result = ev.report(self.db, self.now + ev.WEEK + 6, "done")
        self.assertIn("Improved", result["trials"][0]["state"])

    def test_reopen_after_no_improvement_and_keep_outcome_after_retention(self):
        start = self.now - ev.WEEK - 1
        self.db.execute("INSERT INTO trial VALUES('poll','branch','head','url','merge',?,1,5)", (start,))
        for n in range(6):
            self.db.execute("INSERT INTO signal VALUES(?,?,?,?)",
                            (str(n), 1, start+100, "poll" if n < 2 else "shell"))
        result = ev.report(self.db, self.now, "Scan complete")
        self.assertIn("Reopen", result["trials"][0]["state"])
        self.assertEqual(result["findings"][0]["rule"], "poll")
        self.db.execute("DELETE FROM signal")
        self.assertEqual(ev.report(self.db, self.now + 30*ev.DAY, "done")["trials"], result["trials"])

    def test_two_sessions_with_similar_but_distinct_scripts_are_not_duplicates(self):
        prefix = "python3 -c " + "x" * 122
        self.session("a", prefix + "A")
        self.session("b", prefix + "B")
        self.assertFalse(self.scan()["findings"])
        self.session("c", prefix + "A")
        self.assertEqual(self.scan()["findings"][0]["rule"], "inline")

    def test_one_session_counts_once_per_rule_and_separates_meta(self):
        self.session("one", "aw-meta status; while true; do gh pr checks; sleep 30; done")
        self.session("two")
        data = self.scan()
        self.assertEqual(data["outside_meta"], 1)
        self.assertEqual(data["findings"][0]["outside_meta"], 1)

    def test_installed_wrapper_and_script_count_as_one_helper_per_session(self):
        scripts = ev.TOOLKIT / "scripts"
        scripts.mkdir(parents=True)
        (scripts / "aw-pr-watch.sh").touch()
        (ev.BIN / "commands.json").write_text(json.dumps({"entries": [{"run": {"argv": ["aw-pr-watch"]}}]}))
        self.session("a", "aw-pr-watch --pr 3; scripts/aw-pr-watch.sh --pr 4")
        self.session("b", "/usr/local/bin/aw-pr-watch --pr 7")
        self.scan()
        self.assertEqual(ev.inventory(self.db, self.now)["scripts"],
                         [{"name": "aw-pr-watch.sh", "sessions": 2, "listed": True}])

    def test_publish_requires_approval(self):
        with self.assertRaises(SystemExit):
            ev.publish(self.db, mock.Mock(approve=False))


if __name__ == "__main__":
    unittest.main()
