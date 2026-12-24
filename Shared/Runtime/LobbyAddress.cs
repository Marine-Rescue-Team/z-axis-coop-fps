using System;

namespace Game.Shared
{
    /// <summary>
    /// 로비 서버 주소의 형식. 클라(화면 입력, 실행 인자 -lobbyUrl)와 방 서버(실행 인자 -lobbyUrl)가 같은 규칙으로 받는다.
    /// http 또는 https 절대 주소만 받고, 끝의 '/'는 지워 <see cref="LobbyApiPaths"/>의 경로를 바로 붙일 수 있게 한다.
    /// </summary>
    public static class LobbyAddress
    {
        /// <summary>http 또는 https 절대 주소면 앞뒤 공백과 끝의 '/'를 지워 true. 아니면 url은 null이고 false.</summary>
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
