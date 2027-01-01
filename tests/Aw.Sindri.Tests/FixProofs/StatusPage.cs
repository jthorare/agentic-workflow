using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Tests.FixProofs;

/// <summary>An app on this computer that answers every address with one page and one status.</summary>
internal sealed class StatusPage : IAsyncDisposable
{
    private readonly WebApplication _app;

    private StatusPage(WebApplication app)
    {
        _app = app;
    }

    /// <summary>Where it answers.</summary>
    internal Uri Address => new(_app.Urls.Single());

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    /// <summary>Starts it on a free port.</summary>
    /// <param name="status">The status of every answer.</param>
    /// <param name="html">The page.</param>
    /// <returns>The running app.</returns>
    internal static async Task<StatusPage> Start(int status, string html)
    {
        var builder = WebApplication.CreateSlimBuilder();
        _ = builder.Logging.ClearProviders();
        _ = builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        app.Run(async context =>
        {
            context.Response.StatusCode = status;
            context.Response.ContentType = "text/html";
            await context.Response.WriteAsync(html, context.RequestAborted);
        });
        await app.StartAsync(TestContext.Current.CancellationToken);
        return new StatusPage(app);
    }
}
