using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Todos;

namespace Aw.Sindri.Core.Home;

/// <summary>The 'todo-due' rows (home spec §3.2): one per open todo that is due today or overdue in the box's zone, from the 'home-todos' collector.</summary>
public static class HomeTodoRows
{
    /// <summary>The collector's name, which is each row's source.</summary>
    public const string SourceName = "home-todos";

    /// <summary>The 'due' reason weight (home spec §4.2 defaults).</summary>
    public const int Weight = 3;

    private const string Prefix = "todo:todo-due:";

    /// <summary>The row id of a due todo: 'todo:todo-due:&lt;todo id&gt;'.</summary>
    /// <param name="todo">The todo.</param>
    /// <returns>The row id.</returns>
    public static HomeRowId IdOf(TodoId todo) => HomeRowId.From(Prefix + todo.Value);

    /// <summary>The row for a due todo: the title is its text, the facts are 'due', the todo and its due date, and Since is the start of the due day in <paramref name="zone"/>.</summary>
    /// <param name="todo">The open todo, with a due date.</param>
    /// <param name="readAt">When the collector read the view.</param>
    /// <param name="zone">The box's zone.</param>
    /// <returns>The row to raise, with no edges.</returns>
    public static HomeRaise Due(TodoRow todo, DateTimeOffset readAt, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(todo);
        ArgumentNullException.ThrowIfNull(zone);
        var due = todo.Due ?? throw new ArgumentException("a due row needs a due date", nameof(todo));
        var midnight = due.ToDateTime(TimeOnly.MinValue);
        var since = new DateTimeOffset(midnight, zone.GetUtcOffset(midnight));
        var row = new HomeRow(
            IdOf(todo.Id),
            Version: 1,
            HomeKind.TodoDue,
            HomeGroup.NeedsYou,
            todo.Text,
            [new HomeFact(HomeFactKind.Why, "due"), new HomeFact(HomeFactKind.Ref, todo.Id.Value)],
            WaitsOn: "you",
            since,
            new HomeRank(Blocks: 0, Weight, SinceRank: 0, Position: 0),
            BlocksList: [],
            Links: [new HomeLink("todo", HomeRowId.From("todo:" + todo.Id.Value), Title: null)],
            HomeState.Open,
            SnoozeUntil: null,
            DoneAt: null,
            Actions: ["check-off", "change-due"],
            new HomeSource(SourceName, readAt, Connection: null));
        return new HomeRaise(row, Edges: []);
    }
}
