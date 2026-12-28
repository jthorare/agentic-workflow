using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.PhonePush;

/// <summary>A paired device takes its address back (DELETE /app/push on the remote port): no more notifications for the caller.</summary>
internal sealed record ClearPushAddressRequest : ICommand<PushAddressResponse>;
