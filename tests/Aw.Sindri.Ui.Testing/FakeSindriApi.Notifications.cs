using System.Net;
using Aw.Kernel;
using Aw.Sindri.Contracts;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The banner switch of the fake: the read and the write answer as set; each write is recorded.</summary>
internal sealed partial class FakeSindriApi
{
    private readonly List<bool> _bannerWrites = [];

    /// <summary>GET /sindri/notifications' answer: a bare 404 (an older Sindri) until a test sets one.</summary>
    public RouteAnswer BannersAnswer { get; set; } = new(HttpStatusCode.NotFound, string.Empty);

    /// <summary>The answer of a write.</summary>
    public RouteAnswer BannersWriteAnswer { get; set; } = new(HttpStatusCode.OK, """{"banners":false}""");

    /// <summary>What each write asked for, in order.</summary>
    public IReadOnlyList<bool> BannerWrites { get { lock (_gate) { return [.. _bannerWrites]; } } }

    public Task<Result<BannersView>> Banners(Uri api, CancellationToken cancellationToken) =>
        Task.FromResult(Answer<BannersView>(api, "/sindri/notifications", BannersAnswer));

    public Task<Result<BannersView>> SetBanners(Uri api, bool on, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _bannerWrites.Add(on);
        }

        return Task.FromResult(Answer<BannersView>(api, "/sindri/notifications", BannersWriteAnswer));
    }
}
