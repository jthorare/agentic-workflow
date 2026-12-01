using System.Globalization;
using Aw.Sindri.Core.Notes;

namespace Aw.Sindri.Tests.Notes;

public sealed class NoteOpenTasksTests
{
    private static string Show(IReadOnlyList<NoteOpenTask> tasks) => string.Join('|', tasks.Select(t => t.Day.ToString("MM-dd", CultureInfo.InvariantCulture) + " " + t.Text));

    [Fact, Trait("Lane", "unit")]
    public void Open_tasks_come_newest_day_first_in_file_order()
    {
        var shown = Show(NoteOpenTasks.Carry(new Dictionary<DateOnly, string>
        {
            [new DateOnly(2026, 11, 10)] = "## Today\n- [ ] a\n- [x] b\nnot a task\n",
            [new DateOnly(2026, 11, 11)] = "- [ ] c\n  * [ ] d\n",
        }));

        Assert.True(shown == "11-11 c|11-11 d|11-10 a", $"tasks were '{shown}' (Part of #3035)");
    }

    [Fact, Trait("Lane", "unit")]
    public void A_task_done_on_a_later_day_is_not_carried()
    {
        var shown = Show(NoteOpenTasks.Carry(new Dictionary<DateOnly, string>
        {
            [new DateOnly(2026, 11, 10)] = "- [ ] a\n",
            [new DateOnly(2026, 11, 11)] = "- [x] a\n- [ ] c\n",
        }));

        Assert.True(shown == "11-11 c", $"tasks were '{shown}' (Part of #3035)");
    }

    [Fact, Trait("Lane", "unit")]
    public void A_task_listed_on_several_days_shows_once_at_its_newest_day()
    {
        var shown = Show(NoteOpenTasks.Carry(new Dictionary<DateOnly, string>
        {
            [new DateOnly(2026, 11, 10)] = "- [ ] a\n",
            [new DateOnly(2026, 11, 11)] = "- [ ] a\n",
        }));

        Assert.True(shown == "11-11 a", $"tasks were '{shown}' (Part of #3035)");
    }
}
