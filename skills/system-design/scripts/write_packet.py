"""Write packet.json, the manifest /system-design-video reads. Re-runnable; reads what is on disk, invents nothing. Exit 0 on success; 1 with a message on bad arguments or a packet without tdd.html.
Usage: write_packet.py <packet-dir> --slug <slug> --title "<title>" [--repo owner/name]
Layout (see SKILL.md): tdd.html, product-design.html (or <persona>.html), tdd-share.html + deck.html + share/story.json (build_share.py),
diagrams/<key>.mmd + <key>.svg, status.md, prs/pr-NN.md.
Also writes doc.md next to packet.json: the design-doc convention (docs/conventions/design-docs.md), id <slug>-tdd, generated from packet.json (front matter generated + source-sha256),
with sections, a Ph<n> per PR card, a REQ-<n> per EARS criterion in tdd.html (an li/p/td/th that starts with When/While/Where/If/The and holds "shall") and a TP-<n> per list item or table row under a card's ## Tests / ## Test plan.
After the PR phases it always adds the two closing phases, the performance sweep and then the bug sweep, each with its exit check and a TP row
(skills/_shared/closing-sweeps.md holds the same text). Sections come from the TDD's <section id="..."> blocks, in document order, each with its heading
and the diagram keys it embeds; a TDD whose first section is not <section id="roi"> (the ROI plan, skills/_shared/roi-analysis.md) gets a warning on stderr."""
import hashlib, json, os, re, sys

def arg(name, default=None):
    a = sys.argv
    return a[a.index(name) + 1] if name in a else default

pos = [x for i, x in enumerate(sys.argv[1:], 1) if not x.startswith("--") and sys.argv[i - 1] not in ("--slug", "--title", "--repo")]
if len(pos) != 1:
    sys.exit(__doc__)
root = os.path.abspath(pos[0])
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

def doc_id(slug, suffix="-tdd"):  # the TDD's id is <slug>-tdd, so it never collides with officeHours' <slug> plan
    s = re.sub(r"-+", "-", re.sub(r"[^a-z0-9-]", "-", slug.lower())).strip("-")
    room = 64 - len(suffix)
    if len(s) > room:
        cut = s[:room + 1].rfind("-")
        s = (s[:cut] if cut >= 3 else s[:room]).strip("-")
    return s + suffix if len(s) >= 3 else s

slug = arg("--slug", os.path.basename(root))
slug_id = doc_id(slug)
if len(slug_id) < 3:
    sys.exit(f"slug {slug!r} gives the doc id {slug_id!r}, under 3 characters; pass a longer --slug")
repo = arg("--repo")
if repo is not None and not re.fullmatch(r"[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+", repo):
    sys.exit(f"--repo {repo!r}: expected owner/name")

prs = sorted((f for f in os.listdir(os.path.join(root, "prs"))), key=lambda f: [int(t) if t.isdigit() else t for t in re.split(r"(\d+)", f)]) if os.path.isdir(os.path.join(root, "prs")) else []
pr_files = [rel("prs", f) for f in prs if re.fullmatch(r"pr-\d+\.md", f)]

def parse_cards(paths):
    cards = []
    for p in paths:
        n = int(re.search(r"pr-(\d+)\.md$", p).group(1))
        md = open(os.path.join(root, p), encoding="utf-8").read()
        fm, body = "", md
        m = re.match(r"\A---\n(.*?)\n---\n", md, re.S)
        if m:
            fm, body = m.group(1), md[m.end():]
        def fm_val(key):
            hit = re.search(rf"^{key}:[ \t]*(.*?)[ \t]*$", fm, re.M)
            return re.sub(r"(?:^|\s)#(?!\d).*$", "", hit.group(1)).strip().strip("\"'") if hit else ""
        title = fm_val("title")
        if not title:
            h = re.search(r"^#\s+(.+?)\s*$", body, re.M)
            title = re.sub(r"^PR\s+\d+:\s*", "", h.group(1)).strip() if h else f"PR {n}"
        change = fm_val("change")
        if not change:
            s = re.search(r"^##\s+Summary[ \t]*\n(?:[ \t]*\n)*([^\n]+)", body, re.M)
            line = s.group(1).strip() if s else ""
            change = "" if line.startswith("#") else line
        name = os.path.basename(p)
        for line in fm.splitlines():
            if re.match(r"needs[ \t]*:", line, re.I) and not line.startswith("needs:"):
                sys.exit(f"{name}: needs: {line.strip()} (write numbers: 1, 2)")
        list_hit = re.search(
            r"^needs:[^\n]*\n(?:[ \t]*(?:#[^\n]*)?\n)*([ \t]+[^ \t\n#][^\n]*|-[^\n]*)",
            fm,
            re.M,
        )
        if list_hit:
            sys.exit(f"{name}: needs: {list_hit.group(1).strip()} (write numbers: 1, 2)")
        needs_raw = fm_val("needs").strip("[] ")
        needs = []
        if needs_raw:
            for part in (x.strip() for x in needs_raw.split(",") if x.strip()):
                if not re.fullmatch(r"#?\d+", part):
                    sys.exit(f"{name}: needs: {needs_raw} (write numbers: 1, 2)")
                needs.append(int(part.lstrip("#")))
        needs = list(dict.fromkeys(needs))
        cards.append({"pr": p, "number": n, "title": title, "change": change, "needs": needs})
    by_num = {c["number"]: c for c in cards}
    for c in cards:
        name = os.path.basename(c["pr"])
        for dep in c["needs"]:
            if dep == c["number"]:
                sys.exit(f"{name}: needs: {dep} (cannot need itself)")
            if dep not in by_num:
                sys.exit(f"{name}: needs: {dep} (no such card)")
    waves, visiting = {}, set()
    def get_wave(num):
        if num in waves:
            return waves[num]
        if num in visiting:
            sys.exit(f"{os.path.basename(by_num[num]['pr'])}: needs: {num} (cycle)")
        visiting.add(num)
        needs = by_num[num]["needs"]
        w = 1 if not needs else 1 + max(get_wave(d) for d in needs)
        visiting.remove(num)
        waves[num] = w
        return w
    for c in cards:
        c["wave"] = get_wave(c["number"])
    return cards

cards = parse_cards(pr_files)
manifest = {
    "slug": slug,
    "title": arg("--title", os.path.basename(root)),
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
with open(os.path.join(root, "packet.json"), "w", encoding="utf-8") as fh:
    json.dump(manifest, fh, indent=2)
if not sections or sections[0]["id"] != "roi":
    print('warning: the first section of tdd.html is not <section id="roi">, the ROI and data-analysis plan (skills/_shared/roi-analysis.md)', file=sys.stderr)
print(f"packet.json: {len(personas)} pages, {len(diagrams)} diagrams, {len(sections)} sections, {len(manifest['prs'])} PRs")


# ---- doc.md: the design-doc convention, generated from packet.json (docs/conventions/design-docs.md) ----
def one_line(t):
    return re.sub(r"\s+", " ", t).strip()

def unescape(t):
    return t.replace("&lt;", "<").replace("&gt;", ">").replace("&quot;", '"').replace("&#39;", "'").replace("&amp;", "&")

def heading(t):  # a section titled "Ph2 ..." or "REQ-3 ..." would define that item a second time (SND-LIB-013)
    t = one_line(unescape(t))
    return "Section " + t if re.match(r"(Ph\d|REQ-|AC-|TP-|TASK-)", t) else t

def cell(t):
    return one_line(t).replace("|", "\\|")

def card(path):
    md = open(os.path.join(root, path), encoding="utf-8").read()
    title = None
    m = re.match(r"\A---\n(.*?)\n---\n", md, re.S)
    if m:
        t = re.search(r"^title:\s*(.+?)\s*$", m.group(1), re.M)
        if t:
            title = re.sub(r"\s+#.*$", "", t.group(1)).strip("\"'")
        md = md[m.end():]
    if not title:
        h = re.search(r"^#\s+(?:PR\s*\d+\s*:\s*)?(.+?)\s*$", md, re.M)
        title = h.group(1) if h else os.path.basename(path)[:-3]
    rows, intests, infence, intable = [], False, False, False
    for ln in md.splitlines():
        if ln.startswith("```"):
            infence = not infence
            continue
        if infence:
            continue
        h = re.match(r"#{2,6}\s+(.*)", ln)
        if h:
            intests = bool(re.fullmatch(r"(tests?|test plan)", h.group(1).strip(), re.I))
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
                cells = re.split(r"(?<!\\)\|", ln.strip().strip("|"))  # a \| inside a cell is text, not a cell break
                rows.append(" - ".join(c.strip().replace("\\|", "|") for c in cells if c.strip()))
            continue
        intable = False
    return one_line(title), [one_line(r) for r in rows if one_line(r)]

ears = []
for m in re.finditer(r"<(li|p|td|th)\b[^>]*>(.*?)</\1>", tdd, re.S):
    t = one_line(re.sub(r"<[^>]+>", "", m.group(2)))
    t = unescape(t)
    if re.match(r"(When|While|Where|If|The)\b", t) and re.search(r"\bshall\b", t) and t not in ears:
        ears.append(t)

sha = hashlib.sha256(open(os.path.join(root, "packet.json"), "rb").read()).hexdigest()
out = ["---", "aw-doc: 1", f"id: {slug_id}", "kind: tdd", f"title: {json.dumps(manifest['title'])}", "status: draft",
       "generated: write_packet.py", f"source-sha256: {sha}"]
if repo:
    out.append(f"repos: [{repo}]")
out += ["---", "", f"# {one_line(manifest['title'])}", "",
        "Generated from packet.json by write_packet.py; edit the packet, not this file.", ""]
for sec in sections:
    out += [f"## {heading(sec['title'])}", "", f"See [tdd.html#{sec['id']}](tdd.html#{sec['id']}).", ""]
cards = []
for f in manifest["prs"]:
    n = int(re.search(r"pr-(\d+)\.md", f).group(1))
    cards.append((n,) + card(f))
# The closing phases: after the last PR, so the project is done only when both exit checks pass (skills/_shared/closing-sweeps.md, word for word).
SWEEPS = [
    ("Performance sweep", "Exit check: every data or interactive surface has a measured time in the real app at or under its budget. "
     "A miss passes only when the owner accepts it in writing (a D-number)."),
    ("Bug sweep", "Exit check: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. "
     "A second walk of every surface finds nothing new."),
]
last = max((n for n, _, _ in cards), default=0)
sweeps = [(last + i, title, check) for i, (title, check) in enumerate(SWEEPS, 1)]
out += ["## Phases", ""]
for n, title, _ in cards:
    out += [f"### Ph{n} {title}", ""]
for n, title, check in sweeps:
    out += [f"### Ph{n} {title}", "", check, ""]
if ears:
    out += ["## Requirements", ""] + [f"- **REQ-{i}** {t}" for i, t in enumerate(ears, 1)] + [""]
tp = [(n, r) for n, _, rows in cards for r in rows] + [(n, f"{title}: {check[len('Exit check: '):]}") for n, title, check in sweeps]
if tp:
    out += ["## Test plan", "", "| Row | Check | Verifies |", "|---|---|---|"]
    out += [f"| TP-{i} | {cell(r)} | Ph{n} |" for i, (n, r) in enumerate(tp, 1)] + [""]
with open(os.path.join(root, "doc.md"), "w", encoding="utf-8") as fh:
    fh.write("\n".join(out).rstrip("\n") + "\n")
print(f"doc.md: id {slug_id}, {len(cards) + len(sweeps)} phases, {len(ears)} requirements, {len(tp)} test rows")
