using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Testing.Workflow;

/// <summary>An in-memory <see cref="IMetaGatePort"/> for tests, held to <see cref="MetaGatePortContract"/>: records every ask and answers from a seeded delegate or verdict.</summary>
public sealed class FakeMetaGatePort : IMetaGatePort
{
    private readonly Func<MetaGateAsk, CancellationToken, ValueTask<Result<MetaGateVerdict>>> _run;
    private readonly List<MetaGateAsk> _asks = [];

    /// <summary>Answers every call with <paramref name="answer"/>.</summary>
    /// <param name="answer">The verdict or error to return.</param>
    public FakeMetaGatePort(Result<MetaGateVerdict> answer)
        : this((_, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            return ValueTask.FromResult(answer);
        })
    {
    }

    /// <summary>Answers each call with <paramref name="run"/>.</summary>
    /// <param name="run">Produces the verdict or error for an ask.</param>
    public FakeMetaGatePort(Func<MetaGateAsk, CancellationToken, ValueTask<Result<MetaGateVerdict>>> run)
    {
        ArgumentNullException.ThrowIfNull(run);
        _run = run;
    }

    /// <summary>Every ask this fake received, in call order.</summary>
    public IReadOnlyList<MetaGateAsk> Asks => _asks;

    /// <summary>A fake that answers every call with <see cref="MetaGateVerdict.NoTeam"/>.</summary>
    /// <param name="detail">Why no team gates the repo.</param>
    /// <returns>The fake.</returns>
    public static FakeMetaGatePort NoTeam(string detail = "no aw-meta team gates this repo") => new(MetaGateVerdict.NoTeam(detail));

    /// <summary>A fake backed by a map of profile repo names to optional team verdicts, matching <see cref="MetaGatePortContract"/>.</summary>
    /// <param name="repos">Known profile repos; a null value means no aw-meta team gates that repo.</param>
    /// <returns>The fake.</returns>
    public static FakeMetaGatePort Seeded(IReadOnlyDictionary<string, Func<MetaGateAsk, Result<MetaGateVerdict>>?> repos)
    {
        ArgumentNullException.ThrowIfNull(repos);
        return new FakeMetaGatePort((ask, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            if (!repos.TryGetValue(ask.Repo, out var handler))
            {
                return ValueTask.FromResult<Result<MetaGateVerdict>>(SindriErrors.GraphBlockFailed.With($"the repo '{ask.Repo}' is not in the profile's repos (fix: add it, or name another)"));
            }

            return ValueTask.FromResult(handler is null ? MetaGateVerdict.NoTeam($"no aw-meta team gates {ask.Repo}") : handler(ask));
        });
    }

    /// <inheritdoc />
    public ValueTask<Result<MetaGateVerdict>> Run(MetaGateAsk ask, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ask);
        cancellationToken.ThrowIfCancellationRequested();
        _asks.Add(ask);
        return _run(ask, cancellationToken);
    }
}
