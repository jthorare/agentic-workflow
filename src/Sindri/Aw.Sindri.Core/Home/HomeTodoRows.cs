using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Todos;

namespace Aw.Sindri.Core.Home;

/// <summary>The 'todo-due' rows (home spec §3.2): one per open todo that is due today or overdue in the box's zone, from the 'home-todos' collector.</summary>
public static class HomeTodoRows
{
    /// <summary>The collector's name, which is each row's source.</summary>
    public const string SourceName = "home-todos";

    private const string Prefix = "todo:todo-due:";

    /// <summary>The row id of a due todo: 'todo:todo-due:&lt;todo id&gt;'.</summary>
    /// <param name="todo">The todo.</param>
    /// <returns>The row id.</returns>
    public static HomeRowId IdOf(TodoId todo) => HomeRowId.From(Prefix + todo.Value);
}
