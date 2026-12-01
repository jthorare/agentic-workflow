namespace Aw.Sindri.Core.Notes;

/// <summary>One open task carried to today's page.</summary>
/// <param name="day">The day whose note holds the task.</param>
/// <param name="text">The task's text without its checkbox.</param>
public sealed class NoteOpenTask(DateOnly day, string text)
{
    /// <summary>Gets the day whose note holds the task.</summary>
    public DateOnly Day { get; } = day;

    /// <summary>Gets the task's text without its checkbox.</summary>
    public string Text { get; } = text;
}
