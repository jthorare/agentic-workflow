using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.WakeCardAgent;

/// <summary>Who sends a wake, as the server sees the caller. The request's 'source' never changes it.</summary>
/// <param name="Caller">The caller.</param>
/// <param name="Person">True for the owner at this computer and for the paired phone.</param>
internal sealed record WakeSpeaker(CallerContext Caller, bool Person)
{
    private const string Owner = "owner";
    private const string Phone = "phone";

    /// <summary>The source the queue keeps: a person is 'owner' or 'phone' by the way the call came in, everybody else is what the request says.</summary>
    internal string Source(string asked) => Person && IsPersonWord(asked) ? (Caller.Class == CallerClass.RemoteHuman ? Phone : Owner) : asked;

    internal static bool IsPersonWord(string source) => string.Equals(source, Owner, StringComparison.Ordinal) || string.Equals(source, Phone, StringComparison.Ordinal);
<<<<<<< HEAD

    internal static bool IsPerson(CallerContext caller) =>
        caller is { Class: CallerClass.Human, IsMate: false } or { Class: CallerClass.RemoteHuman, RemoteDevice: not null };
=======
>>>>>>> origin/main
}
