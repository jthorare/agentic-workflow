using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.LinearConnection;

/// <summary>Removes the Linear write key's pointer from the live profile. A person or an agent session.</summary>
internal sealed record RemoveLinearWriteKeyRequest : ICommand<RemoveLinearWriteKeyResponse>;
