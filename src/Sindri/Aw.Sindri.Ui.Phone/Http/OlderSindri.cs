using Aw.Kernel;

namespace Aw.Sindri.Ui.Phone.Http;

/// <summary>Tells a Sindri that is older than this app.</summary>
internal static class OlderSindri
{
    /// <summary>
    /// Whether the computer's Sindri refused the route itself. It refuses a paired phone every route it doesn't list, also one it doesn't have yet, and
    /// nothing else in the answer tells the two apart. Ask only about routes that today's Sindri lists for a phone.
    /// </summary>
    /// <param name="error">The refusal.</param>
    /// <returns>True for that refusal.</returns>
    internal static bool LacksRoute(this Error error) => string.Equals(error.Code, "SND-AUTH-002", StringComparison.Ordinal);
}
