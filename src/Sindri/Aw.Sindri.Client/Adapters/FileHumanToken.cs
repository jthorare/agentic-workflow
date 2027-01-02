using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Auth;

namespace Aw.Sindri.Client.Adapters;

/// <summary>
/// The per-start human token as &lt;home&gt;/auth/human.token (API spec §6): 32 random bytes in base64url, written
/// atomically as a 0600 file in a 0700 'auth' folder. Only 'serve' mints and removes it (only while it still holds
/// its own token); the CLI and the app read it.
/// </summary>
/// <param name="paths">Where the token file is.</param>
internal sealed class FileHumanToken(ClientPaths paths) : IHumanTokenStore
{
    private const int Bytes = 32;
    private readonly string _folder = Path.GetDirectoryName(paths.Token) ?? paths.Home;

    public ValueTask<Result<HumanToken>> Mint(CancellationToken cancellationToken)
    {
        var token = new HumanToken(Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(Bytes)));
        try
        {
            OwnerOnly.EnsureDirectory(_folder);
            OwnerOnly.WriteAtomically(paths.Token, Encoding.UTF8.GetBytes(token.Value + "\n"));
            return ValueTask.FromResult<Result<HumanToken>>(token);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return ValueTask.FromResult<Result<HumanToken>>(Unwritable(e));
        }
    }

    public async ValueTask<Result<HumanToken?>> Read(CancellationToken cancellationToken)
    {
        try
        {
            var text = (await File.ReadAllTextAsync(paths.Token, cancellationToken).ConfigureAwait(false)).Trim();
            return text.Length == 0 ? Results.Success<HumanToken?>(value: null) : new HumanToken(text);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return Results.Success<HumanToken?>(value: null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Unwritable(e);
        }
    }

    public async ValueTask<Result<Unit>> Remove(HumanToken mine, CancellationToken cancellationToken)
    {
        var stored = await Read(cancellationToken).ConfigureAwait(false);
        if (stored.IsError)
        {
            return stored.Error;
        }

        if (stored.Value is null || !stored.Value.Matches(mine.Value))
        {
            return Unit.Value;   // none, or another start's: leave it
        }

        try
        {
            File.Delete(paths.Token);   // no error when the file is missing
            return Unit.Value;
        }
        catch (DirectoryNotFoundException)
        {
            return Unit.Value;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Unwritable(e);
        }
    }

    private Error Unwritable(Exception e) => SindriErrors.LedgerUnavailable.With(
        $"{paths.Token} can't be read or written: {e.Message} (fix: check the permissions of {_folder})");
}
