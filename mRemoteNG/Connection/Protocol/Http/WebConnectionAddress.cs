using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;

namespace mRemoteNG.Connection.Protocol.Http
{
    internal static class WebConnectionAddress
    {
        internal static bool IsWebProtocol(ProtocolType protocol) => protocol is ProtocolType.HTTP or ProtocolType.HTTPS;

        internal static bool TryCreate(string hostname, ProtocolType protocol, int port, out Uri address)
        {
            address = null;
            if (!IsWebProtocol(protocol) || string.IsNullOrWhiteSpace(hostname) || port is < 1 or > 65535 ||
                hostname.Any(char.IsControl) || hostname.Contains('\\'))
                return false;

            var scheme = protocol == ProtocolType.HTTPS ? Uri.UriSchemeHttps : Uri.UriSchemeHttp;
            var defaultPort = protocol == ProtocolType.HTTPS ? 443 : 80;
            var hostAndPath = hostname.Trim();
            var firstDelimiter = hostAndPath.IndexOfAny(['/', '?', '#']);
            var schemeSeparator = hostAndPath.IndexOf("://", StringComparison.Ordinal);
            var hasScheme = schemeSeparator >= 0 && (firstDelimiter < 0 || schemeSeparator < firstDelimiter);
            if (!hasScheme)
            {
                var host = firstDelimiter < 0 ? hostAndPath : hostAndPath[..firstDelimiter];
                if (!host.StartsWith('[') && IPAddress.TryParse(host, out var ip) && ip.AddressFamily == AddressFamily.InterNetworkV6)
                    hostAndPath = $"[{host}]" + hostAndPath[host.Length..];

                // Uri normalizes extra leading slashes. Reject a missing authority before parsing.
                if (firstDelimiter == 0)
                    return false;

                hostAndPath = $"{scheme}://{hostAndPath}";
            }
            else if (schemeSeparator + 3 == hostAndPath.Length || hostAndPath[schemeSeparator + 3] == '/')
            {
                return false;
            }

            if (!Uri.TryCreate(hostAndPath, UriKind.Absolute, out var candidate) ||
                candidate.Scheme != scheme || string.IsNullOrEmpty(candidate.Host) ||
                candidate.HostNameType == UriHostNameType.Unknown || !string.IsNullOrEmpty(candidate.UserInfo) ||
                candidate.Port == 0)
                return false;

            address = port == defaultPort ? candidate : new UriBuilder(candidate) { Port = port }.Uri;
            return true;
        }
    }
}
