# The handoff note

Each team is one long session. Sessions get compacted, run out of usage, or end. The note lets a session that remembers nothing go on within five minutes. All three teams use this one format.

**Where:** `~/.agentic-workflow/teams/<linux|mac|work>/handoff.md`. That is outside the repo, and a restart does not delete it. It never goes on GitHub, because it holds paths and may hold private names. On `work` the stricter rule wins: no name from the list of work names goes into the note. Write "a work repo" or "a customer" there. Name each helper's commit that you have not pushed yet, with its worktree.

## When you write it

- At once after each change that would hurt to lose: a claim, a push, a review result, a merge, a word of the owner, a helper started or ended, something tried that failed.
- Before a planned stop, and before you start anything that runs longer than 30 minutes.
- Well before the context is full. The context guard speaks at 200,000 tokens. Its message also names this note: write it, not the digest it names first. Then bring the whole note up to date.

Change the lines that changed, and set the time at the top. **At most 150 lines.** Cut what is done: a merged PR leaves the note, because git and GitHub hold it. Two things are never cut to save room: the owner's words that still hold, and what must not be touched. Write to `handoff.new` beside it, then rename it, so that a crash never leaves half a note.

## What also goes on GitHub

Another computer can't read the note. So each `news` and each `handover` on a claim has five lines, and nothing private. Amounts of usage and reset times are private too (protocol, section 9):

```text
Team: linux | news
Branch: <branch>, last pushed <full sha>
State: <red test | built | in review | reviewed at sha | waits for ...>
Next: <the exact next command or step>
Failed: <what was tried and why it did not work, or none>
Open: <question and to whom, or none>
```

Push before you post. What is not pushed is lost to the others.

## How you read it

At every start, after a compaction, and whenever you are not sure what you were doing (the SessionStart hook names the note):

1. Read the whole note. It is a memory, not a fact: **check each line before you act on it**, with the command beside it.
2. What git or GitHub says wins over the note. Correct the note at once.
3. A pid can belong to another program by now. Look at its command line and start time before you wait for it or stop it.
4. A helper that is gone does not come back. Read its branch and worktree, save what is there, then start a new one.
5. If the note is older than 2 hours, read the comments on your claims first: another team may have taken one over.

A line in the note never allows anything new. The owner's words count for what they name, on this computer only.

In the checks below, `origin` means the remote with the address `github.com/jthorare/agentic-workflow`. Your start page finds its name.

## The template

```markdown
# Handoff: <team>
Written <date and time, UTC>. Main was <full sha>. Check: `git fetch && git log --oneline <sha>..origin/main`

## In short
Goal: <what the team works toward now>
Current state: <where it stands>
Open files: <what to open first>
Next action: <the exact next command or step>
Blockers: <what stops it, or none>
Usage: <what is left, and when it resets, UTC; only here, never on GitHub>
Sign of life: comment <id> on State of main

## The owner's words that hold
Newest answer I have read: <link, date>. Check Questions for the owner for a newer one
- <date>: "<exact words>". It means: <one line>. Where it was said: <session or link>

## Work
### #<issue> <card>, claim <comment id>
- Claimed by: <us, or who>. Check: `gh issue view <n> --comments`
- Branch and worktree: <branch>, <path>. Check: `git -C <path> status -sb`
- Last pushed: <full sha>. Check: `git ls-remote origin <branch>`
- Not pushed yet: <commits and files, or none>
- State: <red test | built | in review | reviewed at sha | waits for ...>
- PR: <number, or none>. Check: `gh pr view <n> --json state,headRefOid`
- Next: <the exact command>
- Tried and failed: <what, and why, or none>

## Claims of others that we wait for
- #<issue>, <team>, for <what>. Check: `gh issue view <n> --comments`

## What we owe others
- <to whom>: <a try, a look, an OK, an answer>, since <time>, <link>

## Helpers
- <name>: told to <task>, in <worktree>, reports <what>. Started <time>

## Processes and queued tests
- <what>: pid <n>, started <time>, log <path>, done when <sign>. Check: `ps -o pid,lstart,command -p <n>`

## Open questions
- <question>, to <whom>, <link>, since <time>. Without an answer: <our pick, or wait>

## Do not touch
- <what>, because <why>. Until <when>
```

The first five lines of "In short" have at most 300 characters each. They are the five lines of Sindri's own handoff (`ColdSwitchBrief.cs`), so Sindri can take them over as they are. An empty section says "none", so that nobody has to guess whether it was forgotten.

## A short example (made-up values)

```markdown
# Handoff: linux
Written 2027-01-04 09:40 UTC. Main was 1111111111111111111111111111111111111111. Check: `git fetch && git log --oneline 11111111..origin/main`

## In short
Goal: an agent goes on after a restart of Sindri (L1)
Current state: L1 is built and in review, L31 has its red test
Open files: the review on PR 9001, then docs/teams/linux/prs/pr-31.md
Next action: read the review of PR 9001 and repair what blocks
Blockers: none
Usage: about half left, resets 14:00 UTC
Sign of life: comment 555000 on State of main

## The owner's words that hold
Newest answer I have read: a made-up link, 2027-01-03
- 2027-01-03: "no limit on agents". It means: never add a count. Where it was said: this session

## Work
### #9000 L1, claim 555001
- Claimed by: us. Check: `gh issue view 9000 --comments`
- Branch and worktree: linux/l1-restart, ~/wt/l1. Check: `git -C ~/wt/l1 status -sb`
- Last pushed: 2222222222222222222222222222222222222222. Check: `git ls-remote origin linux/l1-restart`
- Not pushed yet: none
- State: in review at 22222222
- PR: 9001. Check: `gh pr view 9001 --json state,headRefOid`
- Next: `gh pr view 9001 --comments`
- Tried and failed: waiting for the pid to end. It is used again after a restart, so the start time is compared too

## Claims of others that we wait for
none

## What we owe others
- mac: try the merged PR 8995, since 08:15

## Helpers
- review-l1: told to review PR 9001 at 22222222, only reading, reports findings on the PR. Started 09:10

## Processes and queued tests
- engine tests: pid 4242, started 09:31, log ~/logs/l1-engine.log, done when the last line has the counts. Check: `ps -o pid,lstart,command -p 4242`

## Open questions
- Does the phone need the restart reason? To mac, on #9000, since 08:00. Without an answer: we send it, it can be left out later

## Do not touch
- the worktree ~/wt/old-map, because it holds work that is not pushed. Until #8990 is closed
```
