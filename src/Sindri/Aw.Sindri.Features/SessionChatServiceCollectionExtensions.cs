using Aw.Kernel.Services;
using Aw.Sindri.Features.Commands;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers the owner's chat with any other agent session (issue 7040).</summary>
internal static class SessionChatServiceCollectionExtensions
{
    /// <summary>Adds reading a session's messages and sending it one.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddSessionChat(this IServiceCollection services) =>
        services
            .AddSingleton<SessionChat.SessionSeats>()
            .AddScoped<IValidator<SessionChat.GetSessionMessagesRequest>, AcceptAllValidator<SessionChat.GetSessionMessagesRequest>>()
            .AddQuery<SessionChat.GetSessionMessagesRequest, SessionChat.GetSessionMessagesResponse, SessionChat.GetSessionMessagesService>()
            // as a message to the Mate: the service sends one at a time itself
            .AddScoped<IValidator<SessionChat.MessageSessionRequest>, AcceptAllValidator<SessionChat.MessageSessionRequest>>()
            .AddUngatedCommand<SessionChat.MessageSessionRequest, SessionChat.MessageSessionResponse, SessionChat.MessageSessionService>();
}
