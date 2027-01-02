using Aw.Kernel;
using Aw.Sindri.Contracts.Quota;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The launches at the daily cap, of <see cref="FakeSindriApi"/>.</summary>
internal sealed partial class FakeSindriApi
{
    /// <summary>What the list answers.</summary>
    internal List<ExtraUsageView> ExtraUsageAsks { get; } = [];

    /// <summary>Every answer sent, in order.</summary>
    internal List<ExtraUsageDecisionBody> ExtraUsageDecisions { get; } = [];

    /// <summary>Refuses an answer when set.</summary>
    internal Error? ExtraUsageError { get; set; }

    public Task<Result<ExtraUsageListView>> ExtraUsage(Uri api, CancellationToken cancellationToken) =>
        Task.FromResult<Result<ExtraUsageListView>>(new ExtraUsageListView([.. ExtraUsageAsks]));

    public Task<Result<ExtraUsageView>> DecideExtraUsage(Uri api, ExtraUsageDecisionBody decision, CancellationToken cancellationToken)
    {
        ExtraUsageDecisions.Add(decision);
        if (ExtraUsageError is { } refused)
        {
            return Task.FromResult<Result<ExtraUsageView>>(refused);
        }

        var at = ExtraUsageAsks.FindIndex(a => string.Equals(a.LaunchId, decision.LaunchId, StringComparison.Ordinal));
        var state = decision.Action switch
        {
            ExtraUsageDecisionBody.Approve => ExtraUsageView.Approved,
            ExtraUsageDecisionBody.Fallback => ExtraUsageView.Fallback,
            _ => ExtraUsageView.Paused,
        };
        ExtraUsageAsks[at] = ExtraUsageAsks[at] with { State = state, MaxMicroUsd = decision.MaxMicroUsd };
        return Task.FromResult<Result<ExtraUsageView>>(ExtraUsageAsks[at]);
    }
}
