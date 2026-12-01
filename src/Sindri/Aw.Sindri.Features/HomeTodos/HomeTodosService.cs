using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeWrites;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Todos;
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
    private static readonly HashSet<HomeKind> _kinds = [HomeKind.TodoDue];

    /// <summary>What the service does, as GET /sindri/services says it.</summary>
    public const string Description = "Puts each open todo that is due today or overdue on Home, and takes it off once it is checked off or moved.";

    internal static ServiceName ServiceId { get; } = ServiceName.From(HomeTodoRows.SourceName);

    /// <summary>Runs without a profile entry, every minute.</summary>
    internal static BuiltInService BuiltIn { get; } = new(ServiceId, new Cadence(TimeSpan.FromMinutes(1)), Description);

    public ServiceName Identity() => ServiceId;

    public async ValueTask<Result<ScheduledResult>> Run(ScheduledRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        var rows = await todos.List<TodoRow>(ViewNames.Todo, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        var held = await HomeHeldRows.Of(view, HomeTodoRows.SourceName, _kinds, cancellationToken).ConfigureAwait(false);
        if (held.IsError)
        {
            return held.Error;
        }

        var now = clock.GetUtcNow();
        var zone = clock.LocalTimeZone;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var wanted = rows.Value.Where(r => r is { DoneAt: null, Removed: false, Due: { } due } && due <= today).Select(r => HomeTodoRows.Due(r, now, zone)).ToList();
        var plan = HomeReconcile.Plan(wanted, held.Value);
        if (plan.IsEmpty)
        {
            return ScheduledResult.Quiet;
        }

        var written = await writer.Write(plan, run, cancellationToken).ConfigureAwait(false);
        return written.IsError
            ? written.Error
            : new ScheduledResult(Idle: false, string.Create(CultureInfo.InvariantCulture, $"ok: {plan.Raised.Count} due todo(s) raised, {plan.Cleared.Count} cleared"));
    }
}
