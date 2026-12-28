using Aw.Kernel;

namespace Aw.Sindri.Host.RemoteLink;

/// <summary>The hosts folder can't be read or written. It carries the store's error through the link, whose secrets port has no error of its own.</summary>
#pragma warning disable CA1032, CA1064, RCS1194 // why: thrown and caught inside this slice only, and never without its error
internal sealed class HostStoreException(Error error) : Exception(error.Message)
#pragma warning restore CA1032, CA1064, RCS1194
{
    internal Error Error { get; } = error;
}
