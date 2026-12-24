using Aw.Kernel;
using Aw.Sindri.Core.Evolve;

namespace Aw.Sindri.Tests.Evolve;

/// <summary>An in-memory outcome log; the SQLite log and a shared contract test arrive with plan position 04's integration.</summary>
internal sealed class FakeCorrectionLog(params CorrectionOutcome[] rows) : ICorrectionLog
{
    public List<CorrectionOutcome> Rows { get; } = [.. rows];

    public ValueTask<Result<IReadOnlyList<CorrectionOutcome>>> After(long sequence, int max, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<IReadOnlyList<CorrectionOutcome>>>(Rows.Where(o => o.Sequence > sequence).OrderBy(static o => o.Sequence).Take(max).ToList());

    public ValueTask<Result<IReadOnlyList<CorrectionOutcome>>> For(IReadOnlyList<(string Target, string Title)> keys, long upTo, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<IReadOnlyList<CorrectionOutcome>>>(
            Rows.Where(o => o.Sequence <= upTo && keys.Contains((o.Target, ProposalTitles.Normalized(o.Title)))).OrderBy(static o => o.Sequence).ToList());
}
