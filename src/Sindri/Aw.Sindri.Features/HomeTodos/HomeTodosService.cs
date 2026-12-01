using Aw.Kernel;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeWrites;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.HomeTodos;

/// <summary>
/// The 'home-todos' collector (home spec §3.2 'todo-due', E1): each minute it raises a Home row for every open todo due today or earlier in the box's zone,
/// and clears the row once the todo is checked off, removed, or due later.
/// </summary>
/// <param name="todos">The 'todo' view.</param>
/// <param name="view">The Home rows this collector raised before.</param>
/// <param name="writer">Appends the pass's events.</param>
/// <param name="clock">The read time and the box's zone.</param>
internal sealed class HomeTodosService(IViewReader todos, IHomeViewReader view, HomeRowWriter writer, TimeProvider clock) : IScheduledService
{
    private readonly object[] _ports = [todos, view, writer, clock];   // why: red stub, the pass that reads them lands in the next commit

    /// <summary>What the service does, as GET /sindri/services says it.</summary>
    public const string Description = "Puts each open todo that is due today or overdue on Home, and takes it off once it is checked off or moved.";

    internal static ServiceName ServiceId { get; } = ServiceName.From(HomeTodoRows.SourceName);

    /// <summary>Runs without a profile entry, every minute.</summary>
    internal static BuiltInService BuiltIn { get; } = new(ServiceId, new Cadence(TimeSpan.FromMinutes(1)), Description);

    public ServiceName Identity() => ServiceId;

    public ValueTask<Result<ScheduledResult>> Run(ScheduledRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        _ = _ports;
        return ValueTask.FromResult<Result<ScheduledResult>>(ScheduledResult.Quiet);   // why: red stub, the pass lands in the next commit
    }
}
