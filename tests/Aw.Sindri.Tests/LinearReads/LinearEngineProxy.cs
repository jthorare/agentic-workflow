using System.Reflection;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Projects;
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

    /// <summary>What the feeds' progress answers: the issue feed's row when Linear is set up, as Context lists it.</summary>
    public Result<IReadOnlyList<SourceProgress>> Feeds { get; set; } =
        Results.Success<IReadOnlyList<SourceProgress>>([new SourceProgress(LinearSourceIds.Issues, Phase: null, LastSync: null, LastCode: null, Usable: true, Complete: true)]);

    /// <summary>What the project facts answer; only their owner is read here.</summary>
    public Result<ProjectFactsAnswer> Facts { get; set; } = new ProjectFactsAnswer(Owner: null, [], [], ["ENG", "OPS"], FirstReadDone: true);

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
            case nameof(IContextEngine.Progress):
                return new ValueTask<Result<IReadOnlyList<SourceProgress>>>(Feeds);
            case nameof(IContextEngine.Projects):
                return new ValueTask<Result<ProjectFactsAnswer>>(Facts);
            case nameof(IContextEngine.IssueList):
                AskedIssues.Add((LinearIssueFilter)args![0]!);
                return new ValueTask<Result<LinearIssuePage>>(new LinearIssuePage([], Next: null));
            default:
                throw new NotSupportedException(targetMethod?.Name);
        }
    }
}
