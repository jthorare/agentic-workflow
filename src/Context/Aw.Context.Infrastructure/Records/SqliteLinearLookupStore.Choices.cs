using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;

namespace Aw.Context.Infrastructure.Records;

/// <content>The projects, the initiatives and each part's state (issue 5257).</content>
internal sealed partial class SqliteLinearLookupStore
{
    public ValueTask<Result<Unit>> KeepTeams(IReadOnlyList<ExternalId> teams, DateTimeOffset at, CancellationToken cancellationToken) =>
        throw new NotSupportedException("The filter choices aren't stored yet (issue 5257).");

    public ValueTask<Result<Unit>> ReplaceProjects(IReadOnlyList<LinearLookupProject> projects, DateTimeOffset at, CancellationToken cancellationToken) =>
        throw new NotSupportedException("The filter choices aren't stored yet (issue 5257).");

    public ValueTask<Result<Unit>> ReplaceInitiatives(IReadOnlyList<LinearLookupInitiative> initiatives, DateTimeOffset at, CancellationToken cancellationToken) =>
        throw new NotSupportedException("The filter choices aren't stored yet (issue 5257).");

    public ValueTask<Result<Unit>> KeepFailure(LinearLookupPart part, string code, CancellationToken cancellationToken) =>
        throw new NotSupportedException("The filter choices aren't stored yet (issue 5257).");

    public ValueTask<Result<LinearFilterChoices>> Choices(CancellationToken cancellationToken) =>
        throw new NotSupportedException("The filter choices aren't stored yet (issue 5257).");
}
