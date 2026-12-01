namespace Aw.Sindri.Core.Notes;

/// <summary>The "Open tasks from earlier days" block at the top of today's page (notes page spec §4.2).</summary>
public static class NoteOpenTasks
{
    /// <summary>Collects the tasks still open across earlier daily notes.</summary>
    /// <param name="earlier">The text of each earlier daily note, by day.</param>
    /// <returns>Newest day first, lines in file order; a task done on a later day or listed again on a later day shows once.</returns>
    public static IReadOnlyList<NoteOpenTask> Carry(IReadOnlyDictionary<DateOnly, string> earlier) =>
        throw new NotSupportedException();
}
