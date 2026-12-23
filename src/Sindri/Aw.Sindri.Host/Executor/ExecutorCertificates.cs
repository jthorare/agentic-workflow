using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Aw.Sindri.Host.Executor;

/// <summary>
/// A certificate authority and a 127.0.0.1 server certificate, made anew for each start of serve and never written to disk. The
/// worker gets the authority over the broker socket and trusts nothing else.
/// </summary>
internal static class ExecutorCertificates
{
    internal static (X509Certificate2 Authority, X509Certificate2 Server) Create(DateTimeOffset now)
    {
        var (from, to) = (now.AddMinutes(-5), now.AddYears(1));
        using var authorityKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var authorityRequest = new CertificateRequest("CN=Sindri Executor authority", authorityKey, HashAlgorithmName.SHA256);
        authorityRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: false, pathLengthConstraint: 0, critical: true));
        authorityRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, critical: true));
        using var authority = authorityRequest.CreateSelfSigned(from, to);

        using var serverKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var serverRequest = new CertificateRequest("CN=Sindri Executor", serverKey, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(IPAddress.Loopback);
        serverRequest.CertificateExtensions.Add(names.Build());
        serverRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, critical: true));
        serverRequest.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], critical: false));
        using var signed = serverRequest.Create(authority, from, to.AddDays(-1), RandomNumberGenerator.GetBytes(12));

        return (X509CertificateLoader.LoadCertificate(authority.RawData), signed.CopyWithPrivateKey(serverKey));
    }
}
