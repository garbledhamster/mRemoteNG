using System.Runtime.Versioning;

namespace mRemoteNG.Connection.Protocol.Http
{
    [SupportedOSPlatform("windows")]
    public class ProtocolHTTPS : HTTPBase
    {
        public enum Defaults
        {
            Port = 443
        }
    }
}