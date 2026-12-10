using System;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using mRemoteNG.Connection.Protocol.Http;
using NUnit.Framework;

namespace mRemoteNGTests.Connection;

public class WebCertificatePinTests
{
    private static readonly Uri Device = new("https://device.test:8443/admin");

    [Test]
    public void PinChecksCertificateAndHttpsOrigin()
    {
        var now = DateTimeOffset.UtcNow;
        using var trusted = MakeCertificate("device.test", now.AddDays(-1), now.AddDays(1));
        using var replacement = MakeCertificate("device.test", now.AddDays(-1), now.AddDays(1));
        var pin = new WebCertificatePin(Device, trusted.GetCertHashString(HashAlgorithmName.SHA256));

        Assert.Multiple(() =>
        {
            Assert.That(pin.Matches(trusted, "https://device.test:8443/api", now), Is.True);
            Assert.That(pin.Matches(trusted, "wss://device.test:8443/socket", now), Is.True);
            Assert.That(pin.Matches(replacement, Device.AbsoluteUri, now), Is.False);
            Assert.That(pin.Matches(trusted, "https://device.test:9443/api", now), Is.False);
            Assert.That(pin.Matches(trusted, "https://other.test:8443/api", now), Is.False);
            Assert.That(pin.Matches(trusted, "http://device.test:8443/api", now), Is.False);
            Assert.That(pin.Matches(trusted, Device.AbsoluteUri, now.AddDays(2)), Is.False);
        });
    }

    [Test]
    public void MatchingFingerprintCannotOverrideHostname()
    {
        var now = DateTimeOffset.UtcNow;
        using var wrongName = MakeCertificate("other.test", now.AddDays(-1), now.AddDays(1));
        var pin = new WebCertificatePin(Device, wrongName.GetCertHashString(HashAlgorithmName.SHA256));
        Assert.That(pin.Matches(wrongName, Device.AbsoluteUri, now), Is.False);
    }

    [Test]
    public void StoreScopesPinByConnectionHostAndPort()
    {
        var directory = Directory.CreateTempSubdirectory("mRemoteNG-pin-test-");
        try
        {
            var store = new WebCertificatePinStore(directory.FullName);
            var fingerprint = new string('B', 64);
            store.Write("saved-connection", Device, fingerprint.ToLowerInvariant());

            Assert.Multiple(() =>
            {
                Assert.That(store.Read("saved-connection", Device), Is.EqualTo(fingerprint));
                Assert.That(store.Read("other-connection", Device), Is.Empty);
                Assert.That(store.Read("saved-connection", new Uri("https://device.test:9443/")), Is.Empty);
                Assert.That(store.Read("saved-connection", new Uri("https://other.test:8443/")), Is.Empty);
                Assert.That(store.Read("saved-connection", new Uri("https://device.test:8443/other/path")), Is.EqualTo(fingerprint));
            });

            store.Write("saved-connection", Device, "");
            Assert.That(store.Read("saved-connection", Device), Is.Empty);
            Assert.Throws<FormatException>(() => store.Write("saved-connection", Device, "not-a-fingerprint"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static X509Certificate2 MakeCertificate(string host, DateTimeOffset starts, DateTimeOffset expires)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest($"CN={host}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(host);
        request.CertificateExtensions.Add(names.Build());
        return request.CreateSelfSigned(starts, expires);
    }
}
