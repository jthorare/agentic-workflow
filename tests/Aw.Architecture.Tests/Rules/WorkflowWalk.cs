using System.Reflection;
using System.Runtime.CompilerServices;

namespace Aw.Architecture.Tests.Rules;

/// <summary>
/// Every method that runs on a workflow's scheduler, found method by method and breadth first, so the path to each one is a shortest one. It starts at the workflows' entry
/// methods, then at what is left of the workflow types and of the types marked [WorkflowSchedulerCode]. From a method it goes to what it calls, to the methods its delegates and
/// expression trees name, to its state machine, to the static constructors it sets off, and from an interface or virtual method to every implementation. It stays in the
/// assembly that holds the starting type. An activity that an expression tree names runs on the worker's side, so it is not followed.
/// </summary>
internal sealed class WorkflowWalk
{
    private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
    private const string Activity = "Temporalio.Activities.ActivityAttribute";

    private static readonly string[] _entries =
        ["WorkflowRunAttribute", "WorkflowInitAttribute", "WorkflowSignalAttribute", "WorkflowQueryAttribute", "WorkflowUpdateAttribute", "WorkflowUpdateValidatorAttribute"];

    private readonly Dictionary<MethodBase, MethodBase?> _callers = [];
    private readonly Dictionary<MethodBase, string> _starts = [];
    private readonly Queue<MethodBase> _next = [];
    private readonly List<IlCall> _calls = [];
    private readonly Dictionary<Assembly, Type[]> _types = [];

    /// <summary>Walks from the workflow types and the marked types.</summary>
    /// <param name="workflows">The types with [Workflow].</param>
    /// <param name="marked">The types with [WorkflowSchedulerCode].</param>
    /// <param name="scheduler">All types in Graphs and Scheduling, including otherwise unreachable helpers.</param>
    public WorkflowWalk(IReadOnlyCollection<Type> workflows, IReadOnlyCollection<Type> marked, IReadOnlyCollection<Type> scheduler)
    {
        var own = workflows.SelectMany(IlScan.Bodies).ToList();
        Walk(own.Where(IsEntry), "[Workflow]");
        Walk(own.Where(static m => !MemberNames.IsGenerated(m)), "[Workflow]");
        Walk(own, "[Workflow]");
        Walk(marked.SelectMany(IlScan.Bodies).OrderBy(MemberNames.IsGenerated), "[WorkflowSchedulerCode]");
        Walk(scheduler.SelectMany(IlScan.Bodies).OrderBy(MemberNames.IsGenerated), "[scheduler namespace]");
    }

    /// <summary>The methods reached.</summary>
    public IReadOnlyCollection<MethodBase> Reached => _callers.Keys;

    /// <summary>Everything the reached methods call or name.</summary>
    public IReadOnlyList<IlCall> Calls => _calls;

    /// <summary>The path from the start to a reached method, as a person wrote it: a closure or a state machine is its method.</summary>
    /// <param name="method">The method.</param>
    /// <returns>For example "[Workflow] GraphWorkflow.RunAsync -> GraphAgentLoop.Run".</returns>
    public string PathTo(MethodBase method)
    {
        var path = new List<string>();
        var start = method;
        for (var at = method; at is not null; at = _callers[at])
        {
            start = at;
            var name = MemberNames.Of(at);
            if (path.Count == 0 || !string.Equals(path[0], name, StringComparison.Ordinal))
            {
                path.Insert(0, name);
            }
        }

        return $"{_starts[start]} {string.Join(" -> ", path)}";
    }

    private void Walk(IEnumerable<MethodBase> starts, string label)
    {
        foreach (var start in starts)
        {
            if (Reach(start, caller: null))
            {
                _starts[start] = label;
            }
        }

        while (_next.TryDequeue(out var method))
        {
            var calls = IlScan.Calls(method);
            _calls.AddRange(calls);
            foreach (var target in Targets(method, calls).Where(t => t.Module.Assembly == method.Module.Assembly))
            {
                _ = Reach(target, method);
            }
        }
    }

    private bool Reach(MethodBase method, MethodBase? caller)
    {
        if (!_callers.TryAdd(method, caller))
        {
            return false;
        }

        _next.Enqueue(method);
        return true;
    }

    private IEnumerable<MethodBase> Targets(MethodBase method, IReadOnlyList<IlCall> calls)
    {
        var machine = method.GetCustomAttribute<StateMachineAttribute>(inherit: false)?.StateMachineType;
        var steps = machine is null ? [] : IlScan.Bodies(machine);
        var called = calls.Where(static c => !(c.InExpression && Has(c.Callee, Activity))).Select(static c => c.Callee)
            .Where(c => c.Module.Assembly == method.Module.Assembly && c.DeclaringType is { IsArray: false }).Select(Definition).SelectMany(c => Implementations(c).Prepend(c));
        var statics = IlScan.StaticFieldOwners(method).Concat(calls.Where(static c => c.Callee.IsStatic || c.Callee.IsConstructor).Select(static c => c.Callee.DeclaringType).OfType<Type>())
            .Append(method.DeclaringType!).Where(t => t.Assembly == method.Module.Assembly).Select(static t => TypeDefinition(t).TypeInitializer).OfType<MethodBase>();
        return steps.Concat(called).Concat(statics);
    }

    private IEnumerable<MethodBase> Implementations(MethodBase method)
    {
        if (method is not MethodInfo { IsVirtual: true, IsFinal: false } called || called.DeclaringType is not { } declaring)
        {
            return [];
        }

        if (!_types.TryGetValue(declaring.Assembly, out var types))
        {
            _types[declaring.Assembly] = types = declaring.Assembly.GetTypes();
        }

        return declaring.IsInterface
            ? types.Where(static t => !t.IsInterface).SelectMany(t => Mapped(t, called))
            : types.SelectMany(static t => t.GetMethods(Declared)).Where(m => m != called && m.IsVirtual && Definition(m.GetBaseDefinition()) == Definition(called.GetBaseDefinition()));
    }

    private static IEnumerable<MethodBase> Mapped(Type type, MethodInfo called) =>
        from implemented in type.GetInterfaces()
        where TypeDefinition(implemented) == called.DeclaringType
        let map = type.GetInterfaceMap(implemented)
        from pair in map.InterfaceMethods.Zip(map.TargetMethods)
        where Definition(pair.First) == called && pair.Second is not null
        select Definition(pair.Second);

    // The method as its type declares it, without type arguments: one key per body.
    private static MethodBase Definition(MethodBase method) => method.Module.ResolveMethod(method.MetadataToken) ?? method;

    private static Type TypeDefinition(Type type) => type.IsGenericType ? type.GetGenericTypeDefinition() : type;

    private static bool IsEntry(MethodBase method) =>
        _entries.Any(e => Has(method, "Temporalio.Workflows." + e) || Properties(method).Any(p => Has(p, "Temporalio.Workflows." + e)));

    // [WorkflowQuery] may sit on a property.
    private static IEnumerable<PropertyInfo> Properties(MethodBase method) =>
        method.IsSpecialName && method.DeclaringType is { } type ? type.GetProperties(Declared).Where(p => p.GetMethod == method) : [];

    private static bool Has(MemberInfo member, string attribute) =>
        member.GetCustomAttributesData().Any(a => string.Equals(a.AttributeType.FullName, attribute, StringComparison.Ordinal));
}
