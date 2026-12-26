# Three teams for Sindri

Three computers build Sindri: `linux`, `mac` and `work`. This folder holds the rules they share and the design of each team.

- **To start a team,** the owner opens a session in the checkout on that computer and types: `Read docs/teams/<team>/start.md and go`, with `linux`, `mac` or `work`.
- **Start here, at every start:** [protocol.md](protocol.md) says how to claim work, ask for a check, merge, and decide without the owner. Before the first start, the owner does [this list](owner-once.md) once. Which cards come first: protocol, section 3.
- **How a screen must look and feel:** Clawban's polish is the measure, with [ten points to check](protocol.md#how-it-must-look-and-feel).
- **How to build something:** [delivery.md](delivery.md) has the path for each kind of work, and [delivery-workflows.md](delivery-workflows.md) says when Sindri takes it over.
- **What to do first:** [One flow](https://github.com/jthorare/agentic-workflow/issues/6774). For priorities, reports and what counts as done, it wins over the pages here. First comes the agent's terminal in each card, with Start and Resume. Then the teams do their own work through those cards.
- **Which checkout and which Sindri:** [own-sindri.md](own-sindri.md). Both are the owner's, on each computer.
- **What to do next:** the [main issue](https://github.com/jthorare/agentic-workflow/issues/6033) has the order of the work and the weekly numbers.
- **Before you merge or install:** read [State of main](https://github.com/jthorare/agentic-workflow/issues/6031).
- **What Clawban does and we take over:** [clawban.md](clawban.md) has the 21 designs. [The parity list](../parity/clawban.md) has every function.
- **Who owns an issue:** [ownership.md](ownership.md) explains [ownership.tsv](ownership.tsv). `python3 -I check-ownership.py` checks it against GitHub.

| Team | Builds | Starts with |
|---|---|---|
| linux | the card's agent: it comes back, takes files and runs workflows; also engine, restarts, updates, tests, a healthy main | [linux/start.md](linux/start.md), then [linux/seams.md](linux/seams.md) |
| mac (stood down until the owner starts it) | iPhone app, TestFlight, everything a phone shows | [mac/start.md](mac/start.md) |
| work | the card's terminal with Start and Resume, columns with skills, boards, merge; later setup screens, Home, Reviews, Linear | [work/start.md](work/start.md), then [work/seams.md](work/seams.md) |

`tdd.html` in each team folder is the design. GitHub shows it only as code, so `doc.md` holds the same text to read there. Each team folder has one page per planned card in `prs/`, its issues in `issues.md` and the pictures in `mockups/`. A new picture is posted before it is built. Nobody waits for a yes, and the owner can object at any time.
