using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Words;

/// <summary>A call that didn't get to the computer, as every page gets it: in words, with the computer's name and no address (issue 6226).</summary>
[Trait("Lane", "unit")]
public sealed class AwayWordsTests : IDisposable
{
    private readonly CannedSindri _sindri = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly HttpClient _http;

    public AwayWordsTests()
    {
        _http = new HttpClient(_sindri);
    }

    public void Dispose()
    {
        _http.Dispose();
        _sindri.Dispose();
    }

    [Theory]
    [InlineData("studio-mac", "studio-mac can't be reached right now.")]
    [InlineData(null, "Your computer can't be reached right now.")]
    public async Task Nothing_answering_is_said_without_the_address(string? name, string words)
    {
        var read = await Client(name).Status(RemoteSindri.Address(5000), TestContext.Current.CancellationToken);

        Assert.Equal((SindriUiErrors.Unreachable.Code, words), (read.Error.Code, read.Error.Message));
    }

    [Fact]
    public async Task A_call_that_passed_its_deadline_is_said_the_same_way()
    {
        _ = _sindri.Hold("GET /sindri/status");
        var asked = Client("studio-mac").Status(RemoteSindri.Address(5000), TestContext.Current.CancellationToken);

        _clock.Advance(TimeSpan.FromSeconds(120));

        Assert.Equal("studio-mac can't be reached right now.", (await asked).Error.Message);
    }

    [Fact]
    public async Task What_Sindri_itself_refused_stays_in_its_own_words()
    {
        _sindri.On("GET /sindri/status", """{"title":"SND-API-010","detail":"That card changed. Read it again."}""", System.Net.HttpStatusCode.Conflict);

        var read = await Client("studio-mac").Status(RemoteSindri.Address(5000), TestContext.Current.CancellationToken);

        Assert.Equal(("SND-API-010", "That card changed. Read it again."), (read.Error.Code, read.Error.Message));
    }

    private SindriApiClient Client(string? name) =>
        RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, _clock, name is null ? null : () => name);
}
