using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Infrastructure.Reviews.Readiness;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Reviews.Receipts;

/// <summary>The receipt store (issue 5222, position 03): one owner-only JSON-lines file per pull request, append-only, once per receipt digest, newest wins.</summary>
public sealed class FileReviewReceiptsTests : IDisposable
{
    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    private string FileOf(long repo, int number) => Path.Combine(_home.Path, "reviews", "receipts", repo.ToString(System.Globalization.CultureInfo.InvariantCulture), number.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".jsonl");

    private static ReviewReceipt Receipt(string head, int number = 7) =>
        ReviewReceipts.Seal(new ObservedPullTarget(4242, "https://github.com/acme/widgets/pull/7", number, "main", new string('b', 40), new string('c', 40), head, Open: true, Draft: true, Mergeable: true), new string('c', 40), new string('d', 64), new ReceiptReviewer("reviewer-1", "claude-code"), []);

    [Fact, Trait("Lane", "integration")]
    public async Task Receipts_append_once_per_digest_and_the_newest_wins()
    {
        var ct = TestContext.Current.CancellationToken;
        using var store = new FileReviewReceipts(new FakeSindriHome(_home.Path));
        var first = Receipt(new string('a', 40));
        var second = Receipt(new string('e', 40));

        Assert.True((await store.Append(first, ct)).Value);
        Assert.False((await store.Append(first, ct)).Value);
        Assert.True((await store.Append(second, ct)).Value);
        var newest = await store.Newest(4242, 7, ct);

        Assert.Equal(second.Digest, newest.Value?.Digest, StringComparer.Ordinal);
        Assert.Equal(2, (await File.ReadAllLinesAsync(FileOf(4242, 7), ct)).Length);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(FileOf(4242, 7)));
        }
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Another_pull_request_has_no_receipt_and_two_writers_append_once()
    {
        var ct = TestContext.Current.CancellationToken;
        using var a = new FileReviewReceipts(new FakeSindriHome(_home.Path));
        using var b = new FileReviewReceipts(new FakeSindriHome(_home.Path));
        var receipt = Receipt(new string('a', 40));

        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(i => Task.Run(async () => await (i % 2 == 0 ? a : b).Append(receipt, ct), ct)));

        _ = Assert.Single(results, r => r.Value);
        Assert.Null((await a.Newest(4242, 8, ct)).Value);
        Assert.Null((await a.Newest(9999, 7, ct)).Value);
    }
}
