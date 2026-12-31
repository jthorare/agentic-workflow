using Aw.Judge.Core.Ports;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Judge.Infrastructure.Imaging;

/// <summary>Registers Judge's SkiaSharp image scaler behind <see cref="IImageScaler"/>.</summary>
public static class JudgeImagingServiceCollectionExtensions
{
    /// <summary>Adds the SkiaSharp <see cref="IImageScaler"/> adapter used by the judge binary to resize screenshots for Jev.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddJudgeImaging(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddSingleton<IImageScaler>(new SkiaImageScaler());
    }
}
