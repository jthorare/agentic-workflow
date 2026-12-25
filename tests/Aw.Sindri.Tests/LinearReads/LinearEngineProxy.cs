using System.Reflection;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;
using Aw.Kernel;

namespace Aw.Sindri.Tests.LinearReads;

/// <summary>
/// An <see cref="IContextEngine"/> that answers only what the Linear filters read: the choices, whether the issue feed is set up, who owns the key, and an issue list that is always empty and records its filter.
/// Every other call is refused. FakeContextEngine answers the choices alone, and one answer needs three of these reads.
/// </summary>
public class LinearEngineProxy : DispatchProxy
{
    /// <summary>What the choices read answers, given the scope it was asked under.</summary>
    public Func<ContextScope, Result<LinearFilterChoices>> Choices { get; set; } = static _ => LinearFilterChoices.Empty;

    /// <summary>What the Linear feed's progress answers: the issue feed's row when Linear is set up, null when it isn't.</summary>
    public Result<SourceProgress?> Feed { get; set; } =
        Results.Success<SourceProgress?>(new SourceProgress(LinearSourceIds.Issues, Phase: null, LastSync: null, LastCode: null, Usable: true, Complete: true));

    /// <summary>Who the key belongs to; null until a tick has stored one.</summary>
    public Result<UserRef?> Viewer { get; set; } = Results.Success<UserRef?>(value: null);

    /// <summary>The filters of the issue lists asked for, in order.</summary>
    public IList<LinearIssueFilter> AskedIssues { get; } = [];

    /// <summary>The engine view of this proxy.</summary>
    internal IContextEngine Proxy => (IContextEngine)(object)this;

    internal static LinearEngineProxy Create() => (LinearEngineProxy)(object)Create<IContextEngine, LinearEngineProxy>();

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        switch (targetMethod?.Name)
        {
            case nameof(IContextEngine.IssueChoices):
                return new ValueTask<Result<LinearFilterChoices>>(Choices((ContextScope)args![0]!));
            case nameof(IContextEngine.LinearProgress):
                return new ValueTask<Result<SourceProgress?>>(Feed);
            case nameof(IContextEngine.LinearViewer):
                return new ValueTask<Result<UserRef?>>(Viewer);
            case nameof(IContextEngine.IssueList):
                AskedIssues.Add((LinearIssueFilter)args![0]!);
                return new ValueTask<Result<LinearIssuePage>>(new LinearIssuePage([], Next: null));
            default:
                throw new NotSupportedException(targetMethod?.Name);
        }
    }
}
