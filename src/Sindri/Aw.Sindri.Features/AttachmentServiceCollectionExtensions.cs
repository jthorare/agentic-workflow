using Aw.Kernel.Services;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.KeepAttachment;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers the attachment slice (issue 6083).</summary>
internal static class AttachmentServiceCollectionExtensions
{
    /// <summary>Adds the slice.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddKeepAttachment(this IServiceCollection services) =>
        services
            .AddScoped<IValidator<KeepAttachmentRequest>, AcceptAllValidator<KeepAttachmentRequest>>()
            .AddCommand<KeepAttachmentRequest, KeepAttachmentResponse, KeepAttachmentService>();
}
