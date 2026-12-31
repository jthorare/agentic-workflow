namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>One reason a pull request is not ready, with who acts and what they do.</summary>
/// <param name="Code">A reason code matching [A-Z-]+ (THREADS-UNRESOLVED, BOT-VERDICT-MISSING ...).</param>
/// <param name="Owner">Who acts next: author, reviewer, owner, forge or a lane.</param>
/// <param name="NextAction">What they do, in a few words.</param>
/// <param name="Detail">What was seen, plain; never forge text.</param>
public sealed record ReadinessHold(string Code, string Owner, string NextAction, string Detail)
{
    /// <inheritdoc />
    public override string ToString() => "ReadinessHold(hidden)";
}
