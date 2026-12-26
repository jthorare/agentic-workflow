using Aw.Kernel.Testing;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Host;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Server;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.KeepAttachment;

/// <summary>Issue 6083: the route takes the body the app sends, which leaves the card out.</summary>
[Lane(TestLane.Integration)]
public sealed class KeepAttachmentRouteTests : IDisposable
{
    private readonly TempHome _home = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _home.Dispose();

    [Fact]
    public async Task The_body_the_app_sends_keeps_the_file_and_an_empty_one_is_refused()
    {
        await using var app = LoopbackBinding.Build([], n => n switch { "AW_SINDRI_HOME" => _home.Path, _ => null }, TimeProvider.System, NoTemporal.Use);
        _ = Pipeline.Configure(app);
        app.Services.GetRequiredService<HeldHumanToken>().Hold(new HumanToken("token-of-this-start"));
        await app.StartAsync(Token);
        await BuiltViews.Wait(app.Services, Token);
        using var http = new HttpClient { BaseAddress = new Uri(app.Urls.First()), Timeout = TimeSpan.FromSeconds(10) };

        // the app's own bytes: TerminalAttachTests holds the app to this file
        using var kept = await Post(http, app, await File.ReadAllTextAsync(Fixture(), Token));
        using var empty = await Post(http, app, """{"session":"claude-code/hand-1"}""");
        var answer = await kept.Content.ReadAsStringAsync(Token);

        Assert.True(kept.IsSuccessStatusCode, answer);
        Assert.Contains("\"path\":", answer, StringComparison.Ordinal);
        Assert.Contains("A file is 1 byte to 20 MB", await empty.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
        await app.StopAsync(Token);
    }

    private static async Task<HttpResponseMessage> Post(HttpClient http, Microsoft.AspNetCore.Builder.WebApplication app, string json)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/sindri/attachments").AsHuman(app);
        request.Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        return await http.SendAsync(request, Token);
    }

    private static string Fixture()
    {
        var folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "AgenticWorkflow.slnx")))
        {
            folder = Path.GetDirectoryName(folder) ?? throw new InvalidOperationException("no AgenticWorkflow.slnx above the test binaries");
        }

        return Path.Combine(folder, "tests", "fixtures", "attachments", "app-request.json");
    }

}
