using Mysqlx.Notice;
using System.Runtime.Versioning;

namespace mRemoteNG.Connection.Protocol.Http
{
    [SupportedOSPlatform("windows")]
    public class ProtocolHTTP : HTTPBase
    {
        public enum Defaults
        {
            Port = 80
        }
    }
}