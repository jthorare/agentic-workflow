using System.Text;
using Aw.Redaction;
using Aw.Sindri.Core.Checks;
using Aw.Sindri.Features.Scrub;
using Aw.Sindri.Infrastructure.Text;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Scrub;

/// <summary>
/// The staged scan reads the lines of a binary file ('--text', issue 5190), where byte noise can look like a secret to a loose rule: a font file was refused because one of its lines read like a URL with a
/// password (PR 5235 review). A file whose added lines hold a NUL byte goes through the fixed-prefix rules only.
/// </summary>
public sealed class ScrubBinaryFileTests
{
    // Byte noise that reads like a URL with a user and a password before the host: the credentialed-url rule matches it. Built at run time so no scanner reads the source as a leak.
    private static readonly string _urlLikeNoise = string.Concat("q:", "//a:b", "@c");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "integration")]
    public async Task Staged_passes_a_binary_file_whose_byte_noise_reads_like_a_url_with_a_password()
    {
        using var repo = await TempGitRepo.Create();
        await Stage(repo, "font.ttf", FontLike());

        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.Staged, Repo: repo.Path), Token);

        Assert.False(done.IsError, done.IsError ? done.Error.Message : null);
    }

    [Fact, Trait("Lane", "unit")]
    public void Findings_has_none_for_a_file_with_a_nul_byte_whose_noise_reads_like_a_url_with_a_password()
    {
        var finder = new RedactingSecretFinder(Redactor.Default);
        AddedLine[] lines = [new("font.ttf", 1, "\0\u0001\0\0"), new("font.ttf", 2, $"\u0002{_urlLikeNoise}"), new("font.ttf", 3, "\0\0")];

        var found = SecretScan.Findings("X-1", lines, finder);

        Assert.Empty(found);
    }

    // A file like a font: NUL bytes on its first and last lines, and the URL-like noise on a line with no NUL of its own.
    private static byte[] FontLike() => [0, 1, 0, 0, (byte)'\n', 2, .. Encoding.ASCII.GetBytes(_urlLikeNoise), (byte)'\n', 0, 0, (byte)'\n'];

    private static async Task Stage(TempGitRepo repo, string name, byte[] content)
    {
        await File.WriteAllBytesAsync(Path.Combine(repo.Path, name), content, Token);
        _ = await repo.Git("add", name);
    }
}
