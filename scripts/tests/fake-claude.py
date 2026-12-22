"""A stand-in for Claude Code's screen, for mac-agent.test.sh. Runs in a tmux pane and calls no model.

fake-claude.py DIR ARGS...: keeps ~/.claude/sessions/<pid>.json and draws an input box, both from files in DIR: status (busy, idle,
waiting, or an empty line), above (lines over the box), draft (text someone typed), dim (a suggested prompt), nobox. What is typed
lands in the box; Enter sends it to DIR/sent. Every key is in DIR/keys. DIR/exit ends it. DIR/args gets one line of arguments per start.
"""
import json
import os
import select
import sys
import termios
import time
import tty

d, args = sys.argv[1], sys.argv[2:]
home = os.path.join(os.environ["HOME"], ".claude/sessions")
os.makedirs(home, exist_ok=True)
with open(f"{d}/args", "a") as f:
    f.write(json.dumps(args) + "\n")
with open(f"{d}/gitenv", "a") as f:
    f.write(os.environ.get("GIT_CONFIG_GLOBAL", "unset") + "\n")
session = args[args.index("--resume" if "--resume" in args else "--session-id") + 1]
me, text, last, stamp = f"{home}/{os.getpid()}.json", "", None, 0


def read(name, default=""):
    try:
        with open(f"{d}/{name}", encoding="utf-8") as f:
            return f.read().rstrip("\n")
    except OSError:
        return default


tty.setraw(0, termios.TCSANOW)
while not os.path.exists(f"{d}/exit"):
    if select.select([0], [], [], 0.05)[0]:
        got = os.read(0, 4096).decode("utf-8", "replace")
        with open(f"{d}/keys", "a") as f:
            f.write(got)
        for c in got:
            if c == "\r":
                with open(f"{d}/sent", "a") as f:
                    f.write(text + "\n")
                text = ""
            elif c >= " ":
                text += c
    look = (read("status", "idle"), read("above"), read("draft"), read("dim"), os.path.exists(f"{d}/nobox"), text)
    if look == last:
        continue
    if last is None or look[0] != last[0]:
        stamp = time.time_ns()
    last = look
    with open(me + ".new", "w") as f:
        json.dump({"pid": os.getpid(), "sessionId": session, "status": look[0], "statusUpdatedAt": stamp}, f)
    os.replace(me + ".new", me)
    out = look[1].split("\n")
    if not look[4]:
        hint = f"\x1b[7m{look[3][:1]}\x1b[0m\x1b[2m{look[3][1:]}\x1b[0m" if look[3] and not text else ""
        out += ["\u2500" * 60, "\u276f " + look[2] + text + hint, "\u2500" * 60, "  ? for shortcuts"]
    sys.stdout.write("\x1b[2J\x1b[H" + "\r\n".join(out))
    sys.stdout.flush()
os.unlink(me)
