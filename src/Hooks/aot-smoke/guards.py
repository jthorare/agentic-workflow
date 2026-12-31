"""Exercise public Claude dispatch against a published aw-hook and private judge."""
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

binary = str(Path(sys.argv.pop(1)).resolve())


class Guards(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.home = Path(tmp.name).resolve()
        self.repo = self.home / "repo"
        (self.repo / ".git").mkdir(parents=True)
        self.state = self.home / "state"
        self.transcript = self.home / "chat.jsonl"
        self.env = {k: v for k, v in os.environ.items() if not k.startswith(("AW_", "GIT_", "GH_"))}
        self.env.update(HOME=str(self.home), AW_STATE_DIR=str(self.state), AW_LOG_LEVEL="none",
                        PATH=str(self.home) + os.pathsep + self.env["PATH"], AW_JUDGE_BIN=str(self.home / "judge"))
        self.stub("judge", 'case "$1" in ask-check|prompt-sort) cat > "$HOME/$1"; echo "{}";; esac')

    def stub(self, name, body):
        tool = self.home / name
        tool.write_text("#!/bin/sh\n" + body + "\n")
        tool.chmod(0o700)

    def invoke(self, event, name, **fields):
        data = dict(session_id="s1", cwd=str(self.repo), **fields)
        return subprocess.run([binary, event, "--provider", "claude", "--only", name],
                              cwd=self.repo, env=self.env, input=json.dumps(data), text=True,
                              capture_output=True, timeout=15)

    def shell(self, command, hook="block-push-main"):
        return self.invoke("pre-tool-use", hook, tool_name="Bash", tool_input=dict(command=command))

    def test_here_string(self):
        for value in ('"$value"', "''", "'two words'"):
            with self.subTest(value=value):
                result = self.shell(f"cat <<< {value}\ngit push origin main")
                self.assertEqual(result.returncode, 2, result)
        self.assertEqual(self.shell("cat <<'END'\ngit push origin main\nEND").returncode, 0)

    def test_remote_timeout(self):
        sessions = self.state / "judge/sessions"
        sessions.mkdir(parents=True)
        (sessions / "s1.json").write_text('{"auto_continued_at":"2026-01-01"}')
        self.stub("git", 'touch "$HOME/started"; exec sleep 10')
        result = self.shell("gh pr merge 123 --squash -R owner/name", "external-write-guard")
        self.assertTrue((self.home / "started").exists(), result)
        self.assertEqual(result.returncode, 0, result)
        decision = json.loads(result.stdout)["hookSpecificOutput"]
        self.assertEqual(decision["permissionDecision"], "deny")
        self.assertIn("auto-continued", decision["permissionDecisionReason"])
        self.assertIn("Git timed out", decision["permissionDecisionReason"])

    def test_large_transcript(self):
        with self.transcript.open("w") as stream:
            stream.seek(17 * 1024 * 1024)
            stream.write('\n{"type":"assistant","message":{"content":"Done.","usage":{"input_tokens":250000}}}\n')
        with self.subTest("completion"):
            result = self.invoke("stop", "done-gate", transcript_path=str(self.transcript))
            self.assertIn("no evidence", result.stderr, result)
        result = self.invoke("post-tool-use", "context-guard", tool_name="Read", transcript_path=str(self.transcript))
        self.assertIn("250000", result.stdout, result)
        self.assertEqual(int((self.state / "context-guard/state/s1.size").read_text()), self.transcript.stat().st_size)
        link = self.home / "link"
        link.symlink_to(self.transcript)
        self.assertEqual(self.invoke("stop", "done-gate", transcript_path=str(link)).returncode, 0)

    def test_earlier_assistant(self):
        with self.transcript.open("w") as stream:
            stream.write('{"type":"assistant","message":{"content":"Done.","usage":{"input_tokens":250001}}}\n')
            stream.write('{"type":"attachment","data":"' + 'x' * (2 * 1024 * 1024) + '"}\n')
        path = str(self.transcript)
        self.assertIn("no evidence", self.invoke("stop", "done-gate", transcript_path=path).stderr)
        self.assertIn("250001", self.invoke("post-tool-use", "context-guard", transcript_path=path).stdout)
        self.assertFalse(self.invoke("post-tool-use", "context-guard", transcript_path=path).stdout)

    def test_attachment_cannot_impersonate_assistant(self):
        self.transcript.write_text(
            '{"type":"assistant","message":{"content":"Done.","usage":{"input_tokens":250002}}}\n'
            + json.dumps(dict(type="attachment", data="x" * 1080000, role="assistant", nested=dict(type="assistant")))
            + '\n' + json.dumps(dict(type="attachment", label="assistant")) + '\n')
        self.assert_done_and_usage("250002")

    def test_assistant_across_three_windows(self):
        content = [dict(type="thinking", thinking="x" * 2300000), dict(type="text", text="Done.")]
        message = dict(content=content, usage=dict(input_tokens=250003))
        self.transcript.write_text(json.dumps(dict(type="assistant", message=message)) + '\n')
        self.assert_done_and_usage("250003")

    def test_assistant_record_limit(self):
        content = [dict(type="thinking", thinking=""), dict(type="text", text="Done.")]
        message = dict(content=content, usage=dict(input_tokens=250003))
        row = json.dumps(dict(type="assistant", message=message)).encode()
        limit = 16 * 1024 * 1024
        row = row.replace(b'"thinking": ""', b'"thinking": "' + b'x' * (limit - len(row)) + b'"')
        self.assertEqual(len(row), limit)
        self.transcript.write_bytes(row + b'\n')
        self.assert_done_and_usage("250003")
        older = b'{"type":"assistant","message":{"content":"Done.","usage":{"input_tokens":250005}}}\n'
        for prefix in (b'', older):
            with self.subTest(older=bool(prefix)):
                (self.state / "context-guard/state/s1.size").unlink()
                self.transcript.write_bytes(prefix + row + b' \n')
                path = str(self.transcript)
                stop = self.invoke("stop", "done-gate", transcript_path=path)
                guard = self.invoke("post-tool-use", "context-guard", transcript_path=path)
                self.assertEqual((stop.returncode, guard.returncode, guard.stdout), (0, 0, ""))

    def test_latest_assistant_usage(self):
        older = dict(type="assistant", message=dict(usage=dict(input_tokens=250005)))
        padding = dict(type="attachment", data="x" * 1100000)
        info = dict(last_token_usage=dict(input_tokens=5))
        for latest, expected in [
            (dict(type="assistant", message={}), ""),
            (dict(type="assistant", message=dict(usage="bad")), ""),
            (dict(type="assistant", message=dict(usage=None)), ""),
            (dict(type="attachment", message=dict(usage=dict(input_tokens=5))), "250005"),
            (dict(type="attachment", payload=dict(type="token_count", info=info)), "250005"),
            (dict(type="event_msg", payload=dict(type="other", info=info)), "250005"),
        ]:
            for inside in (True, False):
                with self.subTest(latest=latest, inside=inside):
                    size = self.state / "context-guard/state/s1.size"
                    size.unlink(missing_ok=True)
                    rows = [padding, older, latest] if inside else [older, latest, padding]
                    self.transcript.write_text("\n".join(map(json.dumps, rows)))
                    result = self.invoke("post-tool-use", "context-guard", transcript_path=str(self.transcript))
                    self.assertEqual(result.returncode, 0, result)
                    self.assertEqual(int(size.read_text()), self.transcript.stat().st_size)
                    if expected:
                        self.assertIn(expected, result.stdout, result)
                    else:
                        self.assertFalse(result.stdout, result)

    def assert_done_and_usage(self, tokens):
        path = str(self.transcript)
        with self.subTest("completion"):
            result = self.invoke("stop", "done-gate", transcript_path=path)
            self.assertEqual(result.returncode, 2, result)
            self.assertIn("no evidence", result.stderr, result)
        result = self.invoke("post-tool-use", "context-guard", transcript_path=path)
        self.assertIn(tokens, result.stdout, result)

    def test_codex_usage_before_large_output(self):
        payload = dict(type="token_count", info=dict(last_token_usage=dict(input_tokens=250004)))
        self.transcript.write_text(json.dumps(dict(type="event_msg", payload=payload)) + '\n'
                                   + json.dumps(dict(type="function_call_output", output="x" * 1100000)))
        result = self.invoke("post-tool-use", "context-guard", transcript_path=str(self.transcript))
        self.assertIn("250004", result.stdout, result)

    def test_read_images(self):
        def read(name):
            path = self.repo / name
            path.touch()
            return dict(type="tool_use", name="Read", input=dict(file_path=str(path)))

        def line(role, content):
            return json.dumps(dict(type=role, message=dict(content=content)))

        mentioned = self.repo / "mentioned.png"
        mentioned.touch()
        self.transcript.write_text("\n".join([
            line("assistant", [read("previous.png")]), line("user", "next"),
            line("assistant", [read("first.png"), read("more recent.JPG"), read("notes.txt")]),
            line("user", [dict(type="tool_result", content=str(mentioned))]),
            line("assistant", [dict(type="text", text=f"Should I open {mentioned}?")])]))
        result = self.invoke("stop", "done-gate", transcript_path=str(self.transcript))
        self.assertEqual(result.returncode, 0, result)
        request = json.loads((self.home / "ask-check").read_text())
        self.assertEqual(request.get("images"), [str(self.repo / s) for s in ("more recent.JPG", "first.png")])
        self.assertTrue(request["imagesBestEffort"])

    def test_prompt_limits(self):
        images = [self.repo / f"{i}.png" for i in range(5)]
        for path in images:
            path.touch()
        secret = self.home / "outside.jpg"
        secret.touch()
        link = self.repo / "link.jpg"
        link.symlink_to(secret)
        large = self.repo / "large.png"
        with large.open("wb") as image:
            image.truncate(4194305)
        prompt = "Consider " + " ".join(map(str, [*images, link, large, images[-1]]))
        result = self.invoke("user-prompt-submit", "prompt-sort", prompt=prompt)
        self.assertEqual(result.returncode, 0, result)
        request = json.loads((self.home / "prompt-sort").read_text())
        self.assertEqual(request["images"], list(map(str, images[:0:-1])))
        self.assertTrue(request["imagesBestEffort"])


unittest.main(verbosity=2)
