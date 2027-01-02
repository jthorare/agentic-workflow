# The Sindri proof pack of `ui-evidence run`

These flags of `run` are for the proof command of a Sindri board. The other flags are in [evidence.md](evidence.md). The pack's fields are in [evidence-pack.md](../../skills/_shared/evidence-pack.md), and what Sindri does with it is in [proof_evaluate](../workflows/blocks/proof_evaluate.md).

```text
ui-evidence run <script.json> <run-dir> [--baseline png | --baseline-if-exists png] [--sindri-pack dir --baseline-key name]
```

`--baseline-if-exists` is `--baseline` for a screen that may have no accepted picture yet.

`--sindri-pack <dir> --baseline-key <name>` makes `run` the proof command of a Sindri board. It adds the run to `<dir>/pack.json` as one screen, with its pictures beside it, so several runs build one pack. It needs `SINDRI_PROOF_CARD` and `SINDRI_PROOF_HEAD`, which Sindri sets. Exit 0 then also needs a screen that the judge calls `unchanged` or `looks-right`. Exit 4 says that nobody judged the screen.
