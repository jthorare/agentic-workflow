namespace Aw.Context.Core.Linear;

/// <summary>
/// How a project write that was sent ended: <see cref="LinearProjectWriteApplied"/> (a create or an edit), <see cref="LinearProjectUpdatePosted"/> (a status update), <see cref="LinearProjectWriteUnknown"/> or <see cref="LinearProjectWriteConflict"/> (an edit that was not sent).
/// A refusal (nothing was sent, or Linear said no) is a Result error with its SND-LINEAR code, not one of these.
/// </summary>
public abstract record LinearProjectWriteOutcome
{
    private protected LinearProjectWriteOutcome()
    {
    }
}
