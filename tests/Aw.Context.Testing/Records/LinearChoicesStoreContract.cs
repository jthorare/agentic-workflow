using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Xunit;

namespace Aw.Context.Testing.Records;

/// <summary>
/// The contract every <see cref="ILinearLookupStore"/> honours for the Linear filters' choices (issue 5257): projects and initiatives read back with their links, a later whole read replaces them, a failed part keeps its rows beside its
/// code, and another workspace's key clears everything of the old one.
/// </summary>
/// <typeparam name="TStore">The implementation.</typeparam>
public abstract class LinearChoicesStoreContract<TStore>
    where TStore : ILinearLookupStore
{
    private static readonly string _owner = typeof(TStore).Name;
    private static readonly DateTimeOffset _at = new(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);
    private static readonly ExternalId _eng = ExternalId.From("team-eng");
    private static readonly ExternalId _ops = ExternalId.From("team-ops");

    /// <summary>A fresh, empty store.</summary>
    /// <returns>The store.</returns>
    protected abstract TStore Create();

    private static async Task<LinearFilterChoices> Read(TStore store) => ContractCheck.Ok(_owner, await store.Choices(CancellationToken.None));

    private static LinearTeamLookups Team(ExternalId id, string key) => new(
        id, key, [new LinearLookupState(ExternalId.From("state-" + key), "Todo", "unstarted", 0)], [], [], [new LinearLookupLabel(ExternalId.From("label-1"), "bug", "#eb5757")], "Team " + key, _at);

    private static LinearLookupProject Project(string name, ExternalId? lead, params ExternalId[] teams) => new(ExternalId.From("project-" + name), name, "started", lead, teams);

    private static LinearLookupInitiative Initiative(string name, string? parent, params string[] projects) => new(
        ExternalId.From("initiative-" + name), name, "Active", ExternalId.From("user-1"), parent is null ? null : ExternalId.From("initiative-" + parent), [.. projects.Select(static p => ExternalId.From("project-" + p))]);

    private static LinearLookupPartState State(LinearFilterChoices choices, LinearLookupPart part) => choices.Parts.Single(p => p.Part == part);

    private static async Task Fill(TStore store)
    {
        _ = ContractCheck.Ok(_owner, await store.ReplaceWorkspaceUrlKey("acme", CancellationToken.None));
        _ = ContractCheck.Ok(_owner, await store.ReplaceTeam(Team(_eng, "ENG"), CancellationToken.None));
        _ = ContractCheck.Ok(_owner, await store.ReplaceTeam(Team(_ops, "OPS"), CancellationToken.None));
        _ = ContractCheck.Ok(_owner, await store.KeepTeams([_eng, _ops], _at, CancellationToken.None));
        _ = ContractCheck.Ok(_owner, await store.ReplaceProjects([Project("launch", ExternalId.From("user-1"), _eng), Project("billing", lead: null, _eng, _ops)], _at, CancellationToken.None));
        _ = ContractCheck.Ok(_owner, await store.ReplaceInitiatives([Initiative("growth", parent: null, "launch", "billing"), Initiative("checkout", "growth")], _at, CancellationToken.None));
    }

    /// <summary>A store nothing was written to answers with empty lists and parts that were never read.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task An_empty_store_reads_as_no_choices_and_parts_never_read()
    {
        var choices = await Read(Create());

        ContractCheck.That(_owner, choices is { WorkspaceUrlKey: null, Teams.Count: 0, Projects.Count: 0, Initiatives.Count: 0 }, "nothing is listed");
        ContractCheck.That(_owner, choices.Parts.SequenceEqual(LinearFilterChoices.Empty.Parts), "every part is listed as never read");
    }

    /// <summary>Every team, project and initiative reads back in picker order with its links.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Everything_stored_reads_back_at_once_with_its_links()
    {
        var store = Create();
        await Fill(store);

        var choices = await Read(store);

        ContractCheck.That(_owner, string.Equals(choices.WorkspaceUrlKey, "acme", StringComparison.Ordinal), "the workspace's key is there");
        ContractCheck.That(_owner, choices.Teams.Select(static t => t.TeamKey).SequenceEqual(["ENG", "OPS"], StringComparer.Ordinal), "every team is there, by key");
        ContractCheck.That(_owner, choices.Teams.All(static t => t.States.Count == 1 && t.Labels.Count == 1 && t.SyncedAt == _at), "each team has its own lists");
        ContractCheck.That(_owner, choices.Projects.Select(static p => p.Name).SequenceEqual(["billing", "launch"], StringComparer.Ordinal), "the projects are there, by name");
        ContractCheck.That(_owner, choices.Projects[0] is { LeadId: null } && choices.Projects[0].TeamIds.SequenceEqual([_eng, _ops]), "a project of two teams names both");
        ContractCheck.That(_owner, choices.Projects[1].LeadId == ExternalId.From("user-1") && string.Equals(choices.Projects[1].State, "started", StringComparison.Ordinal), "a project names its lead and state");
        ContractCheck.That(_owner, choices.Initiatives.Select(static i => i.Name).SequenceEqual(["checkout", "growth"], StringComparer.Ordinal), "the initiatives are there, by name");
        ContractCheck.That(_owner, choices.Initiatives[0].ParentId == choices.Initiatives[1].Id && choices.Initiatives[1].ParentId is null, "a child names its parent");
        ContractCheck.That(_owner, choices.Initiatives[1].ProjectIds.Count == 2 && choices.Initiatives[0].ProjectIds.Count == 0 && choices.Initiatives[1].OwnerId == ExternalId.From("user-1"), "an initiative names its own projects and its owner");
        ContractCheck.That(_owner, choices.Parts.All(static p => p.SyncedAt == _at && p.Code is null), "every part says when it was read");
    }

    /// <summary>A later whole read replaces the rows and the links: what Linear no longer lists is gone.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_later_whole_read_drops_what_linear_no_longer_lists()
    {
        var store = Create();
        await Fill(store);

        _ = ContractCheck.Ok(_owner, await store.KeepTeams([_eng], _at.AddMinutes(5), CancellationToken.None));
        _ = ContractCheck.Ok(_owner, await store.ReplaceProjects([Project("billing", lead: null, _eng)], _at.AddMinutes(5), CancellationToken.None));
        _ = ContractCheck.Ok(_owner, await store.ReplaceInitiatives([Initiative("growth", parent: null, "billing")], _at.AddMinutes(5), CancellationToken.None));

        var choices = await Read(store);
        ContractCheck.That(_owner, choices.Teams.Select(static t => t.TeamKey).SequenceEqual(["ENG"], StringComparer.Ordinal), "a team the read left out is gone");
        ContractCheck.That(_owner, ContractCheck.Ok(_owner, await store.Team("OPS", CancellationToken.None)) is null, "and so are its lists");
        ContractCheck.That(_owner, choices.Projects.Count == 1 && choices.Projects[0].TeamIds.SequenceEqual([_eng]), "a dropped project and a dropped team link are gone");
        ContractCheck.That(_owner, choices.Initiatives.Count == 1 && choices.Initiatives[0].ProjectIds.Count == 1, "a dropped initiative and a dropped project link are gone");
    }

    /// <summary>A part's failure is kept beside its last rows and leaves the other parts alone; its next good read clears it.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_failed_part_keeps_its_rows_and_its_code_until_its_next_good_read()
    {
        var store = Create();
        await Fill(store);

        _ = ContractCheck.Ok(_owner, await store.KeepFailure(LinearLookupPart.Projects, "SND-CONTEXT-010", CancellationToken.None));

        var failed = await Read(store);
        ContractCheck.That(_owner, failed is { Teams.Count: 2, Projects.Count: 2, Initiatives.Count: 2 }, "the rows of the last good read stay");
        ContractCheck.That(_owner, State(failed, LinearLookupPart.Projects) == new LinearLookupPartState(LinearLookupPart.Projects, _at, "SND-CONTEXT-010"), "the code is kept with the time of the last good read");
        ContractCheck.That(_owner, State(failed, LinearLookupPart.Teams).Code is null && State(failed, LinearLookupPart.Initiatives).Code is null, "the other parts have no code");

        _ = ContractCheck.Ok(_owner, await store.ReplaceProjects([Project("launch", lead: null, _eng)], _at.AddMinutes(5), CancellationToken.None));
        ContractCheck.That(_owner, State(await Read(store), LinearLookupPart.Projects) == new LinearLookupPartState(LinearLookupPart.Projects, _at.AddMinutes(5), Code: null), "a good read clears the code");
    }

    /// <summary>A part that failed before it was ever read has a code and no time.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_part_that_never_succeeded_has_its_code_and_no_time()
    {
        var store = Create();

        _ = ContractCheck.Ok(_owner, await store.KeepFailure(LinearLookupPart.Initiatives, "SND-CONTEXT-071", CancellationToken.None));

        ContractCheck.That(_owner, State(await Read(store), LinearLookupPart.Initiatives) == new LinearLookupPartState(LinearLookupPart.Initiatives, SyncedAt: null, "SND-CONTEXT-071"), "the code is kept alone");
    }

    /// <summary>Another workspace's key clears the rows of the old one.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Another_workspaces_key_clears_the_old_workspaces_rows()
    {
        var store = Create();
        await Fill(store);

        _ = ContractCheck.Ok(_owner, await store.ReplaceWorkspaceUrlKey("beta", CancellationToken.None));

        var choices = await Read(store);
        ContractCheck.That(_owner, string.Equals(choices.WorkspaceUrlKey, "beta", StringComparison.Ordinal), "the new key is kept");
        ContractCheck.That(_owner, choices is { Teams.Count: 0, Projects.Count: 0, Initiatives.Count: 0 }, "no row of the old workspace is left");
        ContractCheck.That(_owner, choices.Parts.SequenceEqual(LinearFilterChoices.Empty.Parts), "every part is never read again");
    }

    /// <summary>The same workspace's key leaves every row.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_same_workspaces_key_keeps_every_row()
    {
        var store = Create();
        await Fill(store);

        _ = ContractCheck.Ok(_owner, await store.ReplaceWorkspaceUrlKey("acme", CancellationToken.None));

        ContractCheck.That(_owner, await Read(store) is { Teams.Count: 2, Projects.Count: 2, Initiatives.Count: 2 }, "nothing is cleared");
    }
}
