using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Profile;
using Results = Aw.Kernel.Results;

namespace Aw.Sindri.Host.Forge;

/// <summary>
/// The owner's forge client (PR review page spec §8.3): the approved profile's 'workflow.forge' adapter and hosts with 'review.credential' as the credential, built once per distinct
/// setting. A GitHub adapter with no 'review.credential' is SND-REVIEW-012: the owner's review never goes out on the babysitter's credential.
/// </summary>
internal sealed class OwnerReviews : IOwnerReviews
{
    private static readonly NoForgePullRequests _none = new();

    private readonly IApprovedProfile _approved;
    private readonly Func<string, string?> _environment;
    private readonly TimeProvider _clock;
    private readonly Lock _gate = new();
    private (string Key, IPullRequests Adapter)? _built;

    internal OwnerReviews(IApprovedProfile approved, Func<string, string?> environment, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(approved);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(clock);
        _approved = approved;
        _environment = environment;
        _clock = clock;
    }

    public ValueTask<Result<string>> Self(CancellationToken cancellationToken) => Call(pulls => pulls.Self(cancellationToken), cancellationToken);

    public ValueTask<Result<PullView>> Get(string link, CancellationToken cancellationToken) => Call(pulls => pulls.Get(link, cancellationToken), cancellationToken);

    public ValueTask<Result<PullReviewOutcome>> SubmitReview(PullReview review, CancellationToken cancellationToken) => Call(pulls => pulls.SubmitReview(review, cancellationToken), cancellationToken);

    private async ValueTask<Result<T>> Call<T>(Func<IPullRequests, ValueTask<Result<T>>> call, CancellationToken cancellationToken)
    {
        var pulls = await Resolve(cancellationToken).ConfigureAwait(false);
        return pulls.IsError ? pulls.Error : await call(pulls.Value).ConfigureAwait(false);
    }

    private async ValueTask<Result<IPullRequests>> Resolve(CancellationToken cancellationToken)
    {
        var latest = await _approved.Latest(cancellationToken).ConfigureAwait(false);
        if (latest.IsError)
        {
            return latest.Error;
        }

        var profile = latest.Value?.Profile;
        if (profile?.Workflow?.Forge is not { Adapter: not null } settings)
        {
            return _none;
        }

        var credential = profile.Review?.Credential;
        return credential is not { Length: > 0 } && string.Equals(settings.Adapter, "github", StringComparison.Ordinal)
            ? SindriErrors.ReviewNoCredential.With("Set review.credential to your own GitHub token to post from Sindri.")
            : Adapter(settings, credential);
    }

    private Result<IPullRequests> Adapter(ForgeSettings settings, string? credential)
    {
        var key = string.Join('\n', settings.Adapter, string.Join(',', settings.Hosts ?? []), credential);
        lock (_gate)
        {
            if (_built is { } built && built.Key == key)
            {
                return Results.Success(built.Adapter);
            }
        }

        var forge = ForgeAdapters.Create(settings with { Credential = credential }, _environment, _clock);
        if (forge.IsError)
        {
            return forge.Error;
        }

        IPullRequests adapter = new ForgePullRequests(forge.Value);
        lock (_gate)
        {
            _built = (key, adapter);
        }

        return Results.Success(adapter);
    }
}
