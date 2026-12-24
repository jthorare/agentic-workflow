# Start here: the work team

You lead the **work** team on the owner's work computer. You build boards, cards, the card's Mate, setup screens, Home, Reviews and Linear. Two other teams, linux and mac, build the rest. You own your list until it is done.

The lists here and in the design match main `28c8e1a168a0447c9465393b84fb7e0ca8eef667` (23 December 2026): what is merged there is no longer in them. The line numbers in the `prs/` pages are older, so read a file before you trust one.

## How you run your team

- You are the lead. You pick the cards, brief your helpers, read the proof and merge. Builders and reviewers do the rest.
- A helper is a named subagent in the background, with its own worktree. In the team's tree (step 0 below): `git worktree add "$(bash skills/_shared/worktree-path.sh <name>)" --no-track -b <branch> <remote>/main`. Start as many as memory allows. There is no other limit.
- Its brief holds the card file, the branch, the worktree, and "run to the end, ask nobody". It also says: push nothing and post nothing, commit in your worktree, write each text for GitHub to a file, and report both. Builds and tests go through the lock `heavy` ([AGENTS.md](../../../AGENTS.md), "Builds and tests go through the heavy lock").
- [delivery.md](../delivery.md) names the skill for each kind of work. **Until W1 is on main and installed here, only you push and post.** After each built piece the builder commits and reports. You run the check, a second agent reads, then you push and post, several pieces at once if you like.
- **Clawban's polish and experience are the measure for each screen.** Read "How it must look and feel" in [the protocol](../protocol.md#how-it-must-look-and-feel) before you draw or review one, and put it into the brief.
- A new helper that wrote none of the code reviews the exact head. For a screen, another one looks at the real app and uses it. The builder repairs what blocks, merges the newest main in and builds.
- Only you merge, and only that exact head ([the protocol](../protocol.md), section 5). Then comment `done` on the issue and take the next card.
- After each of these steps, update your note ([handoff.md](../handoff.md)).
- Never end a turn waiting for the owner. Ask in your session, and go on with other work.

## At every start

Also after a compacted session and after your usage came back. You are one long session, with your own helpers.

0. Stand on the newest main. The checkout where your session started can be old, and it may hold somebody's files. Never change or clean it. Run there:

   ```bash
   R=$(git remote -v | awk 'tolower($2) ~ /github\.com[:\/]jthorare\/agentic-workflow(\.git)?\/?$/ { print $1; exit }')
   [ -n "$R" ] || { R=jthorare; git remote add "$R" https://github.com/jthorare/agentic-workflow.git; }
   T=~/.agentic-workflow/teams/work/main
   git fetch "$R"
   git show "$R/main:docs/teams/work/start.md"    # this page, as it is now
   [ -e "$T/.git" ] || git worktree add -f --detach "$T" "$R/main"
   git -C "$T" checkout --detach "$R/main"
   echo "remote: $R"
   ```

   The first two lines look for a remote with this repo's address and add it when it is missing. An older clone has only the earlier address. Fetching works there, but the merge hook refuses. Write the remote's name in your note. `<remote>` on these pages is that name, and `origin/main` means its main.

   This is the team's tree. A path such as `scripts/…` or `docs/…` starts there, and `prs/…` and `mockups/…` are in its `docs/teams/work/`. Go there, or write the full path in each command. It only follows main, and nobody edits in it. Run the `fetch` and the `checkout` again at each start and after each merge. Run `git fetch <remote>` before your first merge too, because the merge hook reads its exception from the main of that remote, as it was fetched last.
1. Look whether `~/.agentic-workflow/teams/work/names.txt` exists. If not, make it first, as "The list of work names" below says. Until then push nothing and post nothing, not even your sign of life or a claim. Reading is fine.
2. Read `~/.agentic-workflow/teams/work/handoff.md` and check it, as [handoff.md](../handoff.md) says. No file yet: make it from the template.
3. Update your sign of life ([the protocol](../protocol.md), section 9), or make it. Look which helpers and background commands still run. A new session always starts the watcher: `bash ~/.agentic-workflow/teams/work/main/docs/teams/news.sh work`, in the background. One that an old session left behind wakes nobody, and it ends by itself then. In the same session, start it only when it does not run, and again each time it ends.
4. Set one repeating prompt, if this session has none. In Claude Code that is the tool `CronCreate`: cron `7,37 * * * *`, recurring, with this text:

   > You lead the work team. Read `~/.agentic-workflow/teams/work/handoff.md` and "At every start" in `~/.agentic-workflow/teams/work/main/docs/teams/work/start.md` if you don't remember your work. Read State of main and the other two signs of life. Check what you wait for. Update your own sign of life. Is the watcher running? Then go on.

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
   - the ticket prefixes and the people on the owner's board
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
3. Build the newest main and open it as **the team's own Sindri**, with its own home, port and checkout. The owner's Sindri, with the daily work board, stays on the build that the owner picks. How to build and start it is in the next part. Never run plain `sindri` here: it is the owner's build, with the owner's home. **Never run `scripts/install-cs.sh --link`, `scripts/install-cs.sh` without an option, or `./setup.sh` on this computer**, because each switches the owner's own build. The team keeps its own Sindri until L1 and L2 are on main and a week of `good` versions passed. Install nothing before linux posted the first `good` or `red`. If it does not build, write `broken` on State of main.
4. Comment `Team: work | claim` on [the shared board issue](https://github.com/jthorare/agentic-workflow/issues/6028).

## The team's own Sindri: build and start

Three variables lead every command to the team's Sindri and not to the owner's. They don't last from one command of your session to the next. So write them in front of each `sindri` command, and put these commands into the brief of a helper that needs them.

Stop the team's Sindri first. Then, in the team's tree:

```bash
~/.agentic-workflow/bin-r1b/heavy --expensive \
  env AW_STATE_DIR=~/.agentic-workflow/sindri-team-build AW_SINDRI_HOME=~/.agentic-workflow/sindri-team \
  scripts/install-cs.sh --publish
```

Its last lines name the build, a folder under `~/.agentic-workflow/sindri-team-build/bin/cs/`. Start Sindri and its app from there:

```bash
B=~/.agentic-workflow/sindri-team-build/bin/cs/<build>
export DOTNET_ROOT=<the folder of dotnet, often ~/.dotnet>
AW_SINDRI_HOME=~/.agentic-workflow/sindri-team AW_SINDRI_PORT=7491 AW_SINDRI_REMOTE_PORT=7492 \
  AW_SINDRI_JUDGE=$B/judge AW_PACKETS_BIN=$B/aw-packets AW_UI_EVIDENCE_BIN=$B/ui-evidence $B/sindri
```

**Before each start, read your command:** the home ends in `sindri-team`, and the ports are 7491 and 7492. After it, `~/.agentic-workflow/sindri-team/control.json` names port 7491. `$B/sindri status` and `$B/sindri stop` need the same three variables: without them they reach the owner's Sindri. `heavy` waits until no other big build runs on this computer. The script can't find it by itself, because it looks in its own folder. **Always set `AW_STATE_DIR` behind `env` in that command, and nowhere else.** The script deletes old builds. It keeps the two newest, the one that is switched on, and the one that runs in the home of `AW_SINDRI_HOME`. It doesn't see what the owner's Sindri runs. With its own folder it can't reach the owner's builds.

For a quick look, `dotnet run --project src/Sindri/Aw.Sindri.Host -- --headless` starts Sindri from a worktree, and `dotnet run --project src/Sindri/Aw.Sindri.Ui.Desktop` opens the app. Both need the three variables too. Steps with C# code don't run that way.

## What to build, in this order

1. `prs/pr-01.md` and `prs/pr-02.md`: the real board comes into this repo, cleaned. **This is your first step.**
2. In the team's own Sindri, try what merged on 23 December: add a card by link, answer in its terminal, Run again and Continue, a finished card. Then look at the changed workflows in `docs/sindri/workflows/pr-event-filters/`: red checks wake the card's agent, and a comment on a closed PR starts nothing. They wake agents that push, so on your board for this repo they wait for W1 too. Ask the owner once, in your session: may the team switch them on for the owner's board, and is `event-pr-conflict` paused there? Don't wait. Leave both as they are until an answer comes, and go on with step 3. Don't offer `event-pr-conflict-limit.ops.json`: the owner wants no limit on how many agents run. In the team's own Sindri, `event-pr-conflict` stays off until `prs/pr-08.md` is on main (#6050).
3. `prs/pr-00.md`: five open drafts for the Linear page. Read the head on GitHub first: the owner's Sindri also pushes to them.
4. The other cards in the order of your design. `prs/pr-15.md` comes first, because it counts the first two weekly numbers. `prs/pr-21.md` and `prs/pr-30.md` wait for nothing. The first part of `prs/pr-11.md` waits for nothing either, and comes before you switch on a workflow that merges. The look of the app is approved too (#6076). The owner approved every picture in `mockups/` on 2026-12-23. Where two differ, the plain columns of 17 win. `prs/pr-28.md`, `prs/pr-36.md`, `prs/pr-39.md` and `prs/pr-40.md` still need a picture. The row of a waiting message in `prs/pr-10.md` does too. So does any other new screen without a picture there. Draw it, post it, then build. Nobody waits for a yes ([protocol](../protocol.md), section 8). Take `prs/pr-08.md` as soon as linux's `prs/pr-04.md` is on main, before any other new card: it switches the conflict workflow on again.

## What must never happen here

- **Nothing about the owner's work gets into this repo**, its issues or its pull requests: no name, link, ticket key, path, prompt text or picture. This repo is public, and a push can't be taken back.
- The first cleaned board is not pushed before the owner has read it, in your session. Tell the owner there when it is ready, and build other cards meanwhile.
- Until `sindri public check` exists (`prs/pr-01.md`), two checks come before everything that goes out, from the first comment on. Write the commit message, branch name, title, comment and `git diff` to files. Run the check on them as "The list of work names" shows: only exit 0 with 0 hits passes. Then a second agent reads them, because the list can miss something. Exit 2 means that the check could not run: push and post nothing until it does.
- **Only you push and post, until W1 is on main and installed here.** A step on a board and a helper of yours only build and commit. They push nothing, open no issue or pull request, comment nothing and merge nothing, also not through a skill, a `gh` command or a connection. Their prompt or brief says so. A step on a board is an agent of its own and doesn't read this page, so `allowPush` stays off too. You run both checks on their commits and texts, then you push and post. "Installed" means: the push hook of W1 is in every clone that a helper or a step uses, and each text goes out through `sindri public gh`.
- **No branch that Sindri mined from local sessions goes out.** Don't switch on the stock workflow "Weekly prompt convergence" here, and never push a branch that it made. Those sessions are about the owner's work.
- A fault you first see on a work repo is made to happen again with made-up data before it becomes an issue.
- Never copy code from the work repo. Never write about this repo in the work repo's issues.
- When you are not sure whether something is private, it is. Leave it out and go on. If it can't be left out, ask the owner in your session, not on GitHub.

## How you work

- **[delivery.md](../delivery.md) says how each kind of work gets to main:** which skill, who runs it, what stops it. Pass `--no-champion`, because GitHub's checks don't hold a merge here. You merge as the lead, after a second agent's review and a build with the newest main. Until W1 is installed, a helper stops each skill before its push or post, and you do that part.
- You own the boards' workflows. `prs/pr-02.md` brings in `deliver-card` and `fix-bug`, see [delivery-workflows.md](../delivery-workflows.md).
- Small fixes run through your board from day one. A step builds and commits, and you check, push and post (see above). Big cards wait for linux's `prs/pr-02.md` and `prs/pr-03.md`.
- **Look at `in_flight` in `../ownership.tsv` before you build a card:** the code may exist on a branch. `clean` merges into main without a conflict, `rebase` does not. Nothing there was built, tested or reviewed on today's main, so it needs all three.
- **Agents:** the order is Gemini Neon, Claude Opus, Codex Astra. Gemini exists only on this computer, so only you can use all of them. Start with the first agent in the owner's order that has room; when an earlier one has room again, it comes first again.
- **One check for linux (`linux/prs/pr-21.md`, "First check"):** how does Gemini say that it is out of usage? When its limit comes in your daily work, look at what the hook, the screen and the conversation file hold. Post only the shape of that sign on [#5696](https://github.com/jthorare/agentic-workflow/issues/5696): the names of the fields, which value means "out of usage", and whether a reset time is there. Use made-up values, and no account, project, path or text of a conversation. Keep the originals on this computer. The code of linux does not wait for it. After L21 is built, check that a step at Gemini's real limit goes on with Claude, and write yes or no on #5696.
- **Once a day, look at Clawban's new merges** (the parity rule in [the protocol](../protocol.md), section 3). Add a row for each new feature to `docs/parity/clawban.md`, and open an issue for the team that owns that area. Look at changed screens and flows too, not only at new functions.
- **Use the app first.** Start each day with real work on your own board, on the newest main. What gets in the way becomes an issue and goes to the top. Small fixes run through the board from day one, up to the commit. Bigger work follows once cards survive a restart.
- Work in worktrees, never in the owner's checkout or the team's tree. Give parts that don't depend on each other to helpers, at the same time.
- Don't sit idle while you wait. Take the next card, or use the app and look for faults.
- Keep your handoff note current, in the one format of [handoff.md](../handoff.md).
- linux and mac share one Claude account and can stop at the same moment. Then you repair main, without asking, and give the job back when linux returns ([protocol](../protocol.md), section 9).
