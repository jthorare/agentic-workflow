# Sindri roadmap · One work card from intake through release

Open one card to see what was requested, what Sindri checked and who needs to decide next. Keep the same work ID through retries, reviews and release. Put questions that need a person in **Needs You**. Keep successful checks in the evidence drawer.

For example, two tabs save different fields. The test suite passes, but replaying both save orders loses an edit. The card shows the lost field, the two callers and the failing order. After the fix, the card requests a fresh review. A merge alone leaves the release outcome unknown.

These are proposed screens with synthetic records. Existing screen references come from archived captures. No production results or approvals are implied.

## Delivery order

Start with the observability intake contract (PR 1) before measuring any pilot. Verification supplies shared event registration, the card adapter and the question factory. Ship observability PRs 2 and 3 next. Add coordination, composition, knowledge and production in that order. Serialize shared catalogs, profile readers and views. Parallelize isolated fixtures.

Use ItemSheet until Boards ships. The Boards team owns card identity (#5247), bindings (#5248), decisions (#5251) and resumption (#5252). The readiness team owns scope and evidence (#5222). Treat each as pending contract verification. Block PR 2 live dispatch and PR 3 board rollout until the relevant card and inbox routes work.

## Projects

- [Workflow observability](observability/) · Which step keeps pulling you back in?
- [Verification engine](verification/) · Which promise still lacks proof?
- [Cross-project coordination](coordination/) · Who else is changing this behavior?
- [Workflow composition](composition/) · What will Sindri do if I approve?
- [Engineering knowledge maintenance](knowledge/) · Can we delete this instruction?
- [Production feedback](production/) · Did the fix reach the affected users?

Download this directory and open [index.html](index.html) for the interactive walkthrough. Each project includes three PR plans. Targets are proposed defaults. Validate the pilot before enabling automated actions.
