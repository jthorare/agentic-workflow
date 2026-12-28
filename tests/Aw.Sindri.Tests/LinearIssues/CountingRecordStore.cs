using System.Reflection;
using Aw.Context.Core.Records;

namespace Aw.Sindri.Tests.LinearIssues;

/// <summary>An <see cref="IRecordStore"/> that passes every call on to the real store and counts the reads of all projects.</summary>
public class CountingRecordStore : DispatchProxy
{
    private IRecordStore? _inner;

    /// <summary>Gets how often all projects (with their issue and pull request counts) were read.</summary>
    public int ProjectReads { get; private set; }

    /// <summary>The store view of this proxy.</summary>
    internal IRecordStore Proxy => (IRecordStore)(object)this;

    internal static CountingRecordStore Over(IRecordStore inner)
    {
        var counting = (CountingRecordStore)(object)Create<IRecordStore, CountingRecordStore>();
        counting._inner = inner;
        return counting;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (string.Equals(targetMethod?.Name, nameof(IRecordStore.ProjectFacts), StringComparison.Ordinal))
        {
            ProjectReads++;
        }

        return targetMethod?.Invoke(_inner, args);
    }
}
