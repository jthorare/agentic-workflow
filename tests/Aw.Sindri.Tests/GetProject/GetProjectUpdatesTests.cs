using Aw.Context.Testing.Engine;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Features.GetProject;
using Aw.Sindri.Features.ProjectFacts;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Projects;

namespace Aw.Sindri.Tests.GetProject;

/// <summary>GET /sindri/projects/{id} carries the project's Linear project updates (issue 5041): newest first, asked by the project's Linear key.</summary>
[Lane(TestLane.Unit)]
public sealed class GetProjectUpdatesTests
{
    private static readonly DateTimeOffset _older = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset _newer = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    private readonly ProjectWriteHarness _h = new();
    private readonly FakeProjectFacts _facts = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private GetProjectService Get() =>
        new(new ProjectPageReader(_h.Views.Views, _facts, _h.Slice.Profiles, FakeContextEngine.Instance, _h.Slice.Clock, new FakeProjectTruthFacts()), _h.Views.Views, _h.Views.Progress, _h.Slice.Callers, _facts);

    [Fact]
    public async Task GetProject_lists_the_projects_updates_newest_first()
    {
        await _h.SeedAttached();
        _ = _facts.WithUpdates(
            new ProjectUpdate("u-old", "onTrack", "Kickoff done", "linear:user/usr1", _older),
            new ProjectUpdate("u-new", "atRisk", "Blocked on pricing", "linear:user/usr2", _newer));
        using var entered = _h.Human();

        var result = await Get().Handle(new GetProjectRequest(ProjectRows.LinearId.Value), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Expect.Sequence(["u-new", "u-old"], [.. result.Value.Updates.Select(static u => u.Key)]);
        var newest = result.Value.Updates[0];
        Expect.Equal("atRisk", newest.Health);
        Expect.Equal("Blocked on pricing", newest.Body);
        Expect.Equal("linear:user/usr2", newest.AuthorRef);
        Expect.Equal(_newer, newest.CreatedAt);
        Expect.Sequence([ProjectRows.LinearKey], [.. _facts.UpdatesAsked]);
    }

    [Fact]
    public async Task GetProject_lists_no_updates_for_a_project_with_none()
    {
        await _h.SeedAttached();
        using var entered = _h.Human();

        var result = await Get().Handle(new GetProjectRequest(ProjectRows.LinearKey), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Empty(result.Value.Updates);
    }

    [Fact]
    public async Task GetProject_asks_no_updates_for_a_hand_made_project()
    {
        await _h.SeedHandMade();
        _ = _facts.WithUpdates(new ProjectUpdate("u-1", "onTrack", "Fine", "linear:user/usr1", _newer));
        using var entered = _h.Human();

        var result = await Get().Handle(new GetProjectRequest(ProjectRows.HandMadeId.Value), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Empty(result.Value.Updates);
        Assert.Empty(_facts.UpdatesAsked);
    }

    [Fact]
    public async Task A_hidden_project_serves_no_updates()
    {
        var led = ProjectRows.Fact(leadIsOwner: true);
        _ = _facts.With(new ProjectFactsSnapshot(Owner: null, [led], [led], [], FirstReadDone: true))
            .WithUpdates(new ProjectUpdate("u-1", "onTrack", "Fine", "linear:user/usr1", _newer));
        await _h.SeedHidden(version: 1, hidden: true);
        using var entered = _h.Human();

        var result = await Get().Handle(new GetProjectRequest(ProjectRows.LinearKey), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal((ProjectRows.LinearKey, true), (result.Value.Project.Key, result.Value.Hidden));
        Assert.Empty(result.Value.Updates);
        Assert.Empty(_facts.UpdatesAsked);
    }

    /// <summary>Guards the led-key branch of <c language="text">LinearKeyOf</c> in GetProjectService: a led card has no attached row, so only its own key can ask.</summary>
    [Fact]
    public async Task A_led_project_asks_for_its_updates_with_its_own_key()
    {
        var led = ProjectRows.Fact(leadIsOwner: true);
        _ = _facts.With(new ProjectFactsSnapshot(Owner: null, [led], [led], [], FirstReadDone: true))
            .WithUpdates(new ProjectUpdate("u-1", "onTrack", "Fine", "linear:user/usr1", _newer));
        using var entered = _h.Human();

        var result = await Get().Handle(new GetProjectRequest(ProjectRows.LinearKey), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Expect.Sequence(["u-1"], [.. result.Value.Updates.Select(static u => u.Key)]);
        Expect.Sequence([ProjectRows.LinearKey], [.. _facts.UpdatesAsked]);
    }

    [Fact]
    public async Task A_failed_updates_read_serves_the_project_with_no_updates()
    {
        await _h.SeedAttached();
        _ = _facts.FailingUpdates(SindriErrors.ProjectFactsUnavailable.With("CTX-STORE: the update store can't be read"));
        using var entered = _h.Human();

        var result = await Get().Handle(new GetProjectRequest(ProjectRows.LinearId.Value), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal((ProjectRows.LinearId.Value, false), (result.Value.Project.Key, result.Value.Hidden));
        Assert.Empty(result.Value.Updates);
        Expect.Sequence([ProjectRows.LinearKey], [.. _facts.UpdatesAsked]);
    }
}
