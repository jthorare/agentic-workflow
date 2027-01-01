"""Write packet.json, the manifest /system-design-video reads. Re-runnable; reads what is on disk, invents nothing. Exit 0 on success; 1 with a message on bad arguments or a packet without tdd.html.
Usage: write_packet.py <packet-dir> --slug <slug> --title "<title>" [--repo owner/name] [--shared-file <glob>]...
Layout (see SKILL.md): tdd.html, product-design.html (or <persona>.html), tdd-share.html + deck.html + share/story.json (build_share.py),
diagrams/<key>.mmd + <key>.svg, status.md, prs/pr-NN.md.
Every card needs ## Proof of Completion with an objective criterion (subjective optional); without one it exits 1 and writes nothing.
A check hint in a criterion is display text and is never run.
When PR cards declare mission stage fields (deps, writes, size, merge_suggest), also runs lint_mission.py checks and writes plan/tasks.json, plan/mission.json and plan/decisions.json, and records them in packet.json.
Packets without mission stage fields still build without writing plan/ stage files.
Also writes doc.md next to packet.json: the design-doc convention (docs/conventions/design-docs.md), id <slug>-tdd, generated from packet.json (front matter generated + source-sha256),
with sections, a Ph<n> per PR card, a REQ-<n> per EARS criterion in tdd.html (an li/p/td/th that starts with When/While/Where/If/The and holds "shall") and a TP-<n> per list item or table row under a card's ## Tests / ## Test plan.
After the PR phases it always adds the three closing phases, the performance sweep, the bug sweep and the post-ship audit, each with its exit check and a TP row
(skills/_shared/closing-sweeps.md holds the same text). Sections come from the TDD's <section id="..."> blocks, in document order, each with its heading
and the diagram keys it embeds; a TDD whose first section is not <section id="roi"> (the ROI plan, skills/_shared/roi-analysis.md) gets a warning on stderr."""
import hashlib
import importlib.util
import json
import os
import re
import sys
import tempfile

_HERE = os.path.dirname(os.path.abspath(__file__))
_LINT_SPEC = importlib.util.spec_from_file_location("lint_mission", os.path.join(_HERE, "lint_mission.py"))
lint_mission = importlib.util.module_from_spec(_LINT_SPEC)
_LINT_SPEC.loader.exec_module(lint_mission)
_CARDS_SPEC = importlib.util.spec_from_file_location("packet_cards", os.path.join(_HERE, "packet_cards.py"))
packet_cards = importlib.util.module_from_spec(_CARDS_SPEC)
_CARDS_SPEC.loader.exec_module(packet_cards)

MISSION_TRIGGER_KEYS = ("deps", "writes", "merge_suggest")
NONE_MARKERS = frozenset({"none", "(none)", "n/a", "(n/a)", "(optional)", "-"})


def atomic_write_text(path, content):
    parent = os.path.dirname(os.path.abspath(path))
    os.makedirs(parent, exist_ok=True)
    fd, tmp = tempfile.mkstemp(prefix=".tmp-", dir=parent)
    try:
        with os.fdopen(fd, "w", encoding="utf-8") as fh:
            fh.write(content)
        os.replace(tmp, path)
    except Exception:
        try:
            os.unlink(tmp)
        except OSError:
            pass
        raise


def parse_args(argv):
    opts = {"--slug": None, "--title": None, "--repo": None}
    shared_files = []
    pos = []
    i = 0
    while i < len(argv):
        a = argv[i]
        if a in opts:
            if i + 1 >= len(argv):
                sys.exit(f"{a} needs a value")
            opts[a] = argv[i + 1]
            i += 2
        elif a == "--shared-file":
            if i + 1 >= len(argv):
                sys.exit("--shared-file needs a glob")
            shared_files.append(argv[i + 1])
            i += 2
        elif a.startswith("--"):
            sys.exit(__doc__)
        else:
            pos.append(a)
            i += 1
    if len(pos) != 1:
        sys.exit(__doc__)
    return pos[0], opts["--slug"], opts["--title"], opts["--repo"], shared_files


target_dir, slug_opt, title_opt, repo, shared_files = parse_args(sys.argv[1:])
root = os.path.abspath(target_dir)
if not os.path.isdir(root):
    sys.exit(f"{root}: not a directory")
rel = lambda *p: os.path.join(*p)
exists = lambda p: os.path.exists(os.path.join(root, p))

PERSONA = {"tdd.html": "engineering", "product-design.html": "product-design"}
SHARE = {"tdd-share.html": "share", "deck.html": "deck"}  # build_share.py output: top-level keys, not personas (no film of a deck)
personas = {}
for f in sorted(os.listdir(root)):
    if f.endswith(".html") and not f.endswith(".src.html") and f not in SHARE:  # *.src.html is build_page.py input, not a page
        personas[PERSONA.get(f, f[:-5])] = {"page": f}
if "tdd.html" not in {v["page"] for v in personas.values()}:
    sys.exit("packet has no tdd.html")

diagrams = {}
dd = os.path.join(root, "diagrams")
for f in sorted(os.listdir(dd)) if os.path.isdir(dd) else []:
    if f.endswith(".mmd"):
        key = f[:-4]
        if key in diagrams:
            sys.exit(f"diagrams/{key}.mmd and diagrams/{key}.diagram.json both exist; keep one")
        diagrams[key] = {"mmd": rel("diagrams", f), "svg": rel("diagrams", key + ".svg") if exists(rel("diagrams", key + ".svg")) else None}
    elif f.endswith(".diagram.json"):  # a format spec (skills/_shared/diagram-formats.md): no mermaid source, so "mmd" is null
        key = f[: -len(".diagram.json")]
        if key in diagrams:
            sys.exit(f"diagrams/{key}.mmd and diagrams/{f} both exist; keep one")
        try:
            fmt = json.load(open(os.path.join(dd, f), encoding="utf-8")).get("format")
        except (ValueError, OSError):
            fmt = None
        diagrams[key] = {"spec": rel("diagrams", f), "format": fmt, "mmd": None, "svg": rel("diagrams", key + ".svg") if exists(rel("diagrams", key + ".svg")) else None}

tdd = open(os.path.join(root, "tdd.html"), encoding="utf-8").read()
sections = []
for m in re.finditer(r"""<section\b[^>]*\bid=(["'])(.+?)\1[^>]*>(.*?)</section>""", tdd, re.S):  # id="x" or id='x'
    sid, body = m.group(2), m.group(3)
    h = re.search(r"<h2[^>]*>(.*?)</h2>", body, re.S)
    title = re.sub(r"<[^>]+>", "", h.group(1)).strip() if h else sid
    keys = [k for k in re.findall(r'diagrams/([\w.-]+?)\.svg', body) if k in diagrams]
    sections.append({"id": sid, "title": title, "anchor": "#" + sid, "diagrams": list(dict.fromkeys(keys))})


def doc_id(slug_val, suffix="-tdd"):  # the TDD's id is <slug>-tdd, so it never collides with officeHours' <slug> plan
    s = re.sub(r"-+", "-", re.sub(r"[^a-z0-9-]", "-", slug_val.lower())).strip("-")
    room = 64 - len(suffix)
    if len(s) > room:
        cut = s[:room + 1].rfind("-")
        s = (s[:cut] if cut >= 3 else s[:room]).strip("-")
    return s + suffix if len(s) >= 3 else s


slug = slug_opt if slug_opt is not None else os.path.basename(root)
slug_id = doc_id(slug)
if len(slug_id) < 3:
    sys.exit(f"slug {slug!r} gives the doc id {slug_id!r}, under 3 characters; pass a longer --slug")
if repo is not None and not re.fullmatch(r"[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+", repo):
    sys.exit(f"--repo {repo!r}: expected owner/name")

prs = sorted(
    (f for f in os.listdir(os.path.join(root, "prs"))),
    key=lambda f: [int(t) if t.isdigit() else t for t in re.split(r"(\d+)", f)],
) if os.path.isdir(os.path.join(root, "prs")) else []
pr_files = [rel("prs", f) for f in prs if re.fullmatch(r"pr-\d+\.md", f)]


def one_line(t):
    return re.sub(r"\s+", " ", t).strip()


def _strip_comment(val):
    return re.sub(r"(?:^|\s)#(?!\d).*$", "", val).strip()


def _parse_fm_scalar(fm, key):
    hit = re.search(rf"^{key}:[ \t]*(.*?)[ \t]*$", fm, re.M)
    if not hit:
        return None
    return _strip_comment(hit.group(1)).strip("\"'")


def _parse_fm_list(fm, key):
    """Parse an inline CSV/bracket list or YAML block list for a front-matter key. Returns (present, items)."""
    lines = fm.splitlines()
    for idx, line in enumerate(lines):
        m = re.match(rf"^{key}:[ \t]*(.*?)[ \t]*$", line)
        if not m:
            continue
        raw = _strip_comment(m.group(1))
        if raw:
            inner = raw
            if inner.startswith("[") and inner.endswith("]"):
                inner = inner[1:-1].strip()
            if not inner:
                return True, []
            items = [part.strip().strip("\"'") for part in inner.split(",") if part.strip().strip("\"'")]
            return True, items
        # Empty after `key:`: check for following indented YAML `- item` lines
        items = []
        j = idx + 1
        while j < len(lines):
            nxt = lines[j]
            if not nxt.strip() or nxt.lstrip().startswith("#"):
                j += 1
                continue
            bm = re.match(r"^[ \t]+-[ \t]+(.+?)[ \t]*$", nxt)
            if bm:
                val = _strip_comment(bm.group(1)).strip("\"'")
                if val:
                    items.append(val)
                j += 1
                continue
            break
        return True, items
    return False, []


def _parse_card_numbers(fm, key, name, allow_stage_prefix=False):
    for line in fm.splitlines():
        if re.match(rf"{key}[ \t]*:", line, re.I) and not line.startswith(f"{key}:"):
            sys.exit(f"{name}: {key}: {line.strip()} (write numbers: 1, 2)")
    list_hit = re.search(
        rf"^{key}:[^\n]*\n(?:[ \t]*(?:#[^\n]*)?\n)*([ \t]+[^ \t\n#][^\n]*|-[^\n]*)",
        fm,
        re.M,
    )
    if list_hit:
        sys.exit(f"{name}: {key}: {list_hit.group(1).strip()} (write numbers: 1, 2)")
    raw = _parse_fm_scalar(fm, key)
    if raw is None:
        return False, []
    stripped = raw.strip("[] ")
    nums = []
    if stripped and not (allow_stage_prefix and stripped.lower() in ("none", "null")):
        pat = r"(?:#|S)?\d+" if allow_stage_prefix else r"#?\d+"
        for part in (x.strip().strip("\"'") for x in stripped.split(",") if x.strip()):
            if not re.fullmatch(pat, part):
                sys.exit(f"{name}: {key}: {stripped} (write numbers: 1, 2)")
            nums.append(int(re.sub(r"^(?:#|S)", "", part)))
    return True, list(dict.fromkeys(nums))


def _parse_tests(body):
    rows, intests, infence, intable = [], False, False, False
    for ln in body.splitlines():
        if ln.startswith("```"):
            infence = not infence
            continue
        if infence:
            continue
        h = re.match(r"#{2,6}\s+(.*)", ln)
        if h:
            intests = bool(re.fullmatch(r"(tests?|test plan)", h.group(1).strip(), re.I))
            intable = False
            continue
        if not intests:
            continue
        li = re.match(r"\s*(?:[-*]|\d+\.)\s+(.*)", ln)
        if li:
            rows.append(li.group(1))
        elif ln.startswith("|"):
            if not intable:  # the header row of a pipe table is not a test row
                intable = True
            elif not re.match(r"\|[\s:|-]+\|?\s*$", ln):
                cells = re.split(r"(?<!\\)\|", ln.strip().strip("|"))
                rows.append(" - ".join(c.strip().replace("\\|", "|") for c in cells if c.strip()))
            continue
        intable = False
    return [one_line(r) for r in rows if one_line(r)]


_OUTSIDE_TICKS = r"(?=(?:[^`]*`[^`]*`)*[^`]*$)"  # only an even number of backticks may follow
_ARROW_RE = re.compile(r"\s(?:->|\u2192)\s" + _OUTSIDE_TICKS)
_COLON_RE = re.compile(r":\s" + _OUTSIDE_TICKS)
_CHECK_RE = re.compile(r"\s*\(check:\s*(.*)\)\s*\.?$", re.I)
_LABEL_RE = re.compile(r"^\*\*\s*(objective|subjective|deterministic check command)\b([^*]*)\*\*\s*(.*)$", re.I)
_NO_SUBJECTIVE_RE = re.compile(r"^`?(?:false|no|none)\b", re.I)


def _unticked(text):
    """The command inside text that is one backticked span and nothing else, or None."""
    m = re.fullmatch(r"`([^`]+)`\.?", text)
    return m.group(1).strip() if m else None


def _criterion(item, kind):
    """`<metric>: <baseline> -> <target> (check: <command>)`; anything else is an invariant. The hint is text, never run."""
    hint = None
    text = item
    m = _CHECK_RE.search(text)
    if m and text[:m.start()].strip():
        text, hint = text[:m.start()].strip(), m.group(1).strip()
        hint = _unticked(hint) or hint
    metric, baseline, target = text, "not proven", "holds at HEAD"
    arrow = _ARROW_RE.search(text)
    if arrow:
        left, right = text[:arrow.start()].strip(), text[arrow.end():].strip()
        colons = list(_COLON_RE.finditer(left))
        if colons and right:
            head, tail = left[:colons[-1].start()].strip(), left[colons[-1].end():].strip()
            if head and tail:
                metric, baseline, target = head, tail, right
    out = {"metric": metric, "baseline": baseline, "target": target, "kind": kind}
    hint = hint or _unticked(text)
    if hint:
        out["displayCheckHint"] = hint
    return out


def _parse_proof_of_completion(body):
    """Parse ## Proof of Completion: ### Objective / ### Subjective lists, inline objective:/subjective: items, and
    labelled items such as **Objective before -> after metric 1 (cost):** text. Returns (objective, subjective, criteria)."""
    objective, subjective, criteria = [], [], []
    command = None
    in_proof = False
    section = None
    infence = False

    def add(kind, val):
        val = one_line(val)
        if not val or val.lower() in NONE_MARKERS:
            return
        (objective if kind == "objective" else subjective).append(val)
        criteria.append(_criterion(val, kind))

    for ln in body.splitlines():
        if ln.startswith("```"):
            infence = not infence
            continue
        if infence:
            continue
        h2 = re.match(r"^##\s+(.*)", ln)
        if h2:
            in_proof = bool(re.fullmatch(r"proof of completion", h2.group(1).strip(), re.I))
            section = None
            continue
        if not in_proof:
            continue
        h3 = re.match(r"^#{3,6}\s+(.*)", ln)
        if h3:
            sub = h3.group(1).strip().lower()
            if sub.startswith("objective"):
                section = "objective"
            elif sub.startswith("subjective"):
                section = "subjective"
            else:
                section = None
            continue
        li = re.match(r"^\s*(?:[-*]|\d+\.)\s+(.*)", ln)
        item = li.group(1).strip() if li else ln.strip()
        label = _LABEL_RE.match(item)
        # why: the colon closes the label, inside the bold or right after it
        if label and (label.group(2).rstrip().endswith(":") or label.group(3).startswith(":")):
            kind, val = label.group(1).lower(), label.group(3).lstrip(":").strip()
            if kind == "deterministic check command":
                command = _unticked(one_line(val)) or one_line(val) or None
            elif not (kind == "subjective" and _NO_SUBJECTIVE_RE.match(val)):
                add(kind, val)
            continue
        inline = re.match(r"^(?:\*\*)?(objective|subjective)(?:\*\*)?\s*:\s*(.+)$", item, re.I)
        if inline:
            kind = inline.group(1).lower()
            if not (kind == "subjective" and _NO_SUBJECTIVE_RE.match(inline.group(2))):
                add(kind, inline.group(2))
        elif li and section:
            add(section, item)
    if command:
        for c in criteria:
            if c["kind"] == "objective":
                c.setdefault("displayCheckHint", command)
    return objective, subjective, criteria


def _parse_decisions_and_goal(status_path, fallback_goal):
    decisions = []
    seen = set()
    goal = None
    if os.path.isfile(status_path):
        text = open(status_path, encoding="utf-8").read()
        infence = False
        in_goal = False
        for ln in text.splitlines():
            if ln.startswith("```"):
                infence = not infence
                continue
            if infence:
                continue
            h = re.match(r"^#{1,6}\s+(.*)", ln)
            if h:
                in_goal = h.group(1).strip().lower() == "goal"
                continue
            if in_goal and not goal and ln.strip():
                goal = one_line(ln.lstrip("-* ").strip())
                in_goal = False
            mg = re.match(r"^(?:\*\*)?Goal(?:\*\*)?:\s*(.+)$", ln.strip())
            if mg and not goal:
                goal = one_line(mg.group(1))
            # Table row: | D1 | decision text |
            mt = re.match(r"^\|\s*(?:\*\*)?(D\d+)(?:\*\*)?\s*\|\s*(.+?)\s*\|", ln.strip())
            if mt:
                did, dtext = mt.group(1), one_line(mt.group(2))
                if did not in seen and dtext and not re.fullmatch(r"[-:| ]+", dtext):
                    seen.add(did)
                    decisions.append({"id": did, "text": dtext})
                continue
            # Bullet or line: - D1: text | - **D1:** text | - **D1** — text | D1: text
            mb = re.match(
                r"^(?:[-*]\s+)?(?:\*\*)?(D\d+)(?:[:.\u2014\u2013]\*\*|(?:\*\*)?\s*(?:[:.\u2014\u2013]|-\s))\s*(.+)$",
                ln.strip(),
            )
            if mb:
                did, dtext = mb.group(1), one_line(mb.group(2))
                if did not in seen and dtext:
                    seen.add(did)
                    decisions.append({"id": did, "text": dtext})
    return decisions, goal or one_line(fallback_goal)


def parse_cards(paths):
    parsed = []
    for p in paths:
        n = int(re.search(r"pr-(\d+)\.md$", p).group(1))
        md = open(os.path.join(root, p), encoding="utf-8").read()
        fm, body = "", md
        m = re.match(r"\A---\n(.*?)\n---\n", md, re.S)
        if m:
            fm, body = m.group(1), md[m.end():]
        name = os.path.basename(p)
        title = _parse_fm_scalar(fm, "title") or ""
        if not title:
            h = re.search(r"^#\s+(.+?)\s*$", body, re.M)
            title = re.sub(r"^PR\s+\d+\s*:\s*", "", h.group(1)).strip() if h else f"PR {n}"
        change = _parse_fm_scalar(fm, "change") or ""
        if not change:
            s = re.search(r"^##\s+Summary[ \t]*\n(?:[ \t]*\n)*([^\n]+)", body, re.M)
            line = s.group(1).strip() if s else ""
            change = "" if line.startswith("#") else line

        has_needs, needs = _parse_card_numbers(fm, "needs", name, allow_stage_prefix=False)
        has_deps, deps = _parse_card_numbers(fm, "deps", name, allow_stage_prefix=True)
        if has_needs and has_deps and set(needs) != set(deps):
            sys.exit(f"{name}: needs ({needs}) and deps ({deps}) disagree; keep them identical or use deps")
        effective_deps = deps if has_deps else needs

        has_writes, writes = _parse_fm_list(fm, "writes")
        size_raw = _parse_fm_scalar(fm, "size")
        has_size = size_raw is not None
        merge_raw = _parse_fm_scalar(fm, "merge_suggest")
        has_merge = merge_raw is not None
        milestone = _parse_fm_scalar(fm, "milestone") or "Main"
        tests = _parse_tests(body)
        objective, subjective, criteria = _parse_proof_of_completion(body)

        parsed.append({
            "pr": p,
            "name": name,
            "number": n,
            "title": one_line(title),
            "change": change,
            "needs": effective_deps,
            "has_deps": has_deps,
            "deps": deps,
            "has_writes": has_writes,
            "writes": writes,
            "has_size": has_size,
            "size": size_raw or "",
            "has_merge": has_merge,
            "merge_suggest": merge_raw,
            "milestone": milestone,
            "tests": tests,
            "objective": objective,
            "subjective": subjective,
            "proof_criteria": criteria,
        })

    by_num = {c["number"]: c for c in parsed}
    for c in parsed:
        name = c["name"]
        for dep in c["needs"]:
            if dep == c["number"]:
                sys.exit(f"{name}: needs: {dep} (cannot need itself)")
            if dep not in by_num:
                sys.exit(f"{name}: needs: {dep} (no such card)")

    # Cycle detection naming all members and path
    node_keys = [f"S{c['number']}" for c in parsed]
    key_to_name = {f"S{c['number']}": c["name"] for c in parsed}
    deps_graph = {f"S{c['number']}": [f"S{d}" for d in c["needs"]] for c in parsed}
    cycles = lint_mission.find_cycles(node_keys, deps_graph)
    if cycles:
        members, path = cycles[0]
        named = ", ".join(f"{m} ({key_to_name[m]})" for m in members)
        sys.exit(f"PKT-GRAPH-002: cycle involving {named}: {' -> '.join(path)}")

    waves = lint_mission.compute_waves(node_keys, deps_graph)
    for c in parsed:
        c["wave"] = waves[f"S{c['number']}"]
    return parsed


def build_mission_plan(parsed_cards, manifest_title):
    """Build and validate plan/tasks.json, plan/mission.json, plan/decisions.json if mission fields are used."""
    any_mission = any(
        c["has_deps"] or c["has_writes"] or c["has_merge"]
        for c in parsed_cards
    )
    if not any_mission:
        for stale in ("tasks.json", "mission.json", "decisions.json"):
            stale_path = os.path.join(root, "plan", stale)
            if os.path.isfile(stale_path):
                os.unlink(stale_path)
        return None

    missing_errors = []
    for c in parsed_cards:
        problems = []
        if c["number"] < 1:
            problems.append("card number must be >= 1")
        if not c["has_deps"]:
            problems.append("deps")
        if not c["has_writes"] or not c["writes"]:
            problems.append("writes")
        if not c["has_size"] or c["size"] not in lint_mission.VALID_SIZES:
            problems.append("size (XS|S|M|L|XL)")
        if c["has_merge"] and c["merge_suggest"] not in lint_mission.VALID_MERGE:
            problems.append(f"merge_suggest ({c['merge_suggest']!r}; expected 'me' or 'auto')")
        if problems:
            missing_errors.append(f"{c['pr']}: missing or invalid {', '.join(problems)}")

    if missing_errors:
        sys.exit("stage plan incomplete; wrote no plan/ files:\n" + "\n".join(f"  - {e}" for e in missing_errors))

    workstreams = []
    ws_by_title = {}
    for c in parsed_cards:
        ms = c["milestone"]
        if ms not in ws_by_title:
            wid = f"W{len(workstreams) + 1}"
            ws_by_title[ms] = wid
            workstreams.append({"id": wid, "title": ms})

    tasks = []
    cards_map = {}
    merge_suggest = {}
    card_names = {}
    for c in parsed_cards:
        sid = f"S{c['number']}"
        card_names[sid] = c["name"]
        cards_map[sid] = c["pr"]
        merge_suggest[sid] = c["merge_suggest"] if c["has_merge"] else "me"
        acc_sources = c["tests"] if c["tests"] else c["objective"]
        acceptance = [
            {"id": f"{sid}.A{idx}", "text": text, "evidence": ["test"]}
            for idx, text in enumerate(acc_sources, 1)
        ]
        proof = {"objective": list(c["objective"])}
        if c["subjective"]:
            proof["subjective"] = list(c["subjective"])
        tasks.append({
            "id": sid,
            "workstream": ws_by_title[c["milestone"]],
            "title": c["title"],
            "deps": [f"S{d}" for d in c["deps"]],
            "size": c["size"],
            "writeScope": list(c["writes"]),
            "readSeeds": [],
            "acceptance": acceptance,
            "budget": {},
            "proofOfCompletion": proof,
        })

    tasks_doc = {"schemaVersion": 1, "workstreams": workstreams, "tasks": tasks}
    decisions, goal = _parse_decisions_and_goal(os.path.join(root, "status.md"), manifest_title)
    mission_doc = {
        "schemaVersion": 1,
        "goal": goal,
        "cards": cards_map,
        "mergeSuggest": merge_suggest,
        "proofCriteria": [p for c in parsed_cards for p in c["proof_criteria"]] + packet_cards.AUDIT_CRITERIA,
    }
    decisions_doc = {"schemaVersion": 1, "decisions": decisions}

    stage_ids = [t["id"] for t in tasks]
    errors = lint_mission.lint_task_plan(tasks_doc, shared_files=shared_files, card_names=card_names)
    errors.extend(lint_mission.lint_mission_dict(mission_doc, root, stage_ids))
    errors.extend(lint_mission.lint_decisions_dict(decisions_doc))
    if errors:
        sys.exit("stage plan refused; wrote no plan/ files:\n" + "\n".join(f"  - {e}" for e in errors))

    plan_dir = os.path.join(root, "plan")
    os.makedirs(plan_dir, exist_ok=True)
    for fname, payload in (
        ("tasks.json", tasks_doc),
        ("mission.json", mission_doc),
        ("decisions.json", decisions_doc),
    ):
        atomic_write_text(os.path.join(plan_dir, fname), json.dumps(payload, indent=2) + "\n")

    return {
        "tasks": rel("plan", "tasks.json"),
        "mission": rel("plan", "mission.json"),
        "decisions": rel("plan", "decisions.json"),
    }


parsed_cards = parse_cards(pr_files)
# why: checked before anything is written or removed, so a refused packet is left as it was
unproven = [c["pr"] for c in parsed_cards if not any(p["kind"] == "objective" for p in c["proof_criteria"])]
if unproven:
    sys.exit("proof criteria missing; wrote nothing:\n" + "\n".join(
        f"  - {pr}: no objective criterion. Under '## Proof of Completion' add '### Objective' with an item "
        "'- <metric>: <baseline> -> <target> (check: <command>)' or an invariant that holds at HEAD." for pr in unproven))
manifest_title = title_opt if title_opt is not None else os.path.basename(root)
plan_files = build_mission_plan(parsed_cards, manifest_title)

cards = [
    {
        "pr": c["pr"],
        "number": c["number"],
        "title": c["title"],
        "change": c["change"],
        "needs": c["needs"],
        "wave": c["wave"],
        "proof_criteria": c["proof_criteria"],
    }
    for c in parsed_cards
]

manifest = {
    "slug": slug,
    "title": manifest_title,
    "personas": personas,
    "status": "status.md" if exists("status.md") else None,
    "share": "tdd-share.html" if exists("tdd-share.html") else None,
    "deck": "deck.html" if exists("deck.html") else None,
    "story": rel("share", "story.json") if exists(rel("share", "story.json")) else None,
    "diagrams": diagrams,
    "sections": sections,
    "prs": pr_files,
    "cards": cards,
}
if plan_files is not None:
    manifest["tasks"] = plan_files["tasks"]
    manifest["mission"] = plan_files["mission"]
    manifest["decisions"] = plan_files["decisions"]

atomic_write_text(os.path.join(root, "packet.json"), json.dumps(manifest, indent=2))
if not sections or sections[0]["id"] != "roi":
    print('warning: the first section of tdd.html is not <section id="roi">, the ROI and data-analysis plan (skills/_shared/roi-analysis.md)', file=sys.stderr)
plan_note = f", {len(parsed_cards)} mission stages" if plan_files is not None else ""
print(f"packet.json: {len(personas)} pages, {len(diagrams)} diagrams, {len(sections)} sections, {len(manifest['prs'])} PRs{plan_note}")


# ---- doc.md: the design-doc convention, generated from packet.json (docs/conventions/design-docs.md) ----
def unescape(t):
    return t.replace("&lt;", "<").replace("&gt;", ">").replace("&quot;", '"').replace("&#39;", "'").replace("&amp;", "&")


def heading(t):  # a section titled "Ph2 ..." or "REQ-3 ..." would define that item a second time (SND-LIB-013)
    t = one_line(unescape(t))
    return "Section " + t if re.match(r"(Ph\d|REQ-|AC-|TP-|TASK-)", t) else t


def cell(t):
    return one_line(t).replace("|", "\\|")


ears = []
for m in re.finditer(r"<(li|p|td|th)\b[^>]*>(.*?)</\1>", tdd, re.S):
    t = one_line(re.sub(r"<[^>]+>", "", m.group(2)))
    t = unescape(t)
    if re.match(r"(When|While|Where|If|The)\b", t) and re.search(r"\bshall\b", t) and t not in ears:
        ears.append(t)

sha = hashlib.sha256(open(os.path.join(root, "packet.json"), "rb").read()).hexdigest()
out = [
    "---",
    "aw-doc: 1",
    f"id: {slug_id}",
    "kind: tdd",
    f"title: {json.dumps(manifest['title'])}",
    "status: draft",
    "generated: write_packet.py",
    f"source-sha256: {sha}",
]
if repo:
    out.append(f"repos: [{repo}]")
out += [
    "---",
    "",
    f"# {one_line(manifest['title'])}",
    "",
    "Generated from packet.json by write_packet.py; edit the packet, not this file.",
    "",
]
for sec in sections:
    out += [f"## {heading(sec['title'])}", "", f"See [tdd.html#{sec['id']}](tdd.html#{sec['id']}).", ""]

doc_cards = [(c["number"], c["title"], c["tests"]) for c in parsed_cards]
proof_lines = {
    c["number"]: [
        f"Proof{' (subjective)' if p['kind'] == 'subjective' else ''}: {p['metric']}: {p['baseline']} -> {p['target']}"
        for p in c["proof_criteria"]
    ]
    for c in parsed_cards
}
# The closing phases: after the last PR, so the project is done only when every exit check passes (skills/_shared/closing-sweeps.md, word for word).
last = max((n for n, _, _ in doc_cards), default=0)
sweeps = [(last + i, title, check) for i, (title, check) in enumerate([*packet_cards.SWEEPS, packet_cards.AUDIT], 1)]
out += ["## Phases", ""]
for n, title, _ in doc_cards:
    out += [f"### Ph{n} {title}", ""]
    for line in proof_lines[n]:
        out += [line, ""]
for n, title, check in sweeps:
    out += [f"### Ph{n} {title}", "", check, ""]
if ears:
    out += ["## Requirements", ""] + [f"- **REQ-{i}** {t}" for i, t in enumerate(ears, 1)] + [""]
tp = [(n, r) for n, _, rows in doc_cards for r in rows] + [(n, f"{title}: {check[len('Exit check: '):]}") for n, title, check in sweeps]
if tp:
    out += ["## Test plan", "", "| Row | Check | Verifies |", "|---|---|---|"]
    out += [f"| TP-{i} | {cell(r)} | Ph{n} |" for i, (n, r) in enumerate(tp, 1)] + [""]
atomic_write_text(os.path.join(root, "doc.md"), "\n".join(out).rstrip("\n") + "\n")
print(f"doc.md: id {slug_id}, {len(doc_cards) + len(sweeps)} phases, {len(ears)} requirements, {len(tp)} test rows")
