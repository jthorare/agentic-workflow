using System.Diagnostics;
using System.Reflection;

namespace Aw.Architecture.Tests.Rules;

/// <summary>
/// A type that carries Temporal's [Workflow] attribute runs on the workflow's own deterministic scheduler, so neither it nor anything it calls in its assembly runs on the thread pool, reads the
/// wall clock or generates a random value (issue 2432). Graphs and Scheduling are also checked before any workflow calls them. <see cref="WorkflowWalk"/> follows the calls method by method, so an
/// activity on the same type as a helper is left alone. A type only a delegate or the Temporal SDK calls carries [WorkflowSchedulerCode]. Read from the IL.
/// </summary>
public static class WorkflowSchedulerRules
{
    /// <summary>Workflow code calls a scheduler-escaping API.</summary>
    public const string Id = "ARCH-WF-001";

    private const string Sleep = "use await Workflow.DelayAsync(delay)";
    private const string Utc = "use Workflow.UtcNow";
    private const string WorkflowAttribute = "Temporalio.Workflows.WorkflowAttribute";

    private const string Marker = "WorkflowSchedulerCodeAttribute";
    private const string Capture = "use ConfigureAwait(true) or ConfigureAwaitOptions.ContinueOnCapturedContext, as a constant (CA2007 wants an explicit one): anything else may resume the continuation on the thread pool, outside the workflow scheduler";

    private static readonly Func<MethodBase, bool> _timeSpanFirst = static m => FirstParameterIs(m, typeof(TimeSpan));
    private static readonly Func<MethodBase, bool> _intFirst = static m => FirstParameterIs(m, typeof(int));
    private static readonly IReadOnlyList<Entry> _banned = Entries();

    /// <summary>The types that carry Temporal's [Workflow] attribute.</summary>
    /// <param name="types">Every type of the assemblies in scope.</param>
    /// <returns>The workflow types.</returns>
    public static IEnumerable<Type> WorkflowTypes(IEnumerable<Type> types)
    {
        ArgumentNullException.ThrowIfNull(types);
        return types.Where(static t => t.GetCustomAttributesData().Any(static a => string.Equals(a.AttributeType.FullName, WorkflowAttribute, StringComparison.Ordinal)));
    }

    /// <summary>Checks the workflow types and everything they reach in their assembly.</summary>
    /// <param name="types">Every type of the assemblies in scope.</param>
    /// <returns>One violation per member and banned call, with the shortest path to it.</returns>
    public static IEnumerable<Violation> Check(IEnumerable<Type> types)
    {
        var walk = Walk(types);
        return walk.Calls
            .Select(static c => (c.Caller, Ban: Find(c)))
            .Where(static x => x.Ban is not null)
            .DistinctBy(static x => (MemberNames.Of(x.Caller), x.Ban!.Value.Api))
            .Select(x => new Violation(Id, $"{walk.PathTo(x.Caller)} -> {x.Ban!.Value.Api}", x.Ban.Value.Fix));
    }

    /// <summary>The top-level types with a method that runs on a workflow's scheduler.</summary>
    /// <param name="types">Every type of the assemblies in scope.</param>
    /// <returns>The types.</returns>
    public static IReadOnlySet<Type> ReachedTypes(IEnumerable<Type> types) => Walk(types).Reached.Select(static m => Outermost(m.DeclaringType!)).ToHashSet();

    private static WorkflowWalk Walk(IEnumerable<Type> types)
    {
        ArgumentNullException.ThrowIfNull(types);
        var all = types.ToList();
        var marked = all.Where(static t => t.GetCustomAttributesData().Any(static a => string.Equals(a.AttributeType.Name, Marker, StringComparison.Ordinal)));
        return new WorkflowWalk([.. WorkflowTypes(all)], [.. marked], [.. all.Where(InSchedulerNamespace)]);
    }

    private static bool InSchedulerNamespace(Type type)
    {
        const string graphs = EngineBoundaryRules.AllowedNamespace + ".Graphs";
        const string scheduling = EngineBoundaryRules.AllowedNamespace + ".Scheduling";
        return string.Equals(type.Namespace, graphs, StringComparison.Ordinal)
            || string.Equals(type.Namespace, scheduling, StringComparison.Ordinal)
            || type.Namespace?.StartsWith(graphs + ".", StringComparison.Ordinal) == true
            || type.Namespace?.StartsWith(scheduling + ".", StringComparison.Ordinal) == true;
    }

    private static Type Outermost(Type type) => type.DeclaringType is { } owner ? Outermost(owner) : type;

    private static (string Api, string Fix)? Find(IlCall call)
    {
        if (call.ConfiguresAwait)
        {
            return ConfigureAwait(call) is { } api ? (api, Capture) : null;
        }

        var entry = _banned.FirstOrDefault(e => e.Declaring == call.DeclaringType
            && (e.Member is null || string.Equals(e.Member, call.Callee.Name, StringComparison.Ordinal))
            && (e.When is null || e.When(call.Callee)));
        return entry is null ? null : (entry.Api, entry.Fix);
    }

    // What is wrong with a ConfigureAwait, or null when it certainly comes back to the workflow's scheduler.
    private static string? ConfigureAwait(IlCall call)
    {
        if (call.TakesOptions ? call.CapturesContextOption : call.ConstantTrueArgument)
        {
            return null;
        }

        if (call.LastConstant is null)
        {
            return "ConfigureAwait(variable)";
        }

        return call.TakesOptions ? "ConfigureAwait without ContinueOnCapturedContext" : "ConfigureAwait(false)";
    }

    private static bool FirstParameterIs(MethodBase method, Type type) =>
        method.GetParameters() is [{ } first, ..] && first.ParameterType == type;

    private static List<Entry> Entries() => [.. Cancellation(), .. Tasks(), .. Clocks(), .. Others()];

    private static Entry[] Cancellation()
    {
        const string cancel = "call Cancel() instead: CancelAsync runs the callbacks on the thread pool, outside the workflow scheduler (MA0042 is suppressed for it, see .agents/rules/csharp-types-errors.md)";
        const string timer = "cancel after a Workflow timer: await Workflow.DelayAsync(delay), then call Cancel(); the token source's own timer fires on the thread pool";
        return
        [
            new(typeof(CancellationTokenSource), "CancelAsync", "CancellationTokenSource.CancelAsync", cancel),
            new(typeof(CancellationTokenSource), "CancelAfter", "CancellationTokenSource.CancelAfter", timer),
            new(typeof(CancellationTokenSource), ".ctor", "CancellationTokenSource(TimeSpan)", timer, _timeSpanFirst),
            new(typeof(CancellationTokenSource), ".ctor", "CancellationTokenSource(int)", timer, _intFirst),
        ];
    }

    private static Entry[] Tasks()
    {
        const string task = "run it with Workflow.RunTaskAsync, or as an activity when it does real work";
        const string wait = "use Workflow.WaitConditionAsync(condition, timeout), or Workflow.WhenAnyAsync(task, Workflow.DelayAsync(timeout))";
        return
        [
            new(typeof(Task), "Run", "Task.Run", task),
            new(typeof(Task), "Delay", "Task.Delay", Sleep),
            new(typeof(Task), "WhenAny", "Task.WhenAny", "use Workflow.WhenAnyAsync(...)"),
            new(typeof(Task), "WhenAll", "Task.WhenAll", "use Workflow.WhenAllAsync(...)"),
            new(typeof(Task), "Yield", "Task.Yield", "drop it and await a Workflow.* call (for example Workflow.DelayAsync) where the workflow has to wait"),
            new(typeof(TaskFactory), "StartNew", "Task.Factory.StartNew", task),
            new(typeof(TaskFactory<>), "StartNew", "Task.Factory.StartNew", task),
            new(typeof(Task), "WaitAsync", "Task.WaitAsync(TimeSpan)", wait, _timeSpanFirst),
            new(typeof(Task<>), "WaitAsync", "Task.WaitAsync(TimeSpan)", wait, _timeSpanFirst),
        ];
    }

    private static Entry[] Clocks() =>
    [
        new(typeof(DateTime), "get_Now", "DateTime.Now", Utc),
        new(typeof(DateTime), "get_UtcNow", "DateTime.UtcNow", Utc),
        new(typeof(DateTime), "get_Today", "DateTime.Today", Utc + ".Date"),
        new(typeof(DateTimeOffset), "get_Now", "DateTimeOffset.Now", Utc),
        new(typeof(DateTimeOffset), "get_UtcNow", "DateTimeOffset.UtcNow", Utc),
        new(typeof(Stopwatch), Member: null, Api: "Stopwatch", Fix: "measure with the difference of two Workflow.UtcNow reads"),
        new(typeof(TimeProvider), "get_System", "TimeProvider.System", "use Workflow.UtcNow to read the time and Workflow.DelayAsync to wait"),
        new(typeof(Environment), "get_TickCount", "Environment.TickCount", Utc),
        new(typeof(Environment), "get_TickCount64", "Environment.TickCount", Utc),
    ];

    private static Entry[] Others()
    {
        const string activity = "do I/O in an activity so replay uses its recorded result";
        const string parallel = "start each piece with Workflow.RunTaskAsync and join them with Workflow.WhenAllAsync";
        return
        [
            new(typeof(File), Member: null, Api: "File", Fix: activity),
            new(typeof(Process), "Start", "Process.Start", activity),
            new(typeof(Environment), "GetEnvironmentVariable", "Environment.GetEnvironmentVariable", activity),
            new(typeof(Guid), "NewGuid", "Guid.NewGuid", "use Workflow.NewGuid()"),
            new(typeof(Random), ".ctor", "new Random", "use Workflow.Random"),
            new(typeof(Random), "get_Shared", "Random.Shared", "use Workflow.Random"),
            new(typeof(Thread), "Sleep", "Thread.Sleep", Sleep),
            new(typeof(Parallel), "For", "Parallel.For", parallel),
            new(typeof(Parallel), "ForEach", "Parallel.ForEach", parallel),
            new(typeof(Parallel), "ForAsync", "Parallel.ForAsync", parallel),
            new(typeof(Parallel), "ForEachAsync", "Parallel.ForEachAsync", parallel),
            new(typeof(Parallel), "Invoke", "Parallel.Invoke", parallel),
            new(typeof(Timer), ".ctor", "System.Threading.Timer", "loop on await Workflow.DelayAsync(period)"),
        ];
    }

    private sealed record Entry(Type Declaring, string? Member, string Api, string Fix, Func<MethodBase, bool>? When = null);
}
