using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Sindri.Features.CodeIndexReads;

/// <summary>Callers of files from outside them. Red stub: the real service lands in the next commit.</summary>
internal sealed class GetCodeFileCallersService : IService<GetCodeFileCallersRequest, CodeFileCallersView>
{
    public ValueTask<Result<CodeFileCallersView>> Handle(GetCodeFileCallersRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
}
