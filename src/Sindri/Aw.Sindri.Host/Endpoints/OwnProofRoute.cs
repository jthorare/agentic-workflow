namespace Aw.Sindri.Host.Endpoints;

/// <summary>A route whose service checks the launch's proof itself, so it is reached with a launch that is no longer open.</summary>
internal sealed class OwnProofRoute
{
    internal static OwnProofRoute Instance { get; } = new();
}
