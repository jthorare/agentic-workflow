using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.ViewModels.Todo;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Shell;

/// <summary>
/// #5225: Home has two Linear reads, and each says which one it is. The Todo panel's From elsewhere line counts the issues assigned to the owner
/// (GET /sindri/linear/issues); the line under Needs you counts the issues with changes not marked seen (GET /sindri/linear/since). A failed read
/// is named with Retry beside it, a count kept from an earlier read says it is cached and when it was read, and a read that answers clears both.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class HomeLinearReadsTests
{
    private static readonly RouteAnswer _behind = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-API-011", "The views are behind.");

    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.SpecShaped("needs-you", "extra-nothing") };
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.Parse("2026-01-01T09:00:00Z", System.Globalization.CultureInfo.InvariantCulture));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ShellViewModel> Shell()
    {
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await ShellWait.Until(shell, () => shell.State == ShellState.Normal, Token);
        return shell;
    }

    private static ElsewherePartViewModel? LinearPart(ShellViewModel shell) => shell.Elsewhere.Parts.FirstOrDefault(p => p.Part == ElsewherePart.Linear);

    // The issue's state: the assigned-issues read fails, and the changes read fails after it answered once, so its count is an earlier read's.
    private async Task<ShellViewModel> Mixed()
    {
        _server.LinearIssuesAnswer = _behind;
        var shell = await Shell();
        await ShellWait.Until(shell, () => shell.Linear.NewCount == 2 && LinearPart(shell) is { CanRetry: true }, Token);
        _server.LinearSinceAnswer = _behind;
        await shell.RetryLinearNew();
        await ShellWait.Until(shell, () => shell.CanRetryLinearNew, Token);
        return shell;
    }

    [Fact]
    public Task The_mixed_state_names_each_failed_read_and_says_the_count_is_cached() => UiThread.Run(async () =>
    {
        var shell = await Mixed();

        Assert.Equal(
            ("2 Linear issues with changes not marked seen", "cached, last read 09:00", true, "Opens Linear: 2 Linear issues with changes not marked seen, cached, last read 09:00"),
            (shell.LinearNewLine, shell.LinearNewCached, shell.CanRetryLinearNew, shell.LinearNewName));
        var assigned = Assert.IsType<ElsewherePartViewModel>(LinearPart(shell));
        Assert.Equal(
            ("Assigned Linear issues didn't load", true, "Retry assigned Linear issues", "The views are behind. · SND-API-011"),
            (assigned.Text, assigned.CanRetry, assigned.RetryName, assigned.Detail));
    }, Token);

    [Fact]
    public Task The_mixed_state_keeps_the_reviews_part_apart_from_the_two_linear_reads() => UiThread.Run(async () =>
    {
        var shell = await Mixed();
        await ShellWait.Until(shell, () => shell.Elsewhere.Parts.Count == 2, Token);

        Assert.Equal("2 PRs waiting on your review · Assigned Linear issues didn't load", shell.Elsewhere.Text);
        Assert.Equal([false, true], shell.Elsewhere.Parts.Select(p => p.CanRetry));
    }, Token);

    [Fact]
    public Task A_refresh_that_answers_clears_the_cached_note_both_Retry_buttons_and_the_failed_part() => UiThread.Run(async () =>
    {
        var shell = await Mixed();
        _server.LinearSinceAnswer = RouteAnswer.Api("linear-since", "three");
        _server.LinearIssuesAnswer = RouteAnswer.Api("linear-issues", "mine");

        await shell.RetryLinearNew();
        await shell.Elsewhere.Retry(ElsewherePart.Linear);
        await ShellWait.Until(shell, () => !shell.CanRetryLinearNew && LinearPart(shell) is { CanRetry: false }, Token);

        Assert.Equal(
            ("2 Linear issues with changes not marked seen", string.Empty, "Opens Linear: 2 Linear issues with changes not marked seen"),
            (shell.LinearNewLine, shell.LinearNewCached, shell.LinearNewName));
        Assert.Equal("2 PRs waiting on your review · 3 Linear issues assigned", shell.Elsewhere.Text);
        Assert.Equal(string.Empty, LinearPart(shell)?.Detail);
    }, Token);

    [Fact]
    public Task A_changes_read_that_never_answered_is_named_with_Retry_and_no_count() => UiThread.Run(async () =>
    {
        _server.LinearSinceAnswer = _behind;
        var shell = await Shell();
        await ShellWait.Until(shell, () => shell.CanRetryLinearNew, Token);

        Assert.Equal(
            ("Linear changes didn't load", true, string.Empty, "Opens Linear: Linear changes didn't load"),
            (shell.LinearNewLine, shell.HasLinearNewLine, shell.LinearNewCached, shell.LinearNewName));
    }, Token);

    [Fact]
    public Task A_retry_that_answers_nothing_new_takes_the_failed_line_away() => UiThread.Run(async () =>
    {
        _server.LinearSinceAnswer = _behind;
        var shell = await Shell();
        await ShellWait.Until(shell, () => shell.CanRetryLinearNew, Token);
        _server.LinearSinceAnswer = RouteAnswer.Api("linear-since", "empty");

        await shell.RetryLinearNew();
        await ShellWait.Until(shell, () => !shell.CanRetryLinearNew, Token);

        Assert.Equal((null, false, string.Empty), (shell.LinearNewLine, shell.HasLinearNewLine, shell.LinearNewCached));
    }, Token);

    [Fact]
    public Task The_tray_line_keeps_the_count_and_never_the_failure() => UiThread.Run(async () =>
    {
        var shell = await Mixed();

        Assert.EndsWith("2 Linear issues with changes not marked seen", shell.Attention.Tray.Tooltip.Split('\n').Single(l => l.Contains("Linear", StringComparison.Ordinal)), StringComparison.Ordinal);
    }, Token);

    [Fact]
    public void The_count_reads_singular_at_one() =>
        Assert.Equal(("1 Linear issue with changes not marked seen", "cached, last read 10:05"), (Labels.LinearNewLine(1), Labels.LinearNewCached("10:05")));
}
