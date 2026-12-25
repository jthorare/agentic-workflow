using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Linear;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Missions;

#pragma warning disable MA0182 // why: W27 mounts this view model on the mission board; until then tests drive it
/// <summary>Read-only display of a mission's Linear milestone and stages as served by Sindri (issue 6110).</summary>
internal sealed class MissionMilestoneViewModel(ISindriApi api, ILauncher? launcher = null) : ObservableObject
{
    private (Uri Url, string Key)? _source;
    private Uri? _linearUrl;
    private int _generation;

    public LinkLaunch LinkLaunch { get; } = new(launcher ?? NullLauncher.Instance);
    public IReadOnlyList<MissionMilestoneStageItem> Stages { get; private set => Set(ref field, value); } = [];
    public bool IsLoading { get; private set => Set(ref field, value); }
    public bool IsShown { get; private set => Set(ref field, value); }
    public string FailedText { get; private set => Set(ref field, value); } = string.Empty;
    public bool IsEmpty => !IsLoading && !IsShown && FailedText.Length == 0;
    public bool IsFailed => !IsShown && FailedText.Length > 0;
    public bool IsStale => IsShown && FailedText.Length > 0;
    public string Name { get; private set => Set(ref field, value); } = string.Empty;
    public string MetaText { get; private set => Set(ref field, value); } = string.Empty;
    public string LinkedCountText { get; private set => Set(ref field, value); } = string.Empty;
    public bool CanOpenInLinear => _linearUrl is not null;

    internal Task Load(Uri url, string? milestoneKey, CancellationToken cancellationToken)
    {
        _source = string.IsNullOrWhiteSpace(milestoneKey) ? null : (url, milestoneKey);
        return _source is { } source ? Read(source.Url, source.Key, cancellationToken) : Clear();
    }

    internal void Show(LinearMilestoneSummary? milestone, IReadOnlyList<MissionMilestoneStageItem> stages)
    {
        if (milestone is null)
        {
            _ = Clear();
            return;
        }
        Apply(milestone, Labels.MilestoneLinkedCount(stages.Count(static s => s.HasIssue), stages.Count), stages);
    }

    internal Task Retry(CancellationToken cancellationToken) => _source is { } source ? Read(source.Url, source.Key, cancellationToken) : Task.CompletedTask;
    internal Task<bool> OpenInLinear(CancellationToken cancellationToken) => _linearUrl is { } uri ? LinkLaunch.Open(uri, cancellationToken) : Task.FromResult(false);

    private async Task Read(Uri url, string key, CancellationToken cancellationToken)
    {
        var generation = ++_generation;
        if (!IsShown)
        {
            SetView(loading: true, shown: false, string.Empty);
        }
        var answer = await api.LinearMilestone(url, key, cancellationToken).ConfigureAwait(true);
        if (generation != _generation)
        {
            return;
        }
        if (answer.IsSuccess)
        {
            Apply(answer.Value.Milestone, Labels.MilestoneIssuesCount(answer.Value.Issues.Count, answer.Value.HasMoreIssues), [.. answer.Value.Issues.Select(static i => new MissionMilestoneStageItem(i.Key, i.Title, i.Key, i.State, i.Drifted))]);
            return;
        }
        SetView(loading: false, IsShown, Labels.MilestoneFailed(answer.Error));
    }

    private void Apply(LinearMilestoneSummary milestone, string countText, IReadOnlyList<MissionMilestoneStageItem> rows)
    {
        (Name, LinkedCountText) = (UntrustedText.Line(milestone.Name), countText);
        MetaText = Labels.MilestoneMeta(UntrustedText.Line(milestone.Project), milestone.TargetDate is null ? null : UntrustedText.Line(milestone.TargetDate));
        _linearUrl = SafeLinearUri(milestone.Url);
        OnChanged(nameof(CanOpenInLinear));
        Stages = [.. rows.Select(static s => s with { Stage = UntrustedText.Line(s.Stage), Title = UntrustedText.Line(s.Title), IssueKey = s.IssueKey is null ? null : UntrustedText.Line(s.IssueKey), IssueState = s.IssueState is null ? null : UntrustedText.Line(s.IssueState) })];
        SetView(loading: false, shown: true, string.Empty);
    }

    private Task Clear()
    {
        (_generation, _linearUrl) = (_generation + 1, null);
        OnChanged(nameof(CanOpenInLinear));
        (Stages, Name, MetaText, LinkedCountText) = ([], string.Empty, string.Empty, string.Empty);
        SetView(loading: false, shown: false, string.Empty);
        return Task.CompletedTask;
    }

    private void SetView(bool loading, bool shown, string failed)
    {
        (IsLoading, IsShown, FailedText) = (loading, shown, failed);
        OnChanged(nameof(IsEmpty));
        OnChanged(nameof(IsFailed));
        OnChanged(nameof(IsStale));
    }

    private static Uri? SafeLinearUri(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) && uri.UserInfo.Length == 0 && string.Equals(uri.Host, "linear.app", StringComparison.OrdinalIgnoreCase) ? uri : null;
}
#pragma warning restore MA0182
