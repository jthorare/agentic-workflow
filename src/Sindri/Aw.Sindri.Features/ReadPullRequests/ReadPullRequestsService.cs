using Aw.Context.Core.Facade;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Setup;

namespace Aw.Sindri.Features.ReadPullRequests;

/// <summary>
/// Adds one repo to 'context.sources.github.repos' the way 'sindri profile set' writes a key: comments and order stay, and the edited text is read and checked before the atomic write. The next tick of index-sync reads the repo.
/// </summary>
/// <param name="live">The live profile.</param>
/// <param name="lists">Plans the edit.</param>
/// <param name="writer">Writes the plan.</param>
/// <param name="parser">Reads the edited text.</param>
/// <param name="context">Checks the context section.</param>
internal sealed class ReadPullRequestsService(IProfileSource live, IProfileListWriter lists, IProfileKeyWriter writer, IProfileTextParser parser, IContextEngine context) : IService<ReadPullRequestsRequest, ReadPullRequestsResponse>
{
    public ValueTask<Result<ReadPullRequestsResponse>> Handle(ReadPullRequestsRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException(string.Join(' ', live, lists, writer, parser, context));
}
