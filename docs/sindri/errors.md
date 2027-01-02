# Sindri error codes

This page is edited by hand: add a row when you add a code. The C# source defines the codes, mostly as `ErrorDefinition` entries such as those in `src/Sindri/Aw.Sindri.Core/SindriErrors*.cs`.

Nothing generates this page. `scripts/check-error-codes.sh` compares it with `src/`, and CI shows a warning when they differ. The codes that `scripts/check-error-codes.known` lists aren't settled yet, so the page isn't complete. Some rows also name codes of the removed TypeScript build, which no C# code returns.

`SND-CONTEXT-060`, `061`, `083`, `090`, `152` and `161` only appear as codes inside a report or an answer. The text beside the code says what happened. `SND-CONTEXT-242` and `243` never leave Sindri. When Jev can't choose a label, the map build goes on without its choice.

| Code | Meaning | Fix |
|---|---|---|
| `SND-AGENT-012` | A new session names a repo that the profile does not list, or whose folder is gone. | Add the repo with `sindri repo add <path>`, or put its folder back, then start again. |
| `SND-AGENT-013` | The agent for a new session is unknown, not installed or not signed in. | Pick an agent from the catalog, or on the computer do what the refusal names, then start again. |
| `SND-AGENT-014` | The new session could not be started: tmux has a problem, or the worktree was not made. | Read the reason in the message, or on the computer when the phone shows none. Fix it and start again. |
| `SND-AGENT-015` | The session has no terminal to attach to: it does not run in tmux or Rex, or `rex` is not installed. | Use the terminal the session runs in. For a Rex session, install the Rex app and its CLI. |
| `SND-AGENT-016` | The tmux server, the session or the Rex block is gone. | Run `sindri agents` to see the live sessions. |
| `SND-AGENT-017` | The first prompt of a new session is over 8,000 characters. | Shorten the prompt. |
| `SND-AGENT-018` | The worktree of a started session was not removed. It has changes, its session still runs, tmux did not answer, it is being removed already, or the start made none. | End the session, or commit or remove the changes. Then run `sindri agents worktree remove <actId>` again. |
| `SND-AGENT-019` | 12 live terminal views are open already. | Close one, then open the terminal again. |
| `SND-AGENT-020` | Sindri can't tell yet whether the session is there: tmux or Rex did not answer, or no scan has read it. | Wait and open the terminal again. |
| `SND-API-001` | Sindri is not running, or this process doesn't hold its lease. | Run `sindri`. |
| `SND-API-002` | Sindri didn't answer in time. | `sindri status`, then try again. Check first whether the command took effect. |
| `SND-API-003` | `serve` chose no port or can't use its port, so it doesn't start. | `sindri doctor`; free the port or set `AW_SINDRI_PORT`. |
| `SND-API-004` | The API answered with an HTTP error and no error code. | `sindri doctor`; `sindri restart` if the running build differs from the installed one. |
| `SND-API-005` | Internal error in the control plane. | Try again. If it repeats, report it with the message. |
| `SND-API-007` | A caller header is wrong: `X-Sindri-Caller` is neither `human` nor `session`, or the repo or launch header is malformed. | Correct the header the message names, or leave it out. |
| `SND-API-008` | A command carried an `Origin` header, which Sindri refuses. | Use the CLI or the app, not a web page. |
| `SND-API-009` | Another command held Sindri for 5 s. | Try again in a moment. |
| `SND-API-010` | The views are rebuilding, so the command didn't run. | Try again in a moment. |
| `SND-API-011` | The views didn't catch up with the last change in time. | Try again. If it stays, `sindri doctor`. |
| `SND-API-012` | Too many event streams are open. | Close a follower such as `--follow`, or ask again every 5 s. |
| `SND-API-013` | A query parameter has a value the route doesn't take. | Read the message and pass an allowed value. |
| `SND-API-014` | The route was removed. | For a profile: nothing to approve, an edit applies on save. |
| `SND-API-015` | A handoff body is over 65,536 bytes. | Send a shorter handoff. |
| `SND-API-016` | Too many handoffs in a minute. | Try again shortly. |
| `SND-AUTH-001` | A call as a person came without the token of this start of Sindri, or with an old one. | Restart the app, or run the command again. |
| `SND-AUTH-002` | This caller may not do this. Some actions are only for the owner, and a paired phone or an agent session has fewer rights. | Do it on the computer, in the Sindri app or your own terminal. The message says what was refused. |
| `SND-AUTH-003` | The launch secret or `X-Sindri-Launch` header does not match an open launch: it is wrong or missing, or the launch has ended. | Call from the session that Sindri launched, or leave the header out; for the Mate, run `sindri mate restart`. |
| `SND-CHAT-001` | Nothing can be typed into the session: it ended, has no chat, runs outside Sindri's own tmux server, or its terminal takes no input. | If it ended, start or resume the agent. Otherwise answer in its own terminal. If the agent was just replaced, try again. |
| `SND-CHAT-002` | The message, or the place to read from, belongs to the conversation before. The session has a new one. | Read the conversation again, then send the message there. When reading, ask without `before`. |
| `SND-CHAT-003` | The agent shows a list to pick from, so nothing was typed. | Answer in the agent's terminal. |
| `SND-CHAT-004` | The message id was used for another message, or is too old to tell whether it was typed, so nothing was typed. | Look at the conversation first, then send with a new id. |
| `SND-CHAT-005` | `$AW_SINDRI_HOME/sessions/messages.json` can't be read or saved, so nothing was typed. | If the message says damaged, look at the agents' terminals, then move that file away. Otherwise check its rights and the free disk space. Then send again. |
| `SND-CHAT-006` | The place to read older messages before isn't in the session's transcript, or the transcript can't be read. | Ask without `before`. |
| `SND-CHAT-007` | Sindri can't read the agent's screen, so it can't tell what Enter would do and typed nothing. | Try again. |
| `SND-CHAT-008` | A draft stands in the agent's input box, so nothing was typed. | Send or clear the draft in the agent's terminal, then send again. |
| `SND-CHAT-009` | The agent's prompt reads letters as commands (vim keys) and did not go back to text, so nothing was typed. | Put the prompt back into insert mode in the agent's terminal, then send again. |
| `SND-CLI-001` | Unknown command. | sindri help |
| `SND-CLI-002` | Invalid arguments for this command. | Run `sindri help` and check the command's flags. |
| `SND-CLI-004` | `sindri` starts its server and its offline verbs with `sindri-server`, which isn't beside it, has no .NET runtime, or can't be run. | Run `scripts/install-cs.sh` again. When the message names the runtime, install .NET 10 or set `DOTNET_ROOT` to it. |
| `SND-CLI-900` | Unexpected internal error (a bug). | rerun with SINDRI_DEBUG=1 and report the output |
| `SND-CODEIDX-001` | The profile's `index:` section has a bad key or value, or a repo's name can't be part of a file name. | Fix the key that the message starts with. An edit of the profile applies on save. |
| `SND-CODEIDX-002` | Git can't read the repo. The folder is not a git repo, git refuses it as unsafe, a commit or branch is not in it, or git did not finish. | Check the path and the branch that you named. `git status` in that folder shows what git says. |
| `SND-CODEIDX-003` | The tracked code is larger than the code index's size cap. Nothing was built. | Raise the cap with `sindri profile set index.maxTotalMB <number>`. |
| `SND-CODEIDX-005` | The embedding address is not on this computer, or the model is a cloud model. | Set `index.embeddings.url` to a `http://127.0.0.1` address and name a local model. |
| `SND-CODEIDX-006` | The embedding server failed or gave an answer Sindri can't read. | Start Ollama. Sindri tries the embedding again once it answers. |
| `SND-CODEIDX-007` | Sindri has no network sandbox to run graphify in, so it did not build the code graph. | Run `scripts/install-deps.sh`, or set `index.graph.enabled: false`. |
| `SND-CODEIDX-008` | graphify is missing, failed, took too long or wrote a graph Sindri can't use. C#, TypeScript and JavaScript files still have symbols. | Run `scripts/install-deps.sh`. If graphify is installed, `sindri doctor --json` says why it failed. |
| `SND-CODEIDX-009` | graphify or the embedding model is not the pinned one, or the model is not installed, or the index was made with another model than the profile names. | Start Ollama and run `scripts/install-deps.sh`. If the profile names another model, run `ollama pull <model>`. If the index was made with another model, wait: Sindri builds the index again and embeds it with the new model. |
| `SND-CODEIDX-010` | The index file is damaged, or a new one failed its check and was not published. | Nothing to do: Sindri deletes it and builds it again. `sindri jobs` shows the build. |
| `SND-CODEIDX-011` | The symbol reference names no symbol in the index, or the repo is not one this caller can read. | Find the reference with `sindri code-index symbols <name>`. |
| `SND-CODEIDX-012` | The query is empty, too long or over a limit, or a git ref is badly written. | Correct what the message names and ask again. |
| `SND-CODEIDX-013` | The repo has no code index yet, or the caller can't read it. In health, the first build has not started in 30 minutes, or there is no default branch to build from. | `sindri code-index status` shows each repo. Check out the default branch or fetch origin if the message asks for it. |
| `SND-CODEIDX-014` | The index is older than the repo's main branch. It still answers. | Do what the health line says: wait for the next run, `sindri services resume code-index-main-move`, or switch the checkout to its default branch. |
| `SND-CODEIDX-015` | A build of the index failed, and Sindri waits before it tries again. | Read the failed build in `sindri jobs`, with `sindri jobs show <id>`. |
| `SND-CODEIDX-016` | Another build or embedding run held the repo's index too long. | Try again when the job in `sindri jobs` has ended. |
| `SND-CODEIDX-017` | The embedding server refused a piece of text, even alone. The rest of the repo is embedded. | Nothing to do. Editing that file makes Sindri embed it again. |
| `SND-CODEIDX-018` | The profile turns the code index off, so a build or an embedding is refused. | `sindri profile set index.code.enabled true` |
| `SND-CONTEXT-001` | The profile's `context:` section is wrong, or a repo it names can't be used. A request with a bad model name gets this too. | Fix the key that the message names. An edit of the profile applies on save. |
| `SND-CONTEXT-002` | A source isn't configured, or a token in the profile isn't a secret pointer. | Set the key that the message names to `env:`, `file:`, `keychain:` or `op:`. Rotate a token that you wrote into the profile. |
| `SND-CONTEXT-003` | Sindri finds nothing for the name, path, key or item you asked about, or the session's repo may not see it. | Follow the message. `sindri context search <words>` prints keys that the map has. |
| `SND-CONTEXT-004` | The context store or one of its files can't be opened, read, written or removed, or a save stopped. | Read the message. Check the free disk space and the rights of Sindri's home, then run the command again. |
| `SND-CONTEXT-005` | A map, probe, review or export file, or Sindri's context home, is inside a git worktree. | Move the file, or point `AW_SINDRI_HOME`, outside every repo, as the message says. |
| `SND-CONTEXT-006` | The question is wrong: a value is missing, out of range or badly written, or two options exclude each other. | Correct what the message names and ask again. |
| `SND-CONTEXT-010` | A source didn't answer, so the answer is incomplete. Linear, git, the library or Ollama can cause this. | Read the cause in the message, then run `sindri context sources status`. |
| `SND-CONTEXT-011` | No source answered, or the backtest can't read its source of briefs. | Run `sindri context sources status`. |
| `SND-CONTEXT-020` | Context reads from agent sessions are off, or a session asked for something only the owner may do. | Run it in your own terminal or in the app. `context.sessions.enabled: true` turns session reads on. |
| `SND-CONTEXT-021` | An MCP or HTTP call doesn't say which repo it is for. | Send `X-Sindri-Repo`, or run `sindri mcp register --apply` in the work repo. `sindri_request` also takes an `itemId`. |
| `SND-CONTEXT-022` | An MCP tool call has a missing, unknown or wrong argument, or arguments that exclude each other. | Correct what the message names. The tool's input schema lists the arguments. |
| `SND-CONTEXT-023` | An MCP call names a tool that Sindri doesn't have. | Ask for `tools/list` and use a name from it. |
| `SND-CONTEXT-024` | `sindri mcp register` found no repo of the profile: the name or the folder isn't listed. | Run it in the work repo or pass `--repo NAME`. Add a missing repo with `sindri repo add <path>`. |
| `SND-CONTEXT-025` | `sindri mcp register --apply` could not register Sindri with one of the agents. | Do the fix that the message names for that agent, then run the command again. |
| `SND-CONTEXT-026` | An agent's user-wide config has a `sindri` MCP entry, so every session on the computer reaches work context. | Remove the entry as `sindri doctor` says, then run `sindri mcp register --apply` in the work repo. |
| `SND-CONTEXT-030` | No map yet. | `sindri context map import <file>` |
| `SND-CONTEXT-031` | A map file or review file can't be used: bad path, too large, unreadable, a bad entry or an unlisted repo. Nothing changed. | Correct what the message names, then import or apply the file again. |
| `SND-CONTEXT-032` | The map file refers to a node that it doesn't define. Nothing was written. | Add the node or drop the reference, then import again. |
| `SND-CONTEXT-033` | The export path can't be used, or it is outside Sindri's exports folder. | Leave the path out, or give a plain name under the folder that the message names. |
| `SND-CONTEXT-034` | The map file changed after you confirmed its hash. Nothing was written. | Run `sindri context map import <file>` again and confirm the new hash. |
| `SND-CONTEXT-035` | The probe file is invalid: bad path, too large, bad JSON or a bad probe. Nothing ran. | Fix the entry that the message names. |
| `SND-CONTEXT-036` | There is no probe file, or Sindri can't read it. | Pass `--file <path>` to `sindri context eval probes`, or put the file where the message says. |
| `SND-CONTEXT-037` | The name matches several nodes of the map. | Ask again with one of the keys that the message lists. |
| `SND-CONTEXT-040` | Another heavy job held the lock too long, or the lock can't be used, so the backtest or the map check didn't run. | Wait for the job that the message names, then run the same command again. `sindri doctor` shows the holder. |
| `SND-CONTEXT-042` | Labeling is off or over its token cap, or no agent CLI gave an answer it can use. | Read the message. Turn on `context.labeling.enabled`, raise `maxTokens` or `maxTokensPerSync` there, or check the agent CLI. |
| `SND-CONTEXT-043` | A review file has no decided entry for the latest draft, names an item not in its queue, or has a disallowed verdict. | Export the queue again with `sindri context map review --export` and decide in the new file. |
| `SND-CONTEXT-044` | There is no draft map. | Run `sindri context map build` or `sindri context map propose <file>`, or leave out `--draft`. |
| `SND-CONTEXT-045` | The repo isn't one that this caller can read. | Name a repo of the profile. A session names its own repo. |
| `SND-CONTEXT-046` | The draft can't become the current map: there is none, it has undecided items, or it changed meanwhile. | Run `sindri context map review` and decide the items, then run `sindri context map promote` again. |
| `SND-CONTEXT-047` | A review decision or an undo names something that isn't there, is already undone or doesn't fit. | List again with `sindri context map review --list`, or `--history` for an undo. |
| `SND-CONTEXT-048` | Git can't read the repo: a commit, a file, the history, the search, the default branch or the origin. | Check the checkout in the profile and that the commit exists. |
| `SND-CONTEXT-056` | A sync of that source is running, so Sindri didn't start another one or change the source. | Wait for it to end. `sindri context sources status` shows it. |
| `SND-CONTEXT-058` | The source name isn't one that this profile syncs. | Pick a name from `sindri context sources status` or `sindri index status`. |
| `SND-CONTEXT-059` | A sync reached its time cap and stopped partway. It keeps what it read. | Nothing to do: the next run continues. `sindri context sources sync` starts one now. |
| `SND-CONTEXT-070` | The profile's Linear address is malformed or not allowed, or a loopback address has a token that isn't `env:` or `file:`. | Correct what the message names under `context.sources.linear`, or remove `url` to use Linear's own address. |
| `SND-CONTEXT-071` | Linear refused the key: it is missing, revoked or lacks read access. | Create a read-only personal API key and store it behind `context.sources.linear.token`. |
| `SND-CONTEXT-072` | Linear's answer was incomplete or had a shape that this build doesn't know. | Sync again. If it repeats, report the message. |
| `SND-CONTEXT-073` | Linear has no such record, or it changed since it was cited. | Run `sindri context sources sync`, then ask again. |
| `SND-CONTEXT-080` | The backtest found no issue that it can use or score. | Read the counts in the message. Widen `--since` and `--until`, or fix the source that it names. |
| `SND-CONTEXT-081` | No source can give the backtest its issue briefs. | Set `context.sources.linear.teams` in the profile and run it from Sindri. |
| `SND-CONTEXT-082` | The backtest arm name is unknown. | Use an arm that the message lists, or `all`. |
| `SND-CONTEXT-102` | No pin has that name. | Use a name that the message suggests, or run `sindri context pin list`. |
| `SND-CONTEXT-103` | The profile has no pins. | Add one with `sindri context pin set <name>`. |
| `SND-CONTEXT-104` | The pin is newer than the map. | Run `sindri context map build`, then ask again. |
| `SND-CONTEXT-105` | You asked for a concept, and no map is built. | Run `sindri context map build`, then ask again. |
| `SND-CONTEXT-110` | The repo's checkout doesn't hold that commit, or the short sha is ambiguous or also a ref name. | Fetch the commit into the profile repo's checkout, or pass the full sha. |
| `SND-CONTEXT-111` | The two commits share no history. | Pass a base that is on the head's history. |
| `SND-CONTEXT-120` | Sindri no longer holds that map version. | Read the current map, or name a version in the range that the message gives. |
| `SND-CONTEXT-130` | A recognizer in the profile is empty or has a wrong `kind`, `glob`, `pattern` or `keyFrom`. | Fix the entry that the message names. An edit applies on save. |
| `SND-CONTEXT-131` | The profile has too many recognizers, or one pattern is too long. | Remove entries or shorten the pattern, as the message says. |
| `SND-CONTEXT-133` | A graphify limit in the profile isn't a whole number in its range. | Set the key that the message names. 0 means no limit. |
| `SND-CONTEXT-134` | A profile pattern ran out of time while Sindri cleaned a draft map. | Simplify the pattern that the message names. |
| `SND-CONTEXT-140` | `hops` isn't a comma list of `state`, `flow`, `dependency` and `component`. | Pass only those words. |
| `SND-CONTEXT-150` | A glob under `context.code` in the profile isn't a repo-relative glob. | Fix the entry that the message names. |
| `SND-CONTEXT-151` | A list under `context.code` in the profile has too many globs. | Remove globs until the list fits the limit in the message. |
| `SND-CONTEXT-154` | A scoping step's session asked about a node outside its run's graph and gave no reason. | Pass `outside: true` and a reason. |
| `SND-CONTEXT-171` | A pin isn't valid, or the request has no pin to set or remove. | Correct what the message names and run `sindri context pin set` again. |
| `SND-CONTEXT-172` | A pin names a feature that the map doesn't have, or no map is built to check it. | Build the map first, or pin without `--feature`. |
| `SND-CONTEXT-173` | Two pins would get the same id, or one request sets and removes the same pin. | Pass `--id`, give one pin an `id:` in the profile, or do one change at a time. |
| `SND-CONTEXT-174` | No pin has that id. | Run `sindri context pin list` and use an id from it. |
| `SND-CONTEXT-175` | The pin has folder rules that were written outside the app, so it wasn't removed. | `sindri context pin remove <id> --with-folder-rules` removes the rules too. |
| `SND-CONTEXT-176` | The pin is set in a repo's own profile. | Edit it in that repo's profile. |
| `SND-CONTEXT-177` | The pin list file can't be read, or a block in it has no name. | Fix the file at the line that the message names. |
| `SND-CONTEXT-179` | A pin suggestion request is wrong: not exactly one of concept, search or line, or a bad or too long value. | Send what the message asks for. |
| `SND-CONTEXT-190` | The draft map changed: a rebuild replaced it, or someone promoted it. | Run `sindri context map review` on the current draft, then repeat your step. |
| `SND-CONTEXT-191` | A map names a commit that isn't 7 to 40 hex characters, or names a repo twice. | Run `sindri context map build` again. If it repeats, report the message. |
| `SND-CONTEXT-200` | That area or concept isn't in this map, or the area holds nothing of the concept. | Open the concept again, or list the areas with `sindri context map whole`. |
| `SND-CONTEXT-230` | A sync made a page of records that the store refuses. | Report the message. |
| `SND-CONTEXT-231` | The embedding model didn't answer, or its vectors can't be used. | Check that Ollama runs and has the model, then run `sindri index embed`. |
| `SND-CONTEXT-232` | The embedding vectors don't have the same size, or don't fit the search. | Check the embedding model, then run `sindri index embed`. If it repeats, report the message. |
| `SND-CONTEXT-240` | Every model harness that the call may try is at its usage limit or fails. | Wait and run it again, or add a harness to `context.models`. |
| `SND-CONTEXT-241` | None of the model harnesses the call may try is installed. | Install one, or name another in `context.models`. |
| `SND-CONTEXT-250` | A page action names a concept that the map doesn't have. | Use a concept that the message suggests, or leave it out. |
| `SND-CONTEXT-251` | A page names a surface or action key that the current map doesn't have. | Run `sindri context page list --suggested` and use a key from it. |
| `SND-CONTEXT-252` | The page's repo is unknown, differs from the stored one, or the page is in several repos. | Pass `--repo` with a repo that the message names. To move a page, remove it and set it again. |
| `SND-CONTEXT-253` | A page list has too many pages, actions on a page or concepts on an action. | Remove entries until it fits the limit in the message. |
| `SND-CONTEXT-254` | A page or action id repeats, a request sets and removes a page or removes it twice, or a page has no `id:`. | Pass `--id`, rename one, or give the page an `id:` in the profile, as the message says. |
| `SND-CONTEXT-255` | A page or action name is empty, too long, or starts or ends with a space. | Correct the name. |
| `SND-CONTEXT-256` | A `--action` value is badly written, or the request has no page to set or remove. | Write it as `--action "Name=action:Key->concept-a,concept-b"`, or name a page. |
| `SND-CONTEXT-257` | No page has that name. | `sindri context page list` shows the named pages. |
| `SND-CONTEXT-258` | `context_pages` names a concept or repo that doesn't exist. | Use a name that the message suggests, or a repo of the profile. |
| `SND-CONTEXT-259` | The pasted page list is empty or too large. | Paste one page per block: its name, then one action per line. |
| `SND-CONTEXT-260` | The map build ahead of yours wrote nothing for 30 minutes, so yours gave up waiting. | Run `sindri jobs`, look at that job with `sindri jobs show <id>`, cancel it if it hangs, then build again. |
| `SND-CONTEXT-262` | A key or another field in the map file looks like a secret. Nothing was written. | Rename the key, or take the secret out of the field, then import again. |
| `SND-ENGINE-001` | The Temporal server didn't answer. | `sindri doctor`; `sindri serve` starts the dev server. |
| `SND-ENGINE-004` | An agent run ended its turn and has not reported. | Open Needs you. |
| `SND-ENGINE-005` | An agent sat idle with no report. Its session was ended and the step has not run again. | `sindri doctor` names it. |
| `SND-EVOLVE-001` | The toolkit repo couldn't be read as a git repository. | check the ring-0 repo's path in repos/&lt;name&gt;.yaml |
| `SND-EVOLVE-002` | No offline comparison exists for that artifact yet. | only the scope.draft prompt can be compared in this release (spec amendment 4) |
| `SND-EVOLVE-003` | A pull request couldn't be read with gh. | check the PR number and `gh auth status` |
| `SND-EVOLVE-004` | That proposal can't be adopted. | sindri evolve show &lt;id&gt; says what is missing: a won comparison, the safety clause, or a clean leak check |
| `SND-EVOLVE-005` | That channel change isn't allowed yet. | sindri channel status shows why and what to run |
| `SND-EVOLVE-006` | That action needs an interactive terminal. | run it yourself in a terminal |
| `SND-EVOLVE-007` | The confirmation didn't match. | rerun and type the characters shown |
| `SND-EVOLVE-008` | No artifact in the registry has that id. | sindri evolve status lists the registered artifacts; sindri evolve init refreshes the registry |
| `SND-EVOLVE-009` | The judge model must differ from the model that wrote the outputs. | set models.adjudicator to a different model than models.scoping |
| `SND-EVOLVE-010` | The artifact registry is empty. | sindri evolve init |
| `SND-EVOLVE-011` | The toolkit repo has no GitHub remote called origin. | git remote add origin &lt;github url&gt; in the toolkit repo |
| `SND-EVOLVE-012` | That pull request can't be reflected on. | reflect only reads merged PRs by an allowed author (evolve.prAuthors) |
| `SND-EVOLVE-013` | gh returned a reply in an unexpected shape. | update gh, then rerun |
| `SND-EVOLVE-014` | Publishing writes into the working tree, which is on the default branch. | git switch -c docs/sindri-proposals-&lt;week&gt;, then rerun sindri evolve publish |
| `SND-EVOLVE-015` | The privacy gate has no private terms to check against. | add your workplace's names to privacy.denyTerms in the private profile; or pass --no-privacy-terms to publish with the private-terms layer skipped (the other five layers still run) |
| `SND-EVOLVE-016` | That proposal's status doesn't allow a comparison. | sindri evolve show &lt;id&gt; prints its status; a rejected, adopted, merged or staged proposal is never compared again |
| `SND-EVOLVE-017` | A private repo has no usable built code index (none, unbuilt or damaged), so publish can't check proposals for its identifiers. | sindri index build --repo &lt;name&gt; (remove a damaged index file first), then rerun sindri evolve publish |
| `SND-EVOLVE-018` | The English word list publish uses to tell private identifiers from ordinary words is missing. | install a word list at /usr/share/dict/words (or point SINDRI_WORDS at one), then rerun sindri evolve publish |
| `SND-EVOLVE-019` | Publish couldn't list a private repo's tracked files, so it can't check proposals for their names. | check that the repo file's path is that repo's git checkout on this machine, then rerun sindri evolve publish |
| `SND-FORGE-001` | No forge is configured. | Set `workflow.forge.adapter` in the profile, or run `git remote add origin <url>`. |
| `SND-FORGE-002` | The forge turned the call away: a host, a credential or an input it does not accept, or a head branch on a fork. | Read the reason in the message. Check `workflow.forge.hosts` and `workflow.forge.credential` in the profile. |
| `SND-FORGE-003` | The forge has no such pull request, branch, check log or text file, or the branch has no commits. | Check the link or the name in the message, and that the token can see the repository. |
| `SND-FORGE-004` | The forge didn't answer, answered with a failure or limits the requests, or a git push failed. | Read the message. For a failed push, fix what git says. Otherwise try again later. |
| `SND-FORGE-005` | GitHub refused this request for the repository. | Give the token access to the repository, then try again. |
| `SND-FORGE-006` | The organization needs the token authorized for single sign-on. | Authorize the token for the organization on GitHub, then try again. |
| `SND-GW-001` | The MCP gateway got a line that isn't a JSON-RPC request. | Send one JSON-RPC message per line. |
| `SND-GW-002` | Sindri didn't answer the MCP gateway in time. | `sindri status`; the gateway reconnects on its own once Sindri is back. |
| `SND-GW-003` | Sindri's answer to the MCP gateway wasn't a JSON-RPC reply. | `sindri doctor`; check that the repo header names a profiled repo. |
| `SND-HEAL-001` | `sindri self-heal draft` could not write the draft under `$AW_STATE_DIR/self-heal/drafts/`. | Check that the state dir is yours and writable (the details name the path), then run the self-heal again. |
| `SND-INDEX-001` | All heavy-job slots are busy. | wait for the holder to finish; `sindri doctor` shows it |
| `SND-INDEX-002` | The repo path is not a git repo. | check repos/&lt;name&gt;.yaml path |
| `SND-INDEX-003` | The index input is larger than index.maxTotalMB. | add generated or vendored paths to index.denyPaths, or raise index.maxTotalMB |
| `SND-INDEX-005` | The embedding URL is not loopback. | set index.embeddings.url to http://127.0.0.1:11434 (or disable embeddings) |
| `SND-INDEX-006` | The local embedding server failed. | sindri index setup (starts Ollama checks and pulls the model) |
| `SND-INDEX-007` | The profile still has a `context.sources.onyx` section; Sindri no longer runs or reads Onyx. | remove the `onyx` entry under context.sources in profile.yaml |
| `SND-INDEX-008` | graphify is missing, failed or wrote no usable graph. | if graphify or its sandbox is missing: sindri index setup; if graph.json is over the cap: raise index.graphMaxMB (max 512); then sindri index build |
| `SND-INDEX-009` | A source token pointer does not resolve, the source refused the token, or its file is wider than 0600. | run sindri index connect &lt;source&gt; at your terminal; for a file: pointer, chmod 600 the file |
| `SND-INDEX-010` | A repo the profile lists is unreadable with this token; the message names each one. | give the fine-grained token read access to those repos (Contents, Issues, Pull requests, Metadata), then sindri index connect github |
| `SND-INDEX-011` | The source, repo or host is not in the profile; no request was sent. | add it under context.sources in the profile |
| `SND-INDEX-013` | A Slack channel is not in the profile, or is a direct message; no request was sent. | add the channel id to context.sources.slack.channels |
| `SND-INDEX-014` | `sindri onyx down --purge` could not remove a container, volume, keychain entry or the onyx/ directory an old `onyx up` left. | start Docker (or fix the named step) and run `sindri onyx down --purge` again; it resumes from what is left |
| `SND-INDEX-404` | No index has been built for this repo. | sindri index build --repo &lt;name&gt; |
| `SND-BOARD-003` | The card is hands-off, so Sindri does not start a run on it or move it on its own. | Work on the card yourself, or turn automation back on with `sindri board card hands-off <card> --off`. |
| `SND-BOARD-005` | Rex can't focus the session: `rex` isn't on the PATH, the Rex server doesn't answer `rex version`, the block is unknown, or Rex gave no session id. | Open the Rex app, or use the card's `>_ Peek` terminal. |
| `SND-BOARD-006` | A warning from `sindri board wall`: some Rex blocks outside tmux stay where they are, because they have no window of their own or share one. | Look at those blocks in Rex. Nothing else failed. |
| `SND-BOARD-007` | The pull request commenter is not in `boards.babysitter.allowedReviewers`, so the babysitter ignores the comment. | Add the login to that list in the profile when you trust it. |
| `SND-BOARD-008` | The column's workflow binding closes a circle: the board's "on enter" and "on exit" bindings would move a card round on their own. The message names the columns. Saving, previewing and switching the binding back on are refused. | Change the outcome column of one binding in the circle, or switch that binding off. For a loop that should go round a few times, give every column in it a `maxAutoEntries` of 2 to 5. |
| `SND-BOARD-009` | A column's binding pins a workflow revision that is not active, or another repo than the board's. A workflow with no active revision can't be bound. | Activate a revision (`sindri wf activate <slug>`), then save the binding again. |
| `SND-BOARD-010` | The board has no binding with that id. | Read the board's bindings again. |
| `SND-BOARD-012` | That part of the boards is not built yet, so nothing was done. | There is nothing to run again. |
| `SND-BOARD-013` | The earlier reply with this id was refused or released. | If it was released, check the card or the agent's terminal first. Then send the text as a new reply. With the CLI, leave `--reply-id` out or give a new one. |
| `SND-BOARD-404` | No board has that id. | Run `sindri board list` to list the boards. |
| `SND-BOARD-409` | A board with that name already reads that repo. | Pick another name, or run `sindri board list` to find the board that has it. |
| `SND-CARD-001` | The PR, run, session, branch or evidence is linked to another card that is other work. Nothing was merged: the conflict shows on the card that asked. | Run `sindri board card show <card>` on both cards, then link it to the right one. In a workflow, set `evidence` on the `board_card_upsert` step to use the card that holds it. |
| `SND-PROOF-001` | The check changed during a proof, its SHA-256 digest no longer matches, or the script is invalid. An invalid script is not a JSON object, is over 64 KB, names a key twice, signs in, or has no step after its `goto`. | Correct the script and hand it in again. |
| `SND-PROOF-002` | There are no two commits to compare. | Commit the repair, run `git fetch` in the card's worktree, or name the old commit with `--old`. |
| `SND-PROOF-003` | Git could not check out a commit for the proof. | Check the repo has both commits and enough disk space for the checkout. |
| `SND-PROOF-004` | The app of one commit did not start. The proof then says "can't tell". | Read the reason on the card and correct the app's start. |
| `SND-PROOF-005` | The checks and proofs can't be read or written. | Check `$AW_SINDRI_HOME/proofs`. |
| `SND-PROOF-006` | The card has no check, or no picture of that commit. | Run `sindri board card proof-check <card> --file <path>`. |
| `SND-PROOF-007` | The proof head, digest or runner does not match. | Rerun the proof on the current PR head. |
| `SND-PROOF-008` | The outcome is invalid or the pack has no objective comparison. | Include a valid before and after comparison or invariant. |
| `SND-PROOF-009` | The change failed its proof: the command ended with 2, an objective value got worse, or the pack says `FAIL`. | Read the message, correct the code, and run the proof again. |
| `SND-PROOF-010` | The board has no proof command, or its repository is not one of the profile's. | Run `sindri board settings <board> --proof-runner-cmd <program> <arguments>`, or add the repository to the profile. |
| `SND-PROOF-011` | The proof command is broken, so the change was not judged: it ended with another code than 0 or 2, ran too long, could not start, or ended with 0 and left no outcome that can be used. A benchmark also ends so when the computer stays busy or its samples vary too much, and a screen when nothing judged it. | Repair the command or the computer, then run the proof again. The card's agent is not told. |
| `SND-PROOF-012` | The proof passed and is not what the card asks for: the card asks for a measured value that got better. Or the owner exempted the card, so nothing ran. | Print a `metricDelta` outcome with a real measurement, or set the card with `sindri board card proof-policy <card> --mode invariant-only`. |
| `SND-PROOF-013` | The screen's new picture can't be accepted: it did not change, is accepted already, has layout faults, does not look right, or there is no picture. | Read `sindri board card proof <card>`, correct the screen and run the proof again. |
| `SND-MISSION-016` | The mission packet has no objective proof criterion, so nothing says what it must change. | Add at least one objective before and after value, or an invariant, to `proofCriteria` in `plan/mission.json`. |
| `SND-MISSION-017` | The mission does not close with a whole post-ship audit: live delivery, sprawl or performance has no objective criterion. | Run `write_packet.py` again. It adds all three to `proofCriteria` in `plan/mission.json`. |
| `SND-CARD-404` | No card has that id. | Run `sindri board show <board> --json` to list a board's cards. |
| `SND-CARD-409` | The card changed since you read it (the `--version` you sent is old, or other writes kept winning). | Run `sindri board card show <card>`, then retry with its version. |
| `SND-GATEWAY-001` | The gateway endpoint is off: `harness.gateway.enabled` isn't `true` in the profile. | Set `harness.gateway.enabled: true` in the profile (edits apply on save), then ask again. |
| `SND-GATEWAY-002` | The directory isn't inside a profiled repo, so no gateway token can be scoped to it. | Run it from a checkout or worktree of a repo in the profile (`sindri repo status`). |
| `SND-GATEWAY-003` | `/sindri/gateway/mcp` got no bearer token, an unknown one or an expired one (HTTP 401). | Mint a new token with `sindri gateway token` and send it as `Authorization: Bearer <token>`. |
| `SND-GATEWAY-004` | A tool call through `/sindri/gateway/mcp` named a `repo` other than the one its token is scoped to. | Drop the `repo` argument (the token's repo is the default), or mint a token from the other repo's checkout. |
| `SND-INST-409` | The standing instructions changed since you read them (`expectedSha256` mismatch). | Reload the standing instructions, merge your edits, and save again. |
| `SND-ITEM-404` | No such item in the ledger. | Run `sindri observe` to list items. |
| `SND-ITEM-409` | The item or decision changed since you looked, or is already closed or decided. | Read it again (`sindri items`), then act on what it says now. |
| `SND-JOB-001` | The job was interrupted: its process stopped while it ran. | `sindri jobs show <id>`, then start the work again if it didn't start itself. |
| `SND-JOB-002` | Too many jobs are running. | Wait for one to end, or `sindri jobs cancel <id>`. |
| `SND-JOB-003` | The job is not waiting for a model harness, so it can't be resumed. | `sindri jobs show <id>` |
| `SND-JOB-004` | A context map refresh wrote no progress line for 30 minutes and was stopped. | Read `sindri jobs show <id>`, then refresh again. |
| `SND-JOB-404` | No job has that id. | `sindri jobs` |
| `SND-JOB-409` | A job of that kind already runs for the same thing, or this job already ended. | `sindri jobs show <id>`, or wait for the running job. |
| `SND-LAUNCH-001` | The terminal did not open the launched session. With tmux the session still runs. | Run `sindri agents` to find the session before you start another one. |
| `SND-LAUNCH-002` | Sindri has no terminal window to open the agent in. | Run `sindri launch init`, or run Sindri where it can open a window. |
| `SND-LAUNCH-003` | The agent's program is not installed, did not start, or no agent of that name is in the catalog. | Run `sindri launch show`, then install the agent or name one from the list. If no agent is set, run `sindri profile set workflow.agent.target <id>`. |
| `SND-LAUNCH-004` | The repo of this work is not in the profile or not on disk, or its worktree or branch can't be used. | Do what the message names. To add a repo, run `sindri repo add <path>`. |
| `SND-LAUNCH-006` | No session can be resumed or attached to, or its conversation can't go on. | Attach if the session still runs. Otherwise open the item again for a new session. |
| `SND-LAUNCH-007` | Sindri restarted during the start, the start took too long, or it waited 5 minutes for other starts. A message on a board card starts its agent again by itself, 3 starts at most. Nothing else is tried again. | Run `sindri agents` to see if a session started. If none did, start it again. |
| `SND-LAUNCH-008` | A start is already under way for this item. | Wait until it starts or fails, then look again. If a session already works on it, write in that session. |
| `SND-LAUNCH-009` | The start took too long, or tmux did not start the session. A session or a window may have opened. | Run `sindri agents` first. If the message names tmux, do what it says. |
| `SND-LAUNCH-010` | The agent has used its budget for today, or it has a budget and Sindri can't read its spend. | Budget used: wait for tomorrow, raise `agents.<id>.dailyBudget` or pick another agent. Spend can't be read: remove that key or pick another agent. |
| `SND-LAUNCH-011` | `launcher.json` is wrong or can't be read. An unusable file stops every agent. A bad `viewer` or `host` stops the starts you make yourself. A bad agent entry stops only that agent. | Correct what the message names. `sindri launch init --force` replaces the file. |
| `SND-LAUNCH-012` | This agent entry isn't approved to run a step with nobody watching, or it changed after the approval. | Run `sindri launch show <id>` and put its `argvHash` under `agents.<id>.stepArgvHash` in the profile. |
| `SND-LAUNCH-013` | The agent can't take the model or the permissions that the step asks for. | Choose an agent or a model that the message allows. |
| `SND-LAUNCH-014` | The sandbox can't run on this computer. | Run `sindri doctor` and repair what it says about the sandbox. |
| `SND-LAUNCH-015` | The sandbox can't hold this agent inside the step's permissions. | Do what the message names, or choose another agent, then start a new run. |
| `SND-LAUNCH-016` | The sandbox tested itself before the start and a test failed, so nothing started. | The message names the failed part. Repair it, then start again. |
| `SND-LAUNCH-017` | The agent's sign-in can't be used for a step: it is missing, expired or not supported. | Read the message. For the separate sign-in, run `sindri sandbox login <claude-code|codex>`. |
| `SND-LAUNCH-018` | Sindri could not make the GitHub token for the agent. | Read the reason: the app's key is missing, GitHub refused, or there is no network. Repair that and try again. |
| `SND-LAUNCH-020` | The start has to wait: the computer has too little free memory, or the card already has an agent. | Wait. With low memory it starts by itself. With a second agent, wait until the first one has ended. |
| `SND-LAUNCH-021` | Sindri could not install the repo's packages before the step: the install failed or took too long, or there is no lockfile. | Make the install work in the repo, commit the lockfile, then run the step again. |
| `SND-LAUNCH-022` | Sindri could not write its pre-push check into the step's worktree, so the step did not start. | Check the rights of the repo's hooks folder, then start again. |
| `SND-LAUNCH-024` | Sindri could not mark the step's worktree as trusted in the agent's settings file. The file is unchanged. | Accept the agent's trust question once by hand, or repair the file that the message names. |
| `SND-LAUNCH-025` | T3 Code can't be reached, or it refused the call. | Open T3 Code and start again. If the message names the `t3` command, install it. |
| `SND-LAUNCH-026` | The launcher's host is T3 and no T3 Code project contains the repo, so nothing starts. | `t3 project add <repo>` |
| `SND-LAUNCH-027` | T3 Code has no enabled provider for this agent. | Enable it in T3 Code's settings, or choose another agent. |
| `SND-LAUNCH-028` | No agent may run a step, so the second opinion has nowhere to run. | Run `sindri launch show` and put an agent's `argvHash` under `agents.<id>.stepArgvHash` in the profile. |
| `SND-LAUNCH-029` | A fact file of a step would overwrite a file that git tracks. The file is unchanged. | Rename or untrack the file that the message names. |
| `SND-LAUNCH-030` | The agent entry's `sessionIdPattern` took too long on a session id, so Sindri did not record the id, or did not start or resume the session. | Simplify the pattern, or try again when the computer is less busy. |
| `SND-LAUNCH-404` | No launch has that id, this session may not see it, or Sindri has not recorded yet what started it. | Use the id that the start returned. Try again after a few seconds. |
| `SND-LEDGER-001` | The ledger was written by a newer sindri. | Upgrade sindri (`git pull` then `scripts/install-cs.sh`), then rerun. |
| `SND-LEDGER-002` | The ledger can't be written or read. | `sindri doctor` |
| `SND-LEASE-001` | Another Sindri process holds the lease, so this one doesn't start. | Use the running one (`sindri status`), or `sindri stop` first. |
| `SND-LEASE-002` | This process lost the lease. | `sindri restart` |
| `SND-LEASE-003` | The work started under an older lease, so nothing was done. | Run it again. |
| `SND-LEASE-004` | Load on this computer stops Sindri from saving right now. | Wait. Sindri keeps trying and goes on by itself. |
| `SND-LIB-001` | A key under `context.sources.library` in the profile is wrong. The message names the key and the allowed values. | Fix that key. An edit of the profile applies on save. |
| `SND-LIB-010` | A design doc has a missing or bad front matter key, `aw-doc` names a newer version of the convention, or the front matter never closes. | Write the key as `docs/conventions/design-docs.md` says. Check with `sindri library validate <path>`. End the front matter with a `---` line. |
| `SND-LIB-011` | A design doc has an item id of a bad shape, such as `REQ-` with no number. | Give the item a number. |
| `SND-LIB-012` | Two design docs in one scope share a doc id. The one at the lowest path keeps it. | Rename one of them. |
| `SND-LIB-013` | A design doc defines one item id twice. | Rename one, or turn the second into a reference. |
| `SND-LIB-014` | An acceptance criterion (`AC`) has no requirement in its section and no table row pairs it. | Put it under its requirement, or add a row to the Traceability table. |
| `SND-LIB-015` | A design doc refers to an item that its scope doesn't have. | Fix the reference, or add the item. |
| `SND-LIB-016` | A design doc's `parent` or `supersedes` names a doc that is not known. | Use an id of the same scope, or the full reference. |
| `SND-LIB-017` | A generated design doc is stale: the `packet.json` beside it changed after the doc was made. | Generate the doc again. |
| `SND-LIB-018` | A design doc's items were not read: it is over 1 MiB, has too many items (2,000) or references, has a line that took too long to read, or the secret scrubber withheld its text. | Split the doc or the long line, or remove the secret. |
| `SND-LIB-019` | A file looks like a design doc but is not read: `aw-doc:` is not the plain number 1, or a blank line stands before the first `---`. | Write `aw-doc: 1` unquoted, and make `---` the file's first line. |
| `SND-LIB-404` | No design doc that you may read has that id. | Run `sindri library list` for the ids. |
| `SND-SKILL-001` | A skill step waits on you: its result file isn't a valid result. | Open the row in Needs you, then ask the agent in its session to write the result file again. |
| `SND-SKILL-002` | A skill step waits on you: its result file names another skill. | Open its session and ask the agent to write this skill's result. |
| `SND-SKILL-003` | The step failed: the skill gave a verdict that its `block.yaml` doesn't map. | Map the verdict in the skill's `block.yaml`, or fix the skill. Check what the run already did, then rerun it. |
| `SND-SKILL-004` | The step failed: the result lacks a declared output, or names a path that is missing or not allowed. | Read the detail. Check what the run already did, then run `sindri wf rerun <run> --from <node>`. |
| `SND-SKILL-005` | The skill needs a program, MCP server, skill or agent that this computer lacks, or its `requires.yaml` is bad. | Install what the message lists (`./setup.sh`, or `./setup.sh --install-agents`), then rerun the step. |
| `SND-SKILL-006` | The `pr` input isn't a PR number or link, or it names another repo than the checkout's `origin`. | Give `42`, `owner/repo#42` or the PR's link, and check the step's repo. |
| `SND-SKILL-007` | The agent's copy of `SKILL.md` is missing or differs from the one Sindri loaded. | Run `./setup.sh` in the toolkit checkout, or point `AW_SINDRI_SKILLS_DIR` at the folder the agent reads. |
| `SND-SKILL-008` | Sindri couldn't fetch the pull request's head from `origin`. | Do what the message says about access, the ref or the network, then rerun the step. |
| `SND-VIEW-001` | The views can't be read or stopped at an event. | `sindri views rebuild` |
| `SND-BUILD-001` | The running Sindri is not the installed build. | `sindri restart` |
| `SND-SCHED-001` | A background service or a part of a workflow step failed. | Read the message; `sindri doctor`. |
| `SND-SVC-404` | The profile names no service with that name, or this build doesn't have it. | `sindri services` |
| `SND-CODE-001` | A workflow's code step doesn't compile. | Fix the line the message names. |
| `SND-CODE-002` | A code step ran past its timeout. | Make the code faster or do less in one step. |
| `SND-CODE-003` | A code step used more memory than its limit. | Read less at once in the code. |
| `SND-CODE-004` | A code step failed while running, or its result isn't JSON or is over 1 MiB. | Read the message and fix the step's code. |
| `SND-CODE-005` | Sindri can't start the code runner. | Run `scripts/install-cs.sh`, then check with `sindri doctor`. |
| `SND-HOME-002` | No Home row has that id. | Open Home and pick a row again. |
| `SND-HOME-004` | That action doesn't apply to this Home row. | Open the row. |
| `SND-HOME-013` | The answer text is empty or too long. | Write a shorter answer in one paragraph. |
| `SND-HOME-016` | The evidence or head commit changed since you read the decision. | Read it again, then act. |
| `SND-HOME-017` | That decision is already closed or answered. | Open the run to see the answer. |
| `SND-HOME-018` | A newer question took this one's place, so nothing was sent. | Read the decision again. |
| `SND-HOME-019` | The card changed since you read it. | Read it again, then act. |
| `SND-LOCK-001` | Another sindri run holds the lock. | wait a moment and rerun; `sindri doctor` shows the holder |
| `SND-LOCK-003` | This run's fencing epoch is stale; another run took over. | Nothing to do; the newer run continues. Check `sindri doctor` if this repeats. |
| `SND-LINEAR-001` | The write key you gave is the same key as the read key. It was not saved. | Make a second key with write access in Linear and add that one. |
| `SND-LINEAR-002` | Sindri has no write key for Linear that it can use. Nothing was sent. | Add a write key in the app: Settings, Connections, Linear. |
| `SND-LINEAR-003` | The team is not one you picked for Sindri, or you saved the connection with no team. | Add the team in Settings, Connections, Linear. |
| `SND-LINEAR-004` | Linear refused the key: it is wrong, revoked or has no write access. | Make a new key in Linear and add it in Settings, Connections, Linear. |
| `SND-LINEAR-005` | Linear has no such issue, comment or project in your teams. It was deleted, moved or not synced yet. | Check the key in Linear. A new issue shows after the next sync. |
| `SND-LINEAR-006` | A change names a state, member, label, cycle or parent that the team does not have, or a team is not synced yet. Nothing was sent. | Do what the message says: pick the value again from the lists, or wait for the next sync. |
| `SND-LINEAR-010` | Sindri could not reach Linear, so nothing was changed. | Check the network and try again. |
| `SND-LINEAR-011` | The change was sent and Linear did not confirm it, so it may or may not have landed. | For a comment or a reply, look in Linear first. The app retries safely. For `sindri linear project create` or `project update`, pass the `--client-id` that the message names. |
| `SND-LINEAR-012` | Linear's rate limit was reached. Nothing was changed. | Try again after the time in the message. |
| `SND-LINEAR-013` | Linear saved the change, but Sindri did not store the answer. | Nothing to do: the next sync shows it. Don't send it again. |
| `SND-LINEAR-014` | No keychain on this computer took the write key, or gave it up on Remove. | Unlock your keychain and try again. You can also keep the key in 1Password and set `writeToken` to its `op://` address. |
| `SND-LINEAR-015` | Linear refused the change, or Sindri refused it first: a title or text is too long or empty, or a link is not allowed. Nothing was changed. | Read the reason in the message and correct the change. |
| `SND-LINEAR-404` | Sindri has nothing stored for that Linear team yet. | Pick your teams in Settings, Connections, Linear, then wait for a sync. |
| `SND-LINEAR-409` | The issue or project changed in Linear since you read it, or saving your text would delete parts that Sindri does not show. Nothing was sent. | Look at Linear's values in the answer, then save again. For `sindri linear edit`, the message can give an `--over` code. |
| `SND-MATE-001` | A request reached the Mate's forwarder while no Mate launch is open. | `sindri mate restart` |
| `SND-MATE-002` | The Mate didn't start: no agent for it, its files can't be read or written, Rex or tmux refused, or a restart took too long. | Fix what the message names, then run `sindri mate restart`. |
| `SND-MATE-003` | The Mate's connection to Sindri is down, Sindri didn't answer, or a request is over 1 MiB. | Check whether the request took effect. Then run `sindri mate restart`, or send less. |
| `SND-MATE-004` | The Mate watch couldn't read the changes: its scratch store fails or is full, or a record is unknown to this build. | Check the free disk space. `sindri restart` if the running build differs from the installed one. |
| `SND-MATE-005` | A Mate watch already runs. One home has one watch. | Keep the running watch. |
| `SND-MATE-006` | The `--after` cursor isn't one that the watch can accept. | Run `sindri mate watch --until-event` without `--after`. |
| `SND-MATE-007` | The saved progress of the Mate watch can't be read or written, or doesn't fit this ledger. Sindri never resets it. | Check the rights of `mate/cursor.json` in Sindri's home. If you move it away, the watch skips to the newest event. |
| `SND-MATE-008` | Rex or tmux didn't say whether the Mate runs, so Sindri started and stopped nothing. | Try again. |
| `SND-MATE-009` | The Mate can't take or show messages: it isn't running or ready, or its input box holds a draft or takes no letters. | Follow the message. `sindri mate status` shows how to reach its terminal. Send again after that. |
| `SND-MATE-010` | The Mate has a new conversation since this request was written. Nothing was typed. | Read the messages again without `before`, then send again if you still want to. |
| `SND-MATE-011` | The Mate shows a list to pick from, so nothing was typed. | Answer in the Mate's terminal. |
| `SND-MATE-012` | The message id was used for another text, or is too old to tell whether it was typed, so nothing was typed. | Look at the conversation first, then send with a new id. |
| `SND-MATE-013` | The record of messages typed to the Mate is damaged or can't be read or written. Nothing was typed. | If damaged, run `sindri mate restart`, then move `mate/messages.json` away. Otherwise check its rights and the disk. |
| `SND-MATE-014` | The place to read older messages before isn't in the Mate's transcript, or the transcript can't be read. | Ask without `before`. |
| `SND-MATE-015` | No question to the Mate has that id. A restart of Sindri forgets the open questions. | Look at the Mate's conversation first. Then ask again with `sindri mate ask <card> <question>`. |
| `SND-MATE-016` | The question id belongs to another question or is too old, the card has an open question, or another answer exists. | Wait under the open id. For an old id, look at the Mate's conversation before you ask under a new one. |
| `SND-MERGE-001` | The merge was not asked for by the owner: an agent session or the mate asked. Nothing was merged. | Press Merge on the card in the app (at this computer or on a paired device). |
| `SND-MERGE-002` | The pull request changed since you looked. Nothing was merged. | Look again, then press Merge. |
| `SND-MERGE-003` | A review holds the merge: it is not done, asks for changes, has open threads or could not be read. Nothing was merged. | Read the message, finish the review or resolve the threads on GitHub, then look again. |
| `SND-MERGE-004` | The card has an open question. Nothing was merged. | Answer the question, then press Merge. |
| `SND-MERGE-005` | The pull request can't be merged now. The message says why. | Do what the message says, or merge it on GitHub. |
| `SND-MERGE-006` | Sindri can't tell whether the pull request merged. | Look at it on GitHub before you press Merge again. |
| `SND-MSG-011` | The conversation or thread is not in `messages.db`. | Pick one that the Messages page lists. Sindri can't load new ones from Slack yet. |
| `SND-MSG-025` | `$AW_SINDRI_HOME/messages.db` is damaged, can't be used or is from a newer build. | From a newer build: install that build. Can't be opened: check its rights and the free disk space. Damaged: stop Sindri, move `messages.db` and its `-wal` and `-shm` files away, then start it. Drafts in the file go with it. |
| `SND-PROFILE-001` | No profile was found. | Run `sindri profile init`, then `sindri repo add <path>`. |
| `SND-PROFILE-002` | The profile is invalid (doesn't parse, doesn't match the schema, or has a layout Sindri won't edit). | Run `sindri profile validate` and fix each listed key. |
| `SND-PROFILE-003` | The `--if-hash` you passed isn't the live profile's: the file changed since you read it. | Read the profile again and retry with the new hash. |
| `SND-PROFILE-004` | The profile file exists but can't be read (permissions, an I/O error, or a directory at its path). Nothing is written over it. | Check the file's permissions, e.g. `chmod 600 <path>`, or move a directory at that path out of the way, then retry. |
| `SND-PROFILE-005` | The profile file can't be written (permissions or an I/O error). | Check the file's permissions, e.g. `chmod 600 <path>`, then retry. |
| `SND-PROFILE-006` | The hash doesn't match the current profile. | Run `sindri profile validate` for the current hash and retry with it. |
| `SND-PROFILE-007` | A profile already exists there. | Edit it, or pass --force to overwrite it. |
| `SND-PROFILE-008` | This repo has no plan files for --ring0. | Run --ring0 from a repo with docs/superpowers/plans, or run `sindri profile init` without it. |
| `SND-PROFILE-009` | Not inside a git repo. | cd into the repo first. |
| `SND-PROFILE-010` | Removed (#2258): there is no profile approval any more. | nothing to do; edits apply on save |
| `SND-PROFILE-011` | The approval was not confirmed. | rerun and type the first 6 characters of the hash |
| `SND-PROFILE-012` | Removed (#2258): a missing profile is `SND-PROFILE-001`. | sindri profile init |
| `SND-PROFILE-013` | That repo name is already used for another path or file. | pass --name &lt;another name&gt; |
| `SND-PROFILE-014` | That repo name is not valid. | use lowercase letters, digits and dashes (max 39) |
| `SND-PROFILE-015` | Removed (#2258): the live profile is what Sindri reads. | nothing to do |
| `SND-PROFILE-016` | This worktree has no main checkout to add (a bare repo, a separate git dir or a submodule). | pass the main checkout's path; a bare repo has no checkout to index |
| `SND-PROJECT-001` | That project is already on your Projects page. | Run `sindri projects --all` to find it. |
| `SND-PROJECT-002` | Sindri could not read the Linear and GitHub data for the project. | Read the cause in the message, then run `sindri context sources status`. |
| `SND-PROJECT-003` | The Linear project is not in what Sindri has synced. | Check the key or link. If its team is missing, add it to `context.sources.linear.teams`. If the team is there, run `sindri context sources sync`, then try again. |
| `SND-PROJECT-004` | A project field is wrong. The message names it. | Correct the field. For a project you lead, only notes, branches and work items are edited here; change the rest in Linear. |
| `SND-PROJECT-404` | No project has that id or key. | Run `sindri projects`. |
| `SND-PROJECT-409` | The project changed since you read it. | Read it again with `sindri project show <project>`, then retry. |
| `SND-PROP-001` | No such proposal. | `sindri proposals` |
| `SND-QUOTA-001` | The daily cap leaves no room for this stream. | Wait for a running stream to settle, or raise `AW_SINDRI_PROXY_DAILY_USD` and restart Sindri. |
| `SND-QUOTA-002` | The model proxy has a bad budget or connection setting, no provider credential, or can't use `telemetry.db`. | Check `AW_SINDRI_PROXY_DAILY_USD` and the `AW_SINDRI_PROXY_ANTHROPIC` / `_OPENAI` pointers, then restart Sindri. |
| `SND-QUOTA-004` | This agent isn't waiting at the daily cap: it ended, its requests fit again, or the UTC day changed. | Nothing to do. The sheet and the chip go away with the next read. |
| `SND-READY-001` | The review readiness policy, `$AW_SINDRI_HOME/reviews/readiness-policy.json`, is empty, invalid or can't be read. The pull request is held. | Fix what the message names in that file. |
| `SND-READY-002` | This build can't read the project's proof yet, so the pull request is held. | Nothing to run: no build has a reader yet. |
| `SND-READY-003` | The review receipts of the pull request can't be read or written. | Read the message, and check the files under `$AW_SINDRI_HOME/reviews/receipts`. |
| `SND-READY-004` | The readiness decision could not be recorded, so the pull request is held. | Check the rights of `$AW_SINDRI_HOME/reviews/readiness` and the free disk space, then run `sindri review readiness <link>` again. |
| `SND-READY-005` | The project's proof was not read, because the merge base or the diff of the pull request can't be read. | Run `sindri review readiness <link>` again. Check that the forge can show the diff. |
| `SND-READY-006` | A review receipt was asked for by a caller that is not a reviewer session Sindri launched, or its launch has no session id. | Write the receipt from a reviewer session that Sindri launched. |
| `SND-READY-007` | The merge base or diff can't be read, so no receipt was written. | Run `sindri review receipt write <link>` again. Check that the forge can show the diff. |
| `SND-REVIEW-001` | A key under `review` in the profile is wrong. The message names the key and the problem. | Fix that key. An edit of the profile applies on save. |
| `SND-REVIEW-002` | `review.projects` names a project that is not on the Projects page. | Run `sindri projects` and use a project from it. |
| `SND-REVIEW-003` | A check needs `command:`, which is not supported until commands can run in the sandbox. | Use `ci:` with the CI job that runs the command. |
| `SND-REVIEW-004` | Sindri doesn't sync the repository of the pull request. | Add it to `context.sources.github.repos`. |
| `SND-REVIEW-005` | `review.projects[].repos` names a repository that Sindri doesn't sync. | Add it to `context.sources.github.repos`, or remove it from the list. |
| `SND-REVIEW-006` | The fix task's item was created, but its thread was not posted on the pull request. | Press Retry post. The message says why the post failed. If the head moved, run the review again first. |
| `SND-REVIEW-007` | Your GitHub login is not set. | Set it on the Reviews tab. |
| `SND-REVIEW-008` | The Reviews tab has no GitHub connection, and the profile has no token or GitHub refused it. | Connect GitHub. |
| `SND-REVIEW-009` | The GitHub connection needs a new sign-in, or GitHub refused its token. | Sign in to GitHub again. |
| `SND-REVIEW-010` | A review comment was not posted. The message says why. | If the pull request has newer commits, run the review again. If the text looks like it holds a secret, edit it. If GitHub refused the line, post the comment on GitHub. |
| `SND-REVIEW-011` | The pull request has newer commits since you read it (`expectedHead` mismatch). Nothing was submitted. | Reload the pull request to review the new head commit, then submit again. |
| `SND-REVIEW-012` | The review submission input is invalid (bad 40-character lowercase hex `expectedHead`, unknown verdict, or empty body on Request Changes or Comment). | Fix the request fields and submit again. |
| `SND-REVIEW-013` | The review body held text that looks like a secret. Nothing was submitted. | Remove the secret or token from the review body and submit again. |
| `SND-REVIEW-014` | GitHub refused the review submission (for example, approving your own pull request). | Read the message from GitHub and adjust the review or submit on GitHub. |
| `SND-REVIEW-015` | GitHub did not answer the review submission, so it may or may not have landed (`unsure: true`). | Check the pull request on GitHub before retrying; retrying with the same idempotency key is safe. |
| `SND-REVIEW-404` | The forge has no such pull request, or Sindri has not synced it. | Check the repository and the number. For a new pull request, run `sindri index sync`, then try again. |
| `SND-REVIEW-503` | Sindri can't reach the forge and has no saved copy of this pull request. | Try again when you are online. If the message names a refusal, fix that first. |
| `SND-SCOPE-001` | No allowed provider can run scoping. | add anthropic to providers.allowed |
| `SND-SCOPE-002` | A model job failed, timed out or returned junk. | rerun; the message carries the CLI's own error. If it repeats, run `claude -p hello` to check the CLI and its login |
| `SND-SCOPE-004` | The model's answer didn't match the required shape. | rerun; the next round gets the reasons. Persistent: try another models.scoping |
| `SND-SCOPE-005` | The run's token budget is used up. | raise scope.maxTokensPerRun (or maxTokensPerBacktest) in the profile |
| `SND-SCOPE-010` | Linear rejected the token. | check sources.linear.token points at a valid read-only Linear API key |
| `SND-SCOPE-011` | Linear could not be read. | check the project URL and your network, then rerun; the message carries Linear's own error text |
| `SND-SCOPE-020` | The brief file can't be read. | check the path you passed to sindri scope |
| `SND-SCOPE-021` | No output directory for the scope map. | pass --out DIR or set sources.notesDir |
| `SND-SCOPE-022` | That section isn't in the document. | check the heading number (## 13. …) |
| `SND-SCOPE-023` | The project has no issues filed after its brief. | pick a project with later issues, or a shorter --window |
| `SND-SCOPE-024` | Linear isn't configured as a source. | add sources.linear.token (a secret pointer) |
| `SND-SCOPE-025` | Refusing to write a scope map into a git worktree. | use --sources file,code, or write outside the repo |
| `SND-SCRUB-001` | A profile scrub pattern does not compile. | Fix the regex at the named scrub.extraPatterns index, then run `sindri profile validate`. |
| `SND-SCRUB-002` | Staged changes contain likely secrets. | remove them (use a secret pointer or an env var); for a false positive, commit with --no-verify and say why |
| `SND-SCRUB-003` | A different pre-commit hook is already installed, or core.hooksPath points the hook at a directory sindri didn't create (it never writes there). | Add this line to that hook by hand: `sindri scrub --staged \|\| exit 1`. |
| `SND-SCRUB-004` | `scrub --staged` or `--install-pre-commit` ran outside a git repo. | cd into the repo first, or pass --repo PATH to --install-pre-commit. |
| `SND-SCRUB-005` | `git diff --cached` failed, so `scrub --staged` could not scan the staged changes. | Fix the git error shown in the details, then retry the commit. |
| `SND-SCRUB-006` | git's init.templateDir is set to a directory sindri does not own, or could not be read or set. | copy the named hook into that template dir's hooks/ yourself, or `git config --global --unset init.templateDir` and rerun `sindri repo onboard --template` |
| `SND-SCRUB-007` | The commits a push would send contain likely secrets (`scrub --pushed`, which the sandbox's pre-push hook runs). | Rewrite the commit that added each one (a later commit that deletes it still sends it), rotate the secret, then push again. |
| `SND-SCRUB-008` | `scrub --pushed` could not read the pushed commits or one of their diffs, so they were not scanned. | Fix the git error shown in the details, then push again. |
| `SND-SECRET-001` | A secret pointer could not be resolved. | check the pointer in the profile and that the secret exists (env var, file, keychain item or 1Password item) |
| `SND-SECRET-002` | A secret file is readable by other users. | chmod 600 &lt;file&gt; |
| `SND-SECRET-004` | A secret couldn't be stored: neither the OS secret store nor the owner-only file took it. | on Linux install libsecret (secret-tool) or check the Sindri home is writable by you; on macOS unlock the login keychain; then run the command again |
| `SND-SESSION-001` | A source of the session list failed or was too slow in the last pass, so the list may be incomplete. | Wait for the next pass. If it stays, read the problem row: for a Claude session record that can't be opened, check the rights of the file it names. |
| `SND-SESSION-002` | Sindri can't list agent sessions here: `unsupported-platform`, `proc-unreadable` or `disabled`. | For `disabled`, set `sessions.enabled` to true in `launcher.json` (`$AW_STATE_DIR/launcher.json`), then run `sindri restart`. For the others there is nothing to run. |
| `SND-SESSION-003` | A test override (`AW_SESSIONS_PROC_ROOT` or `AW_SESSIONS_CLAUDE_DIR`) is set, so the sessions shown may be test data. | Unset the variable and restart Sindri. |
| `SND-SESSION-404` | No live session has that ref, or it has ended. | Run `sindri agents`. |
| `SND-SESSION-409` | The session at that ref is another process now. | Read the session again with `sindri agents show <provider>/<id>`. |
| `SND-CONN-001` | No connection has that name. | `sindri connection list` shows the names |
| `SND-CONN-002` | The connection has to be signed in again. | run `sindri connection add &lt;name&gt;` again |
| `SND-CONN-003` | Nobody finished the browser sign-in in 5 minutes. | run the command again and finish the consent page |
| `SND-CONN-004` | The sign-in callback's state did not match this sign-in. | run the command again; do not reuse an old consent link |
| `SND-CONN-005` | The provider refused to refresh the token. | sign in again |
| `SND-CONN-006` | The connection's secret could not be stored, read or deleted. | see `SND-SECRET-004` |
| `SND-CONN-007` | The preset needs a client id and none was given. | pass `--client-id` |
| `SND-CONN-008` | The connection name is not `&lt;service&gt;:&lt;label&gt;` in lowercase. | use letters, digits and `-`, 1 to 32 characters per part |
| `SND-CONN-009` | Consent was denied at the provider. | run the command again and allow access |
| `SND-CONN-010` | A connection with that name exists. | pick another label, or `sindri connection remove` it first |
| `SND-CONN-011` | The connection uses a key, so it has no browser sign-in to run again. | `sindri connection set-key <name> --key-env NAME` to give it a new key (or `sindri connection remove` it and add it again) |
| `SND-CONN-012` | The provider's answer is not the shape Sindri expects, or a redirect left the preset's host. | run `sindri doctor`; if it repeats, the provider changed its API |
| `SND-CONN-013` | The provider rejected the saved poll cursor. | ask for a full re-read (the owner's call); Sindri does not re-read on its own |
| `SND-CONN-014` | The provider is rate limiting this connection (429 or 5xx on a poll, or a rate limit during a `connection test`). | nothing: the next poll waits for Retry-After, then doubles the wait on each repeat |
| `SND-CONN-015` | A rename was refused: an active workflow's `connection_event` trigger watches the connection, and the old name would stop it firing. The message names the workflows. | pause those workflows (`sindri wf pause <slug>`), rename, point their triggers at the new name, then activate them again |
| `SND-CONN-016` | The poller was given a connection with no preset (`slack:messages` has none on purpose), so it made no call. | none; the Messages page reads that connection, not the poller |
| `SND-CONN-017` | A generic add or a rename used the reserved name `slack:messages` (a rename counts when `slack:messages` is the old name or the new one). | pick another label |
| `SND-CONN-018` | The service refused the pasted key when Sindri checked it. Nothing was stored. | check that the key was copied whole and has not expired or been revoked, then paste it again |
| `SND-CONN-019` | Sindri could not reach the service to check the pasted key: no answer in 15 s, no network, or a 5xx. Sindri stored nothing, and a `connection test` keeps the row's status. | check the network and try again |
| `SND-CONN-020` | The service is rate limiting Sindri, so the pasted key was not checked: a 429, or a 403 with `Retry-After` or `x-ratelimit-remaining: 0` (GitHub's secondary rate limit), or a GitHub 403 whose body names that limit. Sindri stored nothing, and a `connection test` keeps the row's status. | wait a minute and try again |
| `SND-CONN-021` | GitHub answered 403 with an `X-GitHub-SSO` header: the organization has not authorized this token for SAML SSO. The token is good, so a new sign-in or key changes nothing. A `connection test` keeps the row's status. | authorize the token for the organization in GitHub's token settings |
| `SND-CONN-101` | A polled event found its run ids, five in a row, held by runs of other events. | nothing: the cursor stays and the next poll tries again; the event is never dropped |
| `SND-CONN-201` | The handoff inbox's answer breaks the inbox contract; the message names the field. | fix the inbox so it answers as `schemas/handoff/inbox.openapi.yaml` says (docs/sindri/handoff.md) |
| `SND-CONN-202` | Another caller claimed the offer first. Informational: nothing starts. | none; the next poll lists what is still open |
| `SND-CONN-203` | The handoff inbox has no such offer any more (unknown or expired). | none; the offer is gone |
| `SND-CONN-204` | The handoff inbox did not take the result. | check the inbox is up and the claim id is the one the claim returned; the submit is retried |
| `SND-CONN-205` | The handoff inbox is out of reach, did not answer in 30 seconds, or kept answering 429 or 5xx. | check the connection's base URL and that the inbox is up; list is tried again on the next poll |
| `SND-CONN-206` | The handoff inbox's host is not on the allowlist, or its URL is not https (http is allowed for loopback only). | use the inbox's https URL and add its host to the allowlist |
| `SND-MEM-001` | No memory has that name. | `sindri memory list` shows the names |
| `SND-MEM-002` | A memory with that name exists. | pick another name |
| `SND-MEM-003` | A fact is empty or longer than 2,000 characters. | shorten the text |
| `SND-MEM-004` | The embedding model did not answer, so recall used keywords (informational). | start Ollama and pull the pinned model (`sindri doctor`) |
| `SND-MEM-005` | The match level is not loose, balanced or strict. | use one of the three |
| `SND-MEM-006` | The memory name is not lowercase letters, digits and `-`. | use 1 to 48 of them, starting with a letter or digit |
| `SND-MEM-007` | A fact's expiry is not in the future. | give a later `--expires-at`, or none |
| `SND-MODEL-005` | This session's agent can't be switched: it runs no `run_agent` step, a person holds it, it ended, or its run has switched four times. | follow the sentence in the message |
| `SND-RES-001` | A disk holds more than its size limit (the message names the bytes used and the limit). | delete files from the disk, or raise its `size` |
| `SND-RES-002` | Two databases, disks or connections of one owner share a name. | rename one |
| `SND-RES-003` | A purge was refused: the owner is still active or has a run going. | archive the owner, or wait for the run to end |
| `SND-RES-004` | A resource path leaves its owner's folder, or a symlink sits where a resource folder or file goes. | remove the symlink or the stray path, then run again |
| `SND-RES-005` | A sandbox size is above the box's cap. | lower the `sandbox` memory or wall in the declaration to the cap the message names |
| `SND-RES-006` | A resource owner, name or size is malformed, or a path exists as the wrong type (a folder where a database goes). | fix the declaration, or move the stray path away |
| `SND-RES-007` | A disk holds too many files and folders to measure (over 100,000). | delete files you don't need from the disk |
| `SND-RES-008` | A purge could not move or delete the owner's folder (a file is locked or not writable). The message names the folder; it is put back when it can be. | fix the permission or close what holds the file, then purge again |
| `SND-TK-001` | The toolkit is unbuilt, or its source changed since the last good build. | `sindri toolkit build <name>` |
| `SND-TK-002` | The toolkit's `dotnet build -warnaserror` or its tests failed; it stays `failed` and can't start. | read the build job's output, fix, build again |
| `SND-TK-003` | `toolkit.json` isn't the SDK's manifest, or a tool name can't become a client tool name. | rebuild with the toolkit SDK; keep `<toolkit>__<tool>` within 64 characters |
| `SND-TK-004` | The toolkit's process ended during a call. | `sindri toolkit start <name>`; three crashes in ten minutes mark it `failed` |
| `SND-TK-005` | The toolkit is paused; its process is kept and calls are refused. | `toolkit_resume` (or `sindri toolkit resume <name>`) |
| `SND-TK-006` | A tool call didn't answer within its timeout (60 s by default). | retry, or make the tool faster |
| `SND-TK-007` | The toolkit has no tool with that name. | `sindri toolkit list` shows the tools |
| `SND-TK-008` | This box has no sandbox for a plain process (no bubblewrap or Seatbelt), so a toolkit can't start. | `sindri doctor` names the missing piece |
| `SND-TK-009` | No toolkit has that name. | `sindri toolkit list` |
| `SND-TK-010` | A toolkit name (lowercase letters, digits, `-`) or tool name (lowercase letters, digits, `_`) is malformed, or `<toolkit>__<tool>` is over 64 characters. | shorten the name |
| `SND-TK-011` | A toolkit tool ran and answered with an error; the toolkit's own message is in the result. | read the message; fix the arguments or the toolkit |
| `SND-TK-012` | A toolkit with that name exists already. | pick another name, or `sindri toolkit list` |
| `SND-TK-013` | The toolkit generator failed; its own message is in the result. | read the message (no SDK package in the feed: run `scripts/install-cs.sh`) |
| `SND-TODO-001` | The todo's text is empty or longer than 280 characters, an edit names nothing to change, or a client id is badly written. | Correct what the message names. |
| `SND-TODO-002` | The `todo.obsidian` setting is missing or wrong, or Sindri can't read the note. | `sindri todo note set <vault> <note>`. The vault must be in `context.sources.library.vaults` with a path that exists. |
| `SND-TODO-003` | The due date or day word is not a date. | Use `YYYY-MM-DD`, or a word such as `today`, `tomorrow` or `fri`. |
| `SND-TODO-004` | A link is not an item, a PR, a Linear key or a workflow, or the todo has more than 10 links. | Correct the link or remove some. |
| `SND-TODO-005` | There is nothing to choose or undo: the todo has no conflict, or the note has no changes waiting. | Read the todo again with `sindri todo show <id>`. |
| `SND-TODO-006` | You have 500 open todos. | Finish or remove some, for example with `sindri todo done <id>`. |
| `SND-TODO-007` | The text holds a hidden character, a mark that the Obsidian note uses or a markdown link. | Write the text without it. Put a link in `--link`. |
| `SND-TODO-008` | The note has no open tasks to import. | Nothing to import. `sindri todo note import --dry-run` counts the tasks. |
| `SND-TODO-010` | The start of the id that you typed matches several todos. | Type more of the id. The message lists the matches. |
| `SND-TODO-404` | There is no such todo. | `sindri todos --all` lists them. |
| `SND-TODO-409` | The todo, the note or the profile changed since you read it, or the todo's state does not allow the step. | Read it again with `sindri todo show <id>`. A done todo needs `sindri todo reopen <id>`, a removed one `restore`. For an import, run `sindri todo note import --dry-run` again. For the profile, reload the settings. |
| `SND-TODO-423` | The todo changed both in Sindri and in Obsidian, so no other change is allowed. | `sindri todo keep <id> sindri` or `sindri todo keep <id> obsidian` |
| `SND-TODO-429` | An agent session, or a command without a terminal, added 20 todos within an hour. | Wait until the time in the message, or add it from a terminal or the app. |
| `SND-TRACKER-001` | The tracker's source is missing or unreadable (for plan-file: the repo path or plan dir). | Restore that directory, or fix `path` in repos/&lt;name&gt;.yaml. |
| `SND-TRACKER-002` | The tracker's source holds no items to read (for plan-file: no plan file matches tracker.include). | Fix tracker.include in profile.yaml (or restore the plan files). |
| `SND-TRACKER-003` | A plan file is too big to read (over 2 MiB). | Split the plan file into smaller plans. |
| `SND-TRACKER-404` | The tracker has no such item. | Check the id with `sindri observe`. |
| `SND-TRACKER-405` | This tracker can't write. | The plan-file tracker is read-only; edit the plan file. |
| `SND-WT-001` | The worktree request is wrong: a bad branch name, path or repository, or a git setting Sindri won't run. | Correct what the message names. |
| `SND-WT-002` | The branch or path is already in use at another base or by another worktree. Nothing was reset. | Remove the tracked worktree with `sindri worktree remove <worktreeId>`, or pick another branch. |
| `SND-WT-003` | git (or clove) could not create, read or remove the worktree. | Read the reason in the message, fix it in the repository and run the command again. |
| `SND-WT-004` | The worktree has uncommitted, untracked or unpushed work, or can't be checked for it, so it was left as it is. Or a cut-off remove left a folder with no `.git` at that path. | Commit and push the work, or delete what you don't need, then remove it again. For a leftover folder, look at what is in it, delete it yourself, then create again. |
| `SND-WT-005` | The quota is used up: 3 worktrees for a session, or 64 for a repository. | Release one with `worktree_release`, or run `sindri worktree sweep --apply`. |
| `SND-WT-006` | No tracked worktree has that id. | Run `sindri worktree list`. |
| `SND-WT-007` | The worktree is in use: a process, another remove or a create works in it, or a git operation such as a rebase or merge is not finished. | End what the message names, finish or abort the git operation, or wait. Then try again. |
| `SND-WT-008` | The base is not a commit of the repository. Sindri does not fetch. | Run `git fetch`, or name a commit, a branch or `origin/<branch>`. |
| `SND-WT-009` | The worktree registry file is damaged or can't be read. It was left as it is. | Repair the file that the message names, or check its rights. |
| `SND-WT-011` | Another worktree already changes this Terraform root. | Wait for that worktree to merge or be released. |

## SND-REMOTE-010 to 023 (`sindri remote connect`)

The client side of a tunnel: the machine that runs `sindri remote connect <ssh host>`. Codes 001 to 009 are the host's.
The message of each code carries ssh's own last line when ssh said something.

| Code | Meaning | Fix |
|---|---|---|
| `SND-REMOTE-010` | No `ssh` program is on PATH. | Install OpenSSH's client. |
| `SND-REMOTE-011` | ssh doesn't trust the host's key: the host is new, or its key changed. Sindri never answers that prompt for you. Or ssh trusts the key, but it is another one than when this computer paired. | For ssh: run `ssh <host>` once in a terminal and answer it. For the pairing: `sindri remote disconnect <host> --forget`, then connect again. |
| `SND-REMOTE-012` | ssh can't log in without asking: no key or agent has access, or the login needs a password or a second factor. | Make `ssh <host>` log in with a key and no prompt. |
| `SND-REMOTE-013` | ssh can't reach the host, or the host didn't answer in time. | Check the name with `ssh <host>`. After a first connect Sindri keeps trying. |
| `SND-REMOTE-014` | The host has no `sindri` command. | Install Sindri there. `remote connect` never installs it. |
| `SND-REMOTE-015` | Sindri isn't running on the host, or its remote port isn't listening. | Start it there: `sindri --headless`. `remote connect` never starts it. |
| `SND-REMOTE-016` | Remote access is off on the host. | Run `sindri remote on` there. |
| `SND-REMOTE-017` | The tunnel is down: ssh exited, the forward didn't open, nothing answered through it, or the host's Sindri gave an answer this build can't read. | After a first connect Sindri reconnects. Before it, the message says what went wrong. |
| `SND-REMOTE-018` | This computer's access ended on the host: revoked there, or unused for 30 days. Or it isn't paired and the run had `--no-pair`. Sindri stops and doesn't reconnect. | Run `sindri remote connect <host>` yourself: it pairs again. |
| `SND-REMOTE-019` | Another `sindri remote connect` already keeps this host's tunnel, or a disconnect waited 10 seconds for it. | `sindri remote list`, then `sindri remote disconnect <host>`. |
| `SND-REMOTE-020` | No host by that name was added on this machine. | `sindri remote list` shows the names. |
| `SND-REMOTE-021` | The host's folder under `$AW_SINDRI_HOME/remote/hosts/` can't be read or written. | Check the folder's owner and mode (700). |
| `SND-REMOTE-023` | The name now reaches another Sindri than the one this computer paired with, or the tunnel's far end isn't that host's Sindri. | `sindri remote disconnect <host> --forget`, then `sindri remote connect <host>`. |

## SND-WORKSHOP (how a repo's app starts)

| Code | Meaning | Fix |
|---|---|---|
| `SND-WORKSHOP-001` | The worktree has no `.agentic-workflow/workshop.json`. | Write the file: `docs/sindri/workshop.md`. |
| `SND-WORKSHOP-002` | The workshop file breaks a rule, or a path leads out of the repo. The message names the step. | Correct that step. |
| `SND-WORKSHOP-003` | The steps changed since the person read them. | `sindri workshop show`, then approve the new hash. |
| `SND-WORKSHOP-004` | The file with the approvals can't be read or written. Nothing counts as approved. | Check `$AW_SINDRI_HOME/workshop/approvals.json`. |
| `SND-WORKSHOP-005` | No person approved these steps, so nothing starts. | `sindri workshop show`, then approve the hash. |
| `SND-WORKSHOP-006` | The app of this worktree already runs. | `sindri workshop stop <run>` first. |
| `SND-WORKSHOP-007` | Sindri knows no run with this id since it started. | `sindri workshop status` |
| `SND-WORKSHOP-008` | The run couldn't begin, so nothing started. | The message names the reason. |
| `SND-WORKSHOP-009` | Nothing in the checkout says how its app starts, so there is no draft. | Write the file by hand: `docs/sindri/workshop.md`. |
| `SND-WORKSHOP-010` | The checkout has a workshop file already. A draft never replaces it. | Edit the file, or remove it and draft again. |
| `SND-WORKSHOP-011` | Duplicate webhook replay was requested on a Foreign or Preview target. | Replay duplicates only against an Owned loopback Workshop world. |
| `SND-WORKSHOP-012` | The HTTP surface target URL, header, or request is invalid or refused. | Pass a valid `http://` or `https://` target without credentials or blocked addresses. |
| `SND-WORKSHOP-013` | The requested JSON path was not found in the exchange payload. | Inspect the exchange's extracted paths and retry with a matching `$.path`. |
| `SND-WORKSHOP-014` | An outbound MCP server has not been approved, or its fingerprint changed. | Approve the server before connecting or calling tools. |
| `SND-WORKSHOP-015` | An outbound MCP tool has not been pinned (`readOnlyHint` is ignored). | Pin the tool's SHA-256 `schema_digest` in the approval store. |
| `SND-WORKSHOP-016` | An outbound MCP tool's `schema_digest` drifted since approval. | Review the updated tool schema and re-pin it. |
| `SND-WORKSHOP-017` | An outbound MCP server call failed, timed out, or returned an error. | Check the outbound MCP server logs and transport health. |
| `SND-WORKSHOP-018` | `workshop_agent_read` is disabled by default for this repository. | Opt in explicitly for the repo before calling Workshop read tools. |
| `SND-WORKSHOP-019` | Cross-board or out-of-scope Workshop tool access was refused. | Stay within the caller's authorized board and repository scope. |
| `SND-WORKSHOP-020` | The requested Workshop evidence, capsule, or operation was not found. | Verify the key within your board scope. |
| `SND-WORKSHOP-021` | The Workshop tool request arguments are invalid. | Check the tool's input schema and required parameters. |
| `SND-CHAOS-001` | The rule would change a foreign or preview origin. | Use a read-only rule. |
| `SND-CHAOS-002` | The chaos rule is invalid. | Correct the rule fields named in the error. |
| `SND-CHAOS-003` | A rule already uses this ID. | Choose another rule ID. |
| `SND-CHAOS-004` | The rule table is full. | Remove an unused rule. |
| `SND-MV-001` | Multiverse needs two or three worlds. | Choose two or three branches. |
| `SND-MV-002` | Two worlds have the same ID. | Give each world a unique ID. |
| `SND-MV-003` | This world is outside the session. | Select an existing world in this session. |
| `SND-MV-004` | Replay paused on a missing target. | Resolve the missing target and resume replay. |
| `SND-MV-005` | The target has no locator. | Supply a test ID, ARIA role and name, app key or CSS selector. |
| `SND-PERSONA-001` | A persona already uses this ID. | Choose another persona ID. |
| `SND-PERSONA-002` | Two personas share a storage partition. | Give each persona its own storage key. |
| `SND-PERSONA-003` | No active persona matches the ID. | Select an active persona. |
| `SND-PERSONA-004` | Persona fields are invalid or all panes are occupied. | Check the fields or close an unused pane. |

## SND-WF (the old recipe workflow)

The recipe workflow is gone, and graph workflows replaced it (`SND-GRAPH` below). `SND-WF-010` and `SND-WF-015` are in that section.

| Code | Meaning | Fix |
|---|---|---|
| `SND-WF-001` | A command names an instance of the old recipe workflow, and no instance exists now. | Use the graph workflows instead: `sindri wf list`. |
| `SND-WF-003` | The step is not allowed in the instance's state. | No current command returns it. An old log can hold it. |
| `SND-WF-004` | A gate refused the step. | No current command returns it. An old log can hold it. |
| `SND-WF-005` | A report carried the token of an earlier run. | No current command returns it. An old log can hold it. |
| `SND-WF-006` | The address matched more than one instance. | No current command returns it. An old log can hold it. |
| `SND-WF-008` | A desk report was badly written. | No current command returns it. An old log can hold it. |
| `SND-WF-009` | A command's one-time number was used, expired or for another version. | No current command returns it. An old log can hold it. |
| `SND-WF-011` | The effect was not on the profile's list of allowed effects. | No current command returns it. An old log can hold it. |
| `SND-WF-012` | An earlier attempt of the item was still running. | No current command returns it. An old log can hold it. |
| `SND-WF-013` | A confirmation expired, or what it was about changed. | No current command returns it. An old log can hold it. |
| `SND-WF-014` | `--item` and the item in the facts differed. | No current command returns it. An old log can hold it. |
| `SND-WF-016` | A step input had nothing in the build to fill it. | No current command returns it. An old log can hold it. |
| `SND-WF-017` | The text of a step input differed from what the run recorded. | No current command returns it. An old log can hold it. |
| `SND-WF-018` | A step input was filled differently on a second try. | No current command returns it. An old log can hold it. |
| `SND-WF-019` | A step input gave an invalid plan. | No current command returns it. An old log can hold it. |
| `SND-WF-020` | Filling a step input took too long. | No current command returns it. An old log can hold it. |
| `SND-WF-021` | A step input named a profile key that it could not read. | No current command returns it. An old log can hold it. |

## Retired (reserved, never reused)

These codes went with Onyx (#1598) or with a change to the recipe workflow. They are never given to a new error, so an old log line can't be read as something else.

| Code | Was |
|---|---|
| `SND-ONYX-001` | Docker is missing or not running |
| `SND-ONYX-002` | Docker Compose v2 is missing |
| `SND-ONYX-003` | Not enough disk or Docker memory for Onyx |
| `SND-ONYX-004` | The Onyx pins are malformed or a download failed its pin |
| `SND-ONYX-005` | Onyx isn't ready or runs another version |
| `SND-ONYX-006` | Onyx's port is taken and no fallback port is free |
| `SND-ONYX-007` | The Onyx login given isn't an admin |
| `SND-ONYX-008` | Minting or verifying Sindri's Onyx key failed |
| `SND-ONYX-009` | Writing the Onyx key to a secret store failed (now `SND-SECRET-004`, for any secret) |
| `SND-ONYX-010` | Docker points at another machine |
| `SND-ONYX-011` | A docker compose command failed |
| `SND-ONYX-012` | Sindri can't use its Onyx directory |
| `SND-WF-002` | A version conflict in the recipe workflow |
| `SND-WF-007` | A missing right in the recipe workflow (now `SND-AUTH-002`) |

## SND-SETUP (first run)

Words from the first-run spec (`docs/superpowers/specs/2026-11-12-sindri-first-run-design.md` §6). The app shows the sentence and puts the code in Details.

| Code | Meaning | Fix |
|---|---|---|
| `SND-SETUP-001` | That folder can't be added as a repo. | Pick the repo's top folder. |
| `SND-SETUP-002` | That repo is already in the profile, or its name is taken. | Pick another folder, or give a different name. |
| `SND-SETUP-003` | The confirmation wasn't given. | For a held one, hold the button for the full time or type the text; for a typed one, type the text exactly. |
| `SND-SETUP-004` | The profile doesn't name that repo. | Add the repo, then try again. |
| `SND-SETUP-008` | The scan root is missing, unreadable or outside the home folder. | `sindri setup scan --root DIR` |
| `SND-SETUP-009` | Restart refused: workflow runs or jobs are open, or agent sessions that a stop of Sindri ends (in a sandbox, or with `launch.keepOnStop: false`). | `sindri restart --wait`; `sindri wf run-show <run>` for each run |
| `SND-SETUP-010` | `sindri setup --apply` named no repo and none here is one you worked on in GitHub lately. | `sindri setup --apply --repo <path>` |
| `SND-SETUP-011` | The installed Sindri has no `build-info`, so it isn't finished installing. | `scripts/install-cs.sh --link` |
| `SND-SETUP-012` | Sindri didn't answer 30 seconds after a start or restart. | `sindri serve` |
| `SND-SETUP-013` | GitHub or Linear refused Sindri's OAuth app (an org policy). | Paste a token: `sindri setup connect <provider> --token-env NAME` |
| `SND-SETUP-014` | This build ships no client id for the provider and the profile sets none (`setup.oauth.github`, `setup.oauth.linear`), or GitHub doesn't take the client id: it is wrong, or the app has no Device Flow. | Paste a token: `sindri setup connect <provider> --token-env NAME` |
| `SND-SETUP-015` | The setup pass of `sindri setup --apply` didn't finish within `--timeout`; it keeps running. | `sindri jobs show <id>`, then `sindri setup` |
| `SND-SETUP-016` | The setup pass of `sindri setup --apply` failed. | `sindri jobs show <id>` |

## SND-GRAPH (workflow graphs)

| Code | Meaning |
|---|---|
| `SND-GRAPH-001` | That is not a workflow graph (bad JSON, an unknown member or a wrong type) |
| `SND-GRAPH-002` | The workflow graph has problems; the message lists them |
| `SND-GRAPH-003` | Unknown block type |
| `SND-GRAPH-004` | A reference doesn't point at an upstream output |
| `SND-GRAPH-005` | A condition can't be read |
| `SND-GRAPH-006` | A cron or timezone can't be read |
| `SND-GRAPH-007` | This workflow changed since you read it. Read it again and retry |
| `SND-GRAPH-008` | No such workflow, or (from the run route with a revision) a revision the workflow does not have |
| `SND-GRAPH-009` | Another workflow already has that short id |
| `SND-GRAPH-010` | A workflow with that id already exists |
| `SND-GRAPH-011` | This workflow is archived; it can't be activated, edited or paused. Its slug stays reserved, so a copy needs another slug |
| `SND-GRAPH-012` | A graph edit could not be applied (the message names the op's number and kind) |
| `SND-GRAPH-100` | A run with that id already exists |
| `SND-GRAPH-101` | No such workflow run |
| `SND-GRAPH-102` | A block could not finish |
| `SND-GRAPH-103` | The model's answer does not fit the prompt's output schema |
| `SND-GRAPH-104` | Removed recipe-engine instance controls (`sindri takeover` or `handback` with one argument); a `run_agent` node uses `sindri wf takeover` and `wf handback` |
| `SND-GRAPH-105` | This workflow is not active; activate a revision to run it |
| `SND-GRAPH-106` | A manual run's payload must be a JSON object |
| `SND-GRAPH-107` | This run already ended |
| `SND-GRAPH-108` | A referenced node output was cut at 64 KB |
| `SND-GRAPH-109` | A run of this workflow can't start the workflow again |
| `SND-GRAPH-110` | The run is not waiting on an agent at that node, so there is nothing to take over |
| `SND-GRAPH-111` | That agent node is not taken over, so there is nothing to hand back |
| `SND-GRAPH-112` | A `replace_node` edit named a step that isn't the trigger. Only the trigger can be replaced. | Use other edit operations, or send the whole spec with `sindri wf edit <slug> --base <n> --file <spec.json>`. |
| `SND-GRAPH-114` | This workflow is active; pause it first, then delete it |
| `SND-GRAPH-115` | A run of this workflow is still going; delete it after the run ends or cancel the run. The message names the oldest run that is queued, running or waiting (test runs count), and the `runId` member carries its id |
| `SND-GRAPH-113` | A prompt field came out empty |
| `SND-GRAPH-119` | That part of workflows is not built yet: the Workflows page contract routes (`POST .../test`, `POST .../pins`, `GET .../trigger-events`, `GET .../templates`) and the `replace_node` op answer this until their phase lands |
| `SND-GRAPH-120` | A workflow call is nested too deep: the call would be past `workflow.callDepth` (default 3) |
| `SND-GRAPH-121` | A run can't start its own workflow, or the workflow that called it |
| `SND-GRAPH-122` | An `http` node's request was refused before it was sent: host not on `workflow.http.hosts`, an address that is this machine, plain http, or a credential header |
| `SND-GRAPH-123` | An `http` node's request got no acceptable answer: status outside `expect`, a redirect loop, an answer over 1 MB, or a network failure |
| `SND-GRAPH-124` | A `workflow_result` node found no result: the run is not that workflow's, is not finished, or the workflow has no succeeded run |
| `SND-GRAPH-125` | A re-run from a step was asked of a run that has not ended (queued, running or waiting): wait for it to end or cancel it first |
| `SND-GRAPH-126` | A re-run from a step was refused: a step before the chosen one failed, never ran, or was skipped only because the run halted, so it has no output to restore; re-run from that step instead |
| `SND-GRAPH-127` | A re-run from a step was refused: every step the chosen one reads from was skipped in that run, because the branch to it was not taken, so it has no output to read; the message names the skipped step to re-run from instead (the first skipped ancestor whose parent ran), which runs that branch on purpose; with no single such step it says to re-run from a step on the branch that ran |
| `SND-GRAPH-130` | No question waits at that node |
| `SND-GRAPH-131` | A reference reads a node that failed and continued |
| `SND-GRAPH-132` | The setup service ran a workflow other than the hello-sindri one it made, or ran it a second time |
| `SND-GRAPH-133` | A prompt step's answer said `couldNotAnswer: true`; the message carries the model's `couldNotAnswerWhy` |
| `SND-GRAPH-134` | A runs read's filter can't be read: a status that is not running, ended, succeeded, failed, cancelled, queued or waiting; a `since` or `until` that is not an ISO-8601 instant; `since` after `until`; or a `before` run of another workflow (#4334) |
| `SND-GRAPH-135` | A `prompt`, `run_agent` or `run_skill` node did not start: the run used its whole token budget (`budget.tokens`, else `workflow.budget.tokens`); the message names the tokens used and the budget |
| `SND-GRAPH-136` | That step can't be continued: it isn't an agent step, it didn't stop early, another run continues it, its session can't take more, or it waits for an answer. | `sindri wf rerun <run> --from <node>` without `--continue`. If the step waits for an answer, use `--continue --input '{"answer":"..."}'`. |
| `SND-GRAPH-140` | The question changed since you read it. | Reload and answer again. |
| `SND-GRAPH-141` | The question expired, so nothing was sent. Earlier evidence is kept. | Open the run; rerun it from that step if the work is still needed. |
| `SND-GRAPH-142` | The branch changed, or its worktree is gone, since the question was asked. Nothing was sent. | If only the branch changed, switch the worktree back to that branch and answer again. Otherwise open the run and rerun it from that step. |
| `SND-GRAPH-143` | The board card is paused or changed, or the run belongs to another card. | Unpause or reload the card, then answer again. |
| `SND-GRAPH-144` | The workflow was archived, paused or replaced, the run attempt changed, or the step no longer waits. Nothing was sent. | Open the run to see its state. If the workflow is paused, activate it; if it was replaced, open the newest run. |
| `SND-GRAPH-145` | The question already has a recorded answer, or too many resume attempts stopped. Nothing else was sent. | Open the run to see what happened. |
| `SND-GRAPH-146` | `AW_SINDRI_NO_WORKFLOW_RESUME=1` turns workflow resume off. | Unset it and restart Sindri. |
| `SND-GRAPH-147` | That `requestId` already started another call, so nothing was started. | Use a new `requestId`. |
| `SND-GRAPH-148` | The inputs don't match what the workflow takes. | `sindri wf show <slug>`, then pass an object of those named values. |
| `SND-GRAPH-149` | The workflow runs one at a time and a run is going, so nothing was started. | Call again later with the same `requestId`. |
| `SND-WAKE-001` | The card has an agent that Sindri can't type into, or can't prove is gone, so no other agent starts beside it. | Do what the message says: write in that agent's terminal, close it, or wait. |
| `SND-WAKE-004` | The card's agent changed after you read the card, so nothing was sent. | Read the card again with `sindri board card agent <card>`, then send. |
| `SND-WAKE-005` | The request id or reply id was used for another message. | Send it with a new id. |
| `SND-WAKE-006` | The card holds 32 waiting messages or 1 MiB of them already. | Wait until the agent has taken one, or take one back. |
| `SND-WAKE-007` | An agent session asked to wake the agent of a card that is not its own. | Wake only your own card, or send it yourself on the computer. |
| `SND-WAKE-008` | An earlier message to this card may not have arrived, so Sindri sends no more. | Look at the agent's terminal. Then run `sindri board card reply <card> --release <uuid>`. |
| `SND-WAKE-009` | The agent for the card or the Mate is not installed or not signed in, so nothing started. | Run the sign-in command that the message names, install the agent, or pick another one. |
| `SND-WAKE-010` | The agent you picked is out of usage, so the Mate stays on the agent it has. | Wait until the time that the message names, or pick another agent. |
| `SND-WAKE-012` | Only the owner or the paired phone may do this. A column's skill and a workflow's message come only from Sindri. | Do it yourself on the computer or the phone, or send it without the option the message names. |
| `SND-WAKE-013` | The message is sent already, or is part of the first message of an agent that starts, so you can't take it back. | Write to the agent again if you need to correct it. |
| `SND-WAKE-014` | No waiting message has that request id. | Check the id that `sindri board card wake` gave you. |
| `SND-WAKE-015` | The agent has no such effort for that model, so nothing changed. | Leave the effort out, or pick another value or model. |
| `SND-WAKE-017` | No repo of this computer is named for the card, so no first agent can start. | Name one with `sindri board card wake <card> --repo <repo> --text <text>`. If the message says the repo is not on this computer, run `sindri repo add <path>`. |
| `SND-WAKE-018` | The column runs a skill that the card's agent can't run: it is not installed for that agent, or the agent is not Claude Code, Codex or Antigravity, or it needs manual terminal input. A live Codex on the card can receive a column skill without reporting turn ends. | Install the skill for the agent that the message names (names match case), or change the column's skill. Another agent: take the skill off the column. Only in its terminal: type the skill there. |
| `SND-WAKE-019` | The card has no usable value for the column's skill, or Sindri can't type the fixed arguments of the column's rule, so nothing was sent. | Add what the message names to the card, for example with `sindri board card link`. If it names the arguments, save the column's skill again with other ones. |
| `SND-WAKE-020` | The card's agent can't be switched now: it works, asks you something, holds unsent text or a waiting message, or did not stop. Or a command of it still runs in the background, and the switch would end it. | Do what the message says, then send the switch again. For a background command, sending the switch again with a new id ends the agent and that command. |
| `SND-WAKE-099` | Waking does not do this yet: a pull request instead of a card, a turn-time choice, another model, attachments, another kind of agent, or answering a run's question. | Name the card and drop that option. Answer a run's question with `sindri board card reply`. If no agent runs, start the card's workflow. |
| `SND-WF-010` | An old run's step stopped because it had no runtime. New runs don't report this. | Start the workflow again. |
| `SND-WF-015` | An effect of a step failed: a git command, a repo command, or no free heavy slot. | Read the message, fix the cause and rerun the step. |

## SND-REMOTE (remote access)

The remote port and its paired devices (`docs/sindri/remote.md`). The port answers on `127.0.0.1` only. Another machine reaches it through an ssh tunnel.

| Code | Meaning | Fix |
|---|---|---|
| `SND-REMOTE-001` | The device isn't paired, its pairing was revoked, or it made no request for 30 days. The remote port answers 401. | On the host run `sindri remote pair`, then pair the device again. |
| `SND-REMOTE-002` | The pair code doesn't pair: it is wrong, older than 5 minutes, used already or replaced by a newer code. | On the host run `sindri remote pair` for a new code. |
| `SND-REMOTE-003` | The request's `Host`, `Origin`, `Sec-Fetch-Site` or `X-Sindri-Remote` header doesn't match a page the remote port served. | Open the page at `http://127.0.0.1:<port>/app` through the tunnel. |
| `SND-REMOTE-004` | Remote access is off, or its port can't be opened. | On the host run `sindri remote status`: it says why the port is closed. After `sindri remote off`, run `sindri remote on`. |
| `SND-REMOTE-005` | More than 10 wrong pair codes reached the port in one minute. A right code still pairs. | Wait for the seconds in `Retry-After`, then try the code again. |
| `SND-REMOTE-006` | `sindri serve install-daemon` can't install the launchd job: the system isn't macOS, or `launchctl` refused. | On Linux start serve yourself with `sindri --headless`. On macOS read the `launchctl` text in the message. |
| `SND-REMOTE-007` | No paired device has that id. | `sindri remote status` lists the ids. |
| `SND-REMOTE-008` | The remote page has no file by that name, or the request for `/app` came through Sindri's own port. | Open `/app` on the remote port. |
| `SND-REMOTE-009` | Sindri can't read its data, so the remote port can't check the device. It answers 503. The device keeps its pairing. | Try again. If it stays, run `sindri doctor` on the host. |
| `SND-REMOTE-024` | Sindri just started and the remote port is still opening. `sindri remote status --json` names it in `closedCode`, and `sindri remote pair` makes no code yet. | Run the command again in a moment. The phone app tries again by itself. |
