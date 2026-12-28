using System;
using System.Net;

namespace Game.Connect
{
    /// <summary>
    /// 사람이 입력한 서버 주소와 포트를 읽는다. 주소 칸에 "주소:포트"를 통째로 붙여 넣어도 되고, 그때는 포트 칸보다 그 포트를 쓴다.
    /// </summary>
    public static class ServerAddressInput
    {
        public const string DefaultHost = "127.0.0.1";
        public const string DefaultPort = "7777";

        internal const string HostError = "서버 주소(IP)를 확인하세요.";
        internal const string PortError = "포트는 1~65535 사이의 숫자입니다.";

        /// <summary>읽었으면 true. 아니면 error에 화면에 보일 문구.</summary>
        public static bool TryParse(string hostText, string portText, out string host, out ushort port, out string error)
        {
            host = (hostText ?? string.Empty).Trim();
            port = 0;
            error = null;
            var portPart = (portText ?? string.Empty).Trim();

            // 콜론이 하나면 "주소:포트", 둘 이상이면 IPv6 주소다. IPv6에 포트를 붙일 때는 "[주소]:포트"로 쓴다.
            var colon = host.LastIndexOf(':');
            var pasted = colon >= 0 && (colon == host.IndexOf(':') || host[Math.Max(0, colon - 1)] == ']');
            if (pasted)
            {
                portPart = host.Substring(colon + 1).Trim();
                host = host.Substring(0, colon).Trim();
            }

            if (host.StartsWith("[") && host.EndsWith("]"))
            {
                host = host.Substring(1, host.Length - 2);
            }

            // 0.0.0.0과 ::은 "모든 주소"라는 뜻이라 접속할 곳이 아니다.
            var isAnyAddress = IPAddress.TryParse(host, out var ip) && (ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any));
            if (isAnyAddress || Uri.CheckHostName(host) == UriHostNameType.Unknown)
            {
                error = HostError;
                return false;
            }

            if (!ushort.TryParse(portPart, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out port) || port == 0)
            {
                // 주소 칸에서 떼어 낸 포트가 틀렸으면(예: http://...) 고칠 곳은 주소 칸이다.
                error = pasted ? HostError : PortError;
                return false;
            }

            return true;
        }
    }
}
