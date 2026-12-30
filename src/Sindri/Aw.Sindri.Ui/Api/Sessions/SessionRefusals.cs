using Aw.Kernel;

namespace Aw.Sindri.Ui.Api.Sessions;

/// <summary>The refusals of the session list that a client tells apart.</summary>
internal static class SessionRefusals
{
    /// <summary>True right after a restart, before the server has read its list: wait, and keep what shows.</summary>
    /// <param name="error">Why the list was not served.</param>
    /// <returns>True for SND-SESSION-002 with that reason.</returns>
    internal static bool IsNotReadYet(Error error) =>
        string.Equals(error.Code, "SND-SESSION-002", StringComparison.Ordinal) && string.Equals(error.Message, "the agent list is not read yet", StringComparison.Ordinal);
}
