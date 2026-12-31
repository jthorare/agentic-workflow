using Aw.Sindri.Contracts.Context.Http;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>
/// Skip or un-skip a setup step that is allowed to be skipped (first-run spec §3.1): `sources` (the accounts question, `setup.skipAccounts`) or `first-workflow` (the dismissed hello-sindri row,
/// `setup.skipFirstWorkflow`). A skipped step counts as done. Any caller may do it, since a skip is undone in one click.
/// </summary>
/// <param name="Step">Which step: <c>SetupStepId.Sources</c> or <c>SetupStepId.FirstWorkflow</c>.</param>
/// <param name="Skipped">True to skip it, false to undo the skip.</param>
public sealed record SkipSetupStepRequest(SetupStepId Step, bool Skipped);
