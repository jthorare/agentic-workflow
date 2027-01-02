using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>Until a skill can report an output, a card has none.</summary>
[AwService(AwServiceLifetime.Singleton, typeof(ICardSkillOutputs))]
internal sealed class NoSkillOutputs : ICardSkillOutputs
{
    public ValueTask<Result<string?>> Find(BoardCardId card, string output, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success<string?>(value: null));
}
