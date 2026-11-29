using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Meta.Core;

namespace Aw.Meta.Features.ProblemSync;

/// <summary>Accepts a session id the retry guard could have written a state file for: ^[A-Za-z0-9][A-Za-z0-9._-]{0,127}$.</summary>
internal sealed class SyncProblemsValidator : IValidator<SyncProblemsRequest>
{
    private const int MaxLength = 128;

    public Result<Unit> Validate(SyncProblemsRequest value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return IsSessionId(value.Session) ? Unit.Value : MetaErrors.Invalid.With("the session must be 1 to 128 letters, digits, dots, dashes or underscores, starting with a letter or digit");
    }

    private static bool IsSessionId(string session) =>
        session.Length is > 0 and <= MaxLength
        && char.IsAsciiLetterOrDigit(session[0])
        && session.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');
}
