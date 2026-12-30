using System.Reflection;
using Aw.Context.Core.Eval.Backtest;
using Aw.Context.Core.Eval.MapQuality;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Map;
using Aw.Kernel;

namespace Aw.Sindri.Tests.ContextCalls;

/// <summary>An <see cref="IContextEngine"/> that answers only the purge calls, counts each call and refuses every other call.</summary>
public class PurgeEngineProxy : DispatchProxy
{
    /// <summary>How many times <see cref="IContextMap.PurgeExpired"/> ran.</summary>
    public int PurgeExpiredCalls { get; private set; }

    /// <summary>How many times <see cref="IContextEngine.EvalPurge"/> ran.</summary>
    public int EvalPurgeCalls { get; private set; }

    /// <summary>The <see cref="EvalPurgeRequest.All"/> flag of the last eval purge call.</summary>
    public bool? LastEvalPurgeAll { get; private set; }

    /// <summary>The engine view of this proxy.</summary>
    internal IContextEngine Proxy => (IContextEngine)(object)this;

    internal static PurgeEngineProxy Create() => (PurgeEngineProxy)(object)Create<IContextEngine, PurgeEngineProxy>();

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        switch (targetMethod?.Name)
        {
            case nameof(IContextEngine.PurgeExpired):
                PurgeExpiredCalls++;
                return new ValueTask<Result<PurgeReport>>(Results.Success(new PurgeReport(Exports: 0, Versions: 0)));
            case nameof(IContextEngine.EvalPurge):
                EvalPurgeCalls++;
                LastEvalPurgeAll = args is [EvalPurgeRequest request, ..] ? request.All : null;
                return new ValueTask<Result<EvalPurgeReport>>(Results.Success(new EvalPurgeReport(0, 0, 0)));
            default:
                throw new NotSupportedException(targetMethod?.Name);
        }
    }
}
