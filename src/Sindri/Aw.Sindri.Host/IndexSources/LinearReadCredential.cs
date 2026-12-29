using Aw.Context.Core.Linear;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Secrets;

namespace Aw.Sindri.Host.IndexSources;

/// <summary>Gives Context's Linear read key Sindri's token order (#2508): the connected Linear connection first, the profile's pointer second, through the one <see cref="IConnectionCredentials"/> the github and slack feeds use.</summary>
/// <param name="credentials">The shared resolver.</param>
/// <param name="remembered">The secret resolver to clear when Linear refuses a key.</param>
internal sealed class LinearReadCredential(IConnectionCredentials credentials, ISecretPointers remembered) : ILinearReadCredential
{
    /// <inheritdoc />
    public string? TokenFor(string? profilePointer) => credentials.TokenFor("linear", profilePointer);

    /// <inheritdoc />
    public void KeyRefused() => remembered.Forget();
}
