# Skills

One folder per skill, the same text for every host. The full rules are in `.agents/rules/skills.md`. Read it before you add or restructure a skill.

## Rules that CI checks

- Name a capability (**Ask the user**, **Spawn a subagent**), never a host's tool. The map is `_shared/capabilities.md`.
- Reach shared files through `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}`, never through a host's skills folder.
- Write output under `$AW_DIR/<domain>/`, never into the repo.
- Every skill has a `requires.yaml` and one `## Result block` (`_shared/output-contract.md`).
- A skill that writes git state reads `AW_GIT_MODE` and refuses under `readonly`.
- A `block.yaml` makes the skill a Sindri block (`docs/csharp/sindri-skills.md`).

## Add a skill

1. Write `<name>/SKILL.md` and `<name>/requires.yaml`. Copy the preamble and the Result block from a current skill.
2. Add the name to one pack in `providers/skill-packs.sh`, the only list of what exists.
3. Add a row to `_preamble-extended.md` and to the table in `README.md`. Update the count in both and in `docs/reference/repo-map.md`.

## Check

```bash
bash providers/tests/skill-packs.test.sh
bash scripts/check-skill-requires.sh --skip-bins
bash scripts/check-skills-toolkit.sh
bash scripts/check-skills-git-mode.sh
bash scripts/check-skills-worktree-path.sh
node scripts/check-skill-blocks.mjs
bash scripts/skill-evals.sh --selftest --all   # no model, no cost
```

A run of `scripts/skill-evals.sh` without `--selftest` or `--dry-run` spends shared usage. Only a lane lead or the owner starts one.
