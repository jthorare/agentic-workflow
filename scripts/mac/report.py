#!/usr/bin/env python3
"""scripts/mac/report.py: what the Mac box says about a run, from the CTRF files xUnit writes.

  report.py list DIR            the failed tests, one name per line, sorted
  report.py counts DIR          "N passed, M skipped, K failed", or "no tests ran"
  report.py table DIR           a Markdown table of the failed tests: name, file:line, message
  report.py scrub FILE          rewrite FILE in place without home paths, user and host names, emails, ids and addresses
  report.py blank PNG           exit 0 when nearly every row of the picture is the same (nothing was drawn)

A test's name and message come from the code under test and end up in a public comment, so they are cut, put in code spans
and can't mention anyone or close the span.
"""
import getpass, glob, json, os, re, socket, struct, sys, zlib


def tests(folder):
    for path in sorted(glob.glob(os.path.join(folder, "**", "*.ctrf*"), recursive=True)):
        try:
            with open(path, encoding="utf-8") as f:
                yield from json.load(f)["results"]["tests"]
        except (OSError, ValueError, KeyError, TypeError):
            continue


def failed(folder):
    return {str(t.get("name", "?")): t for t in tests(folder) if t.get("status") == "failed"}


def span(text, limit):
    text = re.sub(r"\s+", " ", str(text or "")).strip()
    text = text.replace("`", "'").replace("|", "/").replace("@", "@\u200b")
    return "`" + (text[:limit] + ("…" if len(text) > limit else "") or "-") + "`"


def table(folder, rows=100):
    reds = failed(folder)
    print("| Failed test | Where | Message |\n|---|---|---|")
    for name in sorted(reds)[:rows]:
        t = reds[name]
        where = re.sub(r"^.*/(?=(?:src|tests)/)", "", str(t.get("filePath") or ""))
        print("| %s | %s | %s |" % (span(name, 200), span("%s:%s" % (where, t.get("line") or "?") if where else "-", 200), span(t.get("message"), 200)))
    if len(reds) > rows:
        print("\n%d more failed tests are not listed." % (len(reds) - rows))


def scrub(text):
    rules = [(re.escape(os.path.expanduser("~")) + r"[^\s)\"'`|]*", "<local>"),
             (r"(?:/Users/|/home/|/private/(?:tmp|var)/|/var/folders/)[^\s)\"'`|]*", "<local>"),
             (r"\b(?:gh[pousr]_|github_pat_|sk-)[A-Za-z0-9_-]{20,}", "<token>"),
             (r"-----BEGIN [A-Z ]*PRIVATE KEY-----[\s\S]*?(?:-----END [A-Z ]*PRIVATE KEY-----|\Z)", "<key>"),
             (r"[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+\.[A-Za-z0-9.-]+", "<email>"),
             (r"\b[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\b", "<id>"),
             (r"\b[0-9A-F]{8}-[0-9A-F]{16}\b", "<id>"),
             (r"\b(?!127\.0\.0\.1\b)(?:\d{1,3}\.){3}\d{1,3}\b", "<address>")]
    names = {socket.gethostname(), socket.gethostname().split(".")[0]}
    try:
        names.add(getpass.getuser())
    except (KeyError, OSError):  # an account with no name has none to hide
        pass
    for name in names:
        if len(name) > 3:
            rules.append((r"(?<![\w-])" + re.escape(name) + r"(?![\w-])", "<local>"))
    for pattern, new in rules:
        text = re.sub(pattern, new, text)
    return text


def blank(path):
    with open(path, "rb") as f:
        data = f.read()
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        return False
    pos, packed, size = 8, b"", None
    while pos + 8 <= len(data):
        n, kind = struct.unpack(">I4s", data[pos:pos + 8])
        body = data[pos + 8:pos + 8 + n]
        if kind == b"IHDR":
            w, h, depth, color = struct.unpack(">IIBB", body[:10])
            size = (h, (w * depth * {0: 1, 2: 3, 3: 1, 4: 2, 6: 4}[color] + 7) // 8 + 1)
        elif kind == b"IDAT":
            packed += body
        pos += n + 12
    raw = zlib.decompress(packed)
    h, stride = size
    rows = [raw[i * stride + 1:(i + 1) * stride] for i in range(h)]
    flat = sum(1 for i in range(1, h) if rows[i] == rows[i - 1] or not any(rows[i]))
    return flat > 0.94 * h  # the status bar and the home bar are about 4% of the rows


def main(argv):
    if len(argv) != 3:
        sys.exit(__doc__)
    what, arg = argv[1:]
    if what == "list":
        print("\n".join(sorted(failed(arg))))
    elif what == "counts":
        c = {}
        for t in tests(arg):
            c[t.get("status")] = c.get(t.get("status"), 0) + 1
        skipped = sum(n for k, n in c.items() if k not in ("passed", "failed"))
        print("%d passed, %d skipped, %d failed" % (c.get("passed", 0), skipped, c.get("failed", 0)) if c else "no tests ran")
    elif what == "table":
        table(arg)
    elif what == "scrub":
        with open(arg, encoding="utf-8", errors="replace") as f:
            text = scrub(f.read())
        with open(arg, "w", encoding="utf-8") as f:
            f.write(text)
    elif what == "blank":
        try:
            sys.exit(0 if blank(arg) else 1)
        except (OSError, KeyError, TypeError, struct.error, zlib.error):
            sys.exit(1)
    else:
        sys.exit(__doc__)


if __name__ == "__main__":
    main(sys.argv)
