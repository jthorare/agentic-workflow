using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;

namespace Aw.Sindri.Features.MintGatewayToken;

/// <summary>The directory is an absolute path of at most 4096 characters with no control character.</summary>
internal sealed class MintGatewayTokenValidator : IValidator<MintGatewayTokenRequest>
{
    private const int MaxPath = 4096;

    public Result<Unit> Validate(MintGatewayTokenRequest value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var pwd = value.Pwd;
        return !string.IsNullOrEmpty(pwd) && pwd.Length <= MaxPath && Path.IsPathRooted(pwd) && !pwd.Any(char.IsControl)
            ? Unit.Value
            : SindriErrors.InvalidInput.With("pwd must be an absolute directory path of at most 4096 characters with no control character (fix: send the current directory)");
    }
}
