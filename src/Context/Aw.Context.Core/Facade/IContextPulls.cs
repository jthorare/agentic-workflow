using Aw.Context.Core.Audience;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Kernel;

namespace Aw.Context.Core.Facade;

/// <summary>The stored pull requests (PR review page spec §6.1): the Reviews list reads them from the store, never from GitHub.</summary>
public interface IContextPulls
{
    /// <summary>Every open or draft pull request the GitHub source stored, that <paramref name="audience"/> may read.</summary>
    /// <param name="audience">The caller's audience.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The records in key order, or the store's error.</returns>
    public ValueTask<Result<IReadOnlyList<StoredRecord>>> OpenPulls(AudienceScope audience, CancellationToken cancellationToken);

    /// <summary>
    /// The stored pull requests of <paramref name="keys"/> in the state the GitHub source last stored (open, draft, closed or merged), that <paramref name="audience"/> may read.
    /// The records come without their links. A key with no stored record, a removed record and a record that is not a GitHub pull request are left out, so a missing key means "not known", never "closed".
    /// </summary>
    /// <param name="keys">The record keys ('github:pr/&lt;owner&gt;/&lt;name&gt;/&lt;number&gt;').</param>
    /// <param name="audience">The caller's audience.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The records found, in the order of <paramref name="keys"/>, or the store's error.</returns>
    public ValueTask<Result<IReadOnlyList<StoredRecord>>> StoredPulls(IReadOnlyList<RecordKey> keys, AudienceScope audience, CancellationToken cancellationToken);
}
