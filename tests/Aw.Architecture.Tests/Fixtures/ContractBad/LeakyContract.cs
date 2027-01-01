using Aw.Sindri.Features.StartProcess;

namespace Aw.Architecture.Tests.Fixtures.ContractBad;

// ARCH-CONTRACT-001 red: a contract type that reads a file, asks for a host name, prints, holds an HTTP client and names a type of the server.
internal sealed class LeakyContract(HttpClient http, StartProcessRequest asked)
{
    public HttpClient Http { get; } = http;

    public StartProcessRequest Asked { get; } = asked;

    public static void Say() => Console.WriteLine(System.Net.Dns.GetHostName());

    public static bool There(string path) => File.Exists(path);
}
