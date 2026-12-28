using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.SessionPage;

internal sealed class RemoteSessionSource(SindriApiClient api, Func<Uri> address, WallTarget target) : ISessionSource
{
    public Task<Result<SessionRead>> Read(long? after, string? conversation, CancellationToken cancellationToken) => throw new NotSupportedException($"{api}{address}{target}");

    public Task<Result<MateMessagesView>> ReadOlder(long before, string conversation, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<Result<MateMessageResult>> Send(MateMessageBody body, CancellationToken cancellationToken) => throw new NotSupportedException();
}
