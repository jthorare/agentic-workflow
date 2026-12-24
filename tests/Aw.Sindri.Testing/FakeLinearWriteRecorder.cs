using System.Diagnostics.CodeAnalysis;
using Aw.Kernel;
using Aw.Sindri.Features.LinearIssues;

namespace Aw.Sindri.Testing;

/// <summary>The in-memory <see cref="ILinearWriteRecorder"/>: keeps each recorded write, and can fail the next one.</summary>
[SuppressMessage("Design", "MA0182:Avoid unused internal types", Justification = "Internal because ILinearWriteRecorder is; Aw.Sindri.Tests uses it through InternalsVisibleTo, which MA0182 can't see.")]
internal sealed class FakeLinearWriteRecorder : ILinearWriteRecorder
{
    private readonly List<(string Type, string Team, string? Issue, string? ClientId, string? Fields)> _recorded = [];

    private readonly List<LinearProjectWrite> _projects = [];

    private readonly List<bool> _cancellable = [];

    private readonly List<bool> _issueCancellable = [];

    /// <summary>Gets the project writes recorded, in order.</summary>
    public IReadOnlyList<LinearProjectWrite> Projects => _projects;

    /// <summary>Gets the writes recorded, in order.</summary>
    public IReadOnlyList<(string Type, string Team, string? Issue, string? ClientId, string? Fields)> Recorded => _recorded;

    /// <summary>Gets whether a caller that hangs up could have cancelled each project record, in order (the failed ones too).</summary>
    public IReadOnlyList<bool> ProjectsCancellable => _cancellable;

    /// <summary>Gets whether a caller that hangs up could have cancelled each issue record, in order (the failed ones too).</summary>
    public IReadOnlyList<bool> Cancellable => _issueCancellable;

    /// <summary>Gets or sets the error the next records answer with; null records them.</summary>
    public Error? Failing { get; set; }

    /// <inheritdoc/>
    public ValueTask<Error?> Record(LinearWrite write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);
        _issueCancellable.Add(cancellationToken.CanBeCanceled);
        if (Failing is null)
        {
            _recorded.Add((write.Type, write.Team, write.Issue, write.ClientId, write.Fields));
        }

        return ValueTask.FromResult(Failing);
    }

    /// <inheritdoc/>
    public ValueTask<Error?> RecordProject(LinearProjectWrite write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);
        _cancellable.Add(cancellationToken.CanBeCanceled);
        if (Failing is null)
        {
            _projects.Add(write);
        }

        return ValueTask.FromResult(Failing);
    }
}
