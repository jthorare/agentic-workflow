using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The 'print' viewer (API P10a, unit U6): nothing opens; the attach command travels on 'launch.started' and the app or 'sindri open' prints it.</summary>
/// <param name="source">'file' when launcher.json names it, 'detected' when the launcher fell back to it.</param>
/// <param name="note">Why the file's kind prints here, for a kind Sindri reads and has no viewer for ('rex'); the probe's detail.</param>
internal sealed class PrintViewer(string source = "file", string? note = null) : ITerminalViewer
{
    /// <summary>The probe detail for 'viewer.kind: rex' (#4698): Sindri has no Rex viewer, and says what it does in its place.</summary>
    internal const string RexNote = "viewer.kind rex is aw-meta-launch's viewer: Sindri opens no Rex block and prints the attach command";


    /// <inheritdoc/>
    public string Kind => "print";

    /// <inheritdoc/>
    public ValueTask<ViewerOutcome> Open(ViewerRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ValueTask.FromResult(ViewerOutcome.Skipped);
    }

    /// <inheritdoc/>
    public ValueTask<TerminalFacts> Probe(CancellationToken cancellationToken) =>
        ValueTask.FromResult(new TerminalFacts(Kind, "Print", Present: true, source, ConfigPath: null, Problem: null, note is null ? null : new TerminalDetail(Line: null, note)));
}
