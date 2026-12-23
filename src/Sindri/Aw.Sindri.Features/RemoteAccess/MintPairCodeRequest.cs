using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>The owner mints a pair code (POST /sindri/remote/pair-codes, 'sindri remote pair'). It pairs one device, within 5 minutes; a new code retires the last.</summary>
internal sealed record MintPairCodeRequest : ICommand<MintPairCodeResponse>;
