using System;
using Game.Shared.GameServer;

namespace Game.Lobby
{
    /// <summary>
    /// 로비 서버 주소를 정한다. 실행 인자 <c>-lobbyUrl http://주소:포트</c>가 있으면 그 값을, 없으면 기본 주소를 쓴다.
    /// 방 서버가 받는 인자와 같은 이름(<see cref="GameServerArgs.LobbyUrl"/>)을 쓴다.
    /// </summary>
    public static class LobbyServerAddress
    {
        /// <summary>개발 중 같은 PC에서 띄운 로비 서버(Server/scripts/start-local.bat).</summary>
        public const string Default = "http://127.0.0.1:5270";

        /// <summary>실행 인자에서 주소를 찾는다. 없거나 http(s) 절대 주소가 아니면 fallback.</summary>
        public static string Resolve(string[] args, string fallback = Default)
        {
            if (args != null)
            {
                for (var i = 0; i < args.Length - 1; i++)
                {
                    if (args[i] == GameServerArgs.LobbyUrl && TryNormalize(args[i + 1], out var url))
                    {
                        return url;
                    }
                }
            }

            return fallback;
        }

        /// <summary>http 또는 https 절대 주소면 끝의 '/'를 지워 돌려준다.</summary>
        public static bool TryNormalize(string value, out string url)
        {
            url = null;
            if (string.IsNullOrWhiteSpace(value)
                || !Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return false;
            }

            url = uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
            return true;
        }
    }
}
