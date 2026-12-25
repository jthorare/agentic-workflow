using System.Collections.ObjectModel;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Reviews;
using Aw.Sindri.Ui.Api.Setup;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>
/// The review agent (<see cref="ReviewChatViewModel"/>, continued; issue 6742): showing an open PR starts one agent for its head, which runs the review skill and posts nothing. Its act id is made
/// from the PR and the head, so opening it again, also after a restart, answers the same session. Its saved findings show above the terminal.
/// </summary>
internal sealed partial class ReviewChatViewModel
{
    private const int TicksPerRead = 15;

    private string _head = string.Empty;
    private string _reviewed = string.Empty;
    private int _ticks;

    /// <summary>The open findings of the saved review.</summary>
    public ObservableCollection<ReviewFindingRow> Findings { get; } = [];

    /// <summary>The line above the findings: none yet, none open, or that they are for an older head.</summary>
    public string FindingsNote { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The page shows the current head of a PR: an open one gets its review agent, once for that head.</summary>
    /// <param name="head">The head commit.</param>
    /// <param name="prState">open, closed or merged.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>When the agent is attached or the start failed.</returns>
    internal Task AutoReview(string head, string prState, CancellationToken cancellationToken)
    {
        var shown = string.Equals(head, _head, StringComparison.Ordinal) && State != ReviewChatState.Idle;
        if (shown || IsHeld || !string.Equals(prState, "open", StringComparison.OrdinalIgnoreCase))
        {
            return Task.CompletedTask;
        }

        StopSocket();
        Terminal.Detach();
        _head = head;
        (State, StatusText) = (ReviewChatState.Idle, Labels.ReviewChatIdle);
        if (!_sessions.ContainsKey(Key))
        {
            return Start(cancellationToken);
        }

        (State, StatusText) = (ReviewChatState.Live, string.Empty);
        Attach();
        return Task.CompletedTask;
    }

    /// <summary>Shows the saved findings for the head on screen.</summary>
    /// <param name="findings">The saved review, or null.</param>
    /// <param name="head">The head the page shows.</param>
    internal void ShowFindings(ReviewFindingsView? findings, string head)
    {
        Findings.Clear();
        foreach (var item in findings?.Items ?? [])
        {
            Findings.Add(new ReviewFindingRow(Labels.ReviewFindingHeading(item.Severity, item.Path, item.Line), item.Summary, item.Body));
        }

        var current = findings is not null && string.Equals(findings.ReviewedSha, head, StringComparison.Ordinal);
        _reviewed = current ? head : string.Empty;
        FindingsNote = findings is null ? Labels.ReviewFindingsNone
            : !current ? Labels.ReviewFindingsOlder
            : Findings.Count == 0 ? Labels.ReviewFindingsClean : string.Empty;
    }

    /// <summary>Reads the findings again while the agent for this head has saved none.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>When they are shown.</returns>
    internal async Task RefreshFindings(CancellationToken cancellationToken)
    {
        if (_url is not { } api || State != ReviewChatState.Live || _head.Length == 0 || string.Equals(_reviewed, _head, StringComparison.Ordinal))
        {
            return;
        }

        var (key, head) = (Key, _head);
        var page = await _api.ReadReviewPage(api, _repo, _number, cached: true, cancellationToken).ConfigureAwait(true);
        if (page.IsSuccess && string.Equals(Key, key, StringComparison.Ordinal))
        {
            ShowFindings(page.Value.Findings, head);
        }
    }

    /// <summary>The pane's one-second tick: the terminal's own, and now and then a read of the findings.</summary>
    internal void Tick()
    {
        Terminal.Tick();
        if (++_ticks % TicksPerRead == 0)
        {
            _ = RefreshFindings(CancellationToken.None);
        }
    }

    private static string ReviewActId(string repo, int number, string head) =>
        "rv" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{repo}#{number}@{head}"))))[..30];

    // The profile's name for the PR's repo; null after the failure is shown.
    private async Task<string?> KnownRepo(Uri api, string repo, string key, CancellationToken cancellationToken)
    {
        var setup = await _api.Setup(api, cancellationToken).ConfigureAwait(true);
        if (setup.IsError)
        {
            Fail(setup.Error.Message, key);
            return null;
        }

        var known = ProfileRepo(setup.Value, repo[(repo.IndexOf('/', StringComparison.Ordinal) + 1)..]);
        if (known is null)
        {
            Fail(Labels.ReviewChatNoRepo(repo), key);
        }

        return known;
    }

    private static string? ProfileRepo(SetupView setup, string name) =>
        setup.Steps.Where(static s => string.Equals(s.Id, "repo", StringComparison.Ordinal)).SelectMany(static s => s.Items ?? []).Select(static i => i.Repo)
            .FirstOrDefault(r => string.Equals(r, name, StringComparison.OrdinalIgnoreCase));
}
