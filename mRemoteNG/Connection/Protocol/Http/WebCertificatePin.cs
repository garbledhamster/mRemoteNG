using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using mRemoteNG.Resources.Language;

namespace mRemoteNG.Connection.Protocol.Http
{
    internal sealed class WebCertificatePin(Uri origin, string fingerprint)
    {
        internal static string Normalize(string fingerprint)
        {
            var hex = new string((fingerprint ?? string.Empty).Where(c => !char.IsWhiteSpace(c) && c != ':').ToArray());
            if (hex.Length != 0 && (hex.Length != 64 || !hex.All(Uri.IsHexDigit)))
                throw new FormatException(Language.HttpCertificatePinFormat);

            return hex.ToUpperInvariant();
        }

        internal bool AllowsUri(string url)
        {
            return Uri.TryCreate(url, UriKind.Absolute, out var request) &&
                   (request.Scheme == Uri.UriSchemeHttps || request.Scheme == "wss") &&
                   string.Equals(request.IdnHost, origin.IdnHost, StringComparison.OrdinalIgnoreCase) &&
                   request.Port == origin.Port && string.IsNullOrEmpty(request.UserInfo);
        }

        internal bool Matches(X509Certificate2 certificate, string requestUrl, DateTimeOffset now)
        {
            if (!AllowsUri(requestUrl) ||
                !CryptographicOperations.FixedTimeEquals(certificate.GetCertHash(HashAlgorithmName.SHA256), Convert.FromHexString(fingerprint)) ||
                now.UtcDateTime < certificate.NotBefore.ToUniversalTime() || now.UtcDateTime > certificate.NotAfter.ToUniversalTime() ||
                !certificate.MatchesHostname(origin.IdnHost, allowWildcards: false, allowCommonName: false) ||
                !certificate.SubjectName.RawData.AsSpan().SequenceEqual(certificate.IssuerName.RawData))
                return false;

            using var chain = new X509Chain();
            chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            chain.ChainPolicy.CustomTrustStore.Add(certificate);
            chain.ChainPolicy.DisableCertificateDownloads = true;
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            chain.ChainPolicy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.1"));
            chain.ChainPolicy.VerificationTime = now.UtcDateTime;
            return chain.Build(certificate) && chain.ChainElements.Count == 1;
        }
    }

    // Trust decisions belong to the current Windows user and are never exported with the connection.
    internal sealed class WebCertificatePinStore(string directory)
    {
        private static readonly WebCertificatePinStore Local = new(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "mRemoteNG", "WebCertificatePins"));

        internal static string Get(ConnectionInfo connection)
        {
            return TryGetHttpsAddress(connection, out var origin) ? Local.Read(connection.ConstantID, origin) : string.Empty;
        }

        internal static void Set(ConnectionInfo connection, string fingerprint)
        {
            if (!TryGetHttpsAddress(connection, out var origin))
                throw new InvalidOperationException(Language.HttpCertificatePinNeedsHttpsAddress);

            Local.Write(connection.ConstantID, origin, fingerprint);
        }

        private static bool TryGetHttpsAddress(ConnectionInfo connection, out Uri origin)
        {
            origin = null;
            return connection.Protocol == ProtocolType.HTTPS &&
                   WebConnectionAddress.TryCreate(connection.Hostname, connection.Protocol, connection.Port, out origin);
        }

        internal string Read(string connectionId, Uri origin)
        {
            try
            {
                return WebCertificatePin.Normalize(File.ReadAllText(GetPinPath(connectionId, origin)));
            }
            catch (FileNotFoundException)
            {
                return string.Empty;
            }
            catch (DirectoryNotFoundException)
            {
                return string.Empty;
            }
        }

        internal void Write(string connectionId, Uri origin, string fingerprint)
        {
            var normalized = WebCertificatePin.Normalize(fingerprint);
            var path = GetPinPath(connectionId, origin);
            if (normalized.Length == 0)
            {
                if (Directory.Exists(directory))
                    File.Delete(path);
                return;
            }

            Directory.CreateDirectory(directory);
            var staged = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(staged, normalized);
                File.Move(staged, path, overwrite: true);
            }
            finally
            {
                File.Delete(staged);
            }
        }

        private string GetPinPath(string connectionId, Uri origin)
        {
            var key = $"{connectionId}\n{origin.IdnHost.ToUpperInvariant()}\n{origin.Port}";
            return Path.Combine(directory, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))) + ".sha256");
        }
    }
}
