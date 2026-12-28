using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Aw.Sindri.Ui.Phone.Sindri;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>A real listener on a loopback port of its own.</summary>
internal static class Loopback
{
    /// <summary>Gives a listener that already holds its port.</summary>
    internal static (HttpListener Listener, Uri Api) Listen()
    {
        for (var tries = 1; ; tries++)
        {
            var api = RemoteSindri.Address(RandomNumberGenerator.GetInt32(20000, 45000));
            var listener = new HttpListener();
            listener.Prefixes.Add(api.AbsoluteUri);
            try
            {
                listener.Start();
                return (listener, api);
            }
            catch (Exception taken) when (taken is HttpListenerException or SocketException && tries < 50)
            {
                listener.Close();
            }
        }
    }
}
