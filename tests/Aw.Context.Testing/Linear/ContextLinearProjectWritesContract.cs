using System.Text.Json;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Records;
using Xunit;

namespace Aw.Context.Testing.Linear;

/// <summary>
/// The contract every <see cref="IContextLinearProjectWrites"/> honours (issue 4980): a session is refused (SND-CONTEXT-020) on every method before anything is sent, a draft, change or status update outside the limits is SND-LINEAR-015 before anything is sent,
/// a project that isn't there is SND-LINEAR-005 and no write goes out, the creates carry the client id they were given, and an unknown outcome is a value, not an error.
/// </summary>
/// <typeparam name="TWrites">The implementation.</typeparam>
public abstract class ContextLinearProjectWritesContract<TWrites>
    where TWrites : IContextLinearProjectWrites
{
    private static readonly string _owner = typeof(TWrites).Name;
    private static readonly LinearClientId _projectClientId = ContractCheck.Ok(_owner, LinearClientId.Parse("0f8fad5b-d9cb-469f-a165-70867728950e"));
    private static readonly LinearClientId _updateClientId = ContractCheck.Ok(_owner, LinearClientId.Parse("6ba7b810-9dad-41d1-80b4-00c04fd430c8"));

    /// <summary>The profile settings of the human caller's scope. Null (the default) suits an implementation that never reads them.</summary>
    protected virtual JsonElement? HumanSettings => null;

    /// <summary>The team the contract creates projects in.</summary>
    protected virtual ExternalId TeamId => ExternalId.From("00000000-0000-0000-0000-00000000e001");

    /// <summary>A fresh implementation that has sent nothing and whose writes succeed.</summary>
    /// <returns>The implementation.</returns>
    protected abstract TWrites Create();

    /// <summary>The id of a project that exists in the implementation's Linear.</summary>
    /// <param name="writes">The implementation.</param>
    /// <returns>The project's id.</returns>
    protected abstract ExternalId ExistingProject(TWrites writes);

    /// <summary>How many requests the implementation has sent to Linear (a read counts).</summary>
    /// <param name="writes">The implementation.</param>
    /// <returns>The count.</returns>
    protected abstract int Sent(TWrites writes);

    /// <summary>How many of the requests were writes (mutations).</summary>
    /// <param name="writes">The implementation.</param>
    /// <returns>The count.</returns>
    protected abstract int WritesSent(TWrites writes);

    /// <summary>The client ids of the creates and status updates that went out, in order.</summary>
    /// <param name="writes">The implementation.</param>
    /// <returns>The ids.</returns>
    protected abstract IReadOnlyList<LinearClientId> ClientIdsSent(TWrites writes);

    /// <summary>Makes the next write end unknown: sent, no answer, and the re-read didn't find it.</summary>
    /// <param name="writes">The implementation.</param>
    protected abstract void MakeNextWriteUnknown(TWrites writes);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // why: a session's scope carries no settings, so a session refused first proves the check comes before the settings are read
    private ContextScope Scope(ContextCallerKind kind) =>
        new(kind == ContextCallerKind.Human ? HumanSettings : null, [], new ContextCaller(kind, kind == ContextCallerKind.Session ? ContextRepoName.From("split-panes") : null, ContextClient.Cli));

    private static LinearProjectView Raw() => new(
        ExternalId.From("00000000-0000-4000-8000-0000000000b1"), "Retry  budget", "Read [the plan](https://docs.example/plan) first.<!-- draft -->", Url: null, "started", LeadId: null, StartDate: null, TargetDate: null, ["ENG"],
        new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

    private LinearProjectDraft Draft(string name = "Q3 billing") => new(name, [TeamId]);

    private static LinearProjectUpdateDraft Update(string health = "atRisk", string body = "Waiting on the vendor.") => new(health, body, _updateClientId);

    private static LinearProjectChange Rename(string name) => new(Name: LinearFieldChange.Set(name));

    /// <summary>A session is refused on every method and nothing is sent.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_session_is_refused_with_020_on_every_method_and_nothing_is_sent()
    {
        var writes = Create();
        var project = ExistingProject(writes);
        var session = Scope(ContextCallerKind.Session);

        ContractCheck.Fails(_owner, await writes.LiveProject(project, session, Ct), "SND-CONTEXT-020");
        ContractCheck.Fails(_owner, writes.AsStored(Raw(), session), "SND-CONTEXT-020");
        ContractCheck.Fails(_owner, await writes.TeamProjects("ENG", session, Ct), "SND-CONTEXT-020");
        ContractCheck.Fails(_owner, await writes.CreateProject(Draft(), _projectClientId, session, Ct), "SND-CONTEXT-020");
        ContractCheck.Fails(_owner, await writes.ChangeProject(project, Rename("New"), session, Ct), "SND-CONTEXT-020");
        ContractCheck.Fails(_owner, await writes.PostProjectUpdate(project, Update(), session, Ct), "SND-CONTEXT-020");
        ContractCheck.That(_owner, Sent(writes) == 0, "a session's calls sent nothing");
    }

    /// <summary>A team's live list holds a project just made in it, cleaned as the feed would store it; a team the profile doesn't name is SND-LINEAR-005.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_teams_projects_are_listed_and_a_team_the_profile_does_not_name_is_005()
    {
        var writes = Create();
        var human = Scope(ContextCallerKind.Human);
        _ = ContractCheck.Ok(_owner, await writes.CreateProject(Draft("Q3  billing"), _projectClientId, human, Ct));

        var listed = ContractCheck.Ok(_owner, await writes.TeamProjects("ENG", human, Ct));

        ContractCheck.That(_owner, listed.Projects.Any(static p => string.Equals(p.Name, "Q3 billing", StringComparison.Ordinal)), "the team's list holds the new project under its cleaned name");
        ContractCheck.Fails(_owner, await writes.TeamProjects("NOPE", human, Ct), "SND-LINEAR-005");
    }

    /// <summary>A live project reads as the feed would store it: a link keeps its text, a comment goes, whitespace in the name collapses, long text is cut, and the rest is unchanged.</summary>
    [Fact]
    public void A_live_project_as_stored_has_its_name_and_description_cleaned_and_cut()
    {
        var writes = Create();
        var human = Scope(ContextCallerKind.Human);
        var raw = Raw();

        var stored = ContractCheck.Ok(_owner, writes.AsStored(raw, human));
        ContractCheck.That(_owner, stored == raw with { Name = "Retry budget", Description = "Read the plan first." }, "the name and the description are cleaned and nothing else changes");

        var cut = ContractCheck.Ok(_owner, writes.AsStored(raw with { Name = string.Concat(Enumerable.Repeat("long ", 50)), Description = string.Concat(Enumerable.Repeat("long ", 900)) }, human));
        ContractCheck.That(_owner, cut.Name.Length == 200 && cut.Description?.Length == 4000, "the name is cut to 200 characters and the description to 4,000");

        ContractCheck.That(_owner, ContractCheck.Ok(_owner, writes.AsStored(raw with { Description = "<!-- draft -->" }, human)).Description is null, "a description with nothing left is none");
        ContractCheck.That(_owner, Sent(writes) == 0, "reading a project as stored sent nothing");
    }

    /// <summary>What breaks a limit is refused before anything is sent.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task What_breaks_a_limit_is_refused_with_015_and_nothing_is_sent()
    {
        var writes = Create();
        var project = ExistingProject(writes);
        var human = Scope(ContextCallerKind.Human);

        ContractCheck.Fails(_owner, await writes.CreateProject(Draft(" "), _projectClientId, human, Ct), "SND-LINEAR-015");
        ContractCheck.Fails(_owner, await writes.CreateProject(Draft(new string('n', 256)), _projectClientId, human, Ct), "SND-LINEAR-015");
        ContractCheck.Fails(_owner, await writes.CreateProject(new LinearProjectDraft("No team", []), _projectClientId, human, Ct), "SND-LINEAR-015");
        ContractCheck.Fails(_owner, await writes.ChangeProject(project, new LinearProjectChange(), human, Ct), "SND-LINEAR-015");
        ContractCheck.Fails(_owner, await writes.PostProjectUpdate(project, Update(health: "fine"), human, Ct), "SND-LINEAR-015");
        ContractCheck.Fails(_owner, await writes.PostProjectUpdate(project, Update(body: ""), human, Ct), "SND-LINEAR-015");
        ContractCheck.Fails(_owner, await writes.PostProjectUpdate(project, Update(body: "   "), human, Ct), "SND-LINEAR-015");
        ContractCheck.That(_owner, Sent(writes) == 0, "a refused write sent nothing");
    }

    /// <summary>A project that isn't there is 005 for the read, the edit and the status update, and no write goes out.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_project_that_is_not_there_is_005_and_no_write_goes_out()
    {
        var writes = Create();
        var human = Scope(ContextCallerKind.Human);
        var missing = ExternalId.From("00000000-0000-4000-8000-00000000dead");

        ContractCheck.Fails(_owner, await writes.LiveProject(missing, human, Ct), "SND-LINEAR-005");
        ContractCheck.Fails(_owner, await writes.ChangeProject(missing, Rename("New"), human, Ct), "SND-LINEAR-005");
        ContractCheck.Fails(_owner, await writes.PostProjectUpdate(missing, Update(), human, Ct), "SND-LINEAR-005");
        ContractCheck.That(_owner, WritesSent(writes) == 0, "no write went out for a missing project");
    }

    /// <summary>An edit that says what its caller read is not sent over a value somebody else set since.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task An_edit_over_a_value_somebody_changed_since_the_read_sends_nothing()
    {
        var writes = Create();
        var project = ExistingProject(writes);
        var human = Scope(ContextCallerKind.Human);
        var seen = ContractCheck.Ok(_owner, await writes.LiveProject(project, human, Ct));
        _ = ContractCheck.Ok(_owner, await writes.ChangeProject(project, Rename("Theirs"), human, Ct));
        var sent = WritesSent(writes);

        var outcome = ContractCheck.Ok(_owner, await writes.ChangeProject(project, Rename("Mine") with { Seen = seen }, human, Ct));

        ContractCheck.That(_owner, outcome is LinearProjectWriteConflict conflict && string.Equals(conflict.Now.Name, "Theirs", StringComparison.Ordinal), "the edit answers the project as it is now");
        ContractCheck.That(_owner, WritesSent(writes) == sent, "nothing was sent");
    }

    /// <summary>A change somebody made to a field the edit leaves alone, or to the very value it sends, does not stop it.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task An_edit_that_overwrites_nothing_of_somebody_elses_is_sent()
    {
        var writes = Create();
        var project = ExistingProject(writes);
        var human = Scope(ContextCallerKind.Human);
        var seen = ContractCheck.Ok(_owner, await writes.LiveProject(project, human, Ct));
        _ = ContractCheck.Ok(_owner, await writes.ChangeProject(project, Rename("Theirs"), human, Ct));

        var date = new LinearProjectChange(TargetDate: LinearFieldChange.Set<DateOnly?>(new DateOnly(2026, 12, 18))) { Seen = seen };
        var other = ContractCheck.Ok(_owner, await writes.ChangeProject(project, date, human, Ct));
        var same = ContractCheck.Ok(_owner, await writes.ChangeProject(project, Rename("Theirs") with { Seen = seen }, human, Ct));

        ContractCheck.That(_owner, other is LinearProjectWriteApplied && same is LinearProjectWriteApplied, "both edits were sent");
    }

    /// <summary>A created project has the client id as its id, and an edit answers the project after the write.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_created_project_has_the_client_id_and_an_edit_answers_the_project_after_it()
    {
        var writes = Create();
        var human = Scope(ContextCallerKind.Human);

        var created = ContractCheck.Ok(_owner, await writes.CreateProject(Draft(), _projectClientId, human, Ct)) as LinearProjectWriteApplied;
        var id = ExternalId.From(_projectClientId.Value);
        var changed = ContractCheck.Ok(_owner, await writes.ChangeProject(id, Rename("Q4 billing") with { TargetDate = LinearFieldChange.Set<DateOnly?>(new DateOnly(2026, 12, 18)) }, human, Ct)) as LinearProjectWriteApplied;
        var live = ContractCheck.Ok(_owner, await writes.LiveProject(id, human, Ct));

        ContractCheck.That(_owner, created?.Project is { } project && string.Equals(project.Name, "Q3 billing", StringComparison.Ordinal) && project.Id == id, "the created project has its name and the client id");
        ContractCheck.That(_owner, changed?.Project is { } after && string.Equals(after.Name, "Q4 billing", StringComparison.Ordinal) && after.TargetDate == new DateOnly(2026, 12, 18), "the edit answers the new name and end date");
        ContractCheck.That(_owner, live.Name == "Q4 billing", "the live read sees the edit");
    }

    /// <summary>A status update comes back as a stored row with its client id, and the creates sent their own client ids.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_status_update_comes_back_stored_and_each_create_sent_its_client_id()
    {
        var writes = Create();
        var human = Scope(ContextCallerKind.Human);
        var project = ExistingProject(writes);

        _ = ContractCheck.Ok(_owner, await writes.CreateProject(Draft(), _projectClientId, human, Ct));
        var posted = ContractCheck.Ok(_owner, await writes.PostProjectUpdate(project, Update(), human, Ct)) as LinearProjectUpdatePosted;

        ContractCheck.That(_owner, posted is { Stored: true, FoundOnReread: false, Update: var row } && string.Equals(row.Health, "atRisk", StringComparison.Ordinal) && string.Equals(row.Body, "Waiting on the vendor.", StringComparison.Ordinal), "the update was posted and stored");
        ContractCheck.That(_owner, posted?.Update.Id.Value == _updateClientId.Value && posted.Update.ProjectId == project, "the row has the client id and the project");
        ContractCheck.That(_owner, ClientIdsSent(writes).SequenceEqual([_projectClientId, _updateClientId]), "each create sent its own client id, in order");
    }

    /// <summary>An unknown outcome is a success carrying <see cref="LinearProjectWriteUnknown"/>, not an error.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Unknown_is_a_value_not_an_error()
    {
        var writes = Create();
        MakeNextWriteUnknown(writes);

        var result = await writes.CreateProject(Draft(), _projectClientId, Scope(ContextCallerKind.Human), Ct);

        ContractCheck.That(_owner, ContractCheck.Ok(_owner, result) is LinearProjectWriteUnknown, "the outcome is Unknown, as a success");
    }
}
