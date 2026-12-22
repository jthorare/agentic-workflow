using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.FocusRexSession;

/// <summary>The id of the block or live session: checked strictly before reaching the Rex CLI.</summary>
internal sealed class FocusRexSessionValidator : IValidator<FocusRexSessionRequest>
{
    public Result<Unit> Validate(FocusRexSessionRequest value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Block is { Length: > 0 } block)
        {
            return RexBlockId.IsValid(block)
                ? Unit.Value
                : SindriErrors.InvalidInput.With("the Rex block id is 1 to 128 of letters, digits, '_', '.', ':' and '-', starting with a letter or digit, with no '..' (fix: copy it from the card's Rex link)");
        }

        if (value.Session is { Length: > 0 } session)
        {
            return TryParseSession(session, out _)
                ? Unit.Value
                : SindriErrors.InvalidInput.With("the session reference is not valid (fix: pass a live session id or provider/id)");
        }

        return SindriErrors.InvalidInput.With("the Rex block id is 1 to 128 of letters, digits, '_', '.', ':' and '-', starting with a letter or digit, with no '..' (fix: copy it from the card's Rex link)");
    }

    internal static bool TryParseSession(string raw, out SessionRef session)
    {
        session = default;
        if (string.IsNullOrWhiteSpace(raw) || raw.Length > 200 || raw.Contains("..", StringComparison.Ordinal))
        {
            return false;
        }

        var slash = raw.IndexOf('/', StringComparison.Ordinal);
        return slash < 0 ? TryParseBareSession(raw, out session) : TryParseQualifiedSession(raw, slash, out session);
    }

    private static bool TryParseBareSession(string raw, out SessionRef session)
    {
        session = default;
        if (!RexBlockId.IsValid(raw) || !SessionId.TryFrom(raw, out var own))
        {
            return false;
        }

        session = new SessionRef(AgentId.From("claude-code"), own);
        return true;
    }

    private static bool TryParseQualifiedSession(string raw, int slash, out SessionRef session)
    {
        session = default;
        if (slash == 0 || slash == raw.Length - 1)
        {
            return false;
        }

        var idText = raw[(slash + 1)..];
        if (!RexBlockId.IsValid(idText) || !AgentId.TryFrom(raw[..slash], out var agent) || !SessionId.TryFrom(idText, out var sid))
        {
            return false;
        }

        session = new SessionRef(agent, sid);
        return true;
    }
}
