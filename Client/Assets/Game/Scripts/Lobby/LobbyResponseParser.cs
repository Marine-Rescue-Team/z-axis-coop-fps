using System;
using Game.Shared;
using Game.Shared.Rooms;
using UnityEngine;

namespace Game.Lobby
{
    /// <summary>
    /// 로비 서버 응답(상태 코드, 본문)을 <see cref="LobbyResult{T}"/>로 바꾼다. 네트워크와 무관해 EditMode 테스트로 확인한다.
    /// JSON은 Unity JsonUtility로 읽는다. 로비 서버가 공유 형식의 public 필드를 이름 그대로 쓰므로(열거형은 숫자) 그대로 맞는다.
    /// </summary>
    internal static class LobbyResponseParser
    {
        /// <param name="statusCode">HTTP 상태 코드. 서버에 닿지 못했으면 0.</param>
        /// <param name="body">응답 본문. 없으면 null 또는 빈 문자열.</param>
        /// <param name="transportError">연결 실패·시간 초과 같은 전송 오류. HTTP 오류 응답(4xx, 5xx)은 여기에 넣지 않는다.</param>
        /// <param name="isComplete">
        /// 성공 응답의 필수 값이 다 있는지. JsonUtility는 <c>{}</c>도 빈 객체로 읽으므로, 로비 서버가 아닌 HTTP 서버의 응답을
        /// 성공으로 받지 않으려면 넘긴다. 방 정보는 <see cref="IsCompleteRoom"/>.
        /// </param>
        public static LobbyResult<T> Parse<T>(long statusCode, string body, string transportError,
            Func<T, bool> isComplete = null) where T : class
        {
            if (transportError != null || statusCode == 0)
            {
                return LobbyResult<T>.Failure(LobbyClientErrors.NetworkError,
                    string.IsNullOrEmpty(transportError) ? "로비 서버에서 응답이 없다." : transportError, statusCode);
            }

            if (statusCode >= 200 && statusCode < 300)
            {
                var value = TryRead<T>(body);
                if (value == null)
                {
                    return LobbyResult<T>.Failure(LobbyClientErrors.InvalidResponse, "성공 응답을 읽지 못했다.", statusCode);
                }

                return isComplete == null || isComplete(value)
                    ? LobbyResult<T>.Success(value, statusCode)
                    : LobbyResult<T>.Failure(LobbyClientErrors.InvalidResponse, "성공 응답에 필수 값이 없다.", statusCode);
            }

            var error = TryRead<ErrorResponse>(body);
            if (error == null || string.IsNullOrEmpty(error.Error))
            {
                return LobbyResult<T>.Failure(LobbyClientErrors.InvalidResponse,
                    $"로비 서버가 아닌 곳의 오류 응답이다(HTTP {statusCode}).", statusCode);
            }

            return LobbyResult<T>.Failure(error.Error, error.Message, statusCode);
        }

        /// <summary>방 서버에 접속할 수 있는 방 정보인지: 방 코드 형식, 호스트, 포트(1~65535).</summary>
        public static bool IsCompleteRoom(RoomInfo room)
        {
            return room != null
                   && RoomCode.IsValid(room.Code)
                   && !string.IsNullOrWhiteSpace(room.Host)
                   && room.Port > 0 && room.Port <= 65535;
        }

        private static T TryRead<T>(string body) where T : class
        {
            if (string.IsNullOrWhiteSpace(body))
            {
                return null;
            }

            try
            {
                return JsonUtility.FromJson<T>(body);
            }
            catch (ArgumentException)
            {
                // JSON이 아니다.
                return null;
            }
        }
    }
}
