#!/usr/bin/env python3
"""Reads what the Mac box's Claude session is doing. Prints tab-separated fields; types nothing, writes nothing.

agent-screen.py state SESSIONS_DIR SESSION_ID < `tmux capture-pane -e -p`   ->  STATE  INPUT  RESET  STAMP
  STATE  busy, asking (a question is on screen), limited (a usage limit ended the turn), idle, unknown (can't tell)
  INPUT  empty, draft (someone typed there), none (no input box)
  RESET  for limited: when the limit resets (epoch), 0 when the message gives no time
  STAMP  changes whenever the session's status does
agent-screen.py box < capture                  ->  the text in the input box, without spaces
agent-screen.py hook < a hook's JSON           ->  session id, source, transcript path

Whether a turn runs comes from Claude's own record, ~/.claude/sessions/<pid>.json: the screen alone can't say. The same
rules as aw-meta (src/Meta/Aw.Meta.Core: UsagePane, UsageLimitParser, StyledCapture), which can't run here without a team.
"""
import glob
import json
import os
import re
import sys
from datetime import datetime, timedelta, timezone

PROMPT, RULE, SAYS = "\u276f", "\u2500", "\u23fa"
LIMIT = re.compile(r"^[^A-Za-z0-9]*(?:you['\u2019]ve\s+hit\s+your\s+[A-Za-z0-9 ._-]*?\s*limit|(?:claude\s+)?usage\s+limit\s+reached)", re.I)
RESET = re.compile(r"\bresets?\b(?:\s+at)?\s*(?:([A-Za-z]{3})[a-z]*\.?\s+(\d{1,2})(?:st|nd|rd|th)?\s*(?:,|at)?\s*)?(\d{1,2})(?::(\d{2}))?\s*([ap])m\b(?:\s*\(([^)]*)\))?", re.I)
ESCAPE = re.compile(r"(\x1b\[[0-9;:?]*[ -/]*[@-~]|\x1b\][^\x07\x1b]*(?:\x07|\x1b\\)|\x1b.)")
MONTHS = ["jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec"]


def styled(codes, dim, rev):
    i = 0
    while i < len(codes):
        c = codes[i]
        if c in ("38", "48", "58"):  # a color: the numbers after it are no styles
            i += 4 if codes[i + 1:i + 2] == ["2"] else 2
        elif c in ("", "0"):
            dim = rev = False
        elif c in ("2", "22"):
            dim = c == "2"
        elif c in ("7", "27"):
            rev = c == "7"
        i += 1
    return dim, rev


def rows(capture):
    """[(text, looks)]: looks has one letter per visible character: d dim, r reverse video, p plain."""
    out, text, looks, dim, rev = [], "", "", False, False
    for part in ESCAPE.split(capture.replace("\r", "")):
        if part.startswith("\x1b"):
            if part.startswith("\x1b[") and part.endswith("m"):
                dim, rev = styled(part[2:-1].split(";"), dim, rev)
            continue
        for ch in part:
            if ch == "\n":
                out.append((text.rstrip(), looks))
                text = looks = ""
            elif ch >= " ":
                if not ch.isspace() and (text or ch != PROMPT):
                    looks += "d" if dim else "r" if rev else "p"
                text += ch
    return out + [(text.rstrip(), looks)]


def box(lines):
    """(row of the input box, its text without spaces), or (-1, "") when there is none. Dim text is Claude's suggestion."""
    for at in range(len(lines) - 1, 0, -1):
        if not (lines[at][0].startswith(PROMPT) and lines[at - 1][0].startswith(RULE)):
            continue
        end = next((i for i in range(at + 1, len(lines)) if lines[i][0].startswith(RULE)), -1)
        if end < 0:
            continue
        looks = "".join(row[1] for row in lines[at:end])
        if not (looks[1:] if len(looks) > 1 and looks[0] == "r" else looks).strip("d"):
            return at, ""
        return at, re.sub(r"\s", "", "".join(row[0] for row in lines[at:end]))[1:]
    return -1, ""


def reset_at(text):
    m = RESET.search(text)
    if not m:
        return 0
    month, day, hour, minute, half, zone = m.groups()
    if not 1 <= int(hour) <= 12 or int(minute or 0) > 59:
        return 0
    try:
        tz = None
        if zone:
            from zoneinfo import ZoneInfo
            tz = ZoneInfo(zone.strip())
        here = datetime.now(timezone.utc).astimezone(tz)
        wall = here.replace(hour=int(hour) % 12 + (12 if half.lower() == "p" else 0), minute=int(minute or 0), second=0, microsecond=0)
        if month:
            at = wall.replace(month=MONTHS.index(month.lower()) + 1, day=int(day))
            return int((at.replace(year=at.year + 1) if at < here - timedelta(days=1) else at).timestamp())
        return int(min((wall + timedelta(days=d) for d in (-1, 0, 1)), key=lambda a: abs(a - here)).timestamp())
    except Exception:  # an unknown zone or date: the caller tries again every 15 minutes
        return 0


def record(folder, session):
    for path in glob.glob(os.path.join(folder, "*.json")):
        try:
            with open(path, encoding="utf-8") as f:
                r = json.load(f)
            if r.get("sessionId") != session:
                continue
            os.kill(int(r["pid"]), 0)
            return str(r.get("status") or ""), str(r.get("statusUpdatedAt") or r.get("updatedAt") or 0)
        except (OSError, ValueError, KeyError, TypeError, AttributeError):
            continue
    return "", "0"


def state(folder, session, capture):
    status, stamp = record(folder, session)
    lines = rows(capture)[-80:]
    at, text = box(lines)
    entry = "none" if at < 0 else "draft" if text else "empty"
    if status not in ("idle", "shell"):
        return {"busy": "busy", "waiting": "asking"}.get(status, "unknown"), entry, 0, stamp
    hit = max((i for i, row in enumerate(lines) if LIMIT.match(row[0])), default=-1)
    if hit >= 0 and not any(row[0].lstrip().startswith((SAYS, "> ")) for row in lines[hit + 1:]):
        line, after = lines[hit][0], lines[hit + 1][0] if hit + 1 < len(lines) else ""
        return "limited", entry, reset_at(line) or (0 if after.startswith((RULE, PROMPT)) else reset_at(line + " " + after)), stamp
    return "idle" if at >= 0 else "asking", entry, 0, stamp


def main():
    mode = sys.argv[1] if len(sys.argv) > 1 else ""
    data = sys.stdin.buffer.read().decode("utf-8", "replace")
    if mode == "state":
        print(*state(sys.argv[2], sys.argv[3], data), sep="\t")
    elif mode == "box":
        print(box(rows(data))[1])
    elif mode == "hook":
        j = json.loads(data)
        print(*(re.sub(r"[\t\r\n]", " ", str(j.get(k) or "-")) for k in ("session_id", "source", "transcript_path")), sep="\t")
    else:
        sys.exit(2)


main()
