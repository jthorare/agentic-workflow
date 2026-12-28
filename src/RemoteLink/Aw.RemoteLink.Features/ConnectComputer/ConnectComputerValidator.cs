using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.RemoteLink.Features.ConnectComputer;

internal sealed class ConnectComputerValidator : IValidator<ConnectComputerRequest>
{
    public Result<Unit> Validate(ConnectComputerRequest value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Computer.Check().Map(static _ => Unit.Value);
    }
}
