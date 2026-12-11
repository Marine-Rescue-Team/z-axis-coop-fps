using System;
using Game.Shared;
using UnityEngine;

namespace Game.Meta
{
    /// <summary>
    /// 메타 서버 응답(상태 코드, 본문)을 <see cref="MetaResult{T}"/>로 바꾼다. 네트워크와 무관해 EditMode 테스트로 확인한다.
    /// JSON은 Unity JsonUtility로 읽는다. 메타 서버가 공유 형식의 public 필드를 이름 그대로 쓰므로(열거형은 숫자) 그대로 맞는다.
    /// </summary>
    internal static class MetaResponseParser
    {
        /// <param name="statusCode">HTTP 상태 코드. 서버에 닿지 못했으면 0.</param>
        /// <param name="body">응답 본문. 없으면 null 또는 빈 문자열.</param>
        /// <param name="transportError">연결 실패·시간 초과 같은 전송 오류. HTTP 오류 응답(4xx, 5xx)은 여기에 넣지 않는다.</param>
        public static MetaResult<T> Parse<T>(long statusCode, string body, string transportError) where T : class
        {
            if (transportError != null || statusCode == 0)
            {
                return MetaResult<T>.Failure(MetaClientErrors.NetworkError,
                    string.IsNullOrEmpty(transportError) ? "메타 서버에서 응답이 없다." : transportError, statusCode);
            }

            if (statusCode >= 200 && statusCode < 300)
            {
                var value = TryRead<T>(body);
                return value != null
                    ? MetaResult<T>.Success(value, statusCode)
                    : MetaResult<T>.Failure(MetaClientErrors.InvalidResponse, "성공 응답을 읽지 못했다.", statusCode);
            }

            var error = TryRead<ErrorResponse>(body);
            if (error == null || string.IsNullOrEmpty(error.Error))
            {
                return MetaResult<T>.Failure(MetaClientErrors.InvalidResponse,
                    $"메타 서버가 아닌 곳의 오류 응답이다(HTTP {statusCode}).", statusCode);
            }

            return MetaResult<T>.Failure(error.Error, error.Message, statusCode);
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
