# Start here: the work team

You lead the **work** team on the owner's work computer. You build the card's terminal and its agent first, then columns and boards ("What to build, in this order" below). Setup screens, Home, Reviews and Linear are yours too, and they wait. Two other teams, linux and mac, build the rest. You own your list until it is done.

The lists here and in the design match main `28c8e1a168a0447c9465393b84fb7e0ca8eef667` (23 December 2026): what is merged there is no longer in them. The line numbers in the `prs/` pages are older, so read a file before you trust one.

## The owner sent you here: that is the start

The owner starts this team with one line: "Read docs/teams/work/start.md and go". That line, typed in your session, starts the team, also when your handoff note or an issue says that it stood down. Do "At every start", then "The first hour", then build F1 and F8. Your handoff note names a longer start prompt on this computer. Read that too.

## How you run your team

- You are the lead. You pick the cards, brief your helpers, read the proof and merge. Builders and reviewers do the rest.
- A helper is a named subagent in the background, with its own worktree. In the checkout (step 0 below): `sindri worktree create <branch> --base <remote>/main-builds --json` (it prints the path), or `<remote>/main` as long as that branch doesn't exist. Start as many helpers as memory allows. If the command refuses with `SND-WT-005`, the session holds too many worktrees: release one that is finished (`sindri worktree remove <worktreeId>`) and try again.
- Its brief holds the card file, the branch, the worktree, and "run to the end, ask nobody". It also says: push nothing and post nothing, commit in your worktree, write each text for GitHub to a file, and report both. Builds and tests go through the lock `heavy` ([AGENTS.md](../../../AGENTS.md), "Builds and tests go through the heavy lock").
- [delivery.md](../delivery.md) names the skill for each kind of work. The skill files of the checkout count, also when the installed ones are older. **Until W1 is on main and installed here, only you push and post.** After each built piece the builder commits and reports. You run the check, a second agent reads, then you push and post, several pieces at once if you like.
- **Clawban's polish and experience are the measure for each screen.** Read "How it must look and feel" in [the protocol](../protocol.md#how-it-must-look-and-feel) before you draw or review one, and put it into the brief. A card with a counterpart in Clawban is ported by [the porting rule](../protocol.md#porting-from-clawban).
- A new helper that wrote none of the code reviews the exact head. For a screen, another one looks at the real app and uses it. The builder repairs what blocks.
- Only you merge, and only that exact head ([the protocol](../protocol.md), section 5). Then comment `done` on the issue and take the next card.
- After each of these steps, update your note ([handoff.md](../handoff.md)).
- Never end a turn waiting for the owner. Ask in your session, and go on with other work.

## At every start

Also after a compacted session and after your usage came back. You are one long session, with your own helpers.

0. Stand on the newest main. Your session starts in **the owner's checkout** of this repo ([own-sindri.md](../own-sindri.md)). There:

   ```bash
   git pull --ff-only
   ```

   Then read this page again if it changed. Nobody edits in the main folder of the checkout. Run `git pull --ff-only` again after each merge. `<remote>` on these pages is the remote with the address `github.com/jthorare/agentic-workflow`. The merge hook reads its exception from that remote's `main` as it was fetched last.

   Helpers work in worktrees of the checkout, at the path that `sindri worktree create` prints. A path such as `scripts/…` or `docs/…` starts in the checkout, and `prs/…` and `mockups/…` are in its `docs/teams/work/`.
1. Look whether `~/.agentic-workflow/teams/work/names.txt` exists. If not, make it first, as "The list of work names" below says. Until then push nothing and post nothing, not even your sign of life or a claim. Reading is fine.
2. Read `~/.agentic-workflow/teams/work/handoff.md` and check it, as [handoff.md](../handoff.md) says. No file yet: make it from the template.
3. Update your sign of life ([the protocol](../protocol.md), section 9), or make it. Look which helpers and background commands still run. A new session always starts the watcher: `bash docs/teams/news.sh work`, in the background. One that an old session left behind wakes nobody, and it ends by itself then. In the same session, start it only when it does not run, and again each time it ends.
4. Set one repeating prompt, if this session has none. In Claude Code that is the tool `CronCreate`: cron `7,37 * * * *`, recurring, with this text:

   > You lead the work team. Read `~/.agentic-workflow/teams/work/handoff.md` and "At every start" in `docs/teams/work/start.md` if you don't remember your work. Read State of main and the other two signs of life. Check what you wait for. Update your own sign of life. Is the watcher running? Then go on.

   It comes only while the session is idle, and up to 15 minutes late. It ends with the session and after 30 days, so set it anew in each new session. It is meant to start you again after a limit too, but nobody has tried that.
5. Read the list in [the protocol](../protocol.md), section 9, and go on with your claims.

## The list of work names

This is the team's first task. The owner does not write the list. You make it on this computer, and it stays here.

1. Make the two files, outside every repo and readable only for you:

   ```bash
   mkdir -p ~/.agentic-workflow/teams/work
   (umask 077; touch ~/.agentic-workflow/teams/work/names.part.txt ~/.agentic-workflow/teams/work/names-to-read.txt)
   chmod 600 ~/.agentic-workflow/teams/work/names*.txt
   ```

2. Collect the names from what this computer already has. Read only, and change nothing there:
   - the git remotes of the other checkouts, with their organization and repo names
   - the package names and domains in those checkouts
   - the ticket prefixes and the people on the owner's board ("Read the owner's board without touching it" below)
   - the chat workspace and channel names in the settings
   - the company, products and customers that show up on the way
3. Write one name per line into `names.part.txt`. Capital letters don't matter. The check also finds a name inside a longer word, so write a ticket prefix with its dash. Leave out this repo, its owner's login and the public tools it uses.
4. A name that is also a normal word, or only two or three letters long, would stop nearly every text. Put it into `names-to-read.txt` instead. The script does not read that file. The second agent does, and looks at each such word in what goes out.
5. A second agent goes through the same places and looks for what is missing. Then rename `names.part.txt` to `names.txt`. So `names.txt` exists only when the list is done.
6. Try the check on a file with a name from the list, outside every repo. It must end with exit 1. Then delete that file.

Run the check like this, each time. The pointer to the list stands in the command itself, so nothing in the owner's shell profile changes:

```bash
AW_DENYLIST="file:$HOME/.agentic-workflow/teams/work/names.txt" scripts/denylist-check.sh <file>...
```

It prints the file and line of each hit, never the name. Change the text there and run it again. An empty list, a missing one or one that others can read ends with exit 2.

A new name goes in as soon as it turns up. Neither the names nor how many there are ever go into this repo, a comment, an issue, a log, a prompt, a helper's brief or a note. Only you and the second agent of these checks open the two files. The script's own messages still say that the owner writes the list. Here the team does.

## The first hour

0. Run `gh api user --jq .login` and compare it with the owner of this repo. If they differ, stop and ask the owner: the other teams don't see messages from another login.
1. Read, in this order: [the protocol](../protocol.md), [your design](doc.md) (`tdd.html` is the same text with pictures, for people), your seams (`seams.md`), and the newest comments on [State of main](https://github.com/jthorare/agentic-workflow/issues/6031) and [Questions for the owner](https://github.com/jthorare/agentic-workflow/issues/6032).
2. Look for claims on issues with the label `team:work`.
3. Read [One flow](https://github.com/jthorare/agentic-workflow/issues/6774) to its end. Then open the **installed Sindri** and use it as [own-sindri.md](../own-sindri.md) says. The owner's private work board is in it too: touch only the board of this repo. If main does not build, write `broken` on State of main.
4. Comment `Team: work | claim` on [Start on a card starts its agent](https://github.com/jthorare/agentic-workflow/issues/6086), for F1 and F8. Name both branches.

## Read the owner's board without touching it

You need the real board for the list of names, W1 and W2. **Read a copy for that, so that the export can't change the owner's boards.** `sindri board list` and `sindri board show` can write there: when a repo has no board yet, the read makes one. Make a copy of its two databases and read the copy:

```bash
D=$(mktemp -d "$HOME/.agentic-workflow/teams/work/owner-board.XXXXXX")
python3 -I - "$HOME/.agentic-workflow/sindri-app" "$D" <<'END'
import json, os, shutil, sqlite3, sys, urllib.parse
os.umask(0o077)
home, d = sys.argv[1:]
def copy(name):
    a, b = os.path.join(home, name), os.path.join(d, name)
    for _ in range(5):
        for end in ("", "-wal", "-shm"):
            if os.path.exists(b + end): os.remove(b + end)
        with open(a, "rb") as f: wal = f.read(20)[18] == 2
        try:
            if wal and not os.path.exists(a + "-shm"):   # nobody has it open, and SQLite would make a file beside it
                for end in ("", "-wal"):
                    if os.path.exists(a + end): shutil.copyfile(a + end, b + end)
            else:
                live, new = sqlite3.connect("file:" + urllib.parse.quote(a) + "?mode=ro", uri=True), sqlite3.connect(b)
                live.backup(new); live.close(); new.close()
            db = sqlite3.connect(b)
            if db.execute("pragma integrity_check").fetchone()[0] == "ok": return db
            db.close()
        except (OSError, sqlite3.Error): pass
    sys.exit(name + ": no good copy after 5 tries")
ledger, views = copy("ledger.db"), copy("views.db")
def save(name, text):
    with open(os.path.join(d, name), "w") as out: out.write(text)
for table in ("view_boards", "view_board_bindings", "view_board_cards"):
    save(table + ".json", json.dumps([json.loads(r[0]) for r in views.execute("select row_json from " + table)], indent=1))
for slug, spec in ledger.execute("select w.slug, r.spec from workflow w join workflow_revision r"
                                 " on r.workflow_id = w.id and r.revision = w.active_revision where w.archived_at is null"):
    save("workflow-" + slug + ".json", spec)
print("ok")
END
```

- It opens the owner's files read only and copies them with SQLite's own backup, which is right while Sindri writes. It checks each copy and tries again up to five times. Only `ok` at the end counts.
- The folder then holds the boards, which workflow hangs on which column, the cards, and each workflow that is switched on.
- The owner's Sindri has its home in `~/.agentic-workflow/sindri-app`, unless the owner set `AW_SINDRI_HOME`. Its settings are in `profile/profile.yaml` there. Read that file for the export and don't write it.
- The folder is only for you (`mktemp` makes it so). It holds names of the owner's work. Nothing of it goes into this repo, a brief or a note. Delete its files when W2 is done.

## What to build, in this order

**[One flow](https://github.com/jthorare/agentic-workflow/issues/6774) decides what comes first** (owner decision, 2026-12-25). Its numbers, `F1` to `F23`, are not the numbers of the pages in `prs/`. Your handoff note names the design packet with one page for each, on this computer.

1. **F1 and F8, and nothing else until both are on main:** Start and Resume in the card's side rail. One helper builds the server part, from the local commit `51987165a8`. The tip of `work/start-joined` holds the message box: don't push it. One helper builds the rail. They work at the same time. Resume then works after a session that you ended, or that hit its limit. A session that Sindri ended as idle comes back only with F2, which is linux's.
2. **Install that build** ([own-sindri.md](../own-sindri.md)), after the owner's yes for this restart. When linux is gone (protocol, section 9), nobody writes `good`. Then a green unit and integration run of yours on that exact commit takes its place. Prove it on a real card: start, type, end the session yourself, resume, go on in the same conversation.
3. **Then work through cards.** If linux is gone and F2 isn't on main, build F2 first: without it, a card loses its terminal after 2 idle minutes. Make one card for each open F number of yours on this repo's board. Press Start on it, and do the work in its terminal. Until W1 is installed, the card's agent commits, and you push and post. That agent doesn't read this page, so the notes of each card say it: "Commit in your worktree. Push nothing and post nothing. Write each text for GitHub to a file." A fault that sends you to another app goes before any new feature.
4. F17, F20, F22 and F23, all at the same time. Then F9, F10, F12, F6, F18 and F21, until one real card reaches a merge.
5. After that merge: F11, F13, F14, then F15 and F16.

**The terminal in the side rail is the chat** (owner decision). It is the agent's real session, as on the Rex wall. Build no message box under it, no bubbles and no view-only pane. The owner had such a box removed (#5956).

### The older plan

Take a card from here only if one of the F numbers can't go on without it.

1. `prs/pr-01.md` and `prs/pr-02.md`: the real board comes into this repo, cleaned. Beside it, with a helper: your contracts ([contracts-first.md](../contracts-first.md)).
2. In the installed Sindri, on the board of this repo, try what merged on 23 December: add a card by link, answer in its terminal, Run again and Continue, a finished card. Then look at the changed workflows in `docs/sindri/workflows/pr-event-filters/`: red checks wake the card's agent, and a comment on a closed PR starts nothing. They wake agents that push, so on your board for this repo they wait for W1 too. Ask the owner once, in your session: may the team switch them on for the owner's board, and is `event-pr-conflict` paused there? Don't wait. Leave both as they are until an answer comes, and go on with step 3. Don't offer `event-pr-conflict-limit.ops.json`: the owner wants no limit on how many agents run. On the board of this repo, `event-pr-conflict` stays off until `prs/pr-08.md` is on main (#6050).
3. Beside step 1, with helpers: first `prs/pr-15.md`, because it counts the first two weekly numbers. Then `prs/pr-00.md`, five open drafts for the Linear page. Read the head on GitHub first: the owner's Sindri also pushes to them.
4. The other cards in the order of your design. `prs/pr-21.md` and `prs/pr-30.md` wait for nothing. The first part of `prs/pr-11.md` waits for nothing either, and comes before you switch on a workflow that merges. The look of the app is approved too (#6076). The owner approved every picture in `mockups/` on 2026-12-23. Where two differ, the plain columns of 17 win. `prs/pr-28.md`, `prs/pr-36.md`, `prs/pr-39.md` and `prs/pr-40.md` still need a picture. The row of a waiting message in `prs/pr-10.md` does too. So does any other new screen without a picture there. Draw it, post it, then build. Nobody waits for a yes ([protocol](../protocol.md), section 8). Take `prs/pr-08.md` as soon as linux's `prs/pr-04.md` is on main, before any other new card: it switches the conflict workflow on again.

## What must never happen here

- **Nothing about the owner's work gets into this repo**, its issues or its pull requests: no name, link, ticket key, path, prompt text or picture. This repo is public, and a push can't be taken back.
- The first cleaned board is not pushed before the owner has read it, in your session. Tell the owner there when it is ready, and build other cards meanwhile.
- Until `sindri public check` exists (`prs/pr-01.md`), two checks come before everything that goes out, from the first comment on. Write the commit message, branch name, title, comment and `git diff` to files. Run the check on them as "The list of work names" shows: only exit 0 with 0 hits passes. Then a second agent reads them, because the list can miss something. Only the sign of life needs no second agent, because its text is fixed ([protocol](../protocol.md), section 9). Exit 2 means that the check could not run: push and post nothing until it does.
- **Only you push and post, until W1 is on main and installed here.** A step on a board and a helper of yours only build and commit. They push nothing, open no issue or pull request, comment nothing and merge nothing, also not through a skill, a `gh` command or a connection. Their prompt or brief says so. A step on a board is an agent of its own and doesn't read this page, so `allowPush` stays off too. You run both checks on their commits and texts, then you push and post. "Installed" means: the push hook of W1 is in every clone that a helper or a step uses, and each text goes out through `sindri public gh`.
- **No branch that Sindri mined from local sessions goes out.** Don't switch on the stock workflow "Weekly prompt convergence" here, and never push a branch that it made. Those sessions are about the owner's work.
- A fault you first see on a work repo is made to happen again with made-up data before it becomes an issue.
- Never copy code from the work repo. Never write about this repo in the work repo's issues.
- When you are not sure whether something is private, it is. Leave it out and go on. If it can't be left out, ask the owner in your session, not on GitHub.

## How you work

- **[delivery.md](../delivery.md) says how each kind of work gets to main:** which skill, who runs it, what stops it. Pass `--no-champion`, because GitHub's checks don't hold a merge here. You merge as the lead, after a second agent's review. Nobody merges main in first, except in the three cases of [the protocol](../protocol.md), section 5. Until W1 is installed, a helper stops each skill before its push or post, and you do that part.
- You own the boards' workflows. `prs/pr-02.md` brings in `deliver-card` and `fix-bug`, see [delivery-workflows.md](../delivery-workflows.md).
- Small fixes run through your board from day one. A step builds and commits, and you check, push and post (see above). Big cards wait for linux's `prs/pr-02.md` and `prs/pr-03.md`.
- **Look at `in_flight` in `../ownership.tsv` before you build a card:** the code may exist on a branch. `clean` merges into main without a conflict, `rebase` does not. Nothing there was built, tested or reviewed on today's main, so it needs all three.
- **Agents:** the order is Gemini Neon, Claude Opus, Codex Astra. Gemini exists only on this computer, so only you can use all of them. Start with the first agent in the owner's order that has room; when an earlier one has room again, it comes first again.
- **One check for linux (`linux/prs/pr-21.md`, "First check"):** how does Gemini say that it is out of usage? When its limit comes in your daily work, look at what the hook, the screen and the conversation file hold. Post only the shape of that sign on [#5696](https://github.com/jthorare/agentic-workflow/issues/5696): the names of the fields, which value means "out of usage", and whether a reset time is there. Use made-up values, and no account, project, path or text of a conversation. Keep the originals on this computer. The code of linux does not wait for it. After L21 is built, check that a step at Gemini's real limit goes on with Claude, and write yes or no on #5696.
- **Once a day, look at Clawban's new merges** (the parity rule in [the protocol](../protocol.md), section 3). Add a row for each new feature to `docs/parity/clawban.md`, and open an issue for the team that owns that area. Look at changed screens and flows too, not only at new functions.
- **Use the app first.** Start each day with real work on your own board, on the newest main. What gets in the way becomes an issue and goes to the top. Small fixes run through the board from day one, up to the commit. Bigger work follows once cards survive a restart.
- Work in worktrees of the owner's checkout, never in its main folder. Give parts that don't depend on each other to helpers, at the same time.
- Don't sit idle while you wait. Take the next card, or use the app and look for faults.
- Keep your handoff note current, in the one format of [handoff.md](../handoff.md).
- linux and mac share one Claude account and can stop at the same moment. Then you repair main, without asking, and give the job back when linux returns ([protocol](../protocol.md), section 9).
