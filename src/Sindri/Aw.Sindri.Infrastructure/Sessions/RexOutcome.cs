namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>What became of one request on the control socket.</summary>
internal enum RexOutcome
{
    /// <summary>Rex did nothing: it answered with an error, or the request was never sent. Asking again another way is safe.</summary>
    Refused = 0,

    /// <summary>Rex did it.</summary>
    Answered = 1,

    /// <summary>The request went out and no answer came. Rex may have done it, so typed text must not be sent again.</summary>
    Lost = 2,
}
